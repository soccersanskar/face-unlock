import AppKit
import Combine
import SwiftUI

/// What the notch, the widgets, the dock and the side of the settings are made of. Windows has the same numbers.
enum Surface: Int, Codable, CaseIterable, Identifiable {
    case black, graphite, frosted, liquid, gradient, music, paper, clear
    /// The ones there are to choose from. Clear isn't one of them: it's picked as a color of the liquid glass.
    static let offered: [Surface] = [.black, .graphite, .frosted, .liquid, .gradient, .music, .paper]
    var id: Int { rawValue }
    var name: String { ["Black", "Graphite", "Frosted glass", "Liquid glass", "Gradient", "Colors of your music", "Your wallpaper", "Clear glass"][rawValue] }
    var isGlass: Bool { self == .frosted || self == .liquid || self == .clear }
    /// What's drawn. Whoever wants no transparency gets graphite.
    var drawn: Surface { isGlass && (Alive.flat || NSWorkspace.shared.accessibilityDisplayShouldReduceTransparency) ? .graphite : self }

    /// Three lights from below, at the left, at the right and in the middle.
    static let gradients: [(name: String, colours: [Color])] = [
        ("Dusk", [rgb(0x5B3DF5), rgb(0xFF5FA2), rgb(0x27C7FF)]), ("Dawn", [rgb(0xFF7A45), rgb(0xFF4F8B), rgb(0xFFC46B)]), ("Ocean", [rgb(0x1257D6), rgb(0x12B5C9), rgb(0x3FE0D0)]),
        ("Forest", [rgb(0x12824C), rgb(0x8CC63F), rgb(0x1FB6A0)]), ("Mono", [rgb(0x5A6070), rgb(0x8A90A0), rgb(0x3C404C)]),
        ("Oatmeal", [rgb(0xE6D8C8), rgb(0xA89A8C), rgb(0x3A3732)])]
    /// How strong the three lights are, and the ground they lie on.
    static let recipe: (lights: [Double], ground: (Color, Color)) = ([0.8, 0.73, 0.67], (rgb(0x050509), rgb(0x0C0B16)))
    /// Up to 4.x "Your wallpaper" was a gradient with this number.
    static let oldPaper = 100
    static func rgb(_ n: Int) -> Color { Color(red: Double(n >> 16 & 255) / 255, green: Double(n >> 8 & 255) / 255, blue: Double(n & 255) / 255) }
}
extension Style {
    /// The last one is made of two colors of one's own.
    var lights: [Color] { Surface.gradients.indices.contains(gradient) ? Surface.gradients[gradient].colours : [Surface.rgb(gradientOne), Surface.rgb(gradientTwo), Surface.rgb(gradientOne)] }
    var fromPaper: Bool { surface == .paper }
    var oatmeal: Bool { Surface.gradients.indices.contains(gradient) && Surface.gradients[gradient].name == "Oatmeal" }
    /// Off, it looks as it did before.
    mutating func takePaper(_ on: Bool, _ store: UserDefaults = .standard) {
        guard on != fromPaper else { return }
        if on { store.set([surface.rawValue, gradient], forKey: "beforePaper"); surface = .paper } else {
            let was = store.array(forKey: "beforePaper") as? [Int] ?? []
            (surface, gradient) = was.count == 2 && was[0] != Surface.paper.rawValue && was[1] != Surface.oldPaper ? (Surface(rawValue: was[0]) ?? .black, was[1]) : (.black, 0)
        }
    }
}

/// How bright it is behind the glass, taken from the wallpaper. Then it's as dark as white words need it, and nobody has to allow a look at the screen.
final class Backdrop: ObservableObject {
    static let shared = Backdrop()
    /// 0 to 1, of the lightest part. The two strongest colors are for "Colors of your music" while nothing plays.
    @Published private(set) var bright = 0.6
    @Published private(set) var pair: (Color, Color) = (Surface.rgb(0x5B3DF5), Surface.rgb(0xFF5FA2))
    /// Its three strongest colors, for the left, the right and the middle of a gradient.
    @Published private(set) var trio: [Color] = [Surface.rgb(0x5B3DF5), Surface.rgb(0xFF5FA2), Surface.rgb(0x27C7FF)]
    private var seen: URL?, at = Date.distantPast, ears: Set<AnyCancellable> = []
    /// Looks again as soon as there's another wallpaper, also one that came with another desktop.
    func start() {
        // macOS says nothing when its own settings put up another picture.
        Timer.publish(every: 6, tolerance: 2, on: .main, in: .common).autoconnect().sink { [weak self] _ in self?.look() }.store(in: &ears)
        let paper = Wallpaper.shared.objectWillChange.map { _ in () }.eraseToAnyPublisher(), space = NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.activeSpaceDidChangeNotification).map { _ in () }.eraseToAnyPublisher()
        paper.merge(with: space).debounce(for: .seconds(0.6), scheduler: DispatchQueue.main).sink { [weak self] in self?.at = .distantPast; self?.look() }.store(in: &ears)
        look()
    }
    /// Colors are put together by their hue, in twelve parts, and count more the stronger they are. A gray picture gives three grays.
    /// None is so bright that white words couldn't be read on it.
    static func three(_ b: [UInt8], _ w: Int, _ h: Int) -> [NSColor] {
        struct Part { var r = 0.0, g = 0.0, b = 0.0, x = 0.0, all = 0.0 }
        var parts = [Part](repeating: Part(), count: 12), light: [Double] = [], strong = 0.0
        for n in 0..<w * h where n * 4 + 2 < b.count {
            let r = Double(b[n * 4]) / 255, g = Double(b[n * 4 + 1]) / 255, l = Double(b[n * 4 + 2]) / 255, top = max(r, g, l), low = min(r, g, l)
            light.append(0.3 * r + 0.59 * g + 0.11 * l)
            let much = top - low
            guard much > 0.06 else { continue }
            let turn = top == r ? (g - l) / much : top == g ? 2 + (l - r) / much : 4 + (r - g) / much
            let i = (Int((turn * 2).rounded()) + 12) % 12, v = much * much
            parts[i].r += r * v; parts[i].g += g * v; parts[i].b += l * v; parts[i].x += Double(n % w) * v; parts[i].all += v; strong += much
        }
        func tamed(_ r: Double, _ g: Double, _ b: Double) -> NSColor { let k = min(1, 0.55 / max(0.01, 0.3 * r + 0.59 * g + 0.11 * b)); return NSColor(srgbRed: r * k, green: g * k, blue: b * k, alpha: 1) }
        guard !light.isEmpty, strong / Double(light.count) > 0.03 else {
            light.sort()
            let at: (Double) -> Double = { light.isEmpty ? 0.3 : light[min(light.count - 1, Int(Double(light.count) * $0))] }
            return [at(0.5), at(0.9), at(0.7)].map { v in tamed(max(0.2, v), max(0.2, v), max(0.2, v)) }
        }
        // Neighbours are too much alike.
        var best: [Int] = []
        for i in parts.indices.sorted(by: { parts[$0].all > parts[$1].all }) where parts[i].all > 0 && best.count < 3 {
            if best.allSatisfy({ let d = abs($0 - i); return min(d, 12 - d) >= 2 }), best.isEmpty || parts[i].all > parts[best[0]].all * 0.04 { best.append(i) }
        }
        var l = best.map { i in (at: parts[i].x / parts[i].all, c: tamed(parts[i].r / parts[i].all, parts[i].g / parts[i].all, parts[i].b / parts[i].all)) }
        if l.count > 1, l[0].at > l[1].at { l.swapAt(0, 1) }
        // With only one or two hues, a darker shade of the first fills up.
        while l.count < 3 { let c = l[0].c; l.append((at: 0, c: NSColor(srgbRed: c.redComponent * 0.6, green: c.greenComponent * 0.6, blue: c.blueComponent * 0.6, alpha: 1))) }
        return l.map(\.c)
    }
    /// Cheap to call: it only looks again when there's another picture.
    func look() {
        guard Date().timeIntervalSince(at) > 5, let s = Place.screen, let u = NSWorkspace.shared.desktopImageURL(for: s), u != seen else { return }
        seen = u; at = Date()
        DispatchQueue.global(qos: .utility).async {
            guard let src = CGImageSourceCreateWithURL(u as CFURL, nil), let i = CGImageSourceCreateThumbnailAtIndex(src, 0, [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceThumbnailMaxPixelSize: 24] as CFDictionary) else { return }
            var b = [UInt8](repeating: 0, count: i.width * i.height * 4)
            let ok = b.withUnsafeMutableBytes { p in
                guard let g = CGContext(data: p.baseAddress, width: i.width, height: i.height, bitsPerComponent: 8, bytesPerRow: i.width * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return false }
                g.draw(i, in: CGRect(x: 0, y: 0, width: i.width, height: i.height)); return true
            }
            guard ok else { return }
            // The blur evens out single dots, so the brightest tenth counts.
            var light: [Double] = [], sides: [(Double, NSColor)] = [(-1, .systemIndigo), (-1, .systemPink)]
            for n in 0..<i.width * i.height {
                let c = NSColor(srgbRed: CGFloat(b[n * 4]) / 255, green: CGFloat(b[n * 4 + 1]) / 255, blue: CGFloat(b[n * 4 + 2]) / 255, alpha: 1)
                light.append(0.3 * c.redComponent + 0.59 * c.greenComponent + 0.11 * c.blueComponent)
                let side = n % i.width < i.width / 2 ? 0 : 1, strong = c.saturationComponent * c.brightnessComponent
                if strong > sides[side].0 { sides[side] = (strong, c) }
            }
            let three = Self.three(b, i.width, i.height).map { Color(nsColor: $0) }
            light.sort()
            // Some of macOS' own moving wallpapers only have a black picture in their file. That says nothing.
            guard (light.last ?? 0) > 0.02 else { return }
            let top = light.suffix(max(1, light.count / 10)), v = top.reduce(0, +) / Double(top.count)
            DispatchQueue.main.async { withAnimation(.easeOut(duration: 0.3)) { self.bright = v; self.pair = (Color(nsColor: sides[0].1), Color(nsColor: sides[1].1)); self.trio = three } }
        }
    }
    /// How much black has to lie on it, so that the quietest words still have a contrast of 4.5 to 1.
    func tint(_ least: Double) -> Double { max(least, min(0.82, (bright - 0.3) / max(0.05, bright - 0.08))) }
}

/// The ground itself, drawn into whatever size it gets. `corner` is for the glass, which can't be cut by a shape: it's round at all
/// four corners, or only below, where the upper edge touches the edge of the screen.
struct Ground: View {
    var surface: Surface, corner: CGFloat
    var hangs = false, ear: CGFloat = 0
    /// The colors of the cover, while there's one.
    var song: (Color, Color)?
    @Environment(\.style) private var style
    @ObservedObject private var backdrop = Backdrop.shared
    private static let noise: Image = {
        var b = [UInt8](repeating: 0, count: 64 * 64 * 2)
        for i in 0..<64 * 64 { let v = UInt8.random(in: 0...6); b[i * 2] = v; b[i * 2 + 1] = v }
        let g = CGContext(data: &b, width: 64, height: 64, bitsPerComponent: 8, bytesPerRow: 128, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)
        return g?.makeImage().map { Image(decorative: $0, scale: 2) } ?? Image(systemName: "square")
    }()
    /// Whether macOS has its liquid glass. That bends what's behind it, so it gets no more shade than the words on it need.
    /// The frosted one is even and milky.
    private static let real: Bool = {
        #if compiler(>=6.2)
        if #available(macOS 26, *) { return true }
        #endif
        return false
    }()
    private func fall(_ a: Color, _ b: Color) -> LinearGradient { LinearGradient(colors: [a, b], startPoint: .top, endPoint: .bottom) }

    var body: some View {
        Group {
            switch surface.drawn {
            case .black: style.back.opacity(1 - Double(style.through) / 100)
            // Also what's drawn for glass where the Mac can't show any. It keeps the chosen color and tint.
            case .graphite: fall(Surface.rgb(0x17181B), Surface.rgb(0x232529)).overlay { if surface.isGlass { if style.glassTint >= 0, surface != .frosted { Surface.rgb(style.glassTint).opacity(0.4) }; Color.black.opacity(surface == .frosted ? more(0.5) : Self.light) } }
            case .frosted: glass(false).overlay { fall(Color(red: 0.19, green: 0.2, blue: 0.235).opacity(depth(0.66)), Color(red: 0.23, green: 0.24, blue: 0.28).opacity(depth(0.6))) }
            case .liquid: glass(true).overlay { liquidLight }
            case .clear: clearGlass
            case .gradient:
                if style.oatmeal { oatmeal } else { lit(style.lights, Surface.recipe.lights, Surface.recipe.ground) }
            // Softer lights, so that white words can be read on a bright picture too.
            case .paper: lit(backdrop.trio, [0.62, 0.55, 0.5], Surface.recipe.ground)
            case .music: let c = song ?? backdrop.pair; lit([c.0, c.1], Surface.recipe.lights, Surface.recipe.ground)
            }
        }.onAppear { if surface.isGlass || surface == .music || surface == .paper { backdrop.look() } }
    }
    /// Little shade, or a bright wallpaper would turn the glass black, and a shine that says it's glass also where
    /// macOS can't draw it (before macOS 26, or a window that isn't the active one).
    private var liquidLight: some View {
        let dark = Color(red: 0.04, green: 0.04, blue: 0.063), more = Self.light
        let top = min(Self.real ? 0.12 : 0.42, backdrop.tint(Self.real ? 0.04 : 0.28)) + more
        return ZStack {
            fall(dark.opacity(top), dark.opacity(top * 0.45))
            if style.glassTint >= 0 { Surface.rgb(style.glassTint).opacity(0.28) }
            LinearGradient(stops: [.init(color: .white.opacity(0.16), location: 0), .init(color: .white.opacity(0.02), location: 0.38), .init(color: .clear, location: 0.7), .init(color: .white.opacity(0.13), location: 1)], startPoint: .topLeading, endPoint: .bottomTrailing)
            fall(.clear, .white.opacity(0.08))
        }.allowsHitTesting(false)
    }
    /// Barely blurred and not darkened: macOS' clearest glass by itself frosts too much. A faint sheen says there's a
    /// pane, and is enough to take the clicks. A color of one's own is laid on if one was picked.
    private var clearGlass: some View {
        ZStack {
            // A little blur: a part of macOS' clear glass, mixed with what's behind it as it is.
            if Self.real { glass(true).opacity(0.35) }
            LinearGradient(colors: [.white.opacity(0.1), .white.opacity(0.06)], startPoint: .topLeading, endPoint: .bottomTrailing)
            Color.black.opacity(Self.light)
            if style.glassTint >= 0 { Surface.rgb(style.glassTint).opacity(0.18) }
        }
    }
    /// The liquid glass has no slider: it's always tinted this lightly, 15 percent of the darkest. Clear too.
    private static let light = 0.15 * 0.45
    private func depth(_ least: Double) -> Double { min(0.94, backdrop.tint(least) + more(0.3)) }
    /// What the slider for the tint adds. Gently at first, so that halfway still looks light.
    private func more(_ most: Double) -> Double { let t = Double(style.shade) / 100; return t * t * most }
    /// Reaches above the edge of the screen when it hangs there, so that only the lower corners are round.
    private func glass(_ liquid: Bool) -> some View { Pane(liquid: liquid, corner: corner).padding(.top, hangs ? -corner - 4 : 0).padding(.horizontal, ear) }
    /// Charcoal, taupe and oatmeal, exactly as they were given, with nothing laid over them. Words start on the
    /// dark side.
    private var oatmeal: some View { LinearGradient(colors: style.lights.reversed(), startPoint: .topLeading, endPoint: .bottomTrailing) }
    private func lit(_ c: [Color], _ how: [Double], _ ground: (Color, Color)) -> some View {
        GeometryReader { g in
            let w = g.size.width, h = g.size.height
            ZStack {
                fall(ground.0, ground.1)
                ForEach(Array(zip(c.indices, [(0.05, 1.05), (0.95, 1.05), (0.5, 1.2)])), id: \.0) { i, at in
                    EllipticalGradient(colors: [c[i].opacity(how[i]), c[i].opacity(how[i] * 0.42), .clear], center: .center, startRadiusFraction: 0, endRadiusFraction: 0.5).frame(width: w * (i == 2 ? 1 : 1.25), height: h * 1.35).position(x: w * at.0, y: h * at.1)
                }
                Self.noise.resizable(resizingMode: .tile).opacity(0.5)
            }.frame(width: w, height: h).clipped()
        }
    }
}

/// macOS' own glass. From macOS 26 on the liquid one, before that its blur.
private struct Pane: NSViewRepresentable {
    var liquid: Bool, corner: CGFloat
    final class Holder: NSView {
        var liquid: Bool?, inner: NSView?, near = false, rounded: CGFloat = -1
        override func hitTest(_ p: NSPoint) -> NSView? { nil }
        func set(_ l: Bool, _ corner: CGFloat, _ n: Bool) {
            near = n
            if l != liquid {
                liquid = l; inner?.removeFromSuperview(); rounded = -1
                let v: NSView
                #if compiler(>=6.2)
                if #available(macOS 26, *), l { let g = NSGlassEffectView(); g.style = .clear; g.contentView = NSView(); v = g } else { v = Self.blur(l) }
                #else
                v = Self.blur(l)
                #endif
                v.appearance = NSAppearance(named: .darkAqua); v.frame = bounds; v.autoresizingMask = [.width, .height]
                addSubview(v); inner = v
            }
            #if compiler(>=6.2)
            if #available(macOS 26, *), let g = inner as? NSGlassEffectView { g.cornerRadius = corner; return }
            #endif
            guard let e = inner as? NSVisualEffectView else { return }
            e.blendingMode = near ? .withinWindow : .behindWindow
            // A layer's corners don't cut what's behind the window, a mask does.
            if corner != rounded { rounded = corner; e.maskImage = Self.mask(corner) }
        }
        private static func blur(_ clear: Bool) -> NSView {
            let v = NSVisualEffectView()
            // The full screen material lets much more through than the popover's, which looks solid when it's dark.
            v.material = clear ? .fullScreenUI : .hudWindow; v.blendingMode = .behindWindow; v.state = .active
            return v
        }
        /// Round corners that stretch with the view.
        private static func mask(_ r: CGFloat) -> NSImage {
            let side = max(1, r * 2 + 1)
            let i = NSImage(size: NSSize(width: side, height: side), flipped: false) { box in NSColor.black.setFill(); NSBezierPath(roundedRect: box, xRadius: r, yRadius: r).fill(); return true }
            i.capInsets = NSEdgeInsets(top: r, left: r, bottom: r, right: r); i.resizingMode = .stretch
            return i
        }
    }
    func makeNSView(context: Context) -> Holder { let h = Holder(); h.wantsLayer = true; h.set(liquid, corner, context.environment.near); return h }
    func updateNSView(_ v: Holder, context: Context) { v.set(liquid, corner, context.environment.near) }
}

private struct NearKey: EnvironmentKey { static let defaultValue = false }
extension EnvironmentValues {
    /// The glass is in front of something in its own window, such as the small pictures in the settings, not in front of the desktop.
    var near: Bool { get { self[NearKey.self] } set { self[NearKey.self] = newValue } }
}

extension Surface {
    /// How light the rim is at its lower edge.
    var rim: Double { drawn.isGlass ? NSWorkspace.shared.accessibilityDisplayShouldIncreaseContrast ? 0.6 : 0.42 : drawn == .graphite ? 0.14 : drawn == .black ? 0.1 : 0.22 }
}
/// A thin shade under the words and symbols, where nothing else darkens what's behind them.
struct Legible: ViewModifier {
    var on: Bool
    @ViewBuilder func body(content: Content) -> some View {
        if on { content.shadow(color: .black.opacity(0.6), radius: 2, y: 1) } else { content }
    }
}
extension View {
    /// A tile, a widget or the dock on one of the six grounds, with its rim and its shadow.
    func ground(_ s: Surface, corner: CGFloat, song: (Color, Color)? = nil, shadow: Bool = true) -> some View {
        // The light end of Oatmeal needs a little shade under the words.
        let oat = Modes.shared.style.oatmeal
        let shape = RoundedRectangle(cornerRadius: corner, style: .continuous)
        // Words on clear glass carry their own shade, and a shadow behind it would show through it.
        let dark = shadow && s.drawn != .clear
        return modifier(Legible(on: s.drawn == .clear || s.drawn == .gradient && oat))
            .background { Ground(surface: s, corner: corner, song: song).clipShape(shape).shadow(color: .black.opacity(dark ? 0.5 : 0), radius: dark ? 18 : 0, y: dark ? 8 : 0) }
            .overlay { shape.strokeBorder(LinearGradient(colors: [.white.opacity(s.drawn.isGlass ? 0.12 : 0), .white.opacity(s.rim)], startPoint: .top, endPoint: .bottom), lineWidth: 1).allowsHitTesting(false) }
    }
}
