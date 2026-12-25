import AppKit
import SwiftUI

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
    /// The one the whole notch has at the moment, for measuring words.
    static var current = 0

    static func design(_ i: Int) -> Font.Design? { switch i { case 1: return .rounded; case 2: return .serif; case 3: return .monospaced; default: return nil } }
    static func width(_ i: Int) -> Font.Width? { i == 4 ? .condensed : i == 5 ? .expanded : nil }
    static func font(_ i: Int, _ size: CGFloat, _ weight: NSFont.Weight) -> NSFont {
        if let n = file(i, weight == .heavy ? .heavy : weight == .light ? .light : .semibold), let f = NSFont(name: n, size: size) { return f }
        let f = NSFont.systemFont(ofSize: size, weight: weight, width: i == 4 ? .condensed : i == 5 ? .expanded : .standard)
        let d: NSFontDescriptor.SystemDesign? = i == 1 ? .rounded : i == 2 ? .serif : i == 3 ? .monospaced : nil
        return d.flatMap { f.fontDescriptor.withDesign($0) }.flatMap { NSFont(descriptor: $0, size: size) } ?? f
    }
    static func wide(_ s: String, _ size: CGFloat, _ weight: NSFont.Weight, _ i: Int = current) -> CGFloat { ceil((s as NSString).size(withAttributes: [.font: font(i, size, weight)]).width) }
}
extension View {
    func letters(_ i: Int) -> some View { fontDesign(Letters.design(i)).fontWidth(Letters.width(i)) }
}

/// How the notch looks.
extension Style {
    static let colours: [Color] = [.white, rgb(255, 69, 58), rgb(255, 149, 40), rgb(255, 214, 60), rgb(60, 214, 110), rgb(70, 150, 255), rgb(170, 120, 255), rgb(255, 110, 175)]
    /// All dark enough for white words.
    static let backs: [Color] = [.black, rgb(26, 26, 28), rgb(16, 22, 42), rgb(42, 12, 18), rgb(12, 32, 24), rgb(32, 18, 48)]
    static let dates = ["Thu 24", "Thursday", "Dec 24", "Thu Dec 24", "12/24"]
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
    var back: Color { Self.backs.indices.contains(ground) ? Self.backs[ground] : .black }
    /// As large as it was made, but never larger than its screen.
    var scale: CGFloat { min(Self.most, CGFloat(max(75, min(150, size))) / 100) }
    static var most: CGFloat = 1.5
    var clockLetters: Int { clockFont == 0 ? font : clockFont - 1 }
    var dateLetters: Int { dateFont == 0 ? font : dateFont - 1 }
    /// For the small clock and the large one.
    var clockWeight: Font.Weight { bold == 0 ? .light : bold == 2 ? .heavy : .semibold }
    var clockTint: Color { clockColour ? tint : .white }
}

private struct StyleKey: EnvironmentKey { static let defaultValue = Style() }
extension EnvironmentValues { var style: Style { get { self[StyleKey.self] } set { self[StyleKey.self] = newValue } } }

/// The pieces of the settings.
protocol Rows {}
extension Rows {
    var line: some View { Rectangle().fill(.white.opacity(0.09)).frame(height: 1) }
    func group<C: View>(@ViewBuilder _ c: () -> C) -> some View {
        VStack(spacing: 0, content: c).font(.system(size: 13.5, weight: .medium)).padding(.horizontal, 16).padding(.vertical, 2).frame(width: 388).modifier(Sheet()).padding(.top, 10)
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
    func choice(_ t: String, _ list: [String], _ v: Binding<Int>) -> some View {
        HStack { Text(t); Spacer(); Picker("", selection: v) { ForEach(list.indices, id: \.self) { Text(list[$0]).tag($0) } }.labelsHidden().fixedSize() }.frame(height: 46)
    }
    func chip(_ t: String, _ on: Bool, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 12, weight: .semibold)).foregroundStyle(on ? .black : .white.opacity(0.7)).padding(.horizontal, 11).frame(height: 26).background(Capsule().fill(on ? Color.white : .white.opacity(0.12))) }.buttonStyle(Press())
    }
    func small(_ t: String, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 12, weight: .semibold)).padding(.horizontal, 12).frame(height: 26).background(Capsule().fill(.white.opacity(0.12))) }.buttonStyle(Press())
    }
    func style<T>(_ k: WritableKeyPath<Style, T>) -> Binding<T> { Binding(get: { Modes.shared.style[keyPath: k] }, set: { v in withAnimation(.small) { Modes.shared.style[keyPath: k] = v } }) }
}

/// Colours, letters and size, with the notch above to see what each of them does.
struct LookPage: View, Rows {
    @ObservedObject var s: Setup
    @ObservedObject private var modes = Modes.shared

    var body: some View {
        VStack(spacing: 0) {
            top("Look") { s.go(.main) }
            SmallNotch(style: modes.style).padding(.top, 12)
            ScrollView {
                VStack(spacing: 0) {
                    group {
                        swatches("Color", Style.colours + [mine], style(\.accent))
                        if modes.style.accent >= Style.colours.count {
                            HStack(spacing: 12) {
                                Text("Your own"); Rainbow(value: modes.style.own) { v in var n = modes.style; n.own = v; n.exact = -1; modes.style = n }
                                small("Pick") { pick() }.help("Any color on the screen")
                            }.frame(height: 46)
                        }
                        line
                        swatches("Background", Style.backs, style(\.ground))
                        line
                        slider("See-through", 0...60, style(\.through))
                        line
                        slider("Corners", 0...100, style(\.corners))
                        line
                        slider("Size when open", 75...150, style(\.size))
                        line
                        choice("Animations", ["Calm", "Normal", "Lively"], style(\.motion))
                        if Place.screen.map({ Place($0).real }) != true {
                            line
                            choice("Shape", ["Notch", "Island"], style(\.shape))
                        }
                    }
                    group {
                        VStack(alignment: .leading, spacing: 9) {
                            Text("Font")
                            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: 3), spacing: 8) {
                                ForEach(Letters.names.indices, id: \.self) { i in
                                    let on = modes.style.font == i
                                    Button { style(\.font).wrappedValue = i } label: {
                                        Text(Letters.names[i]).font(Letters.face(13, .semibold, i)).letters(i).lineLimit(1).minimumScaleFactor(0.8).foregroundStyle(on ? .black : .white).padding(.horizontal, 6).frame(maxWidth: .infinity).frame(height: 34)
                                            .background(RoundedRectangle(cornerRadius: 11, style: .continuous).fill(on ? Color.white : .white.opacity(0.1)))
                                    }.buttonStyle(Press())
                                }
                            }
                        }.padding(.vertical, 13)
                        line
                        choice("Font of the clock", ["Same"] + Letters.names, style(\.clockFont))
                        line
                        choice("Font of the date", ["Same"] + Letters.names, style(\.dateFont))
                    }
                    group {
                        choice("Clock", ["Thin", "Normal", "Bold"], style(\.bold))
                        line
                        choice("Hours", ["Like macOS", "12", "24"], style(\.hours))
                        line
                        choice("Seconds", ["Off", "Home page", "Always"], style(\.seconds))
                        line
                        toggle("Clock in your color", nil, style(\.clockColour))
                        line
                        choice("Date when closed", Style.dates, style(\.dateAs))
                    }
                    Button("Start over with the look") { withAnimation(.small) { modes.style = modes.style.plainLook } }.buttonStyle(Quiet()).padding(.vertical, 14)
                }.frame(maxWidth: .infinity)
            }.scrollIndicators(.never)
        }
    }

    private var mine: Color { var n = modes.style; n.accent = Style.colours.count; return n.tint }
    @State private var sampler: NSColorSampler?
    /// macOS' own magnifying glass.
    private func pick() {
        let p = NSColorSampler()
        sampler = p
        p.show { c in
            sampler = nil
            guard let c = c?.usingColorSpace(.sRGB) else { return }
            func n(_ v: CGFloat) -> Int { Int((max(0, min(1, v)) * 255).rounded()) }
            var s = modes.style
            s.exact = n(c.redComponent) << 16 | n(c.greenComponent) << 8 | n(c.blueComponent); s.own = Double(c.hueComponent)
            withAnimation(.small) { modes.style = s }
        }
    }

    private func swatches(_ t: String, _ list: [Color], _ v: Binding<Int>) -> some View {
        HStack(spacing: 7) {
            Text(t); Spacer(minLength: 4)
            ForEach(list.indices, id: \.self) { i in
                Button { v.wrappedValue = i } label: {
                    Circle().fill(list[i]).frame(width: 18, height: 18).overlay(Circle().strokeBorder(.white.opacity(0.35), lineWidth: 1))
                        .padding(3).overlay(Circle().strokeBorder(.white, lineWidth: v.wrappedValue == i ? 1.6 : 0))
                        .overlay { if list.count > Style.colours.count, i == list.count - 1 { Image(systemName: "eyedropper.halffull").font(.system(size: 8.5, weight: .bold)).foregroundStyle(.black) } }
                }.buttonStyle(Press())
            }
        }.frame(height: 46)
    }
    private func slider(_ t: String, _ r: ClosedRange<Int>, _ v: Binding<Int>) -> some View {
        HStack(spacing: 14) {
            Text(t).frame(width: 108, alignment: .leading)
            Slide(value: Double(v.wrappedValue - r.lowerBound) / Double(r.count - 1)) { x in
                let n = r.lowerBound + Int((x * Double(r.count - 1)).rounded())
                if n != v.wrappedValue { Modes.shared.style = { var s = Modes.shared.style; if t == "See-through" { s.through = n } else if t == "Corners" { s.corners = n } else { s.size = n }; return s }() }
            }
            Text("\(v.wrappedValue)%").monospacedDigit().foregroundStyle(Color.dim).frame(width: 42, alignment: .trailing)
        }.frame(height: 46)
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

/// The real notch, closed and open, smaller and in front of a wallpaper.
struct SmallNotch: View {
    var style: Style
    @StateObject private var closed = Model(open: false)
    @StateObject private var open = Model(open: true)

    final class Model: ObservableObject {
        let state = NotchState()
        init(open: Bool) {
            let p = Place.screen.map { Place($0) }
            state.place = p?.real == true ? p! : Place(width: 60, height: 26, real: false)
            state.isOpen = open
            state.battery.power = Power(percent: 82, charging: false, plugged: false, minutes: 312)
        }
    }

    var body: some View {
        VStack(spacing: 8) {
            part(closed.state, 0.88, 44)
            part(open.state, 0.56, 134)
        }
        .onAppear(perform: put).onChange(of: style) { put() }
    }
    private func put() { withAnimation(.open) { closed.state.style = style; open.state.style = style } }
    private func part(_ s: NotchState, _ k: CGFloat, _ height: CGFloat) -> some View {
        NotchView(state: s, music: s.music, battery: s.battery, timer: s.timer, recorder: s.recorder, monitor: s.monitor)
            .frame(width: 820, height: height / k).scaleEffect(k, anchor: .top).frame(width: 388, height: height, alignment: .top)
            .background(alignment: .top) { Landscape.dawn?.resizable().scaledToFill().frame(width: 388, height: height, alignment: .top).clipped() }
            .clipShape(RoundedRectangle(cornerRadius: 13, style: .continuous)).allowsHitTesting(false)
    }
}
