import AppKit
import SwiftUI

/// Which way numbers and pages go, how far the pill stretches, and pictures of things halfway.
enum MotionChecks {
    static func run(_ check: (Bool, String) -> Void) {
        check(Move.number("59%") == 59 && Move.number("\u{2212}3°") == -3 && Move.number("7.5") == 7.5 && Move.number("No sound") == nil, "the number in a text is found")
        check((Move.number("1:00") ?? 0) > (Move.number("0:59") ?? 99) && (Move.number("1:00:00") ?? 0) > (Move.number("59:59") ?? 9999), "a full minute is more than 59 seconds")
        check(Move.number(of: Int?.some(4)) == 4 && Move.number(of: Int?.none) == nil && Move.number(of: "0:05") == 5, "whatever it's written as")

        let row: [Page] = [.home, .controls, .timer]
        check(Move.place(.home, row) < Move.place(.controls, row) && Move.place(.controls, row) < Move.place(.mixer, row) && Move.place(.mixer, row) < Move.place(.timer, row), "a page that was opened from another lies right after it")
        check(Move.place(.timer, row) < Move.place(.more, row) && Move.place(.more, row) < Move.place(.weather, row), "what isn't in the row lies behind More")
        Move.tile = nil
        Move.turned(.home, .timer, row: row); let there = Move.side; Move.turned(.timer, .home, row: row); let back = Move.side
        check(there == 1 && back == -1 && !Move.grows, "a page comes from the side it lies on")
        Move.tile = CGRect(x: 0, y: 200, width: 80, height: 62)
        Move.turned(.controls, .mixer, row: row); let out = Move.grows; Move.turned(.mixer, .controls, row: row); let home = Move.grows
        check(out == !Move.still && home == out, "App volume grows out of its tile and goes back into it")
        Move.turned(.controls, .home, row: row); check(Move.tile == nil && !Move.grows, "and elsewhere the tile is forgotten")

        let rest = CGRect(x: 100, y: 0, width: 80, height: 28)
        func blob(_ tail: CGFloat) -> CGRect { Blob(at: rest, corner: 100, tail: tail).stretched }
        check(blob(140) == rest && blob(100).minX < 100 && blob(100).maxX == 180 && blob(200).maxX > 180 && blob(200).minX == 100, "the pill stretches towards where it comes from, and not at rest")
        check(blob(-100_000).width <= 80 * 1.12 + 0.001 && blob(100).minX >= 60, "by 12% at most")
    }

    /// The pill on its way, and the marks while they're drawn, one below the other.
    @MainActor static func pictures(_ out: String) {
        let r = ImageRenderer(content: sheet); r.scale = 2
        guard let i = r.cgImage else { return }
        try? NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(out)/motion.png"))
    }
    private static let steps = [0.0, 0.3, 0.6, 0.85, 1]
    @MainActor private static var sheet: some View {
        VStack(alignment: .leading, spacing: 16) {
            ForEach(steps, id: \.self) { v in way(v) }
            marks(false, nil); marks(true, nil); marks(false, .orange)
        }.padding(20).background(.black)
    }
    @MainActor private static func way(_ v: Double) -> some View {
        let x = 200 * v, behind = 200 * v * v
        return Blob(at: CGRect(x: x, y: 2, width: 96, height: 28), corner: 100, tail: CGFloat(behind + 48)).fill(.white.opacity(0.3)).frame(width: 300, height: 32).background(Capsule().fill(.white.opacity(0.1)))
    }
    @MainActor private static func marks(_ bad: Bool, _ swatch: Color?) -> some View {
        HStack(spacing: 16) { ForEach(steps, id: \.self) { v in SignFace(bad: bad, swatch: swatch, size: 36, ring: min(1, v * 2), part: max(0, v * 2 - 1)) } }
    }
}
