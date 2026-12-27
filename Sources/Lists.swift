import AppKit
import SwiftUI

// What every list in the app shares: rows that go and come back, that can be swiped, sorted and stacked.

extension Animation {
    /// Follows a hand: its speed per second, and how much it's damped. A plain fade when nothing should move.
    static func hand(_ pull: Double, _ damping: Double) -> Animation { motion == 0 || !flows ? .easeOut(duration: 0.12) : .spring(response: 2 * .pi / pull, dampingFraction: damping) }
    /// A list closes the gap, once the row in it has faded.
    static var gap: Animation { motion == 0 || !flows ? .easeOut(duration: 0.12) : .easeOut(duration: 0.2).delay(0.1) }
}
extension AnyTransition {
    /// How a row leaves a list, and the way it comes back.
    static var row: AnyTransition { (Animation.flows ? AnyTransition.opacity.combined(with: .scale(scale: 0.96)) : .opacity).animation(.easeOut(duration: 0.1)) }
}

/// The rest of a list moves up after a row has gone, and makes room at once for a new one.
private struct Gaps<I: Hashable>: ViewModifier {
    var ids: [I]
    @State private var had = 0
    func body(content: Content) -> some View { content.animation(ids.count < had ? .gap : .open, value: ids).onChange(of: ids.count, initial: true) { _, n in had = n } }
}
extension View {
    func gaps<I: Hashable>(_ ids: [I]) -> some View { modifier(Gaps(ids: ids)) }
}

/// Pure sums about lists.
enum Places {
    /// Takes one out and puts it where another one is.
    static func move<T: Equatable>(_ l: [T], _ one: T, to other: T) -> [T] {
        guard one != other, let a = l.firstIndex(of: one), let b = l.firstIndex(of: other) else { return l }
        var n = l; n.insert(n.remove(at: a), at: b)
        return n
    }
    /// Puts some back at their old places, and leaves out what's there again already.
    static func back<T: Equatable>(_ l: [T], _ gone: [(at: Int, one: T)]) -> [T] {
        var n = l
        for g in gone.sorted(by: { $0.at < $1.at }) where !n.contains(g.one) { n.insert(g.one, at: min(max(0, g.at), n.count)) }
        return n
    }
}

// MARK: Undo

/// What can be taken back. Each thing for five seconds, the last one first.
final class Undo: ObservableObject {
    enum Place { case copies, shelf, reminders, note, widgets, knobs }
    struct Step: Identifiable { let id = UUID(); let place: Place, back: () -> Void }
    static let shared = Undo(), stays = 5.0
    @Published private(set) var steps: [Step] = []

    func can(_ p: Place) -> Bool { steps.contains { $0.place == p } }
    @discardableResult func keep(_ p: Place, _ back: @escaping () -> Void) -> UUID {
        let s = Step(place: p, back: back), id = s.id
        withAnimation(.small) { steps.append(s) }
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.stays) { [weak self] in self?.forget(id) }
        return id
    }
    func back(_ p: Place) { if let s = steps.last(where: { $0.place == p }) { back(s.id) } }
    func back(_ id: UUID) {
        guard let s = steps.first(where: { $0.id == id }) else { return }
        withAnimation(.open) { steps.removeAll { $0.id == id }; s.back() }
    }
    /// Nothing there can be taken back any more.
    func drop(_ p: Place) { steps.removeAll { $0.place == p } }
    private func forget(_ id: UUID) { if steps.contains(where: { $0.id == id }) { withAnimation(.small) { steps.removeAll { $0.id == id } } } }
}

/// "Undo" as a word in a line, or as a button that stands alone. Only there while there's something to take back.
struct UndoWord: View {
    var place: Undo.Place, alone = false
    @ObservedObject private var undo = Undo.shared
    init(_ place: Undo.Place, alone: Bool = false) { (self.place, self.alone) = (place, alone) }
    var body: some View {
        if undo.can(place) {
            Group {
                if alone { Chip("Undo", "arrow.uturn.backward") { undo.back(place) } }
                else { Button { undo.back(place) } label: { Text("Undo").font(Letters.face(11.5, .semibold)).foregroundStyle(.white).lineLimit(1).fixedSize().contentShape(Rectangle()) }.buttonStyle(Press()) }
            }.transition(.opacity)
        }
    }
}

/// "Undo" on the desktop, in the middle of where a widget was.
final class UndoPanel: NSPanel {
    private struct Mark: View {
        let id: UUID
        @ObservedObject var undo = Undo.shared
        var body: some View {
            ZStack {
                if undo.steps.contains(where: { $0.id == id }) {
                    Button { undo.back(id) } label: {
                        Text("Undo").font(Letters.face(13, .semibold)).foregroundStyle(.white).padding(.horizontal, 18).frame(height: 34).background(Capsule().fill(.black.opacity(0.72))).contentShape(Capsule())
                    }.buttonStyle(Press()).transition(.opacity)
                }
            }.frame(maxWidth: .infinity, maxHeight: .infinity).environment(\.colorScheme, .dark)
        }
    }
    init(_ id: UUID, at f: CGRect, level l: NSWindow.Level) {
        super.init(contentRect: CGRect(x: f.midX - 55, y: f.midY - 25, width: 110, height: 50), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false; backgroundColor = .clear; hasShadow = false; isReleasedWhenClosed = false; hidesOnDeactivate = false; animationBehavior = .none; level = l
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]; appearance = NSAppearance(named: .darkAqua)
        contentView = HostView(rootView: Mark(id: id))
    }
    override var canBecomeKey: Bool { false }
    override func constrainFrameRect(_ r: NSRect, to s: NSScreen?) -> NSRect { r }
    /// Shows it as long as it can be taken back.
    func stay() {
        orderFrontRegardless()
        DispatchQueue.main.asyncAfter(deadline: .now() + Undo.stays + 0.4) { self.orderOut(nil) }
    }
}

// MARK: Swiping

enum Swipe {
    /// How far a row is after the finger went that far. The wrong way it only gives a little.
    static func shown(_ way: CGFloat) -> CGFloat { way <= 0 ? way : min(8, way / 8) }
    /// Letting go here does it.
    static func does(_ way: CGFloat, _ length: CGFloat) -> Bool { length > 0 && -way > length * 0.4 }
}

/// A row that goes to the left, or a card in a row that goes up, with what then happens behind it. Two fingers on the trackpad, or a drag.
struct Swipes: ViewModifier {
    var axis: Axis, length: CGFloat, corner: CGFloat, symbol: String, on: Bool, drags: Bool, go: () -> Void
    @State private var way: CGFloat = 0
    @State private var over = false
    @State private var past = false
    @State private var leaving = false
    @GestureState private var pulling = false
    init(axis: Axis, length: CGFloat, corner: CGFloat, symbol: String, on: Bool = true, drags: Bool = true, go: @escaping () -> Void) {
        self.axis = axis; self.length = length; self.corner = corner; self.symbol = symbol; self.on = on; self.drags = drags; self.go = go
    }

    func body(content: Content) -> some View {
        let flat = axis == .horizontal
        content.offset(x: flat ? way : 0, y: flat ? 0 : way)
            .background(alignment: flat ? .trailing : .bottom) { if way < -1 { behind(flat) } }
            .background { if over && on { SwipeEar(axis: axis, moved: follow, done: release) } }
            .onHover { over = $0 }
            .highPriorityGesture(pull(flat), including: on && drags ? .all : .subviews)
            .onChange(of: pulling) { _, p in if !p { release() } }
    }
    private func behind(_ flat: Bool) -> some View {
        let room = max(0, -way - 4)
        return RoundedRectangle(cornerRadius: min(corner, room / 2), style: .continuous).fill(.white.opacity(past ? 0.34 : 0.18))
            .overlay { Image(systemName: symbol).font(.system(size: 14, weight: .semibold)).foregroundStyle(.white).scaleEffect(past ? 1.2 : 1).opacity(min(1, max(0, Double(room - 14) / 18))) }
            .frame(width: flat ? room : nil, height: flat ? nil : room).accessibilityHidden(true)
    }
    private func pull(_ flat: Bool) -> some Gesture {
        DragGesture(minimumDistance: 8).updating($pulling) { _, p, _ in p = true }
            .onChanged { d in follow(flat ? d.translation.width : d.translation.height) }
            .onEnded { _ in release() }
    }
    private func follow(_ to: CGFloat) {
        guard !leaving else { return }
        // Its speed is known when it's let go, so it goes on with that.
        var t = Transaction(); t.tracksVelocity = true
        withTransaction(t) { way = max(-length, Swipe.shown(to)) }
        let far = Swipe.does(way, length)
        guard far != past else { return }
        withAnimation(.hand(24, 0.8)) { past = far }
        if far, Prefs.haptics { NSHapticFeedbackManager.defaultPerformer.perform(.alignment, performanceTime: .now) }
    }
    private func release() {
        guard !leaving, way != 0 else { return }
        guard Swipe.does(way, length) else { withAnimation(.hand(22, 0.85)) { way = 0; past = false }; return }
        leaving = true
        withAnimation(.hand(24, 0.9)) { way = -length }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) {
            go()
            // In case it's still there.
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { leaving = false; past = false; withAnimation(.hand(22, 0.85)) { way = 0 } }
        }
    }
}

/// Listens to two fingers on the trackpad, only while the pointer is on the row. What goes the other way is left to the list.
private struct SwipeEar: NSViewRepresentable {
    var axis: Axis, moved: (CGFloat) -> Void, done: () -> Void
    final class Ear: NSView {
        var axis = Axis.horizontal, moved: (CGFloat) -> Void = { _ in }, done: () -> Void = {}
        private var watch: Any?, sum = CGSize.zero
        /// Whether these fingers mean the row. Nil as long as that can't be told.
        private var mine: Bool? = false
        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            if let watch { NSEvent.removeMonitor(watch) }
            watch = window == nil ? nil : NSEvent.addLocalMonitorForEvents(matching: .scrollWheel) { [weak self] e in guard let self else { return e }; return self.hear(e) }
            if window == nil, mine == true { mine = false; DispatchQueue.main.async(execute: done) }
        }
        deinit { if let watch { NSEvent.removeMonitor(watch) } }
        override func hitTest(_ p: NSPoint) -> NSView? { nil }

        /// Nil for what's ours, so that the list doesn't roll as well.
        private func hear(_ e: NSEvent) -> NSEvent? {
            guard e.window === window, e.hasPreciseScrollingDeltas else { return e }
            if e.phase.contains(.began) { sum = .zero; mine = nil; return e }
            if e.phase.contains(.changed) {
                let k: CGFloat = e.isDirectionInvertedFromDevice ? 1 : -1
                sum.width += e.scrollingDeltaX * k; sum.height += e.scrollingDeltaY * k
                let along = axis == .horizontal ? sum.width : sum.height, across = axis == .horizontal ? sum.height : sum.width
                if mine == nil, abs(along) + abs(across) > 5 { mine = along < 0 && abs(along) > abs(across) * 1.3 }
                if mine == true { moved(along); return nil }
                return e
            }
            // The list has to hear the end, or it would wait for it. Its own rolling on would be too much.
            if e.phase.contains(.ended) || e.phase.contains(.cancelled) { if mine == true { done() }; return e }
            if !e.momentumPhase.isEmpty, mine == true { return nil }
            return e
        }
    }
    func makeNSView(context: Context) -> Ear { Ear() }
    func updateNSView(_ v: Ear, context: Context) { (v.axis, v.moved, v.done) = (axis, moved, done) }
}

/// Knows whether a menu is open. The notch stays open meanwhile, although the pointer is in the menu and not in it.
final class MenuWatch {
    static let shared = MenuWatch()
    private(set) var open = false
    private init() {
        let c = NotificationCenter.default
        c.addObserver(forName: NSMenu.didBeginTrackingNotification, object: nil, queue: .main) { [weak self] _ in self?.open = true }
        c.addObserver(forName: NSMenu.didEndTrackingNotification, object: nil, queue: .main) { [weak self] _ in self?.open = false }
    }
}

// MARK: Sorting the tray

/// A file that's dragged out of the tray finds a new place as long as it hasn't left the notch. Once it has, it's like any other file.
final class Sorter: ObservableObject {
    static let shared = Sorter()
    /// The file whose place is kept free.
    @Published private(set) var lifted: URL?
    /// Where the files are in the window.
    var spots: [URL: CGRect] = [:]
    private(set) var on = false
    private var taken: [URL] = [], since = Date.distantPast

    func begin(_ files: [URL]) { taken = files; since = Date() }
    /// Whether what's coming over the notch has just been taken out of the tray.
    func enter(_ now: Date = Date()) -> Bool {
        on = !taken.isEmpty && now.timeIntervalSince(since) < 1
        if on, taken.count == 1 { withAnimation(.easeOut(duration: 0.12)) { lifted = taken[0] } }
        return on
    }
    func over(_ p: CGPoint, _ shelf: Shelf) {
        guard let u = lifted, let to = shelf.files.first(where: { spots[$0]?.contains(p) == true }), to != u else { return }
        withAnimation(.hand(22, 0.85)) { shelf.move(u, to: to) }
    }
    @discardableResult func leave() -> Bool {
        guard on else { return false }
        on = false; taken = []
        withAnimation(.hand(24, 0.8)) { lifted = nil }
        return true
    }
}
/// Tells the sorter where a file is.
struct Placed: ViewModifier {
    let file: URL
    func body(content: Content) -> some View {
        content.background { GeometryReader { g in
            let f = g.frame(in: .global)
            Color.clear.onAppear { Sorter.shared.spots[file] = f }.onChange(of: f) { _, n in Sorter.shared.spots[file] = n }.onDisappear { Sorter.shared.spots[file] = nil }
        } }
    }
}

// MARK: Several files

/// Up to three files on each other, a little turned. Pointing spreads them.
struct FileStack: View {
    var files: [URL], spread: Bool, size: CGFloat = 44
    static func turn(_ i: Int) -> Double { [0, -5, 5][i % 3] }
    static func x(_ i: Int, of n: Int, _ spread: Bool) -> CGFloat { !spread || n < 2 ? 0 : n == 2 ? (i == 0 ? -14 : 14) : [0, -28, 28][i % 3] }
    var body: some View {
        let l = Array(files.prefix(3))
        ZStack {
            ForEach(Array(l.enumerated()), id: \.element) { i, u in
                Image(nsImage: NSWorkspace.shared.icon(forFile: u.path)).resizable().interpolation(.high).frame(width: size, height: size).shadow(color: .black.opacity(0.3), radius: 2, y: 1)
                    .rotationEffect(.degrees(Self.turn(i))).offset(x: Self.x(i, of: l.count, spread)).zIndex(Double(-i))
            }
        }.frame(height: size).animation(.hand(22, 0.85), value: spread)
    }
}

/// Lets all files of the tray be dragged out at once. They're copied where they land, the files here stay.
struct AllGrip: NSViewRepresentable {
    var files: [URL]
    final class Grip: NSView, NSDraggingSource {
        var files: [URL] = []
        private var busy = false
        override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true }
        override func mouseDown(with e: NSEvent) { busy = false }
        override func mouseDragged(with e: NSEvent) {
            guard !busy, !files.isEmpty else { return }
            busy = true; Sorter.shared.begin(files)
            let p = convert(e.locationInWindow, from: nil)
            let l: [NSDraggingItem] = files.enumerated().map { i, u in
                let d = NSDraggingItem(pasteboardWriter: u as NSURL), n = CGFloat(min(i, 3))
                d.setDraggingFrame(NSRect(x: p.x - 22 + n * 5, y: p.y - 22 - n * 5, width: 44, height: 44), contents: NSWorkspace.shared.icon(forFile: u.path))
                return d
            }
            beginDraggingSession(with: l, event: e, source: self).animatesToStartingPositionsOnCancelOrFail = true
        }
        func draggingSession(_ s: NSDraggingSession, sourceOperationMaskFor c: NSDraggingContext) -> NSDragOperation { .copy }
    }
    func makeNSView(context: Context) -> Grip { Grip() }
    func updateNSView(_ v: Grip, context: Context) { v.files = files }
}

// MARK: Several notifications

/// The notifications that came just before the one in front.
enum Pile {
    /// So many are kept behind the first one.
    static let most = 4, row: CGFloat = 52, foot: CGFloat = 38
    /// Only what somebody sent, or a reminder. Anything else takes the place of what was there.
    static func takes(_ p: Pop) -> Bool { p.kind == .card && (p.app != nil || p.symbol == "bell.fill") }
    /// What's behind once `new` is in front.
    static func behind(_ old: Pop?, _ pile: [Pop], _ new: Pop) -> [Pop] {
        guard let old, takes(old), takes(new) else { return [] }
        return Array((old.key == new.key ? pile : [old] + pile.filter { $0.key != old.key }).filter { $0.key != new.key }.prefix(most))
    }
    /// How much lower the notch gets when they are spread.
    static func height(_ n: Int) -> CGFloat { n == 0 ? 0 : CGFloat(n) * row + foot }
}
extension Pop {
    /// The same words from the same app are the same notification.
    var key: String { [from, symbol, left, right].joined(separator: "\n") }
}
extension NotchState {
    var spread: Bool { hover && !pile.isEmpty }
    /// Folds them together, and then they go.
    func clearPile() {
        hush = true
        withAnimation(.hand(20, 0.9)) { hover = false }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.2) { [weak self] in withAnimation(.close) { self?.pop = nil } }
    }
}
