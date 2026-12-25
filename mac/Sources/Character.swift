import SwiftUI

extension Animation {
    /// The springs everything in the app moves with.
    static var open: Animation { motion == 0 ? .easeOut(duration: 0.24) : .spring(response: motion == 2 ? 0.46 : 0.42, dampingFraction: motion == 2 ? 0.62 : 0.78) }
    static var close: Animation { motion == 0 ? .easeOut(duration: 0.2) : .spring(response: 0.38, dampingFraction: motion == 2 ? 0.82 : 0.95) }
    static var small: Animation { motion == 0 ? .easeOut(duration: 0.16) : .spring(response: 0.3, dampingFraction: motion == 2 ? 0.6 : 0.75) }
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
    /// Digits roll to their new value instead of jumping there.
    func rolls<V: Equatable>(_ v: V) -> some View { contentTransition(.numericText()).animation(.small, value: v) }
    /// Words that change blur over into the new ones.
    func turns<V: Hashable>(_ v: V) -> some View { id(v).transition(.blurReplace) }
}

/// The face that belongs to the app: two eyes and a mouth that change with what's going on.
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

/// Blinks now and then, and looks around when asked to.
struct LivingEyes: View {
    var open = 1.0, smile = 1.0, searching = false, colour = Color.white
    @Environment(\.accessibilityReduceMotion) private var reduced
    private static let places = [0, -0.85, -0.85, 0.7, 0.95, 0, 0.5, -0.6]
    /// Eyes don't swing like a pendulum. They rest somewhere, then go on to the next place quickly.
    static func glance(_ t: Double) -> Double {
        let n = t / 0.75, i = Int(n.rounded(.down)), p = min(1, (n - n.rounded(.down)) / 0.36), ease = p * p * (3 - 2 * p)
        func at(_ k: Int) -> Double { places[((k % places.count) + places.count) % places.count] }
        return at(i - 1) + (at(i) - at(i - 1)) * ease
    }
    var body: some View {
        let still = reduced && !Glide.always
        TimelineView(.animation(minimumInterval: 1 / 60, paused: open < 0.12 || still)) { t in
            let now = t.date.timeIntervalSinceReferenceDate, beat = now.truncatingRemainder(dividingBy: 3.7)
            let blink = !still && beat < 0.16 ? sin(beat / 0.16 * .pi) : 0
            let look = searching && !still ? Self.glance(now) : 0
            Eyes(open: max(open < 0.12 ? 0 : 0.13, open * (1 - 0.9 * blink)), smile: smile, lookX: look, colour: colour)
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

/// The face with a ring around it. A light runs round the ring while the face is being checked, and when it's you the ring
/// closes, fills up and gets its tick. Windows moves the same way. Unlocking never waits for any of this.
struct FaceMark: View {
    var look: Unlocker.Look
    var size = 64.0
    @State private var awake = 0.0
    @State private var closed = 0.0
    @State private var white = 0.0
    @State private var tick = 0.0
    @State private var gap = 0.0
    @State private var shake = 0.0
    @Environment(\.accessibilityReduceMotion) private var reduced

    private var isNo: Bool { if case .no = look { return true }; if case .paused = look { return true }; return false }
    private var rests: Bool { look == .resting || look == .off }
    private var line: Double { size * 0.055 }
    private var colour: Color { isNo ? Color(red: 1, green: 0.27, blue: 0.23) : .white }

    var body: some View {
        let still = reduced && !Glide.always
        ZStack {
            LivingEyes(open: awake, smile: isNo ? -0.8 : look == .checking ? 0.7 : look == .yes ? 1 : 0.2, searching: look == .looking, colour: colour).scaleEffect(0.84).opacity(1 - white)
            TimelineView(.animation(paused: still || rests || isNo)) { t in
                let now = t.date.timeIntervalSinceReferenceDate, runs = look == .checking || look == .yes, long = 0.3 + 0.7 * closed
                ZStack {
                    Circle().inset(by: line / 2).trim(from: gap / 2, to: 1 - gap / 2).stroke(colour.opacity(isNo ? 0.9 : rests ? 0 : 0.2 + (still ? 0 : 0.06 * sin(now * 2.1))), style: StrokeStyle(lineWidth: line, lineCap: .round)).rotationEffect(.degrees(90))
                    Circle().inset(by: line / 2).trim(from: 0, to: still ? 1 : long)
                        .stroke(AngularGradient(colors: [.white.opacity(still ? 0.6 : closed), .white], center: .center, startAngle: .zero, endAngle: .degrees(360 * long)), style: StrokeStyle(lineWidth: line, lineCap: .round))
                        .rotationEffect(.degrees(still ? 0 : now.truncatingRemainder(dividingBy: 0.9) / 0.9 * 360)).opacity(runs ? 1 : 0)
                }
            }
            // It fills from the ring inwards.
            Circle().strokeBorder(.white, lineWidth: max(0, line + (size / 2 - line) * white)).opacity(white > 0 ? 1 : 0).shadow(color: .white.opacity(0.45 * white), radius: size * 0.2)
            Tick(part: tick).stroke(.black, style: StrokeStyle(lineWidth: size * 0.085, lineCap: .round, lineJoin: .round)).scaleEffect(0.86)
        }
        .frame(width: size, height: size)
        .modifier(Shake(amount: shake, wide: size * 0.14))
        .animation(.small, value: look)
        .onChange(of: look, initial: true) { _, now in
            withAnimation(.spring(response: 0.46, dampingFraction: 0.58).delay(0.08)) { awake = rests ? 0 : 1 }
            withAnimation(.small) { gap = isNo ? 0.24 : 0 }
            if now == .yes {
                withAnimation(.easeOut(duration: 0.18)) { closed = 1 }
                withAnimation(.spring(response: 0.34, dampingFraction: 0.72).delay(0.12)) { white = 1 }
                withAnimation(.easeOut(duration: 0.24).delay(0.24)) { tick = 1 }
            } else {
                withAnimation(.small) { closed = 0; white = 0; tick = 0 }
            }
            if case .no = now, !still { shake = 0; withAnimation(.linear(duration: 0.45)) { shake = 1 } }
        }
    }
}

struct Shake: GeometryEffect {
    var amount: Double, wide = 9.0
    var animatableData: Double { get { amount } set { amount = newValue } }
    func effectValue(size: CGSize) -> ProjectionTransform {
        ProjectionTransform(CGAffineTransform(translationX: sin(amount * .pi * 6) * wide * (1 - amount), y: 0))
    }
}

/// The tick that says a change took effect, and the red cross for when it didn't. It draws itself in one stroke. With a
/// color it sits on that color.
struct SignMark: View {
    var bad = false
    var swatch: Color?
    var size = 18.0
    @State private var pop = 0.0
    @State private var part = 0.0
    var body: some View {
        ZStack {
            Circle().fill(swatch ?? (bad ? Color.alarm : .white)).overlay { if swatch != nil { Circle().strokeBorder(.white.opacity(0.4), lineWidth: 1) } }
            Group { if bad { Cross(part: part).stroke(ink, style: line) } else { Tick(part: part).stroke(ink, style: line) } }
        }
        .frame(width: size, height: size).scaleEffect(pop)
        .onAppear {
            withAnimation(.spring(response: 0.32, dampingFraction: 0.6)) { pop = 1 }
            withAnimation(.easeOut(duration: 0.26).delay(0.1)) { part = 1 }
        }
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
                let way = Double(wide) + Self.gap, soft = min(12, room / 5)
                // Arabic and Hebrew begin at the right, so they glide the other way.
                let back = text.unicodeScalars.first { $0.properties.isAlphabetic }.map { (0x0590...0x08FF).contains($0.value) || (0xFB1D...0xFEFC).contains($0.value) } ?? false
                TimelineView(.animation) { now in
                    let t = now.date.timeIntervalSince(since).truncatingRemainder(dividingBy: Self.rest + Self.takes(way)) - Self.rest, x = Self.gone(t, way)
                    let start = min(1, min(x, way - x) / 8), at = back ? Double(room - wide) + x : -x
                    ZStack(alignment: .leading) {
                        words.fixedSize().offset(x: at)
                        words.fixedSize().offset(x: back ? at - way : at + way)
                    }
                    .frame(width: room, height: g.size.height, alignment: .leading).clipped()
                    .mask(LinearGradient(stops: [.init(color: .white.opacity(back ? 0 : 1 - start), location: 0), .init(color: .white, location: soft / room), .init(color: .white, location: 1 - soft / room), .init(color: .white.opacity(back ? 1 - start : 0), location: 1)], startPoint: .leading, endPoint: .trailing))
                }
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
        TimelineView(.animation(minimumInterval: 1 / 20, paused: still)) { t in
            Circle().fill(Color.alarm).opacity(still ? 1 : 0.72 + 0.28 * cos(t.date.timeIntervalSinceReferenceDate * 2.6)).frame(width: size, height: size)
        }
    }
}
