import AVFoundation
import Speech

/// Hears one command with macOS' own speech recognition, on this Mac only. The microphone is open from `start` until
/// `finish` or `cancel`, and never otherwise. Everything here happens on the main thread, except the taking of the sound.
final class SpokenEar {
    enum End {
        /// What was heard, which may be nothing.
        case heard(String)
        case failed(String)
    }
    /// The longest it listens, how long it waits while nothing new is said, and how long after a whole command.
    static let most = 10.0, quiet = 4.0, after = 1.2

    var words: (String) -> Void = { _ in }, level: (Double) -> Void = { _ in }, ended: (End) -> Void = { _ in }
    /// Whether what's heard so far is a whole command, so that nobody has to wait.
    var whole: (String) -> Bool = { _ in false }

    private var engine: AVAudioEngine?, request: SFSpeechAudioBufferRecognitionRequest?, task: SFSpeechRecognitionTask?
    private var recognizer: SFSpeechRecognizer?
    private var text = "", turn = 0, closing = false
    private var pause: DispatchWorkItem?, end: DispatchWorkItem?, last: DispatchWorkItem?

    /// English first: the person's own English if they have one, otherwise American.
    static func make() -> SFSpeechRecognizer? {
        let mine = Locale.preferredLanguages.first { $0.hasPrefix("en") }
        return mine.flatMap { SFSpeechRecognizer(locale: Locale(identifier: $0)) } ?? SFSpeechRecognizer(locale: Locale(identifier: "en-US"))
    }
    /// Why it can't work on this Mac, or nil. Looking asks nobody for anything.
    static var missing: String? {
        guard let r = make() else { return "This Mac has no speech recognition for English" }
        return r.supportsOnDeviceRecognition ? nil : "This Mac can't recognize speech by itself. Switch on Dictation in System Settings, under Keyboard, and let it download English"
    }

    /// Both permissions have to be there already. `hints` are words it should expect, such as the names of people.
    func start(_ hints: [String]) {
        stop()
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
            guard let samples = buffer.floatChannelData?[0], buffer.frameLength > 0 else { return }
            var sum: Float = 0
            for i in 0..<Int(buffer.frameLength) { sum += samples[i] * samples[i] }
            let loud = Double((sum / Float(buffer.frameLength)).squareRoot())
            DispatchQueue.main.async { self?.level(min(1, loud.squareRoot() * 2.2)) }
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

    private func got(_ mine: Int, _ said: String?, _ done: Bool, _ error: NSError?) {
        guard mine == turn else { return }
        if let said, !said.isEmpty, said != text {
            text = said; words(said)
            if !closing { wait(whole(said) ? Self.after : Self.quiet) }
        }
        if done { return over(.heard(text)) }
        if let error {
            // Something was understood already, or simply nothing was said.
            if !text.isEmpty || closing || error.code == 1110 || error.code == 203 { return over(.heard(text)) }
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
        request?.endAudio()
        let w = DispatchWorkItem { [weak self] in if let self { self.over(.heard(self.text)) } }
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
        (engine, request, task, recognizer, pause, end, last, closing) = (nil, nil, nil, nil, nil, nil, nil, false)
    }
    private func over(_ e: End) { stop(); ended(e) }
}
