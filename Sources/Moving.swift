import AppKit
import AVFoundation
import Combine
import IOKit.ps
import SwiftUI
import UniformTypeIdentifiers

// Wallpapers that move. The picture under it is always the real wallpaper as well, so the lock screen, the other desktops and the glass
// see it, and when the movement rests nothing jumps. What floats and shines is moved by macOS' own window server, this app only sets it up.
// Only water, flowing clouds and glints are drawn by the app, see Water.swift. What moves in which picture is written in walls.json.

/// One thing that moves over a picture, as walls.json says it. Places and sizes are parts of the picture from its upper left,
/// sizes of its width. Windows reads the same.
struct Movement: Decodable, Equatable {
    var kind: String
    var colors: [String]?, amount: Double?, strength: Double?, speed: Double?, horizon: Double?, period: Double?, wind: Double?, seed: Int?, shape: String?
    /// Left, top, right, bottom.
    var area: [Double]?
    /// From the smallest to the largest.
    var size: [Double]?
    var way: [Double]?
    /// Where the stars and lights are: left, top, how large, and which of the colors.
    var at: [[Double]]?
    /// Window panes. What falls is only seen behind them.
    var clip: [[[Double]]]?

    static let kinds: Set<String> = ["water", "flow", "gleam", "sway", "stars", "glow", "meteor", "petals", "leaves", "snow", "rain", "ripples", "fireflies", "dust", "lanterns", "mist"]
}

/// One of our pictures and what moves over it. It has the name and the id of its picture.
struct MovingScene: Identifiable, Equatable {
    var id: String, moves: [Movement]
    var picture: Scenery? { Scenery.all.first { $0.id == id } }
    var name: String { picture?.name ?? "" }
    static func == (a: MovingScene, b: MovingScene) -> Bool { a.id == b.id }
    /// How much larger the picture gets while it sways.
    var grows: CGFloat { 1 + 2.2 * CGFloat(moves.first { $0.kind == "sway" }?.strength ?? 0) }

    /// Every picture that the list says moves, in the order of the list.
    static let all: [MovingScene] = Scenery.all.compactMap(made)
    /// Nil for a still one.
    static func made(_ p: Scenery) -> MovingScene? {
        let l = p.moves?.list ?? []
        // One with a video has nothing that moves over it.
        guard !l.isEmpty || p.video != nil else { return nil }
        return MovingScene(id: p.id, moves: l)
    }
}

/// Throws the same numbers every time, so a scene looks the same on every screen.
struct Dice: RandomNumberGenerator {
    var at: UInt64
    mutating func next() -> UInt64 {
        at &+= 0x9E3779B97F4A7C15
        var z = at
        z = (z ^ (z >> 30)) &* 0xBF58476D1CE4E5B9
        z = (z ^ (z >> 27)) &* 0x94D049BB133111EB
        return z ^ (z >> 31)
    }
}

// MARK: What it's drawn with

/// The small pictures of petals, lights, flakes and drops. Each is drawn once.
private enum Sprite {
    private static var kept: [String: CGImage] = [:]
    private static let space = CGColorSpace(name: CGColorSpace.sRGB)!
    static func colour(_ n: Int, _ o: CGFloat = 1) -> CGColor { CGColor(srgbRed: CGFloat(n >> 16 & 255) / 255, green: CGFloat(n >> 8 & 255) / 255, blue: CGFloat(n & 255) / 255, alpha: o) }
    private static func make(_ name: String, _ w: Int, _ h: Int, _ draw: (CGContext) -> Void) -> CGImage? {
        if let i = kept[name] { return i }
        guard let g = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0, space: space, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        draw(g)
        let i = g.makeImage(); kept[name] = i; return i
    }
    private static func round(_ g: CGContext, _ at: CGPoint, _ r: CGFloat, _ stops: [(CGColor, CGFloat)]) {
        guard let f = CGGradient(colorsSpace: space, colors: stops.map { $0.0 } as CFArray, locations: stops.map { $0.1 }) else { return }
        g.drawRadialGradient(f, startCenter: at, startRadius: 0, endCenter: at, endRadius: r, options: [])
    }
    static func petal(_ n: Int) -> CGImage? {
        make("petal\(n)", 96, 96) { g in
            let p = CGMutablePath()
            p.move(to: CGPoint(x: 48, y: 6))
            p.addCurve(to: CGPoint(x: 34, y: 88), control1: CGPoint(x: 10, y: 26), control2: CGPoint(x: 12, y: 66))
            p.addQuadCurve(to: CGPoint(x: 48, y: 78), control: CGPoint(x: 43, y: 86))
            p.addQuadCurve(to: CGPoint(x: 62, y: 88), control: CGPoint(x: 53, y: 86))
            p.addCurve(to: CGPoint(x: 48, y: 6), control1: CGPoint(x: 84, y: 66), control2: CGPoint(x: 86, y: 26))
            p.closeSubpath()
            g.addPath(p); g.clip()
            guard let f = CGGradient(colorsSpace: space, colors: [colour(n, 0.75), colour(n), colour(n)] as CFArray, locations: [0, 0.45, 1]) else { return }
            g.drawLinearGradient(f, start: CGPoint(x: 48, y: 0), end: CGPoint(x: 48, y: 96), options: [])
        }
    }
    static func maple(_ n: Int) -> CGImage? {
        make("maple\(n)", 96, 96) { g in
            // Half of the leaf, from the tip down to the stalk. The other half is its mirror image.
            let half: [(CGFloat, CGFloat)] = [(48, 94), (56, 72), (68, 76), (65, 62), (90, 64), (82, 54), (92, 40), (70, 38), (73, 26), (52, 32), (50, 6)]
            let l = half.map { CGPoint(x: $0.0, y: $0.1) }
            g.addLines(between: l + l.reversed().map { CGPoint(x: 96 - $0.x, y: $0.y) })
            g.setFillColor(colour(n)); g.fillPath()
        }
    }
    static func glow(_ n: Int) -> CGImage? {
        make("glow\(n)", 128, 128) { g in round(g, CGPoint(x: 64, y: 64), 64, [(colour(0xFFFFFF, 0.95), 0), (colour(n, 0.8), 0.12), (colour(n, 0.24), 0.4), (colour(n, 0), 1)]) }
    }
    /// Light without a middle, for what shines in the picture already.
    static func halo(_ n: Int) -> CGImage? {
        make("halo\(n)", 128, 128) { g in round(g, CGPoint(x: 64, y: 64), 64, [(colour(n, 0.5), 0), (colour(n, 0.2), 0.4), (colour(n, 0), 1)]) }
    }
    static func star(_ n: Int) -> CGImage? {
        make("star\(n)", 96, 96) { g in
            let m = CGPoint(x: 48, y: 48)
            round(g, m, 48, [(colour(n, 0.45), 0), (colour(n, 0.1), 0.35), (colour(n, 0), 1)])
            round(g, m, 11, [(colour(0xFFFFFF), 0), (colour(0xFFFFFF, 0.9), 0.4), (colour(n, 0), 1)])
            // Two thin rays.
            for wide in [true, false] {
                g.saveGState(); g.translateBy(x: 48, y: 48); g.scaleBy(x: wide ? 1 : 0.045, y: wide ? 0.045 : 1)
                round(g, .zero, 44, [(colour(0xFFFFFF, 0.8), 0), (colour(n, 0), 1)]); g.restoreGState()
            }
        }
    }
    /// A lantern of paper, lit from inside, with its light around it.
    static func lantern(_ n: Int) -> CGImage? {
        make("lantern\(n)", 128, 128) { g in
            round(g, CGPoint(x: 64, y: 64), 64, [(colour(n, 0.55), 0), (colour(n, 0.16), 0.45), (colour(n, 0), 1)])
            g.addPath(CGPath(roundedRect: CGRect(x: 50, y: 44, width: 28, height: 40), cornerWidth: 9, cornerHeight: 9, transform: nil)); g.setFillColor(colour(n, 0.95)); g.fillPath()
            round(g, CGPoint(x: 64, y: 56), 15, [(colour(0xFFF6DC, 0.95), 0), (colour(0xFFF6DC, 0), 1)])
        }
    }
    static func ring(_ n: Int) -> CGImage? {
        make("ring\(n)", 128, 128) { g in
            g.setStrokeColor(colour(n)); g.setLineWidth(5); g.strokeEllipse(in: CGRect(x: 4, y: 4, width: 120, height: 120))
        }
    }
    static func flake(_ n: Int) -> CGImage? { make("flake\(n)", 64, 64) { g in round(g, CGPoint(x: 32, y: 32), 32, [(colour(n), 0), (colour(n, 0.85), 0.45), (colour(n, 0), 1)]) } }
    /// A drop on its way down: clear at its upper end.
    static func drop(_ n: Int) -> CGImage? {
        make("drop\(n)", 8, 128) { g in
            guard let f = CGGradient(colorsSpace: space, colors: [colour(n), colour(n, 0)] as CFArray, locations: [0, 1]) else { return }
            g.addPath(CGPath(roundedRect: CGRect(x: 1, y: 0, width: 6, height: 128), cornerWidth: 3, cornerHeight: 3, transform: nil)); g.clip()
            g.drawLinearGradient(f, start: .zero, end: CGPoint(x: 0, y: 128), options: [])
        }
    }
    static func trail(_ n: Int) -> CGImage? {
        make("trail\(n)", 256, 6) { g in
            guard let f = CGGradient(colorsSpace: space, colors: [colour(n, 0), colour(n)] as CFArray, locations: [0, 1]) else { return }
            g.addPath(CGPath(roundedRect: CGRect(x: 0, y: 1, width: 256, height: 4), cornerWidth: 2, cornerHeight: 2, transform: nil)); g.clip()
            g.drawLinearGradient(f, start: .zero, end: CGPoint(x: 256, y: 0), options: [])
        }
    }
}

/// A scene as layers: the picture, what stays with it, and what falls in front of it. It counts from the lower left, as macOS does.
/// Without the window server, in the pictures for a check, everything stands somewhere on its way.
final class MovingStage {
    let root = CALayer(), size: CGSize
    private let ground = CALayer(), front = CALayer()
    /// The picture bent by the graphics chip, if this scene has anything that needs that.
    private(set) var water: Water?
    private var dice = Dice(at: 7)
    private static let calm = CAFrameRateRange(minimum: 15, maximum: 30, preferred: 30), slow = CAFrameRateRange(minimum: 8, maximum: 30, preferred: 15)

    init(_ s: MovingScene?, size: CGSize, picture: CGImage?, scale: CGFloat = 1) {
        self.size = size
        for l in [root, ground, front] { l.anchorPoint = CGPoint(x: 0.5, y: 0.5); l.bounds = CGRect(origin: .zero, size: size); l.position = CGPoint(x: size.width / 2, y: size.height / 2) }
        root.masksToBounds = true
        ground.contents = picture; ground.contentsGravity = .resizeAspectFill
        root.addSublayer(ground); root.addSublayer(front)
        guard let s else { return }
        bend(s, picture, scale)
        for m in s.moves {
            dice = Dice(at: UInt64(max(0, m.seed ?? 7)))
            switch m.kind {
            case "sway": sway(m)
            case "stars": twinkle(m)
            case "glow": glow(m)
            case "meteor": meteor(m)
            case "petals", "leaves", "snow": fall(m)
            case "rain": rain(m)
            case "ripples": ripples(m)
            case "fireflies", "dust": wander(m)
            case "lanterns": lanterns(m)
            case "mist": mist(m)
            default: break
            }
        }
        water?.run()
    }
    /// Stops where it is, and costs nothing until it goes on from there.
    func hold() {
        water?.hold()
        guard root.speed != 0 else { return }
        let t = root.convertTime(CACurrentMediaTime(), from: nil)
        Alive.now { root.speed = 0; root.timeOffset = t }
    }
    func run() {
        water?.run()
        guard root.speed == 0 else { return }
        Alive.now {
            let was = root.timeOffset
            root.speed = 1; root.timeOffset = 0; root.beginTime = 0
            root.beginTime = root.convertTime(CACurrentMediaTime(), from: nil) - was
        }
    }

    /// Water, what flows and the glint on paint are all done in one go.
    private func bend(_ s: MovingScene, _ picture: CGImage?, _ scale: CGFloat) {
        var w = Water.Settings()
        let water = s.moves.first { $0.kind == "water" }, flow = s.moves.first { $0.kind == "flow" }, gleam = s.moves.first { $0.kind == "gleam" }
        guard let picture, water != nil || flow != nil || gleam != nil else { return }
        if let m = water { w.strength = Float(m.strength ?? 0.002); w.speed = Float(m.speed ?? 1); w.horizon = Float(m.horizon ?? 0.5) }
        if let m = flow { w.flow = Float(m.speed ?? 0.005); w.period = Float(max(1, m.period ?? 8)) }
        if let m = gleam {
            w.gleam = Float(m.amount ?? 0.5); w.every = Float(max(4, m.period ?? 22)); w.band = Float(max(0.05, m.size?.first ?? 0.42))
            if let a = m.area, a.count == 4 { w.area = SIMD4(Float(a[0]), Float(a[1]), Float(a[2]), Float(a[3])) }
            if let v = m.way, v.count == 2 { w.way = SIMD2(Float(v[0]), Float(v[1])) }
        }
        // Without its map the water and the flow would not know where they are.
        let map = water != nil || flow != nil ? s.picture?.map() : nil
        guard map != nil || gleam != nil, let bent = Water(picture: picture, map: map, settings: w, frame: whole, scale: scale) else { return }
        self.water = bent; ground.addSublayer(bent.layer)
    }

    // MARK: Places

    /// Where the whole picture is. It's 16 by 10 and covers the stage, cut the same on both sides.
    private var whole: CGRect {
        let high = max(size.width / 1.6, size.height), wide = high * 1.6
        return CGRect(x: (size.width - wide) / 2, y: (size.height - high) / 2, width: wide, height: high)
    }
    /// A place in the picture.
    private func spot(_ x: Double, _ y: Double) -> CGPoint { CGPoint(x: whole.minX + CGFloat(x) * whole.width, y: whole.maxY - CGFloat(y) * whole.height) }
    private func area(_ m: Movement) -> CGRect {
        let a = m.area.flatMap { $0.count == 4 ? $0 : nil } ?? [0, 0, 1, 1], low = spot(a[0], a[3]), high = spot(a[2], a[1])
        return CGRect(x: low.x, y: low.y, width: high.x - low.x, height: high.y - low.y)
    }
    private func long(_ part: Double) -> CGFloat { CGFloat(part) * whole.width }

    // MARK: Numbers

    private func roll(_ a: CGFloat, _ b: CGFloat) -> CGFloat { CGFloat.random(in: min(a, b)...max(a, b), using: &dice) }
    private func time(_ a: Double, _ b: Double) -> Double { Double.random(in: min(a, b)...max(a, b), using: &dice) }
    /// Between the smallest and the largest.
    private func side(_ m: Movement, _ low: Double, _ high: Double, _ near: CGFloat) -> CGFloat {
        let a = m.size?.first ?? low, b = m.size?.last ?? high
        return max(1, long(a + (b - a) * Double(near)))
    }
    private func count(_ m: Movement, _ usual: Double) -> Int { max(0, min(200, Int((m.amount ?? usual).rounded()))) }
    private func tints(_ m: Movement, _ usual: [Int]) -> [Int] {
        let l = (m.colors ?? []).compactMap(Scenery.tint)
        return l.isEmpty ? usual : l
    }

    // MARK: Layers

    private func dot(_ i: CGImage?, _ wide: CGFloat, _ high: CGFloat? = nil) -> CALayer { let l = CALayer(); l.bounds = CGRect(x: 0, y: 0, width: wide, height: high ?? wide); l.contents = i; return l }
    /// Goes on for ever, and is already somewhere in the middle of it.
    private func forever(_ a: CAPropertyAnimation, _ seconds: Double, _ since: Double, _ rate: CAFrameRateRange = MovingStage.calm) -> CAPropertyAnimation {
        a.duration = seconds; a.repeatCount = .infinity; a.timeOffset = since * seconds; a.isRemovedOnCompletion = false; a.preferredFrameRateRange = rate
        return a
    }
    private func keys(_ path: String, _ values: [Any], smooth: Bool = false) -> CAKeyframeAnimation {
        let a = CAKeyframeAnimation(keyPath: path)
        a.values = values; a.calculationMode = smooth ? .cubic : .linear
        return a
    }
    private func points(_ l: [CGPoint], smooth: Bool = true) -> CAKeyframeAnimation { keys("position", l.map { NSValue(point: $0) }, smooth: smooth) }

    // MARK: What moves

    /// The picture leans a little to one side and back, starting from exactly where the still one is.
    private func sway(_ m: Movement) {
        let k = CGFloat(m.strength ?? 0.01), grows = 1 + 2.2 * k, a = CABasicAnimation(keyPath: "transform")
        a.fromValue = NSValue(caTransform3D: CATransform3DIdentity)
        a.toValue = NSValue(caTransform3D: CATransform3DScale(CATransform3DMakeTranslation(size.width * k, size.height * k * 0.4, 0), grows, grows, 1))
        a.autoreverses = true; a.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
        ground.add(forever(a, max(4, m.period ?? 28) / 2, 0, Self.slow), forKey: "sway")
    }
    private func twinkle(_ m: Movement) {
        let tint = tints(m, [0xFFFFFF]), most = CGFloat(m.amount ?? 0.85)
        for s in m.at ?? [] where s.count == 4 {
            let l = dot(Sprite.star(tint[max(0, Int(s[3])) % tint.count]), max(3, long(s[2]) * 1.8))
            l.position = spot(s[0], s[1]); l.opacity = Float(roll(0.1, most))
            l.add(forever(keys("opacity", [0.05, most, 0.25, most * 0.7, 0.05], smooth: true), time(5, 13), time(0, 1), Self.slow), forKey: "light")
            ground.addSublayer(l)
        }
    }
    /// Lights that are in the picture breathe.
    private func glow(_ m: Movement) {
        let tint = tints(m, [0xFFC861]), most = min(1, CGFloat(m.amount ?? 0.2) * 2), seconds = 3 / max(0.05, m.speed ?? 0.4)
        for s in m.at ?? [] where s.count == 4 {
            let l = dot(Sprite.halo(tint[max(0, Int(s[3])) % tint.count]), long(s[2]) * 2)
            l.position = spot(s[0], s[1]); l.opacity = Float(most * 0.7)
            l.add(forever(keys("opacity", [most * 0.35, most, most * 0.6, most * 0.85, most * 0.35], smooth: true), seconds * time(0.8, 1.3), time(0, 1), Self.slow), forKey: "light")
            ground.addSublayer(l)
        }
    }
    /// Now and then a star falls. It can only be seen for a moment of a long time.
    private func meteor(_ m: Movement) {
        let a = area(m), far = side(m, 0.16, 0.24, roll(0, 1)), v = m.way.flatMap { $0.count == 2 ? $0 : nil } ?? [0.9, 0.4]
        let n = CGFloat(max(0.01, hypot(v[0], v[1]))), dx = CGFloat(v[0]) / n, dy = -CGFloat(v[1]) / n, seconds = max(6, m.period ?? 40)
        let from = CGPoint(x: a.minX + roll(0, 1) * a.width, y: a.minY + roll(0, 1) * a.height), to = CGPoint(x: from.x + dx * far * 2.2, y: from.y + dy * far * 2.2)
        let l = dot(Sprite.trail(tints(m, [0xFFFFFF])[0]), far, max(2, long(0.0014)))
        l.position = from; l.opacity = 0; l.transform = CATransform3DMakeRotation(atan2(dy, dx), 0, 0, 1)
        // A second and a bit of each round.
        let part = 1.1 / seconds
        let way = points([from, from, to, to], smooth: false), light = keys("opacity", [0, 0, 0.9, 0, 0])
        way.keyTimes = [0, 0.6, NSNumber(value: 0.6 + part), 1]; light.keyTimes = [0, 0.6, NSNumber(value: 0.6 + part * 0.35), NSNumber(value: 0.6 + part), 1]
        l.add(forever(way, seconds, 0), forKey: "way"); l.add(forever(light, seconds, 0), forKey: "light")
        ground.addSublayer(l)
    }
    /// Petals, leaves and flakes come down from above the screen.
    private func fall(_ m: Movement) {
        let snow = m.kind == "snow", leaf = m.kind == "leaves"
        let tint = tints(m, snow ? [0xFFFFFF] : [0xFFD3E2]), wind = CGFloat(m.wind ?? 0.2), usual = max(0.005, m.speed ?? 0.05)
        for i in 0..<count(m, 20) {
            let near = roll(0, 1), d = side(m, snow ? 0.004 : 0.009, snow ? 0.015 : 0.034, near), n = tint[i % tint.count]
            let l = dot(snow ? Sprite.flake(n) : leaf || m.shape == "maple" ? Sprite.maple(n) : Sprite.petal(n), d)
            // What's near is faster.
            let high = size.height + d * 2, seconds = Double(high / size.height) / (usual * (0.65 + 0.7 * Double(near))), since = time(0, 1)
            let drift = wind * size.height * roll(0.5, 1.1), x = roll(0, size.width + drift)
            let sway = roll(0.006, 0.025) * size.width, swings: CGFloat = (snow ? 3 : 2) * 2 * .pi, phase = roll(0, 6.28)
            func at(_ part: Double) -> CGPoint {
                let t = CGFloat(part)
                return CGPoint(x: x - drift * t + sway * sin(t * swings + phase), y: size.height + d - high * t)
            }
            l.position = at(since); l.opacity = Float(0.55 + 0.45 * near)
            l.add(forever(points((0...16).map { at(Double($0) / 16) }), seconds, since), forKey: "way")
            if !snow {
                let z = roll(0, 6.28), full: CGFloat = i % 2 == 0 ? 6.2832 : -6.2832
                l.transform = CATransform3DRotate(CATransform3DMakeRotation(z, 0, 0, 1), z, 1, 0, 0)
                l.add(forever(keys("transform.rotation.z", [z, z + full]), time(9, 16), time(0, 1)), forKey: "turn")
                l.add(forever(keys("transform.rotation.x", [CGFloat(0), abs(full)]), time(4, 9), time(0, 1)), forKey: "tumble")
            }
            front.addSublayer(l)
        }
    }
    private func rain(_ m: Movement) {
        let tint = tints(m, [0xD3E4F5]), lean = CGFloat(m.wind ?? 0.05), usual = max(0.2, m.speed ?? 1.6), strength = CGFloat(m.strength ?? 0.35)
        var holder = front
        // Behind window panes it stays with the picture.
        if let panes = m.clip, !panes.isEmpty {
            let inside = CAShapeLayer(), path = CGMutablePath()
            for pane in panes { path.addLines(between: pane.filter { $0.count == 2 }.map { spot($0[0], $0[1]) }); path.closeSubpath() }
            inside.path = path
            holder = CALayer(); holder.frame = CGRect(origin: .zero, size: size); holder.mask = inside; ground.addSublayer(holder)
        }
        let a = holder === front ? CGRect(origin: .zero, size: size) : whole
        for i in 0..<count(m, 45) {
            let near = roll(0, 1), wide = side(m, 0.001, 0.0022, near), high = size.height * (0.045 + 0.055 * near)
            let l = dot(Sprite.drop(tint[i % tint.count]), wide, high)
            let far = a.height + high * 2, seconds = Double(far / size.height) / (usual * (0.75 + 0.5 * Double(near))), since = time(0, 1)
            let x = a.minX + roll(0, a.width + lean * far)
            func at(_ t: CGFloat) -> CGPoint { CGPoint(x: x - lean * far * t, y: a.maxY + high - far * t) }
            l.position = at(CGFloat(since)); l.opacity = Float(min(1, strength * (0.8 + 1.2 * near)))
            l.transform = CATransform3DMakeRotation(-atan(lean), 0, 0, 1)
            l.add(forever(points([at(0), at(1)], smooth: false), seconds, since), forKey: "way")
            holder.addSublayer(l)
        }
    }
    /// Rings that drops make where they land.
    private func ripples(_ m: Movement) {
        let a = area(m), tint = tints(m, [0xD8ECFF]), flat = CGFloat(max(0.15, min(1, m.horizon ?? 0.45))), seconds = max(0.4, m.period ?? 1.4)
        for i in 0..<count(m, 14) {
            let r = side(m, 0.007, 0.026, roll(0, 1))
            let l = dot(Sprite.ring(tint[i % tint.count]), r * 2, r * 2 * flat)
            l.position = CGPoint(x: a.minX + roll(0, 1) * a.width, y: a.minY + roll(0, 1) * a.height); l.opacity = 0
            let since = time(0, 1), long = seconds * time(0.85, 1.25)
            l.add(forever(keys("transform.scale", [0.08, 0.75, 1]), long, since), forKey: "wide")
            l.add(forever(keys("opacity", [0, 0.55, 0]), long, since), forKey: "light")
            ground.addSublayer(l)
        }
    }
    /// Fireflies blink as they go, dust only drifts.
    private func wander(_ m: Movement) {
        let a = area(m), fly = m.kind == "fireflies", tint = tints(m, [0xFFF4D6]), speed = m.speed ?? 0.01
        for i in 0..<count(m, 16) {
            let d = side(m, fly ? 0.006 : 0.0018, fly ? 0.018 : 0.006, roll(0, 1)) * (fly ? 2.6 : 2.2)
            let l = dot(Sprite.glow(tint[i % tint.count]), d)
            let home = CGPoint(x: a.minX + roll(0, 1) * a.width, y: a.minY + roll(0, 1) * a.height), seconds = time(16, 30)
            // As far as it gets between two turns.
            let r = max(2, long(speed) * CGFloat(seconds) / 5)
            var way = (0..<5).map { _ in CGPoint(x: home.x + roll(-r, r), y: home.y + roll(-r, r)) }
            way.append(way[0])
            let least: CGFloat = fly ? 0.05 : 0.15, most: CGFloat = fly ? 1 : 0.75
            l.position = home; l.opacity = Float(roll(least, most))
            l.add(forever(points(way), seconds, time(0, 1)), forKey: "way")
            l.add(forever(keys("opacity", [least, most, least], smooth: true), fly ? time(2.5, 6) : time(6, 12), time(0, 1), Self.slow), forKey: "light")
            ground.addSublayer(l)
        }
    }
    /// Lanterns rise, and fade before they leave their place.
    private func lanterns(_ m: Movement) {
        let a = area(m), tint = tints(m, [0xFFB45E]), speed = max(0.002, m.speed ?? 0.011), wind = CGFloat(m.wind ?? 0.1)
        for i in 0..<count(m, 9) {
            let near = roll(0, 1), d = side(m, 0.012, 0.034, near) * 2.6, l = dot(Sprite.lantern(tint[i % tint.count]), d)
            let far = a.height * roll(0.6, 1), seconds = Double(far / whole.height) / (speed * (0.7 + 0.6 * Double(near))), since = time(0, 1)
            let x = a.minX + roll(0, 1) * a.width, y = a.minY + roll(0, max(0, a.height - far)), sway = long(0.006), phase = roll(0, 6.28)
            func at(_ part: Double) -> CGPoint {
                let t = CGFloat(part)
                return CGPoint(x: x + wind * far * t + sway * sin(t * 4 * .pi + phase), y: y + far * t)
            }
            l.position = at(since); l.opacity = 0.8
            l.add(forever(points((0...12).map { at(Double($0) / 12) }), seconds, since), forKey: "way")
            l.add(forever(keys("opacity", [0, 0.95, 0.85, 0.95, 0]), seconds, since, Self.slow), forKey: "light")
            ground.addSublayer(l)
        }
    }
    /// A few long soft banks that drift to and fro.
    private func mist(_ m: Movement) {
        let a = area(m), tint = tints(m, [0xC8D4E0])[0], speed = max(0.001, m.speed ?? 0.006), most = min(1, CGFloat(m.amount ?? 0.1) * 2)
        let wide = long(m.size?.first ?? 0.6), high = CGFloat(m.size?.last ?? 0.15) * whole.height
        for i in 0..<3 {
            let l = dot(Sprite.halo(tint), wide * roll(0.8, 1.2), high * roll(0.8, 1.2))
            let x = a.minX + a.width * (CGFloat(i) + 0.5) / 3, y = a.minY + roll(0.2, 0.8) * a.height, far = a.width * roll(0.1, 0.2)
            let seconds = Double(far / whole.width) * 4 / speed
            l.position = CGPoint(x: x, y: y); l.opacity = Float(most)
            l.add(forever(points([CGPoint(x: x - far, y: y), CGPoint(x: x + far, y: y), CGPoint(x: x - far, y: y)]), seconds, time(0, 1), Self.slow), forKey: "way")
            ground.addSublayer(l)
        }
    }
}

/// Holds a stage and fills itself with it, whatever size it has.
final class StageView: NSView {
    private(set) var stage: MovingStage?
    /// A video, in front of its first picture.
    private(set) var film: AVPlayerLayer?
    init() { super.init(frame: .zero); layer = CALayer(); wantsLayer = true; layer?.masksToBounds = true }
    @available(*, unavailable) required init?(coder: NSCoder) { nil }
    override func hitTest(_ p: NSPoint) -> NSView? { nil }
    func show(_ s: MovingStage) { Alive.now { stage?.hold(); stage?.root.removeFromSuperlayer(); stage = s; layer?.insertSublayer(s.root, at: 0) }; fit() }
    func show(_ p: AVPlayer?) {
        Alive.now {
            film?.player = nil; film?.removeFromSuperlayer(); film = nil
            guard let p else { return }
            let l = AVPlayerLayer(player: p); l.videoGravity = .resizeAspectFill; layer?.addSublayer(l); film = l
        }
        fit()
    }
    private func fit() {
        Alive.now {
            film?.frame = bounds
            guard let s = stage, s.size.width > 0, s.size.height > 0 else { return }
            let k = max(bounds.width / s.size.width, bounds.height / s.size.height)
            s.root.position = CGPoint(x: bounds.midX, y: bounds.midY); s.root.setAffineTransform(CGAffineTransform(scaleX: k, y: k))
        }
    }
    override func layout() { super.layout(); fit() }
    // A preview is filled before it has a size, and SwiftUI doesn't always ask for a layout when it gets one: it would stay at nothing.
    override func setFrameSize(_ s: NSSize) { super.setFrameSize(s); fit() }
}

// MARK: The person's own videos

/// A video that was chosen. It's copied, unless it's very large. Then its place is remembered, also when it's moved.
struct Film: Codable, Equatable, Identifiable {
    var id: String, name: String
    /// Its name in our folder, or the whole path of one that stays where it is.
    var file: String, mark: Data?
    static let folder: URL = { let u = Store.folder.appendingPathComponent("Movies"); try? FileManager.default.createDirectory(at: u, withIntermediateDirectories: true); return u }()
    static let most = 500_000_000
    /// Its first picture, which is the wallpaper under it.
    var still: URL { Self.folder.appendingPathComponent(id + ".jpg") }
    var url: URL? {
        let f = FileManager.default
        guard file.hasPrefix("/") else { let u = Self.folder.appendingPathComponent(file); return f.fileExists(atPath: u.path) ? u : nil }
        if f.fileExists(atPath: file) { return URL(fileURLWithPath: file) }
        var old = false
        guard let mark, let u = try? URL(resolvingBookmarkData: mark, options: [.withoutUI, .withoutMounting], relativeTo: nil, bookmarkDataIsStale: &old), f.fileExists(atPath: u.path) else { return nil }
        return u
    }
    func remove() {
        try? FileManager.default.removeItem(at: still)
        if !file.hasPrefix("/") { try? FileManager.default.removeItem(at: Self.folder.appendingPathComponent(file)) }
    }

    /// Copies it and takes its first picture. Nil when macOS can't play it.
    static func make(_ u: URL, most: Int = Film.most) async -> Film? {
        let id = String(UUID().uuidString.prefix(8)), kind = u.pathExtension.lowercased()
        var film = Film(id: id, name: u.deletingPathExtension().lastPathComponent, file: "\(id).\(kind.isEmpty ? "mov" : kind)", mark: nil)
        guard await first(u, film.still) else { return nil }
        let size = (try? u.resourceValues(forKeys: [.fileSizeKey]))?.fileSize ?? Int.max
        if size > most || (try? FileManager.default.copyItem(at: u, to: folder.appendingPathComponent(film.file))) == nil { film.file = u.path; film.mark = try? u.bookmarkData() }
        return film
    }
    private static func first(_ u: URL, _ to: URL) async -> Bool {
        let a = AVURLAsset(url: u)
        guard (try? await a.load(.isPlayable)) == true, let long = try? await a.load(.duration), long.seconds > 0.3 else { return false }
        let g = AVAssetImageGenerator(asset: a)
        g.appliesPreferredTrackTransform = true; g.requestedTimeToleranceBefore = .zero; g.requestedTimeToleranceAfter = CMTime(value: 1, timescale: 2)
        guard let i = try? await g.image(at: .zero).image, let d = CGImageDestinationCreateWithURL(to as CFURL, UTType.jpeg.identifier as CFString, 1, nil) else { return false }
        CGImageDestinationAddImage(d, i, [kCGImageDestinationLossyCompressionQuality: 0.93] as CFDictionary)
        return CGImageDestinationFinalize(d)
    }
    /// Only its pictures, exactly as long as they are. A sound that's a little longer would make a gap, and playing it would cost power.
    static func silent(_ u: URL) async -> AVAsset? {
        let a = AVURLAsset(url: u), c = AVMutableComposition()
        guard let from = try? await a.loadTracks(withMediaType: .video).first, let long = try? await from.load(.timeRange), let turn = try? await from.load(.preferredTransform),
              let to = c.addMutableTrack(withMediaType: .video, preferredTrackID: kCMPersistentTrackID_Invalid), (try? to.insertTimeRange(long, of: from, at: .zero)) != nil else { return nil }
        to.preferredTransform = turn
        return c
    }
}

// MARK: What's chosen

/// Moves the wallpaper, on the screens that were chosen, and rests whenever nobody can see it or the power is needed.
final class Moving: ObservableObject {
    static let shared = Moving()
    /// What belongs to a look: whether it moves, and which scene or video it is.
    struct Choice: Codable, Equatable { var on = false; var scene: String?; var film: String? }
    struct Kept: Codable, Equatable {
        var choice = Choice(), films: [Film] = []
        /// Whether it rests on battery power.
        var saves = true
        /// As for the clock: 1 is the main one, 0 is all of them.
        var screen = 0
        /// The name of the picture under it. When there's another one, somebody chose that instead.
        var still: String?
    }
    /// Why it rests at the moment.
    enum Rest: Equatable {
        case calm, low, battery, away
        /// Then the real wallpaper shows, and nothing of ours is there any more.
        var gone: Bool { self != .away }
        var words: String { switch self { case .calm: "Still while Reduce motion is on"; case .low: "Still in Low Power Mode"; case .battery: "Still while on battery power"; case .away: "Still while the screen is locked" } }
    }
    static func rest(calm: Bool, low: Bool, battery: Bool, saves: Bool, away: Bool) -> Rest? { calm ? .calm : low ? .low : battery && saves ? .battery : away ? .away : nil }

    @Published private(set) var kept = Kept.saved
    @Published private(set) var resting: Rest?
    /// The scene or the video that's on its way.
    @Published private(set) var busy: String?
    @Published private(set) var stills: [String: CGImage] = [:]
    var on: Bool { kept.choice.on }
    var scene: MovingScene? { kept.choice.scene.flatMap { id in MovingScene.all.first { $0.id == id } } }
    var film: Film? { kept.choice.film.flatMap { id in kept.films.first { $0.id == id } } }
    private var windows: [CGDirectDisplayID: MovingWindow] = [:], links: [AnyCancellable] = [], source: CFRunLoopSource?, away: Set<String> = [], round = 0

    private func change(_ f: (inout Kept) -> Void) {
        var k = kept; f(&k); guard k != kept else { return }
        withAnimation(.small) { kept = k }
        Kept.saved = k; put()
    }
    /// For the pictures: nothing is kept and nothing goes on the desktop.
    func pretend(_ c: Choice, rest: Rest? = nil) { kept.choice = c; resting = rest }

    // Starting and resting

    func start() {
        guard Edition.notch, links.isEmpty else { return }
        let c = NotificationCenter.default, w = NSWorkspace.shared.notificationCenter, d = DistributedNotificationCenter.default()
        func hear(_ n: Notification.Name, _ from: NotificationCenter, _ go: @escaping (Notification) -> Void) { from.publisher(for: n).receive(on: DispatchQueue.main).sink { go($0) }.store(in: &links) }
        func leaves(_ n: Notification.Name, _ from: NotificationCenter, _ why: String, _ gone: Bool) { hear(n, from) { [weak self] _ in if gone { self?.away.insert(why) } else { self?.away.remove(why) }; self?.put() } }
        leaves(.init("com.apple.screenIsLocked"), d, "lock", true); leaves(.init("com.apple.screenIsUnlocked"), d, "lock", false)
        leaves(NSWorkspace.screensDidSleepNotification, w, "sleep", true); leaves(NSWorkspace.screensDidWakeNotification, w, "sleep", false)
        leaves(NSWorkspace.sessionDidResignActiveNotification, w, "user", true); leaves(NSWorkspace.sessionDidBecomeActiveNotification, w, "user", false)
        hear(NSWorkspace.accessibilityDisplayOptionsDidChangeNotification, w) { [weak self] _ in self?.put() }
        hear(.NSProcessInfoPowerStateDidChange, c) { [weak self] _ in self?.put() }
        hear(NSApplication.didChangeScreenParametersNotification, c) { [weak self] _ in self?.put() }
        hear(NSWorkspace.activeSpaceDidChangeNotification, w) { [weak self] _ in self?.windows.values.forEach { $0.front() } }
        // Who chose another wallpaper in macOS' settings wants to see that one.
        hear(NSWorkspace.didDeactivateApplicationNotification, w) { [weak self] n in
            guard let self, self.on, (n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication)?.bundleIdentifier == "com.apple.systempreferences" else { return }
            if NSScreen.screens.contains(where: { !Wallpaper.ours(NSWorkspace.shared.desktopImageURL(for: $0)) }) { self.off() }
        }
        // It's told only when the cable is plugged in or pulled out, not with every percent.
        source = IOPSCreateLimitedPowerNotification({ c in guard let c else { return }; Unmanaged<Moving>.fromOpaque(c).takeUnretainedValue().put() }, Unmanaged.passUnretained(self).toOpaque())?.takeRetainedValue()
        if let source { CFRunLoopAddSource(CFRunLoopGetMain(), source, .commonModes) }
        // Another picture, or the old one put back, ends it. Both are told before the picture is noted, so this looks a moment later.
        Wallpaper.shared.$name.combineLatest(Wallpaper.shared.$own).receive(on: DispatchQueue.main).sink { [weak self] _, _ in
            guard let self, self.on, Wallpaper.shared.shown?.lastPathComponent != self.kept.still else { return }
            self.off()
        }.store(in: &links)
        // One that isn't listed any more stays on the desktop as a still picture.
        if on, film == nil, scene == nil { change { $0.choice.on = false } }
        put()
        // A video that's gone from the disk is fetched again.
        if on, film == nil, let p = scene?.picture, p.video != nil, VideoWalls.file(p) == nil { VideoWalls.shared.fetch(p) { [weak self] _ in self?.put() } }
    }
    /// Takes it off the desktop, for example before the app ends. What was chosen stays chosen.
    func stop() {
        links = []; round += 1
        if let source { CFRunLoopRemoveSource(CFRunLoopGetMain(), source, .commonModes) }
        source = nil; windows.values.forEach { $0.leave() }; windows = [:]
    }
    private static var unplugged: Bool {
        guard let i = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(), let k = IOPSGetProvidingPowerSourceType(i)?.takeUnretainedValue() else { return false }
        return (k as String) == kIOPSBatteryPowerValue
    }
    private func put() {
        guard !links.isEmpty else { return }
        let r = on ? Self.rest(calm: !Animation.flows, low: ProcessInfo.processInfo.isLowPowerModeEnabled, battery: Self.unplugged, saves: kept.saves, away: !away.isEmpty) : nil
        if r != resting { withAnimation(.small) { resting = r } }
        guard on, r?.gone != true, let still = Wallpaper.shared.shown, let now = moves(still) else { windows.values.forEach { $0.leave() }; windows = [:]; return }
        let all = NSScreen.screens; var left = windows
        for i in shown(all.count) {
            guard let id = Wallpaper.number(all[i]) else { continue }
            if let w = windows[id], w.what == now { left[id] = nil; w.fit(all[i]) } else { windows[id]?.leave(); left[id] = nil; windows[id] = MovingWindow(all[i], now) }
        }
        for (id, w) in left { w.leave(); windows[id] = nil }
        windows.values.forEach { $0.held = r != nil }
    }
    /// After one of our windows is gone, macOS doesn't always say that the desktop is seen again. So it's looked at anew.
    func wake() {
        for wait in [0.1, 0.8, 2.0] { DispatchQueue.main.asyncAfter(deadline: .now() + wait) { [weak self] in self?.put(); self?.windows.values.forEach { $0.again() } } }
    }
    private func moves(_ still: URL) -> MovingWindow.What? {
        if let film { return film.url.map { MovingWindow.What(film: $0, still: still) } }
        if let p = scene?.picture, p.video != nil { return VideoWalls.file(p).map { MovingWindow.What(film: $0, still: still) } }
        return scene.map { MovingWindow.What(scene: $0, still: still) }
    }
    private func shown(_ n: Int) -> Range<Int> { var d = Desk(); d.screen = kept.screen; return d.shown(n) }

    // Choosing

    /// - Parameter done: Says what went wrong, or nil. It isn't called when something else was chosen meanwhile.
    func choose(_ s: MovingScene, done: @escaping (String?) -> Void = { _ in }) {
        guard let p = s.picture else { return done("Couldn't load it") }
        guard busy != s.id || Wallpaper.shared.busy != p.kept && VideoWalls.shared.loading != s.id else { return }
        round += 1; let mine = round
        withAnimation(.small) { busy = s.id }
        func picture() {
            Wallpaper.shared.choose(p) { [weak self] wrong in
                guard let self, self.round == mine else { return }
                withAnimation(.small) { self.busy = nil }
                if wrong == nil { self.use(Choice(on: true, scene: s.id)) }
                done(wrong)
            }
        }
        guard p.video != nil, VideoWalls.file(p) == nil else { return picture() }
        let was = Wallpaper.shared.shown
        VideoWalls.shared.fetch(p) { [weak self] wrong in
            guard let self, self.round == mine else { return }
            // Another picture was put up while it was on its way.
            guard wrong == nil, Wallpaper.shared.shown == was else { withAnimation(.small) { self.busy = nil }; if let wrong { done(wrong) }; return }
            picture()
        }
    }
    func choose(_ f: Film, done: @escaping (String?) -> Void = { _ in }) {
        round += 1; withAnimation(.small) { busy = nil }
        guard f.url != nil else { return done("That video isn't there any more") }
        guard Wallpaper.shared.take(f.still) else { return done("macOS didn't take it") }
        use(Choice(on: true, film: f.id)); done(nil)
    }
    /// Puts a picture up as a still one, also one that could move or is moving now.
    func still(_ p: Scenery, done: @escaping (String?) -> Void) {
        round += 1; withAnimation(.small) { busy = nil }
        Wallpaper.shared.choose(p) { [weak self] wrong in
            if wrong == nil { self?.off() }
            done(wrong)
        }
    }
    private func use(_ c: Choice) { change { $0.choice = c; $0.still = Wallpaper.shared.shown?.lastPathComponent } }
    /// Lets the person look for a video.
    func pick(done: @escaping (String?) -> Void) {
        let p = NSOpenPanel(); p.allowedContentTypes = [.mpeg4Movie, .quickTimeMovie]; p.allowsMultipleSelection = false; p.canChooseDirectories = false; p.message = "Choose a video for your desktop. It plays without sound."; p.prompt = "Use it"
        NSApp.activate(ignoringOtherApps: true)
        p.begin { [weak self] r in if r == .OK, let u = p.url { self?.take(u, done: done) } }
    }
    func take(_ u: URL, done: @escaping (String?) -> Void) {
        round += 1; let mine = round
        withAnimation(.small) { busy = "film" }
        Task { @MainActor [weak self] in
            let f = await Film.make(u)
            guard let self, self.round == mine else { f?.remove(); return }
            withAnimation(.small) { self.busy = nil }
            guard let f else { return done("Couldn't use that video") }
            guard Wallpaper.shared.take(f.still) else { f.remove(); return done("macOS didn't take it") }
            // The last three are kept, so that a look can bring one back.
            let old = self.kept.films.dropFirst(2)
            self.change { $0.films = [f] + $0.films.prefix(2); $0.choice = Choice(on: true, film: f.id); $0.still = Wallpaper.shared.shown?.lastPathComponent }
            old.forEach { $0.remove() }
            self.draw(); done(nil)
        }
    }
    /// Its picture stays on the desktop as a still one.
    func off() { round += 1; withAnimation(.small) { busy = nil }; change { $0.choice.on = false } }
    func letGo() { if !stills.isEmpty { stills = [:] } }
    func remove(_ f: Film) { if film == f { off() }; change { $0.films.removeAll { $0.id == f.id }; if $0.choice.film == f.id { $0.choice.film = nil } }; stills[f.id] = nil; f.remove() }
    /// Still, on every screen, as at first. Their videos stay.
    func reset() { off(); VideoWalls.shared.cancel(); change { k in let films = k.films; k = Kept(); k.films = films } }
    /// When the person has everything deleted.
    func forget() { off(); VideoWalls.shared.forget(); kept.films.forEach { $0.remove() }; change { $0 = Kept() }; stills = [:] }
    var saves: Bool { get { kept.saves } set { change { $0.saves = newValue } } }
    var screen: Int { get { kept.screen } set { change { $0.screen = newValue } } }

    /// For looks. Without anything, or with what's there already, nothing changes. A video that was removed meanwhile leaves everything as it is.
    var data: Data? {
        get { try? JSONEncoder().encode(kept.choice) }
        set {
            guard let c = newValue.flatMap({ try? JSONDecoder().decode(Choice.self, from: $0) }), c != kept.choice else { return }
            if !c.on { off() } else if let id = c.film { if let f = kept.films.first(where: { $0.id == id }) { choose(f) } } else if let s = MovingScene.all.first(where: { $0.id == c.scene }) { choose(s) }
        }
    }

    /// Small pictures of the videos, read when the page opens.
    func draw() {
        let l = kept.films.filter { stills[$0.id] == nil }
        guard !l.isEmpty else { return }
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let new = l.compactMap { f in Scenery.small(f.still, 160).map { (f.id, $0) } }
            DispatchQueue.main.async { withAnimation(.small) { for (id, i) in new { self?.stills[id] = i } } }
        }
    }
}
extension Moving.Kept {
    static var saved: Self {
        get { UserDefaults.standard.data(forKey: "moving").flatMap { try? JSONDecoder().decode(Self.self, from: $0) } ?? Self() }
        set { UserDefaults.standard.set(try? JSONEncoder().encode(newValue), forKey: "moving") }
    }
    init(from d: Decoder) throws {
        self.init()
        let c = try d.container(keyedBy: CodingKeys.self)
        choice = (try? c.decode(Moving.Choice.self, forKey: .choice)) ?? choice; films = (try? c.decode([Film].self, forKey: .films)) ?? films
        saves = try c.decodeIfPresent(Bool.self, forKey: .saves) ?? saves; screen = max(0, try c.decodeIfPresent(Int.self, forKey: .screen) ?? screen); still = try c.decodeIfPresent(String.self, forKey: .still)
    }
}

// MARK: On the desktop

/// The one on a screen: right above macOS' wallpaper, and under the clock, the widgets, the icons and all windows.
final class MovingWindow: NSPanel {
    struct What: Equatable { var scene: MovingScene?; var film: URL?; var still: URL }
    let what: What
    /// While the screen is locked or asleep.
    var held = false { didSet { if held != oldValue { look() } } }
    private(set) var running = false
    private let view = StageView()
    /// The menu bar always leaves a strip of the wallpaper free, so our own window counts as seen even behind one that fills the screen.
    /// This one is empty and a little smaller than the room for windows. When that's covered, there's nothing worth moving.
    let probe = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
    private var seen = false, gone = false, round = 0, made = CGSize.zero, player: AVQueuePlayer?, looper: AVPlayerLooper?

    init(_ s: NSScreen, _ w: What) {
        what = w
        super.init(contentRect: s.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        for p in [self, probe] {
            p.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopWindow))); p.ignoresMouseEvents = true
            p.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
            p.hasShadow = false; p.isReleasedWhenClosed = false; p.hidesOnDeactivate = false; p.animationBehavior = .none; p.isExcludedFromWindowsMenu = true
            NotificationCenter.default.addObserver(self, selector: #selector(changed(_:)), name: NSWindow.didChangeOcclusionStateNotification, object: p)
        }
        isOpaque = true; backgroundColor = .black; alphaValue = 0; contentView = view
        probe.isOpaque = false; probe.backgroundColor = .clear
        fit(s)
    }
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
    override func constrainFrameRect(_ r: NSRect, to s: NSScreen?) -> NSRect { r }

    func fit(_ s: NSScreen) {
        guard !gone else { return }
        if frame != s.frame { setFrame(s.frame, display: true) }
        // Round corners and small gaps at the edges don't count.
        let room = s.visibleFrame.insetBy(dx: 12, dy: 12)
        if probe.frame != room { probe.setFrame(room, display: false) }
        if made != s.frame.size { made = s.frame.size; load(s.backingScaleFactor) }
    }
    /// The desktops of macOS get wallpapers of their own on the same level, so this comes in front of them again.
    func front() { guard !gone, alphaValue > 0 else { return }; orderFrontRegardless(); probe.orderFrontRegardless() }

    private func load(_ scale: CGFloat) {
        round += 1; let mine = round, z = made, side = Int(max(z.width, z.height) * scale * (what.scene?.grows ?? 1)), u = what.still
        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            let i = CGImageSourceCreateWithURL(u as CFURL, nil).flatMap { CGImageSourceCreateThumbnailAtIndex($0, 0, [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceCreateThumbnailWithTransform: true, kCGImageSourceShouldCacheImmediately: true, kCGImageSourceThumbnailMaxPixelSize: side] as CFDictionary) }
            DispatchQueue.main.async { self?.build(i, z, scale, mine) }
        }
    }
    private func build(_ i: CGImage?, _ z: CGSize, _ scale: CGFloat, _ mine: Int) {
        // Without its picture the still wallpaper stays.
        guard !gone, round == mine, let i else { return }
        let s = MovingStage(what.scene, size: z, picture: i, scale: scale)
        if !running { s.hold() }
        view.show(s)
        if let f = what.film, player == nil { play(f) }
        if alphaValue == 0 {
            orderFrontRegardless(); probe.orderFrontRegardless()
            NSAnimationContext.runAnimationGroup { $0.duration = 0.8; animator().alphaValue = 1 }
        }
        look()
    }
    private func play(_ f: URL) {
        Task { @MainActor [weak self] in
            guard let a = await Film.silent(f), let self, !self.gone, self.player == nil else { return }
            let p = AVQueuePlayer()
            // Or the screen would never go to sleep.
            p.isMuted = true; p.preventsDisplaySleepDuringVideoPlayback = false; p.allowsExternalPlayback = false
            self.looper = AVPlayerLooper(player: p, templateItem: AVPlayerItem(asset: a)); self.player = p
            self.view.show(p)
            if self.running { p.play() }
        }
    }
    @objc private func changed(_ n: Notification) { look() }
    /// Puts it in motion or at rest once more, also when nothing seems to have changed.
    func again() { guard !gone else { return }; front(); running.toggle(); look(force: true) }
    private func look(force: Bool = false) {
        let free = probe.occlusionState.contains(.visible)
        if free { seen = true }
        let now = !gone && !held && occlusionState.contains(.visible) && (free || !seen)
        guard force || now != running else { return }
        running = now
        if now { view.stage?.run(); player?.play() } else { view.stage?.hold(); player?.pause() }
    }
    /// The real wallpaper is the same picture, so this fades into it.
    func leave() {
        guard !gone else { return }
        gone = true; probe.orderOut(nil)
        NSAnimationContext.runAnimationGroup({ $0.duration = 0.6; animator().alphaValue = 0 }) {
            self.orderOut(nil); self.look()
            self.looper?.disableLooping(); self.player?.removeAllItems(); self.view.show(nil as AVPlayer?); self.looper = nil; self.player = nil
        }
    }
}

// MARK: The page

/// A scene that moves in a small frame, for as long as the pointer is on it.
struct MovingPreview: NSViewRepresentable {
    var scene: MovingScene, picture: CGImage?
    final class Loop { var player: AVQueuePlayer?, looper: AVPlayerLooper? }
    func makeCoordinator() -> Loop { Loop() }
    func makeNSView(context: Context) -> StageView {
        let v = StageView(); v.show(MovingStage(scene, size: CGSize(width: 480, height: 300), picture: picture, scale: 2))
        if let u = scene.picture?.loop {
            let p = AVQueuePlayer()
            p.isMuted = true; p.preventsDisplaySleepDuringVideoPlayback = false; p.allowsExternalPlayback = false
            context.coordinator.looper = AVPlayerLooper(player: p, templateItem: AVPlayerItem(url: u)); context.coordinator.player = p
            v.show(p); p.play()
        }
        return v
    }
    func updateNSView(_ v: StageView, context: Context) {}
    static func dismantleNSView(_ v: StageView, coordinator: Loop) {
        v.stage?.hold(); coordinator.player?.pause(); coordinator.looper?.disableLooping(); v.show(nil as AVPlayer?); coordinator.looper = nil; coordinator.player = nil
    }
}

/// The person's own videos, and how it all moves. It's at the head of the section Animated, above our moving pictures. 428 points wide.
struct MovingPicks: View {
    /// Tells the person what happened, and whether that's bad.
    var say: (String, Bool) -> Void
    @ObservedObject var moving = Moving.shared
    @ObservedObject var keeper = DeskKeeper.shared
    init(wide: Bool = false, say: @escaping (String, Bool) -> Void) { self.say = say }

    var body: some View {
        VStack(spacing: 8) {
            films.frame(height: 38)
            if keeper.screens > 1 { places.frame(height: 32) }
        }.onAppear { moving.draw() }
    }
    private func words(_ name: String) -> String { moving.resting?.words ?? "\(name) is moving" }

    private var films: some View {
        HStack(spacing: 8) {
            Button { moving.pick { say($0 ?? words("Your video"), $0 != nil) } } label: {
                HStack(spacing: 10) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 7, style: .continuous).fill(.white.opacity(0.14))
                        if moving.busy == "film" { ProgressView().controlSize(.small).transition(.opacity) } else { Image(systemName: "plus").font(.system(size: 12, weight: .semibold)).transition(.opacity) }
                    }.frame(width: 42, height: 26)
                    Text("Your own video").font(Letters.face(12.5, .semibold))
                    Spacer(minLength: 0)
                }.padding(.horizontal, 7).frame(maxWidth: .infinity).frame(height: 38).background(RoundedRectangle(cornerRadius: 12, style: .continuous).fill(Color.tile)).contentShape(Rectangle())
            }.buttonStyle(Press(grow: 1.01)).help("An MP4 or MOV from this Mac. It plays without sound.")
            ForEach(moving.kept.films) { f in
                FilmTile(film: f, still: moving.stills[f.id], on: moving.on && moving.film == f, rest: moving.resting) { moving.choose(f) { say($0 ?? words(f.name), $0 != nil) } } remove: { moving.remove(f) }
                    .frame(width: 60, height: 38).transition(.scale(scale: 0.8).combined(with: .opacity))
            }
        }
    }
    private var places: some View {
        let n = keeper.screens, at = Moving.place(moving.screen, n)
        return Parts(names: Desk.places(n), at: at) { v in moving.screen = v == n ? 0 : v + 1 }.help("On which screen")
    }
}
extension Moving {
    /// Which button for the screens is lit.
    static func place(_ screen: Int, _ n: Int) -> Int { var d = Desk(); d.screen = screen; return screen == 0 ? n : d.shown(n).lowerBound }
}

private struct FilmTile: View {
    var film: Film, still: CGImage?, on: Bool, rest: Moving.Rest?, go: () -> Void, remove: () -> Void
    @State private var over = false
    var body: some View {
        Button(action: go) {
            Color.white.opacity(0.06).overlay { if let still { Image(decorative: still, scale: 1).resizable().scaledToFill() } }
                .overlay(alignment: .bottomTrailing) { if on, let rest { Pause(rest: rest) } }.modifier(Framed(on: on, corner: 10))
        }.buttonStyle(Press()).help(film.name).accessibilityLabel(film.name)
        .overlay(alignment: .topLeading) {
            if over { Button(action: remove) { Image(systemName: "xmark").font(.system(size: 7.5, weight: .heavy)).foregroundStyle(.black).frame(width: 15, height: 15).background(Circle().fill(.white)).padding(3).contentShape(Circle()) }.buttonStyle(Press()).offset(x: -5, y: -5).help("Remove this video").transition(.scale.combined(with: .opacity)) }
        }.onHover { h in withAnimation(.small) { over = h } }
    }
}
/// Says that it's chosen, but rests at the moment.
private struct Pause: View {
    var rest: Moving.Rest
    var body: some View { Image(systemName: "pause.fill").font(.system(size: 8, weight: .bold)).foregroundStyle(.white).frame(width: 18, height: 18).background(Circle().fill(.black.opacity(0.55))).padding(4).help(rest.words).transition(.scale(scale: 0.7).combined(with: .opacity)) }
}
private struct Framed: ViewModifier {
    var on: Bool, corner: CGFloat
    func body(content: Content) -> some View {
        let s = RoundedRectangle(cornerRadius: corner, style: .continuous)
        content.clipShape(s).overlay { s.strokeBorder(.white.opacity(on ? 1 : 0.13), lineWidth: on ? 2 : 1).animation(.small, value: on) }.contentShape(s)
    }
}
