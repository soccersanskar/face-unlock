import SwiftUI

/// The sign for face unlock, on the lock screen, in the setup and in the notch: a solid white padlock. While it looks and
/// checks, a soft shade runs over its body. When it's you, the shackle springs open, the body becomes a disc, the disc opens
/// into a ring, and the check mark is drawn in it. Windows draws the same with the same numbers, which are in points at the
/// size 1, with the middle at 0. The unlock never waits for any of this.
final class FaceSign {
    enum State { case asleep, resting, looking, checking, yes, no }

    /// In a round disc the lock is drawn smaller than on a notch, or its shackle would stand over the edge.
    private let tight: Double
    private let show = Weight(0.8, 0.42, 0.85), bright = Weight(0.45, 0.24, 1, fades: true), red = Weight(0, 0.16, 1, fades: true), scan = Weight(0, 0.3, 1, fades: true)
    private let lift = Weight(0, 0.26, 0.5), form = Weight(0, 0.4, 0.72), hole = Weight(0, 0.34, 1), done = Weight(0, 0.24, 1, fades: true)
    private var since = 0.0, ran = 0.0, still = false
    var state = State.asleep { didSet { if state != oldValue { since = 0 } } }
    init(tight: Double = 0.68) { self.tight = tight }

    /// Goes on by some seconds. False when nothing moves any more, so nothing has to be drawn again.
    @discardableResult func step(_ dt: Double, still: Bool) -> Bool {
        self.still = still
        since += dt
        let yes = state == .yes, seeks = state == .looking || state == .checking
        show.target = state == .asleep || state == .resting ? 0.86 : 1
        bright.target = state == .asleep ? 0.45 : state == .resting ? 0.65 : 1
        red.target = state == .no ? 1 : 0
        scan.target = seeks && !still && (state == .checking || since > 0.4) ? 1 : 0
        ran = scan.value > 0.01 ? ran + dt : 0
        lift.target = yes ? 1 : 0
        form.target = yes && since >= 0.13 ? 1 : 0
        hole.target = yes && since >= 0.24 ? 1 : 0
        done.target = yes ? 1 : 0
        // The way back is short: nobody looks at it for long.
        for s in [form, hole] { s.response = yes ? s === form ? 0.4 : 0.34 : 0.2 }
        var moves = seeks && !still || yes && since < 0.75
        for s in [show, bright, red, scan, lift, form, hole, done] { if s.moves { moves = true }; s.step(dt, still: still) }
        return moves
    }

    /// `k` is how large, 1 for a disc of 76 points, and `alpha` how visible.
    func draw(_ g: GraphicsContext, _ at: CGPoint, _ k: Double, _ alpha: Double = 1) {
        if alpha < 0.01 { return }
        func mix(_ a: Double, _ b: Double, _ t: Double) -> Double { a + (b - a) * t }
        var g = g
        let m = form.value, mm = form.part, breath: Double = 1 - 0.035 * scan.part * (0.5 - 0.5 * cos(ran * 2 * .pi / 0.9)), size: Double = k * mix(tight, 1, mm) * show.value * breath
        g.translateBy(x: at.x, y: at.y)
        g.scaleBy(x: size, y: size)
        // Without the shackle's half, the lock would sit too low.
        g.translateBy(x: 0, y: 3 * (1 - mm))
        g.opacity = alpha * bright.part
        let r = red.part, ink = Color(red: 1, green: mix(1, 82 / 255, r), blue: mix(1, 74 / 255, r)), low = Color(red: mix(221 / 255, 1, r), green: mix(224 / 255, 82 / 255, r), blue: mix(232 / 255, 74 / 255, r))

        let wide: Double = mix(50, 58.4, m), high: Double = mix(40, 58.4, m), top: Double = mix(-7, -29.2, m)
        let gone = still ? done.part : state == .yes ? Landscape.between(since, 0.14, 0.28) : done.part
        if gone < 0.99 {
            var s = g
            s.opacity = alpha * bright.part * (1 - gone)
            s.translateBy(x: 0, y: -9 * lift.value + 14 * mm)
            let end: Double = mix(2, -13, min(1, lift.part * 1.6))
            s.stroke(Path {
                $0.move(to: CGPoint(x: -14.5, y: 2)); $0.addLine(to: CGPoint(x: -14.5, y: -17))
                $0.addArc(center: CGPoint(x: 0, y: -17), radius: 14.5, startAngle: .degrees(180), endAngle: .degrees(0), clockwise: false)
                $0.addLine(to: CGPoint(x: 14.5, y: end))
            }, with: .color(ink), style: StrokeStyle(lineWidth: 7, lineCap: .round, lineJoin: .round))
        }
        let box = CGRect(x: -wide / 2, y: top, width: wide, height: high), open: Double = 26.8 * max(0, hole.value), round: Double = min(mix(11.5, 30, mm), high / 2)
        var body = Path(roundedRect: box, cornerRadius: round, style: .circular)
        if open > 0.2 { body.addEllipse(in: CGRect(x: -open, y: -open, width: 2 * open, height: 2 * open)) }
        g.fill(body, with: open > 1 ? .color(ink) : .linearGradient(Gradient(colors: [ink, low]), startPoint: CGPoint(x: 0, y: top), endPoint: CGPoint(x: 0, y: top + high)), style: FillStyle(eoFill: true))
        if scan.part > 0.01 {
            var s = g
            s.clip(to: body, style: FillStyle(eoFill: true))
            let y: Double = top - 14 + (high + 28) * (0.5 - 0.5 * cos(ran * 2 * .pi / 1.8)), dark = Color(red: 20 / 255, green: 24 / 255, blue: 40 / 255)
            s.fill(Path(CGRect(x: -60, y: y - 16, width: 120, height: 32)), with: .linearGradient(Gradient(colors: [dark.opacity(0), dark.opacity(0.16 * scan.part), dark.opacity(0)]), startPoint: CGPoint(x: 0, y: y - 16), endPoint: CGPoint(x: 0, y: y + 16)))
        }
        let t = still || state != .yes ? 1 : Landscape.between(since, 0.42, 0.68)
        if done.part > 0.01, t > 0, open > 20 {
            var s = g
            s.opacity = alpha * done.part
            let p = Path { $0.addLines([CGPoint(x: -10.5, y: 0.8), CGPoint(x: -3.4, y: 8), CGPoint(x: 11, y: -7.4)]) }
            s.stroke(p.trimmedPath(from: 0, to: t), with: .color(.white), style: StrokeStyle(lineWidth: 2.8, lineCap: .round, lineJoin: .round))
        }
    }
}

/// The sign in a view of its own. Size is the disc it's made for.
struct SignView: View {
    var state = FaceSign.State.looking, size = 76.0
    /// Whether it lies in a round disc.
    var round = true
    @SwiftUI.State private var clock = Clock()
    @SwiftUI.State private var rests = false
    @Environment(\.accessibilityReduceMotion) private var reduced
    private final class Clock { var sign = FaceSign(); var last = 0.0, begun = false }

    var body: some View {
        let still = reduced && !Glide.always
        TimelineView(.animation(paused: rests)) { t in
            Canvas { g, all in
                _ = t.date
                let now = Landscape.now, c = clock
                if !c.begun {
                    (c.begun, c.last) = (true, now)
                    if !round { c.sign = FaceSign(tight: 1) }
                    // A picture drawn without a window has only this one moment.
                    if Alive.flat { c.sign.state = state; for _ in 0..<90 { c.sign.step(1 / 60, still: still) } }
                }
                c.sign.state = state
                let moves = c.sign.step(min(0.1, now - c.last), still: still)
                c.last = now
                c.sign.draw(g, CGPoint(x: all.width / 2, y: all.height / 2), size / 76)
                if !moves { DispatchQueue.main.async { if !rests { rests = true } } }
            }
        }
        .frame(width: size, height: size * 1.2)
        .onChange(of: state) { wake() }
        .accessibilityHidden(true)
    }
    private func wake() { clock.last = Landscape.now; rests = false }
}

/// What face unlock is doing, for the notch on the lock screen.
struct FaceMark: View {
    var look: Unlocker.Look
    var size = 70.0
    @State private var shake = 0.0
    @Environment(\.accessibilityReduceMotion) private var reduced
    static func state(_ l: Unlocker.Look) -> FaceSign.State {
        switch l { case .off: return .asleep; case .resting: return .resting; case .looking: return .looking; case .checking: return .checking; case .yes: return .yes; case .no, .paused: return .no }
    }
    var body: some View {
        SignView(state: Self.state(look), size: size, round: false)
            .modifier(Shake(amount: shake, wide: size * 0.1))
            .onChange(of: look, initial: true) { _, now in
                if case .no = now, !reduced || Glide.always { shake = 0; withAnimation(.linear(duration: 0.45)) { shake = 1 } }
            }
    }
}

/// The app's icon, where it says something about itself.
struct Badge: View {
    var size = 66.0
    var body: some View { Image(nsImage: NSApp.applicationIconImage).resizable().interpolation(.high).frame(width: size, height: size).padding(-size * 0.06).accessibilityHidden(true) }
}
