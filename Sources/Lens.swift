import SwiftUI

/// The sign for face unlock: one thin ring, like the lens of a camera. It turns to where you are, gets smaller to focus
/// while a light runs round it, and opens into the circle of a check mark when it's you. It's always the same ring that
/// moves on, whatever comes next. The lock screen, the setup and the notch all show this one, and Windows draws the same
/// with the same numbers. They are for a black disc 76 points across, with the middle at 0.
final class Lens {
    enum State { case asleep, resting, looking, checking, yes, no }

    /// The width of every line, and how big the ring is when it's open.
    private static let line = 2.4, wide = 28.0
    /// When the check mark is drawn, in seconds after it knew you. The unlock never waits for it.
    private static let tickFrom = 0.14, tickTo = 0.40, lap = 0.9

    private let r = Weight(7, 0.36, 0.78), x = Weight(0, 0.42, 0.88), y = Weight(0, 0.42, 0.88)
    private let shine = Weight(0, 0.28, 1, fades: true), light = Weight(0, 0.24, 1, fades: true), red = Weight(0, 0.24, 1, fades: true), tick = Weight(0, 0.24, 1, fades: true), bright = Weight(0.5, 0.3, 1, fades: true)
    private var since = 0.0, turn = 0.0, focus = 0.0, still = false
    var state = State.asleep { didSet { if state != oldValue { since = 0 } } }
    /// Where it looks, from -1 to 1 each way.
    var look = CGVector.zero

    /// Where calm eyes look: a glance to one side, a stop, the other side, then straight ahead for a while.
    static func glance(_ t: Double) -> Double {
        switch t.truncatingRemainder(dividingBy: 7.4) { case ..<1.1: return 0; case ..<2: return -0.85; case ..<2.5: return -0.3; case ..<3.6: return 0.85; default: return 0 }
    }

    /// Goes on by some seconds. False when nothing moves any more, so nothing has to be drawn again.
    @discardableResult func step(_ dt: Double, still: Bool) -> Bool {
        self.still = still
        since += dt
        let checking = state == .checking, looks = state == .looking
        // While it checks, the ring goes gently in and out, like a lens that looks for its focus.
        focus = checking && !still ? focus + dt : 0
        switch state {
        case .asleep: r.target = 7
        case .resting: r.target = 10
        case .looking: r.target = 20
        case .yes: r.target = Self.wide
        case .checking, .no: r.target = 14.5 + 1.4 * sin(focus * 2 * .pi / 1.6)
        }
        (x.target, y.target) = looks ? (look.dx, look.dy) : (0, 0)
        shine.target = looks || checking || state == .no ? 1 : 0
        light.target = checking ? 1 : 0
        red.target = state == .no ? 1 : 0
        tick.target = state == .yes ? 1 : 0
        bright.target = state == .asleep ? 0.55 : state == .resting ? 0.75 : 1
        if light.value > 0.01 { turn = (turn + dt / Self.lap).truncatingRemainder(dividingBy: 1) }
        var moves = checking && !still || state == .yes && since < Self.tickTo + 0.1
        for s in [r, x, y, shine, light, red, tick, bright] { if s.moves { moves = true }; s.step(dt, still: still) }
        return moves
    }

    /// `k` is how large, 1 for a disc of 76 points, and `show` how visible.
    func draw(_ g: GraphicsContext, _ at: CGPoint, _ k: Double, _ show: Double = 1) {
        if show < 0.01 { return }
        let wide = Self.wide, r = max(2, self.r.value), line = max(Self.line * k, min(2, 5 * k)), ax = Double(at.x), ay = Double(at.y)
        // The smaller the ring, the more room it has, but it never comes near the edge.
        let room = min(6.5, max(0, (wide - r) * 0.8))
        let cx: Double = ax + x.value * room * k, cy: Double = ay + y.value * room * k
        func arc(_ x: Double, _ y: Double, _ r: Double, _ from: Double, _ long: Double) -> Path {
            Path { $0.addArc(center: CGPoint(x: x, y: y), radius: max(0, r), startAngle: .degrees(from - 90), endAngle: .degrees(from + long - 90), clockwise: false) }
        }
        func stroke(_ p: Path, _ alpha: Double, _ width: Double) {
            let s = StrokeStyle(lineWidth: width, lineCap: .round, lineJoin: .round)
            if red.part < 0.99 { g.stroke(p, with: .color(.white.opacity(alpha * (1 - red.part))), style: s) }
            if red.part > 0.01 { g.stroke(p, with: .color(.alarm.opacity(alpha * red.part)), style: s) }
        }
        if light.part > 0.01 {
            let alpha = light.part * show
            if still { stroke(arc(ax, ay, wide * k, 0, 360), 0.4 * alpha, line) }
            else {
                // It fades out along its tail, and only the head is round.
                let long = 130.0, head = turn * 360, start = Angle.degrees(head - long - 90)
                let fade = Gradient(stops: [.init(color: .white.opacity(0), location: 0), .init(color: .white.opacity(0.35 * alpha), location: long / 720), .init(color: .white.opacity(alpha), location: long / 360), .init(color: .white.opacity(alpha), location: 0.7), .init(color: .white.opacity(0), location: 0.71)])
                g.stroke(arc(ax, ay, wide * k, head - long, long), with: .conicGradient(fade, center: at, angle: start), style: StrokeStyle(lineWidth: line))
                let a = head * .pi / 180, tx: Double = ax + wide * k * sin(a), ty: Double = ay - wide * k * cos(a)
                g.fill(Path(ellipseIn: CGRect(x: tx - line / 2, y: ty - line / 2, width: line, height: line)), with: .color(.white.opacity(alpha)))
            }
        }
        stroke(arc(cx, cy, r * k, 0, 360), bright.part * show, line)
        // The light on the glass sits a little deeper than the ring, so it moves further when the lens turns.
        let glass = shine.part * min(1, max(0, (r - 9) / 4)) * min(1, max(0, (26 - r) / 4))
        if glass > 0.01 { stroke(arc(cx - x.value * 1.5 * k, cy - y.value * 1.5 * k, (r - 7) * k, -70 + 14 * x.value, 56), 0.55 * glass * show, line) }
        let t = still || state != .yes ? 1 : Landscape.between(since, Self.tickFrom, Self.tickTo)
        if tick.part > 0.01, t > 0 {
            let p = Path { $0.addLines([(-10.5, 0.8), (-3.4, 8), (11, -7.4)].map { CGPoint(x: ax + $0.0 * k, y: ay + $0.1 * k) }) }
            g.stroke(p.trimmedPath(from: 0, to: t), with: .color(.white.opacity(tick.part * show)), style: StrokeStyle(lineWidth: max(2.8 * k, line), lineCap: .round, lineJoin: .round))
        }
    }
}

/// The lens in a view of its own. Size is the disc it's made for, and the open ring takes three quarters of that.
struct LensView: View {
    var state = Lens.State.looking, size = 76.0
    /// Whether it looks around for somebody.
    var searches = false
    @SwiftUI.State private var clock = Clock()
    @SwiftUI.State private var rests = false
    @Environment(\.accessibilityReduceMotion) private var reduced
    private final class Clock { let lens = Lens(); var last = 0.0, begun = false, from = 0.0 }

    var body: some View {
        let still = reduced && !Glide.always
        TimelineView(.animation(paused: rests)) { t in
            Canvas { g, all in
                _ = t.date
                let now = Landscape.now, c = clock
                if !c.begun {
                    (c.begun, c.last, c.from) = (true, now, now)
                    // A picture drawn without a window has only this one moment.
                    if Alive.flat { c.lens.state = state; for _ in 0..<90 { c.lens.step(1 / 60, still: still) } }
                }
                if c.lens.state != state { c.from = now }
                c.lens.state = state
                c.lens.look = CGVector(dx: searches && !still ? Lens.glance(now - c.from) : 0, dy: 0)
                let moves = c.lens.step(min(0.1, now - c.last), still: still)
                c.last = now
                c.lens.draw(g, CGPoint(x: all.width / 2, y: all.height / 2), size / 76)
                if !moves, !searches || still { DispatchQueue.main.async { if !rests { rests = true } } }
            }
        }
        .frame(width: size, height: size)
        .onChange(of: state) { wake() }.onChange(of: searches) { wake() }
        .accessibilityHidden(true)
    }
    private func wake() { clock.last = Landscape.now; rests = false }
}

/// What face unlock is doing, for the notch on the lock screen.
struct FaceMark: View {
    var look: Unlocker.Look
    var size = 44.0
    @State private var shake = 0.0
    @Environment(\.accessibilityReduceMotion) private var reduced
    static func state(_ l: Unlocker.Look) -> Lens.State {
        switch l { case .off: return .asleep; case .resting: return .resting; case .looking: return .looking; case .checking: return .checking; case .yes: return .yes; case .no, .paused: return .no }
    }
    var body: some View {
        LensView(state: Self.state(look), size: size, searches: look == .looking)
            .modifier(Shake(amount: shake, wide: size * 0.1))
            .onChange(of: look, initial: true) { _, now in
                if case .no = now, !reduced || Glide.always { shake = 0; withAnimation(.linear(duration: 0.45)) { shake = 1 } }
            }
    }
}

/// The app's own small sign: the lens on a dark tile.
struct Badge: View {
    var body: some View {
        let s = RoundedRectangle(cornerRadius: 15, style: .continuous)
        s.fill(LinearGradient(colors: [Color(white: 0.16), Color(white: 0.03)], startPoint: .top, endPoint: .bottom)).overlay(s.strokeBorder(.white.opacity(0.18), lineWidth: 0.8))
            .overlay { LensView(state: .looking, size: 62) }.frame(width: 58, height: 58)
    }
}
