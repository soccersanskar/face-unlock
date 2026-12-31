import AppKit
import Combine
import SwiftUI

/// Where the notch of a screen is and how large.
struct Place: Equatable {
    var width: CGFloat, height: CGFloat, real: Bool
    /// A small hole for the camera, as in the MacBook Pro with the touchscreen. macOS shows an island of its own around it.
    var pill = false
    /// How far its middle is from the middle of the screen.
    var shift: CGFloat = 0

    init(width: CGFloat, height: CGFloat, real: Bool) { (self.width, self.height, self.real) = (width, height, real) }
    /// Around a cutout of this size, as macOS tells it. It's the same in every scaling, only in other numbers.
    init(cutout: CGFloat, height: CGFloat, shift: CGFloat = 0) {
        // One point more on each side hides the seam between the drawn black and the real one.
        self.init(width: cutout + 2, height: height, real: true)
        self.shift = shift
        // A notch is about six times as wide as it's high, the hole not even twice. Its island grows to more than
        // double its width while the microphone is on, so what's shown stays outside of that.
        if cutout < 3 * height { (width, pill) = ((cutout * 3.1).rounded(), true) }
    }
    init(_ s: NSScreen) {
        if s.safeAreaInsets.top > 0, let l = s.auxiliaryTopLeftArea, let r = s.auxiliaryTopRightArea {
            self.init(cutout: s.frame.width - l.width - r.width, height: s.safeAreaInsets.top, shift: (l.width - r.width) / 2)
        } else {
            let bar = s.frame.maxY - s.visibleFrame.maxY
            self.init(width: 60, height: bar > 15 && bar < 45 ? bar : 26, real: false)
        }
    }
    /// The screen that was chosen: what macOS calls the main one, the second one, or the one with the pointer. If the second
    /// one is unplugged, it's the main one until it's back.
    static var screen: NSScreen? {
        let all = NSScreen.screens
        switch Prefs.screen {
        case 1: return all.dropFirst().first ?? all.first
        case 2, 3: return all.first { NSMouseInRect(NSEvent.mouseLocation, $0.frame, false) } ?? all.first
        default: return all.first
        }
    }
}

enum Page: String, CaseIterable, Identifiable {
    case home, music, controls, search, weather, claude, calendar, tray, copies, shelf, timer, note, mixer, discord, mirror, health, more, ask, update, news, gizmo, listen
    var id: String { rawValue }
    var symbol: String {
        switch self {
        case .home: return "house"
        case .controls: return "slider.horizontal.3"
        case .search: return "magnifyingglass"
        case .weather: return "cloud.sun"
        case .calendar: return "calendar"
        case .copies: return "doc.on.clipboard"
        case .shelf, .tray: return "tray"
        case .timer: return "timer"
        case .note: return "square.and.pencil"
        case .mixer: return "speaker.wave.2"
        case .discord: return "headphones"
        case .music: return "music.note"
        case .mirror: return "person.crop.square"
        case .claude, .ask: return "sparkle"
        case .update, .news: return "arrow.down.circle.fill"
        case .health: return "cpu"
        case .more: return "ellipsis"
        case .gizmo: return Gizmos.shared.current.symbol
        case .listen: return "mic.fill"
        }
    }
    var name: String {
        switch self {
        case .home: return "Home"
        case .controls: return "Controls"
        case .search: return "Search"
        case .weather: return "Weather"
        case .calendar: return "Calendar"
        case .tray: return "Tray"
        case .copies: return "Copied"
        case .shelf: return "Files"
        case .timer: return "Timer"
        case .note: return "Note"
        case .mixer: return "App volume"
        case .discord: return "Discord"
        case .music: return "Music"
        case .mirror: return "Mirror"
        case .claude: return "Claude"
        case .ask: return "Ask Claude"
        case .update: return "Update"
        case .news: return "What's new"
        case .health: return "This Mac"
        case .more: return "More"
        case .gizmo: return Gizmos.shared.current.name
        case .listen: return "Voice"
        }
    }
    /// The tab it belongs to. Some pages open from another one.
    var tab: Page { self == .listen ? .home : [.mixer, .discord, .mirror, .health].contains(self) ? .controls : self == .music && !Modes.shared.style.musicPage ? .home : [.copies, .shelf, .note].contains(self) ? .tray : self == .ask ? .claude : self == .update || self == .news ? .home : self == .gizmo ? .more : self }
    /// The pages the notch can open on, after Home and the last one.
    static let landings: [Page] = [.copies, .shelf, .timer, .calendar, .note, .search, .weather, .music]
}

/// Something short in the closed notch, on both sides of the real one.
struct Pop: Equatable {
    /// A level has a bar at the right. A card is larger, with two lines under the notch.
    enum Kind: Equatable { case plain, done, wrong, song, level(Double), card }
    var symbol = "", left = "", right = "", tint = Color.white, kind = Kind.plain
    var swatch: Color?
    var picture: NSImage?
    /// Where pointing at it leads, and the part of that page.
    var page: Page?, part: Int?
    /// The app a notification came from. A click leads there.
    var app: String?
    /// Has to be seen, even during a focus timer.
    var pressing = false
    /// Who a card comes from, and the color it's lit in. Without one it's the tint, or the color of the notch.
    var from = "", light: Color?
    /// The notification itself, to press its banner later.
    var notice: Notice?
    /// A card of a mail, with its button, and where that leads once there's no banner to press.
    var mail = false, link: URL?
}
/// A tick or a cross in the open notch.
struct Mark: Equatable { let id = UUID(); var words: String; var bad: Bool; var swatch: Color?; var says = false }

final class NotchState: ObservableObject {
    /// What the screen has. At the left or right the notch is away from the camera, so it looks like on a screen without one.
    @Published var cam = Place(width: 180, height: 32, real: true)
    var place: Place {
        get { cam.real && style.spot != 0 && !locked ? Place(width: 60, height: cam.height, real: false) : cam }
        set { cam = newValue }
    }
    /// A window fills the screen, or the pointer is on its way to what's behind the notch in the menu bar.
    @Published var slim = false
    @Published var aside = false
    /// Only a thin strip is left then. What pops up is still shown in full.
    var thin: Bool { !isOpen && !locked && pop == nil && (aside || slim && !taping) }
    /// How far it has slid out of the screen on its way to another one, or that it's above the edge.
    @Published var away: CGFloat = 0
    @Published var up = false
    var awayRight = false
    @Published var isOpen = false
    /// The tray is never open itself, only one of its three parts.
    @Published var page = Page.home { didSet { if page == .tray { page = trayPage }; if page == .note, merged { page = .copies }; if page.tab == .tray { lastTray = page }; if page != oldValue { Gizmos.shared.keys = false }; Move.turned(oldValue, page, row: row); if page != oldValue { nudge() } } }
    /// When something else changed in the same moment, SwiftUI can stop at the first picture of the way to the new page, until the
    /// next change. So there is one.
    private func nudge() { DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { [weak self] in self?.objectWillChange.send() } }
    private var lastTray = Page.copies
    /// What the tray has in it, and which part of it opens.
    var tray: [Page] { (style.copies ? [.copies] : []) + (style.shelf ? [.shelf] : []) + (style.note ? [.note] : []) }
    var trayPage: Page { trayParts.contains(lastTray) ? lastTray : trayParts.first ?? .home }
    /// The note and what was copied share one page, unless that's switched off.
    var merged: Bool { Gizmos.shared.isOn("clips") && style.copies && style.note }
    var trayParts: [Page] { merged ? tray.filter { $0 != .note } : tray }
    /// Whether a page can be opened at all.
    func has(_ p: Page) -> Bool { p.tab == .tray && p != .tray ? tray.contains(p) : p == .more || p == .gizmo ? rest.count > 1 || Gizmos.shared.grid : tabs.contains(p.tab) }
    /// The buttons under Controls are being chosen.
    @Published var editing = false
    /// Which part of Controls is shown: Main, Tools or This Mac.
    @Published var controlPart = 0
    /// The list of songs under the music is open.
    @Published var songsOpen = false
    /// The open notch stays until it's let go of again.
    @Published var pinned = false
    @Published var hover = false
    @Published var pop: Pop? { didSet { if let p = pop, p.kind == .card, p != oldValue { cards += 1 }; if pop == nil, !pile.isEmpty { pile = [] } } }
    /// The notifications behind the one in front, the newest first. Empty unless several came at once.
    @Published var pile: [Pop] = []
    /// The mails told of lately, by either way they come.
    var mails = MailSeen()
    /// They were just cleared with the pointer on them, so the notch doesn't open until it has been away.
    var hush = false
    /// Goes where a notification of several leads.
    var lead: (Pop) -> Void = { _ in }
    /// Counts the cards, so that a second one arrives as something new.
    private(set) var cards = 0
    /// The color something lights up in: that of the app, or one that fits what it says.
    func light(_ p: Pop) -> Color {
        if !style.appColour { return .white }
        if let l = p.light { return l }
        if p.tint != .white { return p.tint }
        if p.page == .discord { return Color(red: 0.43, green: 0.49, blue: 1) }
        if p.symbol == "sparkle" { return Color(red: 0.85, green: 0.47, blue: 0.34) }
        return ["calendar", "arrow.down", "cloud.rain.fill"].contains(p.symbol) ? Color(red: 0.35, green: 0.67, blue: 1) : .white
    }
    @Published var look = Unlocker.Look.off
    @Published var locked = false
    @Published var dropping = false
    @Published var style = Modes.shared.style { didSet { Letters.current = style.font; Animation.motion = style.motion; if style.spot != oldValue.spot { flowsRight = Self.side(style.spot) > Self.side(oldValue.spot) } } }
    /// How large it may get on its screen, and how large it is.
    var most: CGFloat = 1.5
    var scale: CGFloat { min(most, style.wished) }
    /// How wide the screen is.
    var screen: CGFloat = 1440
    /// The settings have a window of their own. The notch makes way for it.
    func settings(_ p: Part? = nil) {
        guard !locked else { return }
        later(); SettingsWindow.shared.open(p)
    }
    @Published var mark: Mark?
    /// Only for the pictures from the build machine, where nothing points at a tab.
    @Published var named: Page?
    /// The walkthrough, while someone is in it.
    @Published var guide: Guide?
    /// Which part of the timer page is open.
    @Published var timerPart = 0
    /// The music has just stopped. Everything else comes back a moment later, so that skipping a song doesn't make it jump.
    @Published var lingers = false
    /// What can be done with the files that hang over the notch, and which of it they are over.
    @Published var choices: [Converter.Choice] = []
    @Published var over = 0
    var closedStyle: Int { style.closed }
    @Published var faceReady = false

    let music: Music, battery: Battery, copies: Copies, shelf: Shelf, timer: Countdown, controls: Controls, recorder: Recorder, mixer: Mixer, modes: Modes, agents: Agents, ask: AskState, monitor: Monitor, lapse: Lapse, reminders: Reminders, note: Note, search: Search, mirror: Mirror, watch: Watch
    /// With another one it shows what that one knows, on one more screen.
    init(_ twin: NotchState? = nil) {
        music = twin?.music ?? Music()
        battery = twin?.battery ?? Battery()
        copies = twin?.copies ?? Copies()
        shelf = twin?.shelf ?? Shelf()
        timer = twin?.timer ?? Countdown()
        controls = twin?.controls ?? Controls()
        recorder = twin?.recorder ?? Recorder()
        mixer = twin?.mixer ?? Mixer()
        modes = twin?.modes ?? Modes.shared
        agents = twin?.agents ?? Agents.shared
        ask = twin?.ask ?? AskState.shared
        monitor = twin?.monitor ?? Monitor()
        lapse = twin?.lapse ?? Lapse()
        reminders = twin?.reminders ?? Reminders()
        note = twin?.note ?? Note()
        search = twin?.search ?? Search()
        mirror = twin?.mirror ?? Mirror()
        watch = twin?.watch ?? Watch()
        Letters.current = style.font; Animation.motion = style.motion
        // What these know changes the size of the notch.
        let parts: [ObservableObjectPublisher] = [lapse.objectWillChange, reminders.objectWillChange, search.objectWillChange, watch.objectWillChange, Agenda.shared.objectWillChange, Lyrics.shared.objectWillChange, Sender.shared.objectWillChange, DiscordCall.shared.resized, DeskKeeper.shared.resized, Played.shared.objectWillChange, ComingUp.shared.objectWillChange, Gizmos.shared.objectWillChange, Todos.shared.objectWillChange, Spoken.shared.resized]
        for p in parts { p.sink { [weak self] in self?.objectWillChange.send() }.store(in: &ears) }
    }
    private var ears: Set<AnyCancellable> = []
    /// What the notch on another screen has to know from this one.
    func follow(_ s: NotchState) {
        if style != s.style { style = s.style }
        if pop != s.pop { pop = s.pop }
        if pile != s.pile { pile = s.pile }
        if told != s.told { told = s.told }
        if lingers != s.lingers { lingers = s.lingers }
        if up != s.up { up = s.up }
    }

    // MARK: What has to be fetched somewhere else

    /// The calendar or the key that it's waiting for while the person gets it in the browser.
    enum Errand { case calendar, key }
    @Published var errand: Errand?
    private var lookout: Timer?
    /// Opens the page, says what to do there, and takes what's copied as soon as it's the right thing.
    func fetch(_ e: Errand) {
        guard let u = URL(string: e == .calendar ? "https://calendar.google.com/calendar/u/0/r/settings" : "https://platform.claude.com/settings/keys") else { return }
        NSWorkspace.shared.open(u); later()
        withAnimation(.small) { errand = e }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.9) { [weak self] in
            self?.show(e == .calendar ? Pop(symbol: "calendar", left: "Copy the \u{201C}Secret address in iCal format\u{201D}", right: "Click your calendar at the left, then scroll to the bottom. FaceNotch adds it by itself.", kind: .card, pressing: true)
                                      : Pop(symbol: "sparkle", left: "Create a key and copy it", right: "FaceNotch adds it by itself.", kind: .card, pressing: true), for: 14)
        }
        lookout?.invalidate()
        let b = NSPasteboard.general, end = Date().addingTimeInterval(600)
        var seen = b.changeCount
        lookout = Timer.scheduledTimer(withTimeInterval: 0.6, repeats: true) { [weak self] t in
            guard let self, self.errand == e, Date() < end else { t.invalidate(); withAnimation(.small) { self?.errand = nil }; return }
            guard b.changeCount != seen else { return }
            seen = b.changeCount
            guard let s = b.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines) else { return }
            if e == .calendar ? s.contains("calendar.google.com") && Ical.address(s) != nil : s.hasPrefix("sk-ant-") { self.take(s) }
        }
        lookout?.tolerance = 0.2
    }
    /// What was copied, by itself or with the button.
    func take(_ s: String) {
        let e = errand ?? (s.hasPrefix("sk-ant-") ? .key : .calendar)
        if e == .calendar { if let wrong = Agenda.shared.save(s) { return did(wrong, bad: true) }; did("Calendar connected") }
        else { do { try ask.save(s); did("API key saved") } catch { return did(error.localizedDescription, bad: true) } }
        lookout?.invalidate(); lookout = nil
        withAnimation(.small) { errand = nil }
    }
    var openSettings: () -> Void = {}, changed: () -> Void = {}, later: () -> Void = {}, tool: (Tool) -> Void = { _ in }
    enum Tool { case record, text, color, ask }

    var tabs: [Page] {
        var l: [Page] = [.home]
        if style.musicPage { l.append(.music) }
        if style.controls { l.append(.controls) }
        if !tray.isEmpty { l.append(.tray) }
        if style.calendar { l.append(.calendar) }
        if style.weather { l.append(.weather) }
        if style.search { l.append(.search) }
        if style.timer { l.append(.timer) }
        if Edition.ai, style.claude { l.append(.claude) }
        return l
    }
    /// How many of them are in the row. The others are under More.
    static let across = 6
    /// While Claude works, its page takes the last place, unless it has one already.
    var row: [Page] {
        let r = chosen
        guard Edition.ai, r.count == Self.across, !agents.sessions.isEmpty, !r.contains(.claude), tabs.contains(.claude) else { return r }
        return r.dropLast() + [.claude]
    }
    /// The chosen ones first, filled up with others.
    var chosen: [Page] {
        let all = tabs, own = style.row.compactMap(Page.init).filter(all.contains)
        return Array((own + all.filter { !own.contains($0) }).prefix(Self.across))
    }
    var rest: [Page] { let r = row; return tabs.filter { !r.contains($0) } }
    /// What stands behind the row: More, the one of its pages that's open, or the only one there is.
    var last: Page? { let r = rest; return r.contains(page.tab) ? page.tab : r.count > 1 || Gizmos.shared.grid ? .more : r.first }
    /// The page it opens on.
    var landing: Page {
        // During a call its buttons come first.
        if DiscordCall.shared.inCall { return .home }
        let i = style.opensOn
        if i == 1 { return page == .more ? .home : page.tab }
        let p = Page.landings.indices.contains(i - 2) ? Page.landings[i - 2] : .home
        return has(p) ? p : .home
    }
    /// Put away by its keys, until it's asked for again.
    var hidden = false
    var taping: Bool { recorder.state == .on || recorder.state == .starting }

    /// The open notch is laid out at its normal size and then made larger or smaller, so the real one is the other way round in there.
    var inner: Place { Place(width: place.width / scale, height: place.height / scale, real: place.real) }
    /// The tabs are below a real notch, so it only has to be wider than that.
    var openWidth: CGFloat { inner.real ? max(468, inner.width + 150) : 468 }
    static let inset: CGFloat = 20
    /// What's above a page: the camera, the tabs, and the air around them.
    var above: CGFloat { (inner.real ? inner.height + 2 : 12) + 34 }
    /// The widest it can get, for the window around it.
    var widest: CGFloat { openWidth }
    /// -1 is the left, 1 the right.
    static func side(_ spot: Int) -> CGFloat { spot == 1 ? -1 : spot == 2 ? 1 : 0 }
    /// Where each edge of the notch is going. They get there one after the other, so it flows over like a drop.
    var goal: CGFloat { locked ? 0 : Self.side(style.spot) }
    private(set) var flowsRight = true
    /// How far a side is from the middle. The outer edge stays where it is, and the notch opens towards the middle.
    var reach: CGFloat {
        let b = bubbles, out = [b.left, b.right].map { $0.reduce(0) { $0 + wide($1) + 4 } }.max() ?? 0
        return max(0, screen / 2 - Self.margin - size.width / 2 - out)
    }
    static let margin: CGFloat = 24
    var lean: CGFloat { goal * reach }
    /// How large it may get on a screen, so that nothing of it is outside.
    func fit(_ screen: CGSize) {
        self.screen = screen.width
        most = 1.5
        var k = min(1.5, (screen.width - 60) / widest, (screen.height - 40) / 560)
        // Open at a side it ends before the camera.
        if cam.real, style.spot != 0 { k = min(k, ((screen.width - cam.width) / 2 - abs(cam.shift) - Self.margin - 14) / max(widest, openWidth)) }
        most = max(0.6, k)
    }
    /// What's going on with Claude Code, for the closed notch.
    var light: AgentSession.Doing? { Edition.ai && closedStyle != 2 && !thin ? agents.light : nil }

    /// The part of the lock screen animation that needs room under the notch.
    /// What face unlock says when it didn't work.
    // A face that isn't known only shakes. Words are for when there's something to do.
    var faceWords: String? { if case .paused(let s) = look { return s }; return nil }
    var showsFace: Bool { locked && look != .off && look != .resting }

    var playing: Bool { music.track?.playing == true || lingers && music.track != nil }

    /// What goes on, the most important first. Music comes before everything. Claude isn't part of it, that always has a bubble of its own.
    enum Sign: Equatable { case claude, call, song, tape, timer, watch, load, device, weather }
    var going: [Sign] {
        var l: [Sign] = []
        if playing { l.append(.song) }
        if taping { l.append(.tape) }
        if timer.active { l.append(.timer) }
        if lapse.active { l.append(.watch) }
        if style.progress, watch.loading != nil { l.append(.load) }
        return l
    }
    /// The one thing that stands in the closed notch. A headset and the weather only when nothing else goes on.
    var sign: Sign? {
        if let g = going.first { return g }
        if closedStyle != 0 { return nil }
        if style.gadgetSign, monitor.gadgets.contains(where: \.worn) { return .device }
        return style.closedWeather && Weather.shared.now != nil && ![slots.0, slots.1, slots.2].contains(4) ? .weather : nil
    }
    /// And one more in a small bubble next to it.
    var second: Sign? {
        guard style.split, closedStyle != 2, !thin, pop == nil, !isOpen, !locked, going.count > 1 else { return nil }
        return going[1]
    }

    /// The bubbles at the left and at the right, from left to right. Claude is always at the right, and the second thing goes to the left then.
    var bubbles: (left: [Sign], right: [Sign]) {
        let claude: [Sign] = light != nil && !isOpen && !locked && pop?.kind != .card ? [.claude] : [], other = second.map { [$0] } ?? []
        // A call is always at the left, next to the notch. One click there leads to its buttons.
        let call: [Sign] = DiscordCall.shared.inCall && Prefs.callSign && closedStyle != 2 && !thin && !isOpen && !locked && pop?.kind != .card ? [.call] : []
        return claude.isEmpty ? (call, other) : (other + call, claude)
    }
    /// What just happened with Claude. Its bubble grows for it and says it.
    struct News: Equatable { var name: String, words: String, doing: AgentSession.Doing }
    @Published var told: News?
    func tell(_ n: News) {
        withAnimation(.open) { told = n }
        DispatchQueue.main.asyncAfter(deadline: .now() + 5) { [weak self] in if self?.told == n { withAnimation(.close) { self?.told = nil } } }
    }
    var bubbleHeight: CGFloat { max(20, place.height - 6) }
    func wide(_ s: Sign) -> CGFloat {
        guard s == .claude, let t = told else { return bubbleHeight }
        return bubbleHeight + 14 + min(120, Letters.wide(t.name, 12, .semibold)) + 6 + Letters.wide(t.words, 12, .semibold)
    }

    /// What stands at the left, in the middle and at the right.
    var slots: (Int, Int, Int) {
        var (l, m, r) = (style.left, style.middle, style.right)
        // The camera is where the line would be, so each half goes to its own side.
        if m == 8, place.real { m = 1; if l == 0 { l = 2 } }
        // A battery that's nearly empty shows up by itself.
        if r == 0, l != 3, m != 3, let p = battery.power, p.percent <= 20, !p.plugged, !p.charging { r = 3 }
        // Nothing is said twice.
        if Style.same(m, l) { m = 0 }
        if Style.same(r, l) || Style.same(r, m) { r = 0 }
        return (l, m, r)
    }

    /// What there is to say at one of the three places: 1 the time, 2 the date, 3 the battery, 4 the weather, 5 Claude's limit, 7 the next meeting, 8 the date and the time. While music plays only the time may stay.
    func shows(_ slot: Int) -> Bool {
        if sign == .song { return slot == 1 && style.keepTime }
        if closedStyle != 0 { return false }
        switch slot {
        case 1, 2, 8: return true
        case 3: return battery.power != nil
        case 4: return Weather.shared.now != nil
        case 5: return Edition.ai && limit != nil
        case 7: return next != nil
        default: return false
        }
    }
    /// Claude's five hours, in percent.
    var limit: Int? { agents.limits.first { $0.agent == "Claude" }?.hours.map { Int($0.rounded()) } }
    /// The meeting that comes next, within twelve hours.
    var next: Meeting? { style.calendar ? Agenda.shared.list.first { $0.start.timeIntervalSinceNow < 43_200 } : nil }

    /// How wide it is there.
    private func wide(_ slot: Int, _ now: Date) -> CGFloat {
        guard shows(slot) else { return 0 }
        func words(_ s: String) -> CGFloat { Letters.wide(s, 12.5, .semibold) }
        switch slot {
        case 1: return Letters.wide(Words.time(now, style, seconds: style.seconds == 2), 12.5, .semibold, style.font)
        case 2: return Letters.wide(Words.date(now, style.dateAs), 12.5, .semibold, style.font)
        case 3: return 28
        case 8: return wide(2, now) + 9 + wide(1, now)
        case 4: return 23 + words(Weather.shared.degrees(Weather.shared.now?.degrees ?? 0))
        case 5: return 20 + words("\(limit ?? 0)%")
        case 7: return 20 + min(100, words(next.map { $0.when(now) } ?? ""))
        default: return 0
        }
    }
    /// The number that belongs to the sign, next to it.
    private var count: CGFloat {
        switch sign { case .timer: return Letters.wide("88:88", 12.5, .semibold); case .watch: return Letters.wide("88:88", 12.5, .semibold); case .tape: return Letters.wide("88:88", 12.5, .semibold); case .load: return watch.loading ?? -1 < 0 ? 0 : Letters.wide("100%", 12.5, .semibold); default: return 0 }
    }
    /// Headphones that are about to go quiet are worth a sign even next to music.
    var lowGadget: Bool { style.gadgetSign && monitor.gadgets.contains { $0.worn && ($0.battery ?? 100) <= 15 } }
    /// Some app uses the microphone or the camera, and the dot for it is wanted.
    var inUse: Bool { style.sensors && (watch.mic || watch.camera) }
    private var bare: Bool { closedStyle == 2 && !taping }

    /// One thing in the closed notch.
    enum Piece: Hashable { case dot, sign, title, gadget, bars, count, slot(Int) }
    /// What really shows in the closed notch, in up to three groups from left to right. Beside a camera it's two, one at each side of it.
    /// A single thing stands in the middle, two stand at the ends, and with three the second one is exactly in the middle.
    var pieces: [[Piece]] {
        if bare { return inUse ? (place.real ? [[], [.dot]] : [[.dot]]) : [] }
        if sign == .song {
            var left: [Piece] = [.sign], right: [Piece] = []
            if style.songTitle, closedStyle == 0 { left.append(.title) }
            if style.keepTime { right.append(.slot(1)) }
            if lowGadget { right.append(.gadget) }
            if inUse { right.append(.dot) }
            right.append(.bars)
            return [left, right]
        }
        let s = slots
        // A number that runs takes the place of the time.
        var first: [Piece] = sign == nil ? [] : [.sign], second: [Piece] = [], third: [Piece] = []
        if shows(s.0) { first.append(.slot(s.0)) }
        if count > 0 { second = [.count] } else if shows(s.1) { second = [.slot(s.1)] }
        if shows(s.2) { third = [.slot(s.2)] }
        var l: [[Piece]] = [first, second, third].filter { !$0.isEmpty }
        let dot: [Piece] = inUse ? [.dot] : []
        guard place.real else {
            // The dot belongs to the first thing. By itself it's in the middle.
            if inUse { if l.isEmpty { l = [[.dot]] } else { l[0].insert(.dot, at: 0) } }
            return l
        }
        switch l.count {
        case 0: return inUse ? [[], dot] : []
        case 1: return l[0].contains(.sign) ? [l[0], dot] : [dot, l[0]]
        default: if inUse { l[0].insert(.dot, at: 0) }; return [l[0], l[1] + (l.count > 2 ? l[2] : [])]
        }
    }
    /// How long a title may make the notch before it glides. Beside a camera there's less room.
    private var longest: CGFloat { place.real ? 118 : 180 }
    static let edge: CGFloat = 14, between: CGFloat = 7, apart: CGFloat = 20
    private func wide(_ l: [Piece], _ now: Date) -> CGFloat {
        l.reduce(CGFloat(0)) { (sum: CGFloat, p: Piece) -> CGFloat in
            switch p {
            case .dot: return sum + 6
            case .sign: return sum + (sign == .song ? 20 : sign == .weather ? 23 + Letters.wide(Weather.shared.degrees(Weather.shared.now?.degrees ?? 0), 12.5, .semibold) : 18)
            case .title: return sum + min(longest, ceil(Glide.width(music.track?.title ?? "", 12.5, .semibold)) + 1)
            case .gadget: return sum + 16
            case .bars: return sum + 18
            case .count: return sum + count
            case .slot(let n): return sum + wide(n, now)
            }
        } + Self.between * CGFloat(max(0, l.count - 1))
    }
    /// How wide the closed notch is where there's no camera.
    private var across: CGFloat {
        let now = Date(), w = pieces.map { wide($0, now) }, all = closedStyle == 0
        switch w.count {
        case 0: return 90
        case 1: return max(pieces[0] == [.dot] ? 90 : 112, w[0] + 60)
        case 2: return max(!all ? 130 : sign == .song ? 220 : 180, w[0] + w[1] + Self.apart + 2 * Self.edge)
        default: return max(220, 2 * max(w[0], w[2]) + w[1] + 2 * Self.apart + 2 * Self.edge)
        }
    }

    /// How much is shown at each side of a real notch while it's closed. Both sides are equal, or it would sit crooked.
    var wing: CGFloat {
        if locked { return showsFace ? 14 : 0 }
        if let p = pop {
            switch p.kind {
            case .plain, .level: return min(150, max(104, Glide.width(p.left, 12.5, .semibold) + 46, Glide.width(p.right, 12.5, .semibold) + 24))
            case .song: return 150
            case .card: return 75
            case .done, .wrong: return min(190, max(64, Glide.width(p.right, 12.5, .semibold) + 26))
            }
        }
        if closedStyle == 2 && !inUse && (!taping || !place.real) || thin { return 0 }
        let now = Date(), r = pieces, most = r.map { wide($0, now) }.max() ?? 0
        return most == 0 ? 0 : r == [[], [.dot]] ? 26 : min(172, max(44, most + Self.edge + 12))
    }

    /// The thin line under the closed notch: how far the song is, the timer, or a download.
    var line: (from: Date, part: (Date) -> Double, tint: Color)? {
        guard pop == nil, !isOpen, !locked, !thin, closedStyle != 2 else { return nil }
        switch sign {
        case .song: guard style.songLine, let t = music.track, t.length > 0 else { return nil }; return (Date(), { t.position($0) / t.length }, music.tint)
        case .timer where style.progress && timer.total > 0: let t = timer; return (Date(), { 1 - t.left($0) / max(1, t.total) }, .orange)
        case .load: guard let l = watch.loading, l >= 0 else { return nil }; return (Date(), { _ in l }, style.tint)
        default: return nil
        }
    }

    /// Something short whose words are too long to stand beside the camera. They go below it, and the notch grows down for them.
    struct Hang { var words: String; var rows: Int; var room: CGFloat; var size: CGSize }
    func hang(_ p: Pop) -> Hang? {
        func long(_ s: String, _ most: CGFloat) -> Bool { Glide.width(s, 12.5, .semibold) > most }
        let words: String
        switch p.kind {
        case .plain: guard long(p.left, 104) || long(p.right, 126) else { return nil }; words = [p.left, p.right].filter { !$0.isEmpty }.joined(separator: " \u{00B7} ")
        case .done, .wrong: guard long(p.right, 164) else { return nil }; words = p.right
        case .song: guard long(p.left, place.real ? 102 : 150) || long(p.right, place.real ? 128 : 110) else { return nil }; words = [p.left, p.right].filter { !$0.isEmpty }.joined(separator: " \u{00B7} ")
        case .level, .card: return nil
        }
        // Beside a camera the picture stays at its side. Without one it's in front of the words.
        let width = max(place.real ? place.width + 120 : 0, 340), room = width - 2 * 22 - (place.real ? 0 : 30)
        let rows = Letters.rows(words, 12.5, .semibold, room, most: 3), tall = CGFloat(rows) * 16
        return Hang(words: words, rows: rows, room: room, size: CGSize(width: width, height: place.real ? place.height + tall + 10 : max(38, tall + 18)))
    }

    /// The visible black shape, without the small curves that join it to the edge of the screen.
    var size: CGSize {
        let h = place.height
        if showsFace {
            // 176 by 142, or as much as the camera and the words need. Low enough to stay above the date and clock of the lock screen.
            let wide = faceWords.map { Glide.width($0, 12.5, .medium) + 32 } ?? 0
            return CGSize(width: max(176, wide, place.real ? place.width : 0), height: 142 + (faceWords == nil ? 0 : 20))
        }
        if locked { return CGSize(width: place.width, height: place.real && !place.pill ? h : 0) }
        if isOpen {
            var body: CGFloat
            switch page {
            case .home: body = HomePage.height(self)
            case .controls: body = ControlsPage.height(self)
            case .health: body = 204
            case .more: body = MorePage.height(self)
            case .gizmo: body = GizmoPage.height()
            case .weather: body = Weather.shared.now == nil ? 168 : 258
            case .mixer: body = 236
            case .discord: body = DiscordPage.height(DiscordCall.shared)
            case .music: body = MusicPage.height(self)
            case .tray, .copies: body = 230 + (watch.loading == nil ? 0 : 54) + (merged ? ClipsPage.more : 0)
            case .shelf: body = (Sender.shared.on ? 246 : 230) + (watch.loading == nil ? 0 : 54)
            case .timer: body = timerPart == 2 ? 30 + 42 + 9 + 38 + 26 + 4 + RemindersPart.height(reminders.list.count) : 192
            case .search: body = SearchPage.height(search)
            case .calendar: body = 244
            case .note: body = 246 + (watch.loading == nil ? 0 : 54)
            case .mirror: body = 330
            case .claude: body = AgentsPage.height(agents, openWidth - 40)
            case .ask: body = AskPage.height(ask, openWidth - 40)
            case .update: body = UpdatePage.height(Updates.shared)
            case .news: body = NewsPage.height
            case .listen: body = SpokenPage.height()
            }
            return CGSize(width: openWidth * scale, height: (above + 2 + body + (guide == nil ? 0 : Guide.height)) * scale)
        }
        if pop?.kind == .card { return CGSize(width: max(place.real ? place.width + 150 : 0, CardView.width), height: (place.real ? h - 6 : 6) + CardView.height(pop!) + (spread ? Pile.height(pile.count) : 0)) }
        if let p = pop, let d = hang(p) { return d.size }
        let under: CGFloat = line == nil ? 0 : 4
        // With nothing to say, macOS' own island stands there alone.
        if place.pill, wing == 0 { return CGSize(width: place.width, height: 0) }
        // A twentieth lower than the camera, so there's an edge below it that can have a color.
        if place.real { return CGSize(width: place.width + 2 * wing, height: h + under + (place.pill || thin ? 0 : (h * 0.05).rounded(.up)) + (hover ? 3 : 0)) }
        if pop != nil { return CGSize(width: max(300, 2 * wing + 30), height: max(h, 38)) }
        if thin { return hover ? CGSize(width: 112, height: 10) : CGSize(width: 104, height: 7) }
        if pieces.isEmpty { return CGSize(width: 90, height: hover ? 8 : 4) }
        return CGSize(width: across, height: h + under + (hover ? 2 : 0))
    }

    func go(_ p: Page) { withAnimation(.open) { page = p } }

    /// Opens what was found, copies the answer of a sum, or asks Claude.
    func open(_ f: Found) {
        switch f.kind {
        case .sum: put(f.open); did("\(f.name) copied", says: true)
        case .ask:
            if ask.hasKey { ask.clear(); ask.question = f.name; ask.send() }
            go(.ask)
        case .app, .file:
            search.count(f)
            // Without waiting for it: a slow app or a file on a server would hold the notch still, open.
            NSWorkspace.shared.open(URL(fileURLWithPath: f.open), configuration: NSWorkspace.OpenConfiguration()) { [weak self] _, wrong in
                if wrong != nil { DispatchQueue.main.async { self?.did("Couldn't open it", bad: true) } }
            }
            later()
        }
    }
    private func put(_ s: String) { NSPasteboard.general.clearContents(); NSPasteboard.general.setString(s, forType: .string) }

    /// Copies it again, and puts it where the cursor is if macOS lets this app press keys.
    func use(_ c: Copy) {
        // The keyboard goes back first, so that what's pasted lands in the app in front.
        Gizmos.shared.keys = false
        withAnimation(.small) { copies.use(c) }
        if Prefs.pasteOnClick, Typist.allowed { DispatchQueue.main.asyncAfter(deadline: .now() + 0.18) { self.paste() } }
    }
    var paste: () -> Void = {}

    /// Files that were dropped here.
    func drop(_ files: [URL], _ what: Converter.What) {
        if what == .keep { shelf.add(files); return }
        did("Working on it", says: true)
        let spare = FileManager.default.urls(for: .downloadsDirectory, in: .userDomainMask).first ?? FileManager.default.temporaryDirectory
        DispatchQueue.global(qos: .userInitiated).async {
            let r = Result { try Converter.run(what, files, spare: spare) }
            DispatchQueue.main.async {
                switch r {
                case .success(let r): withAnimation(.open) { self.shelf.add(r.made) }; self.did(r.words, says: true)
                case .failure(let e): self.did((e as? Converter.Problem)?.words ?? "That didn't work", bad: true)
                }
            }
        }
    }

    /// Says that a change took effect, or that it didn't.
    func did(_ words: String, bad: Bool = false, swatch: Color? = nil, says: Bool = false) {
        guard isOpen else {
            // Too long for one side of the closed notch, so it gets a line of its own.
            if swatch == nil, Glide.width(words, 12.5, .semibold) > 160 { show(Pop(symbol: bad ? "xmark" : "checkmark", left: words, tint: bad ? .red : .white, kind: .card), for: 4.5) }
            else { show(Pop(right: words, kind: bad ? .wrong : .done, swatch: swatch), for: bad ? 4.5 : 2.2) }
            return
        }
        let m = Mark(words: words, bad: bad, swatch: swatch, says: says)
        withAnimation(.small) { mark = m }
        DispatchQueue.main.asyncAfter(deadline: .now() + (bad || says ? words.count > 34 ? 7 : 4 : 1.7)) { [weak self] in if self?.mark == m { withAnimation(.small) { self?.mark = nil } } }
    }

    func show(_ p: Pop, for seconds: Double = 2.6) {
        guard !isOpen, !locked, !hidden else { return }
        if style.focus, timer.active, !p.pressing { return }
        // Something small doesn't push away what has to be read.
        if pop?.kind == .card, p.kind != .card, !p.pressing { return }
        withAnimation(.open) { pile = Pile.behind(pop, pile, p); pop = p }
        // What's long takes longer to read.
        let over = p.kind == .card ? CardView.line(p) - CardView.space(p) : 0
        fade(p, over > 0 ? min(16, max(seconds, Glide.rest + 1 + over / Glide.speed)) : hang(p) != nil ? max(seconds, 4.5) : seconds)
    }
    /// The newest wait counts. The same thing shown again, such as Caps Lock on, off and on, isn't ended by the first one's.
    private var wait = 0
    private func fade(_ p: Pop, _ seconds: Double) {
        wait += 1
        let mine = wait
        DispatchQueue.main.asyncAfter(deadline: .now() + seconds) { [weak self] in
            guard let self, self.wait == mine, self.pop == p else { return }
            // Several of them stay as long as somebody points at them.
            if self.spread || !self.pile.isEmpty && MenuWatch.shared.open { return self.fade(p, 1) }
            withAnimation(.close) { self.pop = nil }
        }
    }
    /// Takes one out of several. The next one comes to the front.
    func toss(_ p: Pop) {
        hush = true
        withAnimation(.gap) {
            if p != pop { pile.removeAll { $0.key == p.key }; return }
            guard let n = pile.first else { pop = nil; return }
            pile.removeFirst(); pop = n; fade(n, 4)
        }
    }
}

/// The outline of a notch: it curves out into the edge of the screen at the top and is round at the bottom.
struct NotchShape: Shape {
    var top: CGFloat, bottom: CGFloat, island = false
    var animatableData: AnimatablePair<CGFloat, CGFloat> { get { .init(top, bottom) } set { top = newValue.first; bottom = newValue.second } }
    func path(in r: CGRect) -> Path {
        if island { let x = r.insetBy(dx: min(top, r.width / 4), dy: 0); return Path(roundedRect: x, cornerRadius: min(max(bottom, 4), x.height / 2), style: .continuous) }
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
    /// Room for the notch at its largest. The rest is see-through and lets every click pass.
    static var area = CGSize(width: 900, height: 640)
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
    // Liquid glass is only clear in a window that macOS draws as the active one, which this one never is. Otherwise it's a flat
    // gray. These are AppKit's own questions about that, without a public way. A macOS that doesn't ask them isn't changed.
    @objc(_hasActiveAppearance) func looksActive() -> Bool { true }
    @objc(_hasActiveAppearanceIgnoringKeyFocus) func looksActiveWithoutKeys() -> Bool { true }
    override var canBecomeKey: Bool { types }
    override var canBecomeMain: Bool { false }
    // macOS would otherwise push the window down, below the menu bar.
    override func constrainFrameRect(_ r: NSRect, to s: NSScreen?) -> NSRect { r }
}

final class HostView<V: View>: NSHostingView<V> {
    /// The window keeps its size, so nobody has to work out how small or large the notch could be. That's a sixth of each step otherwise.
    required init(rootView: V) { super.init(rootView: rootView); sizingOptions = [] }
    @available(*, unavailable) required init?(coder: NSCoder) { nil }
    // The first click has to work, because this window is never the active one.
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override var safeAreaInsets: NSEdgeInsets { NSEdgeInsets() }
}

/// Puts the notch on the screen, opens it when it's pointed at and lifts it above the lock screen.
final class NotchController {
    let state = NotchState(), panel = NotchPanel()
    private(set) lazy var tools = Tools(self)
    private var calm: DispatchWorkItem?, keyed = false, at: NSScreen?, closedAt = Date.distantPast
    /// The closed notch on the other screens, when it's on all of them. The one under the pointer is always the real one.
    private final class Twin { let state: NotchState, panel = NotchPanel(); init(_ s: NotchState) { state = NotchState(s) } }
    private var twins: [NSNumber: Twin] = [:]
    private var song = "", watchers: [AnyCancellable] = []
    private let volumeKeys = VolumeKeys()
    private var monitors: [Any] = [], poll: Timer?, covers: Timer?, travels = false, trip = 0, inside = false, since = Date(), byKey = false, lifted = false, dragCount = 0, openedAt = Date.distantPast, offered = Date.distantPast

    private var shown = false
    /// The closed notch itself, before anything it tells about has been asked for.
    func appear() {
        if shown { return }
        shown = true
        panel.contentView = HostView(rootView: NotchView(state: state, music: state.music, battery: state.battery, timer: state.timer, recorder: state.recorder, monitor: state.monitor))
        Launch.mark("view")
        // Without a notch, all there is to see is the face on the lock screen.
        if !Edition.notch { state.hidden = true }
        put()
        Launch.mark("placed")
        state.page = state.landing
        if Edition.notch {
            // It comes down from the edge.
            state.up = true; panel.orderFrontRegardless()
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.02) { [weak self] in
                withAnimation(.open) { self?.state.up = false }
                Launch.mark("coming down")
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { Launch.mark("in sight") }
            }
        }
    }
    func start() {
        appear()
        NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in self?.put() }
        if !Edition.notch { return }
        Spoken.shared.notch = self
        watchers.append(state.objectWillChange.receive(on: DispatchQueue.main).sink { [weak self] _ in self?.echo() })
        let moves: NSEvent.EventTypeMask = [.mouseMoved, .leftMouseDragged]
        // Nobody looks into the mirror on a sleeping Mac, so it closes and the camera goes off.
        for n in [NSWorkspace.willSleepNotification, NSWorkspace.screensDidSleepNotification, NSWorkspace.sessionDidResignActiveNotification] {
            watchers.append(NSWorkspace.shared.notificationCenter.publisher(for: n).sink { [weak self] _ in
                DispatchQueue.main.async { if let self, self.state.isOpen, self.state.page == .mirror { self.close() } }
            })
        }
        let guardian = Timer(timeInterval: 3, repeats: true) { [weak self] _ in self?.heal() }
        guardian.tolerance = 1; RunLoop.main.add(guardian, forMode: .common)
        // Following the mouse needs no permission, unlike the keyboard.
        if let m = NSEvent.addGlobalMonitorForEvents(matching: moves.union(.leftMouseDown), handler: { [weak self] e in self?.moved(e) }) { monitors.append(m) }
        if let m = NSEvent.addLocalMonitorForEvents(matching: moves.union(.leftMouseDown), handler: { [weak self] e in
            guard let self else { return e }
            if e.type != .leftMouseDown { self.moved(e); return e }
            // Several notifications have buttons of their own.
            if e.window === self.panel, !self.state.isOpen, !self.state.pile.isEmpty { return e }
            // A click in this app's own windows isn't heard of by the monitor above, and search stayed open over them.
            // The dock has a button that opens and closes it, so a click there is left to that.
            if self.state.isOpen, self.state.page == .search, let w = e.window, w !== self.panel, w is DeskPanel || w.styleMask.contains(.titled) { self.moved(e); return e }
            // Closed, it only gets a click when it's set to open by one.
            if e.window === self.panel, !self.state.isOpen { if !self.follow() { self.toMusic(); self.open() }; return nil }
            return e
        }) { monitors.append(m) }
        // Another app in front takes the keyboard with it, so nothing could be typed into search and Esc did nothing.
        watchers.append(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didActivateApplicationNotification).sink { [weak self] n in
            let app = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication
            DispatchQueue.main.async {
                guard let self, app?.processIdentifier != getpid(), self.state.isOpen, self.state.page == .search, !self.state.pinned, self.state.guide == nil,
                      Date().timeIntervalSince(self.openedAt) > 0.5 else { return }
                self.close()
            }
        })
        state.battery.onPlug = { [weak self] p in if self?.state.style.powerPop == true { self?.state.show(Pop(symbol: "bolt.fill", left: "Charging", right: "\(p.percent)%", tint: .green)) } }
        state.battery.onLow = { [weak self] p in if self?.state.style.powerPop == true { self?.state.show(Pop(symbol: "battery.25percent", left: "Low battery", right: "\(p.percent)%", tint: .orange), for: 4) } }
        state.timer.onDone = { [weak self] in
            guard let s = self?.state else { return }
            s.show(Pop(symbol: "timer", left: "Time's up", right: "0:00", tint: .orange, page: .timer, part: 0, pressing: true), for: 8)
        }
        state.tool = { [weak self] t in MainActor.assumeIsolated { switch t { case .record: self?.tools.record(); case .text: self?.tools.grab(); case .color: self?.tools.pick(); case .ask: self?.askClaude() } } }
        state.modes.onChange = { [weak self] s in withAnimation(.open) { self?.state.style = s }; self?.put(); self?.readers() }
        watchers += [state.music.$track.receive(on: DispatchQueue.main).sink { [weak self] t in self?.heard(t) },
                    state.$page.combineLatest(state.$isOpen).map { $0 == .mixer && $1 }.removeDuplicates().sink { [weak self] on in self?.state.mixer.follow(on) },
                    state.$page.combineLatest(state.$isOpen).map { $0 == .discord && $1 }.removeDuplicates().receive(on: DispatchQueue.main).sink { DiscordCall.shared.follow($0) },
                    state.$page.combineLatest(state.$isOpen).map { ($0 == .controls || $0 == .health) && $1 }.removeDuplicates().sink { [weak self] on in self?.state.monitor.follow(on) },
                    state.$page.combineLatest(state.$isOpen, state.ask.$hasKey, Gizmos.shared.$keys).map { Self.wantsKeys($0, open: $1, key: $2, asked: $3) }.removeDuplicates().receive(on: DispatchQueue.main).sink { [weak self] on in self?.typing(on) }]
        if let m = NSEvent.addLocalMonitorForEvents(matching: .keyDown, handler: { [weak self] e in
            guard let self, e.window === self.panel else { return e }
            if e.keyCode == 53 { self.close(); return nil }
            if self.state.page == .search, e.keyCode == 125 || e.keyCode == 126 { self.state.search.move(e.keyCode == 125 ? 1 : -1); return nil }
            self.keyed = true
            return e
        }) { monitors.append(m) }
        state.later = { [weak self] in self?.close() }
        state.monitor.did = { [weak self] t, bad in self?.state.did(t, bad: bad) }
        let call = DiscordCall.shared
        call.did = { [weak self] t, bad in self?.state.did(t, bad: bad) }
        call.close = { [weak self] in self?.close() }
        call.show = { [weak self] p in self?.state.show(p, for: 14) }
        call.gone = { [weak self] in if let s = self?.state, s.page == .discord { s.go(.controls) } }
        call.turned = { [weak self] in if let s = self?.state, !s.isOpen { s.page = s.landing } }
        call.keyboard = { [weak self] on in self?.borrow(on) ?? false }
        call.start()
        listen()
        Weather.shared.start(); Agenda.shared.start(); state.reminders.start(); state.watch.start(); state.monitor.refresh()
        watchMore()
        _ = MenuWatch.shared; state.lead = { [weak self] p in self?.lead(p) }
        state.music.start(); state.battery.start(); state.copies.start(); state.controls.refresh()
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.2) { [weak self] in self?.warm([.home, .controls, .weather, .calendar, .copies, .music, .more]) }
        DispatchQueue.main.asyncAfter(deadline: .now() + 2) { [weak self] in if let s = self?.state, s.has(.search) { s.search.gather() } }
    }
    /// The first time a page is drawn takes several times as long as every time after. So each is drawn once where nobody sees it, one after the other.
    private func warm(_ l: [Page]) {
        guard let p = l.first else { return }
        if !state.isOpen, !state.locked, p == .home || state.has(p) {
            MainActor.assumeIsolated {
                let r = ImageRenderer(content: OpenView(page: p, state: state, music: state.music, battery: state.battery, timer: state.timer, recorder: state.recorder)
                    .frame(width: state.openWidth, height: 380).foregroundStyle(.white).environment(\.style, state.style).environment(\.colorScheme, .dark))
                r.scale = at?.backingScaleFactor ?? 2
                _ = r.cgImage
            }
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.25) { [weak self] in self?.warm(Array(l.dropFirst())) }
    }

    // MARK: What pops up

    private func watchMore() {
        let w = state.watch
        state.paste = { [weak self] in self?.paste() }
        EdgeBars.shared.follow()
        w.onVolume = { [weak self] v, muted in self?.volumeChanged(v, muted) }
        volumeKeys.takes = { [weak self] _ in self?.showsVolume ?? false }
        volumeKeys.turn = { [weak self] v, muted in
            guard let s = self?.state else { return }
            s.controls.apply(v, muted: muted)
            s.watch.heardVolume()
            // Also at 0 and at the top, where nothing changes.
            self?.volumeChanged(v, muted)
        }
        w.onLook = { [weak self] in self?.followVolumeKeys() }
        w.onCaps = { [weak self] on in if self?.state.style.capsPop == true { self?.state.show(Pop(symbol: on ? "capslock.fill" : "capslock", left: "Caps Lock", right: on ? "On" : "Off"), for: 1.6) } }
        w.onDevices = { [weak self] in self?.state.monitor.refresh() }
        state.monitor.news = { [weak self] g, came in
            guard let s = self?.state, s.style.gadgetPop else { return }
            s.show(Pop(symbol: g.symbol, left: g.name, right: came ? g.battery.map { "\($0)%" } ?? "Connected" : "Gone", page: .controls), for: 3)
        }
        w.onFile = { [weak self] u in
            guard let s = self?.state, s.style.downloadPop else { return }
            if s.style.shelf { s.shelf.add([u]) }
            s.show(Pop(symbol: "arrow.down", left: u.lastPathComponent, right: s.style.shelf ? "Downloaded, in the tray" : "Downloaded", kind: .card, picture: NSWorkspace.shared.icon(forFile: u.path), page: s.style.shelf ? .shelf : nil), for: 6)
        }
        w.onNotice = { [weak self] n in
            guard let s = self?.state, s.style.alerts, !n.app.hasPrefix("FaceNotch") else { return false }
            let from = NSWorkspace.shared.runningApplications.first { $0.localizedName == n.app }?.bundleURL?.path ?? (n.app.isEmpty ? nil : NSWorkspace.shared.fullPath(forApplication: n.app))
            if let who = DiscordCall.caller(n) {
                let icon = from.map { NSWorkspace.shared.icon(forFile: $0) }
                let p = Pop(symbol: "phone.fill", left: s.style.alertText ? who : "Discord", right: "Incoming call", kind: .card, picture: icon, app: from ?? "", pressing: true, from: "Discord", light: Color(red: 0.43, green: 0.49, blue: 1), notice: n)
                s.show(p, for: 30)
                return s.pop == p
            }
            if let m = Mail.of(n, bundle: from.flatMap { Bundle(path: $0)?.bundleIdentifier }) {
                return s.mail(m.service, from: m.from, subject: m.subject, inbox: false, app: from ?? "", link: m.link, notice: n)
            }
            let icon = from.map { NSWorkspace.shared.icon(forFile: $0) }
            let told = s.style.alertText
            s.show(Pop(symbol: "bell.fill", left: told ? n.title : n.app.isEmpty ? "Notification" : n.app, right: told ? n.text : "New notification", kind: .card, picture: icon, app: from ?? "", from: n.app, light: icon.map { IconTint.of($0, key: from ?? "") }, notice: n), for: 6)
            // An older card may still be there when this one was turned away. Its banner then has to stay.
            return s.pop?.notice == n
        }
        MailAccounts.shared.came = { [weak self] service, from, subject in
            guard let self else { return }
            self.waitingMail = Array((self.waitingMail + [(service, from, subject)]).suffix(3))
            if self.waitingMail.count == 1 { self.deliverMail() }
        }
        MailAccounts.shared.refused = { [weak self] service in
            self?.state.show(Pop(symbol: "envelope", left: "\(service.name) refused the password", right: "Add the account again in Settings, Notifications", tint: .orange, kind: .card), for: 9)
        }
        MailAccounts.shared.start()
        Agenda.shared.ticked = { [weak self] in self?.tellAhead() }
        Stocks.shared.moved = { [weak self] title, words, up in self?.tellStock(title, words, up) ?? false }
        state.reminders.hidden = { [weak self] in self?.state.locked == true || Typist.isLocked }
        state.reminders.due = { [weak self] r in
            Chime.ring()
            guard let s = self?.state else { return }
            if s.isOpen { s.did(r.text, says: true) } else { s.show(Pop(symbol: "bell.fill", left: r.text, right: "Reminder", tint: .orange, kind: .card, page: .timer, part: 2, pressing: true), for: 12) }
        }
        watchers += [
            Weather.shared.$now.receive(on: DispatchQueue.main).sink { [weak self] f in self?.rain(f) },
            state.$page.combineLatest(state.$isOpen).map { $0 == .mirror && $1 }.removeDuplicates().sink { [weak self] on in self?.state.mirror.follow(on) },
            state.$page.combineLatest(state.$isOpen).map { $0 == .search && $1 }.removeDuplicates().sink { [weak self] on in if on { self?.state.search.begin() } },
        ]
        // macOS says so when someone allows it under Accessibility, but a moment too early.
        DistributedNotificationCenter.default().addObserver(forName: .init("com.apple.accessibility.api"), object: nil, queue: .main) { [weak self] _ in
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { self?.readers(); self?.state.objectWillChange.send() }
        }
        readers()
    }
    /// What depends on a setting.
    func readers() {
        cover(); followVolumeKeys()
        state.watch.readNotices(state.style.alerts); state.watch.hideBanners(state.style.onlyHere)
        Beat.shared.follow(state.style.realBars && state.style.closed != 2 && state.music.track?.playing == true)
        Lyrics.shared.follow(state.music.track)
    }
    private var told: Set<String> = []
    /// What's about to happen. Something in the way only delays it.
    private func tellAhead() {
        let s = state, now = Date(), look = s.style
        let sun = Weather.shared.spot.map { Sun.soon($0, now) }?.filter { switch $0.turn { case .dawn: return look.dawnPop; case .sunrise: return look.sunrisePop; case .sunset: return look.sunsetPop; case .dusk: return look.duskPop } } ?? []
        let busy = look.focus && s.timer.active
        // Nothing is counted as told while nobody can see it.
        let unseen = s.isOpen || s.locked || s.hidden || s.pop?.kind == .card || Typist.isLocked || CGDisplayIsAsleep(CGMainDisplayID()) != 0 || Prefs.hideFull && NSApp.currentSystemPresentationOptions.contains(.fullScreen)
        guard let (a, ids) = Ahead.due(look.meetingPop && look.calendar ? Agenda.shared.list : [], busy ? [] : sun, now, told: told).first else {
            if !unseen, !busy { tellBlocked() }
            return
        }
        guard !unseen else { return }
        if told.count > 300 { told = [] }
        told.formUnion(ids)
        switch a.kind {
        case .meeting(let m):
            let on = m.start.timeIntervalSince(now) <= 5
            s.show(Pop(symbol: "calendar", left: m.title, right: (on ? "Starts now" : "Starts \(m.when(now))") + (m.link == nil ? "" : ". Point here to join"), kind: .card, page: .calendar, pressing: true), for: on ? 12 : 8)
        case .sun(let t):
            let there = Weather.shared.spot?.name.components(separatedBy: ",").first ?? ""
            s.show(Pop(symbol: t.symbol, left: "\(t.name) \(Ahead.left(a.at, now))", right: "At \(Words.time(a.at, look))" + (there.isEmpty ? "" : " in \(there)"), tint: .orange, kind: .card, page: .weather), for: 7)
        }
    }
    /// A large move of a stock. False while nobody could see it, so it's said later.
    private func tellStock(_ title: String, _ words: String, _ up: Bool) -> Bool {
        let s = state
        guard !(s.isOpen || s.locked || s.hidden || s.pop?.kind == .card || s.style.focus && s.timer.active || Typist.isLocked || CGDisplayIsAsleep(CGMainDisplayID()) != 0 || Prefs.hideFull && NSApp.currentSystemPresentationOptions.contains(.fullScreen)) else { return false }
        s.show(Pop(symbol: up ? "arrow.up.right" : "arrow.down.right", left: title, right: words, tint: up ? .green : .red, kind: .card), for: 8)
        return true
    }
    /// A heads-up that can't work says why, once. It's said again only if it was put right and then broke again.
    private func tellBlocked() {
        let s = state, look = s.style, a = Agenda.shared, d = UserDefaults.standard
        let all = Ahead.blocked(meetings: look.meetingPop && look.calendar, connected: a.connected, signedOut: a.link == .again, refused: a.refused,
                                sun: look.sunrisePop || look.sunsetPop || look.dawnPop || look.duskPop, town: Weather.shared.spot != nil)
        var said = (d.stringArray(forKey: "blockedTold") ?? []).filter { id in all.contains { $0.id == id } }
        let next = all.first { !said.contains($0.id) }
        if let next { said.append(next.id) }
        d.set(said, forKey: "blockedTold")
        if let b = next { s.show(Pop(symbol: b.page == .calendar ? "calendar" : "sunset.fill", left: b.title, right: b.text, tint: .orange, kind: .card, page: b.page), for: 12) }
    }
    private var rained = Date.distantPast
    private func rain(_ f: Forecast?) {
        guard state.style.rainPop, let at = f?.rain(), Date().timeIntervalSince(rained) > 3 * 3600, !state.locked, !state.isOpen else { return }
        rained = Date()
        state.show(Pop(symbol: "cloud.rain.fill", left: "Rain is on its way", right: "Around \(Words.time(at, state.style)) in \(Weather.shared.spot?.name.components(separatedBy: ",").first ?? "your town")", kind: .card, page: .weather), for: 7)
    }

    private func volumeChanged(_ v: Float, _ muted: Bool) {
        let s = state
        if s.style.volumePop, !s.isOpen, EdgeBars.shared.volume(v, muted) { s.controls.refresh(); return }
        guard s.style.volumePop, !s.isOpen else { s.controls.refresh(); return }
        let n = muted ? 0 : Double(v)
        s.show(Pop(symbol: n == 0 ? "speaker.slash.fill" : n < 0.34 ? "speaker.wave.1.fill" : n < 0.67 ? "speaker.wave.2.fill" : "speaker.wave.3.fill", left: "Volume", kind: .level(n)), for: 1.6)
    }
    /// Whether a change of the volume would be seen right now. Otherwise its keys stay with macOS.
    private var showsVolume: Bool {
        let s = state
        guard s.style.volumePop, !s.isOpen, !s.locked, !Typist.isLocked, CGDisplayIsAsleep(CGMainDisplayID()) == 0 else { return false }
        if EdgeBars.shared.showsVolume { return true }
        // The same things that keep the pop-up back.
        return !s.hidden && !(s.style.focus && s.timer.active) && s.pop?.kind != .card && !(Prefs.hideFull && NSApp.currentSystemPresentationOptions.contains(.fullScreen))
    }
    private func followVolumeKeys() { volumeKeys.follow(Edition.notch && state.style.volumePop && Typist.allowed) }

    private var waitingMail: [(MailService, String, String)] = []
    /// A mail that comes while the notch can't show it waits until it can, and isn't lost.
    private func deliverMail() {
        guard !waitingMail.isEmpty else { return }
        if state.isOpen || state.locked || state.hidden || state.style.focus && state.timer.active {
            DispatchQueue.main.asyncAfter(deadline: .now() + 5) { [weak self] in self?.deliverMail() }
            return
        }
        for (service, from, subject) in waitingMail { state.mail(service, from: from, subject: subject, inbox: true, link: service.web) }
        waitingMail = []
    }

    /// Command-V for the app in front.
    private func paste() {
        close(); typing(false)
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.25) {
            guard !Typist.isLocked, let down = CGEvent(keyboardEventSource: CGEventSource(stateID: .hidSystemState), virtualKey: 9, keyDown: true), let up = CGEvent(keyboardEventSource: nil, virtualKey: 9, keyDown: false) else { return }
            down.flags = .maskCommand; up.flags = .maskCommand
            down.post(tap: .cghidEventTap); up.post(tap: .cghidEventTap)
        }
    }

    // MARK: By voice

    /// Opens on the page that listens, from wherever it was.
    func listenPage() {
        if state.hidden { hide(false) }
        if !state.isOpen { toMusic(); open() }
        hold(); state.guide = nil; state.go(.listen)
    }
    /// Stays like after its keys, until the pointer has been there or a click lands elsewhere.
    func hold() { byKey = true; visited = inside }
    var pointerInside: Bool { inside }

    // MARK: By its keys

    /// Opens a page from anywhere, and closes it again by the same keys.
    func toggle(_ p: Page?) {
        guard !state.locked else { return }
        if state.hidden { hide(false) }
        if state.isOpen, p == nil || state.page == p { close(); return }
        if let p { guard state.has(p) || p == .home else { return }; state.go(p) }
        open(chosen: p != nil); byKey = true
        if panel.types { panel.makeKey() }
    }
    func hide(_ on: Bool? = nil) {
        let h = on ?? !state.hidden
        if h == state.hidden { return }
        if h { close() } else { panel.orderFrontRegardless() }
        state.hidden = h
        if h || !lifted { withAnimation(h ? .close : .open) { state.up = h } }
        DispatchQueue.main.asyncAfter(deadline: .now() + (h ? 0.4 : 0)) { [weak self] in
            guard let self, self.state.hidden == h else { return }
            if h, !self.lifted { self.panel.orderOut(nil) } else { self.panel.orderFrontRegardless() }
            self.others()
        }
    }

    /// Shows the name of a new song once. The one that was already playing when the app started isn't new.
    private func heard(_ t: Track?) {
        // It stays for two seconds after the music stops.
        if t?.playing == true { calm?.cancel(); calm = nil; if !state.lingers { state.lingers = true } }
        else if state.lingers, calm == nil {
            let w = DispatchWorkItem { [weak self] in withAnimation(.open) { self?.state.lingers = false }; self?.calm = nil }
            calm = w; DispatchQueue.main.asyncAfter(deadline: .now() + 2, execute: w)
        }
        Lyrics.shared.follow(t)
        Beat.shared.follow(state.style.realBars && state.style.closed != 2 && t?.playing == true)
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
            let words = s.doing == .done ? "Done" : s.doing == .failed ? "Failed" : "Needs you"
            if state.light != nil { return state.tell(.init(name: visible(s.project), words: words, doing: s.doing)) }
            state.show(Pop(symbol: s.doing == .done ? "checkmark" : s.doing == .failed ? "xmark" : "sparkle", left: visible(s.project), right: words, tint: s.doing.tone), for: 5)
        }
        a.wants = { [weak self] in
            guard let self else { return }
            withAnimation(.open) { self.state.page = .claude }
            self.open(chosen: true)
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
        open(chosen: true); byKey = true
    }

    /// Whether what's shown is typed into. The pages of the tools only after a click in a field.
    private static func wantsKeys(_ p: Page, open: Bool, key: Bool, asked: Bool) -> Bool {
        if !open { return false }
        if p == .search || p == .note || p == .timer || p == .ask && key { return true }
        return asked && (p == .more || p == .copies || p == .gizmo)
    }
    /// Lets the notch have the keyboard, without its app coming in front, and gives it back.
    private func typing(_ on: Bool) {
        if panel.types == on { return }
        panel.types = on
        // A page that merely happens to be the first one doesn't take the keyboard from anyone.
        if on { if byKey || Date().timeIntervalSince(openedAt) > 0.3 { panel.makeKey() } } else if panel.isKeyWindow { giveBack() }
    }
    /// Gives the keyboard back to the app in front. macOS only does that when the window that has it leaves the screen. If the notch
    /// itself did, it would stand still in the middle of its animation, so a window that nobody sees takes the keyboard and leaves.
    private func giveBack() {
        let w = Leaver(contentRect: NSRect(origin: panel.frame.origin, size: CGSize(width: 1, height: 1)), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        w.isReleasedWhenClosed = false; w.alphaValue = 0; w.ignoresMouseEvents = true; w.hidesOnDeactivate = false; w.animationBehavior = .none
        w.orderFrontRegardless(); w.makeKey(); w.orderOut(nil)
    }
    /// Takes the keyboard for the moment that a shortcut needs, and gives it back. A page that types keeps it.
    private func borrow(_ on: Bool) -> Bool {
        if on { typedBefore = panel.types; panel.types = true; panel.makeKey(); return panel.isKeyWindow }
        panel.types = typedBefore
        if !typedBefore, panel.isKeyWindow { giveBack() }
        return true
    }
    private var typedBefore = false
    private final class Leaver: NSPanel { override var canBecomeKey: Bool { true } }

    /// Shows that there's a newer version, as soon as nobody is in the middle of something. After a while without an answer it goes away, like after Later.
    /// By itself it never comes up over a full-screen app.
    func offer(asked: Bool = false) {
        guard Updates.shared.found != nil else { return }
        if !asked, NSApp.currentSystemPresentationOptions.contains(.fullScreen) { DispatchQueue.main.asyncAfter(deadline: .now() + 60) { [weak self] in self?.offer() }; return }
        if state.locked || state.isOpen || state.taping || state.pop != nil { DispatchQueue.main.asyncAfter(deadline: .now() + 8) { [weak self] in self?.offer(asked: asked) }; return }
        withAnimation(.open) { state.page = .update }
        open(); offered = Date().addingTimeInterval(20)
    }

    /// Shows someone around, after the setup or when they ask for it.
    func walk(_ l: [Lesson]) {
        guard !l.isEmpty else { return }
        if state.hidden { hide(false) }
        if state.locked || state.taping { DispatchQueue.main.asyncAfter(deadline: .now() + 4) { [weak self] in if self?.state.guide == nil { self?.walk(l) } }; return }
        state.walk(l); open(chosen: true); byKey = true
    }
    /// After an update, for as long as an update itself is offered.
    func news() {
        if state.locked || state.isOpen || state.taping || state.pop != nil { DispatchQueue.main.asyncAfter(deadline: .now() + 8) { [weak self] in self?.news() }; return }
        withAnimation(.open) { state.page = .news }
        open(); offered = Date().addingTimeInterval(20)
    }

    /// What went wrong with an update stays to be read, or is said where the notch is closed or shows something else.
    func failed(_ why: String) { if state.isOpen, state.page == .update { offered = Date().addingTimeInterval(10) } else { state.did(why, bad: true) } }

    /// A request, a question or an answer stays, even if the mouse is somewhere else.
    private var holds: Bool { MenuWatch.shared.open || state.guide != nil || (state.page == .update || state.page == .news) && Date() < offered || state.agents.ask != nil && state.page == .claude || state.page == .ask && (byKey || state.ask.holds) || state.page == .search && (byKey || !state.search.typed.isEmpty) || (state.page == .note || state.page == .timer) && keyed && panel.isKeyWindow || byKey && !visited || Gizmos.shared.keys && panel.isKeyWindow || VoiceNotes.shared.recording || Spoken.shared.holds }
    /// The mouse was in it since it opened by its keys, so from then on it closes like always.
    private var visited = false

    func put() {
        // The lock screen is the same on all of them, and the person looks at the main one.
        guard let s = lifted && Prefs.screen > 1 ? NSScreen.screens.first : Place.screen else { return }
        if lifted, travels { settle() }
        if travels { return }
        let moves = at != nil && at != s && NSScreen.screens.contains { $0 == at }
        // Open, it closes first and appears again on the other screen.
        if moves, state.isOpen, !state.locked { close(); DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { [weak self] in self?.put() }; return }
        if moves, let at, Prefs.screen != 2, !lifted, !state.hidden, Animation.flows { travel(at, s); return }
        at = s
        NotchPanel.area = lay(state, panel, s)
        if moves, Prefs.screen < 2, !lifted {
            panel.alphaValue = 0
            NSAnimationContext.runAnimationGroup { $0.duration = 0.25; panel.animator().alphaValue = 1 }
        }
        others()
    }
    /// Out through the edge that faces the other screen, and in through the facing edge there, as if it slid across.
    private func travel(_ old: NSScreen, _ new: NSScreen) {
        let a = old.frame, b = new.frame, way: CGFloat = b.minX >= a.maxX - 1 ? 1 : b.maxX <= a.minX + 1 ? -1 : 0
        travels = true; trip += 1
        let n = trip
        state.awayRight = way > 0
        // It aims well past the edge, so it doesn't slow down there.
        if way == 0 { withAnimation(.close) { state.up = true } } else { state.away = way * 1.5 * (a.width / 2 - way * state.lean + state.size.width / 2 + 60) }
        DispatchQueue.main.asyncAfter(deadline: .now() + (way == 0 ? 0.3 : 0.24)) { [weak self] in
            guard let self, self.trip == n else { return }
            var still = Transaction(); still.disablesAnimations = true
            withTransaction(still) {
                self.at = new; NotchPanel.area = self.lay(self.state, self.panel, new)
                if way != 0 { self.state.away = -way * (b.width / 2 + way * self.state.lean + self.state.size.width / 2 + 60) }
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.04) {
                guard self.trip == n else { return }
                if way == 0 { withAnimation(.open) { self.state.up = false } } else { self.state.away = 0 }
            }
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { if self.trip == n { self.travels = false; self.put() } }
        }
    }
    /// Stops on the way, for the lock screen.
    private func settle() {
        trip += 1; travels = false
        var still = Transaction(); still.disablesAnimations = true
        withTransaction(still) { state.away = 0; state.up = false }
    }

    // MARK: What's behind it

    /// Looks twice a second whether the window in front fills its screen. macOS tells nobody when that changes.
    private func cover() {
        guard state.style.strip, Edition.notch else { covers?.invalidate(); covers = nil; for s in [state] + twins.values.map(\.state) where s.slim { withAnimation(.close) { s.slim = false } }; return }
        if covers != nil { return }
        let t = Timer(timeInterval: 0.5, repeats: true) { [weak self] _ in self?.look() }
        t.tolerance = 0.15; RunLoop.main.add(t, forMode: .common); covers = t; look()
    }
    private func look() {
        guard !state.locked, !state.hidden, !travels, let first = NSScreen.screens.first else { return }
        let all: [(NotchState, NSScreen)] = (at.map { [(state, $0)] } ?? []) + twins.values.compactMap { t in t.panel.screen.map { (t.state, $0) } }
        // The windows are counted from the top left of the first screen.
        let rooms = all.map { s -> (CGRect, CGSize) in let f = s.1.frame; return (CGRect(x: f.minX, y: first.frame.maxY - f.maxY, width: f.width, height: f.height), s.1.visibleFrame.size) }
        DispatchQueue.global(qos: .utility).async {
            let l = Self.windows(), full = rooms.map { Self.fills(l, $0.0, $0.1) }
            DispatchQueue.main.async { for (s, on) in zip(all.map(\.0), full) where s.slim != on { withAnimation(on ? .close : .open) { s.slim = on } } }
        }
    }
    struct Seen { var layer: Int, box: CGRect }
    /// The windows of other apps, from front to back.
    static func windows() -> [Seen] {
        let me = Int(ProcessInfo.processInfo.processIdentifier), l = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
        return l.compactMap { w in
            guard w[kCGWindowOwnerPID as String] as? Int != me, w[kCGWindowAlpha as String] as? Double ?? 1 > 0, let b = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: b) else { return nil }
            return Seen(layer: w[kCGWindowLayer as String] as? Int ?? 0, box: r)
        }
    }
    static func front(_ l: [Seen], _ screen: CGRect) -> CGRect? { l.first { $0.layer == 0 && $0.box.width > 120 && $0.box.height > 80 && screen.contains(CGPoint(x: $0.box.midX, y: $0.box.midY)) }?.box }
    /// Whether the front window of a screen takes all of it. A tiled one keeps a small margin.
    static func fills(_ l: [Seen], _ screen: CGRect, _ room: CGSize) -> Bool {
        guard let w = front(l, screen) else { return false }
        return w.width >= room.width - 24 && w.height >= room.height - 24
    }

    /// At a side the notch covers a part of the menu bar. As soon as the pointer comes along the bar it makes way, and stays
    /// small while a menu is open. Pointing at it from below opens it like always, and so does resting at the very top.
    private func makeWay() {
        guard state.style.spot != 0, !state.isOpen, !state.locked, !state.hidden, !state.aside, inBar, !pointed else { return }
        withAnimation(.close) { state.aside = true }
        var gone = 0
        let t = Timer(timeInterval: 0.2, repeats: true) { [weak self] t in
            guard let self, self.state.aside, !self.state.isOpen, !self.state.locked else { t.invalidate(); self?.state.aside = false; return }
            gone = self.inBar ? 0 : gone + 1
            // 101 is the layer of open menus.
            if gone < 3 || Self.windows().contains(where: { $0.layer == 101 }) { return }
            t.invalidate(); withAnimation(.open) { self.state.aside = false }
        }
        RunLoop.main.add(t, forMode: .common)
    }
    /// The pointer is in the menu bar, on the half where the notch is.
    private var inBar: Bool {
        guard let f = at?.frame else { return false }
        let m = NSEvent.mouseLocation
        return NSMouseInRect(m, f, false) && m.y > f.maxY - state.cam.height && (m.x > f.midX) == (state.goal > 0)
    }

    /// Gives a notch the shape and the place it has on this screen.
    @discardableResult private func lay(_ state: NotchState, _ panel: NotchPanel, _ s: NSScreen) -> CGSize {
        let p = Place(s)
        if state.cam != p { state.cam = p }
        state.fit(s.frame.size)
        // As wide as the screen, so that it can flow from one side to the other.
        let k = max(1, state.scale), room = CGSize(width: s.frame.width, height: min(s.frame.height, 640 * k))
        let frame = NSRect(x: s.frame.midX + p.shift - room.width / 2, y: s.frame.maxY - room.height, width: room.width, height: room.height)
        // This runs with every step of a slider in the settings, and setting it draws the window again.
        if panel.frame != frame { panel.setFrame(frame, display: true) }
        // Without the last one, macOS leaves it out where an app fills the whole screen.
        var how: NSWindow.CollectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        how.insert(Prefs.hideFull ? .fullScreenNone : .fullScreenAuxiliary)
        if panel.collectionBehavior != how { panel.collectionBehavior = how }
        return room
    }
    /// The notches on the other screens: one for each, and none on the screen that has the real one.
    private func others() {
        let key = NSDeviceDescriptionKey("NSScreenNumber"), all = Prefs.screen == 2 && Edition.notch && NSScreen.screens.count > 1 ? NSScreen.screens : []
        var left = twins
        for s in all {
            guard let id = s.deviceDescription[key] as? NSNumber else { continue }
            left[id] = nil
            let t = twins[id] ?? Twin(state)
            if twins[id] == nil {
                t.panel.contentView = HostView(rootView: NotchView(state: t.state, music: state.music, battery: state.battery, timer: state.timer, recorder: state.recorder, monitor: state.monitor))
                twins[id] = t
            }
            t.state.follow(state); lay(t.state, t.panel, s)
            // Out of sight it isn't drawn either.
            if s == at || state.hidden || lifted { t.panel.orderOut(nil) } else { t.panel.orderFrontRegardless() }
        }
        for (id, t) in left { t.panel.orderOut(nil); twins[id] = nil }
    }
    private func echo() { if twins.isEmpty { return }; withAnimation(.open) { for t in twins.values { t.state.follow(state) } } }

    /// The black shape on the screen, a little larger than it is so that the very edge counts too.
    private var shape: NSRect {
        let z = state.size, f = panel.frame, x = f.midX + state.lean - z.width / 2
        return NSRect(x: x - 4, y: f.maxY - z.height - 9, width: z.width + 8, height: z.height + 13)
    }
    /// The small bubble under the mouse. It belongs to the notch, and opens the page of what it shows.
    private var bubble: NotchState.Sign? {
        let s = shape, m = NSEvent.mouseLocation, all = state.bubbles
        guard m.y >= s.maxY - state.place.height - 13 else { return nil }
        var x = s.maxX
        for b in all.right { let w = state.wide(b) + 4; if m.x >= x, m.x < x + w { return b }; x += w }
        x = s.minX
        for b in all.left.reversed() { let w = state.wide(b) + 4; if m.x <= x, m.x > x - w { return b }; x -= w }
        return nil
    }
    private var pointed: Bool {
        // While it makes way, only the very edge of the screen counts.
        if state.aside, !state.isOpen { return shape.contains(NSEvent.mouseLocation) && NSEvent.mouseLocation.y > panel.frame.maxY - 3 }
        return shape.contains(NSEvent.mouseLocation) || bubble != nil
    }

    private func moved(_ e: NSEvent) {
        if e.type == .leftMouseDown { dragCount = NSPasteboard(name: .drag).changeCount; if state.isOpen, !shape.contains(NSEvent.mouseLocation), byKey || panel.types, state.guide == nil, !state.pinned { close() }; return }
        guard !state.locked, !state.hidden, !travels else { return }
        if Prefs.screen > 1, !state.isOpen, Date().timeIntervalSince(closedAt) > 0.45, let at, !NSMouseInRect(NSEvent.mouseLocation, at.frame, false) { put() }
        if e.type == .leftMouseDragged, !state.isOpen {
            // Something is being dragged only if the drag pasteboard changed since the button went down.
            let b = NSPasteboard(name: .drag)
            guard b.changeCount != dragCount, b.types?.contains(.fileURL) == true else { return }
            if shape.insetBy(dx: -40, dy: -24).contains(NSEvent.mouseLocation) { state.page = .shelf; open() }
            return
        }
        // Far away from the notch there's nothing to work out, and the pointer is there nearly all the time.
        if !state.isOpen, !inside, poll == nil, let f = at?.frame, NSEvent.mouseLocation.y < f.maxY - 130 { return }
        makeWay(); check()
    }

    /// Where a notification leads: a click on its banner, or without one its app. It's the one in front unless another is meant.
    private func follow(_ one: Pop? = nil) -> Bool {
        guard let p = one ?? state.pop, let app = p.app else { return false }
        if !state.watch.pressNotice(p.notice) {
            if let u = p.link { NSWorkspace.shared.open(u) } else if !app.isEmpty { NSWorkspace.shared.open(URL(fileURLWithPath: app)) }
        }
        if state.pile.isEmpty { withAnimation(.close) { state.pop = nil } } else { state.toss(p) }
        return true
    }

    /// A click on one of several notifications.
    private func lead(_ p: Pop) {
        if follow(p) { return }
        if p != state.pop { state.pop = p }
        open()
    }
    /// A notification waits for a click, like a banner, and so do several.
    private var waits: Bool { state.pop?.app != nil || !state.pile.isEmpty }

    private var stay = Stay()
    private func check() {
        let now = stay.counts(pointed, was: inside, open: state.isOpen, shape, NSEvent.mouseLocation)
        if now != inside {
            inside = now; since = Date(); if !now { state.hush = false }
            if now, !state.isOpen { DispatchQueue.main.asyncAfter(deadline: .now() + Self.rest + 0.005) { [weak self] in if self?.poll != nil { self?.tick() } } }
            withAnimation(.small) { state.hover = now && !state.isOpen }
            if now { visited = true }
            if Prefs.byClick || waits, !state.isOpen { panel.ignoresMouseEvents = !now }
            if poll == nil {
                let t = Timer(timeInterval: 1 / 30, repeats: true) { [weak self] _ in self?.tick() }
                RunLoop.main.add(t, forMode: .common); poll = t
            }
        }
    }

    /// So long the pointer rests on it before it opens, so it doesn't when someone only passes.
    private static let rest = 0.05
    /// Only runs while the mouse is at the notch.
    private func tick() {
        check()
        // Open, its window is as wide as the screen. Beside the notch itself every click has to reach the app behind it.
        if state.isOpen, NSEvent.pressedMouseButtons == 0, panel.ignoresMouseEvents == inside { panel.ignoresMouseEvents = !inside }
        if inside {
            if state.page == .update, Updates.shared.part != nil { offered = Date().addingTimeInterval(12) }
            if !state.isOpen, waits { panel.ignoresMouseEvents = false; since = Date(); return }
            if !state.isOpen, !state.hush, !Prefs.byClick, Date().timeIntervalSince(since) > (state.aside ? 0.45 : Self.rest), NSEvent.pressedMouseButtons == 0 { toMusic(); open() }
        } else if state.isOpen {
            if Date().timeIntervalSince(since) > 0.3, Date().timeIntervalSince(openedAt) > 0.5, !holds, !state.pinned, NSEvent.pressedMouseButtons == 0 { close() }
        } else { poll?.invalidate(); poll = nil; panel.ignoresMouseEvents = true }
    }

    /// While a song plays, opening it by hand shows the music, so it can be paused or skipped right away.
    func toMusic() {
        if state.music.track?.playing == true, state.tabs.contains(.music), !DiscordCall.shared.inCall { state.page = .music }
    }
    /// - Parameter chosen: The page was picked already, so what pops up or lies under the pointer doesn't lead elsewhere.
    func open(chosen: Bool = false) {
        guard !state.isOpen, !state.locked else { return }
        openedAt = Date(); byKey = false; keyed = false; visited = false
        let was = pointed, m = NSEvent.mouseLocation
        // What popped up leads to its own page.
        if chosen {}
        else if let p = state.pop, let to = p.page, state.has(to) { state.page = to; if let n = p.part { state.timerPart = n } }
        else if let s = bubble {
            switch s {
            case .claude: if state.tabs.contains(.claude) { state.page = .claude }
            case .timer, .watch: guard state.tabs.contains(.timer) else { break }; state.page = .timer; state.timerPart = s == .timer ? 0 : 1
            case .tape: state.page = .controls
            case .call: state.page = .discord
            default: break
            }
        }
        state.agents.saw()
        withAnimation(.open) { state.pop = nil; state.hover = false; state.isOpen = true }
        panel.ignoresMouseEvents = false
        // It's on its way first. What may have changed since the last time comes right after.
        DispatchQueue.main.async { [weak self] in
            if Prefs.haptics { NSHapticFeedbackManager.defaultPerformer.perform(.alignment, performanceTime: .now) }
            guard let s = self?.state else { return }
            s.controls.refresh(); Weather.shared.refresh()
            let ready = Edition.face && Unlocker.missing == nil
            if s.faceReady != ready { s.faceReady = ready }
        }
        // A bubble beside it may lie outside of what opens.
        inside = stay.opened(was, shape, m); since = Date()
        if poll == nil {
            let t = Timer(timeInterval: 1 / 30, repeats: true) { [weak self] _ in self?.tick() }
            RunLoop.main.add(t, forMode: .common); poll = t
        }
    }

    func close() {
        panel.ignoresMouseEvents = true; byKey = false; offered = .distantPast; closedAt = Date()
        Gizmos.shared.keys = false
        Spoken.shared.closed()
        withAnimation(.close) { state.isOpen = false; state.guide = nil; state.named = nil; state.agents.reading = nil; state.dropping = false; state.mark = nil; state.pinned = false; state.songsOpen = false }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { [weak self] in if let s = self?.state, !s.isOpen { s.page = s.landing } }
        Memory.rest { [weak self] in self?.state.isOpen == true }
    }

    /// The notch and the dock must never stay away by mistake. A word from macOS that the screen is unlocked can get
    /// lost or come too early, and then the notch stayed up with the lock screen and the dock stayed out of the way.
    private func heal() {
        guard !Typist.isLocked, Typist.isOnScreen, CGDisplayIsAsleep(CGMainDisplayID()) == 0 else { return }
        if state.locked || lifted { Log.add("Brought the notch back after the lock screen"); show(.off) }
        if !state.hidden, !travels, !lifted {
            if state.up { withAnimation(.open) { state.up = false } }
            if !panel.isVisible || panel.alphaValue < 1 { panel.alphaValue = 1; panel.orderFrontRegardless(); put() }
        }
        DockKeeper.shared.heal()
    }

    /// What the unlocker sees becomes what the face at the lock screen does.
    func show(_ look: Unlocker.Look) {
        let locked = Typist.isLocked || look != .off
        if locked, state.taping { MainActor.assumeIsolated { state.recorder.stop() } }
        if locked { state.agents.dropAsks(); VoiceNotes.shared.stop() }
        if locked, !lifted {
            if state.isOpen { close() }
            lifted = true
            panel.ignoresMouseEvents = true; put()
            Private.LockLayer.shared?.raise(panel)
            panel.orderFrontRegardless()
        }
        withAnimation(!Animation.flows ? Move.fade : look == .off ? .spring(response: 0.4, dampingFraction: 0.78) : .spring(response: 0.45, dampingFraction: 0.78)) { state.look = look; state.locked = locked }
        if !locked, lifted {
            lifted = false
            Private.LockLayer.shared?.lower(panel)
            if state.hidden { DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) { [weak self] in if let self, !self.lifted, self.state.hidden { self.panel.orderOut(nil) } } } else { panel.orderFrontRegardless() }
            put()
        }
    }
}

/// Whether the pointer still counts as being at the open notch. A click can lead to a smaller page, and then the pointer is suddenly
/// outside without having moved. That must not close it. It's over once the pointer leaves the room that was there before, or goes on elsewhere.
struct Stay {
    private var last = NSRect.zero, kept: (room: NSRect, at: NSPoint, since: Date)?
    mutating func counts(_ now: Bool, was: Bool, open: Bool, _ shape: NSRect, _ m: NSPoint, _ time: Date = Date()) -> Bool {
        guard open, !now else { kept = nil; last = open ? shape : .zero; return now }
        if was, kept == nil, last != shape, last.contains(m) { kept = (last, m, time) }
        if let k = kept, k.room.contains(m), hypot(m.x - k.at.x, m.y - k.at.y) < 30 || time.timeIntervalSince(k.since) < 3 { return true }
        kept = nil; last = .zero; return false
    }
    mutating func opened(_ pointed: Bool, _ shape: NSRect, _ m: NSPoint, _ time: Date = Date()) -> Bool {
        kept = nil; last = shape
        if shape.contains(m) { return true }
        if pointed { kept = (NSRect(x: m.x - 40, y: m.y - 40, width: 80, height: 80), m, time) }
        return pointed
    }
}
