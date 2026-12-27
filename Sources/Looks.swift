import AppKit
import SwiftUI

/// Everything about the looks at once: the surface and its colors, the clock on the desktop, the wallpaper, the widgets and the dock.
/// Five come with the app, others can be saved, and the one before is always one click away.
final class Looks: ObservableObject {
    static let shared = Looks()

    /// How the widgets and the dock take part. What `get` returns is kept as it is and handed back to `set`. Nil means there's nothing.
    struct Hook { var get: () -> Data?, set: (Data?) -> Void }
    static var widgets: Hook?, dock: Hook?

    struct One: Codable, Equatable, Identifiable {
        var id = UUID().uuidString, name: String
        var surface = Surface.black, gradient = 0, gradientOne: Int?, gradientTwo: Int?, shade = 0, ground = 0, through = 0
        /// Those that come with the app have the color, so nobody's red stays on a black notch. The rest is only in saved ones.
        var accent: Int?, own: Double?, exact: Int?, corners: Int?
        /// The letters, and the design of the dock. Nil leaves them.
        var font: Int?, design: Int?, glassTint: Int?
        var desk = Desk()
        /// One of our pictures by its name, "own:" and a file, or nothing at all for the picture that was there before ours. Nil leaves it.
        var wall: String?
        /// Nil leaves them as they are, and empty means there were none.
        var widgets: Data?, dock: Data?, moving: Data?

        /// The rest of what was chosen stays.
        func on(_ was: Style) -> Style {
            var s = was
            (s.surface, s.gradient, s.shade, s.ground, s.through) = (surface, gradient, shade, ground, through)
            if let v = gradientOne { s.gradientOne = v }
            if let v = gradientTwo { s.gradientTwo = v }
            if let v = accent { s.accent = v }
            if let v = own { s.own = v }
            if let v = exact { s.exact = v }
            if let v = corners { s.corners = v }
            if let v = font { s.font = v }
            s.glassTint = glassTint ?? -1
            if s.surface == .gradient, s.gradient == Surface.oldPaper { (s.surface, s.gradient) = (.paper, 0) }
            return s
        }
        /// Which screens it's on, and whether the weather is under it, isn't a matter of looks.
        func on(_ was: Desk) -> Desk { var d = desk; d.screen = was.screen; d.weather = was.weather; d.song = was.song; return d }
    }

    /// The ones that come with the app. The widgets and the dock have the surface of the style, so they change along.
    static let ready: [One] = [
        One(id: "midnight", name: "Midnight", surface: .black, accent: 0, font: 0, design: 0, desk: clock(0, 100, 0.5, 0.34), wall: ours("space-milky-way", "Space")),
        One(id: "sakura", name: "Sakura", surface: .liquid, accent: 7, font: 2, design: 1, desk: clock(1, 90, 0.5, 0.2), wall: ours("calm-sakura", "Calm")),
        One(id: "lanterns", name: "Lanterns", surface: .frosted, accent: 2, font: 1, design: 3, desk: clock(2, 90, 0.2, 0.5), wall: ours("anime-lantern-lake", "Live")),
        One(id: "aurora", name: "Aurora", surface: .gradient, gradient: Surface.gradients.count, gradientOne: 0x1FA36B, gradientTwo: 0x6B4BD8, accent: 4, font: 5, design: 1, desk: clock(0, 90, 0.5, 0.2), wall: ours("space-northern-lights", "Space")),
        One(id: "nightdrive", name: "Night drive", surface: .graphite, accent: 5, font: 4, design: 2, desk: clock(3, 90, 0.8, 0.5), wall: ours("cars-rainy-night", "Cars")),
    ]
    /// Ours by its name, or the first of its section when that one isn't listed any more.
    private static func ours(_ id: String, _ section: String) -> String { (Scenery.all.first { $0.id == id } ?? Scenery.of(section).first)?.kept ?? "w-" + id }
    private static func clock(_ kind: Int, _ size: Int, _ x: Double, _ y: Double) -> Desk { var d = Desk(); (d.on, d.kind, d.size, d.x, d.y) = (true, kind, size, x, y); return d }

    /// The saved ones, and how it looked before the last one was put on.
    @Published private(set) var own: [One] = []
    @Published private(set) var before: One?
    private struct Kept: Codable { var own: [One] = [], before: One? }
    private let store: UserDefaults?
    init(_ store: UserDefaults? = .standard) {
        self.store = store
        if let k = store?.data(forKey: "looks").flatMap({ try? JSONDecoder().decode(Kept.self, from: $0) }) { (own, before) = (k.own, k.before) }
    }
    private func save() { store?.set(try? JSONEncoder().encode(Kept(own: own, before: before)), forKey: "looks"); tidy() }

    // MARK: Putting one on

    /// Puts one on and remembers how it was. `done` gets what went wrong, or nil.
    func wear(_ o: One, done: @escaping (String?) -> Void) {
        // The same one twice would push away the one before.
        if !worn(o) { withAnimation(.small) { before = now("Before") }; save() }
        put(o, done)
    }
    /// There and back again, as often as somebody likes.
    func back(done: @escaping (String?) -> Void) {
        guard let o = before else { return }
        let was = now("Before")
        put(o, done)
        withAnimation(.small) { before = was }; save()
    }
    func keep() {
        var n = own.count + 1
        while own.contains(where: { $0.name == "My look \(n)" }) { n += 1 }
        withAnimation(.open) { own.append(now("My look \(n)")) }; save()
    }
    func remove(_ o: One) { withAnimation(.open) { own.removeAll { $0.id == o.id } }; save() }
    func rename(_ o: One, _ name: String) {
        let n = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !n.isEmpty, let i = own.firstIndex(where: { $0.id == o.id }) else { return }
        own[i].name = String(n.prefix(24)); save()
    }

    /// Whether it looks like this at the moment.
    func worn(_ o: One) -> Bool {
        let s = Modes.shared.style, d = DeskKeeper.shared.desk
        let docked = o.design.map { !DockKeeper.shared.on || DockKeeper.shared.book.design == $0 } ?? true
        return o.on(s) == s && o.on(d) == d && docked && (o.wall == nil || o.wall == Self.wall())
    }
    /// How it looks now, as one that can be put on later.
    private func now(_ name: String) -> One {
        let s = Modes.shared.style
        var o = One(name: name, surface: s.surface, gradient: s.gradient, gradientOne: s.gradientOne, gradientTwo: s.gradientTwo, shade: s.shade, ground: s.ground, through: s.through)
        (o.accent, o.own, o.exact, o.corners) = (s.accent, s.own, s.exact, s.corners)
        (o.font, o.glassTint) = (s.font, s.glassTint)
        o.desk = DeskKeeper.shared.desk; o.wall = Self.wall(copy: true)
        o.widgets = Self.widgets.map { $0.get() ?? Data() }; o.dock = Self.dock.map { $0.get() ?? Data() }
        if Moving.shared.on { o.moving = Moving.shared.data }
        return o
    }
    private func put(_ o: One, _ done: @escaping (String?) -> Void) {
        // "Match the wallpaper" would change the letters and the color of the look right away.
        WallMatch.shared.set(false)
        withAnimation(.open) { Modes.shared.style = o.on(Modes.shared.style) }
        DeskKeeper.shared.change { $0 = o.on($0) }
        if let d = o.widgets { Self.widgets?.set(d.isEmpty ? nil : d) }
        if let d = o.dock { Self.dock?.set(d.isEmpty ? nil : d) }
        if let n = o.design, DockLook.all.indices.contains(n) { DockKeeper.shared.change { $0.design = n } }
        Self.hang(o.wall) { wrong in
            // It moves on top of its picture, so that has to hang first.
            if wrong == nil, let m = o.moving { Moving.shared.data = m }
            done(wrong)
        }
    }

    // MARK: The wallpaper

    /// A picture of one's own is only kept for as long as it's on the desktop, so a look has a copy of it.
    private static let mark = "own:"
    private static func file() -> String? {
        struct Kept: Decodable { var own: String? }
        return UserDefaults.standard.data(forKey: "wallpaper").flatMap { try? JSONDecoder().decode(Kept.self, from: $0) }?.own
    }
    static func wall(copy: Bool = false) -> String {
        if let n = Wallpaper.shared.name { return n }
        guard Wallpaper.shared.own != nil, let f = file() else { return "" }
        // A copy that was put on again is still the same picture.
        let to = Wallpaper.folder.appendingPathComponent("Look-" + f)
        if copy, !FileManager.default.fileExists(atPath: to.path) { try? FileManager.default.copyItem(at: Wallpaper.folder.appendingPathComponent(f), to: to) }
        return mark + to.lastPathComponent
    }
    static func path(_ wall: String) -> URL { Wallpaper.folder.appendingPathComponent(wall.hasPrefix(mark) ? String(wall.dropFirst(mark.count)) : wall + ".jpg") }
    static func hang(_ w: String?, _ done: @escaping (String?) -> Void) {
        let p = Wallpaper.shared
        guard let w, w != wall() else { return done(nil) }
        if w.isEmpty { p.putBack(); return done(nil) }
        if let s = Scenery.all.first(where: { $0.kept == w }) { return p.choose(s, done: done) }
        if !w.hasPrefix(mark), p.again(w) { return done(nil) }
        done(p.take(path(w)) ? nil : "Couldn't use that picture")
    }
    /// Pictures that Undo may still want.
    var held: Set<String> = []
    /// Copies that no look needs any more.
    private func tidy() {
        guard store === UserDefaults.standard else { return }
        let used = Set(((own + (before.map { [$0] } ?? [])).compactMap(\.wall) + Array(held)).filter { $0.hasPrefix(Self.mark) }.map { Self.path($0).lastPathComponent })
        for u in (try? FileManager.default.contentsOfDirectory(at: Wallpaper.folder, includingPropertiesForKeys: nil)) ?? [] where u.lastPathComponent.hasPrefix("Look-") && !used.contains(u.lastPathComponent) { try? FileManager.default.removeItem(at: u) }
    }
    /// Small ones of the copies, each read once.
    private var small: [String: CGImage] = [:]
    func letGo() { small = [:] }
    func picture(_ o: One) -> CGImage? {
        guard let w = o.wall, !w.isEmpty else { return nil }
        if let i = small[w] { return i }
        guard w.hasPrefix(Self.mark) else { return Wallpaper.shared.picture(w) }
        guard let i = Scenery.small(Self.path(w)) else { return nil }
        small[w] = i
        return i
    }
}
