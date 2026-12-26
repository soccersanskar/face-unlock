import AppKit
import SwiftUI

// MARK: Stopwatch

/// Counts up, with rounds.
final class Lapse: ObservableObject {
    @Published private(set) var since: Date?
    @Published private(set) var before = 0.0
    @Published private(set) var rounds: [Double] = []
    var running: Bool { since != nil }
    var active: Bool { running || before > 0 }
    func time(_ now: Date = Date()) -> Double { before + max(0, since.map { now.timeIntervalSince($0) } ?? 0) }
    func toggle(_ now: Date = Date()) { if running { before = time(now); since = nil } else { since = now } }
    func reset() { (since, before, rounds) = (nil, 0, []) }
    func round(_ now: Date = Date()) { if rounds.count < 99 { rounds.append(time(now)) } }
    static func text(_ s: Double, fine: Bool = false) -> String {
        let n = Int(s), whole = n >= 3600 ? String(format: "%d:%02d:%02d", n / 3600, n / 60 % 60, n % 60) : String(format: "%d:%02d", n / 60, n % 60)
        return fine ? whole + String(format: ".%d", Int(s * 10) % 10) : whole
    }
}

// MARK: Reminders

struct Reminder: Codable, Identifiable, Equatable {
    var id = UUID()
    var text: String, at: Date
    /// It has popped up. It stays in the list until it's ticked off.
    var said = false

    static let most = 20
    /// The times to choose from when none is written down.
    static let choices = ["10 min", "30 min", "1 hour", "Tonight", "Tomorrow"]
    static func chosen(_ i: Int, _ now: Date, _ c: Calendar = .current) -> Date {
        let day = c.startOfDay(for: now)
        switch i {
        case 0: return now.addingTimeInterval(600)
        case 1: return now.addingTimeInterval(1800)
        case 2: return now.addingTimeInterval(3600)
        case 3: return c.component(.hour, from: now) < 19 ? clock(day, 19, 0, c) : now.addingTimeInterval(7200)
        default: return clock(c.date(byAdding: .day, value: 1, to: day)!, 9, 0, c)
        }
    }
    private static func clock(_ day: Date, _ h: Int, _ m: Int, _ c: Calendar) -> Date {
        // 24 is the end of that day.
        let d = h >= 24 ? c.date(byAdding: .day, value: 1, to: day)! : day
        return c.date(bySettingHour: h % 24, minute: m, second: 0, of: d) ?? d
    }

    /// Finds the time in something like "call home at 5" or "pizza in 20 minutes", and takes it out of the text.
    static func read(_ typed: String, _ now: Date, _ c: Calendar = .current) -> (text: String, at: Date?) {
        var text = typed.trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: "^remind me (to|about|of) ", with: "", options: [.regularExpression, .caseInsensitive])
        func find(_ p: String) -> [(all: Range<String.Index>, parts: [String?])] {
            guard let r = try? NSRegularExpression(pattern: p, options: .caseInsensitive) else { return [] }
            return r.matches(in: text, range: NSRange(text.startIndex..., in: text)).compactMap { m in
                guard let all = Range(m.range, in: text) else { return nil }
                return (all, (1..<m.numberOfRanges).map { Range(m.range(at: $0), in: text).map { text[$0].lowercased() } })
            }
        }
        var at: Date?
        if let f = find("\\bin ([0-9]{1,3}|half an|an?) ?(minutes?|mins?|hours?|hrs?|days?|[mhd])\\b").first {
            let w = f.parts[0] ?? "", n = w == "half an" ? 0.5 : w == "a" || w == "an" ? 1 : Double(w) ?? 1, u = f.parts[1]?.first
            at = u == "d" ? c.date(byAdding: .day, value: Int(n.rounded(.up)), to: now) : now.addingTimeInterval(n * (u == "m" ? 60 : 3600))
            text.removeSubrange(f.all)
        } else {
            var days = 0, evening = false
            if let f = find("\\b(tomorrow|tonight|this evening)\\b").first {
                if f.parts[0] == "tomorrow" { days = 1 } else { evening = true }
                at = chosen(days == 1 ? 4 : 3, now, c)
                text.removeSubrange(f.all)
            }
            // A number alone could be anything, so it takes a word before it, a colon, or am or pm after it.
            if let f = find("\\b(at )?([0-9]{1,2})(?::([0-5][0-9]))? ?([ap]\\.?m\\b\\.?)?(?![0-9:])").first(where: { $0.parts[0] != nil || $0.parts[2] != nil || $0.parts[3] != nil }),
               var h = f.parts[1].flatMap({ Int($0) }), h <= 23, f.parts[3] == nil || (1...12).contains(h) {
                let m = f.parts[2].flatMap { Int($0) } ?? 0
                var half = false // whether it could mean morning and evening
                if let p = f.parts[3] { h = h % 12 + (p.hasPrefix("p") ? 12 : 0) }
                else if evening, h <= 12 { h += 12 }
                else if days == 1, h > 0, h < 7 { h += 12 }
                else { half = h > 0 && h <= 12 && days == 0 && !evening }
                let day = c.date(byAdding: .day, value: days, to: c.startOfDay(for: now))!
                var when = clock(day, h, m, c)
                if days == 0, when <= now {
                    let later = clock(day, h + 12, m, c)
                    if half, later > now, h < 12 { when = later }
                    else { when = clock(c.date(byAdding: .day, value: 1, to: day)!, half && h < 7 ? h + 12 : h, m, c) } // few people mean the night
                }
                at = when
                text.removeSubrange(f.all)
            }
        }
        text = text.replacingOccurrences(of: "\\s+", with: " ", options: .regularExpression).trimmingCharacters(in: CharacterSet(charactersIn: " ,.-"))
        if at != nil { text = text.replacingOccurrences(of: " (at|on|in)$", with: "", options: [.regularExpression, .caseInsensitive]) }
        return (text.isEmpty ? "Reminder" : text.prefix(1).uppercased() + text.dropFirst(), at)
    }

    /// Its time in a few words.
    func when(_ now: Date) -> String { at <= now ? "Now" : Words.moment(at, now) }
}

final class Reminders: ObservableObject {
    @Published private(set) var list: [Reminder] = []
    var due: ((Reminder) -> Void)?
    /// Whether nobody could see it now.
    var hidden: () -> Bool = { false }
    private var alarm: Timer?
    private let store: UserDefaults?

    init(_ store: UserDefaults? = .standard) {
        self.store = store
        if let d = store?.data(forKey: "reminders"), let l = try? JSONDecoder().decode([Reminder].self, from: d) { list = l }
    }
    func start() {
        look()
        // A timer sleeps along with the Mac.
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: .main) { [weak self] _ in self?.look() }
    }
    /// Returns what went wrong, or nil.
    func add(_ typed: String, at: Date? = nil, _ now: Date = Date()) -> String? {
        let r = Reminder.read(typed, now)
        guard let when = at ?? r.at else { return "Say when, like \u{201C}at 5\u{201D}" }
        guard list.count < Reminder.most else { return "Tick one off first" }
        list.append(Reminder(text: String(r.text.prefix(200)), at: when)); list.sort { $0.at < $1.at }
        save(); look()
        return nil
    }
    func remove(_ r: Reminder) {
        guard let was = list.first(where: { $0.id == r.id }) else { return }
        list.removeAll { $0.id == r.id }; save(); look()
        Undo.shared.keep(.reminders) { [weak self] in
            guard let self, !self.list.contains(where: { $0.id == was.id }) else { return }
            self.list.append(was); self.list.sort { $0.at < $1.at }
            self.save(); self.look()
        }
    }
    func look(_ now: Date = Date()) {
        alarm?.invalidate(); alarm = nil
        if !hidden(), let i = list.firstIndex(where: { !$0.said && $0.at <= now }) { list[i].said = true; save(); due?(list[i]) }
        guard let next = list.first(where: { !$0.said }) else { return }
        // Several at once come one after the other.
        let t = Timer(timeInterval: max(9, next.at.timeIntervalSince(now)), repeats: false) { [weak self] _ in self?.look() }
        if next.at > now { t.fireDate = next.at }
        RunLoop.main.add(t, forMode: .common); alarm = t
    }
    private func save() { if let d = try? JSONEncoder().encode(list) { store?.set(d, forKey: "reminders") } }
    /// For pictures of the screens.
    func pretend(_ l: [Reminder]) { list = l }
}

// MARK: Note

/// Something to jot down. It's kept as plain text, a moment after the last key.
final class Note: ObservableObject {
    @Published var text = "" { didSet { if loaded, text != oldValue { later(); if text.isEmpty { cleared(oldValue) } } } }
    static var file: URL { Store.folder.appendingPathComponent("note.txt") }
    private var loaded = false, waiting: DispatchWorkItem?

    func load() { if !loaded { text = (try? String(contentsOf: Self.file, encoding: .utf8)) ?? ""; loaded = true } }
    /// All of it went at once. Taken back, it comes before what was written since.
    private func cleared(_ old: String) {
        guard old.count > 1, !old.allSatisfy(\.isWhitespace) else { return }
        Undo.shared.keep(.note) { [weak self] in guard let self else { return }; self.text = self.text.isEmpty ? old : old + "\n" + self.text }
    }
    private func later() {
        waiting?.cancel()
        let w = DispatchWorkItem { [weak self] in self?.save() }
        waiting = w
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.6, execute: w)
    }
    func save() {
        guard loaded, waiting != nil else { return }
        waiting?.cancel(); waiting = nil
        do { try Data(text.utf8).write(to: Self.file, options: .atomic) } catch { Log.add("Couldn't save the note") }
    }
}
