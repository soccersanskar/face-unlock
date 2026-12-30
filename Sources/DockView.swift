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
    /// Where they would land.
    @Published var mark: DockMark?
    @Published var out = false
    var side = 0
}

/// The dock on one screen: a window that only shows, and one without anything to see that takes the clicks. So everything
/// around the dock stays free for what's behind it.
final class DockScreen {
    var on: NSScreen
    let keeper: DockKeeper, hand = DockHand()
    private let art = DockPanel()
    /// One for each ground, so what's between them stays free too.
    private var ears: [DockPanel] = []
    private var going: DispatchWorkItem?, gone = false
    /// On its way out of hiding.
    private var coming: DispatchWorkItem?
    /// While it's away, this also watches for the pointer at the edge, in case the strip there doesn't hear it.
    private var scout: Any?
    /// A window reaches over its place.
    var covered = false { didSet { if covered != oldValue, !gone { rest() } } }
    private var shy: Bool { keeper.book.hides || covered }
    /// An app fills the whole screen. Then the pointer has to rest at the edge a little longer, as it may only be reaching
    /// for something of that app.
    var filled = false
    /// The part of the screen it takes.
    var ground: CGRect { band(0, m.edge + m.tall * k, hand.row.total) }

    init(_ s: NSScreen, _ k: DockKeeper) {
        (on, keeper) = (s, k)
        art.ignoresMouseEvents = true
        if let s = k.state { art.contentView = HostView(rootView: DockFace(keeper: k, hand: hand, music: s.music, battery: s.battery, controls: s.controls)) }
    }

    private func ear() -> DockPanel {
        let e = DockPanel()
        // Said out loud, macOS also hands over the clicks where there's nothing to see.
        e.ignoresMouseEvents = false; e.backgroundColor = NSColor.black.withAlphaComponent(0.005)
        e.level = NSWindow.Level(rawValue: art.level.rawValue + 1)
        e.contentView = DockEar(self)
        return e
    }
    private func search(_ on: Bool) {
        if !on { if let scout { NSEvent.removeMonitor(scout) }; scout = nil; return }
        guard scout == nil, !gone else { return }
        scout = NSEvent.addGlobalMonitorForEvents(matching: [.mouseMoved]) { [weak self] _ in if let self, self.hears(1) { self.move() } }
    }
    private func hears(_ grown: CGFloat = 0) -> Bool { let m = NSEvent.mouseLocation; return ears.contains { $0.frame.insetBy(dx: -grown, dy: -grown).contains(m) } }

    // MARK: Where it is

    private var k: CGFloat { hand.row.k }
    private var m: DockLook { hand.row.look }
    /// The middle of the screen. One at the side that goes from end to end leaves out the menu bar.
    private var midY: CGFloat { upright && DockLook.all[keeper.book.design].full ? (on.frame.minY + on.visibleFrame.maxY) / 2 : on.frame.midY }
    private var upright: Bool { hand.side != 0 }
    /// How deep the window is, with room for a grown icon and its name.
    private var deep: CGFloat { upright ? 360 : m.edge + 74 * k + 110 }
    private func band(_ from: CGFloat, _ to: CGFloat, _ long: CGFloat) -> NSRect {
        let f = on.frame
        switch hand.side {
        case 1: return NSRect(x: f.minX + from, y: midY - long / 2, width: to - from, height: long)
        case 2: return NSRect(x: f.maxX - to, y: midY - long / 2, width: to - from, height: long)
        default: return NSRect(x: f.midX - long / 2, y: f.minY + from, width: long, height: to - from)
        }
    }
    func fit() {
        guard !gone else { return }
        hand.side = keeper.book.edge
        let whole = DockLook.all[keeper.book.design].full, tall = whole ? on.visibleFrame.maxY - on.frame.minY : on.frame.height
        let r = DockRow.of(keeper.book, keeper.apps, keeper.folders, keeper.state?.music.track, keeper.state?.battery.power != nil, Modes.shared.style, upright, upright ? tall : on.frame.width), first = hand.row.cells.isEmpty
        if r != hand.row { if first { hand.row = r } else { withAnimation(.open) { hand.row = r } } }
        let room = upright ? on.frame.height : on.frame.width
        // An even number, so that its middle is the screen's.
        let long = min(room, (r.total / 2).rounded(.up) * 2 + 160), f = band(0, deep, long)
        if art.frame != f { art.setFrame(f, display: true) }
        listen()
    }
    /// The part of the screen that listens: the dock down to the edge, taller while the icons are large, or only the edge while it's away.
    private func listen() {
        let near = hand.at != nil || hand.held != nil, half = hand.row.total / 2
        let l = !hand.out ? [0...hand.row.total] : hand.row.plates
        while ears.count < l.count { ears.append(ear()) }
        for (n, e) in ears.enumerated() {
            guard n < l.count else { e.orderOut(nil); continue }
            // While icons are large, the ones at the ends reach past where the ground rests.
            let wider = hand.out && near && n == hand.row.main ? 1.2 * m.icon * m.grow * k : 0
            var f = band(0, !hand.out ? 2 : m.edge + (m.tall + (near && m.grow > 0 ? 14 : 0)) * k, l[n].upperBound - l[n].lowerBound + wider)
            let off = (l[n].lowerBound + l[n].upperBound) / 2 - half
            if upright { f.origin.y -= off } else { f.origin.x += off }
            if e.frame != f { e.setFrame(f, display: false) }
            if !gone, !e.isVisible { e.orderFrontRegardless() }
        }
    }

    func come() {
        art.orderFrontRegardless(); listen()
        if keeper.book.hides { art.orderOut(nil); search(true) } else { DispatchQueue.main.async { [weak self] in self?.show(true) } }
    }
    func leave(now: Bool) {
        gone = true; going?.cancel(); coming?.cancel(); coming = nil; search(false); ears.forEach { $0.orderOut(nil) }
        if DockPlayer.shared.here(self) { DockPlayer.shared.close() }
        if DockMenu.shared.here(self) { DockMenu.shared.close() }
        // The windows shown above it would stay when its screen is unplugged.
        if DockPeek.shared.here(self) { DockPeek.shared.close(now: true) }
        withAnimation(.close) { hand.out = false }
        DispatchQueue.main.asyncAfter(deadline: .now() + (now ? 0 : 0.4)) { [art] in art.orderOut(nil) }
    }
    private func show(_ yes: Bool) {
        guard !gone, hand.out != yes else { return }
        if yes { art.orderFrontRegardless() }
        withAnimation(yes ? .open : .close) { hand.out = yes }
        listen(); search(!yes); keeper.measure()
        // Out of sight nothing of it is drawn.
        if !yes { DispatchQueue.main.asyncAfter(deadline: .now() + 0.45) { [weak self] in if let s = self, !s.hand.out { s.art.orderOut(nil) } } }
    }
    /// Whether it should go away by itself, or be there again after the setting changed.
    func rest() {
        going?.cancel()
        if !shy { show(true); return }
        guard hand.out, hand.at == nil, hand.held == nil, !DockPlayer.shared.here(self), !DockMenu.shared.here(self) else { return }
        let w = DispatchWorkItem { [weak self] in
            // While the windows of an app are shown it stays, and they ask again when they go.
            guard let self, self.shy, self.hand.at == nil, !DockPeek.shared.here(self), !DockPlayer.shared.here(self), !DockMenu.shared.here(self) else { return }
            self.show(false)
        }
        going = w; DispatchQueue.main.asyncAfter(deadline: .now() + 0.45, execute: w)
    }

    // MARK: The pointer

    /// Along the dock from its beginning, and how far from the edge.
    var place: CGPoint {
        let m = NSEvent.mouseLocation, f = on.frame
        switch hand.side {
        case 1: return CGPoint(x: midY + hand.row.total / 2 - m.y, y: m.x - f.minX)
        case 2: return CGPoint(x: midY + hand.row.total / 2 - m.y, y: f.maxX - m.x)
        default: return CGPoint(x: m.x - f.midX + hand.row.total / 2, y: m.y - f.minY)
        }
    }
    func move() {
        guard !gone, hand.held == nil || !hand.out else { return }
        going?.cancel()
        if !hand.out {
            // Only brushing along the edge doesn't bring it. Moving on along the edge doesn't start the wait anew.
            guard coming == nil else { return }
            let w = DispatchWorkItem { [weak self] in
                guard let self else { return }
                self.coming = nil
                guard self.hears(1) else { return }
                // A drag that lost its end mustn't keep it away.
                self.hand.held = nil; self.show(true); self.move()
            }
            coming = w; DispatchQueue.main.asyncAfter(deadline: .now() + (filled ? 0.5 : 0.12), execute: w)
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
        if let id, hand.note == nil, !DockMenu.shared.here(self), let i = keeper.item(id), i.kind == .app, i.open, keeper.book.previews { DockPeek.shared.point(i, self) } else { DockPeek.shared.away() }
    }
    func left() {
        // Its own change of size isn't the pointer leaving.
        if hand.held != nil || hears(1) { return }
        still()
    }
    private func still() {
        withAnimation(.easeOut(duration: 0.16)) { hand.much = 0 }
        hand.at = nil; hand.over = nil; hand.down = nil; hand.note = nil; hand.mark = nil
        listen(); DockPeek.shared.away(); rest()
    }
    /// The middle of an app on the screen, for its windows.
    func middle(_ id: String) -> CGPoint? {
        guard let c = hand.row.cells.first(where: { $0.id == id }) else { return nil }
        let f = on.frame, a = c.at + c.long / 2 - hand.row.total / 2, over = m.edge + (m.pad + m.icon * (1 + DockRow.more(0) * m.grow)) * k + 12
        switch hand.side {
        case 1: return CGPoint(x: f.minX + over, y: midY - a)
        case 2: return CGPoint(x: f.maxX - over, y: midY - a)
        default: return CGPoint(x: f.midX + a, y: f.minY + over)
        }
    }

    // MARK: Clicks

    private var from = CGPoint.zero
    func press() { DockMenu.shared.close(); from = place; hand.down = hand.row.hit(from.x)?.id }
    func release() {
        let id = hand.down
        hand.down = nil
        if hand.held != nil { drop(); return }
        guard let id, id == hand.row.hit(place.x)?.id else { return }
        if id != DockRow.song { DockPlayer.shared.close() }
        if let i = keeper.item(id) { keeper.press(i); return }
        guard let s = keeper.state else { return }
        switch id {
        case DockRow.song: DockPeek.shared.close(now: true); DockPlayer.shared.toggle(self)
        case DockRow.search: App.shared?.notch.toggle(.search)
        case DockRow.bell: if !DockBell.press() { s.did("The notifications didn't open", bad: true) }
        case DockRow.time, DockRow.clock: App.shared?.notch.toggle(s.has(.calendar) ? .calendar : .home)
        case DockRow.rings, DockRow.net, DockRow.disk: App.shared?.notch.toggle(s.has(.health) ? .health : .home)
        default: App.shared?.notch.toggle(.controls)
        }
    }
    func drag() {
        let p = place
        if hand.held == nil {
            guard let id = hand.down, hypot(p.x - from.x, p.y - from.y) > 5, let i = keeper.item(id), i.kind == .app else { return }
            DockPeek.shared.close(); hand.over = nil
            hand.spot = p; hand.at = nil
            withAnimation(.small) { hand.held = id; hand.much = 0 }
        }
        hand.spot = p
        let far = p.y > m.edge + m.tall * k + 40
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
        if hears() { move() } else { still() }
    }

    // MARK: Files

    /// What would happen with them here, and doing it.
    func files(_ l: [URL], go: Bool) -> NSDragOperation {
        guard hand.out else { move(); return [] }
        let apps = l.filter { $0.pathExtension == "app" }, cell = hand.row.hit(place.x), i = cell.flatMap { keeper.item($0.id) }
        var note: String?, mark: DockMark?, how: NSDragOperation = []
        let folders = l.filter { u in var d: ObjCBool = false; return u.pathExtension != "app" && FileManager.default.fileExists(atPath: u.path, isDirectory: &d) && d.boolValue }
        if i?.kind == .trash { note = "Move to Trash"; how = .delete; if go { keeper.trash(l) } }
        else if !apps.isEmpty, apps.count == l.count {
            note = "Keep in the dock"; how = .link
            let to = hand.row.landing(place.x, keeper.apps.filter { $0.kept && $0.id != DockItem.finder }.map(\.id))
            mark = to.mark
            if go { keeper.add(apps, before: to.before) }
        } else if !folders.isEmpty, folders.count == l.count, i?.kind != .app {
            note = "Keep in the dock"; how = .link
            // After the last folder, which is in front of the Trash unless that's at the beginning.
            mark = keeper.book.trashFirst ? (keeper.folders.last { $0.kind == .folder } ?? keeper.apps.last).map { DockMark(id: $0.id, after: true) } : DockMark(id: DockItem.trash, after: false)
            if go { keeper.addFolders(folders) }
        } else if let i, i.kind == .app, !l.isEmpty { note = "Open with \(i.name)"; how = .generic; if go { keeper.open(i, l) } }
        if hand.note != note { hand.note = note }
        if hand.mark != mark { withAnimation(.small) { hand.mark = mark } }
        if go { hand.note = nil; hand.mark = nil } else { move() }
        return how
    }
    func filesLeft() { hand.note = nil; hand.mark = nil; left() }

    // MARK: The menu

    func menu(_ view: NSView) {
        DockPeek.shared.close(now: true); DockPlayer.shared.close(); DockMenu.shared.close(); going?.cancel()
        let (lines, sets) = choices()
        DockMenu.shared.open(lines, sets, self)
    }
    /// The lines of the menu for what's under the pointer, and the ready sets for its second page.
    private func choices() -> ([DockLine], [DockLine]) {
        let id = hand.row.hit(place.x)?.id, i = id.flatMap { keeper.item($0) }, k = keeper
        var l: [DockLine] = []
        func add(_ t: String, on: Bool = false, _ go: @escaping () -> Void) { l.append(DockLine(title: t, on: on, go: go)) }
        func gap() { l.append(DockLine()) }
        if let i {
            switch i.kind {
            case .app:
                let w = i.open ? DockWindows.named(i.pids) : []
                for x in w.prefix(12) { add(x.title) { DockWindows.raise(x, i) } }
                if !w.isEmpty { gap() }
                if i.id != DockItem.finder { add("Keep in dock", on: i.kept) { k.keep(i, !i.kept) } }
                if !i.path.isEmpty { add("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: i.path)]) } }
                gap()
                if i.open { add("Hide") { k.hide(i) } } else { add("Open") { k.open(i) } }
                // Ends an app that hangs, without asking it. Apart from the rest, so it isn't hit by chance.
                if i.open, i.id != DockItem.finder { gap(); add("Force Quit") { k.end(i) } }
            case .folder:
                add("Open") { k.press(i) }
                add("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: i.path)]) }
                gap(); add("Remove from the dock") { k.keep(i, false) }
            case .trash: add("Open") { k.press(i) }
            }
            return (l, [])
        }
        if id == DockRow.song, let s = k.state?.music {
            add(s.track?.playing == true ? "Pause" : "Play") { s.toggle() }; add("Next") { s.next() }; add("Previous") { s.previous() }
            gap(); add("Open the player") { s.openPlayer() }
            return (l, [])
        }
        for (n, t) in ["Smart hide", "Always show", "Only on hover"].enumerated() { add(t, on: k.book.showing == n) { k.change { $0.showing = n } } }
        gap()
        for (n, t) in ["At the bottom", "At the left", "At the right"].enumerated() { add(t, on: k.book.edge == n) { k.change { $0.side = n; if DockLook.all[$0.design].stands, n != 1 { $0.design = 1 } } } }
        gap()
        for (n, d) in DockLook.all.enumerated() { add(d.name, on: k.book.design == n) { k.change { $0.design = n } } }
        gap()
        l.append(DockLine(title: "Ready sets", turns: true))
        add("Settings\u{2026}") { k.state?.openSettings() }
        add("Back to Apple's Dock") { k.on = false }
        let sets = DockPreset.allCases.map { p in DockLine(title: p.name, go: { k.change { p.apply(&$0) } }) }
        return (l, sets)
    }
    /// After the menu is gone: whether the pointer is still on the dock.
    func settle() { if !gone { if hears() { move() } else { still() } } }
}

/// One line of the dock's menu. Without a title it's a thin line between two parts.
struct DockLine {
    var title = "", on = false
    /// It turns to the second page, or back.
    var turns = false, back = false
    var go: (() -> Void)?
    var tall: CGFloat { title.isEmpty ? 9 : 26 }
}

/// The dock's own menu. A click anywhere else or Escape puts it away.
final class DockMenu {
    static let shared = DockMenu()
    static let wide: CGFloat = 240
    private var panel: DockPanel?, monitors: [Any] = []
    private weak var at: DockScreen?

    func here(_ d: DockScreen) -> Bool { at === d }
    func open(_ lines: [DockLine], _ sets: [DockLine], _ d: DockScreen) {
        close()
        let second = sets.isEmpty ? [] : [DockLine(title: "Back", turns: true, back: true), DockLine()] + sets
        let f = Self.place(Self.height(lines, second), d)
        let p = DockPanel()
        p.level = NSWindow.Level(rawValue: p.level.rawValue + 3)
        p.types = true
        p.contentView = MenuHost(rootView: DockMenuCard(first: lines, second: second))
        p.setFrame(f, display: true)
        p.makeKeyAndOrderFront(nil)
        panel = p; at = d
        let clicks: NSEvent.EventTypeMask = [.leftMouseDown, .rightMouseDown]
        if let m = NSEvent.addGlobalMonitorForEvents(matching: clicks, handler: { [weak self] _ in self?.close() }) { monitors.append(m) }
        if let m = NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown, .keyDown], handler: { [weak self] e -> NSEvent? in
            guard let self else { return e }
            if e.type == .keyDown { if e.keyCode == 53 { self.close(); return nil }; return e }
            if e.window !== self.panel, !(e.window?.contentView is DockEar) { self.close() }
            return e
        }) { monitors.append(m) }
    }
    func close() {
        guard let p = panel else { return }
        let d = at
        monitors.forEach { NSEvent.removeMonitor($0) }; monitors = []
        panel = nil; at = nil
        p.orderOut(nil)
        d?.settle()
    }
    static func height(_ a: [DockLine], _ b: [DockLine]) -> CGFloat { max(a.reduce(0) { $0 + $1.tall }, b.reduce(0) { $0 + $1.tall }) + 14 }
    /// Beside the dock at the pointer, and all of it on the screen. With room for the shadow.
    private static func place(_ tall: CGFloat, _ d: DockScreen) -> CGRect {
        let s = d.on.frame, top = d.on.visibleFrame.maxY - 8, m = NSEvent.mouseLocation, g = d.ground
        let h = min(tall, top - s.minY - 16)
        var x = m.x - wide / 2, y = g.maxY + 8
        if d.hand.side == 1 { x = g.maxX + 8; y = m.y - h / 2 }
        if d.hand.side == 2 { x = g.minX - 8 - wide; y = m.y - h / 2 }
        x = max(s.minX + 8, min(s.maxX - 8 - wide, x)); y = max(s.minY + 8, min(top - h, y))
        return CGRect(x: x, y: y, width: wide, height: h).insetBy(dx: -DockPeek.room, dy: -DockPeek.room)
    }
}

private final class MenuHost: NSHostingView<DockMenuCard> {
    required init(rootView: DockMenuCard) { super.init(rootView: rootView); sizingOptions = [] }
    @available(*, unavailable) required init?(coder: NSCoder) { nil }
    override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true }
}

private struct DockMenuCard: View {
    var first: [DockLine], second: [DockLine]
    @State private var turned = false
    @ObservedObject private var modes = Modes.shared
    var body: some View {
        list.padding(7).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
            .ground(modes.style.surface, corner: 18, shadow: true).padding(DockPeek.room)
            .environment(\.style, modes.style).environment(\.colorScheme, .dark)
    }
    private var list: some View {
        let l = turned ? second : first
        return ScrollView(showsIndicators: false) {
            VStack(spacing: 0) {
                ForEach(l.indices, id: \.self) { n in
                    DockMenuRow(line: l[n]) { pick(l[n]) }.id((turned ? 100 : 0) + n)
                }
            }
        }
    }
    private func pick(_ line: DockLine) {
        if line.turns { turned.toggle(); return }
        DockMenu.shared.close()
        // After the menu is gone, because some of this takes the dock away.
        if let go = line.go { DispatchQueue.main.async(execute: go) }
    }
}

private struct DockMenuRow: View {
    var line: DockLine, go: () -> Void
    @State private var over = false
    var body: some View {
        if line.title.isEmpty { Rectangle().fill(.white.opacity(0.14)).frame(height: 1).padding(.horizontal, 8).frame(height: line.tall) }
        else { button }
    }
    private var button: some View {
        Button(action: go) {
            label.padding(.horizontal, 8).frame(maxWidth: .infinity).frame(height: line.tall)
                .background { RoundedRectangle(cornerRadius: 8, style: .continuous).fill(.white.opacity(over ? 0.18 : 0)) }.contentShape(Rectangle())
        }.buttonStyle(.plain).onHover { over = $0 }.accessibilityAddTraits(line.on ? .isSelected : [])
    }
    private var label: some View {
        HStack(spacing: 6) {
            Image(systemName: line.back ? "chevron.left" : "checkmark").font(.system(size: 10, weight: .bold)).opacity(line.on || line.back ? 1 : 0).frame(width: 14)
            Text(line.title).font(Letters.face(12.5, .medium)).lineLimit(1).truncationMode(.middle)
            Spacer(minLength: 0)
            if line.turns, !line.back { Image(systemName: "chevron.right").font(.system(size: 10, weight: .bold)).opacity(0.6) }
        }.foregroundStyle(.white)
    }
}

/// What's playing, beside the dock, with its buttons. A click anywhere else puts it away.
final class DockPlayer {
    static let shared = DockPlayer()
    static let size = CGSize(width: 280, height: 132)
    private var panel: DockPanel?, monitors: [Any] = [], leaving: DispatchWorkItem?
    private weak var at: DockScreen?

    func here(_ d: DockScreen) -> Bool { at === d }
    func toggle(_ d: DockScreen) {
        if at === d { close(); return }
        close()
        guard let s = d.keeper.state, s.music.track != nil, let from = d.middle(DockRow.song) else { return }
        let p = DockPanel()
        p.level = NSWindow.Level(rawValue: p.level.rawValue + 2)
        p.contentView = SongHost(rootView: DockSongCard(music: s.music))
        p.setFrame(DockPeek.frame(Self.size, from, d.hand.side, d.on.frame), display: true)
        p.orderFrontRegardless(); panel = p; at = d
        let clicks: NSEvent.EventTypeMask = [.leftMouseDown, .rightMouseDown]
        if let m = NSEvent.addGlobalMonitorForEvents(matching: clicks, handler: { [weak self] _ in self?.close() }) { monitors.append(m) }
        // Clicks on the dock itself are seen to there.
        if let m = NSEvent.addLocalMonitorForEvents(matching: clicks, handler: { [weak self] e in
            if let self, e.window !== self.panel, !(e.window?.contentView is DockEar) { self.close() }
            return e
        }) { monitors.append(m) }
    }
    /// The pointer came onto it, or left it.
    func over(_ inside: Bool) {
        leaving?.cancel(); leaving = nil
        guard !inside else { return }
        let w = DispatchWorkItem { [weak self] in self?.close() }
        leaving = w; DispatchQueue.main.asyncAfter(deadline: .now() + 0.8, execute: w)
    }
    func close() {
        guard let p = panel else { return }
        let d = at
        leaving?.cancel(); leaving = nil
        monitors.forEach { NSEvent.removeMonitor($0) }; monitors = []
        panel = nil; at = nil
        p.orderOut(nil)
        d?.rest()
    }
}

private final class SongHost: NSHostingView<DockSongCard> {
    required init(rootView: DockSongCard) { super.init(rootView: rootView); sizingOptions = [] }
    @available(*, unavailable) required init?(coder: NSCoder) { nil }
    override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true }
    private var mine: NSTrackingArea?
    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let mine { removeTrackingArea(mine) }
        let t = NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeAlways], owner: self, userInfo: nil)
        addTrackingArea(t); mine = t
    }
    override func mouseEntered(with e: NSEvent) { super.mouseEntered(with: e); if e.trackingArea === mine { DockPlayer.shared.over(true) } }
    override func mouseExited(with e: NSEvent) { super.mouseExited(with: e); if e.trackingArea === mine { DockPlayer.shared.over(false) } }
}

private struct DockSongCard: View {
    @ObservedObject var music: Music
    @ObservedObject private var modes = Modes.shared
    var body: some View {
        card.padding(14).frame(maxWidth: .infinity, maxHeight: .infinity)
            .ground(modes.style.surface, corner: 24, shadow: true).padding(DockPeek.room)
            .environment(\.style, modes.style).environment(\.colorScheme, .dark)
            .onChange(of: music.track == nil) { _, gone in if gone { DockPlayer.shared.close() } }
    }
    private var card: some View {
        VStack(spacing: 10) {
            HStack(spacing: 12) {
                Cover(image: music.cover, size: 56, corner: 13)
                VStack(alignment: .leading, spacing: 2) {
                    Text(music.track?.title ?? "").font(Letters.face(13.5, .semibold)).foregroundStyle(.white)
                    Text(music.track?.artist ?? "").font(Letters.face(12)).foregroundStyle(.white.opacity(0.65))
                }.lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
            }
            buttons
        }
    }
    private var buttons: some View {
        let playing = music.track?.playing == true
        return HStack(spacing: 14) {
            Player.button("backward.end.fill", 17, 32) { music.previous() }.accessibilityLabel("Previous song")
            Player.button(playing ? "pause.fill" : "play.fill", 23, 34) { music.toggle() }.accessibilityLabel(playing ? "Pause" : "Play")
            Player.button("forward.end.fill", 17, 32) { music.next() }.accessibilityLabel("Next song")
            Spacer(minLength: 0)
            Button(action: open) { Image(systemName: "arrow.up.forward").font(.system(size: 12, weight: .semibold)).frame(width: 30, height: 30).background(Circle().fill(.white.opacity(0.14))) }
                .buttonStyle(Press()).help("Open Music in the notch").accessibilityLabel("Open Music in the notch")
        }.foregroundStyle(.white)
    }
    private func open() {
        DockPlayer.shared.close()
        App.shared?.notch.toggle(Modes.shared.style.musicPage ? .music : .home)
    }
}

/// Over all windows and above Apple's Dock, but not over apps that fill the whole screen.
final class DockPanel: NSPanel {
    // Liquid glass is only clear in a window that macOS draws as the active one, which this one hardly ever is. Otherwise it's a flat
    // gray. These are AppKit's own questions about that, without a public way. A macOS that doesn't ask them isn't changed.
    @objc(_hasActiveAppearance) func looksActive() -> Bool { true }
    @objc(_hasActiveAppearanceIgnoringKeyFocus) func looksActiveWithoutKeys() -> Bool { true }
    /// Only the menu takes the keyboard, for Escape.
    var types = false
    init() {
        super.init(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false; backgroundColor = .clear; hasShadow = false; isMovable = false; isReleasedWhenClosed = false; hidesOnDeactivate = false; animationBehavior = .none
        level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.dockWindow)) + 1)
        // Also in full screen, where it stays away until the pointer is at the edge.
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle, .fullScreenAuxiliary]
        appearance = NSAppearance(named: .darkAqua)
    }
    override var canBecomeKey: Bool { types }
    override var canBecomeMain: Bool { false }
    override func constrainFrameRect(_ r: NSRect, to s: NSScreen?) -> NSRect { r }
}

/// Hears the pointer. macOS wakes it only when there is one, so there's nothing to do in between.
fileprivate final class DockEar: NSView {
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

/// The list of notifications, which macOS opens with a click on the clock in the menu bar. It needs Accessibility, so without that there's no bell.
enum DockBell {
    static var pretend = false
    static var there: Bool { pretend || Typist.allowed }
    static func press() -> Bool {
        guard let c = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.controlcenter").first else { return false }
        func get(_ e: AXUIElement, _ n: String) -> CFTypeRef? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, n as CFString, &v) == .success ? v : nil }
        let app = AXUIElementCreateApplication(c.processIdentifier)
        AXUIElementSetMessagingTimeout(app, 0.5)
        guard let b = get(app, "AXExtrasMenuBar"), CFGetTypeID(b) == AXUIElementGetTypeID(), let l = get(b as! AXUIElement, kAXChildrenAttribute) as? [AXUIElement],
              let clock = l.first(where: { (get($0, "AXIdentifier") as? String)?.hasSuffix(".clock") == true }) else { return false }
        return AXUIElementPerformAction(clock, kAXPressAction as CFString) == .success
    }
}

/// The ground of a dock: at the edge of the screen with a curve outwards, or free with four round corners. Under the pointer its other edge rises.
struct DockShape: Shape {
    /// `at` is where the pointer is, from the beginning of the ground, `high` how far it rises there, and `half` how far to both sides.
    var side: Int, corner: CGFloat, flare: CGFloat, at: CGFloat, high: CGFloat, half: CGFloat, room: CGFloat
    static func rise(_ x: CGFloat) -> CGFloat { abs(x) >= 1 ? 0 : pow(cos(x * .pi / 2), 2) }
    func path(in r: CGRect) -> Path {
        let long = side == 0 ? r.width : r.height, tall = (side == 0 ? r.height : r.width) - room, c = min(corner, tall / 2, long / 4), f = flare, bend = c * 0.36
        func pt(_ a: CGFloat, _ t: CGFloat) -> CGPoint {
            switch side { case 1: return CGPoint(x: r.minX + t, y: r.minY + a); case 2: return CGPoint(x: r.maxX - t, y: r.minY + a); default: return CGPoint(x: r.minX + a, y: r.maxY - t) }
        }
        var p = Path()
        if f > 0 { p.move(to: pt(0, 0)); p.addQuadCurve(to: pt(f, f), control: pt(f, 0)) }
        else { p.move(to: pt(c, 0)); p.addCurve(to: pt(0, c), control1: pt(bend, 0), control2: pt(0, bend)) }
        let from = f + c, to = long - f - c
        // The corners rise with the edge, so there's room for a large icon at both ends too.
        func up(_ x: CGFloat) -> CGFloat { tall + (high > 0.05 ? high * Self.rise((x - at - f) / half) : 0) }
        let first = up(from), last = up(to), lean = up(from + 0.5) - up(from - 0.5), tail = up(to + 0.5) - up(to - 0.5)
        p.addLine(to: pt(f, first - c))
        p.addCurve(to: pt(from, first), control1: pt(f, first - bend), control2: pt(f + bend, first - lean * (c - bend)))
        var x = from + 2
        while x < to { p.addLine(to: pt(x, up(x))); x += 2 }
        p.addLine(to: pt(to, last))
        p.addCurve(to: pt(long - f, last - c), control1: pt(long - f - bend, last + tail * (c - bend)), control2: pt(long - f, last - bend))
        if f > 0 { p.addLine(to: pt(long - f, f)); p.addQuadCurve(to: pt(long, 0), control: pt(long - f, 0)) }
        else { p.addLine(to: pt(long, c)); p.addCurve(to: pt(long - c, 0), control1: pt(long, bend), control2: pt(long - bend, 0)) }
        p.closeSubpath()
        return p
    }
}

/// The parts at the right, and how much room they need.
enum DockParts {
    static func sizes(_ b: DockBook, _ track: Track?, _ battery: Bool, _ look: Style, _ upright: Bool, _ k: CGFloat, bell: Bool = DockBell.there) -> [(String, CGFloat)] {
        var l: [(String, CGFloat)] = []; let cover = DockLook.all[b.design].cover
        if b.song, let t = track { l.append((DockRow.song, upright ? cover * k : (cover + 10 + words(t)) * k)) }
        if b.rings { l.append((DockRow.rings, 66 * k)) }
        if b.net { l.append((DockRow.net, upright ? 30 * k : (Letters.wide("888 KB/s", 11.5, .regular) + 14) * k)) }
        if b.disk { l.append((DockRow.disk, upright ? 28 * k : (Letters.wide("888 GB", 13, .semibold) + 2) * k)) }
        if b.signs { l.append((DockRow.signs, (battery ? 84 : 54) * k)) }
        // Only while the notch has a search to open.
        if b.search, look.search { l.append((DockRow.search, 22 * k)) }
        // The large clock takes the place of the small one.
        if b.bigClock { l.append((DockRow.clock, upright ? 50 * k : (Letters.wide("88:88", 27, .semibold) + 4) * k)) }
        else if b.time { l.append((DockRow.time, upright ? 34 * k : (max(Letters.wide("88:88", 13, .semibold), Letters.wide("88/88", 11.5, .regular)) + 2) * k)) }
        if b.bell, bell { l.append((DockRow.bell, 20 * k)) }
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
    private var m: DockLook { hand.row.look }
    private var skin: Surface { keeper.book.surface ?? look.surface }
    private var dim: Color { .white.opacity(keeper.book.color == nil && skin.drawn.isGlass ? 0.77 : 0.62) }
    /// From along the dock and away from the edge to a point in the window.
    private func point(_ along: CGFloat, _ away: CGFloat) -> CGPoint {
        let a = along - hand.row.total / 2 + (side == 0 ? size.width : size.height) / 2, e = m.edge + away
        switch side { case 1: return CGPoint(x: e, y: a); case 2: return CGPoint(x: size.width - e, y: a); default: return CGPoint(x: a, y: size.height - e) }
    }

    var body: some View {
        // The place of a pointer that has left stays until everything is small again.
        let s = hand.row.spread(hand.at ?? hand.last, much), ids = hand.row.cells.map(\.id)
        ZStack(alignment: .topLeading) {
            ForEach(s.plates.indices, id: \.self) { ground(s.plates[$0].lowerBound, s.plates[$0].upperBound) }
            ForEach(Array(hand.row.cells.enumerated()), id: \.element.id) { n, c in cell(c, s.spots[n]) }
            landing(s.spots)
            label(s.spots)
        }
        .frame(width: size.width, height: size.height, alignment: .topLeading)
        .animation(.open, value: ids)
        .offset(hidden).opacity(hand.out ? 1 : 0)
    }
    private var hidden: CGSize {
        let d = hand.out ? 0 : m.edge + 100 * k
        return side == 1 ? CGSize(width: -d, height: 0) : side == 2 ? CGSize(width: d, height: 0) : CGSize(width: 0, height: d)
    }
    @ViewBuilder private func ground(_ from: CGFloat, _ to: CGFloat) -> some View {
        if m.ground {
            let long = max(1, to - from), tall = m.tall * k
            let song = music.track != nil && music.cover != nil ? music.tints : nil
            if m.rises {
                let up = DockLook.hump * k, whole = long + 2 * m.flare * k, at = max(from, min(to, hand.at ?? hand.last)) - from
                let shape = DockShape(side: side, corner: m.corner * k, flare: m.flare * k, at: at, high: m.grow > 0 ? up * much : 0, half: 1.5 * (m.icon + m.gap) * k, room: up)
                Color.clear.frame(width: side == 0 ? whole : tall + up, height: side == 0 ? tall + up : whole)
                    .background {
                        Group { if let c = keeper.book.color { shape.fill(Surface.rgb(c)) } else { Ground(surface: skin, corner: 0, song: song).clipShape(shape) } }.shadow(color: .black.opacity(0.4), radius: 14, y: side == 0 ? 4 : 0)
                    }
                    .overlay { shape.stroke(.white.opacity(keeper.book.color == nil ? skin.rim : 0.12), lineWidth: 1) }
                    .position(point((from + to) / 2, (tall + up) / 2))
            } else if let c = keeper.book.color {
                RoundedRectangle(cornerRadius: m.corner * k, style: .continuous).fill(Surface.rgb(c)).frame(width: side == 0 ? long : tall, height: side == 0 ? tall : long)
                    .position(point((from + to) / 2, tall / 2))
            } else {
                Color.clear.frame(width: side == 0 ? long : tall, height: side == 0 ? tall : long)
                    .ground(skin, corner: m.corner * k, song: song)
                    .position(point((from + to) / 2, tall / 2))
            }
        }
    }

    /// A light line between the two icons where it would go.
    @ViewBuilder private func landing(_ spots: [DockRow.Spot]) -> some View {
        if let mark = hand.mark, let n = hand.row.cells.firstIndex(where: { $0.id == mark.id }), spots.indices.contains(n) {
            let half = m.gap * k / 2, x = mark.after ? spots[n].at + hand.row.cells[n].long * spots[n].scale + half : spots[n].at - half
            Capsule().fill(.white).frame(width: side == 0 ? 3 : m.icon * k, height: side == 0 ? m.icon * k : 3).shadow(color: .black.opacity(0.5), radius: 3)
                .position(point(x, m.pad * k + m.icon * k / 2)).allowsHitTesting(false).accessibilityHidden(true).transition(.opacity)
        }
    }

    @ViewBuilder private func cell(_ c: DockRow.Cell, _ s: DockRow.Spot) -> some View {
        let mid = s.at + c.long * s.scale / 2, half = m.tall * k / 2
        if c.id.hasPrefix("|line") {
            Rectangle().fill(.white.opacity(0.16)).frame(width: side == 0 ? 1 : m.line * k, height: side == 0 ? m.line * k : 1).position(point(mid, half)).transition(.opacity)
        } else if c.id == DockRow.song { if let t = music.track { song(t).position(point(mid, half)).transition(.opacity) } }
        else if c.id == DockRow.signs { signs.position(point(mid, half)).transition(.opacity) }
        else if c.id == DockRow.rings || c.id == DockRow.net || c.id == DockRow.disk {
            DockMeter(id: c.id, source: keeper.health, k: k, upright: side != 0, dim: dim).frame(width: side == 0 ? c.long : nil, height: side == 0 ? nil : c.long)
                .opacity(hand.down == c.id ? 0.6 : 1).position(point(mid, half)).transition(.opacity)
        }
        else if c.id == DockRow.clock { DockClock(look: look, k: k, upright: side != 0, dim: dim).opacity(hand.down == c.id ? 0.6 : 1).position(point(mid, half)).transition(.opacity) }
        else if c.id == DockRow.search { sign("magnifyingglass").opacity(hand.down == c.id ? 0.6 : 1).accessibilityElement().accessibilityLabel("Search").accessibilityAddTraits(.isButton).accessibilityAction { App.shared?.notch.toggle(.search) }.position(point(mid, half)).transition(.opacity) }
        else if c.id == DockRow.bell { sign("bell.fill").opacity(hand.down == DockRow.bell ? 0.6 : 1).accessibilityElement().accessibilityLabel("Notifications").accessibilityAddTraits(.isButton).accessibilityAction { _ = DockBell.press() }.position(point(mid, half)).transition(.opacity) }
        else if c.id == DockRow.time { DockTime(look: look, k: k, upright: side != 0, dim: dim).frame(width: side == 0 ? c.long : nil, alignment: .trailing).position(point(mid, half)).transition(.opacity) }
        else if let i = keeper.item(c.id) { icon(i, c, s) }
    }

    @ViewBuilder private func icon(_ i: DockItem, _ c: DockRow.Cell, _ s: DockRow.Spot) -> some View {
        let held = hand.held == i.id, wide = m.icon * k * (held ? 1.12 : s.scale), away = held ? hand.spot.y - m.edge : m.pad * k + wide / 2
        let mid = s.at + wide / 2, lit = m.grow == 0 && !held && (hand.over == i.id || (c.word > 0 && keeper.front == i.id))
        if m.grow == 0 {
            // Around the icon, or around it and its name.
            let long = c.long + (c.word > 0 ? 14 : 8) * k, deep = (m.icon + 8) * k
            RoundedRectangle(cornerRadius: 9 * k, style: .continuous).fill(.white.opacity(lit ? 0.16 : 0)).frame(width: side == 0 ? long : deep, height: side == 0 ? deep : long)
                .position(point(c.at + c.long / 2 + (c.word > 0 ? 3 * k : 0), m.tall * k / 2)).animation(.easeOut(duration: 0.12), value: lit).transition(.opacity)
        }
        if c.word > 0, !held {
            Text(i.name).font(Letters.face(13 * k, .medium)).foregroundStyle(.white.opacity(lit ? 1 : 0.85)).lineLimit(1).frame(width: c.word, alignment: .leading)
                .position(point(c.at + (m.icon + 8) * k + c.word / 2, m.tall * k / 2)).transition(.opacity).accessibilityHidden(true)
        }
        let to = point(held ? hand.spot.x : mid, away)
        if i.open, !held {
            // A short line for what's open, a long one for what's in front.
            let front = keeper.front == i.id, line = (front ? 16 : 6) * k
            Capsule().fill(.white.opacity(front ? 1 : 0.6)).frame(width: side == 0 ? line : 3 * k, height: side == 0 ? 3 * k : line).animation(.small, value: front).position(point(mid, m.pad * k * 0.42)).shadow(color: .black.opacity(m.ground ? 0 : 0.6), radius: 1.5).transition(.opacity)
        }
        DockIcon(item: i, image: keeper.icons[i.kind == .trash && keeper.trashFull ? "trash full" : i.id], wide: wide, badge: keeper.book.badges ? keeper.badges[i.id] : nil,
                 down: hand.down == i.id && !held, hops: keeper.opening.contains(i.id), side: side, high: 22 * k, tint: keeper.book.tint) { keeper.press(i) }
            .opacity(held && hand.far ? 0.6 : 1).shadow(color: .black.opacity(held ? 0.45 : 0), radius: 10, y: 4)
            .position(to).zIndex(held ? 2 : 1).transition(.opacity)
    }

    /// The name above the icon, or what happens with the files there.
    @ViewBuilder private func label(_ spots: [DockRow.Spot]) -> some View {
        let id = hand.held ?? hand.over
        if let id, let n = hand.row.cells.firstIndex(where: { $0.id == id }), let i = keeper.item(id), let t = words(i), hand.held != nil || hand.note != nil || hand.row.cells[n].word == 0 {
            let big: CGFloat = m.icon * k * spots[n].scale, wide: CGFloat = min(230, Letters.wide(t, 12.5, .semibold) + 24)
            let along: CGFloat = hand.held == nil ? spots[n].at + big / 2 : hand.spot.x, over: CGFloat = hand.held == nil ? m.pad * k + big : hand.spot.y - m.edge + 28 * k
            Text(t).font(Letters.face(12.5, .semibold)).foregroundStyle(.white).lineLimit(1).truncationMode(.middle).padding(.horizontal, 12).frame(width: wide, height: 26)
                .background { Capsule().fill(Color(red: 0.09, green: 0.09, blue: 0.12).opacity(0.86)) }.overlay { Capsule().strokeBorder(.white.opacity(0.2), lineWidth: 0.5) }
                .position(point(along, over + 12 + (side == 0 ? 13 : wide / 2)))
                .zIndex(3).allowsHitTesting(false).accessibilityHidden(true)
        }
    }
    private func words(_ i: DockItem) -> String? {
        if hand.held != nil { return hand.far && i.kept && i.id != DockItem.finder ? "Remove" : nil }
        if let n = hand.note { return n }
        return keeper.book.names && peeking != i.id ? i.name : nil
    }

    // The parts at the right

    private func song(_ t: Track) -> some View {
        HStack(spacing: 10 * k) {
            Cover(image: music.cover, size: m.cover * k, corner: m.cover * 0.275 * k).scaleEffect(t.playing ? 1 : 0.88).brightness(t.playing ? 0 : -0.15).animation(.small, value: t.playing)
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

/// Processor and memory as two rings, the network's speed, or the free space. Only this part is drawn again when they change.
private struct DockMeter: View {
    var id: String
    @ObservedObject var source: WidgetHealth
    var k: CGFloat, upright: Bool, dim: Color
    var body: some View {
        if id == DockRow.rings {
            let way = upright ? AnyLayout(VStackLayout(spacing: 6 * k)) : AnyLayout(HStackLayout(spacing: 6 * k))
            way { ring(source.health.cpu, "cpu", "Processor", .cyan); ring(source.health.memory, "memorychip", "Memory", .purple) }
        } else if id == DockRow.net {
            VStack(alignment: .leading, spacing: 1) { speed("arrow.down", source.past.down); speed("arrow.up", source.past.up) }
                .accessibilityElement(children: .combine)
        } else {
            let free = source.health.disk == nil ? "\u{2013}" : DiskWords.size(source.health.free)
            VStack(spacing: 0) {
                Text(free).font(Letters.face((upright ? 10 : 13) * k, .semibold)).monospacedDigit().foregroundStyle(.white).minimumScaleFactor(0.6)
                Text("free").font(Letters.face((upright ? 9.5 : 11) * k)).foregroundStyle(dim)
            }.lineLimit(1).accessibilityElement(children: .combine)
        }
    }
    private func ring(_ v: Int?, _ symbol: String, _ name: String, _ tint: Color) -> some View {
        ZStack {
            Circle().stroke(.white.opacity(0.18), lineWidth: 3.5 * k)
            Circle().trim(from: 0, to: CGFloat(max(0, min(100, v ?? 0))) / 100).stroke(tint, style: StrokeStyle(lineWidth: 3.5 * k, lineCap: .round)).rotationEffect(.degrees(-90)).animation(.open, value: v)
            Image(systemName: symbol).font(.system(size: 10.5 * k, weight: .semibold)).foregroundStyle(.white)
        }.padding(1.75 * k).frame(width: 30 * k, height: 30 * k)
            .accessibilityElement(children: .ignore).accessibilityLabel("\(name) \(v ?? 0) percent")
    }
    private func speed(_ symbol: String, _ v: Double) -> some View {
        HStack(spacing: 3 * k) {
            if !upright { Image(systemName: symbol).font(.system(size: 8.5 * k, weight: .bold)).foregroundStyle(dim) }
            // Standing, there's only room for the number and its letter.
            Text(upright ? Speeds.short(v) : Speeds.words(v)).font(Letters.face((upright ? 10.5 : 11.5) * k)).monospacedDigit().foregroundStyle(.white)
        }.lineLimit(1).fixedSize()
    }
}

/// The time, large.
private struct DockClock: View {
    var look: Style, k: CGFloat, upright: Bool, dim: Color
    var body: some View {
        TimelineView(.everyMinute) { t in
            if upright {
                let p = DeskWords.parts(t.date, look.hours)
                VStack(spacing: -4) { Text(p.0).foregroundStyle(.white).rolls(p.0); Text(p.1).foregroundStyle(dim).rolls(p.1) }.font(Letters.face(23 * k, .semibold))
            } else {
                let now = Words.time(t.date, look)
                Text(now).font(Letters.face(27 * k, .semibold)).foregroundStyle(.white).rolls(now)
            }
        }.monospacedDigit().lineLimit(1).fixedSize()
    }
}

/// One icon with its number. It hops while its app opens.
private struct DockIcon: View {
    var item: DockItem, image: CGImage?, wide: CGFloat, badge: String?, down: Bool, hops: Bool, side: Int, high: CGFloat, tint: Int?, go: () -> Void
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
            if let image {
                let picture = Image(decorative: image, scale: 1).resizable().interpolation(.high)
                if let tint { picture.saturation(0).colorMultiply(Surface.rgb(tint)).brightness(down ? -0.22 : 0) }
                else { picture.brightness(down ? -0.22 : 0) }
            }
            else { RoundedRectangle(cornerRadius: wide * 0.26, style: .continuous).fill(.white.opacity(0.1)) }
            if let badge {
                Text(badge).font(.system(size: wide * 0.24, weight: .semibold)).monospacedDigit().foregroundStyle(.white).padding(.horizontal, wide * 0.1).frame(minWidth: wide * 0.38).frame(height: wide * 0.38)
                    .background(Capsule().fill(Fill.blue)).fixedSize().offset(x: wide * 0.1, y: -wide * 0.1).transition(.scale.combined(with: .opacity))
            }
        }.frame(width: wide, height: wide).animation(.easeOut(duration: 0.1), value: down)
    }
}
