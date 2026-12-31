import AppKit
import Combine
import SwiftUI

/// Our own dock, as it was chosen.
struct DockBook: Codable, Equatable {
    var on = false
    /// One of DockLook.all.
    var design = 0
    /// The bottom, the left or the right edge.
    var side = 0
    /// Goes away by itself, and comes back when the pointer is at the edge.
    var hides = false
    /// As for the clock on the desktop: 1 is the main screen, 2 the second and so on, 0 is all of them.
    var screen = 1
    /// In percent.
    var size = 100
    var names = true, previews = true, badges = true
    var song = true, signs = true, time = true, bell = true
    /// A magnifier that opens the search of the notch.
    var search = true
    /// Rings for processor and memory, the network's speed, the free space and a large clock. Each is off until wanted.
    var rings = false, net = false, disk = false, bigClock = false
    /// Icons grow under the pointer, and the dock's edge rises with them.
    var grows = true
    /// Makes room while a window reaches over its place.
    var clears = false
    /// Up to 4.3 it made room unless told otherwise, and seemed to be gone. Whoever had it that way is moved to always
    /// there, once. A dock without this was saved by such a version.
    var eased = true
    /// Apple's Dock doesn't even come out when the pointer touches the edge. For that it has to restart once.
    var firm = false
    /// What's kept in it, as paths. Nil until it was on for the first time, then it begins with what's in Apple's Dock.
    var apps: [String]?, folders: [String]?
    /// What it lies on, and a color of its own for that. Nil is the same as the notch.
    var surface: Surface?, color: Int?
    /// The room between the icons, in percent of the design's, and a color that they're tinted in. Nil leaves them as they are.
    var spacing = 100, tint: Int?
    /// How many of the kept apps come before Finder, and whether the Trash is at the beginning.
    var finderAt = 0, trashFirst = false
    /// Set once something was moved, added or taken out in ours. Until then it follows the order of Apple's Dock.
    var arranged = false
}
extension DockBook {
    init(from d: Decoder) throws {
        self.init()
        let c = try d.container(keyedBy: CodingKeys.self)
        func get<T: Decodable>(_ k: CodingKeys, _ v: inout T) throws { v = try c.decodeIfPresent(T.self, forKey: k) ?? v }
        try get(.on, &on); try get(.design, &design); try get(.side, &side); try get(.hides, &hides); try get(.screen, &screen); try get(.size, &size)
        try get(.names, &names); try get(.previews, &previews); try get(.badges, &badges); try get(.song, &song); try get(.signs, &signs); try get(.time, &time); try get(.firm, &firm)
        try get(.bell, &bell); try get(.search, &search); try get(.grows, &grows); try get(.clears, &clears)
        if !c.contains(.eased) { clears = false }
        try get(.spacing, &spacing); try get(.arranged, &arranged); try get(.finderAt, &finderAt); try get(.trashFirst, &trashFirst); tint = try c.decodeIfPresent(Int.self, forKey: .tint)
        spacing = max(50, min(220, spacing)); finderAt = max(0, finderAt)
        try get(.rings, &rings); try get(.net, &net); try get(.disk, &disk); try get(.bigClock, &bigClock)
        surface = (try? c.decodeIfPresent(Surface.self, forKey: .surface)) ?? nil; color = try c.decodeIfPresent(Int.self, forKey: .color)
        apps = try c.decodeIfPresent([String].self, forKey: .apps); folders = try c.decodeIfPresent([String].self, forKey: .folders)
        side = max(0, min(2, side)); design = max(0, min(DockLook.all.count - 1, design)); size = max(70, min(140, size)); screen = max(0, screen)
    }
    static var kept: DockBook {
        get { UserDefaults.standard.data(forKey: "dock").flatMap { try? JSONDecoder().decode(DockBook.self, from: $0) } ?? DockBook() }
        set { UserDefaults.standard.set(try? JSONEncoder().encode(newValue), forKey: "dock") }
    }
    /// 0 slides away while a window is under it, 1 is always there, 2 only comes to the pointer at the edge.
    var showing: Int {
        get { hides ? 2 : clears ? 0 : 1 }
        set { hides = newValue == 2; clears = newValue != 1 }
    }
    /// The edge it's at. One of the designs only stands at the left.
    var edge: Int { DockLook.all[design].stands ? 1 : side }
    /// Which screens have it. If the chosen one is gone, it's on the main one until it's back.
    func shown(_ count: Int) -> Range<Int> { var d = Desk(); d.screen = screen; return d.shown(count) }
}

/// One picture in the dock.
struct DockItem: Identifiable, Equatable {
    enum Kind { case app, folder, trash }
    /// What an app is called inside macOS. Its place can change, for example Safari's, which has two.
    var id: String, path: String, name: String, kind = Kind.app, kept = true
    var pids: [pid_t] = []
    var open: Bool { !pids.isEmpty }
    static let finder = "com.apple.finder", trash = "trash"
}

/// One of the designs, in points at 100 percent.
struct DockLook: Equatable {
    enum Kind { case one, bar, islands, classic }
    var name: String, kind = Kind.one, tall: CGFloat = 74, icon: CGFloat = 50, gap: CGFloat = 10, corner: CGFloat = 26, edge: CGFloat = 18, air: CGFloat = 14
    /// How much the icons grow under the pointer. Where they don't, a light ground shows what it's on.
    var grow: CGFloat = 1
    /// Whether the song, the signs and the time have a place, how large the cover is, and whether there's a ground.
    var parts = true, cover: CGFloat = 40, ground = true
    /// How far it curves outwards where it meets the edge of the screen, and whether its other edge rises under the pointer.
    var flare: CGFloat = 0, rises = false
    /// Made to stand at the left edge.
    var stands = false
    static let hump: CGFloat = 11
    var pad: CGFloat { (tall - icon) / 2 }
    var line: CGFloat { max(28, tall - 36) }
    /// From one end of the screen to the other.
    var full: Bool { kind != .one }
    static let dock = DockLook(name: "Dock", rises: true)
    static let all = [
        DockLook(name: "Notch", tall: 56, icon: 40, gap: 8, corner: 18, edge: 0, grow: 0.7, cover: 36, flare: 12, rises: true),
        dock,
        DockLook(name: "Bar", kind: .bar, tall: 50, icon: 36, gap: 8, corner: 0, edge: 0, air: 16, grow: 0, cover: 36),
        DockLook(name: "Islands", kind: .islands, tall: 56, icon: 40, gap: 8, corner: 22, edge: 12, air: 12, grow: 0.7),
        DockLook(name: "Classic", kind: .classic, tall: 48, icon: 30, gap: 8, corner: 0, edge: 0, air: 14, grow: 0, cover: 34),
        DockLook(name: "Small", tall: 46, icon: 32, gap: 7, corner: 20, edge: 12, air: 9, grow: 0.7, parts: false),
        DockLook(name: "Only icons", tall: 74, icon: 54, gap: 14, corner: 0, edge: 10, air: 10, parts: false, ground: false),
        // New ones go at the end, because what's saved says them by number.
        DockLook(name: "Side bar", kind: .bar, tall: 56, icon: 38, gap: 8, corner: 0, edge: 0, air: 14, grow: 0, cover: 36, stands: true)]
}

/// Ready sets, for the menu of the dock. What's kept in it, and whether it's on, stays as it is.
enum DockPreset: CaseIterable {
    case simple, dashboard, side, quiet
    var name: String {
        switch self {
        case .simple: return "Simple"
        case .dashboard: return "With the Mac's numbers"
        case .side: return "Bar at the left"
        case .quiet: return "Only icons, out of the way"
        }
    }
    func apply(_ b: inout DockBook) {
        b.side = 0; b.hides = false; b.spacing = 100; b.trashFirst = false; b.song = true; b.signs = true; b.search = true; b.time = true; b.rings = false; b.net = false; b.disk = false; b.bigClock = false
        switch self {
        case .simple: b.design = 1
        case .dashboard: b.design = 2; b.rings = true; b.net = true; b.disk = true; b.bigClock = true
        case .side: b.design = DockLook.all.count - 1; b.side = 1; b.rings = true; b.bigClock = true
        case .quiet: b.design = 6; b.hides = true
        }
    }
}

/// Where everything is along the dock, and how it makes room for what's under the pointer. Only numbers, in points.
struct DockRow: Equatable {
    /// `word` is the room for a name beside the icon.
    struct Cell: Equatable, Identifiable { var id: String, at: CGFloat, long: CGFloat, grows: Bool, word: CGFloat = 0 }
    static let song = "|song", signs = "|signs", time = "|time", bell = "|bell", rings = "|rings", net = "|net", disk = "|disk", clock = "|clock", search = "|search"
    private(set) var cells: [Cell] = [], total: CGFloat = 0, k: CGFloat = 1, look = DockLook.dock
    /// The room it needs at least. More than there is means it has to be smaller.
    private(set) var need: CGFloat = 0
    /// Where each ground begins and ends, and which of them grows, with its cells.
    private(set) var plates: [ClosedRange<CGFloat>] = [], main = 0, own = 0..<0

    private typealias Piece = (id: String, long: CGFloat, gap: CGFloat, grows: Bool, word: CGFloat)
    /// The apps, the folders with the trash, and at the end the parts with a width of their own.
    /// - Parameters:
    ///   - words: How wide the names beside the apps are, for the design that has them.
    ///   - room: How long it is when it goes from one end to the other.
    init(apps: [String] = [], folders: [String] = [], parts: [(String, CGFloat)] = [], words: [String: CGFloat] = [:], look m: DockLook = DockLook.dock, room: CGFloat = 0, k: CGFloat = 1) {
        self.k = k; look = m
        var icons: [Piece] = [], song: [Piece] = [], rest: [Piece] = []
        for a in apps {
            let w = words[a] ?? 0, after = icons.last.map { $0.word > 0 } ?? false
            icons.append((a, m.icon * k + (w > 0 ? 8 * k + w : 0), after ? m.gap + 10 : m.gap, true, w))
        }
        for (i, f) in folders.enumerated() {
            if i == 0, !icons.isEmpty, !m.full { icons.append(("|line", 1, m.air, false, 0)) }
            let after = icons.last.map { $0.word > 0 } ?? false
            icons.append((f, m.icon * k, i == 0 && !m.full ? m.air : after ? m.gap + 10 : m.gap, true, 0))
        }
        for (i, p) in parts.enumerated() where m.parts {
            // The time and the bell belong to the signs beside them.
            let line = i == 0 || p.0 == Self.song || p.0 == Self.signs || parts[i - 1].0 == Self.song
            let apart = p.0 == Self.song && m.full && m.kind != .classic
            if apart { song.append((p.0, p.1, m.air, false, 0)); continue }
            if line, m.kind == .one || (m.kind == .classic && !rest.isEmpty) { rest.append(("|line" + p.0, 1, m.air, false, 0)) }
            rest.append((p.0, p.1, m.air, false, 0))
        }
        func long(_ l: [Piece]) -> CGFloat { l.isEmpty ? 0 : l.enumerated().reduce(2 * m.air * k) { $0 + $1.element.long + ($1.offset == 0 ? 0 : $1.element.gap * k) } }
        func put(_ l: [Piece], _ from: CGFloat) {
            var x = from + m.air * k
            for (i, p) in l.enumerated() { if i > 0 { x += p.gap * k }; cells.append(Cell(id: p.id, at: x, long: p.long, grows: p.grows, word: p.word)); x += p.long }
        }
        guard m.full else {
            // A line at the very beginning would separate nothing.
            if icons.isEmpty, rest.first?.id.hasPrefix("|line") == true { rest.removeFirst() }
            let l = icons + rest
            put(l, 0); total = long(l); need = total; own = 0..<cells.count
            if !l.isEmpty { plates = [0...total] }
            return
        }
        let a = long(song), b = long(icons), c = long(rest), between: CGFloat = m.kind == .islands ? 8 * k : 0
        need = a + b + c + (a > 0 ? between : 0) + (c > 0 ? between : 0); total = max(room, need)
        // In the middle of the screen as long as nothing is in the way.
        let from = m.kind == .classic ? 0 : max(a > 0 ? a + between : 0, min((total - b) / 2, total - b - (c > 0 ? c + between : 0)))
        put(song, 0); own = cells.count..<(cells.count + icons.count); put(icons, from); put(rest, total - c)
        guard m.kind == .islands else { plates = [0...total]; return }
        if a > 0 { plates.append(0...a) }
        if b > 0 { main = plates.count; plates.append(from...(from + b)) }
        if c > 0 { plates.append((total - c)...total) }
    }
    /// All of it for a screen, with the names only while there's room for them, and a little smaller when the screen isn't large enough.
    static func of(_ b: DockBook, _ apps: [DockItem], _ folders: [DockItem], _ track: Track?, _ battery: Bool, _ style: Style, _ upright: Bool, _ side: CGFloat) -> DockRow {
        var m = DockLook.all[b.design]; if !b.grows { m.grow = 0 }
        m.gap *= CGFloat(b.spacing) / 100
        // The Trash at the beginning stands with the apps.
        let first = b.trashFirst ? folders.filter { $0.kind == .trash }.map(\.id) : [], after = folders.map(\.id).filter { !first.contains($0) }
        let room = m.full ? side - 2 * m.edge : side - 100, k = CGFloat(b.size) / 100
        func make(_ k: CGFloat, _ named: Bool) -> DockRow {
            var w: [String: CGFloat] = [:]
            if named { for a in apps where a.open { w[a.id] = Self.wide(a.name) * k } }
            return DockRow(apps: first + apps.map(\.id), folders: after, parts: DockParts.sizes(b, track, battery, style, upright, k), words: w, look: m, room: room, k: k)
        }
        if m.kind == .classic, !upright, b.names { let r = make(k, true); if r.need <= room { return r } }
        let r = make(k, false)
        return r.need <= room ? r : make(max(0.4, k * room / r.need), false)
    }
    private static func wide(_ name: String) -> CGFloat { min(130, Letters.wide(name, 13, .medium) + 2) }

    /// 0.44 more right under the pointer, 0.16 one place further, and nothing from the second place on, without a corner anywhere.
    static func more(_ far: CGFloat) -> CGFloat {
        let r = abs(far) / 2
        return r >= 1 ? 0 : 0.44 * pow(cos(r * .pi / 2), 2.919)
    }
    /// Where a cell begins, and how much larger it is.
    struct Spot: Equatable { var at: CGFloat, scale: CGFloat }
    /// The point under the pointer stays under it, everything else on the same ground makes room to both sides.
    func spread(_ p: CGFloat?, _ much: CGFloat) -> (spots: [Spot], plates: [ClosedRange<CGFloat>]) {
        guard let p, much > 0, look.grow > 0, plates.indices.contains(main), !own.isEmpty else { return (cells.map { Spot(at: $0.at, scale: 1) }, plates) }
        let step = (look.icon + look.gap) * k, whole = plates[main], here = max(whole.lowerBound, min(whole.upperBound, p))
        let scales = cells.map { $0.grows ? 1 + Self.more((p - $0.at - $0.long / 2) / step) * much * look.grow : 1 }
        /// How much is added before a point.
        func added(_ x: CGFloat) -> CGFloat {
            var sum: CGFloat = 0
            for (c, s) in zip(cells, scales) where s > 1 { sum += max(0, min(c.long, x - c.at)) * (s - 1) }
            return sum
        }
        let off = added(here); var l = plates
        l[main] = (whole.lowerBound - off)...(whole.upperBound + added(whole.upperBound) - off)
        return (cells.indices.map { own.contains($0) ? Spot(at: cells[$0].at + added(cells[$0].at) - off, scale: scales[$0]) : Spot(at: cells[$0].at, scale: 1) }, l)
    }
    /// Where something dropped there would go: before which of the kept ones, and the cell that the mark stands beside.
    func landing(_ p: CGFloat, _ kept: [String]) -> (before: String?, mark: DockMark?) {
        let mine = cells.filter { kept.contains($0.id) }
        if let c = mine.first(where: { $0.at + $0.long / 2 > p }) { return (c.id, DockMark(id: c.id, after: false)) }
        return (nil, (mine.last ?? cells.first).map { DockMark(id: $0.id, after: true) })
    }
    /// What the pointer is on. The gaps belong to both sides.
    func hit(_ p: CGFloat) -> Cell? {
        let half = look.gap * k / 2
        return cells.first { !$0.id.hasPrefix("|line") && p >= $0.at - half && p < $0.at + $0.long + half }
    }
}

/// A place between two icons, said by one of them, so that it moves with it while the icons grow.
struct DockMark: Equatable { var id: String, after: Bool }

/// What's in Apple's Dock, only to begin with the same.
enum AppleTiles {
    static func read(_ key: String) -> [String] {
        let dock = "com.apple.dock" as CFString
        CFPreferencesAppSynchronize(dock)
        return paths(CFPreferencesCopyAppValue(key as CFString, dock))
    }
    static func paths(_ list: Any?) -> [String] {
        (list as? [[String: Any]] ?? []).compactMap { t in
            guard let d = t["tile-data"] as? [String: Any], let f = d["file-data"] as? [String: Any], let s = f["_CFURLString"] as? String, !s.isEmpty else { return nil }
            // An address, or in old ones only a path.
            let u = s.hasPrefix("file:") ? URL(string: s) : s.hasPrefix("/") ? URL(fileURLWithPath: s) : nil
            guard let p = u?.path, p.count > 1 else { return nil }
            return p
        }
    }
    /// A Mac on which nobody ever changed the Dock may not have a list at all.
    static let plain = ["/System/Applications/Apps.app", "/System/Applications/Launchpad.app", "/Applications/Safari.app", "/System/Applications/Messages.app", "/System/Applications/Mail.app", "/System/Applications/Photos.app", "/System/Applications/Calendar.app", "/System/Applications/Notes.app", "/System/Applications/Music.app", "/System/Applications/System Settings.app"]
}

/// The numbers on the icons. macOS keeps them for every app, open to all, so this needs no permission.
enum DockBadges {
    private static func find<T>(_ name: String, as: T.Type) -> T? {
        guard let h = dlopen("/System/Library/Frameworks/CoreServices.framework/CoreServices", RTLD_LAZY), let s = dlsym(h, name) else { return nil }
        return unsafeBitCast(s, to: T.self)
    }
    private static let all = find("_LSCopyRunningApplicationArray", as: (@convention(c) (Int32) -> Unmanaged<CFArray>?).self)
    private static let info = find("_LSCopyApplicationInformation", as: (@convention(c) (Int32, CFTypeRef, CFTypeRef?) -> Unmanaged<CFDictionary>?).self)
    /// By the name of the app. Takes a moment, so it's never asked for on the main thread.
    static func read() -> [String: String] {
        guard let all, let info, let list = all(-2)?.takeRetainedValue() as? [AnyObject] else { return [:] }
        var found: [String: String] = [:]
        for a in list {
            guard let d = info(-2, a, nil)?.takeRetainedValue() as? [String: Any], let id = d["CFBundleIdentifier"] as? String, let t = text(d["StatusLabel"]) else { continue }
            found[id] = t
        }
        return found
    }
    static func text(_ v: Any?) -> String? {
        guard let s = (v as? [String: Any])?["label"] as? String, !s.isEmpty else { return nil }
        return s.count > 4 ? String(s.prefix(3)) + "\u{2026}" : s
    }
}

/// The icons, each taken once and as large as it can get in the dock.
enum DockIcons {
    /// Icons have a margin of their own, some more and some less. Without it they're all as large as they should be.
    static func picture(_ i: NSImage, _ px: Int) -> CGImage? {
        let n = 128
        guard let small = draw(i, n, CGRect(x: 0, y: 0, width: n, height: n)), let d = small.data else { return nil }
        let b = d.assumingMemoryBound(to: UInt8.self), line = small.bytesPerRow
        var (x0, y0, x1, y1) = (n, n, -1, -1)
        for y in 0..<n { for x in 0..<n where b[y * line + x * 4 + 3] > 140 { x0 = min(x0, x); x1 = max(x1, x); y0 = min(y0, y); y1 = max(y1, y) } }
        guard x1 >= x0, y1 >= y0 else { return draw(i, px, CGRect(x: 0, y: 0, width: px, height: px))?.makeImage() }
        // Something really small isn't blown up.
        let side = max(CGFloat(max(x1 - x0, y1 - y0) + 1), CGFloat(n) * 0.74), z = CGFloat(px) / side, all = CGFloat(n) * z
        let midX = CGFloat(x0 + x1 + 1) / 2, midY = CGFloat(n) - CGFloat(y0 + y1 + 1) / 2
        return draw(i, px, CGRect(x: CGFloat(px) / 2 - midX * z, y: CGFloat(px) / 2 - midY * z, width: all, height: all))?.makeImage()
    }
    private static func draw(_ i: NSImage, _ px: Int, _ r: CGRect) -> CGContext? {
        guard let s = CGColorSpace(name: CGColorSpace.sRGB), let g = CGContext(data: nil, width: px, height: px, bitsPerComponent: 8, bytesPerRow: 0, space: s, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        g.interpolationQuality = .high
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(cgContext: g, flipped: false)
        i.draw(in: r, from: .zero, operation: .sourceOver, fraction: 1)
        NSGraphicsContext.restoreGraphicsState()
        return g
    }
}

/// Our dock: what's in it, on which screens it is, and what it does. While nothing changes and nobody points at it, it does nothing.
final class DockKeeper: ObservableObject {
    static let shared = DockKeeper()
    @Published private(set) var book = DockBook.kept
    /// Finder first, then what's kept, then what else is open.
    @Published private(set) var apps: [DockItem] = []
    @Published private(set) var folders: [DockItem] = []
    /// The app in front, those that are opening, and the numbers.
    @Published private(set) var front = ""
    @Published private(set) var opening: Set<String> = []
    @Published private(set) var badges: [String: String] = [:]
    @Published private(set) var icons: [String: CGImage] = [:]
    @Published private(set) var trashFull = false
    /// How many screens there are, for the settings.
    @Published private(set) var screens = max(1, NSScreen.screens.count)
    private(set) var state: NotchState?
    /// The numbers of this Mac, for the items that show them. Looked at only while one of them can be seen.
    let health = WidgetHealth()
    private let guardian = DockGuard()
    private var docks: [CGDirectDisplayID: DockScreen] = [:], watching: [(NotificationCenter, NSObjectProtocol)] = [], links: [AnyCancellable] = [], list: NSKeyValueObservation?
    private var cover: Timer?
    private var started = false, soon = false, asked = Date.distantPast, px = 0

    // MARK: What others use

    var on: Bool { get { book.on } set { change { $0.on = newValue } } }
    /// For the looks. Which apps are in it stays the person's own, and so does what happens to Apple's Dock.
    var data: Data? {
        get { var b = book; b.apps = nil; b.folders = nil; return try? JSONEncoder().encode(b) }
        set {
            guard let d = newValue, let n = try? JSONDecoder().decode(DockBook.self, from: d) else { return }
            change { b in let was = b; b = n; (b.apps, b.folders, b.firm, b.finderAt, b.arranged) = (was.apps, was.folders, was.firm, was.finderAt, was.arranged) }
        }
    }
    func change(_ f: (inout DockBook) -> Void) {
        var b = book; f(&b); guard b != book else { return }
        let was = book
        if b.on { Self.fill(&b) }
        withAnimation(.small) { book = b }
        DockBook.kept = b
        guard started else { return }
        if b.on != was.on { if b.on { begin() } else { end(quiet: false) }; return }
        guard b.on else { return }
        if b.firm != was.firm { guardian.hide(firm: b.firm) }
        if b.edge != was.edge || b.screen != was.screen || b.design != was.design { away() }
        rebuild(); lay()
    }
    /// Called once at the start, in every edition. One without a notch has no dock, but may have to put Apple's back.
    func start(_ s: NotchState) {
        guard !started else { return }
        DesktopIcons.start()
        guard Edition.notch else { guardian.tidy(); return }
        state = s
        if book.on { change { Self.fill(&$0) } }
        started = true
        let c = NotificationCenter.default
        watching.append((c, c.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in
            guard let self else { return }
            let n = max(1, NSScreen.screens.count)
            if n != self.screens { withAnimation(.small) { self.screens = n } }
            if self.book.on { self.lay() }
        }))
        if book.on { begin() } else { guardian.tidy() }
    }
    /// Before the app ends. When this returns, Apple's Dock is what it was.
    func stop() { if started, book.on { end(quiet: true) } }
    /// Begins again with what's in Apple's Dock.
    func again() { change { $0.apps = nil; $0.folders = nil; $0.arranged = false } }
    /// Takes Apple's order again if nothing was arranged here. It only reads what's there.
    private func follow() {
        guard book.on else { return }
        var b = book; Self.fill(&b)
        if b != book { change { Self.fill(&$0) } }
    }

    private static func fill(_ b: inout DockBook) {
        let files = FileManager.default
        let apps = AppleTiles.read("persistent-apps").filter { $0.hasSuffix(".app") }
        // Whether there's a folder at a place can be asked without looking into it.
        let folders = AppleTiles.read("persistent-others").filter { p in var d: ObjCBool = false; return files.fileExists(atPath: p, isDirectory: &d) && d.boolValue && !p.hasSuffix(".app") }
        mirror(&b, apps, folders)
        if b.apps == nil { b.apps = AppleTiles.plain.filter { files.fileExists(atPath: $0) } }
        if b.folders == nil { b.folders = files.urls(for: .downloadsDirectory, in: .userDomainMask).map(\.path) }
    }

    /// What Apple's Dock has, in its order, unless ours was arranged by hand. An empty list there says nothing.
    static func mirror(_ b: inout DockBook, _ apps: [String], _ folders: [String]) {
        if !apps.isEmpty, b.apps == nil || !b.arranged { b.apps = apps; if !b.arranged { b.finderAt = 0 } }
        if !folders.isEmpty, b.folders == nil || !b.arranged { b.folders = folders }
    }

    // MARK: On and off

    private func begin() {
        guard let s = state else { return }
        guardian.hide(firm: book.firm)
        let w = NSWorkspace.shared.notificationCenter
        func hear(_ n: Notification.Name, _ f: @escaping (String?) -> Void) {
            watching.append((w, w.addObserver(forName: n, object: nil, queue: .main) { m in
                f((m.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication).map(Self.id))
            }))
        }
        hear(NSWorkspace.willLaunchApplicationNotification) { [weak self] id in if let id { self?.hop(id) } }
        hear(NSWorkspace.didLaunchApplicationNotification) { [weak self] id in if let id { self?.calm(id) }; self?.look() }
        hear(NSWorkspace.didTerminateApplicationNotification) { [weak self] id in if let id { self?.calm(id) }; self?.look() }
        hear(NSWorkspace.didActivateApplicationNotification) { [weak self] id in
            guard let self else { return }
            if let id { self.calm(id); if id != self.front { self.front = id } }
            self.look(); self.ask()
            if self.cover != nil { self.uncover() }
        }
        hear(NSWorkspace.didWakeNotification) { [weak self] _ in guard let self, self.book.on else { return }; self.guardian.hide(firm: self.book.firm); self.ask(); self.lay() }
        hear(NSWorkspace.activeSpaceDidChangeNotification) { [weak self] _ in if self?.cover != nil { self?.uncover() } }
        // An app without an icon that gets one doesn't launch again, but the list changes.
        list = NSWorkspace.shared.observe(\.runningApplications) { [weak self] _, _ in DispatchQueue.main.async { self?.look() } }
        front = NSWorkspace.shared.frontmostApplication.map(Self.id) ?? ""
        // The width of the song, and whether there's one. The view draws the rest.
        s.music.$track.map { t in t.map { $0.title + "\n" + $0.artist } }.removeDuplicates().receive(on: DispatchQueue.main).sink { [weak self] _ in self?.lay() }.store(in: &links)
        s.battery.$power.map { $0 != nil }.removeDuplicates().receive(on: DispatchQueue.main).sink { [weak self] _ in self?.lay() }.store(in: &links)
        s.modes.$style.map { [$0.hours, $0.font, $0.search ? 1 : 0] }.removeDuplicates().receive(on: DispatchQueue.main).sink { [weak self] _ in self?.lay() }.store(in: &links)
        rebuild(); lay(); ask()
    }
    private func end(quiet: Bool) {
        let w = NSWorkspace.shared.notificationCenter
        watching.removeAll { c, o in if c === w { c.removeObserver(o); return true }; return false }
        links = []; list = nil; opening = []
        DockPeek.shared.close(now: true); DockPlayer.shared.close()
        docks.values.forEach { $0.leave(now: quiet) }; docks = [:]
        health.follow([])
        cover?.invalidate(); cover = nil
        guardian.show()
    }
    /// One that should be there and isn't comes back.
    func heal() {
        guard started, book.on else { return }
        if docks.isEmpty { lay() } else if !book.hides { docks.values.forEach { if !$0.covered { $0.rest() } } }
    }
    private func away() { DockPeek.shared.close(now: true); DockPlayer.shared.close(); docks.values.forEach { $0.leave(now: true) }; docks = [:] }
    private func lay() {
        guard started, book.on else { return }
        let all = NSScreen.screens; var left = docks
        for i in book.shown(all.count) {
            guard let id = Wallpaper.number(all[i]) else { continue }
            left[id] = nil
            if let d = docks[id] { d.on = all[i]; d.fit(); d.rest() } else { let d = DockScreen(all[i], self); docks[id] = d; d.fit(); d.come() }
        }
        for (id, d) in left { d.leave(now: true); docks[id] = nil }
        paint(); watch(); measure()
    }
    func measure() {
        var n: Set<WidgetHealth.Need> = []
        if book.on, DockLook.all[book.design].parts, docks.values.contains(where: { $0.hand.out }) {
            if book.rings { n.formUnion([.cpu, .memory]) }
            if book.net { n.insert(.net) }
            if book.disk { n.insert(.disk) }
        }
        health.follow(n)
    }
    /// macOS tells nobody when a window is moved or made larger, so it's looked at once a second, and only while that matters.
    private func watch() {
        // Set to stay, it stays over every window and makes way only in full screen, as for a video or a game.
        guard !book.hides else { cover?.invalidate(); cover = nil; docks.values.forEach { $0.covered = false; $0.filled = false }; return }
        if cover == nil {
            let t = Timer(timeInterval: 1, repeats: true) { [weak self] _ in self?.uncover() }
            t.tolerance = 0.3; RunLoop.main.add(t, forMode: .common); cover = t
        }
        uncover()
    }
    private func uncover() {
        guard let first = NSScreen.screens.first, state?.locked != true else { return }
        let smart = book.clears, spaced = NSApp.currentSystemPresentationOptions.contains(.fullScreen)
        let all = docks.values.map { d -> (DockScreen, CGRect, CGRect, CGSize) in
            func flip(_ r: CGRect) -> CGRect { CGRect(x: r.minX, y: first.frame.maxY - r.maxY, width: r.width, height: r.height) }
            return (d, flip(d.on.frame), flip(d.ground), d.on.visibleFrame.size)
        }
        DispatchQueue.global(qos: .utility).async {
            let l = NotchController.windows(), full = all.map { d in NotchController.fills(l, d.1, d.3) }
            let over = all.indices.map { i in smart ? DockKeeper.under(l, all[i].2) : full[i] && (spaced || DockKeeper.whole(l, all[i].1)) }
            // A late answer mustn't hide it after it was set to stay.
            DispatchQueue.main.async { guard self.cover != nil else { return }; for (i, a) in all.enumerated() { a.0.filled = smart ? full[i] : over[i]; a.0.covered = over[i] } }
        }
    }

    /// Whether the front window takes the whole display, the menu bar's place too, as many games do.
    static func whole(_ l: [NotchController.Seen], _ screen: CGRect) -> Bool {
        guard let w = NotchController.front(l, screen) else { return false }
        return w.width >= screen.width - 2 && w.height >= screen.height - 2
    }

    /// Whether any ordinary window, also one that fills the screen, reaches over the dock's place.
    static func under(_ l: [NotchController.Seen], _ ground: CGRect) -> Bool {
        l.contains { $0.layer == 0 && $0.box.width > 120 && $0.box.height > 80 && $0.box.intersects(ground) }
    }

    // MARK: What's in it

    static func id(_ a: NSRunningApplication) -> String { a.bundleIdentifier ?? a.bundleURL?.path ?? "\(a.processIdentifier)" }
    private static var names: [String: (id: String, name: String)] = [:]
    /// The name of an app that isn't open, from its own files.
    static func who(_ path: String) -> (id: String, name: String)? {
        guard FileManager.default.fileExists(atPath: path) else { return nil }
        if let n = names[path] { return n }
        let shown = FileManager.default.displayName(atPath: path), n = (id: Bundle(path: path)?.bundleIdentifier ?? path, name: shown.hasSuffix(".app") ? String(shown.dropLast(4)) : shown)
        names[path] = n
        return n
    }
    /// Several things tell of the same change, and one look is enough.
    private func look() {
        guard !soon else { return }
        soon = true
        DispatchQueue.main.async { [weak self] in guard let self else { return }; self.soon = false; self.follow(); self.rebuild(); self.lay() }
    }
    private func rebuild() {
        guard book.on else { return }
        let open = NSWorkspace.shared.runningApplications.filter { $0.activationPolicy == .regular && !$0.isTerminated }.map { a in
            DockItem(id: Self.id(a), path: a.bundleURL?.path ?? "", name: a.localizedName ?? "App", kept: false, pids: [a.processIdentifier])
        }
        func item(_ p: String) -> DockItem? { Self.who(p).map { DockItem(id: $0.id, path: p, name: $0.name) } }
        var own: [DockItem] = (book.apps ?? []).compactMap(item).filter { $0.id != DockItem.finder }
        if let finder = item("/System/Library/CoreServices/Finder.app") { own.insert(finder, at: min(book.finderAt, own.count)) }
        let l = Self.arrange(own, open)
        var f: [DockItem] = (book.folders ?? []).compactMap { p in Self.who(p).map { DockItem(id: p, path: p, name: $0.name, kind: .folder) } }
        f.append(DockItem(id: DockItem.trash, path: NSHomeDirectory() + "/.Trash", name: "Trash", kind: .trash))
        if l != apps || f != folders { withAnimation(.open) { apps = l; folders = f } }
    }
    /// The kept ones in their order, with what's open of them, then the others in the order they were opened. None comes twice.
    static func arrange(_ kept: [DockItem], _ open: [DockItem]) -> [DockItem] {
        var l: [DockItem] = [], at: [String: Int] = [:]
        for k in kept where at[k.id] == nil { at[k.id] = l.count; l.append(k) }
        for o in open { if let i = at[o.id] { l[i].pids += o.pids } else { at[o.id] = l.count; l.append(o) } }
        return l
    }
    func item(_ id: String) -> DockItem? { apps.first { $0.id == id } ?? folders.first { $0.id == id } }

    /// Takes the icons that are missing, beside the main thread.
    private func paint() {
        let scale = NSScreen.screens.map(\.backingScaleFactor).max() ?? 2, m = DockLook.all[book.design], want = Int(ceil(m.icon * (1 + DockRow.more(0) * m.grow) * CGFloat(book.size) / 100 * scale))
        let anew = want > px
        if anew { px = want }
        let l = (apps + folders).filter { (anew || icons[$0.id] == nil) && !$0.path.isEmpty }, n = px
        guard !l.isEmpty else { return }
        DispatchQueue.global(qos: .userInitiated).async {
            var new: [String: CGImage] = [:]
            for i in l where i.kind != .trash { autoreleasepool { new[i.id] = DockIcons.picture(NSWorkspace.shared.icon(forFile: URL(fileURLWithPath: i.path).resolvingSymlinksInPath().path), n) } }
            if l.contains(where: { $0.kind == .trash }) {
                new["trash"] = NSImage(named: NSImage.trashEmptyName).flatMap { DockIcons.picture($0, n) }
                new["trash full"] = NSImage(named: NSImage.trashFullName).flatMap { DockIcons.picture($0, n) }
            }
            DispatchQueue.main.async { withAnimation(.easeOut(duration: 0.15)) { self.icons.merge(new) { _, b in b } } }
        }
    }
    /// Asks for what nobody tells us: the numbers, the trash, Wi-Fi and the volume. When the pointer comes, and when another app is in front.
    func ask() {
        guard book.on, Date().timeIntervalSince(asked) > 2 else { return }
        asked = Date()
        if book.signs { state?.controls.refresh() }
        let numbers = book.badges
        DispatchQueue.global(qos: .utility).async {
            let b = numbers ? DockBadges.read() : [:], full = Self.trashHasSomething
            DispatchQueue.main.async {
                if b != self.badges { withAnimation(.small) { self.badges = b } }
                if full != self.trashFull { withAnimation(.small) { self.trashFull = full } }
            }
        }
    }
    /// macOS lets no app look into the trash, but the folder itself says how many things are in it.
    private static var trashHasSomething: Bool {
        var s = stat(), hidden = stat()
        let p = NSHomeDirectory() + "/.Trash"
        guard lstat(p, &s) == 0 else { return false }
        return Int(s.st_nlink) - 2 - (lstat(p + "/.DS_Store", &hidden) == 0 ? 1 : 0) > 0
    }

    // MARK: What it does

    private func hop(_ id: String) {
        guard !opening.contains(id) else { return }
        opening.insert(id)
        // An app that never says it's ready doesn't hop for ever.
        DispatchQueue.main.asyncAfter(deadline: .now() + 12) { [weak self] in self?.calm(id) }
    }
    private func calm(_ id: String) { if opening.contains(id) { opening.remove(id) } }

    func press(_ i: DockItem) {
        DockPeek.shared.close()
        switch i.kind {
        case .folder, .trash: NSWorkspace.shared.open(URL(fileURLWithPath: i.path))
        case .app:
            if i.open, i.id == front { hide(i) } else { open(i) }
        }
    }
    /// The same as a click in Apple's Dock: starts it, or brings it in front and gives it a window if it has none.
    func open(_ i: DockItem, _ files: [URL] = []) {
        guard !i.path.isEmpty else { i.pids.forEach { _ = NSRunningApplication(processIdentifier: $0)?.activate() }; return }
        if !i.open { hop(i.id) }
        let c = NSWorkspace.OpenConfiguration(); c.activates = true
        let done: (NSRunningApplication?, Error?) -> Void = { [weak self] _, e in
            DispatchQueue.main.async {
                self?.calm(i.id)
                if e != nil { self?.state?.did(files.isEmpty ? "\(i.name) didn't open" : "\(i.name) can't open that", bad: true) }
            }
        }
        let app = URL(fileURLWithPath: i.path)
        if files.isEmpty { NSWorkspace.shared.openApplication(at: app, configuration: c, completionHandler: done) } else { NSWorkspace.shared.open(files, withApplicationAt: app, configuration: c, completionHandler: done) }
    }
    func hide(_ i: DockItem) { i.pids.forEach { _ = NSRunningApplication(processIdentifier: $0)?.hide() } }
    func quit(_ i: DockItem) { i.pids.forEach { _ = NSRunningApplication(processIdentifier: $0)?.terminate() } }

    /// Never this app itself.
    func end(_ i: DockItem) { i.pids.filter { $0 != ProcessInfo.processInfo.processIdentifier }.forEach { _ = NSRunningApplication(processIdentifier: $0)?.forceTerminate() } }

    func keep(_ i: DockItem, _ yes: Bool) {
        guard i.kind != .trash, i.id != DockItem.finder else { return }
        change { b in
            b.arranged = true
            if i.kind == .folder { b.folders = (b.folders ?? []).filter { $0 != i.path } + (yes ? [i.path] : []); return }
            b.apps = (b.apps ?? []).filter { Self.who($0)?.id != i.id && $0 != i.path } + (yes && !i.path.isEmpty ? [i.path] : [])
        }
    }
    /// Takes an app to the place of another one. One that was only there because it's open is kept from then on.
    func move(_ id: String, to other: String) {
        guard id != other, let i = item(id), i.kind == .app, !i.path.isEmpty, let to = apps.firstIndex(where: { $0.id == other }), let from = apps.firstIndex(where: { $0.id == id }) else { return }
        var l = apps.filter { $0.kept || $0.id == id }.map(\.id).filter { $0 != id }
        // After the other one when it comes from the left, before it when it comes from the right.
        let near = l.firstIndex(of: other).map { from < to ? $0 + 1 : $0 } ?? l.count
        l.insert(id, at: near)
        put(l)
    }
    /// An app that was dropped on it.
    func add(_ files: [URL], before other: String?) {
        for u in files {
            guard let n = Self.who(u.path), n.id != DockItem.finder else { continue }
            var l = apps.filter(\.kept).map(\.id).filter { $0 != n.id }
            Self.places[n.id] = u.path
            l.insert(n.id, at: other.flatMap { l.firstIndex(of: $0) } ?? l.count)
            put(l)
        }
    }
    /// Folders that were dropped on it.
    func addFolders(_ l: [URL]) {
        withAnimation(.open) { change { b in b.arranged = true; for u in l where !(b.folders ?? []).contains(u.path) { b.folders = (b.folders ?? []) + [u.path] } } }
    }
    private static var places: [String: String] = [:]
    private func put(_ ids: [String]) {
        let away = (book.apps ?? []).filter { Self.who($0) == nil }
        let l = ids.filter { $0 != DockItem.finder }.compactMap { id in Self.places[id] ?? item(id)?.path }
        let finder = ids.firstIndex(of: DockItem.finder) ?? book.finderAt
        // What lies on a disk that isn't connected now comes back with it.
        withAnimation(.open) { change { $0.apps = l + away; $0.finderAt = finder; $0.arranged = true } }
    }
    func trash(_ files: [URL]) {
        NSWorkspace.shared.recycle(files) { [weak self] _, e in
            DispatchQueue.main.async { if e != nil { self?.state?.did("That couldn't go to the Trash", bad: true) }; self?.asked = .distantPast; self?.ask() }
        }
    }

    /// For the pictures: nothing is kept, and nothing happens to Apple's Dock.
    func pretend(_ b: DockBook, apps: [DockItem], folders: [DockItem], front: String, badges: [String: String], icons: [String: CGImage]) {
        (book, self.apps, self.folders, self.front, self.badges, self.icons) = (b, apps, folders, front, badges, icons)
    }
    func pretend(opening: Set<String>) { self.opening = opening }
}
