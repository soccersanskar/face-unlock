import SwiftUI

/// The ring of small marks around a face, for the setup and for the lock screen. Angles go from the top, clockwise.
enum ScanMarks {
    /// How bright mark `i` of `n` is, when each half has been filled so far. A half begins at its side and grows up and down.
    static func lit(_ i: Int, of n: Int, left: Double, right: Double) -> Double {
        let a = 2 * Double.pi * (Double(i) + 0.5) / Double(n), right_ = a < .pi, have = right_ ? right : left
        if have < 0.002 { return 0 }
        let away = abs((right_ ? a : 2 * .pi - a) - .pi / 2) / (.pi / 2)
        return Landscape.between(have - away, -0.08, 0.04)
    }
    static func draw(_ g: GraphicsContext, _ c: CGPoint, radius: Double, long: Double, thick: Double, n: Int, alpha: Double, ink: Color, strong: (Int) -> Double) {
        if alpha < 0.01 { return }
        for i in 0..<n {
            let a = 2 * Double.pi * (Double(i) + 0.5) / Double(n), k = strong(i), end = radius + long * (0.55 + 0.45 * k)
            let p = Path { $0.move(to: CGPoint(x: c.x + sin(a) * radius, y: c.y - cos(a) * radius)); $0.addLine(to: CGPoint(x: c.x + sin(a) * end, y: c.y - cos(a) * end)) }
            g.stroke(p, with: .color(ink.opacity((0.24 + 0.76 * k) * alpha)), style: StrokeStyle(lineWidth: thick, lineCap: .round))
        }
    }
    /// The marks joined into one ring, closing from the bottom on both sides.
    static func ring(_ g: GraphicsContext, _ c: CGPoint, radius: Double, thick: Double, part: Double, ink: Color) {
        if part < 0.01 { return }
        let p = Path { $0.addArc(center: c, radius: radius, startAngle: .radians(.pi / 2 - part * .pi), endAngle: .radians(.pi / 2 + part * .pi), clockwise: false) }
        g.stroke(p, with: .color(ink), style: StrokeStyle(lineWidth: thick, lineCap: .round))
    }
    static func tick(_ g: GraphicsContext, _ c: CGPoint, side: Double, part: Double, thick: Double, ink: Color) {
        if part < 0.01 { return }
        g.stroke(Tick(part: part).path(in: CGRect(x: c.x - side / 2, y: c.y - side / 2, width: side, height: side)), with: .color(ink), style: StrokeStyle(lineWidth: thick, lineCap: .round, lineJoin: .round))
    }
}

/// The round live picture of the setup. The marks fill in the direction the head turns, then join into one ring with a check mark.
struct ScanRing: View {
    let scene: Landscape
    var done: Bool, failed: Bool
    @State private var clock = Clock()
    @Environment(\.accessibilityReduceMotion) private var reduced
    private final class Clock {
        let left = Weight(0, 0.35, 0.9), right = Weight(0, 0.35, 0.9), centre = Weight(0, 0.4, 1, fades: true)
        let panX = Weight(0.5, 0.9, 1), panY = Weight(0.45, 0.9, 1), zoom = Weight(1, 1.1, 1)
        var last = 0.0, doneAt = -1.0
    }

    var body: some View {
        let still = reduced && !Glide.always
        TimelineView(.animation) { _ in
            Canvas { g, size in
                let c = clock, now = Landscape.now, dt = c.last == 0 ? 0 : min(0.1, now - c.last)
                c.last = now
                if !done { c.doneAt = -1 } else if c.doneAt < 0 { c.doneAt = Alive.flat ? now - 2 : now }
                let since = done ? now - c.doneAt : 0
                func to(_ w: Weight, _ v: Double) { w.target = v; if Alive.flat { w.snap(v) } else { w.step(dt, still: still) } }
                to(c.left, done ? 1 : scene.left); to(c.right, done ? 1 : scene.right); to(c.centre, scene.centre)

                let cx = Double(size.width) / 2, cy = Double(size.height) / 2, whole = min(cx, cy), mid = CGPoint(x: cx, y: cy)
                let long = whole * 0.11, r = whole - long - 2, inner = r - whole * 0.07
                let hole = Path(ellipseIn: CGRect(x: cx - inner, y: cy - inner, width: 2 * inner, height: 2 * inner))
                g.fill(hole, with: .color(.white.opacity(0.07)))
                if let pic = scene.photo, scene.mode != .waiting {
                    let wide = Double(pic.width), high = Double(pic.height)
                    if let f = scene.seen {
                        to(c.panX, Double(f.midX)); to(c.panY, Double(f.midY))
                        to(c.zoom, min(2.2, max(1, inner * 1.25 / max(1, Double(f.width) * wide * max(2 * inner / wide, 2 * inner / high)))))
                    }
                    let k = max(2 * inner / wide, 2 * inner / high) * c.zoom.value, w = wide * k, h = high * k
                    // Never past the edge of the picture.
                    let x = min(max(cx - c.panX.value * w, cx + inner - w), cx - inner), y = min(max(cy - c.panY.value * h, cy + inner - h), cy - inner)
                    var clipped = g
                    clipped.clip(to: hole)
                    clipped.draw(Image(decorative: pic, scale: 1), in: CGRect(x: x, y: y, width: w, height: h))
                }
                let join = done ? still ? 1 : Landscape.between(since, 0.15, 0.6) : 0
                let ink: Color = failed ? MainWindow.red : .white, n = 60
                // While it looks for somebody it knows, a light goes round.
                let turns = scene.checking && !done && !failed, at = still ? 0 : (now * 0.8).truncatingRemainder(dividingBy: 1)
                ScanMarks.draw(g, mid, radius: r, long: long, thick: 2.6, n: n, alpha: 1 - join, ink: ink) { i in
                    if failed { return 1 }
                    var k = max(ScanMarks.lit(i, of: n, left: c.left.value, right: c.right.value), 0.3 * c.centre.value)
                    if turns { let d = (Double(i) / Double(n) - at + 1).truncatingRemainder(dividingBy: 1); k = max(k, max(0, 1 - 3 * d)) }
                    return k
                }
                ScanMarks.ring(g, mid, radius: r + long * 0.4, thick: 4, part: join, ink: .white)
                let tick = done ? still ? 1 : Landscape.between(since, 0.45, 0.85) : 0
                if tick > 0 {
                    g.fill(hole, with: .color(.black.opacity(0.5 * min(1, tick * 3))))
                    ScanMarks.tick(g, mid, side: inner * 1.1, part: tick, thick: inner * 0.09, ink: .white)
                }
            }
        }
        .accessibilityHidden(true)
    }
}

/// Face unlock on the lock screen: the ring turns while it looks, closes and draws a check mark when it's you, all in about
/// half a second. The unlock never waits for it.
struct UnlockRing: View {
    var state: FaceSign.State
    var size = 54.0
    @State private var since = Date()
    @State private var rests = false
    @Environment(\.accessibilityReduceMotion) private var reduced

    var body: some View {
        let still = reduced && !Glide.always
        TimelineView(.animation(paused: rests || still)) { t in
            Canvas { g, all in
                let s = Alive.flat || still ? 2 : max(0, t.date.timeIntervalSince(since))
                let cx = Double(all.width) / 2, cy = Double(all.height) / 2, whole = min(cx, cy), mid = CGPoint(x: cx, y: cy)
                let long = whole * 0.24, r = whole - long - 1.5, n = 30
                let yes = state == .yes, no = state == .no, turns = state == .looking || state == .checking
                let join = yes ? Landscape.between(s, 0, 0.24) : 0
                let at = still ? 0 : (t.date.timeIntervalSinceReferenceDate * (state == .checking ? 1.4 : 0.8)).truncatingRemainder(dividingBy: 1)
                ScanMarks.draw(g, mid, radius: r, long: long, thick: 2, n: n, alpha: 1 - join, ink: no ? MainWindow.red : .white) { i in
                    if no { return 1 }
                    if !turns { return 0.3 }
                    // Two lights opposite each other.
                    let d = ((Double(i) / Double(n) - at + 1) * 2).truncatingRemainder(dividingBy: 1)
                    return max(0, 1 - 1.6 * d)
                }
                ScanMarks.ring(g, mid, radius: r + long / 2, thick: 2.6, part: join, ink: .white)
                if yes { ScanMarks.tick(g, mid, side: r * 1.7, part: Landscape.between(s, 0.14, 0.45), thick: 3, ink: .white) }
                else {
                    var lock = g.resolve(Image(systemName: "lock.fill"))
                    lock.shading = .color(no ? MainWindow.red : .white)
                    let k = r * 0.95 / max(1, Double(lock.size.height)), wide = Double(lock.size.width) * k, high = Double(lock.size.height) * k
                    g.draw(lock, in: CGRect(x: cx - wide / 2, y: cy - high / 2, width: wide, height: high))
                }
            }
        }
        .frame(width: size, height: size * 1.2)
        .onChange(of: state) { _, new in begin(new) }
        .onAppear { begin(state) }
        .accessibilityHidden(true)
    }
    /// Once nothing moves any more, nothing is drawn again.
    private func begin(_ new: FaceSign.State) {
        let now = Date()
        since = now; rests = false
        if new == .looking || new == .checking { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.8) { if since == now { rests = true } }
    }
}
