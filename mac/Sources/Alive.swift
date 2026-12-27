import SwiftUI
import QuartzCore

// Small things that keep moving for as long as something goes on: the bars of the music, a title that is too long,
// a light that breathes. Drawn by SwiftUI, each step would have the whole notch laid out anew, all day long.
// Here macOS' own window server moves them, and the app rests meanwhile.

enum Alive {
    /// Only for pictures that SwiftUI draws without a window. Nothing of this shows up in those.
    static var flat = false
    static let slow = CAFrameRateRange(minimum: 15, maximum: 30, preferred: 24)
    /// A change of the layers itself, without the quarter of a second that they'd take on their own.
    static func now(_ change: () -> Void) { CATransaction.begin(); CATransaction.setDisableActions(true); change(); CATransaction.commit() }
}

/// SwiftUI's drawing in a view of its own, so that it can be moved without being drawn again.
private final class Held: NSHostingView<AnyView> {
    required init(rootView: AnyView) { super.init(rootView: rootView); sizingOptions = [] }
    @available(*, unavailable) required init?(coder: NSCoder) { nil }
    override var safeAreaInsets: NSEdgeInsets { NSEdgeInsets() }
    override func hitTest(_ p: NSPoint) -> NSView? { nil }
}

/// The four bars. With the real sound they're asked for 24 times a second, otherwise they sway on their own.
struct LiveBars: NSViewRepresentable {
    var tint: Color, real: Bool, still: Bool, calm: Bool

    func makeNSView(context: Context) -> Four { Four() }
    func updateNSView(_ v: Four, context: Context) {
        let c = tint.resolve(in: context.environment).cgColor
        v.show(c, still ? .still : calm ? .calm : real ? .real : .sway)
    }
    func sizeThatFits(_ p: ProposedViewSize, nsView: Four, context: Context) -> CGSize? { CGSize(width: 18, height: 14) }

    final class Four: NSView {
        enum Way { case still, calm, real, sway }
        private let bars = (0..<4).map { _ in CALayer() }
        private var way: Way?, clock: Timer?
        static let span = 24.0
        init() {
            super.init(frame: CGRect(x: 0, y: 0, width: 18, height: 14))
            wantsLayer = true
            Alive.now { for b in bars { b.cornerRadius = 1.3; b.bounds = CGRect(x: 0, y: 0, width: 2.6, height: 3.5); layer?.addSublayer(b) } }
        }
        @available(*, unavailable) required init?(coder: NSCoder) { nil }
        deinit { clock?.invalidate() }
        override func hitTest(_ p: NSPoint) -> NSView? { nil }
        override func layout() {
            super.layout()
            Alive.now { for (i, b) in bars.enumerated() { b.position = CGPoint(x: bounds.midX - 7.2 + CGFloat(i) * 4.8, y: bounds.midY) } }
        }
        override func viewDidMoveToWindow() { super.viewDidMoveToWindow(); begin() }

        func show(_ c: CGColor, _ w: Way) {
            if bars[0].backgroundColor != c { if way == nil { Alive.now { bars.forEach { $0.backgroundColor = c } } } else { bars.forEach { $0.backgroundColor = c } } }
            if w == way { return }
            way = w; begin()
        }
        private static func tall(_ v: Double) -> CGFloat { 3.5 + 10 * max(0, min(1, v)) }
        private func begin() {
            clock?.invalidate(); clock = nil
            guard let way, window != nil else { return }
            switch way {
            case .still, .calm:
                // From where they are now, not in one jump.
                for (i, b) in bars.enumerated() {
                    let from = b.presentation()?.bounds.height ?? b.bounds.height, to = way == .still ? 3.5 : Self.tall(Self.sway(i, 1))
                    Alive.now { b.removeAllAnimations(); b.bounds.size.height = to }
                    let a = CABasicAnimation(keyPath: "bounds.size.height"); a.fromValue = from; a.toValue = to; a.duration = 0.25
                    a.timingFunction = CAMediaTimingFunction(name: .easeOut); b.add(a, forKey: "tall")
                }
            case .real:
                bars.forEach { $0.removeAnimation(forKey: "tall") }
                let t = Timer(timeInterval: 1 / 24, repeats: true) { [weak self] _ in
                    guard let self else { return }
                    Alive.now { for (i, b) in self.bars.enumerated() { b.bounds.size.height = Self.tall(Beat.shared[i]) } }
                }
                t.tolerance = 0.01; RunLoop.main.add(t, forMode: .common); clock = t
            case .sway:
                for (i, b) in bars.enumerated() {
                    let a = CAKeyframeAnimation(keyPath: "bounds.size.height")
                    a.values = Self.path[i]; a.duration = Self.span; a.repeatCount = .infinity; a.calculationMode = .linear
                    a.beginTime = b.convertTime(CACurrentMediaTime(), from: nil) - CACurrentMediaTime().truncatingRemainder(dividingBy: Self.span)
                    a.isRemovedOnCompletion = false; a.preferredFrameRateRange = Alive.slow
                    b.add(a, forKey: "tall")
                }
            }
        }
        /// Once around, in steps of a sixteenth of a second. Each wave fits a whole number of times, so the end meets the start.
        static let path: [[CGFloat]] = (0..<4).map { i in (0...Int(span * 16)).map { tall(sway(i, Double($0) / 16)) } }
        static func sway(_ n: Int, _ now: Double) -> Double {
            let i = Double(n), once = 2 * Double.pi / span
            func fit(_ w: Double) -> Double { (w / once).rounded() * once }
            return 0.5 + 0.28 * sin(now * fit(5.1 + i * 1.3) + i * 1.7) + 0.22 * sin(now * fit(8.3 - i) + i)
        }
    }
}

/// Something that gets a little darker and lighter again, over and over.
struct Breathing<C: View>: View {
    var low: Double, once: Double, size: CGSize
    @ViewBuilder var content: C
    var body: some View {
        if Alive.flat { content } else { Air(low: low, once: once, size: size, content: content).frame(width: size.width, height: size.height) }
    }
    private struct Air: NSViewRepresentable {
        var low: Double, once: Double, size: CGSize, content: C
        func makeNSView(context: Context) -> Lung { Lung(low, once) }
        func updateNSView(_ v: Lung, context: Context) { v.inner.rootView = AnyView(content.frame(width: size.width, height: size.height).environment(\.self, context.environment)) }
        func sizeThatFits(_ p: ProposedViewSize, nsView: Lung, context: Context) -> CGSize? { size }
    }
}

private final class Lung: NSView {
    let inner = Held(rootView: AnyView(EmptyView())), low: Double, once: Double
    init(_ low: Double, _ once: Double) {
        self.low = low; self.once = once
        super.init(frame: .zero)
        wantsLayer = true; addSubview(inner)
    }
    @available(*, unavailable) required init?(coder: NSCoder) { nil }
    override func hitTest(_ p: NSPoint) -> NSView? { nil }
    override func layout() { super.layout(); inner.frame = bounds }
    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        guard window != nil, let l = inner.layer else { return }
        let a = CABasicAnimation(keyPath: "opacity")
        a.fromValue = 1; a.toValue = low; a.duration = once; a.autoreverses = true; a.repeatCount = .infinity
        a.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut); a.isRemovedOnCompletion = false; a.preferredFrameRateRange = Alive.slow
        l.add(a, forKey: "breath")
    }
}

/// A title that glides through, twice in a row, with soft ends.
struct Gliding<W: View>: NSViewRepresentable {
    var words: W, wide: CGFloat, room: CGFloat, tall: CGFloat, back: Bool, since: Date
    func makeNSView(context: Context) -> Rail { Rail() }
    func updateNSView(_ v: Rail, context: Context) {
        let gap = Glide.gap
        v.inner.rootView = AnyView(HStack(spacing: 0) { words.fixedSize().frame(width: wide, alignment: .leading); Color.clear.frame(width: gap, height: 1); words.fixedSize().frame(width: wide, alignment: .leading) }
            .frame(width: 2 * wide + gap, height: tall, alignment: .leading).environment(\.self, context.environment))
        v.run(wide, room, tall, back, since)
    }
    func sizeThatFits(_ p: ProposedViewSize, nsView: Rail, context: Context) -> CGSize? { CGSize(width: room, height: tall) }
}

final class Rail: NSView {
    fileprivate let inner = Held(rootView: AnyView(EmptyView()))
    private let soft = CAGradientLayer()
    private var ran = "", start = 0.0
    private var set: (() -> Void)?
    init() {
        super.init(frame: .zero)
        wantsLayer = true; layer?.masksToBounds = true; addSubview(inner)
        soft.startPoint = CGPoint(x: 0, y: 0.5); soft.endPoint = CGPoint(x: 1, y: 0.5)
        layer?.mask = soft
    }
    @available(*, unavailable) required init?(coder: NSCoder) { nil }
    override func hitTest(_ p: NSPoint) -> NSView? { nil }
    override func viewDidMoveToWindow() { super.viewDidMoveToWindow(); if window != nil { set?() } }

    func run(_ wide: CGFloat, _ room: CGFloat, _ tall: CGFloat, _ back: Bool, _ since: Date) {
        let k = "\(wide) \(room) \(tall) \(back) \(since.timeIntervalSinceReferenceDate)"
        if k == ran { return }
        ran = k
        start = CACurrentMediaTime() + since.timeIntervalSinceNow
        set = { [weak self] in self?.go(wide, room, tall, back) }
        if window != nil { set?() }
    }
    private func go(_ wide: CGFloat, _ room: CGFloat, _ tall: CGFloat, _ back: Bool) {
        guard let l = inner.layer else { return }
        let way = Double(wide) + Glide.gap, takes = Glide.takes(way), all = Glide.rest + takes
        // Where each of the two texts begins: the second one comes from the side it reads towards.
        inner.frame = CGRect(x: back ? room - wide - CGFloat(way) : 0, y: 0, width: 2 * wide + Glide.gap, height: tall)
        // The even part needs no steps in between, only the gentle start and stop do.
        var at = [0.0]
        for i in 0...8 { at.append(Glide.rest + Glide.ease * Double(i) / 8) }
        for i in 0...8 { at.append(all - Glide.ease + Glide.ease * Double(i) / 8) }
        // The soft end grows within the first eight points and goes again with the last ones.
        let grown = (2 * Glide.ease * 8 / Glide.speed).squareRoot()
        func dim(_ t: Double) -> Double { let x = Glide.gone(t - Glide.rest, way); return min(1, min(x, way - x) / 8) }
        at.append(Glide.rest + grown); at.append(all - grown); at.sort()
        let part = min(12, room / 5) / room, white = CGColor(gray: 1, alpha: 1), none = CGColor(gray: 1, alpha: 0)
        func ends(_ d: Double) -> [CGColor] { let a = CGColor(gray: 1, alpha: 1 - d); return back ? [none, white, white, a] : [a, white, white, none] }
        func over(_ key: String, _ values: [Any]) -> CAKeyframeAnimation {
            let a = CAKeyframeAnimation(keyPath: key)
            a.values = values; a.keyTimes = at.map { NSNumber(value: min(1, max(0, $0 / all))) }; a.duration = all; a.repeatCount = .infinity; a.calculationMode = .linear
            a.isRemovedOnCompletion = false
            return a
        }
        Alive.now {
            soft.frame = CGRect(x: 0, y: 0, width: room, height: tall)
            soft.locations = [0, NSNumber(value: part), NSNumber(value: 1 - part), 1]; soft.colors = ends(0)
            let move = over("transform.translation.x", at.map { let x = Glide.gone($0 - Glide.rest, way); return NSNumber(value: back ? x : -x) })
            move.beginTime = l.convertTime(start, from: nil); l.add(move, forKey: "glide")
            let fade = over("colors", at.map { ends(dim($0)) })
            fade.beginTime = soft.convertTime(start, from: nil); soft.add(fade, forKey: "glide")
        }
    }
}

/// The played part of a song as a wave that runs along while it plays and lies down when it stops. Core Animation moves it, so it costs the app nothing.
struct Wave: View {
    var part: Double, tint: Color, rolls: Bool
    static let length = 24.0, height = 3.0, thick = 4.0, knob = 10.0, turn = 1.6
    @Environment(\.accessibilityReduceMotion) private var calm
    var body: some View {
        GeometryReader { g in
            let room = g.size.width - Self.knob, x = Self.knob / 2 + room * max(0, min(1, part)), mid = g.size.height / 2
            ZStack(alignment: .topLeading) {
                Capsule().fill(.white.opacity(0.18)).frame(width: max(0, g.size.width - x), height: Self.thick).offset(x: x, y: mid - Self.thick / 2)
                if Alive.flat { Path(Self.line(g.size.width, mid, rolls ? Self.height : 0)).stroke(tint, style: StrokeStyle(lineWidth: Self.thick, lineCap: .round)).mask(alignment: .leading) { Rectangle().frame(width: x) }; Circle().fill(tint).frame(width: Self.knob, height: Self.knob).offset(x: x - Self.knob / 2, y: mid - Self.knob / 2) }
                else { Roll(at: x, tint: tint, rolls: rolls, calm: calm && !Glide.always) }
            }
        }
    }
    /// It begins a wave before the edge, so that it can move on by one without a gap.
    static func line(_ wide: CGFloat, _ mid: CGFloat, _ high: Double) -> CGPath {
        let p = CGMutablePath(), from = -length, n = Int(((wide + length) / 2).rounded(.up))
        for i in 0...max(1, n) {
            let x = from + Double(i) * 2, at = CGPoint(x: x, y: mid + high * sin(x / length * 2 * .pi))
            if i == 0 { p.move(to: at) } else { p.addLine(to: at) }
        }
        return p
    }

    struct Roll: NSViewRepresentable {
        var at: CGFloat, tint: Color, rolls: Bool, calm: Bool
        func makeNSView(context: Context) -> Strip { Strip() }
        func updateNSView(_ v: Strip, context: Context) { v.show(at, tint.resolve(in: context.environment).cgColor, rolls, calm) }
    }
    final class Strip: NSView {
        private let pane = CALayer(), shade = CAGradientLayer(), wave = CAShapeLayer(), dot = CALayer()
        private var at: CGFloat = -1, rolls = false, calm = false, size = CGSize.zero
        init() {
            super.init(frame: .zero)
            wantsLayer = true
            Alive.now {
                wave.fillColor = nil; wave.lineWidth = Wave.thick; wave.lineJoin = .round; wave.lineCap = .round
                // The start fades in over a few points, a wave that runs would be cut off there.
                shade.colors = [CGColor(gray: 0, alpha: 0), CGColor(gray: 0, alpha: 1)]; shade.startPoint = .zero; shade.endPoint = CGPoint(x: 1, y: 0); shade.anchorPoint = .zero
                pane.anchorPoint = .zero; pane.mask = shade; pane.addSublayer(wave)
                dot.bounds = CGRect(x: 0, y: 0, width: Wave.knob, height: Wave.knob); dot.cornerRadius = Wave.knob / 2
                layer?.addSublayer(pane); layer?.addSublayer(dot)
            }
        }
        @available(*, unavailable) required init?(coder: NSCoder) { nil }
        override func hitTest(_ p: NSPoint) -> NSView? { nil }
        override func viewDidMoveToWindow() { super.viewDidMoveToWindow(); run() }
        override func layout() {
            super.layout()
            if size == bounds.size { return }
            size = bounds.size
            Alive.now { pane.bounds = bounds; wave.frame = bounds; wave.path = Wave.line(size.width, bounds.midY, rolls ? Wave.height : 0); place() }
        }
        private func place() {
            shade.bounds = CGRect(x: 0, y: 0, width: max(0, at), height: size.height); shade.locations = [0, NSNumber(value: min(1, 6 / max(6, Double(at))))]
            dot.position = CGPoint(x: at, y: size.height / 2)
        }
        func show(_ x: CGFloat, _ c: CGColor, _ on: Bool, _ still: Bool) {
            if wave.strokeColor != c { let first = wave.strokeColor == nil; CATransaction.begin(); CATransaction.setDisableActions(first); wave.strokeColor = c; dot.backgroundColor = c; CATransaction.commit() }
            if x != at {
                // It's told twice a second and slides there in between. A jump is quick.
                let far = at < 0 || abs(x - at) > 8, first = at < 0; at = x
                CATransaction.begin(); CATransaction.setDisableActions(first); CATransaction.setAnimationDuration(far ? 0.2 : 0.5)
                CATransaction.setAnimationTimingFunction(CAMediaTimingFunction(name: far ? .easeOut : .linear)); place(); CATransaction.commit()
            }
            if on == rolls, still == calm { return }
            let flips = on != rolls; rolls = on; calm = still
            if flips, size.width > 0 {
                let to = Wave.line(size.width, size.height / 2, on ? Wave.height : 0)
                let a = CABasicAnimation(keyPath: "path"); a.fromValue = wave.presentation()?.path ?? wave.path; a.toValue = to; a.duration = 0.35; a.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
                Alive.now { wave.path = to }; wave.add(a, forKey: "lies")
            }
            run()
        }
        /// It keeps running while it lies flat for a moment, that can't be seen. Without a song it rests.
        private func run() {
            guard window != nil, rolls, !calm else {
                if calm || window == nil { wave.removeAnimation(forKey: "runs") } else { DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) { [weak self] in if self?.rolls == false { self?.wave.removeAnimation(forKey: "runs") } } }
                return
            }
            if wave.animation(forKey: "runs") != nil { return }
            let a = CABasicAnimation(keyPath: "transform.translation.x"); a.fromValue = 0; a.toValue = Wave.length; a.duration = Wave.turn; a.repeatCount = .infinity
            a.isRemovedOnCompletion = false; a.preferredFrameRateRange = CAFrameRateRange(minimum: 24, maximum: 60, preferred: 30); wave.add(a, forKey: "runs")
        }
    }
}
