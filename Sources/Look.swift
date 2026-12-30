import AppKit
import SwiftUI

/// Says that the app isn't finished yet.
struct BetaTag: View {
    var body: some View {
        Text("Beta").font(.system(size: 10, weight: .semibold)).foregroundStyle(.white.opacity(0.85)).padding(.horizontal, 7).frame(height: 17)
            .background(Capsule().fill(.white.opacity(0.16))).fixedSize()
    }
}

/// The kinds of letters that can be chosen. All but the last two come with macOS.
enum Letters {
    static let names = ["Standard", "Rounded", "Serif", "Mono", "Narrow", "Wide", "Digital", "Pixel"]
    /// The names of the fonts in the app's own files, which macOS learns the first time one is needed.
    private static let own: [String: String] = {
        var found: [String: String] = [:]
        for u in Bundle.main.urls(forResourcesWithExtension: "ttf", subdirectory: "fonts") ?? [] {
            CTFontManagerRegisterFontsForURL(u as CFURL, .process, nil)
            if let d = (CTFontManagerCreateFontDescriptorsFromURL(u as CFURL) as? [CTFontDescriptor])?.first, let n = CTFontDescriptorCopyAttribute(d, kCTFontNameAttribute) as? String { found[u.deletingPathExtension().lastPathComponent] = n }
        }
        return found
    }()
    private static func file(_ i: Int, _ w: Font.Weight) -> String? {
        guard i == 6 || i == 7 else { return nil }
        let cut = w == .bold || w == .heavy ? "Bold" : w == .semibold || w == .medium ? "SemiBold" : w == .light && i == 6 ? "Light" : "Regular"
        return own[names[i] + "-" + cut]
    }
    /// The letters of the notch, or of its clock or date.
    static func face(_ size: CGFloat, _ weight: Font.Weight = .regular, _ i: Int = current) -> Font {
        file(i, weight).map { Font.custom($0, fixedSize: size) } ?? .system(size: size, weight: weight)
    }
    /// Round and light, for the clock on the desktop.
    static func soft(_ size: CGFloat, _ cut: String) -> Font { own["Soft-" + cut].map { Font.custom($0, fixedSize: size) } ?? .system(size: size, weight: cut == "Light" ? .light : cut == "Bold" ? .bold : .medium, design: .rounded) }
    /// The one the whole notch has at the moment, for measuring words.
    static var current = 0

    static func design(_ i: Int) -> Font.Design? { switch i { case 1: return .rounded; case 2: return .serif; case 3: return .monospaced; default: return nil } }
    static func width(_ i: Int) -> Font.Width? { i == 4 ? .condensed : i == 5 ? .expanded : nil }
    private struct Cut: Hashable { var i: Int, size: CGFloat, weight: CGFloat }
    private struct Word: Hashable { var text: String, cut: Cut }
    private static var fonts: [Cut: NSFont] = [:], widths: [Word: CGFloat] = [:]
    private static let lock = NSLock()
    static func font(_ i: Int, _ size: CGFloat, _ weight: NSFont.Weight) -> NSFont {
        if let n = file(i, weight == .heavy ? .heavy : weight == .light ? .light : .semibold), let f = NSFont(name: n, size: size) { return f }
        let f = NSFont.systemFont(ofSize: size, weight: weight, width: i == 4 ? .condensed : i == 5 ? .expanded : .standard)
        let d: NSFontDescriptor.SystemDesign? = i == 1 ? .rounded : i == 2 ? .serif : i == 3 ? .monospaced : nil
        return d.flatMap { f.fontDescriptor.withDesign($0) }.flatMap { NSFont(descriptor: $0, size: size) } ?? f
    }
    /// The notch asks for this many times in every picture of an animation, nearly always about the same few words.
    static func wide(_ s: String, _ size: CGFloat, _ weight: NSFont.Weight, _ i: Int = current) -> CGFloat {
        let cut = Cut(i: i, size: size, weight: weight.rawValue), word = Word(text: s, cut: cut)
        lock.lock(); defer { lock.unlock() }
        if let w = widths[word] { return w }
        let f = fonts[cut] ?? font(i, size, weight)
        fonts[cut] = f
        let w = ceil((s as NSString).size(withAttributes: [.font: f]).width)
        if widths.count > 800 { widths.removeAll(keepingCapacity: true) }
        widths[word] = w
        return w
    }
}
extension View {
    func letters(_ i: Int) -> some View { fontDesign(Letters.design(i)).fontWidth(Letters.width(i)) }
}

/// How the notch looks.
extension Style {
    static let colours: [Color] = [.white, rgb(255, 69, 58), rgb(255, 149, 40), rgb(255, 214, 60), rgb(60, 214, 110), rgb(70, 150, 255), rgb(170, 120, 255), rgb(255, 110, 175)]
    /// All dark enough for white words.
    static let backs: [Color] = [.black, rgb(26, 26, 28), rgb(16, 22, 42), rgb(42, 12, 18), rgb(12, 32, 24), rgb(32, 18, 48)]
    static var dates: [String] { (0..<5).map { Words.date(Date(), $0) } }
    private static func rgb(_ r: Double, _ g: Double, _ b: Double) -> Color { Color(red: r / 255, green: g / 255, blue: b / 255) }
    static func rainbow(_ hue: Double) -> Color { Color(hue: max(0, min(1, hue)), saturation: 0.66, brightness: 1) }

    /// The colour of what's on, of sliders, and of the clock if it wants to.
    var tint: Color {
        if accent >= Self.colours.count, exact >= 0 {
            // Never so dark that it can't be seen on the notch.
            let c = NSColor(srgbRed: CGFloat(exact >> 16 & 255) / 255, green: CGFloat(exact >> 8 & 255) / 255, blue: CGFloat(exact & 255) / 255, alpha: 1)
            return Color(nsColor: NSColor(hue: c.hueComponent, saturation: c.saturationComponent, brightness: max(0.62, c.brightnessComponent), alpha: 1))
        }
        return Self.colours.indices.contains(accent) ? Self.colours[accent] : Self.rainbow(own)
    }
    var back: Color { Self.backs.indices.contains(ground) ? Self.backs[ground] : ground == Self.backs.count ? Self.shade(deep) : .black }
    /// Any hue for behind everything, never so bright that white words get lost.
    static func shade(_ hue: Double) -> Color { Color(hue: max(0, min(1, hue)), saturation: 0.66, brightness: 0.66) }
    var solidBlack: Bool { surface == .black && ground == 0 && through == 0 }
    /// Which tile of the settings is the chosen one.
    var tile: Int { solidBlack ? 0 : (Surface.offered.firstIndex(of: surface == .clear ? .liquid : surface) ?? 0) + 1 }
    /// A tile of the settings: black, and then the surfaces in the order they're offered.
    mutating func pick(_ tile: Int) {
        if tile == 0 { (surface, ground, through) = (.black, 0, 0); return }
        let black = solidBlack
        surface = Surface.offered.indices.contains(tile - 1) ? Surface.offered[tile - 1] : .black
        // "Color" has to look like one, so black gives way to one's own.
        if surface == .black, black { ground = Self.backs.count }
    }
    /// As large as it was made, but never larger than its screen.
    /// How large the open notch should be. NotchState.scale is how large it can be on its screen.
    var wished: CGFloat { CGFloat(max(75, min(150, size))) / 100 }
    /// For the small clock and the large one.
    var clockWeight: Font.Weight { .semibold }
    var clockTint: Color { clockColour ? tint : .white }
}

private struct StyleKey: EnvironmentKey { static let defaultValue = Style() }
extension EnvironmentValues { var style: Style { get { self[StyleKey.self] } set { self[StyleKey.self] = newValue } } }

/// The pieces of the settings.
protocol Rows {}
extension Rows {
    var line: some View { Rectangle().fill(.white.opacity(0.09)).frame(height: 1) }
    func group<C: View>(@ViewBuilder _ c: () -> C) -> some View {
        VStack(spacing: 0, content: c).font(.system(size: 13.5, weight: .medium)).padding(.horizontal, 16).padding(.vertical, 2).frame(width: 388).modifier(Slab()).padding(.top, 12)
    }
    /// The top of a page: the way back and its name, on the left like all words.
    func top(_ t: String, _ back: @escaping () -> Void) -> some View {
        HStack(spacing: 12) {
            Button(action: back) { Image(systemName: "chevron.left").font(.system(size: 13, weight: .semibold)).frame(width: 30, height: 30).background(Circle().fill(.white.opacity(0.13))) }.buttonStyle(Press()).help("Back").keyboardShortcut(.cancelAction)
            Text(t).font(.system(size: 24, weight: .semibold)).tracking(-0.4)
            Spacer()
        }.padding(.horizontal, 36).padding(.top, 46).padding(.bottom, 6)
    }
    func toggle(_ t: String, _ d: String?, _ v: Binding<Bool>, _ change: @escaping (Bool) -> Void = { _ in }) -> some View {
        HStack {
            VStack(alignment: .leading, spacing: 2) { Text(t); if let d { Text(d).font(.system(size: 11.5)).foregroundStyle(Color.dim) } }
            Spacer()
            Toggle("", isOn: v).labelsHidden().toggleStyle(Switch())
        }.frame(minHeight: 46).padding(.vertical, d == nil ? 0 : 4).onChange(of: v.wrappedValue) { _, n in change(n) }
    }
    func small(_ t: String, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 12, weight: .semibold)).padding(.horizontal, 12).frame(height: 26).background(Capsule().fill(.white.opacity(0.12))) }.buttonStyle(Press())
    }
    func row(_ t: String, _ symbol: String, _ count: Int = 0, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { HStack { Text(t); Spacer(); if count > 0 { Text("\(count)").font(.system(size: 11.5, weight: .bold)).foregroundStyle(.black).padding(.horizontal, 7).frame(minWidth: 20).frame(height: 20).background(Capsule().fill(.white)) }; Image(systemName: symbol).font(.system(size: 12, weight: .semibold)).foregroundStyle(Color.dim) }.frame(height: 46).contentShape(Rectangle()) }.buttonStyle(Press(grow: 1.01))
    }
}

/// A slider through all colours.
struct Rainbow: View {
    var value: Double, change: (Double) -> Void
    var body: some View {
        GeometryReader { g in
            ZStack(alignment: .leading) {
                Capsule().fill(LinearGradient(colors: (0...12).map { Style.rainbow(Double($0) / 12) }, startPoint: .leading, endPoint: .trailing)).frame(height: 10)
                Circle().fill(Style.rainbow(value)).overlay(Circle().strokeBorder(.white, lineWidth: 2.5)).frame(width: 20, height: 20).offset(x: (g.size.width - 20) * max(0, min(1, value)))
            }.frame(maxHeight: .infinity).contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0).onChanged { change(max(0, min(1, ($0.location.x - 10) / (g.size.width - 20)))) })
        }.frame(height: 22)
    }
}

/// The picture on the desktop, small, for what stands in front of it in the settings.
final class Behind: ObservableObject {
    @Published private(set) var image: CGImage?
    private var seen: URL?
    /// Cheap to call: it only reads when there's another picture. In these folders macOS would ask whether the app may look.
    func look() {
        guard let s = Place.screen, let u = NSWorkspace.shared.desktopImageURL(for: s), u != seen else { return }
        seen = u
        if ["Desktop", "Documents", "Downloads", "Library/Mobile Documents", "Library/CloudStorage"].contains(where: { u.path.hasPrefix(NSHomeDirectory() + "/" + $0) }) || u.path.hasPrefix("/Volumes/") { image = nil; return }
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let i = Scenery.small(u, 1400).flatMap { Self.empty($0) ? nil : $0 }
            DispatchQueue.main.async { if let self, self.seen == u { withAnimation(.small) { self.image = i } } }
        }
    }
}
extension Behind {
    /// Nothing but black. Some of macOS' own wallpapers have no better picture in their file.
    static func empty(_ i: CGImage) -> Bool {
        var b = [UInt8](repeating: 0, count: 16 * 10 * 4)
        return b.withUnsafeMutableBytes { p in
            guard let g = CGContext(data: p.baseAddress, width: 16, height: 10, bitsPerComponent: 8, bytesPerRow: 64, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipFirst.rawValue) else { return false }
            g.draw(i, in: CGRect(x: 0, y: 0, width: 16, height: 10))
            return stride(from: 0, to: 640, by: 4).allSatisfy { max(p[$0 + 1], p[$0 + 2], p[$0 + 3]) < 6 }
        }
    }
}
/// It fills the room it gets.
struct Vista: View {
    var image: CGImage?
    var body: some View {
        Color.clear.overlay { if let image { Image(decorative: image, scale: 1).resizable().scaledToFill().transition(.opacity) } else { Landscape.dawn?.resizable().scaledToFill() } }.clipped()
    }
}

/// The real notch in front of the wallpaper: closed, open, or with a notification.
struct SmallNotch: View {
    var style: Style, kind: Int, image: CGImage?
    var height: CGFloat = 160
    /// A moving wallpaper that's tried out.
    var play: Scenery? = nil
    @StateObject private var model = Model(open: false, song: true)

    final class Model: ObservableObject {
        let state = NotchState()
        init(open: Bool, song: Bool = false) {
            state.place = Place.screen.map { Place($0) }.flatMap { $0.real ? $0 : nil } ?? Place(width: 60, height: 26, real: false)
            state.isOpen = open
            state.battery.power = Power(percent: 82, charging: false, plugged: false, minutes: 312)
            (state.style.spot, state.style.size, state.style.player) = (0, 100, false)
            if song { self.song() }
        }
        /// A song that stands still, so nothing has to be drawn again.
        private func song() {
            state.music.track = Track(title: "Paper Boats", artist: "Nora Lind"); state.lingers = true
            state.music.tint = Color(red: 1, green: 0.6, blue: 0.46)
            state.music.cover = NSImage(size: NSSize(width: 80, height: 80), flipped: false) { r in
                NSGradient(colors: [NSColor(srgbRed: 1, green: 0.54, blue: 0.3, alpha: 1), NSColor(srgbRed: 0.76, green: 0.22, blue: 0.42, alpha: 1), NSColor(srgbRed: 0.24, green: 0.11, blue: 0.37, alpha: 1)])?.draw(in: r, angle: -60); return true
            }
        }
    }

    @State private var grow: CGFloat = 0.5
    /// Room for the whole of it above the buttons at the lower edge.
    private func fit(_ z: CGSize) -> CGFloat { min(kind == 0 ? 1.25 : 1, (height - 50) / max(1, z.height), 500 / max(1, z.width)) }
    var body: some View {
        let s = model.state
        Vista(image: image).frame(maxWidth: .infinity).frame(height: height)
            .overlay {
                if let p = play, let scene = MovingScene.all.first(where: { $0.id == p.id }), let i = Wallpaper.shared.picture(p.kept) { MovingPreview(scene: scene, picture: i).id(p.id).transition(.opacity) }
            }
            .overlay(alignment: .top) {
                NotchView(state: s, music: s.music, battery: s.battery, timer: s.timer, recorder: s.recorder, monitor: s.monitor)
                    .frame(width: 820, height: 520).scaleEffect(grow, anchor: .top).environment(\.near, true)
            }
            .frame(height: height, alignment: .top).clipShape(RoundedRectangle(cornerRadius: 20, style: .continuous)).allowsHitTesting(false)
            .onAppear(perform: put).onChange(of: style) { put() }.onChange(of: kind) { put() }.onChange(of: height) { put() }
    }
    private func put() {
        let m = model.state
        var s = style
        s.spot = 0; s.size = 100; s.player = false
        withAnimation(.open) {
            m.style = s; m.lingers = kind == 0; m.isOpen = kind == 1
            m.pop = kind == 2 ? Pop(symbol: "message.fill", left: "Anna", right: "Are we still on for lunch?", kind: .card, from: "Messages", light: Color(red: 0.3, green: 0.85, blue: 0.4)) : nil
            grow = fit(m.size)
        }
    }
}
