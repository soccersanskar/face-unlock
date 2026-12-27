import Foundation

/// Something worth knowing half an hour before it happens: the sun coming or going, and what's in the calendar.
struct Ahead: Equatable {
    /// Each one is said once. An event has one of these for every reminder it has.
    var id: String, at: Date, kind: Kind
    enum Kind: Equatable { case sun(Sun.Turn), meeting(Meeting) }

    static let before = 1800.0
    /// A calendar's own reminder may come this much later, when something was in the way. After that it's old.
    static let late = 600.0
    /// The heads-up half an hour before stays good until this close to the moment, because it says how long is really left.
    static let last = 60.0

    /// What should be said now, and everything that counts as said with it.
    static func due(_ meetings: [Meeting], _ sun: [(turn: Sun.Turn, at: Date)], _ now: Date, told: Set<String>) -> [(say: Ahead, ids: [String])] {
        var l: [(say: Ahead, ids: [String])] = []
        for m in meetings {
            let left = m.start.timeIntervalSince(now)
            if left <= 5 {
                let id = "start " + m.id
                if left > -120, !told.contains(id) { l.append((Ahead(id: id, at: m.start, kind: .meeting(m)), [id])) }
                continue
            }
            // Several that wait at the same time are one, because they'd all say the same.
            let waiting: [Double] = Array(Set(m.alarms + [before])).filter { (a: Double) -> Bool in a >= 60 && left <= a && left > (a == before ? last : a - late) }
            let names: [String] = waiting.map { (a: Double) -> String in "\(Int(a)) \(m.id)" }
            let ids: [String] = names.filter { !told.contains($0) }
            if let first = ids.first { l.append((Ahead(id: first, at: m.start, kind: .meeting(m)), ids)) }
        }
        for s in sun {
            let left = s.at.timeIntervalSince(now), id = "\(s.turn.rawValue) \(Int(s.at.timeIntervalSince1970 / 43_200))"
            if left <= before, left > last, !told.contains(id) { l.append((Ahead(id: id, at: s.at, kind: .sun(s.turn)), [id])) }
        }
        return l
    }

    /// Why a heads-up that's switched on can never come. `page` is where it's put right.
    struct Block: Equatable { var id: String, title: String, text: String, page: Page }

    /// `refused` means this Mac's calendars are switched on here, but macOS doesn't give them out.
    static func blocked(meetings: Bool, connected: Bool, signedOut: Bool, refused: Bool, sun: Bool, town: Bool) -> [Block] {
        var l: [Block] = []
        if meetings {
            if signedOut { l.append(Block(id: "google", title: "No calendar reminders", text: "Google signed you out. Point here to sign in again.", page: .calendar)) }
            else if refused { l.append(Block(id: "access", title: "No calendar reminders", text: "macOS doesn\u{2019}t let FaceNotch read your calendars. Allow it in System Settings, under Privacy, Calendars.", page: .calendar)) }
            else if !connected { l.append(Block(id: "calendar", title: "No calendar reminders", text: "No calendar is connected. Point here to connect one.", page: .calendar)) }
        }
        if sun, !town { l.append(Block(id: "town", title: "No sunrise or sunset heads-ups", text: "Your town isn\u{2019}t set. Point here to choose it.", page: .weather)) }
        return l
    }

    /// "in 28 min", "in 2 h 10 min"
    static func left(_ at: Date, _ now: Date) -> String {
        let n = max(1, Int((at.timeIntervalSince(now) / 60).rounded(.up)))
        return n < 60 ? "in \(n) min" : n % 60 == 0 ? "in \(n / 60) h" : "in \(n / 60) h \(n % 60) min"
    }
}
extension Sun.Turn {
    var name: String { rawValue.prefix(1).uppercased() + rawValue.dropFirst() }
    /// Half a sun over a line, with an arrow up or down.
    var symbol: String { self == .dawn || self == .sunrise ? "sunrise.fill" : "sunset.fill" }
}
extension Sun {
    /// Today's and tomorrow's.
    static func soon(_ s: Spot, _ now: Date) -> [(turn: Turn, at: Date)] {
        [0.0, 86_400].flatMap { times(s.lat, s.lon, now.addingTimeInterval($0), zone: s.time) }.filter { $0.at > now }.sorted { $0.at < $1.at }
    }
}
