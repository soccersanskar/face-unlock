import AppKit
import SwiftUI

/// How the small things move. They're springs, so whoever changes their mind in the middle goes on from there. With reduced
/// motion nothing travels, it only fades.
enum Move {
    static var still: Bool { !Animation.flows }
    static let fade = Animation.easeOut(duration: 0.12)
    /// The table of the design gives a speed per second and a damping. Calm takes the bounce away, lively adds some.
    static func spring(_ speed: Double, _ damping: Double) -> Animation {
        if still { return fade }
        let d = Animation.motion == 0 ? 1 : Animation.motion == 2 ? max(0.55, damping - 0.15) : damping
        return .spring(response: 2 * .pi / speed, dampingFraction: d)
    }
    static var down: Animation { still ? fade : .easeOut(duration: 0.08) }
    static var up: Animation { spring(22, 0.75) }
    static var pill: Animation { spring(24, 0.9) }
    /// What the pill leaves behind on its way. It comes after it, without a bounce.
    static var tail: Animation { spring(15, 1) }
    static var grow: Animation { spring(20, 0.9) }
    static var icon: Animation { still ? fade : .spring(response: 0.18, dampingFraction: 1) }
    static var roll: Animation { .spring(response: 0.24, dampingFraction: 1) }
    /// There after 0.2 s.
    static var page: Animation { spring(30, 1) }

    // MARK: Pages

    /// Where the next page comes from: -1 the left, 1 the right. Or it grows out of a tile. Set just before it changes, so the old one knows it too.
    private(set) static var side: CGFloat = 1
    private(set) static var grows = false
    /// The tile that was clicked, seen from the page it's on.
    static var tile: CGRect?
    static func turn(_ way: Int) { side = way < 0 ? -1 : 1; grows = false }
    static func turned(_ old: Page, _ new: Page, row: [Page]) {
        guard old != new else { return }
        let tiles: [Page] = [.mixer, .health]
        if tile != nil, !still, old == .controls && tiles.contains(new) || new == .controls && tiles.contains(old) { grows = true; return }
        tile = nil; grows = false
        let a = place(old, row), b = place(new, row)
        if a != b { side = b < a ? -1 : 1 }
    }
    /// Where a page lies: as in the row, and one that was opened from another right after that.
    static func place(_ p: Page, _ row: [Page]) -> Double { Double(row.firstIndex(of: p.tab) ?? row.count) + (p != p.tab && p.tab != .tray || p.tab != .more && !row.contains(p.tab) ? 0.5 : 0) }
    static var paging: Animation { grows ? grow : page }

    // MARK: Numbers

    /// The first number in a text, so it's known whether it grows. 1:05 is more than 0:59.
    static func number(_ s: String) -> Double? {
        func digit(_ c: Character) -> Bool { ("0"..."9").contains(c) }
        guard let a = s.firstIndex(where: digit) else { return nil }
        let less = a > s.startIndex && ["-", "\u{2212}"].contains(s[s.index(before: a)])
        var v = 0.0
        for p in s[a...].prefix(while: { digit($0) || $0 == ":" || $0 == "." || $0 == "," }).split(separator: ":") {
            guard let n = Double(p.replacingOccurrences(of: ",", with: ".")) else { return nil }
            v = v * 60 + n
        }
        return less ? -v : v
    }
    static func number<V>(of v: V) -> Double? {
        if let n = v as? Int { return Double(n) }
        if let n = v as? Double { return n }
        return (v as? String).flatMap { number($0) }
    }
}

// MARK: Numbers and symbols

private struct Rolling<V: Equatable>: ViewModifier {
    var value: V, number: Double?, live: Bool
    func body(content: Content) -> some View {
        let quiet = live || Move.still
        let how: ContentTransition = quiet ? .identity : number.map { ContentTransition.numericText(value: $0) } ?? .numericText()
        content.contentTransition(how).animation(quiet ? nil : Move.roll, value: value)
    }
}
extension View {
    /// Digits roll to their new value: up when it grows, down when it shrinks. `by` is for what grows although it doesn't look like
    /// it, such as the time at one o'clock. While it's `live`, under a finger, it just follows.
    func rolls<V: Equatable>(_ v: V, by n: Double? = nil, live: Bool = false) -> some View { modifier(Rolling(value: v, number: n ?? Move.number(of: v), live: live)) }
    /// One symbol turns into the next.
    func morphs(_ name: String) -> some View {
        let how: ContentTransition = Move.still ? .opacity : .symbolEffect(.replace, options: .speed(2))
        return contentTransition(how).animation(Move.icon, value: name)
    }
}

// MARK: The light behind what's chosen

private struct Spots: PreferenceKey {
    static var defaultValue: [AnyHashable: Anchor<CGRect>] { [:] }
    static func reduce(value: inout [AnyHashable: Anchor<CGRect>], nextValue: () -> [AnyHashable: Anchor<CGRect>]) { value.merge(nextValue()) { $1 } }
}
extension View {
    /// One of the choices. It goes outside the button, whose size changes while it's pressed.
    func spot(_ id: AnyHashable) -> some View { anchorPreference(key: Spots.self, value: .bounds) { [id: $0] } }
    /// The light behind the chosen one. It slides to the next and stretches on its way.
    func pill(_ id: AnyHashable, corner: CGFloat = 100, light: Double = 0.14, upright: Bool = false, shadow: Bool = false) -> some View {
        backgroundPreferenceValue(Spots.self) { l in
            GeometryReader { g in
                if let a = l[id] { Runner(id: id, at: g[a], corner: corner, light: light, upright: upright, shadow: shadow) }
            }.allowsHitTesting(false).accessibilityHidden(true)
        }
    }
}

private struct Runner: View {
    var id: AnyHashable, at: CGRect, corner: CGFloat, light: Double, upright: Bool, shadow: Bool
    private func blob(_ tail: CGFloat?) -> some View {
        Blob(at: at, corner: corner, tail: tail, upright: upright).fill(.white.opacity(light)).shadow(color: .black.opacity(shadow ? 0.3 : 0), radius: shadow ? 2 : 0, y: shadow ? 1 : 0)
    }
    var body: some View {
        let mid = upright ? at.midY : at.midX
        ZStack {
            if Move.still { blob(nil).id(id).transition(.opacity) }
            else { Trail(at: mid) { t in blob(t).animation(Move.pill, value: at) }.animation(Move.tail, value: mid) }
        }.animation(Move.still ? Move.fade : nil, value: id)
    }
}
/// Tells its content where it is at each moment of its way.
private struct Trail<C: View>: View, Animatable {
    var at: CGFloat
    @ViewBuilder var content: (CGFloat) -> C
    var animatableData: CGFloat { get { at } set { at = newValue } }
    var body: some View { content(at) }
}

/// A rounded shape anywhere in its room. The further away its tail still is, the longer it gets towards it, up to 12%.
struct Blob: Shape {
    var at: CGRect, corner: CGFloat, tail: CGFloat?, upright = false
    var animatableData: CGRect.AnimatableData { get { at.animatableData } set { at.animatableData = newValue } }
    static func longer(_ away: CGFloat, _ long: CGFloat) -> CGFloat {
        guard long > 0 else { return 0 }
        let far = abs(away) / long
        return long * 0.12 * far / (far + 0.15)
    }
    var stretched: CGRect {
        guard let tail else { return at }
        let away = tail - (upright ? at.midY : at.midX), more = Self.longer(away, upright ? at.height : at.width)
        return upright ? CGRect(x: at.minX, y: at.minY - (away < 0 ? more : 0), width: at.width, height: at.height + more)
            : CGRect(x: at.minX - (away < 0 ? more : 0), y: at.minY, width: at.width + more, height: at.height)
    }
    func path(in r: CGRect) -> Path {
        let b = stretched
        guard b.width > 0, b.height > 0 else { return Path() }
        return RoundedRectangle(cornerRadius: min(corner, b.width / 2, b.height / 2), style: .continuous).path(in: b)
    }
}

// MARK: Pages come from their side, or out of their tile

private struct GrownKey: EnvironmentKey { static let defaultValue = true }
extension EnvironmentValues {
    /// Off while a page is still as small as the tile it comes from.
    var grown: Bool { get { self[GrownKey.self] } set { self[GrownKey.self] = newValue } }
}
/// The new page comes from the side it lies on, and the old one makes room.
struct Paging: Transition {
    func body(content: Content, phase: TransitionPhase) -> some View {
        let grows = Move.grows, far: CGFloat = grows || Move.still ? 0 : phase == .willAppear ? 24 : phase == .didDisappear ? -12 : 0
        let gone = phase == .didDisappear, late: Animation = .easeOut(duration: 0.14).delay(gone ? 0.08 : 0), how: Animation = grows ? late : Move.page
        content.environment(\.grown, phase.isIdentity || !grows).offset(x: far * Move.side)
            .animation(how) { $0.opacity(phase.isIdentity ? 1 : 0).blur(radius: phase.isIdentity || Move.still ? 0 : 8) }
    }
}
/// The page that grows out of the tile. Its ground is that of the tile and goes away on the way.
struct Grown: ViewModifier {
    @Environment(\.grown) private var grown
    func body(content: Content) -> some View {
        content.background { shape(0).fill(Color.tile).opacity(grown ? 0 : 1) }.mask { shape(-30).fill(.black) }
    }
    private func shape(_ edge: CGFloat) -> Within { Within(from: Move.tile ?? .zero, part: grown ? 1 : 0, edge: edge) }
    /// From the tile to the whole page, whose size only the shape knows.
    private struct Within: Shape {
        var from: CGRect, part: CGFloat, edge: CGFloat
        var animatableData: CGFloat { get { part } set { part = newValue } }
        func path(in r: CGRect) -> Path {
            let to = r.insetBy(dx: edge, dy: edge)
            func way(_ a: CGFloat, _ b: CGFloat) -> CGFloat { a + (b - a) * part }
            let b = CGRect(x: way(from.minX, to.minX), y: way(from.minY, to.minY), width: max(1, way(from.width, to.width)), height: max(1, way(from.height, to.height)))
            return Blob(at: b, corner: 20, tail: nil).path(in: r)
        }
    }
}
/// Its icon and title come along from the middle of the tile. `wide` is how wide they are.
struct FromTile: ViewModifier {
    var wide: CGFloat
    @Environment(\.grown) private var grown
    func body(content: Content) -> some View {
        let t = Move.tile ?? .zero
        content.offset(x: grown ? 0 : t.midX - wide / 2, y: grown ? 0 : t.midY - 11)
    }
}
/// Everything else on it follows a moment later.
struct AfterTile: ViewModifier {
    @Environment(\.grown) private var grown
    func body(content: Content) -> some View {
        let how = Animation.easeOut(duration: grown ? 0.16 : 0.08).delay(grown ? 0.08 : 0)
        content.opacity(grown ? 1 : 0).animation(how, value: grown)
    }
}

// MARK: The tick draws itself

/// First the circle closes, then the tick is drawn, then a small push. Its content gets how much there is of the circle and of the tick.
struct DrawsIn<C: View>: View {
    @ViewBuilder var content: (Double, Double) -> C
    @State private var ring = Alive.flat ? 1.0 : 0
    @State private var part = Alive.flat ? 1.0 : 0
    @State private var seen = Alive.flat ? 1.0 : 0
    @State private var push = 1.0
    var body: some View { content(ring, part).scaleEffect(push).opacity(seen).onAppear(perform: draw) }
    private func draw() {
        guard seen == 0 else { return }
        if Move.still { ring = 1; part = 1; withAnimation(Move.fade) { seen = 1 }; return }
        seen = 1
        withAnimation(.easeOut(duration: 0.22)) { ring = 1 }
        withAnimation(.easeOut(duration: 0.16).delay(0.2)) { part = 1 }
        withAnimation(.easeOut(duration: 0.08).delay(0.32), completionCriteria: .logicallyComplete) { push = 1.04 } completion: { withAnimation(Move.up) { push = 1 } }
    }
}
/// A line around a tick, in the color of the words beside it.
struct Checked: View {
    var size = 22.0
    var body: some View {
        DrawsIn { ring, part in
            ZStack { ClosingRing(part: ring, line: size * 0.075); Tick(part: part).stroke(style: StrokeStyle(lineWidth: size * 0.09, lineCap: .round, lineJoin: .round)).padding(size * 0.08) }
        }.frame(width: size, height: size)
    }
}
struct ClosingRing: View {
    var part: Double, line: Double
    var body: some View { Circle().inset(by: line / 2).trim(from: 0, to: part).rotation(.degrees(-90)).stroke(style: StrokeStyle(lineWidth: line, lineCap: .round)) }
}

// MARK: The light under the pointer

/// On liquid glass a faint light goes along with the pointer, inside the tile.
struct PointerLight: ViewModifier {
    var corner: CGFloat, on: Bool
    @State private var at: CGPoint?
    func body(content: Content) -> some View {
        content.overlay {
            if on, let at {
                RadialGradient(colors: [.white.opacity(0.08), .clear], center: .center, startRadius: 0, endRadius: 60).frame(width: 120, height: 120).position(at)
                    .clipShape(RoundedRectangle(cornerRadius: corner, style: .continuous)).allowsHitTesting(false).transition(.opacity)
            }
        }
        .onContinuousHover { p in
            guard on else { if at != nil { at = nil }; return }
            switch p {
            case .active(let q): if at == nil { withAnimation(Move.fade) { at = q } } else { at = q }
            case .ended: withAnimation(Move.fade) { at = nil }
            }
        }
    }
}
