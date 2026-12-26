import AppKit

/// The sounds of the notch, worked out here instead of kept in files. They're short and quiet, and fade in and out.
/// The sounds of other apps' notifications belong to macOS, which lets no app change them.
enum Chime {
    enum Kind { case good, bad }
    static let tones = ["Soft", "Glass", "Drop", "Mac's own", "None", "Chime"]
    static let macs = 3, none = 4, order = [0, 1, 2, 5, 3, 4]
    private static var made: [String: Data] = [:], playing: NSSound?

    static func play(_ k: Kind, tone: Int = Prefs.tone, loud: Int = Prefs.loud) {
        if tone == none || loud <= 0 { return }
        let s: NSSound?
        if tone == macs || !tones.indices.contains(tone) { s = NSSound(named: k == .good ? "Glass" : "Basso") } else {
            let key = "\(tone) \(k)", d = made[key] ?? wave(notes(tone, k))
            made[key] = d
            s = NSSound(data: d)
        }
        s?.volume = volume(loud)
        playing?.stop(); playing = s
        s?.play()
    }
    /// Ears hear steps, not sums, so half of the slider is a quarter of the strength.
    static func volume(_ loud: Int) -> Float { let x = Float(max(0, min(100, loud))) / 100; return x * x }
    /// A timer is always heard.
    static func ring() { play(.good, tone: Prefs.tone == none ? 0 : Prefs.tone, loud: max(40, Prefs.loud)) }

    struct Note { var at: Double, pitch: Double, length: Double, loud: Double, over: [(Double, Double)], slide = 1.0 }
    private static func notes(_ tone: Int, _ k: Kind) -> [Note] {
        // Up for good news, down for bad.
        let pair = k == .good ? (587.33, 880.0) : (523.25, 392.0)
        switch tone {
        case 0: return [Note(at: 0, pitch: pair.0, length: 0.55, loud: 0.3, over: [(2, 0.12)]), Note(at: 0.13, pitch: pair.1, length: 0.8, loud: 0.26, over: [(2, 0.08)])]
        case 1: return [Note(at: 0, pitch: pair.0 * 2, length: 0.9, loud: 0.17, over: [(2.76, 0.25), (5.4, 0.08)]), Note(at: 0.1, pitch: pair.1 * 2, length: 1.2, loud: 0.15, over: [(2.76, 0.2), (5.4, 0.06)])]
        case 5:
            // Three bells upwards, or two down.
            let l = k == .good ? [659.26, 830.61, 987.77] : [493.88, 369.99]
            return l.enumerated().map { i, p in Note(at: Double(i) * 0.09, pitch: p, length: 0.7 + Double(i) * 0.2, loud: 0.2, over: [(2, 0.14), (3, 0.05)]) }
        default: return [Note(at: 0, pitch: pair.0 * 0.9, length: 0.16, loud: 0.34, over: [], slide: 1.5), Note(at: 0.14, pitch: pair.1 * 0.9, length: 0.22, loud: 0.3, over: [], slide: 1.4)]
        }
    }

    /// For the tests.
    static func sample(_ tone: Int, _ k: Kind) -> (sound: NSSound?, loudest: Double) {
        let d = wave(notes(tone, k)), most = d.dropFirst(44).withUnsafeBytes { b in stride(from: 0, to: b.count - 1, by: 2).map { abs(Int(b.loadUnaligned(fromByteOffset: $0, as: Int16.self))) }.max() ?? 0 }
        return (NSSound(data: d), Double(most) / 32_767)
    }

    /// A sound file in memory, with one channel and 16 bits.
    static func wave(_ notes: [Note]) -> Data {
        let rate = 44_100.0, end = notes.map { $0.at + $0.length }.max() ?? 0
        var x = [Double](repeating: 0, count: Int(end * rate) + 1)
        for n in notes {
            let first = Int(n.at * rate), all = Int(n.length * rate)
            for (over, loud) in [(1.0, 1.0)] + n.over {
                var turn = 0.0
                for i in 0..<all where first + i < x.count {
                    let t = Double(i) / rate, part = t / n.length
                    turn += 2 * .pi * n.pitch * over * (1 + (n.slide - 1) * part) / rate
                    // Higher parts die away sooner, like in a real bell.
                    let start = min(1.0, t / 0.006), end = min(1.0, (1 - part) / 0.08), fade = start * end * exp(-part * (3.25 + 1.75 * over))
                    x[first + i] += sin(turn) * fade * n.loud * loud
                }
            }
        }
        var d = Data()
        func put<T: FixedWidthInteger>(_ v: T) { withUnsafeBytes(of: v.littleEndian) { d.append(contentsOf: $0) } }
        let bytes = UInt32(x.count * 2)
        d.append(Data("RIFF".utf8)); put(36 + bytes); d.append(Data("WAVEfmt ".utf8)); put(UInt32(16)); put(UInt16(1)); put(UInt16(1))
        put(UInt32(rate)); put(UInt32(rate) * 2); put(UInt16(2)); put(UInt16(16)); d.append(Data("data".utf8)); put(bytes)
        for v in x { put(Int16(max(-1, min(1, v)) * 32_767)) }
        return d
    }
}
