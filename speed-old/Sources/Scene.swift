import SwiftUI

/// A value that moves like something with weight. A new target on the way keeps its speed, so nothing ever jumps.
/// The same numbers as SwiftUI's spring(response:dampingFraction:), for things that are drawn frame by frame.
final class Weight {
    private(set) var value: Double, speed = 0.0
    var target: Double, response: Double
    private let damping: Double, fades: Bool
    /// Between 0 and 1, for how much of something shows.
    var part: Double { min(1, max(0, value)) }

    init(_ value: Double, _ response: Double = 0.45, _ damping: Double = 0.86, fades: Bool = false) {
        (self.value, target, self.response, self.damping, self.fades) = (value, value, response, damping, fades)
    }
    func snap(_ v: Double) { (value, target, speed) = (v, v, 0) }
    func kick(_ s: Double) { speed += s }
    func step(_ dt: Double, still: Bool) {
        if abs(target - value) < 0.0005, abs(speed) < 0.005 || still && !fades { snap(target); return }
        let w = 2 * .pi / response
        var left = min(dt, 0.1)
        while left > 0 {
            let h = min(left, 1 / 240)
            speed += (w * w * (target - value) - 2 * damping * w * speed) * h
            value += speed * h
            left -= 1 / 240
        }
    }
}

/// The picture that fills the window, behind the words and buttons. A landscape lies in the night while the Mac is
/// locked, and the sun comes up over it when a face opens it. The small face that watches at the lock screen sits in
/// it too. When the camera starts, that face opens up until the whole window is a mirror. A row of fine marks curves
/// under the chin: they lengthen where the head points, and stay lit where it has been. When it worked, the mirror
/// closes again to a small portrait. Windows draws the same with the same numbers.
final class Landscape: ObservableObject {
    /// Plain is only the landscape. Demo is a lock screen that a face opens, over and over. Key is the portrait beside the password.
    enum Mode { case plain, small, demo, waiting, camera, done, key }

    static let size = CGSize(width: 460, height: 712)
    private static let night = Color(red: 8 / 255, green: 9 / 255, blue: 12 / 255), red = Color(red: 1, green: 105 / 255, blue: 97 / 255)
    private static func load(_ n: String) -> Image? {
        guard let u = Bundle.main.url(forResource: n, withExtension: "jpg"), let i = NSImage(contentsOf: u)?.cgImage(forProposedRect: nil, context: nil, hints: nil) else { return nil }
        // Unpacked once, not again for every frame.
        let c = CGContext(data: nil, width: i.width, height: i.height, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue)
        c?.draw(i, in: CGRect(x: 0, y: 0, width: i.width, height: i.height))
        return Image(decorative: c?.makeImage() ?? i, scale: 1)
    }
    static let dusk = load("night"), dawn = load("dawn")
    private static let picture = CGSize(width: 980, height: 1480)
    /// Where the face is held in the mirror, how far the marks are from it, and how far they reach to each side.
    private static let faceAt = 262.0, reach = 226.0, spread = 0.98, marks = 57

    var photo: CGImage?
    /// Where the face is in that picture, in shares of it. The mirror follows it, so nobody has to sit just right.
    var seen: CGRect?
    /// How far to each side has been learned, how much of the first look, and where the head points: negative is the left of the screen.
    var left = 0.0, right = 0.0, centre = 0.0, turn = 0.0
    var checking = false
    /// 0 is night, 1 is day.
    var sun = 0.0
    /// A screen with few words can stay light.
    var bright = false
    var open = 1.0, smile = 0.5
    var eyes = CGVector.zero { didSet { if eyes != oldValue { wake() } } }
    /// Where the words begin. It gets darker there, so that they can be read.
    var floor = 520.0 { didSet { if floor != oldValue { wake() } } }
    /// On a page that scrolls, the face sticks to the words.
    var follows = false
    var still = false

    private(set) var mode = Mode.demo
    /// Everything has settled, so it's drawn less often, or not at all if there's no face that blinks.
    @Published private(set) var rest = false
    private var movedAt = 0.0
    private func wake() { movedAt = Self.now; if rest { rest = false } }
    private var last = 0.0, changedAt = 0.0, doneAt = -10.0, demoAt = 0.0, redUntil = -10.0, ran = 0.0, begun = false
    // The door: the shape that is the small face, the mirror and the portrait in turn.
    private let x = Weight(230, 0.55, 0.9), y = Weight(74, 0.55, 0.9), w = Weight(54, 0.55, 0.9), h = Weight(54, 0.55, 0.9), round = Weight(1, 0.5, 1, fades: true)
    private let appear = Weight(0, 0.8, 1, fades: true), light = Weight(0, 1.7, 1, fades: true), shade = Weight(0.4, 0.6, 1, fades: true), ground = Weight(520, 0.6, 1)
    private let filled = Weight(0, 0.4, 1, fades: true), face = Weight(1, 0.3, 1, fades: true), dial = Weight(0, 0.4, 1, fades: true), check = Weight(0, 0.3, 1, fades: true), clock = Weight(0, 0.5, 1, fades: true)
    private let gone = Weight(0, 0.3, 1, fades: true), come = Weight(0, 0.3, 1, fades: true), points = Weight(0, 0.28, 0.8), middle = Weight(0, 0.4, 1, fades: true)
    private let panX = Weight(0.5, 0.9, 1), panY = Weight(0.5, 0.9, 1), zoom = Weight(1, 1.1, 1)
    private let awake = Weight(1, 0.28, 0.8), mouth = Weight(0.5, 0.45, 0.65), lookX = Weight(0, 0.4, 0.85), lookY = Weight(0, 0.4, 0.85), driftX = Weight(0, 0.9, 1), driftY = Weight(0, 0.9, 1)
    private let wrong = Weight(0, 0.3, 1, fades: true), shaking = Weight(0, 0.15, 0.2), hop = Weight(1, 0.4, 0.5)

    static var now: Double { ProcessInfo.processInfo.systemUptime }

    func show(_ m: Mode, sun: Double, bright: Bool = false) {
        wake()
        changedAt = Self.now
        (self.sun, self.bright) = (sun, bright)
        if m != mode {
            if m == .done { doneAt = changedAt }
            if m == .demo { demoAt = changedAt }
        } else if !begun { demoAt = changedAt }
        mode = m
    }
    func shake() { wake(); changedAt = Self.now; redUntil = changedAt + 1.1; if !still { shaking.kick(420) } }
    func jump() { wake(); changedAt = Self.now; if !still { hop.kick(2.4) } }
    /// The last picture stays, so that the portrait can fade.
    func forget() { (left, right, centre, turn, checking, seen) = (0, 0, 0, 0, false, nil) }
    /// Only for the pictures from the build machine.
    func skip(_ s: Double) { demoAt -= s }

    // MARK: Moving

    // One round of the demo: it sees you, checks, opens, stays open for a while, and gets dark again.
    private static let turnTime = 8.2, seesAt = 1.5, checksAt = 2.1, yesAt = 3.0, shutAt = 7.0
    private func demoTime(_ now: Double) -> Double { max(0, now - demoAt).truncatingRemainder(dividingBy: Self.turnTime) }
    static func between(_ t: Double, _ a: Double, _ b: Double) -> Double { let x = min(1, max(0, (t - a) / (b - a))); return x * x * (3 - 2 * x) }
    private static func mix(_ a: Double, _ b: Double, _ t: Double) -> Double { a + (b - a) * t }
    /// How closed the eyes are. Blinks come unevenly, and sometimes twice.
    private static func blink(_ t: Double) -> Double {
        let t = t.truncatingRemainder(dividingBy: 11.3)
        return [1.6, 5.2, 5.48, 9.1].map { max(0, 1 - abs(t - $0) / 0.09) }.max()!
    }
    /// Where calm eyes look: a glance to one side, a stop, the other side, then straight ahead for a while.
    private static func glance(_ t: Double) -> Double {
        switch t.truncatingRemainder(dividingBy: 7.4) { case ..<1.1: return 0; case ..<2: return -0.85; case ..<2.5: return -0.3; case ..<3.6: return 0.85; default: return 0 }
    }

    private func advance(_ now: Double, _ all: CGSize) {
        let dt = begun ? min(now - last, 0.1) : 0, since = now - doneAt, demo = demoTime(now), W = Double(all.width), H = Double(all.height)
        (last, begun) = (now, true)
        if !rest, mode == .plain || mode == .small || mode == .key, now - movedAt > 4 {
            DispatchQueue.main.async { if Self.now - self.movedAt > 4 { self.rest = true } }
        }
        func to(_ s: Weight, _ v: Double) { s.target = v; s.step(dt, still: still) }

        let live = mode == .camera && photo != nil, done = mode == .done, isRed = !done && now < redUntil, key = mode == .key && photo != nil
        let opened = mode == .demo && demo > Self.yesAt + 0.35 && demo < Self.shutAt
        let whole = (W / 2, H / 2, W + 2, H + 2, 0.0)
        let door: (Double, Double, Double, Double, Double)
        switch mode {
        case .camera where live: door = whole
        case .demo, .waiting, .camera: door = (230, 74, 54, 54, 1)
        case .done: door = since < 0.22 ? whole : (230, Self.faceAt, 188, 188, 1)
        case .key where key: door = (74, floor - 66, 76, 76, 1)
        case .plain, .small, .key: door = (63, floor - 52, 54, 54, 1)
        }
        to(x, door.0); to(y, door.1); to(w, door.2); to(h, door.3); to(round, door.4)
        let high = mode == .small || mode == .key
        to(ground, high ? floor - 66 : floor)
        if follows, now - changedAt > 0.9 { y.snap(door.1); ground.snap(high ? floor - 66 : floor) }
        appear.target = 1
        for s in [appear, shaking, hop] { s.step(dt, still: still) }
        // It gets light a little faster than it gets dark.
        light.response = opened || sun > light.value ? 1.5 : 2.2
        to(light, mode == .demo ? opened ? 1 : 0 : sun)
        to(shade, (mode == .small || mode == .plain) && !bright || mode == .key ? 1 : 0)
        to(clock, mode == .demo && !(demo > Self.yesAt + 0.25 && demo < Self.shutAt + 0.5) ? 1 : 0)
        to(filled, live || done || key ? 1 : 0)
        to(face, live || done || key || mode == .plain ? 0 : 1)
        to(dial, live || done && since < 0.12 ? 1 : 0)
        to(check, live && checking && !isRed || mode == .waiting || mode == .demo && demo > Self.checksAt && demo < Self.yesAt ? 1 : 0)
        if !still { ran += dt / 0.9 }
        to(gone, done ? 1 : live && !checking ? left : 0)
        to(come, done ? 1 : live && !checking ? right : 0)
        to(middle, live && !checking ? centre : 0)
        to(points, live ? min(1, max(-1, turn)) : 0)
        to(wrong, isRed ? 1 : 0)
        to(awake, mode == .demo && (demo < Self.seesAt || demo > Self.shutAt) ? 0 : open)
        to(mouth, isRed ? -0.6 : mode == .demo && demo > Self.yesAt ? 1 : smile)
        let calm = mode == .demo || mode == .waiting
        to(lookX, calm || eyes == .zero ? still ? 0 : 0.5 * Self.glance(now) : eyes.dx); to(lookY, calm ? 0 : eyes.dy)
        to(driftX, eyes.dx); to(driftY, eyes.dy)

        if let photo, live || done && since < 0.2 {
            // Holds the face in the middle, at about the same size, whether someone sits near or far.
            let cover = max(W / Double(photo.width), H / Double(photo.height))
            if let f = seen, f.width > 0 {
                zoom.target = min(1.7, max(1, 164 / (Double(f.width) * Double(photo.width) * cover)))
                (panX.target, panY.target) = (Double(f.midX), Double(f.midY))
            }
            for s in [zoom, panX, panY] { if filled.value < 0.05 { s.snap(s.target) } else { s.step(dt, still: still) } }
        }
    }

    // MARK: Drawing

    func draw(_ g: inout GraphicsContext, _ all: CGSize) {
        let now = Self.now, area = CGRect(origin: .zero, size: all)
        advance(now, all)
        g.fill(Path(area), with: .color(Self.night))
        g.opacity = appear.part

        let w = max(8, self.w.value * hop.value), h = max(8, self.h.value * hop.value)
        let door = CGRect(x: self.x.value + shaking.value - w / 2, y: self.y.value - h / 2, width: w, height: h)
        if !(filled.part * (1 - round.part) > 0.995 && door.contains(area)) { landscape(g, area); time(g) }

        let shape = Path(roundedRect: door, cornerRadius: min(w, h) / 2 * round.part, style: .circular), shows = max(face.part, filled.part)
        if shows > 0.01 {
            g.drawLayer { l in
                l.opacity = shows
                if round.part > 0.01 { l.addFilter(.shadow(color: .black.opacity(0.43 * round.part), radius: 13, x: 0, y: 8)) }
                l.fill(shape, with: .color(.black))
            }
        }
        if let photo, filled.part > 0.01 { g.drawLayer { l in l.clip(to: shape); l.opacity = filled.part; mirror(l, photo, door, all) } }
        if face.part > 0.01 { watcher(g, door, now) }
        if dial.part > 0.01 { scale(g, all) }
        if mode == .done { portrait(g, door, now - doneAt) }
        if wrong.part > 0.01, round.part > 0.5, shows > 0.01 { ring(g, CGPoint(x: door.midX, y: door.midY), w / 2 - 4, Self.red, wrong.part, 2) }
    }

    private func ring(_ g: GraphicsContext, _ c: CGPoint, _ r: Double, _ colour: Color, _ alpha: Double, _ width: Double) {
        g.stroke(Path(ellipseIn: CGRect(x: c.x - r, y: c.y - r, width: 2 * r, height: 2 * r)), with: .color(colour.opacity(alpha)), lineWidth: width)
    }
    private func disc(_ g: GraphicsContext, _ c: CGPoint, _ r: Double, _ colour: Color) { g.fill(Path(ellipseIn: CGRect(x: c.x - r, y: c.y - r, width: 2 * r, height: 2 * r)), with: .color(colour)) }
    private func pen(_ g: GraphicsContext, _ a: CGPoint, _ b: CGPoint, _ colour: Color, _ width: Double) {
        g.stroke(Path { $0.move(to: a); $0.addLine(to: b) }, with: .color(colour), style: StrokeStyle(lineWidth: width, lineCap: .round))
    }

    /// The same dunes by night and at sunrise. The light comes in from the left and runs over them.
    private func landscape(_ g: GraphicsContext, _ all: CGRect) {
        // A little larger than the window, so that it can shift with the pointer.
        let wide = max(all.width * 1.05, all.height * 1.03 * Self.picture.width / Self.picture.height), high = wide * Self.picture.height / Self.picture.width
        let to = CGRect(x: (all.width - wide) / 2 - driftX.value * 7, y: -driftY.value * 5 - 5, width: wide, height: high), sun = light.part
        if let i = Self.dusk { g.draw(i, in: to) }
        if sun > 0.004, let i = Self.dawn {
            g.drawLayer { l in
                if sun > 0.995 || still { l.opacity = sun } else {
                    let stops = [0, 0.25, 0.5, 0.75, 1].map { Gradient.Stop(color: .white.opacity(Self.between(sun * 1.9 - $0, 0, 0.9)), location: $0) }
                    l.clipToLayer { $0.fill(Path(all), with: .linearGradient(Gradient(stops: stops), startPoint: .zero, endPoint: CGPoint(x: all.width, y: 0))) }
                }
                l.draw(i, in: to)
            }
        }
        // Dark behind the words, and a little everywhere on the screens that are mostly lists.
        let floor = ground.value, deep = 0.1 * sun
        g.fill(Path(all), with: .color(Self.night.opacity(0.14 * shade.part)))
        func at(_ y: Double, _ a: Double) -> Gradient.Stop { .init(color: Self.night.opacity(a), location: min(1, max(0, y / all.height))) }
        g.fill(Path(all), with: .linearGradient(Gradient(stops: [at(floor - 130, 0), at(floor - 20, 0.42 + deep), at(floor + 60, 0.7 + deep), at(all.height, 0.9)]), startPoint: .zero, endPoint: CGPoint(x: 0, y: all.height)))
    }

    private func time(_ g: GraphicsContext) {
        let show = clock.part
        if show < 0.01 { return }
        let now = Date(), up = -34 * (1 - show), x = 230 - driftX.value * 3
        g.draw(Text(Self.hours.string(from: now)).font(.system(size: 92, weight: .semibold)).foregroundColor(.white.opacity(0.96 * show)), at: CGPoint(x: x, y: 172 + up))
        g.draw(Text(Self.day.string(from: now)).font(.system(size: 17, weight: .medium)).foregroundColor(.white.opacity(0.82 * show)), at: CGPoint(x: x, y: 236 + up))
    }
    /// Without AM and PM, like the clock of the lock screen.
    private static let hours: DateFormatter = {
        let d = DateFormatter(); d.dateFormat = (DateFormatter.dateFormat(fromTemplate: "j", options: 0, locale: .current) ?? "H").contains("a") ? "h:mm" : "H:mm"; return d
    }()
    private static let day: DateFormatter = { let d = DateFormatter(); d.locale = Locale(identifier: "en_US"); d.dateFormat = "EEEE, MMMM d"; return d }()

    private func mirror(_ g: GraphicsContext, _ pic: CGImage, _ door: CGRect, _ all: CGSize) {
        // The picture stays where it is while the door closes over it, and the small portrait keeps just the face.
        let small = round.part, wide = Double(pic.width), high = Double(pic.height), W = Double(all.width), H = Double(all.height)
        let cover: Double = max(W / wide, H / high) * zoom.value
        let scale: Double = Self.mix(cover, cover * Double(door.width) / 330, small)
        let ax: Double = Self.mix(W / 2, Double(door.midX), small), ay: Double = Self.mix(Self.faceAt, Double(door.midY), small)
        let w: Double = wide * scale, h: Double = high * scale
        // Never past the edge of the picture.
        let x0 = Double(door.minX), x1 = Double(door.maxX), y0 = Double(door.minY), y1 = Double(door.maxY)
        let x: Double = min(max(ax - panX.value * w, min(x1 - w, x0)), x0), y: Double = min(max(ay - panY.value * h, min(y1 - h, y0)), y0)
        g.draw(Image(decorative: pic, scale: 1), in: CGRect(x: x, y: y, width: w, height: h))
        let dark = 1 - small
        if dark < 0.01 { return }
        // Light on the face, less of it on the room, and a dark floor for the words.
        g.fill(Path(door), with: .radialGradient(Gradient(stops: [.init(color: Self.night.opacity(0), location: 0.42), .init(color: Self.night.opacity(0.46 * dark), location: 0.74), .init(color: Self.night.opacity(0.66 * dark), location: 1)]),
                                                 center: CGPoint(x: door.midX, y: Self.faceAt), startRadius: 0, endRadius: 300))
        g.fill(Path(door), with: .linearGradient(Gradient(stops: [.init(color: Self.night.opacity(0), location: 0.6), .init(color: Self.night.opacity(0.8 * dark), location: 0.78), .init(color: Self.night.opacity(0.95 * dark), location: 1)]),
                                                 startPoint: CGPoint(x: 0, y: door.minY), endPoint: CGPoint(x: 0, y: door.maxY)))
    }

    /// The row of marks. It bends round the chin like a scale round a dial, and answers to every movement.
    private func scale(_ g: GraphicsContext, _ all: CGSize) {
        let show = dial.part, red = wrong.part, checks = check.part * (1 - red), far = Self.reach * (still ? 1 : Self.mix(0.9, 1, show))
        let left = max(gone.part, 0.13 * middle.part), right = max(come.part, 0.13 * middle.part), cx: Double = Double(all.width) / 2 + shaking.value, cy: Double = Self.faceAt
        // While it checks, one light swings from end to end.
        let swing = sin(ran * .pi)
        for i in 0..<Self.marks {
            let s = 2 * Double(i) / Double(Self.marks - 1) - 1, a = s * Self.spread, learned = s < 0 ? left : right
            let lit = learned < 0.002 ? 0 : Self.between(learned - abs(s), -0.035, 0.02)
            let dn: Double = (s - points.value) / 0.1, dr: Double = (s - swing) / 0.16
            let near: Double = exp(-dn * dn) * (1 - checks) * (1 - gone.part * come.part), run: Double = still ? 0.5 * checks : checks * exp(-dr * dr)
            let most: Double = max(near, run), strong: Double = max(lit, most), edge: Double = 1 - 0.65 * pow(abs(s), 6)
            let end: Double = far + 8 + 6 * lit + 13 * most, alpha: Double = max(Self.mix(0.34, 1, strong), red) * edge * show, width: Double = Self.mix(2, 2.8, strong)
            let sa: Double = sin(a), ca: Double = cos(a), from = CGPoint(x: cx + sa * far, y: cy + ca * far), to = CGPoint(x: cx + sa * end, y: cy + ca * end)
            pen(g, from, to, .white.opacity(alpha * (1 - red)), width)
            if red > 0.01 { pen(g, from, to, Self.red.opacity(alpha * red), width) }
        }
    }

    /// The face that watches at the lock screen: asleep, awake, checking, and the tick.
    private func watcher(_ g: GraphicsContext, _ door: CGRect, _ now: Double) {
        let show = face.part, half = Double(door.width) / 2, k: Double = min(2 * half, 90) / 54, demo = demoTime(now), cx = Double(door.midX), cy = Double(door.midY), c = CGPoint(x: cx, y: cy), r: Double = half - 5 * k
        let yes = mode == .demo ? Self.between(demo, Self.yesAt, Self.yesAt + 0.28) * (1 - Self.between(demo, Self.shutAt - 0.4, Self.shutAt)) : 0
        ring(g, c, half, .white, 0.16 * show, 1)
        if check.part > 0.01 {
            ring(g, c, r, .white, 0.18 * show * check.part, 1.8 * k)
            if !still { for i in 0..<22 {
                let a: Double = 2 * Double.pi * (ran - 0.32 * (1 - Double(i) / 22)), b: Double = a + 2 * Double.pi * 0.32 / 21, alpha: Double = show * check.part * pow(Double(i + 1) / 22, 1.6)
                pen(g, CGPoint(x: cx + r * sin(a), y: cy - r * cos(a)), CGPoint(x: cx + r * sin(b), y: cy - r * cos(b)), .white.opacity(alpha), 2.2 * k)
            } }
        }
        if yes > 0.01 { disc(g, c, (r + 2 * k) * Self.mix(0.6, 1, yes), .white.opacity(show * yes)) }
        let seen = show * (1 - min(1, yes * 2))
        if seen > 0.01 {
            let shut: Double = awake.value > 0.5 && !still ? Self.blink(now) : 0, open: Double = min(1.1, max(0, awake.value)) * (1 - 0.94 * shut)
            let ex: Double = cx + lookX.value * 5 * k, ey: Double = cy - 4.5 * k + lookY.value * 3 * k
            for (ink, much) in [(Color.white, 1 - wrong.part), (Self.red, wrong.part)] where much > 0.01 {
                for s in [-1.0, 1] {
                    let x: Double = ex + s * 7.5 * k, high: Double = 4.6 * open * k
                    if open < 0.15 { pen(g, CGPoint(x: x - 2.6 * k, y: ey + k), CGPoint(x: x + 2.6 * k, y: ey + k), ink.opacity(0.6 * seen * much), 2.4 * k) }
                    else { pen(g, CGPoint(x: x, y: ey - high), CGPoint(x: x, y: ey + high), ink.opacity(0.95 * seen * much), 4.4 * k) }
                }
                let bend: Double = 6 * mouth.value * k, mx: Double = cx + lookX.value * 3.5 * k, my: Double = cy + 9.5 * k + lookY.value * 2 * k, wide: Double = 5.5 * k, side: Double = my - bend * 0.35
                g.stroke(Path { $0.move(to: CGPoint(x: mx - wide, y: side)); $0.addQuadCurve(to: CGPoint(x: mx + wide, y: side), control: CGPoint(x: mx, y: my + bend)) },
                         with: .color(ink.opacity(Self.mix(0.5, 0.8, awake.part) * seen * much)), style: StrokeStyle(lineWidth: 2.5 * k, lineCap: .round))
            }
        }
        if yes > 0.02 { tick(g, c, 0.36 * k, still ? yes : Self.between(demo, Self.yesAt + 0.16, Self.yesAt + 0.42), .black.opacity(show * yes)) }
    }

    /// It worked: a ring closes round the portrait, and the tick lands on its edge.
    private func portrait(_ g: GraphicsContext, _ door: CGRect, _ since: Double) {
        let close = still ? 1 : Self.between(since, 0.42, 0.95), r = door.width / 2 + 9, c = CGPoint(x: door.midX, y: door.midY)
        if close > 0 {
            ring(g, c, r, .white, 0.22 * close, 3)
            g.stroke(Path { $0.addArc(center: c, radius: r, startAngle: .radians(.pi / 2 - close * .pi), endAngle: .radians(.pi / 2 + close * .pi), clockwise: false) }, with: .color(.white), style: StrokeStyle(lineWidth: 3, lineCap: .round))
        }
        let land = still ? 1 : Self.between(since, 0.8, 1.05), over = 1 + (still ? 0 : 0.16 * sin(.pi * Self.between(since, 0.88, 1.25)))
        if land < 0.01 { return }
        let at = CGPoint(x: c.x + r * 0.707, y: c.y + r * 0.707)
        disc(g, at, 27 * land * over, Self.night.opacity(land)); disc(g, at, 22 * land * over, .white.opacity(land))
        tick(g, at, 0.38, still ? 1 : Self.between(since, 0.98, 1.25), .black)
    }

    private func tick(_ g: GraphicsContext, _ c: CGPoint, _ unit: Double, _ t: Double, _ colour: Color) {
        if t <= 0 { return }
        func at(_ x: Double, _ y: Double) -> CGPoint { CGPoint(x: Double(c.x) + x * unit, y: Double(c.y) + y * unit) }
        let p = Path { $0.addLines([at(-26, 2), at(-8, 20), at(28, -19)]) }
        g.stroke(p.trimmedPath(from: 0, to: t), with: .color(colour), style: StrokeStyle(lineWidth: 9.5 * unit, lineCap: .round, lineJoin: .round))
    }
}

/// Draws the scene again and again while it can be seen moving.
struct LandscapeView: View {
    @ObservedObject var scene: Landscape
    var live: Bool
    @State private var resting = false
    @Environment(\.accessibilityReduceMotion) private var reduced

    var body: some View {
        TimelineView(.animation(minimumInterval: scene.rest && !live ? 1 / 30 : 1 / 60, paused: (resting || scene.rest && scene.mode == .plain) && !live)) { t in
            Canvas(opaque: true, rendersAsynchronously: false) { g, size in
                _ = t.date
                scene.still = reduced && !Glide.always
                scene.draw(&g, size)
            }
        }
        .accessibilityHidden(true)
        // In the background it saves power, once everything has settled.
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in resting = false }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didResignActiveNotification)) { _ in
            DispatchQueue.main.asyncAfter(deadline: .now() + 3) { if !NSApp.isActive { resting = true } }
        }
    }
}

/// Says where the words begin, so the scene can go dark behind them.
struct Floor: PreferenceKey {
    static let defaultValue: CGFloat = 0
    static func reduce(value: inout CGFloat, nextValue: () -> CGFloat) { let n = nextValue(); if n != 0 { value = n } }
}
extension View {
    func floor() -> some View { background { GeometryReader { Color.clear.preference(key: Floor.self, value: $0.frame(in: .named("window")).minY) } } }
    /// Rises into place out of a slight blur, one after the other.
    func arrives(_ n: Int) -> some View { modifier(Arrival(delay: 0.13 + 0.035 * Double(n))) }
}

struct Arrival: ViewModifier {
    var delay: Double
    @State private var here = false
    @Environment(\.accessibilityReduceMotion) private var reduced
    func body(content: Content) -> some View {
        content.opacity(here ? 1 : 0).offset(y: here || reduced ? 0 : 14).blur(radius: here || reduced ? 0 : 5)
            .onAppear { withAnimation(.spring(response: 0.45, dampingFraction: 0.86).delay(delay)) { here = true } }
    }
}
