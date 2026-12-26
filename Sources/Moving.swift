import AppKit
import AVFoundation
import Combine
import IOKit.ps
import SwiftUI
import UniformTypeIdentifiers

// Wallpapers that move. The picture under it is always the real wallpaper as well, so the lock screen, the other desktops and the glass
// see it, and when the movement rests nothing jumps. Everything is moved by macOS' own window server, this app only sets it up.

/// Something that moves over a picture, with its numbers.
struct Drift: Equatable {
    enum Kind { case petals, sparks, lights, stars, rain, snow }
    var kind: Kind
    /// How many there are on 1600 by 1000 points. Rain needs no number, it's the strength from 0 to 1.
    var many: Double
    var size: ClosedRange<CGFloat> = 0...0
    /// Seconds for one way, or for one breath.
    var time: ClosedRange<Double> = 1...1
    var tints: [Int] = [0xFFFFFF]
    /// Where on the screen, as parts of it, from the upper left.
    var area = CGRect(x: 0, y: 0, width: 1, height: 1)
    /// Where the lights and stars of the picture itself are. Then there are as many as these, and no others.
    var spots: [Glint] = []
    /// Window panes. What falls is only seen behind them.
    var panes: [[CGPoint]] = []
}

/// A light or a star in one of our pictures, found in it once. Parts of the picture from its upper left, how strong, and its colour.
struct Glint: Decodable, Equatable {
    var x: CGFloat, y: CGFloat, strong: CGFloat, tint: Int
    init(from d: Decoder) throws {
        var l = try d.unkeyedContainer()
        x = try l.decode(CGFloat.self); y = try l.decode(CGFloat.self); strong = try l.decode(CGFloat.self)
        tint = Int(try l.decode(String.self).dropFirst(), radix: 16) ?? 0xFFFFFF
    }
}

/// What's known of our pictures, the same file as on Windows.
struct Known: Decodable {
    struct Lights: Decodable { var size: CGFloat?; var points: [Glint] }
    /// "inside", "inside2" and so on are the panes. What else is written there is for Windows.
    struct Fall: Decodable {
        struct Key: CodingKey { var stringValue: String; var intValue: Int? { nil }; init(stringValue: String) { self.stringValue = stringValue }; init?(intValue: Int) { nil } }
        var panes: [[[CGFloat]]] = []
        init(from d: Decoder) throws {
            let c = try d.container(keyedBy: Key.self)
            for k in c.allKeys.filter({ $0.stringValue.hasPrefix("inside") }).sorted(by: { $0.stringValue < $1.stringValue }) { panes.append(try c.decode([[CGFloat]].self, forKey: k)) }
        }
    }
    var glow: Lights?, twinkle: Lights?, snow: Fall?, rain: Fall?
    static let all: [String: Known] = {
        guard let u = Bundle.main.url(forResource: "motion", withExtension: "json", subdirectory: "walls"), let d = try? Data(contentsOf: u) else { return [:] }
        return (try? JSONDecoder().decode([String: Known].self, from: d)) ?? [:]
    }()
    /// Its lights. Lanterns take their time, flames don't.
    static func lights(_ id: String, _ time: ClosedRange<Double> = 4...8) -> Drift {
        let l = all[id]?.glow, r = (l?.size ?? 0.03) * 1600
        return Drift(kind: .lights, many: 0, size: r...r, time: time, spots: l?.points ?? [])
    }
    static func stars(_ id: String) -> Drift { Drift(kind: .stars, many: 0, time: 3...8, spots: all[id]?.twinkle?.points ?? []) }
    static func panes(_ id: String) -> [[CGPoint]] {
        let f = all[id]?.snow ?? all[id]?.rain
        return (f?.panes ?? []).map { $0.filter { $0.count == 2 }.map { CGPoint(x: $0[0], y: $0[1]) } }
    }
}

/// One of our pictures and what moves over it. It has the name and the id of its picture.
struct MovingScene: Identifiable, Equatable {
    var id: String, parts: [Drift]
    /// How much larger the picture gets on its way, very slowly.
    var grows: CGFloat = 1.05
    var picture: Scenery? { Scenery.all.first { $0.id == id } }
    var name: String { picture?.name ?? "" }
    static func == (a: MovingScene, b: MovingScene) -> Bool { a.id == b.id }

    /// Written one by one, so the compiler has little to think about.
    /// Only those whose picture is still in the gallery, and first the ones that are made for it.
    static let all: [MovingScene] = {
        let l = every.filter { $0.picture != nil }
        return l.filter { $0.picture?.section == "Live" } + l.filter { $0.picture?.section != "Live" }
    }()
    static let every: [MovingScene] = {
        var l: [MovingScene] = []
        func add(_ id: String, _ parts: [Drift], grows: CGFloat = 1.05) { l.append(MovingScene(id: id, parts: parts, grows: grows)) }
        add("calm-sakura", [petals(26, [0xFFD3E2, 0xF9B4CE, 0xFFE8F0]), stars(22, 0.4)])
        add("anime-petals", [petals(40, [0xFFC4DA, 0xFF9FC3, 0xFFE3EE])])
        let rising = Drift(kind: .sparks, many: 22, size: 5...11, time: 14...26, tints: [0xFFC879, 0xFFE0A8], area: CGRect(x: 0.05, y: 0.25, width: 0.9, height: 0.6))
        add("anime-lantern-lake", [Known.lights("anime-lantern-lake"), rising, Known.stars("anime-lantern-lake")])
        add("anime-fireflies", [Known.lights("anime-fireflies", 3...7), Drift(kind: .lights, many: 14, size: 12...30, time: 3...7, tints: [0xD8FF9A, 0xB6FFCB, 0xF3FFB8], area: CGRect(x: 0.02, y: 0.3, width: 0.96, height: 0.6))])
        add("calm-first-snow", [snow])
        let windows = Drift(kind: .lights, many: 5, size: 90...170, time: 5...9, tints: [0xFFB45A], area: CGRect(x: 0.12, y: 0.68, width: 0.76, height: 0.12))
        add("anime-snow-town", [snow, windows])
        add("anime-rain-street", [Drift(kind: .rain, many: 0.8), Known.lights("anime-rain-street")], grows: 1.03)
        add("anime-late-night", [Drift(kind: .rain, many: 0.7, panes: Known.panes("anime-late-night"))], grows: 1.03)
        add("cars-rainy-night", [Drift(kind: .rain, many: 1)], grows: 1.03)
        add("space-milky-way", [Known.stars("space-milky-way")], grows: 1.08)
        add("space-northern-lights", [stars(60, 0.45)], grows: 1.08)
        add("anime-above-the-clouds", [Drift(kind: .sparks, many: 14, size: 4...9, time: 22...40, tints: [0xFFF1D0, 0xFFD9B8])], grows: 1.1)
        add("dreams-island-tree", [Known.stars("dreams-island-tree")])
        add("library-candles", [Known.lights("library-candles", 1.6...3.4)], grows: 1.03)
        add("library-fireside", [Known.lights("library-fireside", 1.4...3)], grows: 1.03)
        add("library-reading-hall", [Known.lights("library-reading-hall")])
        add("library-snowed-in", [Drift(kind: .snow, many: 34, size: 3...9, time: 13...24, panes: Known.panes("library-snowed-in"))], grows: 1.03)
        add("library-rainy-window", [Known.lights("library-rainy-window")], grows: 1.03)
        add("anime-full-moon", [stars(40, 0.5), Drift(kind: .sparks, many: 12, size: 4...9, time: 20...36, tints: [0xDCE8FF, 0xFFFFFF])], grows: 1.05)
        add("anime-last-train", [Drift(kind: .sparks, many: 18, size: 4...10, time: 16...30, tints: [0xFFE0A8, 0xFFC879])], grows: 1.04)
        add("calm-fuji", [petals(18, [0xFFD3E2, 0xF9B4CE, 0xFFE8F0])], grows: 1.04)
        add("calm-water-gate", [petals(12, [0xFFD3E2, 0xFFE8F0])], grows: 1.04)
        add("calm-evening-temple", [petals(14, [0xFFB57A, 0xE8763C, 0xFFD08A])], grows: 1.04)
        for id in ["orion", "nebula", "andromeda", "eclipse", "black-hole"] { add("space-" + id, [stars(46, 1)], grows: 1.08) }
        for g in ["aurora", "lagoon", "violet"] { add("gradients-" + g, [Drift(kind: .sparks, many: 16, size: 4...10, time: 20...36, tints: [0xFFFFFF, 0xDCE8FF])], grows: 1.12) }
        return l
    }()
    private static let snow = Drift(kind: .snow, many: 46, size: 5...15, time: 13...24)
    private static func petals(_ n: Double, _ tints: [Int]) -> Drift { Drift(kind: .petals, many: n, size: 11...27, time: 13...24, tints: tints) }
    private static func stars(_ n: Double, _ down: CGFloat) -> Drift { Drift(kind: .stars, many: n, size: 6...17, time: 3...8, tints: [0xFFFFFF, 0xDCE8FF, 0xFFF0DC], area: CGRect(x: 0, y: 0, width: 1, height: down)) }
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
            guard let f = CGGradient(colorsSpace: space, colors: [colour(0xE884A8), colour(n), colour(n)] as CFArray, locations: [0, 0.45, 1]) else { return }
            g.drawLinearGradient(f, start: CGPoint(x: 48, y: 0), end: CGPoint(x: 48, y: 96), options: [])
        }
    }
    static func glow(_ n: Int) -> CGImage? {
        make("glow\(n)", 128, 128) { g in round(g, CGPoint(x: 64, y: 64), 64, [(colour(0xFFFFFF, 0.95), 0), (colour(n, 0.8), 0.12), (colour(n, 0.24), 0.4), (colour(n, 0), 1)]) }
    }
    /// Light without a middle, for lanterns that are in the picture already.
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
    static var flake: CGImage? { make("flake", 64, 64) { g in round(g, CGPoint(x: 32, y: 32), 32, [(colour(0xFFFFFF), 0), (colour(0xFFFFFF, 0.85), 0.45), (colour(0xFFFFFF, 0), 1)]) } }
    static var trail: CGImage? {
        make("trail", 256, 6) { g in
            guard let f = CGGradient(colorsSpace: space, colors: [colour(0xFFFFFF, 0), colour(0xFFFFFF, 0.9)] as CFArray, locations: [0, 1]) else { return }
            g.addPath(CGPath(roundedRect: CGRect(x: 0, y: 1, width: 256, height: 4), cornerWidth: 2, cornerHeight: 2, transform: nil)); g.clip()
            g.drawLinearGradient(f, start: .zero, end: CGPoint(x: 256, y: 0), options: [])
        }
    }
    /// A square of drops or flakes that goes on without a seam on all sides. It's 512 points wide.
    static func sheet(rain: Bool, _ n: Int) -> CGImage? {
        make("sheet\(rain)\(n)", 1024, 1024) { g in
            var d = Dice(at: UInt64(n + 1)); let far = CGFloat(n)
            for _ in 0..<(rain ? 34 + n * 22 : 40 + n * 60) {
                let x = CGFloat.random(in: 0..<1024, using: &d), y = CGFloat.random(in: 0..<1024, using: &d), o = CGFloat.random(in: 0.35...1, using: &d)
                let r = CGFloat.random(in: 2.5...5, using: &d) / (1 + far * 0.4), long = CGFloat.random(in: 70...130, using: &d) / (1 + far * 0.5), wide = 2.6 / (1 + far * 0.45)
                // What reaches over an edge comes in again on the other side.
                for dx in [-1024, 0, 1024] as [CGFloat] { for dy in [-1024, 0, 1024] as [CGFloat] {
                    let at = CGPoint(x: x + dx, y: y + dy)
                    guard at.x > -40, at.x < 1064, at.y > -140, at.y < 1164 else { continue }
                    if rain {
                        guard let f = CGGradient(colorsSpace: space, colors: [colour(0xDCE9FF, 0.55 * o), colour(0xDCE9FF, 0)] as CFArray, locations: [0, 1]) else { continue }
                        g.saveGState(); g.clip(to: CGRect(x: at.x - wide / 2, y: at.y, width: wide, height: long))
                        g.drawLinearGradient(f, start: at, end: CGPoint(x: at.x, y: at.y + long), options: []); g.restoreGState()
                    } else { round(g, at, r, [(colour(0xFFFFFF, 0.9 * o), 0), (colour(0xFFFFFF, 0.7 * o), 0.4), (colour(0xFFFFFF, 0), 1)]) }
                } }
            }
        }
    }
}

/// A scene as layers: the picture, what stays with it, and what falls in front of it. It counts from the lower left, as macOS does.
/// Without the window server, in the pictures for a check, everything stands somewhere on its way.
final class MovingStage {
    let root = CALayer(), size: CGSize
    private let ground = CALayer()
    /// Where the next things that fall go: in front of everything, or behind the panes of a window.
    private var front = CALayer()
    private var dice = Dice(at: 7)
    private static let calm = CAFrameRateRange(minimum: 15, maximum: 30, preferred: 30), slow = CAFrameRateRange(minimum: 8, maximum: 30, preferred: 15)

    init(_ s: MovingScene?, size: CGSize, picture: CGImage?) {
        self.size = size
        root.bounds = CGRect(origin: .zero, size: size); root.masksToBounds = true
        ground.frame = root.bounds; ground.contents = picture; ground.contentsGravity = .resizeAspectFill; ground.masksToBounds = true
        root.addSublayer(ground)
        guard let s else { return }
        for p in s.parts {
            front = root
            if !p.panes.isEmpty {
                // They belong to the picture, so they grow with it.
                let pane = CALayer(), shape = CAShapeLayer(), path = CGMutablePath()
                for l in p.panes { path.addLines(between: l.map { spot($0.x, $0.y) }); path.closeSubpath() }
                shape.frame = root.bounds; shape.path = path; pane.frame = root.bounds; pane.mask = shape
                ground.addSublayer(pane); front = pane
            }
            switch p.kind {
            case .petals, .sparks: float(p)
            case .lights: glow(p)
            case .stars: twinkle(p)
            case .rain: sheets(p, rain: true)
            case .snow: sheets(p, rain: false); float(p)
            }
        }
        breathe(s.grows)
    }
    /// Stops where it is, and costs nothing until it goes on from there.
    func hold() {
        guard root.speed != 0 else { return }
        let t = root.convertTime(CACurrentMediaTime(), from: nil)
        Alive.now { root.speed = 0; root.timeOffset = t }
    }
    func run() {
        guard root.speed == 0 else { return }
        Alive.now {
            let was = root.timeOffset
            root.speed = 1; root.timeOffset = 0; root.beginTime = 0
            root.beginTime = root.convertTime(CACurrentMediaTime(), from: nil) - was
        }
    }

    private func roll(_ r: ClosedRange<CGFloat>) -> CGFloat { CGFloat.random(in: r, using: &dice) }
    private func time(_ r: ClosedRange<Double>) -> Double { Double.random(in: r, using: &dice) }
    /// A small frame has fewer of them, but not as few as its size would say.
    private func count(_ p: Drift) -> Int { max(3, Int((p.many * Double(size.width * size.height / 1_600_000).squareRoot()).rounded())) }
    /// Its place on the stage, from below.
    private func place(_ a: CGRect) -> CGRect { CGRect(x: a.minX * size.width, y: (1 - a.maxY) * size.height, width: a.width * size.width, height: a.height * size.height) }
    /// A place in the picture. It's 16 by 10 and covers the stage, cut the same on both sides.
    private func spot(_ x: CGFloat, _ y: CGFloat) -> CGPoint {
        let high = max(size.width / 1.6, size.height), wide = high * 1.6
        return CGPoint(x: (size.width - wide) / 2 + x * wide, y: size.height - (size.height - high) / 2 - y * high)
    }
    private func dot(_ i: CGImage?, _ side: CGFloat) -> CALayer { let l = CALayer(); l.bounds = CGRect(x: 0, y: 0, width: side, height: side); l.contents = i; return l }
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

    /// The picture comes closer and goes back again, starting from exactly where the still one is.
    private func breathe(_ grows: CGFloat) {
        let a = CABasicAnimation(keyPath: "transform"), aside = (grows - 1) * 0.4
        a.fromValue = NSValue(caTransform3D: CATransform3DIdentity)
        a.toValue = NSValue(caTransform3D: CATransform3DScale(CATransform3DMakeTranslation(size.width * aside, size.height * aside * 0.5, 0), grows, grows, 1))
        a.autoreverses = true; a.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
        ground.add(forever(a, 55, 0, Self.slow), forKey: "breathe")
    }
    /// Petals and flakes come down from above the screen, sparks rise and fade.
    private func float(_ p: Drift) {
        let a = place(p.area), up = p.kind == .sparks, petal = p.kind == .petals
        for i in 0..<count(p) {
            let near = roll(0...1), side = p.size.lowerBound + (p.size.upperBound - p.size.lowerBound) * near
            let tint = p.tints[i % p.tints.count], l = dot(petal ? Sprite.petal(tint) : up ? Sprite.glow(tint) : Sprite.flake, side)
            // What's near is faster.
            let seconds = p.time.upperBound - (p.time.upperBound - p.time.lowerBound) * Double(near) * 0.8 - time(0...1), since = time(0...1)
            let wind = petal ? roll(0.12...0.34) * size.width : roll(-0.03...0.05) * size.width, x = a.minX + roll(0...1) * (a.width + abs(wind))
            let sway = roll(0.008...0.03) * size.width, swings: CGFloat = (petal ? 2 : 1.5) * 2 * .pi, phase = roll(0...6.28)
            func at(_ part: Double) -> CGPoint {
                let t = CGFloat(part), y = up ? a.minY + a.height * t : a.maxY + side - (a.height + side * 2) * t
                return CGPoint(x: x - wind * t + sway * sin(t * swings + phase), y: y)
            }
            l.position = at(since); l.opacity = Float(up ? 0.5 : 0.55 + 0.45 * near)
            l.add(forever(keys("position", (0...12).map { NSValue(point: at(Double($0) / 12)) }, smooth: true), seconds, since), forKey: "way")
            if up { l.add(forever(keys("opacity", [0, 0.8, 0.5, 0.8, 0]), seconds, since), forKey: "light") }
            if petal {
                let z = roll(0...6.28), full: CGFloat = i % 2 == 0 ? 6.2832 : -6.2832
                l.transform = CATransform3DRotate(CATransform3DMakeRotation(z, 0, 0, 1), z, 1, 0, 0)
                l.add(forever(keys("transform.rotation.z", [z, z + full]), time(9...16), time(0...1)), forKey: "turn")
                l.add(forever(keys("transform.rotation.x", [CGFloat(0), abs(full)]), time(4...9), time(0...1)), forKey: "tumble")
            }
            front.addSublayer(l)
        }
    }
    /// Lights breathe, and small ones wander about. They stay with the picture.
    private func glow(_ p: Drift) {
        let a = place(p.area), large = p.size.upperBound > 60, k = large ? size.width / 1600 : 1
        for s in p.spots {
            // Two breaths over each other, so no two are alike and none is regular.
            let l = dot(Sprite.halo(s.tint), p.size.upperBound * max(size.width / 1600, size.height / 1000) * (1.2 + 1.2 * s.strong))
            l.position = spot(s.x, s.y); l.opacity = Float(time(0.3...0.9))
            l.add(forever(keys("opacity", [0.3, 0.9, 0.5, 1, 0.2, 0.7, 0.3], smooth: true), time(p.time) * 3, time(0...1), Self.slow), forKey: "light")
            ground.addSublayer(l)
        }
        guard p.spots.isEmpty else { return }
        for i in 0..<count(p) {
            let side = roll(p.size) * k, tint = p.tints[i % p.tints.count], l = dot(large ? Sprite.halo(tint) : Sprite.glow(tint), side)
            let home = CGPoint(x: a.minX + roll(0...1) * a.width, y: a.minY + roll(0...1) * a.height), least = large ? 0.35 : 0.05
            l.position = home; l.opacity = Float(time(least...1))
            l.add(forever(keys("opacity", [least, 1, least], smooth: true), time(p.time), time(0...1), Self.slow), forKey: "light")
            if !large {
                let r = roll(0.02...0.06) * size.width
                var way = (0..<5).map { _ in CGPoint(x: home.x + roll(-r...r), y: home.y + roll(-r...r)) }
                way.append(way[0])
                l.add(forever(keys("position", way.map { NSValue(point: $0) }, smooth: true), time(14...26), time(0...1)), forKey: "way")
            }
            ground.addSublayer(l)
        }
    }
    private func twinkle(_ p: Drift) {
        let a = p.spots.isEmpty ? place(p.area) : place(CGRect(x: 0, y: 0, width: 1, height: 0.4))
        for s in p.spots {
            let l = dot(Sprite.star(s.tint), max(size.width / 1600, size.height / 1000) * (9 + 11 * s.strong * roll(0.5...1)))
            l.position = spot(s.x, s.y); l.opacity = Float(time(0...0.9))
            // Dark most of the time, and then a short sparkle.
            l.add(forever(keys("opacity", [0, 0.15, 1, 0.1, 0, 0], smooth: false), time(p.time), time(0...1), Self.slow), forKey: "light")
            ground.addSublayer(l)
        }
        for i in 0..<(p.spots.isEmpty ? count(p) : 0) {
            // Most of them are small.
            let few = roll(0...1), l = dot(Sprite.star(p.tints[i % p.tints.count]), p.size.lowerBound + (p.size.upperBound - p.size.lowerBound) * few * few * few)
            l.position = CGPoint(x: a.minX + roll(0...1) * a.width, y: a.minY + roll(0...1) * a.height); l.opacity = Float(time(0.1...0.9))
            l.add(forever(keys("opacity", [0.08, 0.9, 0.3, 0.7, 0.08], smooth: true), time(p.time) * 2, time(0...1), Self.slow), forKey: "light")
            ground.addSublayer(l)
        }
        // Now and then one falls. It can only be seen for a moment of a long time.
        let l = CALayer(), long = size.width * 0.09, from = CGPoint(x: a.minX + a.width * 0.72, y: a.minY + a.height * 0.9), to = CGPoint(x: from.x - size.width * 0.3, y: from.y - size.width * 0.13)
        l.bounds = CGRect(x: 0, y: 0, width: long, height: 2); l.contents = Sprite.trail; l.position = from; l.opacity = 0
        l.transform = CATransform3DMakeRotation(atan2(to.y - from.y, to.x - from.x), 0, 0, 1)
        let way = keys("position", [from, from, to, to].map { NSValue(point: $0) }), light = keys("opacity", [0, 0, 0.9, 0, 0])
        way.keyTimes = [0, 0.6, 0.632, 1]; light.keyTimes = [0, 0.6, 0.612, 0.632, 1]
        l.add(forever(way, 34, 0), forKey: "way"); l.add(forever(light, 34, 0), forKey: "light")
        ground.addSublayer(l)
    }
    /// Rain, and snow far away: a few large sheets that move down by exactly one square, over and over.
    private func sheets(_ p: Drift, rain: Bool) {
        let tile: CGFloat = 512, lean: CGFloat = rain ? 0.09 : 0
        let wide = size.width * cos(lean) + size.height * sin(lean) + 40, high = size.height * cos(lean) + size.width * sin(lean) + 40
        let across = Int(((wide + 40) / tile).rounded(.up)), down = Int((high / tile).rounded(.up)) + 1
        // From near to far: how strong, and seconds for one square.
        let near: [(Double, Double)] = rain ? [(0.8, 0.5), (0.62, 0.68), (0.5, 0.9)] : [(0.75, 19), (0.6, 30)]
        for n in near.indices.reversed() {
            let holder = CALayer(), sheet = CALayer(), i = Sprite.sheet(rain: rain, n)
            holder.bounds = CGRect(x: 0, y: 0, width: wide, height: high); holder.position = CGPoint(x: size.width / 2, y: size.height / 2)
            // From the upper right to the lower left, as the wind of the petals.
            holder.transform = CATransform3DMakeRotation(-lean, 0, 0, 1)
            holder.opacity = Float(near[n].0 * (rain ? p.many : 1))
            sheet.anchorPoint = .zero; sheet.bounds = CGRect(x: 0, y: 0, width: CGFloat(across) * tile, height: CGFloat(down) * tile)
            for x in 0..<across { for y in 0..<down {
                let l = CALayer(); l.frame = CGRect(x: CGFloat(x) * tile, y: CGFloat(y) * tile, width: tile, height: tile); l.contents = i; l.edgeAntialiasingMask = []; sheet.addSublayer(l)
            } }
            sheet.add(forever(keys("position.y", [CGFloat(0), -tile]), near[n].1, 0), forKey: "fall")
            if !rain { sheet.add(forever(keys("position.x", [CGFloat(-30), CGFloat(-4), CGFloat(-30)], smooth: true), 9 + 6 * Double(n), 0), forKey: "sway") }
            holder.addSublayer(sheet); front.addSublayer(holder)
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
    func show(_ s: MovingStage) { Alive.now { stage?.root.removeFromSuperlayer(); stage = s; layer?.insertSublayer(s.root, at: 0) }; fit() }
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
        put()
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
    private func moves(_ still: URL) -> MovingWindow.What? {
        if let film { return film.url.map { MovingWindow.What(film: $0, still: still) } }
        return scene.map { MovingWindow.What(scene: $0, still: still) }
    }
    private func shown(_ n: Int) -> Range<Int> { var d = Desk(); d.screen = kept.screen; return d.shown(n) }

    // Choosing

    /// - Parameter done: Says what went wrong, or nil. It isn't called when something else was chosen meanwhile.
    func choose(_ s: MovingScene, done: @escaping (String?) -> Void = { _ in }) {
        guard let p = s.picture else { return done("Couldn't load it") }
        guard busy != s.id || Wallpaper.shared.busy != p.kept else { return }
        round += 1; let mine = round
        withAnimation(.small) { busy = s.id }
        Wallpaper.shared.choose(p) { [weak self] wrong in
            guard let self, self.round == mine else { return }
            withAnimation(.small) { self.busy = nil }
            if wrong == nil { self.use(Choice(on: true, scene: s.id)) }
            done(wrong)
        }
    }
    func choose(_ f: Film, done: @escaping (String?) -> Void = { _ in }) {
        round += 1; withAnimation(.small) { busy = nil }
        guard f.url != nil else { return done("That video isn't there any more") }
        guard Wallpaper.shared.take(f.still) else { return done("macOS didn't take it") }
        use(Choice(on: true, film: f.id)); done(nil)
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
    func turn(_ on: Bool, done: @escaping (String?) -> Void = { _ in }) {
        if !on { off(); done(nil) } else if let film { choose(film, done: done) } else { choose(scene ?? MovingScene.all[0], done: done) }
    }
    func letGo() { if !stills.isEmpty { stills = [:] } }
    func remove(_ f: Film) { if film == f { off() }; change { $0.films.removeAll { $0.id == f.id }; if $0.choice.film == f.id { $0.choice.film = nil } }; stills[f.id] = nil; f.remove() }
    /// When the person has everything deleted.
    func forget() { off(); kept.films.forEach { $0.remove() }; change { $0 = Kept() }; stills = [:] }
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
            DispatchQueue.main.async { self?.build(i, z, mine) }
        }
    }
    private func build(_ i: CGImage?, _ z: CGSize, _ mine: Int) {
        // Without its picture the still wallpaper stays.
        guard !gone, round == mine, let i else { return }
        let s = MovingStage(what.scene, size: z, picture: i)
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
    private func look() {
        let free = probe.occlusionState.contains(.visible)
        if free { seen = true }
        let now = !gone && !held && occlusionState.contains(.visible) && (free || !seen)
        guard now != running else { return }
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
    func makeNSView(context: Context) -> StageView { let v = StageView(); v.show(MovingStage(scene, size: CGSize(width: 480, height: 300), picture: picture)); return v }
    func updateNSView(_ v: StageView, context: Context) {}
}

/// All of them, and the person's own videos. 428 points wide.
struct MovingPicks: View {
    /// Tells the person what happened, and whether that's bad.
    var say: (String, Bool) -> Void
    @ObservedObject var moving = Moving.shared
    @ObservedObject var paper = Wallpaper.shared
    @ObservedObject var keeper = DeskKeeper.shared
    /// The settings have more room.
    var wide = false
    init(wide: Bool = false, say: @escaping (String, Bool) -> Void) { self.say = say; self.wide = wide }

    var body: some View {
        VStack(spacing: 8) {
            films.frame(height: 38)
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: wide ? 3 : 6), spacing: 8) {
                ForEach(MovingScene.all) { s in MovingTile(scene: s, moving: moving, paper: paper) { choose(s) }.frame(height: wide ? 100 : 60) }
            }
            if keeper.screens > 1 { places.frame(height: 32) }
            HStack(spacing: 22) {
                flag("Moving", moving.on) { v in moving.turn(v) { if let w = $0 { say(w, true) } } }
                flag("Rest on battery", moving.saves) { moving.saves = $0 }.help("Low Power Mode always lets it rest")
            }.frame(height: 28)
        }.onAppear { moving.draw() }
    }
    private func choose(_ s: MovingScene) { moving.choose(s) { say($0 ?? words(s.name), $0 != nil) } }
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
    private func flag(_ t: String, _ on: Bool, _ go: @escaping (Bool) -> Void) -> some View {
        HStack(spacing: 6) {
            Text(t).font(Letters.face(12.5)).foregroundStyle(.white.opacity(0.85)).lineLimit(1)
            Spacer(minLength: 0)
            Toggle("", isOn: Binding(get: { on }, set: go)).toggleStyle(Switch()).labelsHidden()
        }.frame(maxWidth: .infinity)
    }
}
extension Moving {
    /// Which button for the screens is lit.
    static func place(_ screen: Int, _ n: Int) -> Int { var d = Desk(); d.screen = screen; return screen == 0 ? n : d.shown(n).lowerBound }
}

private struct MovingTile: View {
    var scene: MovingScene
    @ObservedObject var moving: Moving
    @ObservedObject var paper: Wallpaper
    var go: () -> Void
    @State private var over = false
    @Environment(\.accessibilityReduceMotion) private var calm
    private var small: CGImage? { scene.picture.flatMap { paper.picture($0.kept) } }
    var body: some View {
        let on = moving.on && moving.scene == scene, busy = moving.busy == scene.id && paper.busy == scene.picture?.kept
        Button(action: go) {
            Color.white.opacity(0.06)
                .overlay { if let i = small { Image(decorative: i, scale: 1).resizable().scaledToFill().transition(.opacity) } }
                .overlay { if over, !calm || Glide.always, let i = small { MovingPreview(scene: scene, picture: i).transition(.opacity) } }
                .overlay { if over { LinearGradient(colors: [.clear, .black.opacity(0.6)], startPoint: .center, endPoint: .bottom).transition(.opacity) } }
                .overlay(alignment: .bottomLeading) { if over { Text(scene.name).font(Letters.face(10.5, .semibold)).foregroundStyle(.white).lineLimit(1).minimumScaleFactor(0.8).padding(.horizontal, 7).padding(.vertical, 4).transition(.opacity) } }
                .overlay { if busy { ring.transition(.scale(scale: 0.7).combined(with: .opacity)) } }
                .overlay(alignment: .topTrailing) { if on, let r = moving.resting { Pause(rest: r) } }
                .modifier(Framed(on: on, corner: 12))
        }.buttonStyle(Press()).onHover { h in withAnimation(.small) { over = h } }.accessibilityLabel(scene.name).accessibilityAddTraits(on ? .isSelected : [])
    }
    private var ring: some View {
        ZStack {
            Circle().fill(.black.opacity(0.45)); Circle().stroke(.white.opacity(0.25), lineWidth: 2.5).padding(5)
            Circle().trim(from: 0, to: max(0.04, paper.part)).stroke(.white, style: StrokeStyle(lineWidth: 2.5, lineCap: .round)).rotationEffect(.degrees(-90)).padding(5)
        }.frame(width: 30, height: 30)
    }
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
