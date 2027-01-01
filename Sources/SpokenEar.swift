import AVFoundation
import Speech

/// Hears one command, on this Mac only: with Whisper once its model is here, and with macOS' own speech recognition
/// until then or where Whisper can't run. The microphone is open from `start` until `finish` or `cancel`, and never
/// otherwise. Everything here happens on the main thread, except the taking of the sound and Whisper's work.
final class SpokenEar {
    enum End {
        /// What was heard, which may be nothing, and how sure the recognizer is of it, from 0 to 1.
        case heard(String, sure: Double)
        case failed(String)
    }
    /// The longest it listens, how long it waits while nothing new is said, and how long after a whole command.
    static let most = 10.0, quiet = 4.0, after = 1.2

    /// The microphone is closed again and Whisper is still making out the words.
    var thought: () -> Void = {}
    var words: (String) -> Void = { _ in }, level: (Double) -> Void = { _ in }, ended: (End) -> Void = { _ in }
    /// Whether what's heard so far is a whole command, so that nobody has to wait.
    var whole: (String) -> Bool = { _ in false }

    private var engine: AVAudioEngine?, request: SFSpeechAudioBufferRecognitionRequest?, task: SFSpeechRecognitionTask?
    private var recognizer: SFSpeechRecognizer?
    private var text = "", turn = 0, closing = false
    private var pause: DispatchWorkItem?, end: DispatchWorkItem?, last: DispatchWorkItem?

    #if !FACEONLY
    /// Whisper's way: the sound is gathered and judged on a queue of its own.
    private let ears = DispatchQueue(label: "app.faceunlock.ears", qos: .userInitiated)
    private var listener: Listener?
    #endif

    /// Whether the better recognizer will be used.
    static var better: Bool {
        #if FACEONLY
        return false
        #else
        return Whisperer.usable
        #endif
    }

    /// English first: the person's own English if they have one, otherwise American.
    static func make() -> SFSpeechRecognizer? {
        let mine = Locale.preferredLanguages.first { $0.hasPrefix("en") }
        return mine.flatMap { SFSpeechRecognizer(locale: Locale(identifier: $0)) } ?? SFSpeechRecognizer(locale: Locale(identifier: "en-US"))
    }
    /// Why it can't work on this Mac, or nil. Looking asks nobody for anything.
    static var missing: String? { better ? nil : appleMissing }
    private static var appleMissing: String? {
        guard let r = make() else { return "This Mac has no speech recognition for English" }
        return r.supportsOnDeviceRecognition ? nil : "This Mac can't recognize speech by itself. Switch on Dictation in System Settings, under Keyboard, and let it download English"
    }

    /// The permissions it needs have to be there already. `hints` are words it should expect, such as the names of
    /// people, which are also given by themselves.
    func start(_ hints: [String], people: [String]) {
        stop()
        #if !FACEONLY
        if Self.better { return whisper(hints, people) }
        #endif
        if let why = Self.missing { return ended(.failed(why)) }
        guard let r = Self.make(), r.isAvailable else { return ended(.failed("Speech recognition isn't available right now")) }
        let q = SFSpeechAudioBufferRecognitionRequest()
        // Never a server.
        q.requiresOnDeviceRecognition = true
        q.shouldReportPartialResults = true
        q.taskHint = .search
        q.contextualStrings = hints
        // A new one each time, so that it takes the microphone that's chosen now.
        let e = AVAudioEngine(), input = e.inputNode, format = input.outputFormat(forBus: 0)
        guard format.sampleRate > 0, format.channelCount > 0 else { return ended(.failed("No microphone found")) }
        input.installTap(onBus: 0, bufferSize: 1024, format: nil) { [weak self] buffer, _ in
            q.append(buffer)
            self?.loudness(buffer)
        }
        e.prepare()
        do { try e.start() } catch { input.removeTap(onBus: 0); return ended(.failed("The microphone didn't open")) }
        (engine, request, recognizer, text, closing) = (e, q, r, "", false)
        let mine = turn
        task = r.recognitionTask(with: q) { [weak self] result, error in
            let said = result?.bestTranscription.formattedString, done = result?.isFinal == true, wrong = error as NSError?
            DispatchQueue.main.async { self?.got(mine, said, done, wrong) }
        }
        wait(Self.quiet)
        let w = DispatchWorkItem { [weak self] in self?.finish() }
        end = w; DispatchQueue.main.asyncAfter(deadline: .now() + Self.most, execute: w)
    }

    private func loudness(_ buffer: AVAudioPCMBuffer) {
        guard let samples = buffer.floatChannelData?[0], buffer.frameLength > 0 else { return }
        var sum: Float = 0
        for i in 0..<Int(buffer.frameLength) { sum += samples[i] * samples[i] }
        let loud = Double((sum / Float(buffer.frameLength)).squareRoot())
        DispatchQueue.main.async { self.level(min(1, loud.squareRoot() * 2.2)) }
    }

    #if !FACEONLY
    private func whisper(_ hints: [String], _ people: [String]) {
        guard let finder = SileroFinder() else { return ended(.failed("Part of the app is missing. Download FaceNotch again")) }
        let e = AVAudioEngine(), input = e.inputNode, format = input.outputFormat(forBus: 0)
        guard format.sampleRate > 0, format.channelCount > 0 else { return ended(.failed("No microphone found")) }
        let mine = turn, ears = ears
        var prompt: String? // only touched on Whisper's queue
        func read(_ sound: [Float], full: Bool, _ done: @escaping (Decoded?) -> Void) {
            Whisperer.queue.async {
                let before = prompt ?? Transcript.prompt(people: people, apps: Finder.apps().map(\.name))
                prompt = before
                let made = Whisperer.transcribe(sound, prompt: before, full: full)
                ears.async { done(made) }
            }
        }
        let l = Listener(finder, transcribe: { read($0, full: false, $1) }, isCommand: { SpokenMatch.whole($0) })
        l.again = { read($0, full: true, $1) }
        l.good = { d in SpokenMatch.match(d.text).map { $0.sure(d.sure, people: people) } ?? false }
        l.words = { [weak self] t in DispatchQueue.main.async { if let self, self.turn == mine { self.words(t) } } }
        listener = l
        var down: Resampler?, told = false // only touched on the ears' queue
        input.installTap(onBus: 0, bufferSize: 1024, format: nil) { [weak self] buffer, _ in
            guard let channels = buffer.floatChannelData, buffer.frameLength > 0 else { return }
            let n = Int(buffer.frameLength), count = Int(buffer.format.channelCount), rate = buffer.format.sampleRate
            var mono = [Float](UnsafeBufferPointer(start: channels[0], count: n))
            // Some microphones have several channels, and not the first of them has to be the one with the voice.
            if count > 1, !buffer.format.isInterleaved {
                for c in 1..<count { for i in 0..<n where abs(channels[c][i]) > abs(mono[i]) { mono[i] = channels[c][i] } }
            }
            self?.loudness(buffer)
            ears.async {
                if down == nil { down = Resampler(from: rate) }
                l.feed(down!.add(mono))
                if l.over && !told { told = true; DispatchQueue.main.async { if let self, self.turn == mine { self.finish() } } }
            }
        }
        e.prepare()
        do { try e.start() } catch { input.removeTap(onBus: 0); listener = nil; return ended(.failed("The microphone didn't open")) }
        (engine, text, closing) = (e, "", false)
        // The model loads while the person already speaks.
        Whisperer.use { ok in ears.async { l.ready = ok } }
        // Should the microphone never give anything.
        let w = DispatchWorkItem { [weak self] in self?.finish() }
        end = w; DispatchQueue.main.asyncAfter(deadline: .now() + Utterance.longest + 1, execute: w)
    }

    private func conclude(_ l: Listener) {
        let mine = turn
        thought()
        // Should the model never answer.
        let slow = DispatchWorkItem { [weak self] in self?.over(.failed("That took too long. Try again")) }
        last = slow; DispatchQueue.main.asyncAfter(deadline: .now() + 30, execute: slow)
        ears.async { [weak self] in
            l.finish { made in
                let sound = made == nil ? l.all : []
                DispatchQueue.main.async {
                    guard let self, self.turn == mine else { return }
                    if let made { self.over(.heard(made.text, sure: made.sure)) } else { self.instead(sound) }
                }
            }
        }
    }

    /// Whisper couldn't run after all: what was said goes to macOS' recognizer, if it may be used.
    private func instead(_ sound: [Float]) {
        let sorry = "The better recognizer didn't work on this Mac. Try again"
        guard SFSpeechRecognizer.authorizationStatus() == .authorized, Self.appleMissing == nil, let r = Self.make(), r.isAvailable, !sound.isEmpty,
              let format = AVAudioFormat(commonFormat: .pcmFormatFloat32, sampleRate: Double(Resampler.rate), channels: 1, interleaved: false),
              let buffer = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: AVAudioFrameCount(sound.count)), let to = buffer.floatChannelData?[0] else { return over(.failed(sorry)) }
        sound.withUnsafeBufferPointer { if let from = $0.baseAddress { to.update(from: from, count: $0.count) } }
        buffer.frameLength = AVAudioFrameCount(sound.count)
        let q = SFSpeechAudioBufferRecognitionRequest()
        q.requiresOnDeviceRecognition = true
        q.shouldReportPartialResults = true
        (request, recognizer) = (q, r)
        let mine = turn
        task = r.recognitionTask(with: q) { [weak self] result, error in
            let said = result?.bestTranscription.formattedString, done = result?.isFinal == true, wrong = error as NSError?
            DispatchQueue.main.async { self?.got(mine, said, done, wrong) }
        }
        last?.cancel()
        q.append(buffer); q.endAudio()
        let w = DispatchWorkItem { [weak self] in if let self { self.over(.heard(self.text, sure: 1)) } }
        last = w; DispatchQueue.main.asyncAfter(deadline: .now() + 8, execute: w)
    }
    #endif

    private func got(_ mine: Int, _ said: String?, _ done: Bool, _ error: NSError?) {
        guard mine == turn else { return }
        if let said, !said.isEmpty, said != text {
            text = said; words(said)
            if !closing { wait(whole(said) ? Self.after : Self.quiet) }
        }
        if done { return over(.heard(text, sure: 1)) }
        if let error {
            // Something was understood already, or simply nothing was said.
            if !text.isEmpty || closing || error.code == 1110 || error.code == 203 { return over(.heard(text, sure: 1)) }
            over(.failed(Self.say(error)))
        }
    }
    private static func say(_ e: NSError) -> String {
        let t = e.localizedDescription
        if t.localizedCaseInsensitiveContains("dictation") || e.code == 201 { return "Switch on Dictation in System Settings, under Keyboard" }
        if t.localizedCaseInsensitiveContains("asset") || e.code == 102 { return "English for Dictation isn't downloaded yet. Switch on Dictation under Keyboard and give it a moment" }
        return "Speech recognition stopped: \(t)"
    }
    private func wait(_ s: Double) {
        pause?.cancel()
        let w = DispatchWorkItem { [weak self] in self?.finish() }
        pause = w; DispatchQueue.main.asyncAfter(deadline: .now() + s, execute: w)
    }

    /// Closes the microphone and gives what was heard, a moment later at the latest.
    func finish() {
        guard engine != nil, !closing else { return }
        closing = true; pause?.cancel(); end?.cancel()
        closeMic()
        #if !FACEONLY
        if let l = listener { return conclude(l) }
        #endif
        request?.endAudio()
        let w = DispatchWorkItem { [weak self] in if let self { self.over(.heard(self.text, sure: 1)) } }
        last = w; DispatchQueue.main.asyncAfter(deadline: .now() + 1, execute: w)
    }
    /// Closes the microphone and says nothing.
    func cancel() { stop() }

    private func closeMic() {
        engine?.inputNode.removeTap(onBus: 0)
        engine?.stop()
        level(0)
    }
    private func stop() {
        turn += 1
        pause?.cancel(); end?.cancel(); last?.cancel()
        if engine != nil, !closing { closeMic() }
        task?.cancel()
        #if !FACEONLY
        if listener != nil { listener = nil; Whisperer.done() }
        #endif
        (engine, request, task, recognizer, pause, end, last, closing) = (nil, nil, nil, nil, nil, nil, nil, false)
    }
    private func over(_ e: End) { stop(); ended(e) }
}
