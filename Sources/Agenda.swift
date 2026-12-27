import AppKit
import EventKit
import SwiftUI

/// Something in the calendar.
struct Meeting: Identifiable, Equatable {
    var id: String { "\(title) \(start.timeIntervalSince1970)" }
    var title: String, start: Date, end: Date, link: URL?
    /// The reminders it has in the calendar itself, in seconds before it starts. Those by mail aren't meant.
    var alarms: [Double] = []
    /// The color of its calendar, where that's known.
    var tint: Int?

    /// Only the meeting services themselves, so a click never opens just any link that someone put in an invitation.
    static func room(_ texts: [String?]) -> URL? {
        let p = "https://(?:meet\\.google\\.com|(?:[\\w-]+\\.)*zoom\\.us|teams\\.microsoft\\.com|teams\\.live\\.com|(?:[\\w-]+\\.)*webex\\.com|whereby\\.com|meet\\.jit\\.si)/[^\\s\"'<>\\\\]+"
        for t in texts { if let t, let r = t.range(of: p, options: [.regularExpression, .caseInsensitive]) { return URL(string: t[r].replacingOccurrences(of: "&amp;", with: "&")) } }
        return nil
    }
    /// "now", "in 12 min", "14:00" or "Fri 14:00".
    func when(_ now: Date) -> String {
        let left = start.timeIntervalSince(now)
        return left <= 0 ? "now" : left < 3600 ? "in \(Int((left / 60).rounded(.up))) min" : Words.moment(start, now)
    }
}

/// Reads the file that Google Calendar and most others give out at a calendar's private address.
enum Ical {
    struct Line { var name: String, with: [String: String], value: String }

    /// The address if it can be one.
    static func address(_ typed: String) -> URL? {
        var t = typed.trimmingCharacters(in: .whitespacesAndNewlines)
        if t.lowercased().hasPrefix("webcal://") { t = "https" + t.dropFirst(6) }
        guard t.count < 2000, let u = URL(string: t), u.scheme?.lowercased() == "https", u.host != nil, u.path.lowercased().contains(".ics") else { return nil }
        return u
    }

    /// What is going on or starts within a week. Whole days, such as birthdays, are left out. Nil if it isn't a calendar.
    static func read(_ text: String, _ now: Date) -> [Meeting]? {
        guard text.contains("BEGIN:VCALENDAR") else { return nil }
        var events: [[Line]] = [], one: [Line]?, inner = 0, alarm: [Line]?
        for l in lines(text) {
            if l.name == "BEGIN" { if l.value == "VEVENT" { one = [] } else if one != nil { inner += 1; if l.value == "VALARM" { alarm = [] } }; continue }
            if l.name == "END" { if l.value == "VEVENT" { if let o = one { events.append(o) }; one = nil; inner = 0 } else if one != nil {
                    inner -= 1
                    if l.value == "VALARM" { if let a = alarm, value(a, "ACTION")?.uppercased() != "EMAIL", let t = a.first(where: { $0.name == "TRIGGER" }) { one?.append(Line(name: "ALARM", with: t.with, value: t.value)) }; alarm = nil }
                }; continue }
            if inner == 0 { one?.append(l) } else { alarm?.append(l) }
        }
        // One meeting of a series that was moved or called off has its own entry.
        var moved: Set<String> = []
        for e in events { if let r = e.first(where: { $0.name == "RECURRENCE-ID" }), let d = date(r)?.at, let id = value(e, "UID") { moved.insert("\(id) \(d.timeIntervalSince1970)") } }
        var found: [Meeting] = []
        for e in events {
            guard let first = e.first(where: { $0.name == "DTSTART" }), let start = date(first), !start.whole, value(e, "STATUS")?.uppercased() != "CANCELLED" else { continue }
            let length: Double
            if let l = e.first(where: { $0.name == "DTEND" }), let d = date(l) { length = max(0, d.at.timeIntervalSince(start.at)) } else { length = value(e, "DURATION").map(seconds) ?? 1800 }
            let own = e.contains { $0.name == "RECURRENCE-ID" }, id = value(e, "UID") ?? ""
            var starts = [start.at]
            if !own, let rule = value(e, "RRULE") {
                let not = Set(e.filter { $0.name == "EXDATE" }.flatMap { l in l.value.split(separator: ",").compactMap { date(Line(name: "", with: l.with, value: String($0)))?.at } })
                starts = Rule(rule, start.zone).starts(start.at, from: now.addingTimeInterval(-86400), to: now.addingTimeInterval(7 * 86400)).filter { !not.contains($0) && !moved.contains("\(id) \($0.timeIntervalSince1970)") }
            }
            let title = clean(value(e, "SUMMARY") ?? ""), link = Meeting.room([value(e, "X-GOOGLE-CONFERENCE"), value(e, "LOCATION").map(clean), value(e, "URL"), value(e, "DESCRIPTION").map(clean)])
            // Before the start, or before the end, or at a certain time.
            let alarms: [Double] = e.filter { $0.name == "ALARM" }.compactMap { l in
                if l.with["VALUE"]?.uppercased() == "DATE-TIME" { return date(l).map { start.at.timeIntervalSince($0.at) } }
                let n = seconds(l.value) * (l.value.hasPrefix("-") ? 1 : -1)
                return l.with["RELATED"]?.uppercased() == "END" ? n - length : n
            }.filter { $0 > 0 }
            for s in starts where s.addingTimeInterval(length) > now && s < now.addingTimeInterval(7 * 86400) { found.append(Meeting(title: title.isEmpty ? "Busy" : title, start: s, end: s.addingTimeInterval(length), link: link, alarms: alarms)) }
        }
        return Array(found.sorted { $0.start < $1.start }.prefix(20))
    }

    private static func value(_ e: [Line], _ n: String) -> String? { e.first { $0.name == n }?.value }
    private static func clean(_ s: String) -> String { s.replacingOccurrences(of: "\\n", with: " ").replacingOccurrences(of: "\\N", with: " ").replacingOccurrences(of: "\\,", with: ",").replacingOccurrences(of: "\\;", with: ";").replacingOccurrences(of: "\\\\", with: "\\").trimmingCharacters(in: .whitespacesAndNewlines) }

    static func lines(_ text: String) -> [Line] {
        let flat = text.replacingOccurrences(of: "\r\n", with: "\n").replacingOccurrences(of: "\n ", with: "").replacingOccurrences(of: "\n\t", with: "")
        return flat.split(separator: "\n").compactMap { l in
            // The first colon that isn't between quotes ends the name.
            var quoted = false, at: Substring.Index?
            for i in l.indices { if l[i] == "\"" { quoted.toggle() } else if l[i] == ":", !quoted { at = i; break } }
            guard let at else { return nil }
            let head = l[..<at].split(separator: ";").map(String.init)
            var with: [String: String] = [:]
            for p in head.dropFirst() { let kv = p.split(separator: "=", maxSplits: 1).map(String.init); if kv.count == 2 { with[kv[0].uppercased()] = kv[1].replacingOccurrences(of: "\"", with: "") } }
            return Line(name: (head.first ?? "").uppercased(), with: with, value: String(l[l.index(after: at)...]).trimmingCharacters(in: .whitespaces))
        }
    }

    static func date(_ l: Line) -> (at: Date, zone: TimeZone, whole: Bool)? {
        // Only plain digits: others count as numbers too, and can't be read as one below.
        let v = l.value.uppercased(), n = v.filter { $0.isASCII && $0.isNumber }
        guard n.count == 8 || n.count == 14, let y = Int(n.prefix(4)), let mo = Int(n.dropFirst(4).prefix(2)), let d = Int(n.dropFirst(6).prefix(2)) else { return nil }
        let zone = v.hasSuffix("Z") ? TimeZone(identifier: "UTC")! : l.with["TZID"].flatMap(place) ?? .current
        var c = Calendar(identifier: .gregorian); c.timeZone = zone
        let t = Array(n.dropFirst(8)), h = t.count == 6 ? Int(String(t[0...1]))! : 0, mi = t.count == 6 ? Int(String(t[2...3]))! : 0
        return c.date(from: DateComponents(year: y, month: mo, day: d, hour: h, minute: mi)).map { ($0, zone, n.count == 8) }
    }
    /// Outlook has its own names for these.
    private static func place(_ id: String) -> TimeZone? {
        let other = ["Pacific Standard Time": "America/Los_Angeles", "Mountain Standard Time": "America/Denver", "Central Standard Time": "America/Chicago", "Eastern Standard Time": "America/New_York", "GMT Standard Time": "Europe/London", "W. Europe Standard Time": "Europe/Berlin", "Romance Standard Time": "Europe/Paris", "India Standard Time": "Asia/Kolkata", "China Standard Time": "Asia/Shanghai", "Tokyo Standard Time": "Asia/Tokyo", "AUS Eastern Standard Time": "Australia/Sydney"]
        return TimeZone(identifier: id) ?? other[id].flatMap { TimeZone(identifier: $0) }
    }
    /// "PT1H30M"
    private static func seconds(_ s: String) -> Double {
        var n = 0.0, all = 0.0, time = false
        for c in s.uppercased() {
            if let d = c.wholeNumberValue { n = n * 10 + Double(d); continue }
            switch c { case "T": time = true; case "W": all += n * 604_800; case "D": all += n * 86400; case "H": all += n * 3600; case "M": all += time ? n * 60 : 0; case "S": all += n; default: break }
            n = 0
        }
        return all
    }

    /// When something that repeats comes round. It asks of each day whether it's one of them, counting in plain day numbers.
    struct Rule {
        private var every = "", step = 1, count: Int?, until: Date?, days: [(nth: Int, day: Int)] = [], dates: [Int] = [], months: [Int] = [], places: [Int] = [], monday = 1
        private let zone: TimeZone
        private static let names = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"]

        init(_ text: String, _ zone: TimeZone) {
            self.zone = zone
            for p in text.uppercased().split(separator: ";") {
                let kv = p.split(separator: "=", maxSplits: 1).map(String.init)
                guard kv.count == 2 else { continue }
                let numbers = kv[1].split(separator: ",").compactMap { Int($0) }
                switch kv[0] {
                case "FREQ": every = kv[1]
                case "INTERVAL": step = max(1, numbers.first ?? 1)
                case "COUNT": count = numbers.first
                case "UNTIL": if let d = Ical.date(Line(name: "", with: ["TZID": zone.identifier], value: kv[1])) { until = d.whole ? d.at.addingTimeInterval(86399) : d.at }
                case "BYDAY": days = kv[1].split(separator: ",").compactMap { w in Self.names.firstIndex(of: String(w.suffix(2))).map { (Int(w.dropLast(2)) ?? 0, $0) } }
                case "BYMONTHDAY": dates = numbers
                case "BYMONTH": months = numbers
                case "BYSETPOS": places = numbers
                case "WKST": monday = Self.names.firstIndex(of: kv[1]) ?? 1
                default: break
                }
            }
        }

        // Days since 1 January 1970, and back.
        static func number(_ y: Int, _ m: Int, _ d: Int) -> Int {
            let y = m <= 2 ? y - 1 : y, era = (y >= 0 ? y : y - 399) / 400, yoe = y - era * 400, doy = (153 * (m + (m > 2 ? -3 : 9)) + 2) / 5 + d - 1
            return era * 146_097 + yoe * 365 + yoe / 4 - yoe / 100 + doy - 719_468
        }
        static func day(_ n: Int) -> (y: Int, m: Int, d: Int) {
            let z = n + 719_468, era = (z >= 0 ? z : z - 146_096) / 146_097, doe = z - era * 146_097, yoe = (doe - doe / 1460 + doe / 36_524 - doe / 146_096) / 365
            let doy = doe - (365 * yoe + yoe / 4 - yoe / 100), mp = (5 * doy + 2) / 153, m = mp < 10 ? mp + 3 : mp - 9
            return (yoe + era * 400 + (m <= 2 ? 1 : 0), m, doy - (153 * mp + 2) / 5 + 1)
        }
        private static func weekday(_ n: Int) -> Int { ((n + 4) % 7 + 7) % 7 }
        private static func length(_ y: Int, _ m: Int) -> Int { m == 2 ? (y % 4 == 0 && y % 100 != 0 || y % 400 == 0 ? 29 : 28) : [4, 6, 9, 11].contains(m) ? 30 : 31 }

        private func fits(_ n: Int, _ first: Int) -> Bool {
            let a = Self.day(first), b = Self.day(n), w = Self.weekday(n)
            if !months.isEmpty, !months.contains(b.m) { return false }
            switch every {
            case "DAILY": return (n - first) % step == 0 && (days.isEmpty || days.contains { $0.day == w }) && (dates.isEmpty || inDates(b))
            case "WEEKLY":
                func week(_ x: Int) -> Int { x - (Self.weekday(x) - monday + 7) % 7 }
                return (week(n) - week(first)) / 7 % step == 0 && (days.isEmpty ? w == Self.weekday(first) : days.contains { $0.day == w })
            case "MONTHLY": return ((b.y - a.y) * 12 + b.m - a.m) % step == 0 && inMonth(b, w, a.d)
            case "YEARLY": return (b.y - a.y) % step == 0 && (!months.isEmpty || b.m == a.m) && inMonth(b, w, a.d)
            default: return n == first
            }
        }
        private func inDates(_ b: (y: Int, m: Int, d: Int)) -> Bool { dates.contains { $0 > 0 ? $0 == b.d : Self.length(b.y, b.m) + 1 + $0 == b.d } }
        private func inMonth(_ b: (y: Int, m: Int, d: Int), _ w: Int, _ own: Int) -> Bool {
            if days.isEmpty { return dates.isEmpty ? b.d == own : inDates(b) }
            let last = Self.length(b.y, b.m)
            func one(_ d: Int, _ w: Int) -> Bool { days.contains { $0.day == w && ($0.nth == 0 || $0.nth > 0 && (d - 1) / 7 + 1 == $0.nth || $0.nth < 0 && (last - d) / 7 + 1 == -$0.nth) } && (dates.isEmpty || inDates((b.y, b.m, d))) }
            guard one(b.d, w) else { return false }
            if places.isEmpty { return true }
            let zero = Self.weekday(Self.number(b.y, b.m, 1)), all = (1...last).filter { one($0, (zero + $0 - 1) % 7) }
            return places.contains { p in let i = p > 0 ? p - 1 : all.count + p; return all.indices.contains(i) && all[i] == b.d }
        }

        func starts(_ start: Date, from: Date, to: Date) -> [Date] {
            var c = Calendar(identifier: .gregorian); c.timeZone = zone
            let s = c.dateComponents([.year, .month, .day, .hour, .minute], from: start), e = c.dateComponents([.year, .month, .day], from: to), f = c.dateComponents([.year, .month, .day], from: from)
            let first = Self.number(s.year!, s.month!, s.day!), end = Self.number(e.year!, e.month!, e.day!), begin = max(first, Self.number(f.year!, f.month!, f.day!))
            guard begin <= end, end - first < 200_000 else { return [] }
            // Only a number of times has to be counted from the very first.
            var before = 0, found: [Date] = []
            if count != nil, begin > first { for n in first..<begin where fits(n, first) { before += 1 } }
            for n in begin...end where fits(n, first) {
                if let count, before >= count { break }
                before += 1
                let d = Self.day(n)
                if let at = c.date(from: DateComponents(year: d.y, month: d.m, day: d.d, hour: s.hour, minute: s.minute)), until == nil || at <= until! { found.append(at) }
            }
            return found
        }
    }
}

/// What's coming up: from macOS' own calendar, from Google, and from a private address.
final class Agenda: ObservableObject {
    static let shared = Agenda()
    @Published private(set) var list: [Meeting] = []
    @Published private(set) var trouble: String?
    @Published private(set) var busy = false
    @Published private(set) var hasAddress = false
    @Published private(set) var mac = false
    /// Every 20 seconds, after it was looked at anew.
    var ticked: (() -> Void)?
    private lazy var events = EKEventStore()
    /// What macOS' own calendar said the last time. It takes its time to answer, so it's asked beside the main thread.
    private var here: [Meeting] = []
    private let queue = DispatchQueue(label: "agenda", qos: .utility)
    private var online: [Meeting] = [], timer: Timer?, readAt = Date.distantPast, still = false
    static var file: URL { Store.folder.appendingPathComponent("calendar.dat") }

    /// Signed in with Google, on the way there, or signed out by it.
    enum Link { case off, waiting, on, again }
    @Published private(set) var link = Link.off
    /// Nil in an app that was built without Google's client. Then there's only the address.
    private(set) var google = Google.own.map { Google($0) }
    private var signed: [Meeting] = [], reading = false, linkTrouble: String?
    static var googleFile: URL { Store.folder.appendingPathComponent("google.dat") }

    var connected: Bool { hasAddress || mac || link == .on || link == .again }

    func start() {
        look()
        NotificationCenter.default.addObserver(forName: .EKEventStoreChanged, object: events, queue: .main) { [weak self] _ in self?.gather() }
        timer = Timer.scheduledTimer(withTimeInterval: 20, repeats: true) { [weak self] _ in self?.tick() }
        timer?.tolerance = 5
        // What was read before the Mac slept may be hours old.
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: .main) { [weak self] _ in self?.readAt = .distantPast; self?.tick() }
    }
    private var allowed: Bool { Prefs.macCalendar && EKEventStore.authorizationStatus(for: .event) == .fullAccess }
    /// Switched on here, and macOS doesn't give them out.
    var refused: Bool { !still && Prefs.macCalendar && EKEventStore.authorizationStatus(for: .event) != .fullAccess }
    func look() {
        hasAddress = FileManager.default.fileExists(atPath: Self.file.path)
        if link == .off, google != nil, FileManager.default.fileExists(atPath: Self.googleFile.path) { link = .on }
        let was = mac
        mac = allowed
        // A store that was made before the permission was given sees nothing until it starts over.
        if mac, !was { events.reset() }
        gather(); refresh()
    }

    /// macOS asks once.
    func useMac(_ on: Bool, then: @escaping (String?) -> Void) {
        if !on { Prefs.macCalendar = false; look(); then(nil); return }
        events.requestFullAccessToEvents { ok, _ in
            DispatchQueue.main.async {
                Prefs.macCalendar = ok; self.look()
                if !ok, let u = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Calendars") { NSWorkspace.shared.open(u) }
                then(ok ? nil : "Allow FaceNotch under Calendars")
            }
        }
    }

    /// Whoever has the address can read the calendar, so it's kept like the API key.
    func save(_ typed: String) -> String? {
        guard let u = Ical.address(typed) else { return "Copy the secret address in iCal format first" }
        guard Self.keep(u.absoluteString, Self.file) else { return "Couldn't save it" }
        readAt = .distantPast; look()
        return nil
    }
    private static func keep(_ s: String, _ at: URL) -> Bool {
        do {
            let v = Vault.shared
            if try v.seal(Data()) == nil { try v.setFaces(v.faces) }
            guard let d = try v.seal(Data(s.utf8)) else { return false }
            try d.write(to: at, options: .atomic)
            return true
        } catch { return false }
    }
    private static func kept(_ at: URL) -> String? { (try? Data(contentsOf: at)).flatMap { try? Vault.shared.unseal($0) }.map { String(decoding: $0, as: UTF8.self) } }

    /// Google's page opens in the browser, and the calendar is there when the person comes back.
    func signIn(then: @escaping (String?) -> Void) {
        guard let google else { return }
        let was = without
        link = .waiting
        google.signIn { [weak self] r in
            guard let self else { return }
            switch r {
            case .success(let k):
                guard Self.keep(k, Self.googleFile) else { self.link = was; return then("Couldn't save it") }
                self.link = .on; self.linkTrouble = nil; self.readAt = .distantPast; self.look(); then(nil)
            case .failure(let w): self.link = was; if case .says(let s) = w { then(s) } else { then("Google couldn't sign you in") }
            }
        }
    }
    func cancelSignIn() { google?.stop(); link = without }
    /// What it is again if nothing comes of it.
    private var without: Link { FileManager.default.fileExists(atPath: Self.googleFile.path) ? .again : .off }
    /// Before the key that opens them is deleted.
    func forget() { if link != .off { signOut() }; if hasAddress { removeAddress() } }
    func signOut() {
        // A sign-in that's still open in the browser must not connect it again.
        google?.stop()
        if let k = Self.kept(Self.googleFile) { google?.leave(k) }
        try? FileManager.default.removeItem(at: Self.googleFile)
        link = .off; signed = []; linkTrouble = nil; look()
    }
    private func readGoogle() {
        guard link == .on, !reading, let google else { return }
        // After starting over, nothing can open it any more.
        guard let k = Self.kept(Self.googleFile) else { link = .again; return }
        reading = true; readAt = Date()
        Task { @MainActor in
            do { let l = try await google.meetings(k, Date()); if self.link == .on { self.signed = l; self.linkTrouble = nil } }
            catch Google.Wrong.signedOut { if self.link == .on { self.link = .again; self.signed = [] } }
            catch Google.Wrong.says(let s) { self.linkTrouble = s }
            catch { self.linkTrouble = "Can't reach Google" }
            self.reading = false; self.gather()
        }
    }
    func removeAddress() { try? FileManager.default.removeItem(at: Self.file); online = []; trouble = nil; look() }

    private func tick() {
        // The permission may have been given or taken away in System Settings since.
        if !still, mac != allowed { look() } else { gather { [weak self] in self?.ticked?() } }
        if Date().timeIntervalSince(readAt) > 300 { refresh() }
    }

    func refresh() {
        readGoogle()
        guard hasAddress, !busy, let d = try? Data(contentsOf: Self.file), let k = try? Vault.shared.unseal(d), let u = URL(string: String(decoding: k, as: UTF8.self)) else { return }
        busy = true; readAt = Date()
        var r = URLRequest(url: u); r.cachePolicy = .reloadIgnoringLocalCacheData; r.timeoutInterval = 25
        URLSession(configuration: .ephemeral).dataTask(with: r) { [weak self] d, a, _ in
            let ok = (a as? HTTPURLResponse)?.statusCode == 200, found = ok && (d?.count ?? 0) < 40_000_000 ? d.flatMap { Ical.read(String(decoding: $0, as: UTF8.self), Date()) } : nil
            DispatchQueue.main.async {
                guard let self else { return }
                self.busy = false
                if let found { self.online = found; self.trouble = nil } else { self.trouble = ok ? "That isn't a calendar" : a == nil ? "Can't reach the calendar" : "The calendar's address doesn't work any more" }
                self.gather()
            }
        }.resume()
    }

    /// What's there already is shown at once, and this Mac's own calendar follows as soon as it has answered.
    private func gather(then: (() -> Void)? = nil) {
        if still { return }
        merge()
        guard mac else { here = []; then?(); return }
        let store = events
        queue.async { [weak self] in
            let found = Self.ofMac(store, Date())
            DispatchQueue.main.async {
                guard let self, !self.still else { return }
                if self.mac { self.here = found; self.merge() }
                then?()
            }
        }
    }
    private static func ofMac(_ events: EKEventStore, _ now: Date) -> [Meeting] {
        var found: [Meeting] = []
        let p = events.predicateForEvents(withStart: now, end: now.addingTimeInterval(7 * 86400), calendars: nil)
        for e in events.events(matching: p) where !e.isAllDay && e.status != .canceled && e.endDate > now {
            found.append(Meeting(title: (e.title ?? "").isEmpty ? "Busy" : e.title, start: e.startDate, end: e.endDate, link: Meeting.room([e.url?.absoluteString, e.location, e.notes]),
                                 alarms: (e.alarms ?? []).filter { $0.type != .email }.map { a in a.absoluteDate.map { e.startDate.timeIntervalSince($0) } ?? -a.relativeOffset }.filter { $0 > 0 },
                                 tint: (e.calendar?.color.usingColorSpace(.sRGB)).map { c in Int((c.redComponent * 255).rounded()) << 16 | Int((c.greenComponent * 255).rounded()) << 8 | Int((c.blueComponent * 255).rounded()) }))
        }
        return found
    }
    private func merge() {
        let now = Date()
        var all = hasAddress ? online.filter { $0.end > now } : []
        if link == .on { for m in signed where m.end > now && !all.contains(where: { $0.id == m.id }) { all.append(m) } }
        // Without an address only Google can be in trouble, and not any more once it's signed out.
        let wrong = link == .on ? linkTrouble : nil
        if !hasAddress, wrong != trouble { trouble = wrong }
        if mac { for m in here where m.end > now && !all.contains(where: { $0.id == m.id }) { all.append(m) } }
        all = Array(all.sorted { $0.start < $1.start }.prefix(20))
        if all != list { list = all }
    }
    func pretend(_ l: [Meeting]) { still = true; hasAddress = true; list = l }
    /// For the pictures and tests.
    func pretend(_ g: Google?, _ l: Link, address: Bool) { still = true; google = g; link = l; hasAddress = address; trouble = nil }
}
