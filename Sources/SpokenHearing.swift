import Foundation

// The parts of listening that know nothing about the microphone or about Whisper, so that the tests can run them:
// bringing the sound to 16 kHz, telling where a sentence ends, and what to make of what came out of the model.
// The same numbers as in the Windows app.

/// Any rate to 16 kHz, one channel, with everything above 7.6 kHz filtered off first so that it doesn't fold back.
struct Resampler {
    static let rate = 16000
    private static let half = 24
    private let step: Double, cut: Double, reach: Int
    private var kept: [Float], at: Double

    init(from: Double) {
        step = from / Double(Self.rate)
        cut = min(0.5, 0.475 / step) // of the incoming rate
        reach = Int((Double(Self.half) * max(1, step)).rounded(.up))
        kept = [Float](repeating: 0, count: reach) // quiet before the first sample, so that nothing of it is lost
        at = Double(reach)
    }

    /// Takes what came in and gives what it makes.
    mutating func add(_ samples: [Float]) -> [Float] {
        if step == 1 { return samples }
        kept += samples
        var to: [Float] = []
        while at + Double(reach) < Double(kept.count) {
            let mid = Int(at)
            var sum = 0.0, weight = 0.0
            for i in (mid - reach + 1)...(mid + reach) {
                let x = Double(i) - at, w = x / Double(reach)
                if w <= -1 || w >= 1 { continue }
                let a = 2 * Double.pi * cut * x
                let k = (a == 0 ? 1 : sin(a) / a) * (0.5 + 0.5 * cos(Double.pi * w))
                sum += Double(kept[i]) * k
                weight += k
            }
            to.append(Float(sum / weight))
            at += step
        }
        let gone = Int(at) - reach
        if gone > 0 { kept.removeFirst(min(gone, kept.count)); at -= Double(gone) }
        return to
    }
}

/// Where someone is speaking in a stretch of 16 kHz sound, as (from, to) in samples.
protocol VoiceFinder: AnyObject {
    func find(_ sound: [Float]) -> [(from: Int, to: Int)]
}

/// What the model made of a stretch of sound: its words, the average probability of them from 0 to 1, and how sure it
/// is that nobody said anything.
struct Decoded: Equatable { var text: String, sure: Double, quiet: Double }

/// One sentence, fed with the sound as it comes. It says when the sentence is over: after a pause, a short one once the
/// words so far are already a whole command, and a longer one otherwise so that slow speakers aren't cut off.
final class Utterance {
    static let rate = Resampler.rate
    /// Nothing said for this long at the start, and it stops. The pause that ends a sentence that is already a command,
    /// and one that isn't yet. It never listens longer than the last.
    static let quiet = 5.0, done = 0.8, waiting = 1.6, longest = 15.0
    private static let window = 3.0, lookEvery = 0.1, least = 0.15

    private let finder: VoiceFinder
    private(set) var all: [Float] = []
    private var looked = 0, first = -1
    /// Where the last words end, in samples.
    private(set) var speechEnd = 0
    private(set) var over = false

    init(_ finder: VoiceFinder) { self.finder = finder }

    var seconds: Double { Double(all.count) / Double(Self.rate) }
    var spoke: Bool { first >= 0 }
    /// How long it has been quiet since the last words.
    var pause: Double { spoke ? Double(all.count - speechEnd) / Double(Self.rate) : 0 }

    /// - Parameter complete: The words as far as they have been made out already are a whole command.
    func add(_ sound: [Float], complete: Bool = false) {
        if over { return }
        all += sound
        if Double(all.count - looked) >= Self.lookEvery * Double(Self.rate) { look() }
        if !spoke && seconds >= Self.quiet { over = true }
        else if spoke && pause >= (complete ? Self.done : Self.waiting) { over = true }
        else if seconds >= Self.longest { over = true }
    }

    private func look() {
        looked = all.count
        let from = max(0, all.count - Int(Self.window * Double(Self.rate)))
        var piece = Array(all[from...])
        Self.level(&piece)
        for (a, b) in finder.find(piece) {
            if Double(b - a) < Self.least * Double(Self.rate) { continue }
            if first < 0 { first = from + a }
            speechEnd = max(speechEnd, min(from + b, all.count))
        }
    }

    /// From just before the first word to just after the last, at a level the model likes. Empty if nothing was said.
    func speech() -> [Float] {
        if !spoke { return [] }
        let from = max(0, first - Self.rate * 3 / 10), to = min(all.count, speechEnd + Self.rate * 3 / 10)
        var piece = Array(all[from..<max(from, to)])
        Self.level(&piece)
        return piece
    }

    /// A last look, when the sound stops from outside.
    func finish() {
        if !over && all.count > looked { look() }
        over = true
    }

    /// Takes out a constant offset and brings quiet sound up, at most 30 times, so that a low microphone is heard.
    static func level(_ sound: inout [Float]) {
        if sound.isEmpty { return }
        var mean = 0.0
        for s in sound { mean += Double(s) }
        mean /= Double(sound.count)
        var peak: Float = 0
        for s in sound { peak = max(peak, abs(s - Float(mean))) }
        let by: Float = peak > 0 ? min(30, max(1, 0.7 / peak)) : 1
        for i in sound.indices { sound[i] = (sound[i] - Float(mean)) * by }
    }
}

/// What the model writes when nobody said anything, and what it writes around what was said.
enum Transcript {
    /// Said by the model over noise far more often than by anyone to a computer.
    private static let made: Set<String> = ["", "you", "thank you", "thanks", "thanks for watching", "thank you for watching", "bye", "bye bye", "so", "oh", "uh", "um", "hmm", "okay", "ok", "yeah", "the", "im sorry", "i'm sorry", "please subscribe", "see you next time", "subscribe to my channel"]

    static func clean(_ text: String) -> String {
        var s = text.replacingOccurrences(of: "\\[[^\\]]*\\]|\\([^)]*\\)|\\*[^*]*\\*|\u{266A}[^\u{266A}]*\u{266A}?|<\\|[^>]*\\|>", with: " ", options: .regularExpression)
        s = s.split(whereSeparator: \.isWhitespace).joined(separator: " ").trimmingCharacters(in: CharacterSet(charactersIn: "\" ->"))
        // "Pause the music. Thank you." ends with words that nobody said.
        for tail in [" Thank you.", " Thanks for watching.", " Thank you for watching.", " Bye."] where s.count > tail.count && s.lowercased().hasSuffix(tail.lowercased()) { s.removeLast(tail.count) }
        return s
    }

    /// The words if someone really said them, or nothing.
    static func checked(_ heard: Decoded) -> Decoded {
        let text = clean(heard.text)
        let bare = String(text.lowercased().filter { $0.isLetter || $0.isNumber || $0 == " " || $0 == "'" }).trimmingCharacters(in: .whitespaces)
        let none = made.contains(bare) || heard.quiet > 0.6 && heard.sure < 0.6 || heard.sure < 0.25 || repeats(bare)
        return none ? Decoded(text: "", sure: 0, quiet: heard.quiet) : Decoded(text: text, sure: heard.sure, quiet: heard.quiet)
    }

    /// The same words over and over, which is how the model fails.
    private static func repeats(_ s: String) -> Bool {
        let words = s.split(separator: " ")
        return words.count >= 8 && Set(words).count * 3 <= words.count
    }

    /// What the model is told before it listens, so that it leans towards these words: commands, names of people and apps.
    /// It reads about 220 tokens of it, so it is kept short, and what matters most comes last.
    static func prompt(people: [String], apps: [String]) -> String {
        var seen: Set<String> = []
        let some = apps.filter { $0.count > 2 && $0.count < 24 && $0.allSatisfy { $0.isLetter || $0.isNumber || $0 == " " } && seen.insert($0).inserted }
        // The apps people ask for first; the list of installed ones is in no useful order.
        let liked = ["spotify", "discord", "chrome", "safari", "steam", "firefox", "music", "messages", "notes", "visual studio code", "calculator", "word", "excel", "whatsapp", "telegram", "roblox", "minecraft", "blender"]
        func likes(_ a: String) -> Bool { liked.contains { a.lowercased().contains($0) } }
        let chosen = Array((some.filter(likes) + some.filter { !likes($0) }).prefix(16))
        var names: [String] = []
        for p in people.map({ $0.trimmingCharacters(in: .whitespaces) }) where !p.isEmpty && !names.contains(p) && names.count < 20 { names.append(p) }
        // Over noise it may write down the last thing it was told, so the list ends with what does nothing.
        var text = "Voice commands."
        for name in names.prefix(8) { text += " Call " + name + "." }
        if !chosen.isEmpty { text += " Open " + chosen.prefix(10).joined(separator: ", ") + "." }
        text += " Play, pause, resume my music, skip this song, previous song, shuffle, volume up, mute, unmute, brightness down, mute my mic, set a timer, stop the timer, what's on my calendar, will it rain, copy what I copied, turn off Wi-Fi, airplane mode, keep awake, focus mode, take a screenshot, record the screen, lock, open notch, show desktop, deafen, never mind."
        return text
    }
}

/// One sentence on its way from sound to words. Sound goes in as it comes from the microphone, also while the model is
/// still loading. The words are made out already at each pause, so that they show early and the end comes sooner.
/// Everything here happens on one queue; `transcribe` answers on that queue too.
final class Listener {
    /// A pause this long is worth a try at the whole sentence.
    private static let tryAfter = 0.35, againAfter = 1.3

    private let said: Utterance
    /// Whether the model is loaded: nil while it's on its way, false if it can't be used.
    var ready: Bool? {
        didSet {
            guard let ready, let f = waiting else { return }
            waiting = nil
            if ready { last(f, tried: false) } else { f(nil) }
        }
    }
    private let transcribe: ([Float], @escaping (Decoded?) -> Void) -> Void
    private let isCommand: (String) -> Bool
    /// One slower, closer reading of a short sentence that gave nothing that can be done.
    var again: (([Float], @escaping (Decoded?) -> Void) -> Void)?
    var good: (Decoded) -> Bool = { _ in true }
    /// The words as far as they are made out.
    var words: (String) -> Void = { _ in }
    private var busy = false
    /// Where the speech ended that the running or last try was given, and whether it was at a pause.
    private var jobEnd = -1, jobAtPause = false
    private var last: Decoded?, lastEnd = -1, completeEnd = -1, tried = 0.0
    private var waiting: ((Decoded?) -> Void)?

    init(_ finder: VoiceFinder, transcribe: @escaping ([Float], @escaping (Decoded?) -> Void) -> Void, isCommand: @escaping (String) -> Bool) {
        said = Utterance(finder); self.transcribe = transcribe; self.isCommand = isCommand
    }

    var over: Bool { said.over }
    var spoke: Bool { said.spoke }
    /// The sound as it came, at 16 kHz.
    var all: [Float] { said.all }

    func feed(_ sound: [Float]) {
        said.add(sound, complete: completeEnd >= 0 && completeEnd == said.speechEnd)
        if said.over || busy || !said.spoke || ready != true { return }
        let pause = said.pause >= Self.tryAfter
        if pause ? jobAtPause && jobEnd == said.speechEnd : said.seconds - tried < Self.againAfter { return }
        start(pause)
    }

    private func start(_ atPause: Bool) {
        let piece = said.speech()
        (jobEnd, jobAtPause, tried, busy) = (said.speechEnd, atPause, said.seconds, true)
        transcribe(piece) { [weak self] made in self?.collect(made) }
    }

    private func collect(_ made: Decoded?) {
        busy = false
        if let made {
            let sure = Transcript.checked(made)
            if jobAtPause { (last, lastEnd) = (made, jobEnd) }
            if !sure.text.isEmpty {
                words(sure.text)
                // Only a whole command ends it early, and only if nothing has been said since.
                if jobAtPause && isCommand(sure.text) { completeEnd = jobEnd }
            }
        }
        if let f = waiting { waiting = nil; last(f, tried: jobAtPause && jobEnd == said.speechEnd) }
    }

    /// The sentence, once the sound is over. Empty words if nobody said anything, nil if the model couldn't run.
    func finish(_ done: @escaping (Decoded?) -> Void) {
        said.finish()
        if !said.spoke { return done(Decoded(text: "", sure: 0, quiet: 1)) }
        if ready == false { return done(nil) }
        let end: (Decoded?) -> Void = { [self] made in closer(made, done) }
        if ready == nil || busy { waiting = end; return }
        last(end, tried: false)
    }

    private func closer(_ made: Decoded?, _ done: @escaping (Decoded?) -> Void) {
        guard let made, let again else { return done(made) }
        let piece = said.speech()
        if piece.count >= 8 * Resampler.rate || !made.text.isEmpty && good(made) { return done(made) }
        again(piece) { [self] second in
            if let second = second.map(Transcript.checked), !second.text.isEmpty, good(second) { words(second.text); return done(second) }
            done(made)
        }
    }

    private func last(_ done: @escaping (Decoded?) -> Void, tried: Bool) {
        if let l = last, lastEnd == said.speechEnd { return done(Transcript.checked(l)) }
        if tried { return done(nil) }
        waiting = done
        start(true)
    }
}
