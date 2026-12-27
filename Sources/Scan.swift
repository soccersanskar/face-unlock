import SwiftUI

/// The ring of the setup, in a box of 250: 72 marks, then one ring and a check mark.
struct ScanRing: View {
    let scene: Landscape
    var done: Bool, failed: Bool
    @State private var clock = Clock()
    @Environment(\.accessibilityReduceMotion) private var reduced
    private static let marks = 72, blue = Surface.rgb(0x6F8CFF), ringBlue = Surface.rgb(0x3F7BFF)
    private final class Clock {
        var fill = [Double](repeating: 0, count: ScanRing.marks)
        let panX = Weight(0.5, 0.9, 1), panY = Weight(0.45, 0.9, 1), zoom = Weight(1, 1.1, 1)
        var last = 0.0, doneAt = -1.0
    }

    /// Whether mark `i` is filled, when each half has come so far. A half begins at its side and grows up and down.
    private static func lit(_ i: Int, left: Double, right: Double) -> Bool {
        let a = 2 * Double.pi * Double(i) / Double(marks), isRight = a < .pi, have = isRight ? right : left
        return have > 0.002 && abs((isRight ? a : 2 * .pi - a) - .pi / 2) / (.pi / 2) <= have + 0.02
    }

    var body: some View {
        let still = reduced && !Glide.always
        TimelineView(.animation(minimumInterval: 1.0 / 60)) { _ in
            Canvas { g, size in
                let c = clock, now = Landscape.now, dt = c.last == 0 ? 0 : min(0.1, now - c.last)
                c.last = now
                if !done { c.doneAt = -1 } else if c.doneAt < 0 { c.doneAt = Alive.flat || still ? now - 2 : now }
                let since = done ? now - c.doneAt : 0
                let unit = Double(min(size.width, size.height)) / 250, cx = Double(size.width) / 2, cy = Double(size.height) / 2, mid = CGPoint(x: cx, y: cy)
                let inner = 101 * unit
                let hole = Path(ellipseIn: CGRect(x: cx - inner, y: cy - inner, width: 2 * inner, height: 2 * inner))
                var clipped = g
                clipped.clip(to: hole)
                if let pic = scene.photo, scene.mode != .waiting {
                    let wide = Double(pic.width), high = Double(pic.height), cover = max(2 * inner / wide, 2 * inner / high)
                    if let f = scene.seen {
                        func to(_ w: Weight, _ v: Double) { w.target = v; if Alive.flat { w.snap(v) } else { w.step(dt, still: still) } }
                        to(c.panX, Double(f.midX)); to(c.panY, Double(f.midY))
                        to(c.zoom, min(2.2, max(1, inner * 1.25 / max(1, Double(f.width) * wide * cover))))
                    }
                    let k = cover * c.zoom.value, w = wide * k, h = high * k
                    // Never past the edge of the picture.
                    let x = min(max(cx - c.panX.value * w, cx + inner - w), cx - inner), y = min(max(cy - c.panY.value * h, cy + inner - h), cy - inner)
                    clipped.draw(Image(decorative: pic, scale: 1), in: CGRect(x: x, y: y, width: w, height: h))
                } else {
                    // Nobody yet: a head and shoulders in grey.
                    clipped.fill(hole, with: .radialGradient(Gradient(colors: [Surface.rgb(0x59606E), Surface.rgb(0x1D2027)]), center: CGPoint(x: cx, y: cy - 0.3 * inner), startRadius: 0, endRadius: 1.7 * inner))
                    let u = inner / 100, x0 = cx - 100 * u, y0 = cy - 100 * u
                    func at(_ x: Double, _ y: Double) -> CGPoint { CGPoint(x: x0 + x * u, y: y0 + y * u) }
                    var head = Path(ellipseIn: CGRect(x: x0 + 64 * u, y: y0 + 46 * u, width: 72 * u, height: 72 * u))
                    head.move(to: at(28, 205))
                    head.addCurve(to: at(100, 135), control1: at(32, 153), control2: at(64, 135))
                    head.addCurve(to: at(172, 205), control1: at(136, 135), control2: at(168, 153))
                    head.closeSubpath()
                    clipped.fill(head, with: .color(.white.opacity(0.18)))
                }
                // The marks join into one ring in 0.25 s, then the picture darkens and the check draws in 0.22 s.
                let join = done ? Landscape.between(since, 0, 0.25) : 0
                for i in 0..<Self.marks {
                    let on = failed || Self.lit(i, left: scene.left, right: scene.right) || done
                    // Each mark fills in 0.15 s.
                    c.fill[i] = Alive.flat ? on ? 1 : 0 : min(1, max(0, c.fill[i] + (on ? dt : -dt) / 0.15))
                    let k = c.fill[i], a = 2 * Double.pi * Double(i) / Double(Self.marks)
                    let from = 106.7 * unit, end = (117.5 + 4.2 * k) * unit
                    let p = Path { $0.move(to: CGPoint(x: cx + sin(a) * from, y: cy - cos(a) * from)); $0.addLine(to: CGPoint(x: cx + sin(a) * end, y: cy - cos(a) * end)) }
                    let style = StrokeStyle(lineWidth: (1.67 + 0.83 * k) * unit, lineCap: .round)
                    g.stroke(p, with: .color(.white.opacity(0.22 * (1 - k) * (1 - join))), style: style)
                    g.stroke(p, with: .color((failed ? MainWindow.red : Self.blue).opacity(k * (1 - join))), style: style)
                }
                if join > 0 {
                    g.stroke(Path(ellipseIn: CGRect(x: cx - 114 * unit, y: cy - 114 * unit, width: 228 * unit, height: 228 * unit)), with: .color(Self.ringBlue.opacity(join)), lineWidth: 6 * unit)
                }
                let drawn = done ? Landscape.between(since, 0.25, 0.47) : 0
                if drawn > 0 {
                    g.fill(hole, with: .color(.black.opacity(0.67 * min(1, drawn * 3))))
                    func at(_ x: Double, _ y: Double) -> CGPoint { CGPoint(x: mid.x + (x - 12) * 3.5 * unit, y: mid.y + (y - 12) * 3.5 * unit) }
                    let tick = Path { $0.addLines([at(4, 12), at(9, 17), at(20, 6)]) }
                    g.stroke(tick.trimmedPath(from: 0, to: drawn), with: .color(.white), style: StrokeStyle(lineWidth: 7.7 * unit, lineCap: .round, lineJoin: .round))
                }
            }
        }
        .accessibilityHidden(true)
    }
}
