import AppKit
import Combine
import SwiftUI

/// Where the notch of a screen is and how large.
struct Place: Equatable {
    var width: CGFloat, height: CGFloat, real: Bool

    init(width: CGFloat, height: CGFloat, real: Bool) { (self.width, self.height, self.real) = (width, height, real) }
    init(_ s: NSScreen) {
        if s.safeAreaInsets.top > 0, let l = s.auxiliaryTopLeftArea, let r = s.auxiliaryTopRightArea {
            // One point more on each side hides the seam between the drawn black and the real one.
            self.init(width: s.frame.width - l.width - r.width + 2, height: s.safeAreaInsets.top, real: true)
        } else {
            let bar = s.frame.maxY - s.visibleFrame.maxY
            self.init(width: 60, height: bar > 15 && bar < 45 ? bar : 26, real: false)
        }
    }
    /// The screen with a real notch, or else the main one.
    static var screen: NSScreen? { NSScreen.screens.first { $0.safeAreaInsets.top > 0 } ?? NSScreen.screens.first }
}

enum Page: String, CaseIterable, Identifiable {
    case home, controls, weather, copies, shelf, timer, mixer, profiles, claude, ask, update
    var id: String { rawValue }
    var symbol: String { switch self { case .home: return "house"; case .controls: return "slider.horizontal.3"; case .weather: return "cloud.sun"; case .copies: return "doc.on.clipboard"; case .shelf: return "tray"; case .timer: return "timer"; case .mixer: return "speaker.wave.2"; case .profiles: return Profile.all[0].0; case .claude, .ask: return "sparkle"; case .update: return "arrow.down.circle.fill" } }
    var name: String { switch self { case .home: return "Home"; case .controls: return "Controls"; case .weather: return "Weather"; case .copies: return "Copies"; case .shelf: return "Shelf"; case .timer: return "Timer"; case .mixer: return "App volume"; case .profiles: return "Profiles"; case .claude: return "Claude"; case .ask: return "Ask Claude"; case .update: return "Update" } }
    /// The tab it belongs to. Some pages open from another one.
    var tab: Page { self == .mixer || self == .profiles ? .controls : self == .ask ? .claude : self == .update ? .home : self }
}

/// Something short in the closed notch, on both sides of the real one.
struct Pop: Equatable {
    enum Kind { case plain, done, wrong, song }
    var symbol = "", left = "", right = "", tint = Color.white, kind = Kind.plain
    var swatch: Color?
}
/// A tick or a cross in the open notch.
struct Mark: Equatable { let id = UUID(); var words: String; var bad: Bool; var swatch: Color? }

final class NotchState: ObservableObject {
    @Published var place = Place(width: 180, height: 32, real: true)
    @Published var isOpen = false
    @Published var page = Page.home
    @Published var hover = false
    @Published var pop: Pop?
    @Published var look = Unlocker.Look.off
    @Published var locked = false
    @Published var dropping = false
    @Published var style = Modes.shared.style { didSet { Letters.current = style.font } }
    @Published var mark: Mark?
    /// Only for the pictures from the build machine, where nothing points at a tab.
    @Published var named: Page?
    var closedStyle: Int { style.closed }
    @Published var faceReady = false

    let music = Music(), battery = Battery(), copies = Copies(), shelf = Shelf(), timer = Countdown(), controls = Controls(), recorder = Recorder(), mixer = Mixer(), modes = Modes.shared, agents = Agents.shared, ask = AskState.shared, monitor = Monitor()
    init() { Letters.current = style.font }
    var openSettings: () -> Void = {}, later: () -> Void = {}, tool: (Tool) -> Void = { _ in }
    enum Tool { case record, text, color, ask }

    var tabs: [Page] {
        var l: [Page] = [.home, .controls]
        if style.weather { l.append(.weather) }
        if Edition.ai, style.claude { l.append(.claude) }
        if style.copies { l.append(.copies) }
        if style.shelf { l.append(.shelf) }
        if style.timer { l.append(.timer) }
        return l
    }
    var taping: Bool { recorder.state == .on || recorder.state == .starting }

    /// The open notch is laid out at its normal size and then made larger or smaller, so the real one is the other way round in there.
    var inner: Place { Place(width: place.width / style.scale, height: place.height / style.scale, real: place.real) }
    /// Five tabs, one of them with its name, have to fit beside a real notch. The others go to its right.
    var openWidth: CGFloat { inner.real ? max(540, inner.width + 446) : 540 }
    static let beside = 5
    /// What's going on with Claude Code, for the closed notch.
    var light: AgentSession.Doing? { Edition.ai && closedStyle != 2 ? agents.light : nil }

    /// The part of the lock screen animation that needs room under the notch.
    var showsFace: Bool { locked && look != .off && look != .resting }

    /// How much is shown at each side of a real notch while it's closed. Both sides are equal, or it would sit crooked.
    var wing: CGFloat {
        if locked { return showsFace ? 14 : 0 }
        if let p = pop {
            if p.kind == .plain { return min(150, max(104, Glide.width(p.left, 12.5, .semibold) + 46)) }
            if p.kind == .song { return 150 }
            return min(190, max(64, Glide.width(p.right, 12.5, .semibold) + 26))
        }
        if taping, place.real { return closedStyle == 0 ? 94 : 62 }
        return closedStyle == 0 && place.real ? max(plainWing, min(150, words + 24)) : plainWing
    }
    /// What stands before the date in the closed notch. Only ever one thing, or it gets crowded: Claude if it needs a look, then what's playing, the timer, Claude at work, and the weather.
    enum Sign: Equatable { case claude, song, timer, weather }
    var sign: Sign? {
        if light != nil, light != .working { return .claude }
        if music.track?.playing == true { return .song }
        if timer.active { return .timer }
        if light != nil { return .claude }
        return style.closedWeather && closedStyle == 0 && Weather.shared.now != nil ? .weather : nil
    }
    /// How long the longer side is in the letters that were chosen.
    private var words: CGFloat {
        let now = Date(), clock = Letters.wide(timer.active ? "88:88" : Words.time(now, style), 12.5, style.bold == 2 ? .heavy : .semibold, style.clockLetters), playing = music.track?.playing == true
        var left = Letters.wide(Words.date(now, style.dateAs), 12.5, .semibold, style.dateLetters)
        if sign == .weather, let w = Weather.shared.now { left += 31 + Letters.wide(Weather.shared.degrees(w.degrees), 12.5, .semibold) } else if sign != nil { left += 27 }
        return max(left, clock + 7 + (playing ? 18 : battery.power == nil ? 0 : 28))
    }
    private var plainWing: CGFloat {
        if closedStyle == 2 || !place.real { return 0 }
        if sign == nil || sign == .weather { return closedStyle == 0 ? 80 : 0 }
        return closedStyle == 0 ? 94 : 44
    }

    /// The visible black shape, without the small curves that join it to the edge of the screen.
    var size: CGSize {
        let h = place.height
        if showsFace {
            var words = false
            if case .no = look { words = true } else if case .paused = look { words = true }
            // Low enough to see, but above the date and clock of the lock screen.
            return CGSize(width: max(words ? 300 : 150, place.real ? place.width + 28 : 0), height: h + 42)
        }
        if locked { return CGSize(width: place.width, height: place.real ? h : 0) }
        if isOpen {
            let body: CGFloat
            switch page {
            case .home: body = music.track != nil ? 208 : 156
            case .controls: body = 294 + CGFloat(min(3, monitor.gadgets.count)) * 50
            case .weather: body = Weather.shared.now == nil ? 168 : 238
            case .mixer: body = 236
            case .profiles: body = 252
            case .copies: body = 184
            case .shelf: body = 168
            case .timer: body = 164
            case .claude: body = AgentsPage.height(agents, openWidth - 48)
            case .ask: body = AskPage.height(ask, openWidth - 48)
            case .update: body = UpdatePage.height(Updates.shared)
            }
            return CGSize(width: openWidth * style.scale, height: h + body * style.scale)
        }
        if place.real { return CGSize(width: place.width + 2 * wing, height: h + (hover ? 3 : 0)) }
        if pop != nil { return CGSize(width: max(280, 2 * wing + 30), height: h) }
        if taping { return CGSize(width: closedStyle == 0 ? 290 : 160, height: h) }
        if closedStyle == 2 { return CGSize(width: 90, height: hover ? 8 : 4) }
        let busy = music.track?.playing == true || timer.active || light != nil
        if closedStyle == 1 { return CGSize(width: busy ? 200 : 90, height: busy ? h : hover ? 8 : 4) }
        return CGSize(width: max(busy ? 290 : 240, words * 2 + 46), height: h + (hover ? 2 : 0))
    }

    /// Says that a change took effect, or that it didn't.
    func did(_ words: String, bad: Bool = false, swatch: Color? = nil) {
        guard isOpen else { show(Pop(right: words, kind: bad ? .wrong : .done, swatch: swatch), for: bad ? 4.5 : 2.2); return }
        let m = Mark(words: words, bad: bad, swatch: swatch)
        withAnimation(.small) { mark = m }
        DispatchQueue.main.asyncAfter(deadline: .now() + (bad ? 4 : 1.7)) { [weak self] in if self?.mark == m { withAnimation(.small) { self?.mark = nil } } }
    }

    func show(_ p: Pop, for seconds: Double = 2.6) {
        guard !isOpen, !locked else { return }
        withAnimation(.open) { pop = p }
        DispatchQueue.main.asyncAfter(deadline: .now() + seconds) { [weak self] in
            if self?.pop == p { withAnimation(.close) { self?.pop = nil } }
        }
    }
}

/// The outline of a notch: it curves out into the edge of the screen at the top and is round at the bottom.
struct NotchShape: Shape {
    var top: CGFloat, bottom: CGFloat
    var animatableData: AnimatablePair<CGFloat, CGFloat> { get { .init(top, bottom) } set { top = newValue.first; bottom = newValue.second } }
    func path(in r: CGRect) -> Path {
        let t = min(top, r.height / 2, r.width / 4), b = min(bottom, r.height - t, (r.width - 2 * t) / 2), k = b * 0.36
        var p = Path()
        p.move(to: CGPoint(x: r.minX, y: r.minY))
        p.addQuadCurve(to: CGPoint(x: r.minX + t, y: r.minY + t), control: CGPoint(x: r.minX + t, y: r.minY))
        p.addLine(to: CGPoint(x: r.minX + t, y: r.maxY - b))
        p.addCurve(to: CGPoint(x: r.minX + t + b, y: r.maxY), control1: CGPoint(x: r.minX + t, y: r.maxY - k), control2: CGPoint(x: r.minX + t + k, y: r.maxY))
        p.addLine(to: CGPoint(x: r.maxX - t - b, y: r.maxY))
        p.addCurve(to: CGPoint(x: r.maxX - t, y: r.maxY - b), control1: CGPoint(x: r.maxX - t - k, y: r.maxY), control2: CGPoint(x: r.maxX - t, y: r.maxY - k))
        p.addLine(to: CGPoint(x: r.maxX - t, y: r.minY + t))
        p.addQuadCurve(to: CGPoint(x: r.maxX, y: r.minY), control: CGPoint(x: r.maxX - t, y: r.minY))
        p.closeSubpath()
        return p
    }
}

final class NotchPanel: NSPanel {
    static let area = CGSize(width: 860, height: 620)
    init() {
        super.init(contentRect: NSRect(origin: .zero, size: Self.area), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false; backgroundColor = .clear; hasShadow = false; isMovable = false; isReleasedWhenClosed = false
        hidesOnDeactivate = false; animationBehavior = .none
        level = NSWindow.Level(rawValue: NSWindow.Level.mainMenu.rawValue + 3)
        collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenAuxiliary, .ignoresCycle]
        ignoresMouseEvents = true
    }
    /// Only while a question is being typed. The app in front stays in front.
    var types = false
    override var canBecomeKey: Bool { types }
    override var canBecomeMain: Bool { false }
    // macOS would otherwise push the window down, below the menu bar.
    override func constrainFrameRect(_ r: NSRect, to s: NSScreen?) -> NSRect { r }
}

final class HostView<V: View>: NSHostingView<V> {
    // The first click has to work, because this window is never the active one.
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override var safeAreaInsets: NSEdgeInsets { NSEdgeInsets() }
}

/// Puts the notch on the screen, opens it when it's pointed at and lifts it above the lock screen.
final class NotchController {
    let state = NotchState(), panel = NotchPanel()
    private(set) lazy var tools = Tools(self)
    private var song = "", watchers: [AnyCancellable] = []
    private var monitors: [Any] = [], poll: Timer?, inside = false, since = Date(), byKey = false, lifted = false, dragCount = 0, openedAt = Date.distantPast, offered = Date.distantPast

    func start() {
        panel.contentView = HostView(rootView: NotchView(state: state, music: state.music, battery: state.battery, timer: state.timer, recorder: state.recorder, monitor: state.monitor))
        put()
        panel.orderFrontRegardless()
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in self?.put() }
        let moves: NSEvent.EventTypeMask = [.mouseMoved, .leftMouseDragged]
        // Following the mouse needs no permission, unlike the keyboard.
        if let m = NSEvent.addGlobalMonitorForEvents(matching: moves.union(.leftMouseDown), handler: { [weak self] e in self?.moved(e) }) { monitors.append(m) }
        if let m = NSEvent.addLocalMonitorForEvents(matching: moves, handler: { [weak self] e in self?.moved(e); return e }) { monitors.append(m) }
        state.battery.onPlug = { [weak self] p in if self?.state.style.powerPop == true { self?.state.show(Pop(symbol: "bolt.fill", left: "Charging", right: "\(p.percent)%", tint: .green)) } }
        state.battery.onLow = { [weak self] p in if self?.state.style.powerPop == true { self?.state.show(Pop(symbol: "battery.25percent", left: "Low battery", right: "\(p.percent)%", tint: .orange), for: 4) } }
        state.timer.onDone = { [weak self] in self?.state.show(Pop(symbol: "timer", left: "Time's up", right: "0:00", tint: .orange), for: 8) }
        state.tool = { [weak self] t in MainActor.assumeIsolated { switch t { case .record: self?.tools.record(); case .text: self?.tools.grab(); case .color: self?.tools.pick(); case .ask: self?.askClaude() } } }
        state.modes.onChange = { [weak self] s in withAnimation(.open) { self?.state.style = s } }
        state.modes.onTurn = { [weak self] n in self?.state.did(n) }
        state.modes.isBusy = { [weak self] in self?.state.isOpen == true || self?.state.locked == true }
        watchers = [state.music.$track.receive(on: DispatchQueue.main).sink { [weak self] t in self?.heard(t) },
                    state.$page.combineLatest(state.$isOpen).map { $0 == .mixer && $1 }.removeDuplicates().sink { [weak self] on in self?.state.mixer.follow(on) },
                    state.$page.combineLatest(state.$isOpen).map { $0 == .controls && $1 }.removeDuplicates().sink { [weak self] on in self?.state.monitor.follow(on) },
                    state.$page.combineLatest(state.$isOpen, state.ask.$hasKey).map { $0 == .ask && $1 && $2 }.removeDuplicates().receive(on: DispatchQueue.main).sink { [weak self] on in self?.typing(on) }]
        if let m = NSEvent.addLocalMonitorForEvents(matching: .keyDown, handler: { [weak self] e in
            guard let self, e.keyCode == 53, e.window === self.panel else { return e }
            self.close(); return nil
        }) { monitors.append(m) }
        state.later = { [weak self] in self?.close() }
        state.monitor.did = { [weak self] t, bad in self?.state.did(t, bad: bad) }
        listen()
        Weather.shared.start()
        state.music.start(); state.battery.start(); state.copies.start()
    }

    /// Shows the name of a new song once. The one that was already playing when the app started isn't new.
    private func heard(_ t: Track?) {
        guard let t, t.playing else { return }
        let name = t.title + "\n" + t.artist, first = song.isEmpty
        if name == song { return }
        song = name
        guard !first, state.style.songPop else { return }
        // Its cover comes a moment later.
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { [weak self] in
            guard let self, self.song == name, self.state.pop == nil, self.state.music.track?.playing == true else { return }
            self.state.show(Pop(left: t.title, right: t.artist, kind: .song), for: Glide.width(t.title, 12.5, .semibold) > 100 ? 8 : 3.5)
        }
    }

    // MARK: Claude

    private func listen() {
        let a = state.agents
        a.away = { [weak self] in self?.state.locked == true || Typist.isLocked }
        a.did = { [weak self] t, bad in self?.state.did(t, bad: bad) }
        a.news = { [weak self] s in
            guard let state = self?.state else { return }
            if state.isOpen { if s.doing != .asking { state.did("\(s.agent) \(s.doing == .done ? "is done" : "failed")", bad: s.doing == .failed) }; return }
            state.show(Pop(symbol: s.doing == .done ? "checkmark" : s.doing == .failed ? "xmark" : "sparkle", left: visible(s.project), right: s.doing == .done ? "Done" : s.doing == .failed ? "Failed" : "Needs you", tint: s.doing.tone), for: 5)
        }
        a.wants = { [weak self] in
            guard let self else { return }
            withAnimation(.open) { self.state.page = .claude }
            self.open()
        }
        // Without the mouse there, it closes again a moment after the answer.
        a.settled = { [weak self] in self?.since = Date().addingTimeInterval(0.4) }
        state.ask.look()
        a.start()
    }

    /// By its keys, from anywhere, and away again by the same ones.
    func askClaude() {
        guard Edition.ai, !state.locked else { return }
        if state.isOpen, state.page == .ask { close(); return }
        withAnimation(.open) { state.page = .ask }
        open(); byKey = true
    }

    /// Lets the notch have the keyboard, without its app coming in front, and gives it back.
    private func typing(_ on: Bool) {
        if panel.types == on { return }
        panel.types = on
        if on { panel.makeKey() } else if panel.isKeyWindow, !lifted { panel.orderOut(nil); panel.orderFrontRegardless() }
    }

    /// Shows that there's a newer version, as soon as nobody is in the middle of something. After a while without an answer it goes away, like after Later.
    func offer() {
        guard Updates.shared.found != nil else { return }
        if state.locked || state.isOpen || state.taping || state.pop != nil { DispatchQueue.main.asyncAfter(deadline: .now() + 8) { [weak self] in self?.offer() }; return }
        withAnimation(.open) { state.page = .update }
        open(); offered = Date().addingTimeInterval(20)
    }

    /// What went wrong with an update stays to be read, or is said where the notch is closed or shows something else.
    func failed(_ why: String) { if state.isOpen, state.page == .update { offered = Date().addingTimeInterval(10) } else { state.did(why, bad: true) } }

    /// A request, a question or an answer stays, even if the mouse is somewhere else.
    private var holds: Bool { state.page == .update && Date() < offered || state.agents.ask != nil && state.page == .claude || state.page == .ask && (byKey || state.ask.holds) }

    func put() {
        guard let s = Place.screen else { return }
        state.place = Place(s)
        panel.setFrame(NSRect(x: s.frame.midX - NotchPanel.area.width / 2, y: s.frame.maxY - NotchPanel.area.height, width: NotchPanel.area.width, height: NotchPanel.area.height), display: true)
    }

    /// The black shape on the screen, a little larger than it is so that the very edge counts too.
    private var shape: NSRect {
        let z = state.size, f = panel.frame
        return NSRect(x: f.midX - z.width / 2 - 4, y: f.maxY - z.height - 4, width: z.width + 8, height: z.height + 8)
    }

    private func moved(_ e: NSEvent) {
        if e.type == .leftMouseDown { dragCount = NSPasteboard(name: .drag).changeCount; if state.isOpen, state.page == .ask, !shape.contains(NSEvent.mouseLocation) { close() }; return }
        guard !state.locked else { return }
        if e.type == .leftMouseDragged, !state.isOpen {
            // Something is being dragged only if the drag pasteboard changed since the button went down.
            let b = NSPasteboard(name: .drag)
            guard b.changeCount != dragCount, b.types?.contains(.fileURL) == true else { return }
            if shape.insetBy(dx: -40, dy: -24).contains(NSEvent.mouseLocation) { state.page = .shelf; open() }
            return
        }
        check()
    }

    private func check() {
        let now = shape.contains(NSEvent.mouseLocation)
        if now != inside {
            inside = now; since = Date()
            withAnimation(.small) { state.hover = now && !state.isOpen }
            if poll == nil {
                let t = Timer(timeInterval: 1 / 30, repeats: true) { [weak self] _ in self?.tick() }
                RunLoop.main.add(t, forMode: .common); poll = t
            }
        }
    }

    /// Only runs while the mouse is at the notch.
    private func tick() {
        check()
        if inside {
            if state.page == .update, Updates.shared.part != nil { offered = Date().addingTimeInterval(12) }
            if !state.isOpen, Date().timeIntervalSince(since) > 0.09, NSEvent.pressedMouseButtons == 0 { open() }
        } else if state.isOpen {
            if Date().timeIntervalSince(since) > 0.3, Date().timeIntervalSince(openedAt) > 0.5, !holds, NSEvent.pressedMouseButtons == 0 { close() }
        } else { poll?.invalidate(); poll = nil }
    }

    func open() {
        guard !state.isOpen, !state.locked else { return }
        openedAt = Date(); byKey = false
        state.agents.saw()
        state.controls.refresh(); Weather.shared.refresh()
        if Edition.face { state.faceReady = Unlocker.missing == nil }
        withAnimation(.open) { state.pop = nil; state.hover = false; state.isOpen = true }
        panel.ignoresMouseEvents = false
        if Prefs.haptics { NSHapticFeedbackManager.defaultPerformer.perform(.alignment, performanceTime: .now) }
        inside = shape.contains(NSEvent.mouseLocation); since = Date()
        if poll == nil {
            let t = Timer(timeInterval: 1 / 30, repeats: true) { [weak self] _ in self?.tick() }
            RunLoop.main.add(t, forMode: .common); poll = t
        }
    }

    func close() {
        panel.ignoresMouseEvents = true; byKey = false; offered = .distantPast
        withAnimation(.close) { state.isOpen = false; state.agents.reading = nil; state.dropping = false; state.mark = nil }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { [weak self] in if self?.state.isOpen == false { self?.state.page = .home } }
    }

    /// What the unlocker sees becomes what the face at the lock screen does.
    func show(_ look: Unlocker.Look) {
        let locked = Typist.isLocked || look != .off
        if locked, state.taping { MainActor.assumeIsolated { state.recorder.stop() } }
        if locked { state.agents.dropAsks() }
        if locked, !lifted {
            if state.isOpen { close() }
            lifted = true
            panel.ignoresMouseEvents = true
            Private.LockLayer.shared?.raise(panel)
            panel.orderFrontRegardless()
        }
        withAnimation(look == .off ? .close : .open) { state.look = look; state.locked = locked }
        if !locked, lifted {
            lifted = false
            Private.LockLayer.shared?.lower(panel)
            panel.orderFrontRegardless()
        }
    }
}
