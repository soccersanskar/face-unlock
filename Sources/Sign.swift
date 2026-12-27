import SwiftUI

/// The sign for face unlock, on the lock screen, in the setup and in the notch: a solid white padlock. It breathes a little
/// while it looks for you, and a soft shade passes over its body while your face is checked. When it's you, the shackle springs open, the body becomes a disc, the disc opens
/// into a ring, and the check mark is drawn in it. Windows draws the same with the same numbers, which are in points at the
/// size 1, with the middle at 0. The unlock never waits for any of this.
final class FaceSign {
    enum State { case asleep, resting, looking, checking, yes, no }

    /// In a round disc the lock is drawn smaller than on a notch, or its shackle would stand over the edge.
    private let tight: Double
    private let bright = Weight(0.5, 0.3, 1, fades: true), shackle = Weight(1, 0.16, 1, fades: true), red = Weight(0, 0.2, 1, fades: true), scan = Weight(0, 0.3, 1, fades: true)
    private let lift = Weight(0, 0.26, 0.5), form = Weight(0, 0.4, 0.72), hole = Weight(0, 0.34, 1), done = Weight(0, 0.24, 1, fades: true)
    /// While it only looks, it breathes once and then waits, in seconds. So hardly anything is drawn while nobody is there.
    private static let breath = 0.9, pause = 3.6
    private var since = 0.0, ran = 0.0, still = false
    var state = State.asleep { didSet { if state != oldValue { since = 0 } } }
    init(tight: Double = 0.8) { self.tight = tight }
    /// Seconds until it breathes again, while it only waits, and the way to skip them.
    var waits: Double? { state == .looking && !still ? max(0.05, Self.pause - since.truncatingRemainder(dividingBy: Self.pause)) : nil }
    func skip(_ s: Double) { since += s }

    /// Goes on by some seconds. False when nothing moves any more, so nothing has to be drawn again.
    @discardableResult func step(_ dt: Double, still: Bool) -> Bool {
        self.still = still
        since += dt
        let yes = state == .yes, checks = state == .checking && !still
        bright.target = state == .asleep || state == .resting ? 0.5 : 1
        red.target = state == .no ? 1 : 0
        scan.target = checks ? 1 : 0
        ran = scan.value > 0.01 ? ran + dt : 0
        lift.target = yes ? 1 : 0
        form.target = yes && since >= 0.13 ? 1 : 0
        hole.target = yes && since >= 0.24 ? 1 : 0
        done.target = yes ? 1 : 0
        // One thing after the other, and on the way back it waits until the body is whole again.
        shackle.target = yes ? since >= 0.14 ? 0 : 1 : hole.value > 0.1 ? 0 : 1
        var moves = checks || yes && since < 0.78 || !still && state == .looking && since.truncatingRemainder(dividingBy: Self.pause) < Self.breath + 0.05
        for s in [shackle, bright, red, scan, lift, form, hole, done] { if s.moves { moves = true }; s.step(dt, still: still) }
        return moves
    }

    /// `k` is how large, 1 for a disc of 76 points, and `alpha` how visible.
    func draw(_ g: GraphicsContext, _ at: CGPoint, _ k: Double, _ alpha: Double = 1) {
        if alpha < 0.01 { return }
        func mix(_ a: Double, _ b: Double, _ t: Double) -> Double { a + (b - a) * t }
        var g = g
        let m = form.value, mm = form.part, now = state == .looking ? since.truncatingRemainder(dividingBy: Self.pause) : since
        let breathes = !still && (state == .checking || state == .looking && now < Self.breath), breath: Double = breathes ? 0.5 - 0.5 * cos(now * 2 * .pi / Self.breath) : 0
        let size: Double = k * mix(tight, 1, m) * (1 - 0.035 * breath)
        g.translateBy(x: at.x, y: at.y)
        g.scaleBy(x: size, y: size)
        g.opacity = alpha * bright.part
        let r = red.part, ink = Color(red: 1, green: mix(1, 82 / 255, r), blue: mix(1, 74 / 255, r)), low = Color(red: mix(0.88, 1, r), green: mix(0.88, 82 / 255, r), blue: mix(0.88, 74 / 255, r))

        let wide: Double = mix(50, 58.4, m), high: Double = mix(40, 58.4, m), top: Double = mix(-7, -29.2, m)
        if shackle.part > 0.01 {
            var s = g
            s.opacity = alpha * bright.part * shackle.part
            s.translateBy(x: 0, y: -9 * lift.value + 14 * mm)
            let end: Double = 2 - 15 * min(1, max(0, lift.value * 1.6))
            s.stroke(Path {
                $0.move(to: CGPoint(x: -14.5, y: 2)); $0.addLine(to: CGPoint(x: -14.5, y: -17))
                $0.addArc(center: CGPoint(x: 0, y: -17), radius: 14.5, startAngle: .degrees(180), endAngle: .degrees(0), clockwise: false)
                $0.addLine(to: CGPoint(x: 14.5, y: end))
            }, with: .color(ink), style: StrokeStyle(lineWidth: 7, lineCap: .round, lineJoin: .round))
        }
        let box = CGRect(x: -wide / 2, y: top, width: wide, height: high), open: Double = hole.part * (wide / 2 - max(2.4, 2 / size)), round: Double = min(mix(11.5, 29.2, mm), high / 2)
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
            s.opacity = alpha * done.part * hole.part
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
                if !moves, !rests {
                    let waits = c.sign.waits, now = state
                    DispatchQueue.main.async { rests = true }
                    if let waits { DispatchQueue.main.asyncAfter(deadline: .now() + waits) { if rests, c.sign.state == now { c.sign.skip(waits); wake() } } }
                }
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
    /// The disc the sign is made for: at 76 the lock is 50 wide.
    var size = 76.0
    @SwiftUI.State private var shake = 0.0
    @Environment(\.accessibilityReduceMotion) private var reduced
    static func state(_ l: Unlocker.Look) -> FaceSign.State {
        switch l { case .off: return .asleep; case .resting: return .resting; case .looking: return .looking; case .checking: return .checking; case .yes: return .yes; case .no, .paused: return .no }
    }
    var body: some View {
        SignView(state: Self.state(look), size: size, round: false)
            .modifier(Shake(amount: shake, wide: 6))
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
