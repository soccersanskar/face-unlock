import AppKit
import SwiftUI

/// What the pointer does with the dock on one screen.
final class DockHand: ObservableObject {
    @Published var row = DockRow()
    /// Where the pointer is along the dock, and how much it counts: it comes and goes softly, but in between the icons follow without delay.
    @Published var at: CGFloat? { didSet { if let at { last = at } } }
    /// Where it was before it left.
    private(set) var last: CGFloat = 0
    @Published var much: CGFloat = 0
    @Published var over: String?
    @Published var down: String?
    /// The app that's being dragged, where, and whether it would be taken out.
    @Published var held: String?
    @Published var spot = CGPoint.zero
    @Published var far = false
    /// What happens with the files over it.
    @Published var note: String?
    @Published var out = false
    var side = 0
}

/// The dock on one screen: a window that only shows, and one without anything to see that takes the clicks. So everything
/// around the dock stays free for what's behind it.
final class DockScreen {
    var on: NSScreen
    let keeper: DockKeeper, hand = DockHand()
    private let art = DockPanel(), ear = DockPanel()
    private var listener: DockEar!, going: DispatchWorkItem?, gone = false
    /// Something is open that belongs to it, so it doesn't go away.
    private var busy = false

    init(_ s: NSScreen, _ k: DockKeeper) {
        (on, keeper) = (s, k)
        art.ignoresMouseEvents = true
        // Said out loud, macOS also hands over the clicks where there's nothing to see.
        ear.ignoresMouseEvents = false; ear.backgroundColor = NSColor.black.withAlphaComponent(0.005)
        ear.level = NSWindow.Level(rawValue: art.level.rawValue + 1)
        listener = DockEar(self); ear.contentView = listener
        if let s = k.state { art.contentView = HostView(rootView: DockFace(keeper: k, hand: hand, music: s.music, battery: s.battery, controls: s.controls)) }
    }

    // MARK: Where it is

    private var k: CGFloat { hand.row.k }
    private var upright: Bool { hand.side != 0 }
    /// How deep the window is, with room for a grown icon and its name.
    private var deep: CGFloat { upright ? 360 : DockRow.edge + 74 * k + 110 }
    private func band(_ from: CGFloat, _ to: CGFloat, _ long: CGFloat) -> NSRect {
        let f = on.frame
        switch hand.side {
        case 1: return NSRect(x: f.minX + from, y: f.midY - long / 2, width: to - from, height: long)
        case 2: return NSRect(x: f.maxX - to, y: f.midY - long / 2, width: to - from, height: long)
        default: return NSRect(x: f.midX - long / 2, y: f.minY + from, width: long, height: to - from)
        }
    }
    func fit() {
        guard !gone else { return }
        hand.side = keeper.book.side
        let r = Self.row(keeper, on, upright), first = hand.row.cells.isEmpty
        if r != hand.row { if first { hand.row = r } else { withAnimation(.open) { hand.row = r } } }
        let room = upright ? on.frame.height : on.frame.width
        // An even number, so that its middle is the screen's.
        let long = min(room, (r.total / 2).rounded(.up) * 2 + 160), f = band(0, deep, long)
        if art.frame != f { art.setFrame(f, display: true) }
        listen()
    }
    /// Everything it has, a little smaller when the screen isn't large enough.
    private static func row(_ keeper: DockKeeper, _ s: NSScreen, _ upright: Bool) -> DockRow {
        let room = (upright ? s.frame.height : s.frame.width) - 100, k = CGFloat(keeper.book.size) / 100
        func make(_ k: CGFloat) -> DockRow { DockRow(apps: keeper.apps.map(\.id), folders: keeper.folders.map(\.id), parts: DockParts.sizes(keeper, upright, k), k: k) }
        let r = make(k)
        return r.total <= room ? r : make(max(0.4, k * room / r.total))
    }
    /// The part of the screen that listens: the dock down to the edge, taller while the icons are large, or only the edge while it's away.
    private func listen() {
        let near = hand.at != nil || hand.held != nil
        let f = band(0, !hand.out ? 2 : DockRow.edge + (near ? 88 : 74) * k, hand.row.total)
        if ear.frame != f { ear.setFrame(f, display: false) }
    }

    func come() {
        art.orderFrontRegardless(); ear.orderFrontRegardless()
        if keeper.book.hides { listen(); art.orderOut(nil) } else { DispatchQueue.main.async { [weak self] in self?.show(true) } }
    }
    func leave(now: Bool) {
        gone = true; going?.cancel(); ear.orderOut(nil)
        withAnimation(.close) { hand.out = false }
        DispatchQueue.main.asyncAfter(deadline: .now() + (now ? 0 : 0.4)) { [art] in art.orderOut(nil) }
    }
    private func show(_ yes: Bool) {
        guard !gone, hand.out != yes else { return }
        if yes { art.orderFrontRegardless() }
        withAnimation(yes ? .open : .close) { hand.out = yes }
        listen()
        // Out of sight nothing of it is drawn.
        if !yes { DispatchQueue.main.asyncAfter(deadline: .now() + 0.45) { [weak self] in if let s = self, !s.hand.out { s.art.orderOut(nil) } } }
    }
    /// Whether it should go away by itself, or be there again after the setting changed.
    func rest() {
        going?.cancel()
        if !keeper.book.hides { show(true); return }
        guard hand.out, hand.at == nil, hand.held == nil, !busy else { return }
        let w = DispatchWorkItem { [weak self] in
            // While the windows of an app are shown it stays, and they ask again when they go.
            guard let self, self.keeper.book.hides, self.hand.at == nil, !self.busy, !DockPeek.shared.here(self) else { return }
            self.show(false)
        }
        going = w; DispatchQueue.main.asyncAfter(deadline: .now() + 0.45, execute: w)
    }

    // MARK: The pointer

    /// Along the dock from its beginning, and how far from the edge.
    var place: CGPoint {
        let m = NSEvent.mouseLocation, f = on.frame
        switch hand.side {
        case 1: return CGPoint(x: f.midY + hand.row.total / 2 - m.y, y: m.x - f.minX)
        case 2: return CGPoint(x: f.midY + hand.row.total / 2 - m.y, y: f.maxX - m.x)
        default: return CGPoint(x: m.x - f.midX + hand.row.total / 2, y: m.y - f.minY)
        }
    }
    func move() {
        guard !gone, hand.held == nil else { return }
        going?.cancel()
        if !hand.out {
            // Only brushing along the edge doesn't bring it.
            let w = DispatchWorkItem { [weak self] in guard let self, self.ear.frame.insetBy(dx: -1, dy: -1).contains(NSEvent.mouseLocation) else { return }; self.show(true); self.move() }
            going = w; DispatchQueue.main.asyncAfter(deadline: .now() + 0.12, execute: w)
            return
        }
        let p = place, came = hand.at == nil
        hand.at = p.x
        if came || hand.much == 0 { withAnimation(.easeOut(duration: 0.12)) { hand.much = 1 }; listen(); keeper.ask() }
        point(hand.row.hit(p.x)?.id)
    }
    private func point(_ id: String?) {
        guard id != hand.over else { return }
        hand.over = id
        if let id, hand.note == nil, let i = keeper.item(id), i.kind == .app, i.open, keeper.book.previews { DockPeek.shared.point(i, self) } else { DockPeek.shared.away() }
    }
    func left() {
        // Its own change of size isn't the pointer leaving.
        if hand.held != nil || ear.frame.insetBy(dx: -1, dy: -1).contains(NSEvent.mouseLocation) { return }
        still()
    }
    private func still() {
        withAnimation(.easeOut(duration: 0.16)) { hand.much = 0 }
        hand.at = nil; hand.over = nil; hand.down = nil; hand.note = nil
        listen(); DockPeek.shared.away(); rest()
    }
    /// The middle of an app on the screen, for its windows.
    func middle(_ id: String) -> CGPoint? {
        guard let c = hand.row.cells.first(where: { $0.id == id }) else { return nil }
        let f = on.frame, a = c.at + c.long / 2 - hand.row.total / 2, over = DockRow.edge + 84 * k + 12
        switch hand.side {
        case 1: return CGPoint(x: f.minX + over, y: f.midY - a)
        case 2: return CGPoint(x: f.maxX - over, y: f.midY - a)
        default: return CGPoint(x: f.midX + a, y: f.minY + over)
        }
    }

    // MARK: Clicks

    private var from = CGPoint.zero
    func press() { from = place; hand.down = hand.row.hit(from.x)?.id }
    func release() {
        let id = hand.down
        hand.down = nil
        if hand.held != nil { drop(); return }
        guard let id, id == hand.row.hit(place.x)?.id else { return }
        if let i = keeper.item(id) { keeper.press(i); return }
        guard let s = keeper.state else { return }
        switch id {
        case DockRow.song: s.music.toggle()
        case DockRow.time: App.shared?.notch.toggle(s.has(.calendar) ? .calendar : .home)
        default: App.shared?.notch.toggle(.controls)
        }
    }
    func drag() {
        let p = place
        if hand.held == nil {
            guard let id = hand.down, hypot(p.x - from.x, p.y - from.y) > 5, let i = keeper.item(id), i.kind == .app, i.id != DockItem.finder else { return }
            DockPeek.shared.close(); hand.over = nil
            hand.spot = p; hand.at = nil
            withAnimation(.small) { hand.held = id; hand.much = 0 }
        }
        hand.spot = p
        let far = p.y > DockRow.edge + 74 * k + 40
        if far != hand.far { withAnimation(.small) { hand.far = far } }
        if !far, let id = hand.held, let c = hand.row.hit(p.x), c.id != id, keeper.item(c.id)?.kind == .app {
            // Only past its middle, or two of them would change places for ever.
            let mine = hand.row.cells.first { $0.id == id }?.at ?? 0, mid = c.at + c.long / 2
            if mine < c.at ? p.x > mid : p.x < mid { keeper.move(id, to: c.id) }
        }
    }
    private func drop() {
        if hand.far, let id = hand.held, let i = keeper.item(id) { keeper.keep(i, false) }
        withAnimation(.small) { hand.held = nil; hand.far = false }
        if ear.frame.contains(NSEvent.mouseLocation) { move() } else { still() }
    }

    // MARK: Files

    /// What would happen with them here, and doing it.
    func files(_ l: [URL], go: Bool) -> NSDragOperation {
        guard hand.out else { move(); return [] }
        let apps = l.filter { $0.pathExtension == "app" }, cell = hand.row.hit(place.x), i = cell.flatMap { keeper.item($0.id) }
        var note: String?, how: NSDragOperation = []
        if i?.kind == .trash { note = "Move to Trash"; how = .delete; if go { keeper.trash(l) } }
        else if !apps.isEmpty, apps.count == l.count {
            note = "Keep in the dock"; how = .link
            if go { let next = hand.row.cells.first { $0.grows && $0.at + $0.long / 2 > place.x }?.id; keeper.add(apps, before: next) }
        } else if let i, i.kind == .app, !l.isEmpty { note = "Open with \(i.name)"; how = .generic; if go { keeper.open(i, l) } }
        if hand.note != note { hand.note = note }
        if go { hand.note = nil } else { move() }
        return how
    }
    func filesLeft() { hand.note = nil; left() }

    // MARK: The menu

    func menu(_ view: NSView) {
        let id = hand.row.hit(place.x)?.id, i = id.flatMap { keeper.item($0) }, m = NSMenu()
        m.autoenablesItems = false
        func add(_ t: String, on: Bool = false, _ go: @escaping () -> Void) { m.addItem(DockChoice(t, on, go)) }
        let k = keeper
        if let i {
            switch i.kind {
            case .app:
                let l = i.open ? DockWindows.named(i.pids) : []
                for w in l.prefix(12) { add(w.title) { DockWindows.raise(w, i) } }
                if !l.isEmpty { m.addItem(.separator()) }
                if i.id != DockItem.finder { add("Keep in dock", on: i.kept) { k.keep(i, !i.kept) } }
                if !i.path.isEmpty { add("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: i.path)]) } }
                m.addItem(.separator())
                if i.open {
                    add("Hide") { k.hide(i) }
                    if i.id != DockItem.finder { add("Quit") { k.quit(i) } }
                } else { add("Open") { k.open(i) } }
            case .folder:
                add("Open") { k.press(i) }
                add("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: i.path)]) }
                m.addItem(.separator()); add("Remove from the dock") { k.keep(i, false) }
            case .trash: add("Open") { k.press(i) }
            }
        } else if id == DockRow.song, let s = k.state?.music {
            add(s.track?.playing == true ? "Pause" : "Play") { s.toggle() }; add("Next") { s.next() }; add("Previous") { s.previous() }
            m.addItem(.separator()); add("Open the player") { s.openPlayer() }
        } else {
            add("Hide by itself", on: k.book.hides) { k.change { $0.hides.toggle() } }
            for (n, t) in ["At the bottom", "At the left", "At the right"].enumerated() { add(t, on: k.book.side == n) { k.change { $0.side = n } } }
            m.addItem(.separator())
            add("Settings\u{2026}") { k.state?.openSettings() }
            add("Back to Apple's Dock") { k.on = false }
        }
        DockPeek.shared.close(now: true); going?.cancel()
        busy = true
        // Beside the dock, not over it.
        let p = view.convert(view.window?.convertPoint(fromScreen: NSEvent.mouseLocation) ?? .zero, from: nil), z = m.size
        let at: NSPoint = hand.side == 1 ? NSPoint(x: view.bounds.maxX + 6, y: p.y + z.height / 2) : hand.side == 2 ? NSPoint(x: view.bounds.minX - z.width - 6, y: p.y + z.height / 2) : NSPoint(x: p.x - z.width / 2, y: view.bounds.maxY + z.height + 6)
        m.popUp(positioning: nil, at: at, in: view)
        busy = false
        if !gone { if ear.frame.contains(NSEvent.mouseLocation) { move() } else { still() } }
    }
}

/// A line of the menu that does something.
private final class DockChoice: NSMenuItem {
    private let go: () -> Void
    init(_ t: String, _ on: Bool, _ go: @escaping () -> Void) { self.go = go; super.init(title: t, action: #selector(DockChoice.run), keyEquivalent: ""); target = self; state = on ? .on : .off }
    @available(*, unavailable) required init(coder: NSCoder) { fatalError("not from a file") }
    // After the menu is closed, because some of this takes the dock away.
    @objc private func run() { DispatchQueue.main.async(execute: go) }
}

/// Over all windows and above Apple's Dock, but not over apps that fill the whole screen.
final class DockPanel: NSPanel {
    init() {
        super.init(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false; backgroundColor = .clear; hasShadow = false; isMovable = false; isReleasedWhenClosed = false; hidesOnDeactivate = false; animationBehavior = .none
        level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.dockWindow)) + 1)
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle, .fullScreenNone]
        appearance = NSAppearance(named: .darkAqua)
    }
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
    override func constrainFrameRect(_ r: NSRect, to s: NSScreen?) -> NSRect { r }
}

/// Hears the pointer. macOS wakes it only when there is one, so there's nothing to do in between.
private final class DockEar: NSView {
    private weak var dock: DockScreen?
    init(_ d: DockScreen) { dock = d; super.init(frame: .zero); registerForDraggedTypes([.fileURL]) }
    @available(*, unavailable) required init?(coder: NSCoder) { nil }
    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if trackingAreas.isEmpty { addTrackingArea(NSTrackingArea(rect: .zero, options: [.mouseEnteredAndExited, .mouseMoved, .activeAlways, .inVisibleRect], owner: self, userInfo: nil)) }
    }
    override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true }
    override func isAccessibilityElement() -> Bool { false }
    override func mouseEntered(with e: NSEvent) { dock?.move() }
    override func mouseMoved(with e: NSEvent) { dock?.move() }
    override func mouseExited(with e: NSEvent) { dock?.left() }
    override func mouseDown(with e: NSEvent) { if e.modifierFlags.contains(.control) { dock?.menu(self) } else { dock?.press() } }
    override func mouseDragged(with e: NSEvent) { dock?.drag() }
    override func mouseUp(with e: NSEvent) { dock?.release() }
    override func rightMouseDown(with e: NSEvent) { dock?.menu(self) }

    private func files(_ i: NSDraggingInfo) -> [URL] { i.draggingPasteboard.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL] ?? [] }
    override func draggingEntered(_ i: NSDraggingInfo) -> NSDragOperation { allowed(dock?.files(files(i), go: false) ?? [], i) }
    override func draggingUpdated(_ i: NSDraggingInfo) -> NSDragOperation { allowed(dock?.files(files(i), go: false) ?? [], i) }
    override func draggingExited(_ i: NSDraggingInfo?) { dock?.filesLeft() }
    override func performDragOperation(_ i: NSDraggingInfo) -> Bool { !(dock?.files(files(i), go: true) ?? []).isEmpty }
    override func concludeDragOperation(_ i: NSDraggingInfo?) { dock?.filesLeft() }
    /// Whoever is dragging says what they allow. Nearly all of them allow something that fits.
    private func allowed(_ want: NSDragOperation, _ i: NSDraggingInfo) -> NSDragOperation {
        let can = i.draggingSourceOperationMask
        if want.isEmpty || !can.intersection(want).isEmpty { return want }
        return can.contains(.generic) ? .generic : can.contains(.copy) ? .copy : can.contains(.link) ? .link : []
    }
}

// MARK: What it looks like

/// The parts at the right, and how much room they need.
enum DockParts {
    static func sizes(_ keeper: DockKeeper, _ upright: Bool, _ k: CGFloat) -> [(String, CGFloat)] {
        guard let s = keeper.state else { return [] }
        return sizes(keeper.book, s.music.track, s.battery.power != nil, s.style, upright, k)
    }
    static func sizes(_ b: DockBook, _ track: Track?, _ battery: Bool, _ look: Style, _ upright: Bool, _ k: CGFloat) -> [(String, CGFloat)] {
        var l: [(String, CGFloat)] = []
        if b.song, let t = track { l.append((DockRow.song, upright ? 40 * k : (50 + words(t)) * k)) }
        if b.signs { l.append((DockRow.signs, (battery ? 84 : 54) * k)) }
        if b.time { l.append((DockRow.time, upright ? 34 * k : (max(Letters.wide("88:88", 13, .semibold), Letters.wide("88/88", 11.5, .regular)) + 2) * k)) }
        return l
    }
    static func words(_ t: Track) -> CGFloat { min(118, max(Letters.wide(t.title, 13, .semibold), Letters.wide(t.artist, 11.5, .regular)) + 2) }
    /// The battery as a symbol of macOS.
    static func battery(_ p: Power) -> String { p.charging ? "battery.100percent.bolt" : "battery.\([0, 25, 50, 75, 100].min { abs($0 - p.percent) < abs($1 - p.percent) } ?? 100)percent" }
}

struct DockFace: View {
    @ObservedObject var keeper: DockKeeper
    @ObservedObject var hand: DockHand
    @ObservedObject var music: Music
    @ObservedObject var battery: Battery
    @ObservedObject var controls: Controls
    @ObservedObject private var modes = Modes.shared
    @ObservedObject private var peek = DockPeek.shared
    var body: some View {
        GeometryReader { g in
            DockShelf(much: hand.much, size: g.size, keeper: keeper, hand: hand, music: music, battery: battery, controls: controls, look: modes.style, peeking: peek.item?.id)
        }
        .environment(\.style, modes.style).environment(\.colorScheme, .dark)
    }
}

/// Draws the row. How much the pointer counts moves softly, and where it is counts at once.
private struct DockShelf: View, Animatable {
    var much: CGFloat
    var size: CGSize
    @ObservedObject var keeper: DockKeeper
    @ObservedObject var hand: DockHand
    @ObservedObject var music: Music
    @ObservedObject var battery: Battery
    @ObservedObject var controls: Controls
    var look: Style, peeking: String?
    var animatableData: CGFloat { get { much } set { much = newValue } }

    private var side: Int { hand.side }
    private var k: CGFloat { hand.row.k }
    private var dim: Color { .white.opacity(look.surface.drawn.isGlass ? 0.77 : 0.62) }
    /// From along the dock and away from the edge to a point in the window.
    private func point(_ along: CGFloat, _ away: CGFloat) -> CGPoint {
        let a = along - hand.row.total / 2 + (side == 0 ? size.width : size.height) / 2, e = DockRow.edge + away
        switch side { case 1: return CGPoint(x: e, y: a); case 2: return CGPoint(x: size.width - e, y: a); default: return CGPoint(x: a, y: size.height - e) }
    }

    var body: some View {
        // The place of a pointer that has left stays until everything is small again.
        let s = hand.row.spread(hand.at ?? hand.last, much), ids = hand.row.cells.map(\.id)
        ZStack(alignment: .topLeading) {
            ground(s.from, s.to)
            ForEach(Array(hand.row.cells.enumerated()), id: \.element.id) { n, c in cell(c, s.spots[n]) }
            label(s.spots)
        }
        .frame(width: size.width, height: size.height, alignment: .topLeading)
        .animation(.open, value: ids)
        .offset(hidden).opacity(hand.out ? 1 : 0)
    }
    private var hidden: CGSize {
        let d = hand.out ? 0 : DockRow.edge + 100 * k
        return side == 1 ? CGSize(width: -d, height: 0) : side == 2 ? CGSize(width: d, height: 0) : CGSize(width: 0, height: d)
    }
    private func ground(_ from: CGFloat, _ to: CGFloat) -> some View {
        let long = max(1, to - from), tall = DockRow.tall * k
        return Color.clear.frame(width: side == 0 ? long : tall, height: side == 0 ? tall : long)
            .ground(look.surface, corner: DockRow.corner * k, song: music.track != nil && music.cover != nil ? music.tints : nil)
            .position(point((from + to) / 2, tall / 2))
    }

    @ViewBuilder private func cell(_ c: DockRow.Cell, _ s: DockRow.Spot) -> some View {
        let mid = s.at + c.long * s.scale / 2, half = DockRow.tall * k / 2
        if c.id.hasPrefix("|line") {
            Rectangle().fill(.white.opacity(0.16)).frame(width: side == 0 ? 1 : 38 * k, height: side == 0 ? 38 * k : 1).position(point(mid, half)).transition(.opacity)
        } else if c.id == DockRow.song { if let t = music.track { song(t).position(point(mid, half)).transition(.opacity) } }
        else if c.id == DockRow.signs { signs.position(point(mid, half)).transition(.opacity) }
        else if c.id == DockRow.time { DockTime(look: look, k: k, upright: side != 0, dim: dim).frame(width: side == 0 ? c.long : nil, alignment: .trailing).position(point(mid, half)).transition(.opacity) }
        else if let i = keeper.item(c.id) { icon(i, c, s, mid) }
    }

    @ViewBuilder private func icon(_ i: DockItem, _ c: DockRow.Cell, _ s: DockRow.Spot, _ mid: CGFloat) -> some View {
        let held = hand.held == i.id, wide = c.long * (held ? 1.12 : s.scale), away = held ? hand.spot.y - DockRow.edge : DockRow.pad * k + wide / 2
        let to = point(held ? hand.spot.x : mid, away)
        if i.open, !held { Circle().fill(.white.opacity(0.9)).frame(width: 4 * k, height: 4 * k).position(point(mid, 5 * k)).transition(.opacity) }
        DockIcon(item: i, image: keeper.icons[i.kind == .trash && keeper.trashFull ? "trash full" : i.id], wide: wide, badge: keeper.book.badges ? keeper.badges[i.id] : nil,
                 down: hand.down == i.id && !held, hops: keeper.opening.contains(i.id), side: side, high: 22 * k) { keeper.press(i) }
            .opacity(held && hand.far ? 0.6 : 1).shadow(color: .black.opacity(held ? 0.45 : 0), radius: 10, y: 4)
            .position(to).zIndex(held ? 2 : 1).transition(.opacity)
    }

    /// The name above the icon, or what happens with the files there.
    @ViewBuilder private func label(_ spots: [DockRow.Spot]) -> some View {
        let id = hand.held ?? hand.over
        if let id, let n = hand.row.cells.firstIndex(where: { $0.id == id }), let i = keeper.item(id), let t = words(i) {
            let big: CGFloat = DockRow.icon * k * spots[n].scale, wide: CGFloat = min(230, Letters.wide(t, 12.5, .semibold) + 24)
            let along: CGFloat = hand.held == nil ? spots[n].at + big / 2 : hand.spot.x, over: CGFloat = hand.held == nil ? DockRow.pad * k + big : hand.spot.y - DockRow.edge + 28 * k
            Text(t).font(Letters.face(12.5, .semibold)).foregroundStyle(.white).lineLimit(1).truncationMode(.middle).padding(.horizontal, 12).frame(width: wide, height: 26)
                .background { Capsule().fill(Color(red: 0.09, green: 0.09, blue: 0.12).opacity(0.86)) }.overlay { Capsule().strokeBorder(.white.opacity(0.2), lineWidth: 0.5) }
                .position(point(along, over + 12 + (side == 0 ? 13 : wide / 2)))
                .zIndex(3).allowsHitTesting(false).accessibilityHidden(true)
        }
    }
    private func words(_ i: DockItem) -> String? {
        if hand.held != nil { return hand.far && i.kept ? "Remove" : nil }
        if let n = hand.note { return n }
        return keeper.book.names && peeking != i.id ? i.name : nil
    }

    // The parts at the right

    private func song(_ t: Track) -> some View {
        HStack(spacing: 10 * k) {
            Cover(image: music.cover, size: 40 * k, corner: 11 * k).scaleEffect(t.playing ? 1 : 0.88).brightness(t.playing ? 0 : -0.15).animation(.small, value: t.playing)
            if side == 0 {
                VStack(alignment: .leading, spacing: 1) {
                    Text(t.title).font(Letters.face(13 * k, .semibold)).foregroundStyle(.white)
                    Text(t.artist).font(Letters.face(11.5 * k)).foregroundStyle(dim)
                }.lineLimit(1).frame(width: DockParts.words(t) * k, alignment: .leading).turns(t.title + t.artist)
            }
        }
        .opacity(hand.down == DockRow.song ? 0.7 : 1)
        .accessibilityElement(children: .ignore).accessibilityLabel("\(t.title), \(t.artist)").accessibilityAddTraits(.isButton).accessibilityAction { music.toggle() }
    }
    private var signs: some View {
        let way = side == 0 ? AnyLayout(HStackLayout(spacing: 8 * k)) : AnyLayout(VStackLayout(spacing: 8 * k))
        return way {
            sign(controls.wifi == false ? "wifi.slash" : "wifi")
            sign(controls.muted || controls.volume == 0 ? "speaker.slash.fill" : controls.volume < 0.34 ? "speaker.wave.1.fill" : controls.volume < 0.67 ? "speaker.wave.2.fill" : "speaker.wave.3.fill")
            if let p = battery.power { sign(DockParts.battery(p)) }
        }
        .opacity(hand.down == DockRow.signs ? 0.6 : 1)
        .accessibilityElement(children: .ignore).accessibilityLabel("Wi-Fi, sound and battery").accessibilityAddTraits(.isButton).accessibilityAction { App.shared?.notch.toggle(.controls) }
    }
    private func sign(_ n: String) -> some View {
        Image(systemName: n).font(.system(size: 14.5 * k, weight: .medium)).foregroundStyle(.white).contentTransition(.symbolEffect(.replace)).frame(width: 22 * k, height: 22 * k).animation(.small, value: n)
    }
}

/// The time and the date. It changes once a minute, and only while the dock can be seen.
private struct DockTime: View {
    var look: Style, k: CGFloat, upright: Bool, dim: Color
    var body: some View {
        TimelineView(.everyMinute) { t in
            if upright {
                let p = DeskWords.parts(t.date, look.hours)
                VStack(spacing: -1) { Text(p.0).rolls(p.0); Text(p.1).foregroundStyle(dim).rolls(p.1) }.font(Letters.face(14 * k, .semibold)).monospacedDigit()
            } else {
                let now = Words.time(t.date, look), day = Words.date(t.date, 4)
                VStack(alignment: .trailing, spacing: 1) {
                    Text(now).font(Letters.face(13 * k, .semibold)).rolls(now)
                    Text(day).font(Letters.face(11.5 * k)).foregroundStyle(dim).rolls(day)
                }.monospacedDigit()
            }
        }.foregroundStyle(.white).lineLimit(1).fixedSize()
    }
}

/// One icon with its number. It hops while its app opens.
private struct DockIcon: View {
    var item: DockItem, image: CGImage?, wide: CGFloat, badge: String?, down: Bool, hops: Bool, side: Int, high: CGFloat, go: () -> Void
    var body: some View {
        Group {
            if hops, Animation.flows {
                TimelineView(.animation) { t in
                    let p = t.date.timeIntervalSinceReferenceDate.truncatingRemainder(dividingBy: 0.62) / 0.62, up = high * CGFloat(4 * p * (1 - p))
                    face.offset(x: side == 1 ? up : side == 2 ? -up : 0, y: side == 0 ? -up : 0)
                }
            } else { face }
        }
        .frame(width: wide, height: wide)
        .accessibilityElement(children: .ignore).accessibilityLabel(item.name + (badge.map { ", \($0)" } ?? "")).accessibilityValue(item.open ? "Open" : "").accessibilityAddTraits(.isButton).accessibilityAction { go() }
    }
    private var face: some View {
        ZStack(alignment: .topTrailing) {
            if let image { Image(decorative: image, scale: 1).resizable().interpolation(.high).brightness(down ? -0.22 : 0) }
            else { RoundedRectangle(cornerRadius: wide * 0.26, style: .continuous).fill(.white.opacity(0.1)) }
            if let badge {
                Text(badge).font(.system(size: wide * 0.24, weight: .semibold)).monospacedDigit().foregroundStyle(.white).padding(.horizontal, wide * 0.1).frame(minWidth: wide * 0.38).frame(height: wide * 0.38)
                    .background(Capsule().fill(Fill.blue)).fixedSize().offset(x: wide * 0.1, y: -wide * 0.1).transition(.scale.combined(with: .opacity))
            }
        }.frame(width: wide, height: wide).animation(.easeOut(duration: 0.1), value: down)
    }
}
