import AppKit
import Combine
import SwiftUI
import UniformTypeIdentifiers

/// What a widget on the desktop can show.
enum WidgetKind: String, Codable, CaseIterable, Identifiable {
    case clock, date, week, weather, sun, world, music, record, lyrics, calendar, reminders, days, timer, note, batteries, graphs, mac, photo, daygone, next, rings, network, disk, stocks, usage
    var id: String { rawValue }
    var name: String {
        switch self {
        case .clock: return "Clock"
        case .weather: return "Weather"
        case .calendar: return "Calendar"
        case .batteries: return "Batteries"
        case .music: return "Music"
        case .mac: return "This Mac"
        case .photo: return "Photo"
        case .note: return "Note"
        case .reminders: return "To do"
        case .timer: return "Timer"
        case .date: return "Big date"
        case .week: return "This week"
        case .sun: return "Sun"
        case .world: return "World clock"
        case .record: return "Record"
        case .lyrics: return "Lyrics"
        case .days: return "Countdown"
        case .graphs: return "Performance"
        case .daygone: return "Day so far"
        case .next: return "Next event"
        case .rings: return "Processor and memory"
        case .network: return "Network speed"
        case .disk: return "Disk space"
        case .stocks: return "Stocks"
        case .usage: return "Claude and Codex"
        }
    }
    /// Which shelf of the library it's on.
    var shelf: WidgetShelf {
        switch self {
        case .clock, .date, .week, .world, .daygone, .days, .timer: return .time
        case .calendar, .next, .reminders, .note: return .plans
        case .mac, .rings, .network, .disk, .graphs, .batteries: return .mac
        case .music, .record, .lyrics, .photo: return .media
        case .weather, .sun, .stocks, .usage: return .info
        }
    }
    /// Those that this edition has.
    static var offered: [WidgetKind] { allCases.filter { $0 != .usage || Edition.ai } }
    /// One line about it, for the page where they're chosen.
    var about: String {
        switch self {
        case .clock: return "Four faces to choose from"
        case .weather: return "Now and the next hours"
        case .calendar: return "The month, or what's next"
        case .batteries: return "This Mac and your devices"
        case .music: return "Cover, song and buttons"
        case .mac: return "How busy it is right now"
        case .photo: return "Any picture you like"
        case .note: return "Your note from the notch"
        case .reminders: return "Tick off your reminders"
        case .timer: return "5, 15 or 25 minutes"
        case .date: return "Only letters, no card"
        case .week: return "The day and the week number"
        case .sun: return "Where it is, and when it sets"
        case .world: return "The time in three towns"
        case .record: return "Your cover on a turning record"
        case .lyrics: return "The line that's sung now"
        case .days: return "Days until something big"
        case .graphs: return "The last five minutes"
        case .daygone: return "How much of today is over"
        case .next: return "What comes up first"
        case .rings: return "Two rings, how busy it is"
        case .network: return "What comes in and goes out"
        case .disk: return "How much room is left"
        case .stocks: return "Prices you pick, with your own key"
        case .usage: return "How much of your plan is used"
        }
    }
    /// The sizes that make sense for it. A new one has the first.
    var sizes: [WidgetSize] {
        switch self {
        case .clock, .photo: return [.small, .wide]
        case .weather: return [.wide, .small]
        case .calendar: return [.small, .wide, .flat]
        case .batteries, .music, .mac, .timer, .daygone, .next, .rings, .network, .disk, .stocks, .usage: return [.small, .flat]
        case .note: return [.small, .wide, .flat]
        case .reminders: return [.flat, .wide, .small]
        case .date: return [.wide, .small]
        case .week, .lyrics: return [.flat, .small]
        case .sun, .world: return [.flat, .small]
        case .record, .days: return [.small, .flat]
        case .graphs: return [.wide, .small]
        }
    }
    /// Whether what it says changes with the time.
    var ages: Bool { [.clock, .calendar, .reminders, .date, .week, .sun, .world, .days, .daygone, .next, .usage].contains(self) }
    /// Letters right on the wallpaper, without a card behind them.
    var bare: Bool { self == .date }
    /// The page of the notch that knows more about it.
    var page: Page? {
        switch self {
        case .weather, .sun: return .weather
        case .calendar, .week, .date, .next: return .calendar
        case .mac, .graphs, .rings, .network, .disk: return .health
        case .usage: return .claude
        case .note: return .note
        case .reminders, .timer: return .timer
        case .music, .record, .lyrics: return Modes.shared.style.musicPage ? .music : .home
        default: return nil
        }
    }
}

/// The shelves of the library.
enum WidgetShelf: Int, CaseIterable {
    case all, time, plans, mac, media, info
    var name: String { ["All", "Time", "Plans", "Mac", "Media", "Info"][rawValue] }
}

/// What a clock widget looks like.
enum ClockFace: Int, CaseIterable {
    /// The numbers are what's saved. 3 was "Words", which gets the usual one now.
    case date = 0, large = 1, analog = 2, cities = 4
    var name: String {
        switch self {
        case .date: return "Time and date"
        case .large: return "Large"
        case .analog: return "Analog"
        case .cities: return "Two cities"
        }
    }
    static let towns = ["America/New_York", "Europe/London"]
}

enum WidgetSize: String, Codable, CaseIterable, Identifiable {
    case small, wide, flat
    var id: String { rawValue }
    var name: String { self == .small ? "Small" : self == .wide ? "Wide" : "Flat" }
    var points: CGSize { self == .small ? CGSize(width: 160, height: 176) : CGSize(width: 336, height: self == .wide ? 160 : 128) }
}

/// One widget, and where it belongs. Its place is measured from the nearest corner of its screen, so it keeps its distance when the screen gets another size.
struct DeskWidget: Codable, Equatable, Identifiable {
    var id = UUID()
    var kind: WidgetKind, size: WidgetSize
    /// Nil is the same as the others.
    var surface: Surface?
    /// The screen it belongs to, by a name that stays the same when it's plugged in again.
    var screen = ""
    /// Measured from the right, and from below.
    var right = false, low = false
    var x = 0.0, y = 0.0
    /// The file of its picture, in our own folder.
    var photo: String?
    /// The towns of a world clock, as macOS calls their time zones. Nil is the first three.
    var zones: [String]?
    /// What a countdown is for, and when.
    var title: String?, day: Date?
    /// The stocks of a stocks widget, whether its chart is a month and not a day, and whether it tells about large moves.
    var stocks: [StockPick]?, month: Bool?, tell: Bool?
    /// Which face a clock has. Nil is time and date.
    var face: Int?
    /// A color of its own behind it and for its words, as 0xRRGGBB. Nil is the surface and white.
    var back: Int?, ink: Int?
    /// Switched off, it keeps its place but isn't on the desktop.
    var off: Bool?
    /// Letters of its own, by their number in Letters.names, and an accent color of its own as 0xRRGGBB. Nil is as usual.
    var font: Int?, accent: Int?
    /// A size that was pulled to, in points. Nil is the one of `size`, which still says how it's laid out.
    var wide: Double?, tall: Double?
    var points: CGSize { let z = size.points; return CGSize(width: wide.map { CGFloat($0) } ?? z.width, height: tall.map { CGFloat($0) } ?? z.height) }
    /// Not so small that nothing can be read, and not larger than makes sense.
    func bounded(_ z: CGSize) -> CGSize {
        let b = size.points
        return CGSize(width: max(max(110, b.width * 0.7), min(min(900, b.width * 2.5), z.width)).rounded(), height: max(max(96, b.height * 0.7), min(min(700, b.height * 3), z.height)).rounded())
    }
    var clockFace: ClockFace { face.flatMap { ClockFace(rawValue: $0) } ?? .date }

    init(_ kind: WidgetKind, _ size: WidgetSize? = nil) { self.kind = kind; self.size = size ?? kind.sizes[0] }

    /// Where it wants to be on an area of this size. Everything here is measured from the upper left.
    func wish(_ area: CGSize) -> CGRect {
        let z = points; var at = CGPoint(x: x, y: y)
        if right { at.x = area.width - z.width - at.x }
        if low { at.y = area.height - z.height - at.y }
        return WidgetGrid.keep(CGRect(origin: at, size: z), area)
    }
    mutating func sit(_ r: CGRect, _ area: CGSize) {
        right = r.midX > area.width / 2; low = r.midY > area.height / 2
        x = Double(right ? area.width - r.maxX : r.minX); y = Double(low ? area.height - r.maxY : r.minY)
    }
    /// Something from another version or another Mac may say anything.
    var sound: DeskWidget {
        var w = self
        if !kind.sizes.contains(size) { w.size = kind.sizes[0] }
        if !x.isFinite || abs(x) > 20_000 { w.x = 0 }
        if !y.isFinite || abs(y) > 20_000 { w.y = 0 }
        if let p = photo, p.range(of: "^[A-Za-z0-9-]+\\.jpg$", options: .regularExpression) == nil { w.photo = nil }
        if let z = zones { w.zones = Array(z.filter { TimeZone(identifier: $0) != nil }.prefix(3)) }
        if let t = title { w.title = String(t.prefix(40)) }
        if let n = face, ClockFace(rawValue: n) == nil { w.face = nil }
        if let l = stocks {
            var seen: Set<String> = []
            w.stocks = Array(l.compactMap(\.sound).filter { seen.insert($0.id).inserted }.prefix(Stocks.most))
        }
        if let n = font, !Letters.names.indices.contains(n) { w.font = nil }
        if let v = wide { w.wide = v.isFinite ? Double(bounded(CGSize(width: v, height: 0)).width) : nil }
        if let v = tall { w.tall = v.isFinite ? Double(bounded(CGSize(width: 0, height: v)).height) : nil }
        return w
    }
}

/// Where one of them sits right now.
struct WidgetSeat: Equatable { var screen: String, rect: CGRect }

/// The places on the desktop, 16 points apart. All sizes and the gap are a multiple of that, so everything lines up.
enum WidgetGrid {
    static let step: CGFloat = 16, gap: CGFloat = 16
    /// So near to the screen's edge it goes there instead of to the next step.
    private static let pull: CGFloat = 14
    /// And so near to a neighbor it lines up with it, or goes exactly the gap beside it, so that nothing sits almost right.
    private static let sense: CGFloat = 44

    static func keep(_ r: CGRect, _ area: CGSize) -> CGRect {
        CGRect(x: max(0, min(area.width - r.width, r.minX)), y: max(0, min(area.height - r.height, r.minY)), width: r.width, height: r.height)
    }
    /// Whether two are nearer than the gap.
    static func clash(_ a: CGRect, _ b: CGRect) -> Bool { let g = gap - 0.5; return a.insetBy(dx: -g, dy: -g).intersects(b) }

    /// One direction of it: in line with another, the gap beside one that's next to it, or a step counted from the nearer edge.
    /// `others` says where each one begins and ends this way, and whether it's next to the one that's held.
    private static func snap(_ v: CGFloat, _ long: CGFloat, _ room: CGFloat, _ others: [(CGFloat, CGFloat, Bool)]) -> CGFloat {
        var spots: [CGFloat] = []
        for (a, b, beside) in others { spots += [a, b - long]; if beside { spots += [b + gap, a - gap - long] } }
        let last = room - long
        if let near = spots.filter({ $0 >= 0 && $0 <= last }).min(by: { abs($0 - v) < abs($1 - v) }), abs(near - v) <= sense { return near }
        if v <= pull { return 0 }
        if last - v <= pull { return last }
        if v > last / 2 { return last - ((last - v) / step).rounded() * step }
        return (v / step).rounded() * step
    }
    /// Where something that's held there would go, or nil if there's no room left.
    static func land(_ r: CGRect, _ others: [CGRect], _ area: CGSize) -> CGRect? {
        let k = keep(r, area), reach = gap + sense
        let x = snap(k.minX, r.width, area.width, others.map { ($0.minX, $0.maxX, $0.minY < k.maxY + reach && $0.maxY > k.minY - reach) })
        let y = snap(k.minY, r.height, area.height, others.map { ($0.minY, $0.maxY, $0.minX < k.maxX + reach && $0.maxX > k.minX - reach) })
        return free(CGRect(x: x, y: y, width: r.width, height: r.height), others, area)
    }
    /// The nearest place that isn't taken. It always touches the edge of a neighbor or of the screen, or it's free as it is.
    static func free(_ r: CGRect, _ others: [CGRect], _ area: CGSize) -> CGRect? {
        guard r.width <= area.width, r.height <= area.height else { return nil }
        let k = keep(r, area)
        if !others.contains(where: { clash(k, $0) }) { return k }
        let right = area.width - r.width, low = area.height - r.height
        var xs: [CGFloat] = [k.minX, 0, right], ys: [CGFloat] = [k.minY, 0, low]
        for o in others { xs += [o.maxX + gap, o.minX - gap - r.width]; ys += [o.maxY + gap, o.minY - gap - r.height] }
        xs = Array(Set(xs)).filter { $0 >= 0 && $0 <= right }.sorted(); ys = Array(Set(ys)).filter { $0 >= 0 && $0 <= low }.sorted()
        var best: CGRect?, far = CGFloat.infinity
        for x in xs {
            for y in ys {
                let d = hypot(x - k.minX, y - k.minY)
                guard d < far else { continue }
                let c = CGRect(x: x, y: y, width: r.width, height: r.height)
                if !others.contains(where: { clash(c, $0) }) { best = c; far = d }
            }
        }
        return best
    }

    /// Where all of them sit. The first screen is the main one, where those are guests whose own screen is gone.
    static func lay(_ list: [DeskWidget], _ screens: [(id: String, area: CGSize)]) -> [UUID: WidgetSeat] {
        guard let main = screens.first else { return [:] }
        var seats: [UUID: WidgetSeat] = [:], taken: [String: [CGRect]] = [:]
        func seat(_ w: DeskWidget, _ s: (id: String, area: CGSize)) {
            let wish = w.wish(s.area), r = free(wish, taken[s.id] ?? [], s.area) ?? wish
            seats[w.id] = WidgetSeat(screen: s.id, rect: r); taken[s.id, default: []].append(r)
        }
        var guests: [DeskWidget] = []
        for w in list { if let s = screens.first(where: { $0.id == w.screen }) { seat(w, s) } else { guests.append(w) } }
        for w in guests { seat(w, main) }
        return seats
    }
}

/// The time for the widgets that show it. One for all, and it moves once a minute while someone can see it.
final class WidgetMinute: ObservableObject { @Published var now = Date() }

/// How busy the Mac is, for the widget, which looks far less often than the page in the notch.
final class WidgetHealth: ObservableObject {
    @Published private(set) var health = Health()
    /// The last five minutes, for the lines, and what comes and goes over the network in bytes a second.
    struct Past: Equatable { var cpu: [Int] = [], gpu: [Int] = [], memory: [Int] = [], down = 0.0, up = 0.0 }
    @Published private(set) var past = Past()
    static let most = 60
    /// What something on screen shows. Nothing else is measured.
    enum Need: CaseIterable { case cpu, memory, gpu, disk, net, lines }
    private(set) var needs: Set<Need> = []
    private var net: (at: Date, bytes: [String: (UInt32, UInt32)])?
    private var timer: Timer?, last: (busy: UInt64, all: UInt64)?
    private let queue = DispatchQueue(label: "widget-health", qos: .utility)
    deinit { timer?.invalidate() }

    func follow(_ want: Set<Need>) {
        guard want != needs else { return }
        let more = want.subtracting(needs)
        needs = want
        if !want.contains(.lines), !past.cpu.isEmpty || !past.gpu.isEmpty || !past.memory.isEmpty { past.cpu = []; past.gpu = []; past.memory = [] }
        if !want.contains(.net), !want.contains(.lines) { net = nil; if past != Past() { past.down = 0; past.up = 0 } }
        if want.isEmpty { timer?.invalidate(); timer = nil; return }
        if more.contains(.cpu) { last = Health.ticks() }
        if (want.contains(.net) || want.contains(.lines)), net == nil { net = (Date(), Self.carried()) }
        // The processor and the network need two looks, so the first numbers come after a second.
        if !more.isEmpty { DispatchQueue.main.asyncAfter(deadline: .now() + 1) { [weak self] in if self?.timer != nil { self?.look() } } }
        guard timer == nil else { return }
        let t = Timer(timeInterval: 5, repeats: true) { [weak self] _ in self?.look() }
        t.tolerance = 1; RunLoop.main.add(t, forMode: .common); timer = t
    }
    /// What every network of this Mac has carried so far. The numbers start again at four billion.
    private static func carried() -> [String: (UInt32, UInt32)] {
        var first: UnsafeMutablePointer<ifaddrs>?, l: [String: (UInt32, UInt32)] = [:]
        guard getifaddrs(&first) == 0 else { return l }
        defer { freeifaddrs(first) }
        var at = first
        while let p = at {
            let n = String(cString: p.pointee.ifa_name)
            if n.hasPrefix("en"), let a = p.pointee.ifa_addr, a.pointee.sa_family == UInt8(AF_LINK), let d = p.pointee.ifa_data?.assumingMemoryBound(to: if_data.self) { l[n] = (d.pointee.ifi_ibytes, d.pointee.ifi_obytes) }
            at = p.pointee.ifa_next
        }
        return l
    }
    private func draw(_ h: Health, _ now: [String: (UInt32, UInt32)]) {
        guard needs.contains(.lines) || needs.contains(.net) else { return }
        var p = past
        func add(_ v: Int?, _ k: WritableKeyPath<Past, [Int]>) { if needs.contains(.lines), let v { p[keyPath: k] = Array((p[keyPath: k] + [v]).suffix(Self.most)) } }
        add(h.cpu, \.cpu); add(h.gpu, \.gpu); add(h.memory, \.memory)
        let at = Date()
        if let n = net {
            let s = max(1, at.timeIntervalSince(n.at))
            var down: UInt64 = 0, up: UInt64 = 0
            for (k, v) in now { if let o = n.bytes[k] { down += UInt64(v.0 &- o.0); up += UInt64(v.1 &- o.1) } }
            p.down = Double(down) / s; p.up = Double(up) / s
        }
        net = (at, now); if p != past { past = p }
    }
    func pretend(_ p: Past) { past = p }
    private func look() {
        let n = needs
        queue.async { [weak self] in
            let net = n.contains(.net) || n.contains(.lines) ? Self.carried() : [:]
            let t = n.contains(.cpu) ? Health.ticks() : nil, d = n.contains(.disk) ? Health.drive() : nil
            let g = n.contains(.gpu) ? Health.graphics() : nil, m = n.contains(.memory) ? Health.memoryUsed() : nil
            DispatchQueue.main.async {
                guard let self, !self.needs.isEmpty else { return }
                var h = self.health
                if n.contains(.gpu) { h.gpu = g }
                if n.contains(.memory) { h.memory = m }
                // The free space changes all the time by a little that nobody would see.
                let part: Int64 = 100_000_000
                if n.contains(.disk) { h.disk = d?.used; h.free = (d?.free ?? 0) / part * part }
                if let t, let l = self.last, t.all > l.all, t.busy >= l.busy { h.cpu = Health.share(busy: t.busy - l.busy, all: t.all - l.all) }
                if let t { self.last = t }
                if h != self.health { withAnimation(.small) { self.health = h } }
                self.draw(h, net)
            }
        }
    }
    /// For the pictures.
    func pretend(_ h: Health) { health = h }
}

/// What the widgets know, taken from the notch, which has it all anyway.
final class WidgetFeed {
    let music: Music, battery: Battery, monitor: Monitor, reminders: Reminders, timer: Countdown, note: Note
    let minute = WidgetMinute(), health = WidgetHealth()
    init(_ s: NotchState) { (music, battery, monitor, reminders, timer, note) = (s.music, s.battery, s.monitor, s.reminders, s.timer, s.note) }
}

/// The pictures of the photo widgets. They're copied, so the first one may be moved or deleted.
enum WidgetPhotos {
    static let folder: URL = { let u = Store.folder.appendingPathComponent("Widgets"); try? FileManager.default.createDirectory(at: u, withIntermediateDirectories: true); return u }()
    private static let seen: NSCache<NSString, NSImage> = { let c = NSCache<NSString, NSImage>(); c.countLimit = 8; return c }()

    static func image(_ name: String) -> NSImage? {
        if let i = seen.object(forKey: name as NSString) { return i }
        guard let i = NSImage(contentsOf: folder.appendingPathComponent(name)) else { return nil }
        seen.setObject(i, forKey: name as NSString)
        return i
    }
    /// Keeps a copy that's sharp enough for the largest widget, and returns its name.
    static func take(_ u: URL) -> String? {
        guard let i = Scenery.small(u, 1344), let d = NSBitmapImageRep(cgImage: i).representation(using: .jpeg, properties: [.compressionFactor: 0.9]) else { return nil }
        let n = UUID().uuidString + ".jpg"
        return (try? d.write(to: folder.appendingPathComponent(n), options: .atomic)) == nil ? nil : n
    }
    /// A few that aren't shown any more are kept, because a saved look may still want them.
    static func tidy(_ used: Set<String>) {
        let all = (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: [.creationDateKey])) ?? []
        func born(_ u: URL) -> Date { (try? u.resourceValues(forKeys: [.creationDateKey]))?.creationDate ?? .distantPast }
        for u in all.filter({ !used.contains($0.lastPathComponent) }).sorted(by: { born($0) > born($1) }).dropFirst(12) { try? FileManager.default.removeItem(at: u) }
    }
}

/// Hides the icons that Finder draws on the desktop, with Finder's own setting, which needs no password. Finder has to restart for it.
/// A small watcher brings them back when the app is gone, however it went.
enum DesktopIcons {
    private static let want = "hideDesktopIcons", did = "desktopIconsHidden"
    private static let finder = "com.apple.finder" as CFString, key = "CreateDesktop" as CFString
    private static let marker = NSTemporaryDirectory() + "facenotch-icons.owner"
    private static let queue = DispatchQueue(label: "desktop icons", qos: .userInitiated)
    private static var watcher: Process?
    static var hidden: Bool { UserDefaults.standard.bool(forKey: want) }
    static func set(_ v: Bool) {
        guard v != hidden else { return }
        UserDefaults.standard.set(v, forKey: want)
        if v { hide() } else { show() }
    }
    /// At the start of the app.
    static func start() { if hidden { hide() } else if UserDefaults.standard.bool(forKey: did) { show() } }
    private static var off: Bool {
        CFPreferencesAppSynchronize(finder)
        let v = CFPreferencesCopyAppValue(key, finder)
        if let n = v as? NSNumber { return !n.boolValue }
        return (v as? String).map { ["0", "false", "no"].contains($0.lowercased()) } ?? false
    }
    private static func hide() {
        queue.async {
            // Hidden by the person's own doing, so they're left alone, also later.
            if off, !UserDefaults.standard.bool(forKey: did) { return }
            // First the one who brings them back.
            guard post() else { return }
            UserDefaults.standard.set(true, forKey: did)
            if !off { CFPreferencesSetAppValue(key, kCFBooleanFalse, finder); CFPreferencesAppSynchronize(finder); restart() }
        }
    }
    private static func show() {
        queue.async {
            try? FileManager.default.removeItem(atPath: marker)
            watcher?.terminate(); watcher = nil
            guard UserDefaults.standard.bool(forKey: did) else { return }
            CFPreferencesSetAppValue(key, nil, finder); CFPreferencesAppSynchronize(finder); restart()
            UserDefaults.standard.set(false, forKey: did)
        }
    }
    /// The marker says which copy of the app they're hidden for, so the watcher of an older one leaves them alone.
    private static func post() -> Bool {
        let me = String(getpid())
        guard (try? me.write(toFile: marker, atomically: true, encoding: .utf8)) != nil else { return false }
        if watcher?.isRunning == true { return true }
        let script = """
        back() { if [ "$(/bin/cat "$2" 2>/dev/null)" = "$1" ]; then /usr/bin/defaults delete com.apple.finder CreateDesktop; /usr/bin/killall Finder; /bin/rm -f "$2"; fi; exit 0; }
        trap 'back "$1" "$2"' TERM HUP INT
        while /bin/kill -0 "$1" 2>/dev/null; do /bin/sleep 1; done
        back "$1" "$2"
        """
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/sh"); p.arguments = ["-c", script, "sh", me, marker]
        p.standardInput = FileHandle.nullDevice; p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        do { try p.run(); watcher = p; return true } catch { Log.add("The watcher for the desktop icons didn't start: \(error.localizedDescription)"); return false }
    }
    /// macOS starts Finder again by itself.
    private static func restart() {
        let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/killall"); p.arguments = ["Finder"]
        p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        do { try p.run(); p.waitUntilExit() } catch { Log.add("Finder didn't restart: \(error.localizedDescription)") }
    }
}

/// Keeps the widgets on the desktop: above the picture and the icons, under every window.
final class WidgetKeeper: ObservableObject {
    static let shared = WidgetKeeper()
    static let most = 24

    /// What's saved, and what a look remembers.
    private struct Kept: Codable {
        var list: [DeskWidget] = [], surface: Surface?, locked = false
        /// One that this version doesn't know doesn't take the others with it.
        private struct Loose: Decodable { var widget: DeskWidget?; init(from d: Decoder) throws { widget = try? DeskWidget(from: d) } }
        init(list: [DeskWidget], surface: Surface?, locked: Bool) { (self.list, self.surface, self.locked) = (list, surface, locked) }
        init(from d: Decoder) throws {
            let c = try d.container(keyedBy: CodingKeys.self)
            var known: Set<UUID> = []
            list = Array((try c.decodeIfPresent([Loose].self, forKey: .list) ?? []).compactMap { $0.widget?.sound }.filter { known.insert($0.id).inserted }.prefix(WidgetKeeper.most))
            surface = (try? c.decodeIfPresent(Surface.self, forKey: .surface)) ?? nil
            locked = (try? c.decodeIfPresent(Bool.self, forKey: .locked)) ?? false
        }
    }
    @Published private(set) var list: [DeskWidget] = []
    /// What all of them lie on, unless one has its own. Nil is the same as the notch.
    @Published private(set) var surface: Surface?
    @Published private(set) var locked = false
    /// The one that the settings show more about.
    @Published var chosen: UUID?
    /// Opens a page of the notch, when a widget is clicked. For the timer page, which part of it.
    var open: ((Page, Int?) -> Void)?
    /// Room that something else needs at the edges of every screen, such as our own dock.
    var margins = NSEdgeInsets() { didSet { if running, oldValue.top != margins.top || oldValue.left != margins.left || oldValue.bottom != margins.bottom || oldValue.right != margins.right { put() } } }

    private(set) var feed: WidgetFeed?
    private(set) var running = false
    /// The arrangement as it was before each change, since Done was last pressed.
    private struct Before { var list: [DeskWidget], surface: Surface? }
    @Published private var before: [Before] = []
    /// The first of them, which Reset goes back to. It stays when the others get too many.
    private var began: Before?
    /// The one whose name is being typed, so that not every letter is a step of its own.
    private var naming: UUID?
    var changed: Bool { !before.isEmpty }
    private func mark(naming id: UUID? = nil) {
        if let id, id == naming { return }
        naming = id
        let b = Before(list: list, surface: surface)
        if began == nil { began = b }
        before = Array((before + [b]).suffix(30))
    }
    /// While locked nothing goes: what a step back or a look wouldn't have stays.
    private func staying(_ l: [DeskWidget]) -> [DeskWidget] { locked ? l + list.filter { w in !l.contains { $0.id == w.id } } : l }
    private func restore(_ b: Before) {
        stopTrip(); naming = nil
        withAnimation(.open) { list = staying(b.list); surface = b.surface }
        save(); put()
    }
    func back() { if let b = before.popLast() { restore(b); if before.isEmpty { began = nil } } }
    func reset() { if let b = began { before = []; began = nil; restore(b) } }
    /// Keeps it as it is now.
    func done() { before = []; began = nil; naming = nil }
    private var panels: [UUID: WidgetPanel] = [:], watching: [(NotificationCenter, NSObjectProtocol)] = []
    private var clock: Timer?, power: Timer?, asked = Date.distantPast
    private let store: UserDefaults?

    init(_ store: UserDefaults? = .standard) {
        self.store = store
        if let d = store?.data(forKey: "widgets"), let k = try? JSONDecoder().decode(Kept.self, from: d) { (list, surface, locked) = (k.list, k.surface, k.locked) }
    }
    private var kept: Data? { try? JSONEncoder().encode(Kept(list: list, surface: surface, locked: locked)) }
    private func save() { store?.set(kept, forKey: "widgets") }

    /// Everything for a look: which widgets there are, where, and on what. Nil is an empty desktop.
    var data: Data? {
        get { list.isEmpty ? nil : kept }
        set {
            var k = newValue.flatMap { try? JSONDecoder().decode(Kept.self, from: $0) } ?? Kept(list: [], surface: nil, locked: locked)
            // A look can't take locked widgets away, or unlock them.
            if locked { if !list.isEmpty { k.list = list }; k.locked = true }
            stopTrip(); done()
            withAnimation(.open) { (list, surface, locked) = (k.list, k.surface, k.locked) }
            save(); put()
        }
    }

    // MARK: Start and stop

    /// Tells where everything comes from. Has to come before `start`.
    func connect(_ s: NotchState) { feed = WidgetFeed(s) }
    func start() {
        guard Edition.notch, feed != nil, !running else { return }
        running = true
        func on(_ c: NotificationCenter, _ n: Notification.Name, _ go: @escaping (WidgetKeeper, Notification) -> Void) {
            watching.append((c, c.addObserver(forName: n, object: nil, queue: .main) { [weak self] e in if let self { go(self, e) } }))
        }
        let c = NotificationCenter.default, w = NSWorkspace.shared.notificationCenter
        on(c, NSApplication.didChangeScreenParametersNotification) { k, _ in k.stopTrip(); k.put() }
        on(c, NSWindow.didChangeOcclusionStateNotification) { k, e in if let p = e.object as? WidgetPanel { p.look(); k.watch() } }
        for n in [Notification.Name.NSSystemClockDidChange, .NSSystemTimeZoneDidChange, NSLocale.currentLocaleDidChangeNotification] { on(c, n) { k, _ in k.tick() } }
        on(w, NSWorkspace.didWakeNotification) { k, _ in k.tick() }
        // A drag that's cut off never hears the button come up, and a new one would hang over everything.
        for n in [NSWorkspace.willSleepNotification, NSWorkspace.screensDidSleepNotification, NSWorkspace.sessionDidResignActiveNotification] {
            on(w, n) { k, _ in k.stopTrip(); DeskKeeper.shared.move(false) }
        }
        on(DistributedNotificationCenter.default(), .init("com.apple.screenIsLocked")) { k, _ in k.stopTrip(); DeskKeeper.shared.move(false) }
        // Another desktop may have another wallpaper, and the glass gets as dark as that needs.
        on(w, NSWorkspace.activeSpaceDidChangeNotification) { k, _ in if !k.panels.isEmpty { Backdrop.shared.look() } }
        put()
    }
    func stop() {
        guard running else { return }
        running = false; stopTrip()
        for (c, o) in watching { c.removeObserver(o) }
        watching = []; put()
    }

    // MARK: Changes

    /// Puts a new one at the next free place. False if there's none.
    @discardableResult func add(_ kind: WidgetKind) -> Bool {
        guard list.count < Self.most, let s = Place.screen ?? NSScreen.main, let id = Self.name(s) else { return false }
        var w = DeskWidget(kind)
        let room = area(s).size
        guard let r = WidgetGrid.free(CGRect(origin: .zero, size: w.size.points), taken(id), room) else { return false }
        w.screen = id; w.sit(r, room)
        mark()
        withAnimation(.open) { list.append(w) }
        save(); put()
        return true
    }
    func change(_ id: UUID, _ f: (inout DeskWidget) -> Void) {
        guard let i = list.firstIndex(where: { $0.id == id }) else { return }
        var w = list[i]; f(&w)
        guard w != list[i] else { return }
        var same = w; same.title = list[i].title
        mark(naming: same == list[i] ? id : nil)
        list[i] = w; save(); put()
    }
    // MARK: Sizes

    /// The one whose corner is being pulled, and how far the pointer was from that corner.
    private var stretching: (id: UUID, off: CGSize)?
    func stretch(_ id: UUID) {
        guard trip == nil, !locked, let p = panels[id] else { return }
        let m = NSEvent.mouseLocation
        // All of one pull is one step to take back.
        if stretching?.id != id { stretching = (id, CGSize(width: p.frame.maxX - m.x, height: m.y - p.frame.minY)); mark() }
        guard let s = stretching else { return }
        resize(id, to: CGSize(width: m.x - p.frame.minX + s.off.width, height: p.frame.maxY - m.y + s.off.height), step: false)
    }
    func stretched() { stretching = nil }
    /// Its upper left corner stays. A size that would cover a neighbor or leave the screen isn't taken.
    func resize(_ id: UUID, to want: CGSize, step: Bool = true) {
        guard let i = list.firstIndex(where: { $0.id == id }), let seat = seats[id], let s = screens.first(where: { $0.id == seat.screen })?.screen else { return }
        let room = area(s).size
        var w = list[i]
        let z = w.bounded(want), r = CGRect(origin: seat.rect.origin, size: z)
        guard r.maxX <= room.width + 0.5, r.maxY <= room.height + 0.5, !taken(seat.screen, but: id).contains(where: { WidgetGrid.clash(r, $0) }) else { return }
        (w.wide, w.tall) = (Double(z.width), Double(z.height)); w.sit(r, room)
        guard w != list[i] else { return }
        if step { mark() }
        list[i] = w; save(); put()
    }
    /// Where one would land that's let go there, on the small picture of a screen.
    func land(_ id: UUID, _ r: CGRect, on screen: String) -> CGRect? {
        guard let s = screens.first(where: { $0.id == screen })?.screen else { return nil }
        return WidgetGrid.land(r, taken(screen, but: id), area(s).size)
    }
    func sit(_ id: UUID, _ r: CGRect, on screen: String) {
        guard let s = screens.first(where: { $0.id == screen })?.screen else { return }
        let room = area(s).size
        change(id) { $0.screen = screen; $0.sit(r, room) }
    }
    /// Not while locked, and neither does `removeAll`.
    func remove(_ id: UUID) {
        let f = panels[id]?.frame, l = panels[id]?.level
        guard let step = take([id]) else { return }
        // It can be had back where it was.
        if let f, let l { UndoPanel(step, at: f, level: l).stay() }
    }
    /// `also` is what else Undo brings back with them.
    func removeAll(_ also: @escaping () -> Void = {}) { take(list.map(\.id), also) }
    @discardableResult private func take(_ ids: [UUID], _ also: @escaping () -> Void = {}) -> UUID? {
        let gone = list.enumerated().filter { ids.contains($0.element.id) }.map { (at: $0.offset, one: $0.element) }
        guard !locked, !gone.isEmpty else { return nil }
        mark()
        withAnimation(.open) { list.removeAll { ids.contains($0.id) } }
        save(); put()
        return Undo.shared.keep(.widgets) { [weak self] in
            guard let self else { return }
            self.list = Array(Places.back(self.list, gone.filter { g in !self.list.contains { $0.id == g.one.id } }).prefix(Self.most))
            self.save(); self.put(); also()
        }
    }
    func lock(_ on: Bool) { guard on != locked else { return }; stopTrip(); withAnimation(.small) { locked = on }; if on { panels.values.forEach { $0.drop() } }; save() }
    /// Removes one from the desktop itself, and lets go of it in the settings.
    func erase(_ id: UUID) {
        guard !locked else { return }
        if chosen == id { chosen = nil }
        remove(id)
    }
    /// For all of them, also those that had their own.
    func lay(on s: Surface?) {
        mark()
        withAnimation(.small) { surface = s; for i in list.indices { list[i].surface = nil } }
        save(); put()
    }
    /// The same colors and letters for all of them.
    func paint(like w: DeskWidget) {
        mark()
        withAnimation(.small) { for i in list.indices { list[i].back = w.back; list[i].ink = w.ink; list[i].accent = w.accent; list[i].font = w.font } }
        save(); put()
    }
    /// All of them on the notch's surface, in the usual colors, letters and sizes, and on. Where they are stays.
    func plain() {
        mark()
        withAnimation(.small) { surface = nil; for i in list.indices { list[i].surface = nil; list[i].back = nil; list[i].ink = nil; list[i].off = nil; list[i].accent = nil; list[i].font = nil; list[i].wide = nil; list[i].tall = nil } }
        save(); put()
    }
    /// For Undo.
    func hold(_ l: [DeskWidget], _ s: Surface?, _ lock: Bool) {
        let l = staying(l)
        guard l != list || s != surface || lock != locked else { return }
        stopTrip(); done()
        withAnimation(.open) { (list, surface, locked) = (l, s, lock) }
        save(); put()
    }
    func ground(_ w: DeskWidget) -> Surface { w.surface ?? surface ?? Modes.shared.style.surface }
    /// Lets the person look for the picture of one of them.
    func pick(_ id: UUID) {
        let p = NSOpenPanel(); p.allowedContentTypes = [.image]; p.allowsMultipleSelection = false; p.canChooseDirectories = false; p.message = "Choose a picture for your desktop"; p.prompt = "Use it"
        NSApp.activate(ignoringOtherApps: true)
        p.begin { [weak self] r in
            guard let self, r == .OK, let u = p.url, let n = WidgetPhotos.take(u) else { return }
            self.change(id) { $0.photo = n }
            WidgetPhotos.tidy(Set(self.list.compactMap(\.photo)))
        }
    }

    // MARK: Screens and places

    /// A name that a screen keeps, whichever socket it's in and however many others there are.
    static func name(_ s: NSScreen) -> String? {
        guard let n = Wallpaper.number(s) else { return nil }
        let u: Unmanaged<CFUUID>? = CGDisplayCreateUUIDFromDisplayID(n)
        guard let id = u?.takeRetainedValue(), let t = CFUUIDCreateString(nil, id) else { return "screen \(n)" }
        return t as String
    }
    /// The part of a screen for widgets: below the menu bar, also when that hides, and above the Dock.
    static func area(_ s: NSScreen, _ m: NSEdgeInsets = NSEdgeInsets()) -> CGRect { room(s.frame, s.visibleFrame, notch: s.safeAreaInsets.top, m) }
    static func room(_ f: CGRect, _ v: CGRect, notch: CGFloat, _ m: NSEdgeInsets) -> CGRect {
        let left = max(v.minX, f.minX + m.left) + 24, right = min(v.maxX, f.maxX - m.right) - 24
        let top = min(v.maxY, f.maxY - max(m.top, notch, 30)) - 16, low = max(v.minY, f.minY + m.bottom) + 16
        return CGRect(x: left, y: low, width: max(0, right - left), height: max(0, top - low))
    }
    func area(_ s: NSScreen) -> CGRect { Self.area(s, margins) }
    /// Our places are counted from the upper left, those of macOS from the lower left.
    private static func flip(_ r: CGRect, _ area: CGRect) -> CGRect { CGRect(x: area.minX + r.minX, y: area.maxY - r.maxY, width: r.width, height: r.height) }
    var screens: [(id: String, screen: NSScreen)] {
        var l: [(id: String, screen: NSScreen)] = []
        for s in NSScreen.screens { if let n = Self.name(s), !l.contains(where: { $0.id == n }) { l.append((id: n, screen: s)) } }
        return l
    }
    var seats: [UUID: WidgetSeat] { WidgetGrid.lay(list, screens.map { (id: $0.id, area: area($0.screen).size) }) }
    private func taken(_ screen: String, but id: UUID? = nil) -> [CGRect] { seats.filter { $0.key != id && $0.value.screen == screen }.map(\.value.rect) }

    /// Makes the desktop look like the list.
    private func put() {
        guard running, let feed else { panels.values.forEach { $0.leave() }; panels = [:]; watch(); return }
        let all = screens
        if locked { panels.values.forEach { $0.drop() } }
        // For a moment, while screens change, there may be none at all.
        if all.isEmpty { return }
        let places = seats; var left = panels
        for w in list where w.off != true {
            guard let seat = places[w.id], let s = all.first(where: { $0.id == seat.screen })?.screen else { continue }
            let f = Self.flip(seat.rect, area(s))
            if let p = panels[w.id] {
                left[w.id] = nil; p.show(w)
                if stretching?.id == w.id { p.snap(f) } else if trip?.widget.id != w.id { p.glide(f) }
            } else {
                let p = WidgetPanel(w, self, feed, f); panels[w.id] = p; p.come()
                // In case macOS doesn't tell that a new window can be seen.
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { [weak self, weak p] in p?.look(); self?.watch() }
            }
        }
        for (id, p) in left { p.leave(); panels[id] = nil }
        if list.contains(where: { $0.kind == .note }) { feed.note.load() }
        watch()
    }

    // MARK: What can be seen

    /// The settings show all of them for the moment.
    var peeks = false { didSet { if peeks != oldValue { watch() } } }
    /// Only what someone can see costs anything.
    private func watch() {
        let there = Set(list.filter { panels[$0.id]?.spot.seen == true }.map(\.kind))
        // Prices are only asked for while their widget can be seen, or is to tell about large moves. Never for a picture in the settings.
        Stocks.shared.follow(Stocks.wants(list.filter { w in panels[w.id].map { $0.spot.seen || w.tell == true } ?? false }))
        let kinds = there.union(peeks ? [.mac, .graphs, .rings, .network, .disk] : [])
        feed?.health.follow(Self.needs(kinds))
        let sings = kinds.contains(.lyrics)
        if sings != Lyrics.shared.wanted { Lyrics.shared.wanted = sings; Lyrics.shared.follow(feed?.music.track) }
        if kinds.contains(where: \.ages) { if clock == nil { tick() } } else { clock?.invalidate(); clock = nil }
        if kinds.contains(.batteries) {
            if power == nil {
                let t = Timer(timeInterval: 900, repeats: true) { [weak self] _ in self?.devices() }
                t.tolerance = 120; RunLoop.main.add(t, forMode: .common); power = t
                devices()
            }
        } else { power?.invalidate(); power = nil }
    }
    static func needs(_ kinds: Set<WidgetKind>) -> Set<WidgetHealth.Need> {
        var n: Set<WidgetHealth.Need> = []
        if kinds.contains(.mac) { n.formUnion([.cpu, .memory, .gpu, .disk]) }
        if kinds.contains(.graphs) { n.formUnion([.cpu, .memory, .gpu, .lines]) }
        if kinds.contains(.rings) { n.formUnion([.cpu, .memory]) }
        if kinds.contains(.network) { n.insert(.net) }
        if kinds.contains(.disk) { n.insert(.disk) }
        return n
    }
    /// macOS doesn't tell when the battery of a mouse gets lower, so it's asked now and then.
    private func devices() { if Date().timeIntervalSince(asked) > 600 { asked = Date(); feed?.monitor.refresh() } }
    private func tick() {
        clock?.invalidate(); clock = nil
        guard running, let feed, list.contains(where: { $0.kind.ages && panels[$0.id]?.spot.seen == true }) else { return }
        let now = Date()
        withAnimation(.easeInOut(duration: 0.4)) { feed.minute.now = now }
        // At the start of the next minute.
        let t = Timer(fire: Date(timeIntervalSinceReferenceDate: (now.timeIntervalSinceReferenceDate / 60).rounded(.down) * 60 + 60.02), interval: 0, repeats: false) { [weak self] _ in self?.tick() }
        t.tolerance = 0.3; RunLoop.main.add(t, forMode: .common); clock = t
    }

    // MARK: Dragging

    /// One that's being dragged: from the desktop, or a new one out of the notch.
    private final class Trip {
        let widget: DeskWidget, panel: WidgetPanel, fresh: Bool, grip: CGPoint
        /// Letting go in here puts nothing on the desktop.
        let home: CGRect
        var to: (screen: String, rect: CGRect, area: CGSize)?
        init(_ w: DeskWidget, _ p: WidgetPanel, fresh: Bool, grip: CGPoint, home: CGRect) { (widget, panel, self.fresh, self.grip, self.home) = (w, p, fresh, grip, home) }
    }
    private var trip: Trip?, hands: [Any] = [], shade: WidgetShade?
    private static var pressed: Bool { NSEvent.pressedMouseButtons & 1 == 1 }

    /// The pointer has begun to pull at one on the desktop.
    func pull(_ id: UUID) {
        guard trip == nil, !locked, Self.pressed, let w = list.first(where: { $0.id == id }), let p = panels[id] else { return }
        let m = NSEvent.mouseLocation
        go(Trip(w, p, fresh: false, grip: CGPoint(x: m.x - p.frame.minX, y: m.y - p.frame.minY), home: .null))
    }
    /// A new one comes out of the notch and hangs at the pointer by its middle. `home` is where it came from, on the screen.
    func pull(_ kind: WidgetKind, from home: CGRect) {
        guard trip == nil, running, let feed, list.count < Self.most, Self.pressed else { return }
        let w = DeskWidget(kind), z = w.size.points, m = NSEvent.mouseLocation
        let p = WidgetPanel(w, self, feed, CGRect(x: m.x - z.width / 2, y: m.y - z.height / 2, width: z.width, height: z.height))
        p.lift(true); p.come(0.15)
        go(Trip(w, p, fresh: true, grip: CGPoint(x: z.width / 2, y: z.height / 2), home: home))
    }
    private func go(_ t: Trip) {
        trip = t; t.panel.held(true)
        // The page in the notch may be gone before the button is up, so the events themselves are followed.
        let kinds: NSEvent.EventTypeMask = [.leftMouseDragged, .leftMouseUp]
        if let h = NSEvent.addLocalMonitorForEvents(matching: kinds, handler: { [weak self] e in self?.follow(e.type == .leftMouseUp); return e }) { hands.append(h) }
        if let h = NSEvent.addGlobalMonitorForEvents(matching: kinds, handler: { [weak self] e in self?.follow(e.type == .leftMouseUp) }) { hands.append(h) }
        follow(false)
    }
    private func follow(_ up: Bool) {
        guard let t = trip else { return }
        if up || !Self.pressed { return land() }
        let m = NSEvent.mouseLocation
        t.panel.setFrameOrigin(CGPoint(x: m.x - t.grip.x, y: m.y - t.grip.y))
        // Over the settings window it gets pale: let go there and it's off the desktop.
        let back = overSettings(t, m)
        t.panel.alphaValue = back ? 0.5 : 1
        if back { t.to = nil; shade?.leave(); return }
        guard !t.home.contains(m), let s = screens.first(where: { NSMouseInRect(m, $0.screen.frame, false) }) else { t.to = nil; shade?.leave(); return }
        let a = area(s.screen), f = t.panel.frame
        guard let r = WidgetGrid.land(CGRect(x: f.minX - a.minX, y: a.maxY - f.maxY, width: f.width, height: f.height), taken(s.id, but: t.widget.id), a.size) else { t.to = nil; shade?.leave(); return }
        t.to = (s.id, r, a.size)
        if shade == nil { shade = WidgetShade() }
        shade?.show(Self.flip(r, a), under: t.panel)
    }
    private func land() {
        guard let t = trip else { return }
        let to = t.to, back = overSettings(t, NSEvent.mouseLocation)
        letGo(t)
        t.panel.alphaValue = 1
        if back { if t.fresh { t.panel.leave() } else { put(); remove(t.widget.id) }; return }
        guard let to else { if t.fresh { t.panel.leave() } else { put() }; return }
        var w = list.first { $0.id == t.widget.id } ?? t.widget
        w.screen = to.screen; w.sit(to.rect, to.area)
        if t.fresh || list.first(where: { $0.id == w.id }) != w { mark() }
        if t.fresh { panels[w.id] = t.panel; withAnimation(.open) { list.append(w) } } else if let i = list.firstIndex(where: { $0.id == w.id }) { list[i] = w }
        save(); put()
        if t.fresh { DispatchQueue.main.asyncAfter(deadline: .now() + 0.32) { [weak self, weak p = t.panel] in if self?.trip?.panel !== p { p?.lift(false) } } }
    }
    /// Whether the settings window is what lies under the pointer, leaving the one being carried aside.
    private func overSettings(_ t: Trip, _ m: NSPoint) -> Bool {
        guard let w = SettingsWindow.shared.window, w.isVisible, w.frame.contains(m) else { return false }
        // Not through another app's window. One of ours in front, such as the shadow where it would land, doesn't count.
        return NSApp.window(withWindowNumber: NSWindow.windowNumber(at: m, belowWindowWithWindowNumber: t.panel.windowNumber)) != nil
    }
    private func letGo(_ t: Trip) {
        trip = nil; hands.forEach { NSEvent.removeMonitor($0) }; hands = []
        shade?.leave(); t.panel.held(false)
    }
    /// Something else came in between, so it goes back to where it was.
    private func stopTrip() { if let t = trip { letGo(t); t.panel.alphaValue = 1; if t.fresh { t.panel.leave() } } }
}

/// What a widget's window shows, and whether anyone can see it.
final class WidgetSpot: ObservableObject {
    @Published var widget: DeskWidget
    @Published var seen = false
    @Published var selected = false
    /// Whether it was selected already when the last click began.
    var again = false
    init(_ w: DeskWidget) { widget = w }
}

/// The window of one widget, exactly as large as it, so every click beside it goes to what's behind.
final class WidgetPanel: PickPanel {
    let spot: WidgetSpot
    private var goal: CGRect
    // Liquid glass is only clear in a window that macOS draws as the active one, which this one never is. Otherwise it's a flat
    // gray. These are AppKit's own questions about that, without a public way. A macOS that doesn't ask them isn't changed.
    @objc(_hasActiveAppearance) func looksActive() -> Bool { true }
    @objc(_hasActiveAppearanceIgnoringKeyFocus) func looksActiveWithoutKeys() -> Bool { true }
    init(_ w: DeskWidget, _ k: WidgetKeeper, _ feed: WidgetFeed, _ f: CGRect) {
        spot = WidgetSpot(w); goal = f
        super.init(contentRect: f, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false; backgroundColor = .clear; hasShadow = true; isMovable = false; isReleasedWhenClosed = false; hidesOnDeactivate = false; animationBehavior = .none
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        appearance = NSAppearance(named: .darkAqua)
        let id = w.id
        // The size comes from here and not from what's in it, so the window can never end up empty.
        contentView = HostView(rootView: WidgetFace(spot: spot, keeper: k, feed: feed) { [weak k] in k?.pull(id) })
        setFrame(f, display: false); lift(false)
        pickable = { [weak k] in k?.locked == false }
        erase = { [weak k] in DispatchQueue.main.async { k?.erase(id) } }
        marked = { [weak s = spot] on in withAnimation(.small) { s?.selected = on } }
    }
    override func sendEvent(_ e: NSEvent) {
        if e.type == .leftMouseDown { spot.again = selected }
        super.sendEvent(e)
    }
    override func constrainFrameRect(_ r: NSRect, to s: NSScreen?) -> NSRect { r }

    /// Under all windows, and over what takes the clicks on the clock. The clock itself lies deeper, but Finder's icons fill the whole screen there and would take every click. While a new one comes out of the notch it's above that.
    func lift(_ up: Bool) { level = up ? NSWindow.Level(rawValue: NSWindow.Level.mainMenu.rawValue + 5) : NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopIconWindow)) + 2) }
    func show(_ w: DeskWidget) { if w != spot.widget { withAnimation(.open) { spot.widget = w }; settle() } }
    func held(_ on: Bool) { orderFrontRegardless(); NSAnimationContext.runAnimationGroup { $0.duration = 0.15; animator().alphaValue = on ? 0.88 : 1 } }
    func look() { let v = occlusionState.contains(.visible); if v != spot.seen { spot.seen = v }; if v { Backdrop.shared.look(); settle() } }

    func come(_ takes: Double = 0.4) { alphaValue = 0; orderFrontRegardless(); NSAnimationContext.runAnimationGroup { $0.duration = takes; animator().alphaValue = 1 }; settle() }
    func leave() { drop(); ignoresMouseEvents = true; NSAnimationContext.runAnimationGroup({ $0.duration = 0.25; animator().alphaValue = 0 }) { self.orderOut(nil) } }
    /// Right away, while its corner is pulled.
    func snap(_ f: CGRect) { goal = f; setFrame(f, display: true); settle() }
    func glide(_ f: CGRect) {
        guard f != goal || f != frame else { return }
        goal = f
        guard Animation.flows else { setFrame(f, display: true); return settle() }
        NSAnimationContext.runAnimationGroup({
            $0.duration = 0.28; $0.timingFunction = CAMediaTimingFunction(controlPoints: 0.2, 0.9, 0.3, 1); animator().setFrame(f, display: true)
        }) { [weak self] in self?.settle() }
    }
    /// macOS makes the shadow from what's drawn, which is there a moment later.
    private func settle() { DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) { [weak self] in self?.invalidateShadow() } }
}

/// Shows where a widget will land.
final class WidgetShade: NSPanel {
    private struct Mark: View {
        var body: some View {
            let shape = RoundedRectangle(cornerRadius: 28, style: .continuous)
            shape.fill(.white.opacity(0.14)).overlay { shape.strokeBorder(.white.opacity(0.6), style: StrokeStyle(lineWidth: 1.5, dash: [6, 5])) }
        }
    }
    private var goal = CGRect.zero, out = true
    init() {
        super.init(contentRect: CGRect(x: 0, y: 0, width: 160, height: 176), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false; backgroundColor = .clear; hasShadow = false; isReleasedWhenClosed = false; hidesOnDeactivate = false; animationBehavior = .none; ignoresMouseEvents = true; alphaValue = 0
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        contentView = HostView(rootView: Mark())
    }
    override var canBecomeKey: Bool { false }
    override func constrainFrameRect(_ r: NSRect, to s: NSScreen?) -> NSRect { r }
    /// On the desktop it's right under the widget, and for a new one under the notch that it comes out of.
    func show(_ f: CGRect, under p: NSWindow) {
        guard out || f != goal else { return }
        goal = f
        if out {
            out = false; level = p.level.rawValue > 0 ? NSWindow.Level(rawValue: NSWindow.Level.mainMenu.rawValue + 2) : p.level; setFrame(f, display: true); order(.below, relativeTo: p.windowNumber)
            NSAnimationContext.runAnimationGroup { $0.duration = 0.15; animator().alphaValue = 1 }
        } else if Animation.flows {
            NSAnimationContext.runAnimationGroup { $0.duration = 0.14; $0.timingFunction = CAMediaTimingFunction(name: .easeOut); animator().setFrame(f, display: true) }
        } else { setFrame(f, display: true) }
    }
    func leave() {
        guard !out else { return }
        out = true
        NSAnimationContext.runAnimationGroup({ $0.duration = 0.15; animator().alphaValue = 0 }) { [weak self] in if self?.out == true { self?.orderOut(nil) } }
    }
}
