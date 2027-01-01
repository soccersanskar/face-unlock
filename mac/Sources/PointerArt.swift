import AppKit

/// Our own pointers, drawn here: nothing is taken from a cursor pack or from the system's art.
/// Everything is laid out on a square of 32 units with its origin at the upper left.
enum PointerArt {
    /// The styles, in the order of their tiles. The first one is the system's own, which draws nothing.
    static let styles = ["System", "Ink", "Paper", "Color", "Gradient", "Glass", "Neon", "Dot"]
    static let system = 0, ink = 1, paper = 2, color = 3, gradient = 4, glass = 5, neon = 6, dot = 7
    /// The styles that take the chosen color.
    static func takesColor(_ style: Int) -> Bool { style == color || style == neon || style == dot }

    enum Kind: String, CaseIterable {
        case arrow, hand, text, textSide, wait, busy, resizeWE, resizeNS, resizeNESW, resizeNWSE, move, notAllowed, crosshair, help
        /// The window server takes no more than 24 frames.
        var frames: Int { self == .wait || self == .busy ? 24 : 1 }
        var isArrow: Bool { self == .arrow || self == .busy || self == .notAllowed || self == .help }
    }
    static let side: CGFloat = 32
    static let frameTime = 1.0 / 24

    /// The point that clicks.
    static func tip(_ k: Kind, _ style: Int) -> CGPoint {
        if k.isArrow { return style == dot ? CGPoint(x: 10, y: 10) : CGPoint(x: 6, y: 5) }
        if k == .hand { return style == dot ? CGPoint(x: 16, y: 16) : CGPoint(x: 13, y: 5) }
        return CGPoint(x: 16, y: 16)
    }

    // MARK: Shapes

    private static func polygon(_ p: [(CGFloat, CGFloat)]) -> CGPath {
        let path = CGMutablePath()
        path.addLines(between: p.map { CGPoint(x: $0.0, y: $0.1) }); path.closeSubpath()
        return path
    }
    private static func round(_ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat, _ r: CGFloat) -> CGPath {
        CGPath(roundedRect: CGRect(x: x, y: y, width: w, height: h), cornerWidth: min(r, w / 2), cornerHeight: min(r, h / 2), transform: nil)
    }
    private static func circle(_ x: CGFloat, _ y: CGFloat, _ r: CGFloat) -> CGPath { CGPath(ellipseIn: CGRect(x: x - r, y: y - r, width: 2 * r, height: 2 * r), transform: nil) }
    private static func join(_ l: [CGPath]) -> CGPath { l.dropFirst().reduce(l[0]) { $0.union($1) } }
    private static func ring(_ x: CGFloat, _ y: CGFloat, _ out: CGFloat, _ inner: CGFloat) -> CGPath { circle(x, y, out).subtracting(circle(x, y, inner)) }
    private static func turned(_ p: CGPath, _ degrees: CGFloat) -> CGPath {
        var t = CGAffineTransform(translationX: 16, y: 16).rotated(by: degrees * .pi / 180).translatedBy(x: -16, y: -16)
        return p.copy(using: &t) ?? p
    }

    static let arrow = polygon([(6, 5), (6, 23), (10.3, 18.9), (13.2, 25.4), (16.6, 23.9), (13.8, 17.7), (19.6, 17.5)])
    private static let hand = join([
        round(11, 5, 4.4, 15, 2.2),
        round(15, 11.6, 3.9, 8, 1.95), round(18.5, 12.8, 3.7, 8, 1.85), round(21.8, 14.2, 3.4, 7, 1.7),
        round(11, 15, 14.2, 12, 5),
        polygon([(12.4, 23.5), (6.8, 18.2), (6.6, 16.2), (8.2, 15), (10, 15.4), (13, 18)]),
    ])
    private static let beam = join([round(14.9, 8, 2.2, 16, 1), round(11.5, 6.4, 9, 2.4, 1.2), round(11.5, 23.2, 9, 2.4, 1.2)])
    private static let double = polygon([(4, 16), (10.5, 9.8), (10.5, 13.8), (21.5, 13.8), (21.5, 9.8), (28, 16), (21.5, 22.2), (21.5, 18.2), (10.5, 18.2), (10.5, 22.2)])
    private static let four = join([
        polygon([(16, 3), (21, 8.5), (17.7, 8.5), (17.7, 14.3), (23.5, 14.3), (23.5, 11), (29, 16), (23.5, 21), (23.5, 17.7), (17.7, 17.7), (17.7, 23.5), (21, 23.5), (16, 29), (11, 23.5), (14.3, 23.5), (14.3, 17.7), (8.5, 17.7), (8.5, 21), (3, 16), (8.5, 11), (8.5, 14.3), (14.3, 14.3), (14.3, 8.5), (11, 8.5)]),
    ])
    private static let cross = join([round(15.1, 4, 1.8, 24, 0.9), round(4, 15.1, 24, 1.8, 0.9)])
    private static let dotHand = join([ring(16, 16, 9, 6.6), circle(16, 16, 3.2)])

    /// What one pointer is made of: its body, and a badge at its lower right, if it has one.
    private static func shapes(_ k: Kind, _ style: Int) -> (body: CGPath, badge: CGPath?) {
        let base = style == dot ? circle(10, 10, 6) : arrow
        switch k {
        case .arrow: return (base, nil)
        case .hand: return (style == dot ? dotHand : hand, nil)
        case .text: return (beam, nil)
        case .textSide: return (turned(beam, 90), nil)
        case .wait: return (ring(16, 16, 10, 5.6), nil)
        case .busy: return (base, ring(22.4, 22.4, 5.8, 2.9))
        case .resizeWE: return (double, nil)
        case .resizeNS: return (turned(double, 90), nil)
        case .resizeNESW: return (turned(double, -45), nil)
        case .resizeNWSE: return (turned(double, 45), nil)
        case .move: return (four, nil)
        case .notAllowed:
            let bar = turned(round(9, 14.9, 14, 2.2, 1.1), 45)
            var t = CGAffineTransform(translationX: 22.5, y: 22.5).scaledBy(x: 0.85, y: 0.85).translatedBy(x: -16, y: -16)
            return (base, join([ring(22.5, 22.5, 6.5, 4.3), bar.copy(using: &t) ?? bar]))
        case .crosshair: return (cross, nil)
        case .help: return (base, circle(22.8, 22.8, 6.6))
        }
    }

    // MARK: Paint

    static func cg(_ rgb: Int, _ a: CGFloat = 1) -> CGColor { CGColor(srgbRed: CGFloat(rgb >> 16 & 255) / 255, green: CGFloat(rgb >> 8 & 255) / 255, blue: CGFloat(rgb & 255) / 255, alpha: a) }
    static func light(_ rgb: Int) -> Bool { 0.3 * Double(rgb >> 16 & 255) + 0.59 * Double(rgb >> 8 & 255) + 0.11 * Double(rgb & 255) > 170 }
    static let dark = 0x101014

    /// Draws one shape in a style. `px` is how many pixels one unit has, which shadows need to be told.
    private static func paint(_ c: CGContext, _ p: CGPath, _ style: Int, _ rgb: Int, _ px: CGFloat) {
        let around = CGRect(x: -16, y: -16, width: 64, height: 64)
        func fill(_ color: CGColor) { c.addPath(p); c.setFillColor(color); c.fillPath() }
        /// A line around it, of which only the half outside is seen.
        func edge(_ color: CGColor, _ width: CGFloat, shadow: Bool = false, glow: CGColor? = nil) {
            c.saveGState()
            c.addRect(around); c.addPath(p); c.clip(using: .evenOdd)
            if shadow { c.setShadow(offset: CGSize(width: 0, height: -1 * px), blur: 2.2 * px, color: CGColor(gray: 0, alpha: 0.45)) }
            if let glow { c.setShadow(offset: .zero, blur: 4.5 * px, color: glow) }
            c.addPath(p); c.setStrokeColor(color); c.setLineWidth(width * 2); c.setLineJoin(.round); c.strokePath()
            c.restoreGState()
        }
        func line(_ color: CGColor, _ width: CGFloat) { c.addPath(p); c.setStrokeColor(color); c.setLineWidth(width); c.setLineJoin(.round); c.strokePath() }
        func blend(_ stops: [CGColor], _ places: [CGFloat]) {
            let b = p.boundingBoxOfPath
            guard let g = CGGradient(colorsSpace: CGColorSpace(name: CGColorSpace.sRGB), colors: stops as CFArray, locations: places) else { return }
            c.saveGState(); c.addPath(p); c.clip()
            c.drawLinearGradient(g, start: CGPoint(x: b.minX, y: b.minY), end: CGPoint(x: b.maxX, y: b.maxY), options: [.drawsBeforeStartLocation, .drawsAfterEndLocation])
            c.restoreGState()
        }
        switch style {
        case paper: edge(cg(dark), 1.3, shadow: true); fill(cg(0xFFFFFF))
        case color, dot: edge(cg(light(rgb) ? dark : 0xFFFFFF), 1.3, shadow: true); fill(cg(rgb))
        case gradient:
            // A dark hair outside the white one, so the light end doesn't get lost on white.
            edge(cg(dark, 0.45), 1.7, shadow: true); edge(cg(0xFFFFFF), 1.15)
            blend([cg(0x3A3732), cg(0xA89A8C), cg(0xE6D8C8)], [0, 0.5, 1])
        case glass:
            edge(cg(dark, 0.5), 1.8, shadow: true); edge(cg(0xFFFFFF, 0.96), 1.15)
            blend([cg(0xFFFFFF, 0.55), cg(0xC8DCF0, 0.22), cg(0xFFFFFF, 0.38)], [0, 0.55, 1])
            line(cg(0xFFFFFF, 0.7), 0.6)
        case neon:
            edge(cg(rgb), 1.4, glow: cg(rgb))
            edge(cg(rgb), 1.4, glow: cg(rgb, 0.8))
            fill(cg(dark)); line(cg(rgb), 0.9)
        default: edge(cg(0xFFFFFF), 1.3, shadow: true); fill(cg(0x000000))
        }
    }

    /// What's drawn on a body has to be seen on it.
    private static func mark(_ style: Int, _ rgb: Int) -> CGColor {
        switch style {
        case paper, glass: return cg(dark)
        case color, dot: return cg(light(rgb) ? dark : 0xFFFFFF)
        case neon: return cg(rgb)
        default: return cg(0xFFFFFF)
        }
    }

    /// One picture of one pointer, on 32 units, origin at the upper left.
    static func draw(_ c: CGContext, _ k: Kind, style: Int, rgb: Int, frame: Int, px: CGFloat) {
        let (body, badge) = shapes(k, style)
        func spin(_ x: CGFloat, _ y: CGFloat, _ r: CGFloat, _ width: CGFloat) {
            let a = CGFloat(frame) / 24 * 2 * .pi
            c.saveGState()
            if style == neon { c.setShadow(offset: .zero, blur: 2 * px, color: cg(rgb)) }
            c.addArc(center: CGPoint(x: x, y: y), radius: r, startAngle: a, endAngle: a + 1.7, clockwise: false)
            c.setStrokeColor(style == gradient ? cg(dark) : mark(style, rgb)); c.setLineWidth(width); c.setLineCap(.round); c.strokePath()
            c.restoreGState()
        }
        paint(c, body, style, rgb, px)
        if k == .wait { spin(16, 16, 7.8, 3) }
        guard let badge else { return }
        paint(c, badge, style, rgb, px)
        if k == .busy { spin(22.4, 22.4, 4.35, 2) }
        if k == .help {
            // A question mark, as two lines and a dot.
            let q = CGMutablePath()
            q.addArc(center: CGPoint(x: 22.8, y: 21), radius: 2.2, startAngle: .pi, endAngle: .pi * 0.45, clockwise: false)
            q.addLine(to: CGPoint(x: 22.8, y: 24.4))
            c.addPath(q); c.setStrokeColor(mark(style, rgb)); c.setLineWidth(1.6); c.setLineCap(.round); c.strokePath()
            c.addPath(circle(22.8, 26.9, 1)); c.setFillColor(mark(style, rgb)); c.fillPath()
        }
    }

    // MARK: Pictures

    private static func context(_ w: Int, _ h: Int) -> CGContext? {
        CGColorSpace(name: CGColorSpace.sRGB).flatMap { CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0, space: $0, bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue) }
    }

    /// All frames below each other, each `pixels` wide and high. Also used for the previews.
    static func strip(_ k: Kind, style: Int, rgb: Int, pixels: Int, frames: Int? = nil) -> CGImage? {
        let n = frames ?? k.frames
        guard let c = context(pixels, pixels * n) else { return nil }
        let px = CGFloat(pixels) / side
        for f in 0..<n {
            c.saveGState()
            // The first frame is at the top, and the context counts from the bottom.
            c.translateBy(x: 0, y: CGFloat(pixels * (n - f)))
            c.scaleBy(x: px, y: -px)
            c.clip(to: CGRect(x: 0, y: 0, width: side, height: side))
            draw(c, k, style: style, rgb: rgb, frame: f, px: px)
            c.restoreGState()
        }
        return c.makeImage()
    }

    /// A picture of one's own at an exact size.
    static func scaled(_ i: CGImage, _ w: Int, _ h: Int) -> CGImage? {
        guard let c = context(max(1, w), max(1, h)) else { return nil }
        c.interpolationQuality = .high
        c.draw(i, in: CGRect(x: 0, y: 0, width: max(1, w), height: max(1, h)))
        return c.makeImage()
    }
}
