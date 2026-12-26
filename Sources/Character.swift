import SwiftUI

extension Animation {
    /// The springs everything in the app moves with.
    static var open: Animation { !flows ? Move.fade : motion == 0 ? .easeOut(duration: 0.24) : .spring(response: motion == 2 ? 0.4 : 0.34, dampingFraction: motion == 2 ? 0.64 : 0.8) }
    static var close: Animation { !flows ? Move.fade : motion == 0 ? .easeOut(duration: 0.2) : .spring(response: 0.3, dampingFraction: motion == 2 ? 0.82 : 0.95) }
    static var small: Animation { !flows ? Move.fade : motion == 0 ? .easeOut(duration: 0.16) : .spring(response: 0.24, dampingFraction: motion == 2 ? 0.6 : 0.78) }
    /// The two edges of the notch while it flows to another place, without a bounce. Windows moves the same way.
    static var front: Animation? { flow(16) }
    static var back: Animation? { flow(9.5) }
    private static func flow(_ pull: Double) -> Animation? {
        let w = pull / (motion == 0 ? 0.75 : motion == 2 ? 0.5 : 0.6)
        return !flows ? nil : .spring(Spring(mass: 1, stiffness: w * w, damping: 2 * w))
    }
    /// With reduced motion in macOS' settings nothing travels across the screen.
    static var flows: Bool { !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion || Glide.always }
    /// Calm, normal or lively.
    static var motion = 1
}

extension View {
    /// Words that change blur over into the new ones.
    func turns<V: Hashable>(_ v: V) -> some View { id(v).transition(.blurReplace) }
}

/// Only for the icon of the app.
struct Eyes: View, Animatable {
    /// 1 is wide awake, 0 has its eyes closed.
    var open = 1.0
    /// 1 smiles, 0 is neutral, below that it's sad.
    var smile = 1.0
    var lookX = 0.0
    var colour = Color.white

    var animatableData: AnimatablePair<Double, AnimatablePair<Double, Double>> {
        get { .init(open, .init(smile, lookX)) }
        set { open = newValue.first; smile = newValue.second.first; lookX = newValue.second.second }
    }

    var body: some View {
        Canvas { g, size in
            let u = min(size.width, size.height) / 50, cx = size.width / 2 + lookX * 6 * u, ey = size.height / 2 - 5 * u
            for s in [-1.0, 1.0] {
                let x = cx + s * 11 * u
                var p = Path()
                if open < 0.12 {
                    p.move(to: CGPoint(x: x - 4.5 * u, y: ey)); p.addQuadCurve(to: CGPoint(x: x + 4.5 * u, y: ey), control: CGPoint(x: x, y: ey + 5 * u))
                    g.stroke(p, with: .color(colour), style: StrokeStyle(lineWidth: 3.2 * u, lineCap: .round))
                } else {
                    p.move(to: CGPoint(x: x, y: ey - 5.5 * u * open)); p.addLine(to: CGPoint(x: x, y: ey + 5.5 * u * open))
                    g.stroke(p, with: .color(colour), style: StrokeStyle(lineWidth: 5.6 * u, lineCap: .round))
                }
            }
            let my = size.height / 2 + 11 * u, w = 8 * u, b = smile * 6.5 * u, mx = cx - lookX * 1.5 * u
            var m = Path()
            m.move(to: CGPoint(x: mx - w, y: my - b * 0.35)); m.addQuadCurve(to: CGPoint(x: mx + w, y: my - b * 0.35), control: CGPoint(x: mx, y: my + b))
            g.stroke(m, with: .color(colour), style: StrokeStyle(lineWidth: 3.6 * u, lineCap: .round))
        }
    }
}

struct Tick: Shape {
    var part = 1.0
    var animatableData: Double { get { part } set { part = newValue } }
    func path(in r: CGRect) -> Path {
        var p = Path()
        p.move(to: CGPoint(x: r.minX + r.width * 0.27, y: r.minY + r.height * 0.53))
        p.addLine(to: CGPoint(x: r.minX + r.width * 0.43, y: r.minY + r.height * 0.68))
        p.addLine(to: CGPoint(x: r.minX + r.width * 0.74, y: r.minY + r.height * 0.34))
        return p.trimmedPath(from: 0, to: part)
    }
}

struct Shake: GeometryEffect {
    var amount: Double, wide = 9.0
    var animatableData: Double { get { amount } set { amount = newValue } }
    func effectValue(size: CGSize) -> ProjectionTransform {
        ProjectionTransform(CGAffineTransform(translationX: sin(amount * .pi * 6) * wide * (1 - amount), y: 0))
    }
}

/// The tick that says a change took effect, and the red cross for when it didn't. Its circle closes, then it draws itself in one
/// stroke. With a color it sits on that color.
struct SignMark: View {
    var bad = false
    var swatch: Color?
    var size = 18.0
    var body: some View { DrawsIn { ring, part in SignFace(bad: bad, swatch: swatch, size: size, ring: ring, part: part) } }
}
/// The same at any moment of being drawn.
struct SignFace: View {
    var bad = false, swatch: Color?, size = 18.0, ring = 1.0, part = 1.0
    var body: some View {
        let ground: Color = swatch ?? (bad ? .alarm : .white), late: Animation? = Move.still ? nil : Animation.easeOut(duration: 0.12).delay(0.12)
        ZStack {
            Circle().fill(ground).overlay { if swatch != nil { Circle().strokeBorder(.white.opacity(0.4), lineWidth: 1) } }.opacity(ring).animation(late, value: ring)
            ClosingRing(part: ring, line: size * 0.1).foregroundStyle(ground)
            Group { if bad { Cross(part: part).stroke(ink, style: line) } else { Tick(part: part).stroke(ink, style: line) } }
        }.frame(width: size, height: size)
    }
    private var line: StrokeStyle { StrokeStyle(lineWidth: size * 0.115, lineCap: .round, lineJoin: .round) }
    private var ink: Color {
        if bad { return .white }
        guard let swatch, let c = NSColor(swatch).usingColorSpace(.sRGB) else { return .black }
        return 0.299 * c.redComponent + 0.587 * c.greenComponent + 0.114 * c.blueComponent > 0.55 ? .black : .white
    }
}

struct Cross: Shape {
    var part = 1.0
    var animatableData: Double { get { part } set { part = newValue } }
    func path(in r: CGRect) -> Path {
        var p = Path()
        for (n, s) in [1.0, -1.0].enumerated() {
            let t = max(0, min(1, part * 2 - Double(n))), a = r.width * 0.17
            if t <= 0 { continue }
            p.move(to: CGPoint(x: r.midX - a * s, y: r.midY - a)); p.addLine(to: CGPoint(x: r.midX - a * s + 2 * a * s * t, y: r.midY - a + 2 * a * t))
        }
        return p
    }
}

/// One line in the room there is. If it's longer, it rests for a moment, glides past once, and rests again.
struct Glide: View {
    var text: String, size: CGFloat
    var weight = NSFont.Weight.semibold
    @State private var since = Date()
    @Environment(\.accessibilityReduceMotion) private var still
    static let gap = 34.0, speed = 27.0, rest = 2.4, ease = 0.8
    /// Only for the pictures from the build machine, which has motion switched off.
    static var always = false

    static func width(_ s: String, _ size: CGFloat, _ weight: NSFont.Weight) -> CGFloat { Letters.wide(s, size, weight) }
    static func takes(_ way: Double) -> Double { way / speed + ease }
    /// How far it has come after a time: an even pace, with a gentle start and stop.
    static func gone(_ t: Double, _ way: Double) -> Double {
        let all = takes(way)
        if t <= 0 { return 0 }
        if t >= all { return way }
        if t < ease { return speed * t * t / (2 * ease) }
        if t > all - ease { return way - speed * (all - t) * (all - t) / (2 * ease) }
        return speed * (t - ease / 2)
    }

    private var words: some View { Text(text).font(.system(size: size, weight: weight == .semibold ? .semibold : .regular)).lineLimit(1) }
    var body: some View {
        GeometryReader { g in
            let wide = Self.width(text, size, weight), room = g.size.width
            if wide <= room + 0.5 || (still && !Self.always) || room < 20 { words.truncationMode(.tail).frame(width: room, height: g.size.height, alignment: .leading) } else {
                // Arabic and Hebrew begin at the right, so they glide the other way.
                let back = text.unicodeScalars.first { $0.properties.isAlphabetic }.map { (0x0590...0x08FF).contains($0.value) || (0xFB1D...0xFEFC).contains($0.value) } ?? false
                if Alive.flat { words.frame(width: room, height: g.size.height, alignment: .leading) }
                else { Gliding(words: words, wide: wide, room: room, tall: g.size.height, back: back, since: since).frame(width: room, height: g.size.height) }
            }
        }
        .frame(height: ceil(size * 1.25)).onChange(of: text) { since = Date() }
    }
}

/// The red dot of a recording. It breathes, slowly enough not to nag.
struct RedDot: View {
    var size = 8.0
    @Environment(\.accessibilityReduceMotion) private var still
    var body: some View {
        let dot = Circle().fill(Color.alarm).frame(width: size, height: size)
        if still { dot } else { Breathing(low: 0.44, once: 1.2, size: CGSize(width: size, height: size)) { dot } }
    }
}
