import SwiftUI

/// The sign for face unlock, on the lock screen, in the setup and in the notch: a plain padlock that opens into a check
/// mark. It holds the place until the real one is chosen, so everything that draws it goes through here.
/// The numbers are for a black disc 76 points across, with the middle at 0.
final class FaceSign {
    enum State { case asleep, resting, looking, checking, yes, no }

    private let bright = Weight(0.45, 0.3, 1, fades: true), red = Weight(0, 0.24, 1, fades: true), tick = Weight(0, 0.24, 1, fades: true)
    private var since = 0.0, still = false
    var state = State.asleep { didSet { if state != oldValue { since = 0 } } }
    /// Where it looks, from -1 to 1 each way. A padlock looks nowhere.
    var look = CGVector.zero

    static func glance(_ t: Double) -> Double {
        switch t.truncatingRemainder(dividingBy: 7.4) { case ..<1.1: return 0; case ..<2: return -0.85; case ..<2.5: return -0.3; case ..<3.6: return 0.85; default: return 0 }
    }

    /// Goes on by some seconds. False when nothing moves any more, so nothing has to be drawn again.
    @discardableResult func step(_ dt: Double, still: Bool) -> Bool {
        self.still = still
        since += dt
        let checking = state == .checking
        // While it checks, it gets gently darker and lighter.
        bright.target = state == .asleep ? 0.45 : state == .resting ? 0.65 : checking && !still ? 0.75 + 0.25 * cos(since * 2 * .pi / 1.2) : 1
        red.target = state == .no ? 1 : 0
        tick.target = state == .yes ? 1 : 0
        var moves = checking && !still || state == .yes && since < 0.5
        for s in [bright, red, tick] { if s.moves { moves = true }; s.step(dt, still: still) }
        return moves
    }

    /// `k` is how large, 1 for a disc of 76 points, and `show` how visible.
    func draw(_ g: GraphicsContext, _ at: CGPoint, _ k: Double, _ show: Double = 1) {
        if show < 0.01 { return }
        func lock(_ c: Color, _ alpha: Double) {
            if alpha > 0.01 { g.draw(Text(Image(systemName: "lock.fill")).font(.system(size: 28 * k, weight: .medium)).foregroundColor(c.opacity(alpha)), at: at) }
        }
        let locked = bright.part * (1 - tick.part) * show
        lock(.white, locked * (1 - red.part)); lock(.alarm, locked * red.part)
        let t = still || state != .yes ? 1 : Landscape.between(since, 0.1, 0.36), ax = Double(at.x), ay = Double(at.y)
        if tick.part > 0.01, t > 0 {
            let p = Path { $0.addLines([(-10.5, 0.8), (-3.4, 8), (11, -7.4)].map { CGPoint(x: ax + $0.0 * k, y: ay + $0.1 * k) }) }
            g.stroke(p.trimmedPath(from: 0, to: t), with: .color(.white.opacity(tick.part * show)), style: StrokeStyle(lineWidth: max(3.4 * k, 2), lineCap: .round, lineJoin: .round))
        }
    }
}

/// The sign in a view of its own. Size is the disc it's made for.
struct SignView: View {
    var state = FaceSign.State.looking, size = 76.0
    /// Whether it looks around for somebody.
    var searches = false
    @SwiftUI.State private var clock = Clock()
    @SwiftUI.State private var rests = false
    @Environment(\.accessibilityReduceMotion) private var reduced
    private final class Clock { let sign = FaceSign(); var last = 0.0, begun = false, from = 0.0 }

    var body: some View {
        let still = reduced && !Glide.always
        TimelineView(.animation(paused: rests)) { t in
            Canvas { g, all in
                _ = t.date
                let now = Landscape.now, c = clock
                if !c.begun {
                    (c.begun, c.last, c.from) = (true, now, now)
                    // A picture drawn without a window has only this one moment.
                    if Alive.flat { c.sign.state = state; for _ in 0..<90 { c.sign.step(1 / 60, still: still) } }
                }
                if c.sign.state != state { c.from = now }
                c.sign.state = state
                c.sign.look = CGVector(dx: searches && !still ? FaceSign.glance(now - c.from) : 0, dy: 0)
                let moves = c.sign.step(min(0.1, now - c.last), still: still)
                c.last = now
                c.sign.draw(g, CGPoint(x: all.width / 2, y: all.height / 2), size / 76)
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
    static func state(_ l: Unlocker.Look) -> FaceSign.State {
        switch l { case .off: return .asleep; case .resting: return .resting; case .looking: return .looking; case .checking: return .checking; case .yes: return .yes; case .no, .paused: return .no }
    }
    var body: some View {
        SignView(state: Self.state(look), size: size)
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
