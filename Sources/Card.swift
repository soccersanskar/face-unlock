import AppKit
import SwiftUI

/// The strongest color of an app's icon, bright enough for the black notch.
enum IconTint {
    private static var known: [String: Color] = [:]
    static func of(_ icon: NSImage, key: String) -> Color {
        if let c = known[key] { return c }
        let c = strongest(icon)
        known[key] = c
        return c
    }
    /// Sorted into 24 hues. The one with the most strong pixels wins, and an icon without any gives white.
    static func strongest(_ icon: NSImage) -> Color {
        let n = 32
        var pixels = [UInt8](repeating: 0, count: n * n * 4)
        var area = CGRect(x: 0, y: 0, width: n, height: n)
        guard let picture = icon.cgImage(forProposedRect: &area, context: nil, hints: nil), let space = CGColorSpace(name: CGColorSpace.sRGB),
              let context = CGContext(data: &pixels, width: n, height: n, bitsPerComponent: 8, bytesPerRow: n * 4, space: space, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return .white }
        context.interpolationQuality = .medium
        context.draw(picture, in: CGRect(x: 0, y: 0, width: n, height: n))
        var sums = [(weight: Double, red: Double, green: Double, blue: Double)](repeating: (0, 0, 0, 0), count: 24)
        var solid = 0.0
        for i in stride(from: 0, to: pixels.count, by: 4) {
            let alpha = Double(pixels[i + 3]) / 255
            if alpha < 0.5 { continue }
            solid += 1
            let red = min(1, Double(pixels[i]) / 255 / alpha), green = min(1, Double(pixels[i + 1]) / 255 / alpha), blue = min(1, Double(pixels[i + 2]) / 255 / alpha)
            let high = max(red, green, blue), spread = high - min(red, green, blue)
            if high < 0.2 || spread / high < 0.25 { continue }
            var hue: Double
            if high == red { hue = (green - blue) / spread } else if high == green { hue = 2 + (blue - red) / spread } else { hue = 4 + (red - green) / spread }
            if hue < 0 { hue += 6 }
            let bin = min(23, Int(hue * 4))
            // Saturation times brightness, which is the spread.
            sums[bin].weight += spread; sums[bin].red += red * spread; sums[bin].green += green * spread; sums[bin].blue += blue * spread
        }
        guard let best = sums.max(by: { $0.weight < $1.weight }), solid > 0, best.weight / solid > 0.03 else { return .white }
        var red = best.red / best.weight, green = best.green / best.weight, blue = best.blue / best.weight
        // At least this bright, and a deep blue gets some white too. It would hardly be seen on black.
        let up = max(1, 0.8 / max(red, green, blue, 0.01))
        red = min(1, red * up); green = min(1, green * up); blue = min(1, blue * up)
        let light = 0.299 * red + 0.587 * green + 0.114 * blue
        if light < 0.42 { let w = (0.42 - light) / (1 - light); red += (1 - red) * w; green += (1 - green) * w; blue += (1 - blue) * w }
        return Color(.sRGB, red: red, green: green, blue: blue)
    }
}

extension Letters {
    /// How many lines words take in this much room, broken between words. A little less room is counted, to be on the safe side.
    static func rows(_ s: String, _ size: CGFloat, _ weight: NSFont.Weight, _ room: CGFloat, most: Int) -> Int {
        let fits = room * 0.95
        if wide(s, size, weight) <= fits { return 1 }
        let space = wide("a a", size, weight) - wide("aa", size, weight)
        var rows = 1, at: CGFloat = 0
        for word in s.split(whereSeparator: \.isWhitespace) {
            var w = wide(String(word), size, weight)
            if at > 0, at + space + w > fits { rows += 1; at = 0 }
            // One word that's longer than a line, like the name of a file, is broken anywhere.
            while w > fits, rows < most { w -= fits; rows += 1 }
            at += (at > 0 ? space : 0) + w
            if rows >= most { return most }
        }
        return rows
    }
}

/// What has to be read: lines under the notch, lit in the color of the app it came from.
struct CardView: View {
    static let width: CGFloat = 420
    /// Long words go on below, and the card gets taller: two lines for the title, three for what it says.
    static func height(_ p: Pop) -> CGFloat { 72 + CGFloat(titles(p) - 1) * 19 + CGFloat(says(p) - 1) * 16 }
    private static func titles(_ p: Pop) -> Int { Letters.rows(p.left, 15, .semibold, space(p) - (name(p).isEmpty ? 0 : Letters.wide(name(p), 11, .semibold) + 10), most: 2) }
    private static func says(_ p: Pop) -> Int { Letters.rows(p.right, 13, .regular, space(p), most: 3) }
    /// How wide the title is, together with the app's name.
    static func line(_ p: Pop) -> CGFloat { Glide.width(p.left, 15, .semibold) + (name(p).isEmpty ? 0 : Letters.wide(name(p), 11, .semibold) + 10) }
    /// How much room the lines have.
    static let room = width - 2 * 22 - 44 - 14
    /// A mail has its button at the right.
    static let button: CGFloat = 62
    static func space(_ p: Pop) -> CGFloat { p.mail ? room - button - 14 : room }
    /// The app's name beside the title, unless it is the title.
    static func name(_ p: Pop) -> String { p.from == p.left ? "" : p.from }

    let pop: Pop, tint: Color
    /// How far each part has come. Everything is there when nothing should move.
    @State private var icon = 0.0
    @State private var ring = 0.0
    @State private var first = 0.0
    @State private var second = 0.0
    @State private var glow = 0.0
    private var still: Bool { Animation.motion == 0 || !Animation.flows }

    var body: some View {
        let all = Alive.flat, i = all ? 1 : icon, r = all ? 1 : ring, a = all ? 1 : first, b = all ? 1 : second, g = all ? 0.28 : glow
        HStack(spacing: 14) {
            ZStack {
                RoundedRectangle(cornerRadius: 13, style: .continuous).stroke(tint, lineWidth: 2).frame(width: 40, height: 40).scaleEffect(1 + 0.6 * r).opacity(still ? 0 : 0.7 * (1 - r))
                Group {
                    if let p = pop.picture { Image(nsImage: p).resizable().interpolation(.high).frame(width: 44, height: 44).clipShape(RoundedRectangle(cornerRadius: 11, style: .continuous)) }
                    // The envelope on the service's own color. White, where the colors of apps are off, would hide it.
                    else if pop.mail, tint != .white { Glyph(name: pop.symbol, size: 20).foregroundStyle(.white).frame(width: 44, height: 44).background(RoundedRectangle(cornerRadius: 11, style: .continuous).fill(tint)) }
                    else if ["checkmark", "xmark"].contains(pop.symbol) { SignMark(bad: pop.symbol == "xmark", size: 36) }
                    else { Glyph(name: pop.symbol, size: 20).modifier(Act(symbol: pop.symbol)).foregroundStyle(tint).frame(width: 44, height: 44)
                        .background(RoundedRectangle(cornerRadius: 11, style: .continuous).fill(LinearGradient(colors: [tint.opacity(tint == .white ? 0.24 : 0.46), tint.opacity(tint == .white ? 0.16 : 0.3)], startPoint: .top, endPoint: .bottom))) }
                }
                .scaleEffect(still ? 1 : 0.45 + 0.55 * i).rotationEffect(.degrees(still ? 0 : -14 * (1 - i))).opacity(min(1, max(0, i * 2)))
            }.frame(width: 44, height: 44)
            VStack(alignment: .leading, spacing: 3) {
                HStack(alignment: .firstTextBaseline, spacing: 10) {
                    Text(pop.left).font(.system(size: 15, weight: .semibold)).lineLimit(Self.titles(pop)).fixedSize(horizontal: false, vertical: true)
                    if !Self.name(pop).isEmpty { Text(Self.name(pop)).font(Letters.face(11, .semibold)).foregroundStyle(tint).lineLimit(1).fixedSize() }
                }.modifier(Rise(part: a, still: still))
                if !pop.right.isEmpty { Text(pop.right).font(.system(size: 13)).lineLimit(Self.says(pop)).fixedSize(horizontal: false, vertical: true).foregroundStyle(.white.opacity(0.78)).modifier(Rise(part: b, still: still)) }
            }.frame(maxWidth: pop.mail ? .infinity : nil, alignment: .leading)
            // A click anywhere on the card opens it, so this only says so.
            if pop.mail { Text("Open").font(.system(size: 13, weight: .semibold)).foregroundStyle(.black).frame(width: Self.button, height: 30).background(Capsule().fill(.white)).modifier(Rise(part: b, still: still)) }
        }
        .padding(.horizontal, 22).frame(width: Self.width, height: Self.height(pop), alignment: .leading)
        .background(alignment: .leading) {
            // Faded out at the top, where the camera is.
            LinearGradient(colors: [tint.opacity(0.22), tint.opacity(0)], startPoint: .leading, endPoint: .trailing).frame(width: Self.width * 0.6)
                .mask { LinearGradient(stops: [.init(color: .clear, location: 0.1), .init(color: .white, location: 0.45)], startPoint: .top, endPoint: .bottom) }.opacity(g / 0.28).allowsHitTesting(false)
        }
        .background(alignment: .leading) {
            // It ends before the camera, which would show it as a grey edge.
            RadialGradient(colors: [tint, tint.opacity(0)], center: .center, startRadius: 0, endRadius: 74).frame(width: 148, height: 148).offset(x: -30).opacity(g * 1.3).allowsHitTesting(false)
        }
        .background(alignment: .bottom) { LinearGradient(colors: [tint.opacity(0), tint], startPoint: .top, endPoint: .bottom).frame(height: 40).opacity(g * 0.7).allowsHitTesting(false) }
        .onAppear {
            if still { withAnimation(.easeOut(duration: 0.24)) { icon = 1; first = 1; second = 1; glow = 0.28 }; ring = 1; return }
            withAnimation(.spring(response: 0.42, dampingFraction: 0.58).delay(0.05)) { icon = 1 }
            withAnimation(.easeOut(duration: 0.7).delay(0.12)) { ring = 1 }
            withAnimation(.spring(response: 0.38, dampingFraction: 0.82).delay(0.08)) { first = 1 }
            withAnimation(.spring(response: 0.38, dampingFraction: 0.82).delay(0.14)) { second = 1 }
            withAnimation(.easeOut(duration: 0.22)) { glow = 0.55 }
            withAnimation(.easeInOut(duration: 0.55).delay(0.28)) { glow = 0.28 }
        }
    }
    private struct Rise: ViewModifier {
        var part: Double, still: Bool
        func body(content: Content) -> some View { content.opacity(min(1, max(0, part))).offset(y: still ? 0 : 10 * (1 - part)) }
    }
}

/// The light along the lower edge of a card. It runs from the middle to both sides, once.
struct CardEdge: View {
    let shape: NotchShape, tint: Color
    @State private var way = 0.0
    @State private var strength = 1.0
    var body: some View {
        let far = Alive.flat ? 1 : way
        shape.stroke(tint, lineWidth: 2).opacity(Alive.flat ? 0.45 : strength)
            .mask {
                GeometryReader { g in
                    LinearGradient(colors: [.clear, .white], startPoint: UnitPoint(x: 0.5, y: 0.45), endPoint: UnitPoint(x: 0.5, y: 0.95))
                        .frame(width: g.size.width * far).frame(maxWidth: .infinity)
                }
            }
            .allowsHitTesting(false)
            .onAppear {
                let still = Animation.motion == 0 || !Animation.flows
                if still { way = 1; strength = 0; withAnimation(.easeOut(duration: 0.24)) { strength = 0.45 }; return }
                withAnimation(.easeOut(duration: 0.55).delay(0.1)) { way = 1 }
                withAnimation(.easeInOut(duration: 0.5).delay(0.55)) { strength = 0.45 }
            }
    }
}

/// What a picture does once it's there: a bell swings, the sun rises. Only once.
struct Act: ViewModifier {
    let symbol: String
    @State private var go = false
    private struct Pose { var turn = 0.0, x = 0.0, y = 0.0 }
    func body(content: Content) -> some View {
        if Alive.flat || Animation.motion == 0 || !Animation.flows { content } else {
            let bell = symbol.hasPrefix("bell"), hop = symbol.hasPrefix("calendar"), fall = symbol.hasPrefix("arrow.down"), rise = symbol.hasPrefix("sun"), star = symbol == "sparkle"
            content.keyframeAnimator(initialValue: Pose(), trigger: go) { c, p in
                c.rotationEffect(.degrees(p.turn), anchor: bell ? .top : .center).offset(x: p.x, y: p.y)
            } keyframes: { _ in
                KeyframeTrack(\.turn) {
                    LinearKeyframe(0, duration: 0.18)
                    CubicKeyframe(bell ? 20 : star ? 45 : 0, duration: 0.14)
                    CubicKeyframe(bell ? -15 : star ? 80 : 0, duration: 0.16)
                    CubicKeyframe(bell ? 8 : star ? 90 : 0, duration: 0.16)
                    CubicKeyframe(star ? 90 : 0, duration: 0.18)
                }
                KeyframeTrack(\.y) {
                    LinearKeyframe(fall ? -26 : rise ? 22 : 0, duration: 0.12)
                    CubicKeyframe(hop ? -7 : fall ? 2 : rise ? 6 : 0, duration: 0.24)
                    CubicKeyframe(0, duration: 0.16)
                    CubicKeyframe(hop ? -3 : 0, duration: 0.12)
                    CubicKeyframe(0, duration: 0.14)
                }
            }.onAppear { go = true }
        }
    }
}

/// A breath of color behind a short note.
struct Wash: ViewModifier {
    let tint: Color
    func body(content: Content) -> some View {
        content.background { LinearGradient(colors: [tint.opacity(tint == .white ? 0.1 : 0.22), tint.opacity(0)], startPoint: .leading, endPoint: .trailing).allowsHitTesting(false) }
    }
}

/// The picture of something short jumps in.
struct Leap: ViewModifier {
    @State private var part = 0.0
    func body(content: Content) -> some View {
        let still = Alive.flat || Animation.motion == 0 || !Animation.flows
        content.scaleEffect(still ? 1 : 0.4 + 0.6 * part).onAppear { withAnimation(.spring(response: 0.36, dampingFraction: 0.5).delay(0.06)) { part = 1 } }
    }
}

// MARK: Several notifications

/// The edges of the notifications behind the first one: up to two, each a little smaller and lower.
struct PileEdges: View {
    var shape: NotchShape, count: Int, spread: Bool
    var body: some View {
        ZStack(alignment: .top) {
            ForEach(Array((0..<min(2, count)).reversed()), id: \.self) { i in
                shape.fill(Color(white: i == 0 ? 0.17 : 0.11)).scaleEffect(x: 0.95 - 0.05 * CGFloat(i), y: 1, anchor: .top)
                    .offset(y: spread ? 0 : 6 * CGFloat(i + 1)).opacity(spread ? 0 : 1).transition(.opacity)
            }
            // Nothing of them shines through a notch of glass.
            if count > 0 { shape.fill(.black).blendMode(.destinationOut) }
        }.compositingGroup().allowsHitTesting(false)
    }
}

/// The ones behind the first, spread out below it.
struct Piled: View {
    @ObservedObject var state: NotchState
    @State private var out = false
    init(state: NotchState) { self.state = state }
    var body: some View {
        VStack(spacing: 0) {
            ForEach(Array(state.pile.enumerated()), id: \.element.key) { i, p in
                row(p).opacity(out ? 1 : 0).offset(y: out || !Animation.flows ? 0 : -14).animation(.hand(20, 0.9).delay(0.03 * Double(i + 1)), value: out).transition(.row)
            }
            Button { state.clearPile() } label: { Text("Clear all").font(Letters.face(11.5, .semibold)).foregroundStyle(.white.opacity(0.77)).padding(.horizontal, 14).frame(height: 24).background(Capsule().fill(.white.opacity(0.12))).contentShape(Capsule()) }
                .buttonStyle(Press()).padding(.bottom, 8).frame(height: Pile.foot).opacity(out ? 1 : 0)
        }
        .frame(width: CardView.width).gaps(state.pile.map(\.key))
        .onAppear { withAnimation(.hand(20, 0.9)) { out = true } }
    }
    private func row(_ p: Pop) -> some View {
        HStack(spacing: 12) {
            Group {
                if let i = p.picture { Image(nsImage: i).resizable().interpolation(.high) } else { Glyph(name: p.symbol, size: 15).foregroundStyle(state.light(p)) }
            }.frame(width: 30, height: 30).frame(width: 44)
            VStack(alignment: .leading, spacing: 1) {
                HStack(spacing: 8) {
                    Text(p.left).font(Letters.face(13, .semibold))
                    if !CardView.name(p).isEmpty { Text(CardView.name(p)).font(Letters.face(11, .semibold)).foregroundStyle(state.light(p)).fixedSize() }
                }
                if !p.right.isEmpty { Text(p.right).font(Letters.face(12)).foregroundStyle(.white.opacity(0.72)) }
            }.lineLimit(1)
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 22).frame(width: CardView.width, height: Pile.row).contentShape(Rectangle())
        .onTapGesture { state.lead(p) }
        .modifier(Swipes(axis: .horizontal, length: CardView.width, corner: 16, symbol: "xmark") { state.toss(p) })
        .contextMenu { Button("Open") { state.lead(p) }; Button("Clear") { state.toss(p) }; Divider(); Button("Clear all") { state.clearPile() } }
        .accessibilityElement(children: .combine).accessibilityAddTraits(.isButton)
    }
}
