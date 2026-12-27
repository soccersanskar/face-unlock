import AppKit
import Combine

/// "Match the wallpaper": the notch gets the wallpaper's colors, the accent color follows the picture, and for our own pictures the letters and the corners too.
/// It only writes into the style, so everything that's drawn with the style follows. Switched off, it's as it was before.
final class WallMatch: ObservableObject {
    static let shared = WallMatch()
    private struct Was: Codable {
        var accent: Int, exact: Int, font: Int, corners: Int
        /// Whether the surface was changed for it. Nil is from a version that left the surface alone.
        var took: Bool?
    }
    private static var kept: Was? { UserDefaults.standard.data(forKey: "wallMatch").flatMap { try? JSONDecoder().decode(Was.self, from: $0) } }
    private static func keep(_ w: Was) { UserDefaults.standard.set(try? JSONEncoder().encode(w), forKey: "wallMatch") }
    @Published private(set) var on = UserDefaults.standard.data(forKey: "wallMatch") != nil
    private var ears: Set<AnyCancellable> = []

    func start() {
        guard ears.isEmpty else { return }
        if on, var was = Self.kept, was.took == nil {
            var s = Modes.shared.style
            was.took = !s.fromPaper; s.takePaper(true)
            Self.keep(was); Modes.shared.style = s
        }
        takeOver()
        // The name comes at once, the colors of a picture of one's own a moment later.
        Wallpaper.shared.$name.map { _ in () }.merge(with: Backdrop.shared.$trio.map { _ in () })
            .receive(on: DispatchQueue.main).sink { [weak self] in self?.apply() }.store(in: &ears)
    }
    /// "Notch in the colors of the wallpaper" was a switch of its own, which is gone. Whoever had it on gets "Match the wallpaper", once.
    /// The surface chosen by hand leaves no note of what was there before, so it stays as it is.
    private func takeOver(_ store: UserDefaults = .standard) {
        guard !store.bool(forKey: "paperTakenOver") else { return }
        store.set(true, forKey: "paperTakenOver")
        guard !on, Modes.shared.style.fromPaper, store.object(forKey: "beforePaper") != nil else { return }
        set(true)
        // Switched off, the surface goes back to what it was before the old switch.
        if var was = Self.kept { was.took = true; Self.keep(was) }
    }
    func set(_ v: Bool) {
        guard v != on else { return }
        if v {
            var s = Modes.shared.style
            Self.keep(Was(accent: s.accent, exact: s.exact, font: s.font, corners: s.corners, took: !s.fromPaper))
            s.takePaper(true); Modes.shared.style = s
            on = true; Backdrop.shared.look(); apply()
        } else {
            let was = Self.kept
            UserDefaults.standard.removeObject(forKey: "wallMatch"); on = false
            guard let was else { return }
            var s = Modes.shared.style
            (s.accent, s.exact, s.font, s.corners) = (was.accent, was.exact, was.font, was.corners)
            if was.took == true { s.takePaper(false) }
            Modes.shared.style = s
        }
    }
    /// The letters and corners that go with a kind of picture, from its id, as in "anime-petals". Nil leaves them.
    static func feel(_ id: String) -> (font: Int, corners: Int) {
        switch String(id.prefix { $0 != "-" }) {
        case "anime": return (1, 100)
        case "calm", "nature": return (2, 85)
        case "space": return (5, 100)
        case "cars": return (4, 40)
        default: return (0, 100)
        }
    }
    /// The stronger of the picture's two colors.
    static func accent(_ tints: [Int]) -> Int? {
        func strength(_ n: Int) -> Int { let c = [n >> 16 & 255, n >> 8 & 255, n & 255]; return (c.max() ?? 0) - (c.min() ?? 0) }
        return tints.max { strength($0) < strength($1) }
    }
    private func apply() {
        guard on else { return }
        let listed = Wallpaper.shared.name.flatMap { n in Scenery.all.first { $0.kept == n } }
        var s = Modes.shared.style
        var colour = Self.accent(listed?.colors?.tints ?? [])
        if colour == nil, let c = Backdrop.shared.trio.first.flatMap({ NSColor($0).usingColorSpace(.sRGB) }) {
            func n(_ v: CGFloat) -> Int { Int((max(0, min(1, v)) * 255).rounded()) }
            colour = n(c.redComponent) << 16 | n(c.greenComponent) << 8 | n(c.blueComponent)
        }
        if let colour { s.accent = Style.colours.count; s.exact = colour }
        // Also for one that isn't listed any more. A picture of one's own has no kind.
        if let name = Wallpaper.shared.name { (s.font, s.corners) = Self.feel(String(name.dropFirst(2))) }
        Modes.shared.style = s
    }
}
