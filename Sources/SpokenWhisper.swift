// The edition with only face unlock has no notch and no voice commands, and carries none of this.
#if !FACEONLY
import AVFoundation
import whisper

/// Finds speech with Silero, a small model that comes with the app and isn't fooled by noise as loudness is.
final class SileroFinder: VoiceFinder {
    static var shipped: URL? { Bundle.main.url(forResource: "silero-vad", withExtension: "bin") }
    private let context: OpaquePointer

    init?(_ file: URL? = SileroFinder.shipped) {
        Whisperer.hush()
        guard let file else { return nil }
        var p = whisper_vad_default_context_params()
        p.n_threads = 1; p.use_gpu = false
        guard let c = whisper_vad_init_from_file_with_params(file.path, p) else { return nil }
        context = c
    }
    deinit { whisper_vad_free(context) }

    func find(_ sound: [Float]) -> [(from: Int, to: Int)] {
        var p = whisper_vad_default_params()
        p.threshold = 0.5
        p.min_speech_duration_ms = 120; p.min_silence_duration_ms = 100; p.speech_pad_ms = 30
        guard let s = sound.withUnsafeBufferPointer({ whisper_vad_segments_from_samples(context, p, $0.baseAddress, Int32($0.count)) }) else { return [] }
        defer { whisper_vad_free_segments(s) }
        // The times are in hundredths of a second.
        let per = Float(Resampler.rate / 100)
        return (0..<whisper_vad_segments_n_segments(s)).map { (Int(whisper_vad_segments_get_segment_t0(s, $0) * per), Int(whisper_vad_segments_get_segment_t1(s, $0) * per)) }
    }
}

/// Whisper, on this Mac, through whisper.cpp. It is in memory only from the first use until a short while after the last
/// one. Nothing is sent anywhere.
enum Whisperer {
    /// Let go of after this long without a command.
    static let keep = 45.0
    /// All work of the model happens here, one thing at a time.
    static let queue = DispatchQueue(label: "app.faceunlock.whisper", qos: .userInitiated)
    private static var context: OpaquePointer?
    private static var users = 0
    private static var idle: DispatchWorkItem?
    /// On the processor, as on Windows: on the build's Macs that was more than twice as fast as on the graphics chip, and
    /// it leaves nothing in the chip's memory.
    static var shortest = 768

    /// It couldn't be run on this Mac, so it isn't tried again until the app starts anew.
    private(set) static var broken = false

    /// A mark that stays if the app dies while the library runs for the first time. It holds for one build of the app.
    private static var mark: URL { SpokenModel.folder.appendingPathComponent("trying") }
    private static var proven = false
    private static var build: String { Bundle.main.infoDictionary?["CFBundleVersion"] as? String ?? "0" }
    private static var diedBefore: Bool { !proven && (try? String(contentsOf: mark, encoding: .utf8)) == build }

    /// The model is here and nothing speaks against using it.
    static var usable: Bool { !broken && SpokenModel.there && !diedBefore && SileroFinder.shipped != nil }

    static func hush() { whisper_log_set({ _, _, _ in }, nil) }

    /// Keeps it in memory until `done`, loading it if needed. Says on the queue whether it can be used.
    static func use(_ answer: @escaping (Bool) -> Void) {
        queue.async {
            users += 1
            idle?.cancel(); idle = nil
            if context != nil { return answer(true) }
            guard usable else { return answer(false) }
            hush()
            if !proven { try? build.write(to: mark, atomically: true, encoding: .utf8) }
            var p = whisper_context_default_params()
            p.use_gpu = false
            context = whisper_init_from_file_with_params(SpokenModel.file.path, p)
            if context == nil { fail("The voice model didn't load") }
            answer(context != nil)
        }
    }

    private static func fail(_ why: String) {
        broken = true
        if let c = context { whisper_free(c); context = nil }
        try? FileManager.default.removeItem(at: mark)
        Log.add(why)
    }

    static func done() {
        queue.async {
            users = max(0, users - 1)
            guard users == 0 else { return }
            idle?.cancel()
            let w = DispatchWorkItem { if users == 0 { unload() } }
            idle = w; queue.asyncAfter(deadline: .now() + keep, execute: w)
        }
    }

    /// On the queue.
    static func unload() {
        if let c = context { whisper_free(c); context = nil }
        idle?.cancel(); idle = nil
    }

    /// The words in 16 kHz sound, or nil if it couldn't be done. On the queue, between `use` and `done`.
    /// - Parameter full: A closer reading, with all of the 30 seconds the model works through.
    static func transcribe(_ heard: [Float], prompt: String, full: Bool = false) -> Decoded? {
        guard let context else { return nil }
        var sound = heard
        // It wants at least a second.
        let least = Resampler.rate * 12 / 10
        if sound.count < least { sound += [Float](repeating: 0, count: least - sound.count) }
        // Several readings side by side: noticeably better in noise, and cheap, as most of the work is done once.
        var p = whisper_full_default_params(WHISPER_SAMPLING_BEAM_SEARCH)
        p.beam_search.beam_size = 5
        p.n_threads = Int32(min(4, max(1, ProcessInfo.processInfo.activeProcessorCount - 1)))
        p.no_context = true
        p.print_progress = false; p.print_realtime = false; p.print_special = false; p.print_timestamps = false
        p.temperature = 0; p.temperature_inc = 0
        // It always works through 30 seconds, padded. Telling it that the sound is shorter saves most of that time.
        p.audio_ctx = Int32(full ? 1500 : min(1500, max(shortest, (sound.count / Resampler.rate + 2) * 50 + 128)))
        let language = strdup("en"), before = strdup(prompt)
        defer { free(language); free(before) }
        p.language = UnsafePointer(language)
        p.initial_prompt = UnsafePointer(before)
        let ok = sound.withUnsafeBufferPointer { whisper_full(context, p, $0.baseAddress, Int32($0.count)) } == 0
        guard ok else { fail("The voice model stopped"); return nil }
        if !proven { proven = true; try? FileManager.default.removeItem(at: mark) }
        var text = "", sure = 0.0, quiet = 0.0
        let segments = whisper_full_n_segments(context), end = whisper_token_eot(context)
        for i in 0..<segments {
            text += String(cString: whisper_full_get_segment_text(context, i))
            var sum = 0.0, n = 0
            for j in 0..<whisper_full_n_tokens(context, i) where whisper_full_get_token_id(context, i, j) < end {
                sum += Double(whisper_full_get_token_p(context, i, j)); n += 1
            }
            sure += n == 0 ? 0 : sum / Double(n)
            quiet = max(quiet, Double(whisper_full_get_segment_no_speech_prob(context, i)))
        }
        return Decoded(text: text, sure: segments == 0 ? 0 : sure / Double(segments), quiet: quiet)
    }
}
#endif
