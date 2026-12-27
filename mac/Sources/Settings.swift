import AppKit
import Combine
import SwiftUI

/// The window with all settings. What's in it is in Options.swift.
final class SettingsWindow {
    static let shared = SettingsWindow()
    /// What other files put into it: the pages Dock and Widgets, Permissions under General and the moving wallpapers under Wallpaper.
    static var extra: [Part: () -> AnyView] = [:]
    /// The words that the search finds those by.
    static var words: [Part: [String]] = [:]

    /// Fills them. Also for the tests, which have no app.
    static func offer(_ s: NotchState) {
        extra = [.general: { AnyView(PermitsView(inSettings: true)) }, .dock: { AnyView(DockOptions()) },
                 .widgets: { AnyView(WidgetGallery(state: s)) },
                 .wallpaper: { AnyView(MovingPicks(wide: true) { s.did($0, bad: $1); shared.model.say($0, bad: $1) }) }]
        words = [.general: Permit.allCases.map(\.name) + ["permissions privacy allow"], .dock: DockLook.all.map(\.name) + ["design style taskbar icons apps folders left right hide preview badge processor memory network disk clock bar"],
                 .widgets: WidgetKind.offered.flatMap { [$0.name, $0.about] } + ["desktop", "library undo reset"], .wallpaper: ["moving live video animated battery"]]
        Looks.widgets = Looks.Hook(get: { WidgetKeeper.shared.data }, set: { WidgetKeeper.shared.data = $0 })
        Looks.dock = Looks.Hook(get: { DockKeeper.shared.data }, set: { DockKeeper.shared.data = $0 })
    }

    lazy var state = NotchState()
    /// Opens a page of the notch, walks through it, looks for an update, and hears that the window is gone.
    var show: (Page) -> Void = { _ in }, walk: ([Lesson]) -> Void = { _ in }, update: () -> Void = {}, closed: () -> Void = {}
    let model = SettingsModel()
    private(set) var window: NSWindow?
    private var ear: NSObjectProtocol?
    var isOpen: Bool { window != nil }

    static let size = CGSize(width: 1000, height: 720)
    /// Never larger than the room between the menu bar and the Dock.
    static func fit(_ room: CGSize) -> CGSize { CGSize(width: max(least.width, min(size.width, room.width - 24)), height: max(least.height, min(size.height, room.height - 24))) }
    static let least = CGSize(width: 780, height: 460)

    /// Without a subject it stays where it was.
    func open(_ part: Part? = nil) {
        guard Edition.notch else { return }
        if let part { model.go(part) }
        if window == nil {
            let room = (Place.screen ?? NSScreen.main)?.visibleFrame ?? NSRect(origin: .zero, size: Self.size), z = Self.fit(room.size)
            let w = NSWindow(contentRect: NSRect(origin: .zero, size: z), styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView], backing: .buffered, defer: false)
            w.titlebarAppearsTransparent = true; w.titleVisibility = .hidden; w.title = "Settings"; w.isReleasedWhenClosed = false; w.contentMinSize = Self.least
            w.backgroundColor = .black; w.appearance = NSAppearance(named: .darkAqua); w.collectionBehavior = [.moveToActiveSpace, .fullScreenAuxiliary]
            w.contentView = HostView(rootView: SettingsView(model: model, state: state))
            w.setFrameOrigin(NSPoint(x: (room.midX - z.width / 2).rounded(), y: (room.midY - z.height / 2).rounded()))
            ear = NotificationCenter.default.addObserver(forName: NSWindow.willCloseNotification, object: w, queue: nil) { [weak self] _ in self?.gone() }
            window = w; model.listen(state); History.shared.start()
        }
        NSApp.setActivationPolicy(.regular); NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil); window?.orderFrontRegardless()
    }
    func close() { window?.close() }
    /// Nothing of it stays, so it costs nothing until it's opened again.
    private func gone() {
        if let ear { NotificationCenter.default.removeObserver(ear) }
        let w = window
        ear = nil; window = nil; model.rest(); History.shared.stop()
        if NSColorPanel.sharedColorPanelExists { NSColorPanel.shared.orderOut(nil) }
        DispatchQueue.main.async { w?.contentView = nil }
        Memory.rest { [weak state] in state?.isOpen == true }
        closed()
        Moving.shared.wake()
    }
}

/// Where somebody is in the settings.
final class SettingsModel: ObservableObject {
    @Published var part = Part.general
    /// What's being searched for, and the row that was found, which lights up for a moment.
    @Published var typed = ""
    @Published private(set) var lit: String?
    /// The small notch on the page Look: closed, open or with a notification.
    @Published var kind = 1
    /// On the page Wallpaper: which section, by its number in SettingsView.paperTabs.
    @Published var papers = 0
    /// The picture that the pointer is on, which the preview shows.
    @Published var hovered: Scenery?
    /// Whether it asks if the app should go.
    @Published var leaving = false
    /// The second click on Delete does it.
    @Published var sure = false
    func ask() { withAnimation(.small) { sure = true }; DispatchQueue.main.asyncAfter(deadline: .now() + 4) { [weak self] in withAnimation(.small) { self?.sure = false } } }
    @Published var town = ""
    /// What just happened, at the lower edge.
    @Published private(set) var mark: Mark?
    @Published private(set) var errand: NotchState.Errand?
    var sampler: NSColorSampler?
    /// Faces, the password and the test, as soon as somebody looks at them.
    private(set) var setup: Setup?
    private var hears: AnyCancellable?
    func faces(_ s: NotchState) -> Setup {
        if let setup { return setup }
        let n = Setup(inside: true)
        n.changed = { [weak self, weak s] in s?.changed(); self?.touch() }; n.say = { [weak self] t, bad in self?.say(t, bad: bad) }
        hears = n.objectWillChange.receive(on: DispatchQueue.main).sink { [weak self] in self?.touch() }
        setup = n; return n
    }
    /// The camera is off as soon as nobody looks at the page.
    private func leaveFaces() { guard let s = setup else { return }; hears = nil; setup = nil; s.closed() }
    private var turn = 0, ear: AnyCancellable?

    func go(_ p: Part, to row: String? = nil) {
        turn += 1
        let mine = turn
        if p != .face { leaveFaces() }
        hovered = nil
        withAnimation(.small) { if part != p { part = p; kind = p == .closed ? 0 : p == .pops ? 2 : 1 }; lit = nil }
        guard let row else { return }
        // The page has to be there first.
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.06) { [weak self] in if self?.turn == mine { withAnimation(.small) { self?.lit = row } } }
        DispatchQueue.main.asyncAfter(deadline: .now() + 2) { [weak self] in if self?.turn == mine { withAnimation(.easeOut(duration: 0.5)) { self?.lit = nil } } }
    }
    func say(_ words: String, bad: Bool = false) {
        let m = Mark(words: words, bad: bad)
        withAnimation(.small) { mark = m }
        DispatchQueue.main.asyncAfter(deadline: .now() + (bad ? 6 : 3)) { [weak self] in if self?.mark == m { withAnimation(.small) { self?.mark = nil } } }
    }
    /// Something changed that doesn't tell by itself.
    func touch() { withAnimation(.small) { objectWillChange.send() } }
    func listen(_ s: NotchState) { ear = s.$errand.removeDuplicates().sink { [weak self] e in withAnimation(.small) { self?.errand = e } } }
    func rest() { turn += 1; leaveFaces(); leaving = false; typed = ""; town = ""; lit = nil; mark = nil; ear = nil; kind = 1; papers = 0; hovered = nil }
}

/// One row: its words, and what's at its right. The search knows the words.
struct Setting: Identifiable {
    var title: String, detail: String?, words: String, control: () -> AnyView
    var id: String { title }
    /// The line under the name. The search doesn't look through the ones from the list.
    var about: String? { detail ?? Setting.notes[title] }
    init<C: View>(_ title: String, _ detail: String? = nil, words: String = "", @ViewBuilder _ control: @escaping () -> C) {
        (self.title, self.detail, self.words) = (title, detail, words)
        self.control = { AnyView(HStack(spacing: 8) { control() }) }
    }

    private static func split(_ s: String) -> [String] { s.folding(options: [.caseInsensitive, .diacriticInsensitive], locale: nil).split { !$0.isLetter && !$0.isNumber && $0 != "°" }.map(String.init) }
    /// 2 when each typed word begins one of the title, 1 when it's one of the others, and 0 when something isn't there.
    static func score(_ typed: String, _ title: String, _ others: String) -> Int {
        let want = split(typed), first = split(title), rest = split(others)
        func among(_ l: [String]) -> Bool { want.allSatisfy { w in l.contains { $0.hasPrefix(w) } } }
        return want.isEmpty ? 0 : among(first) ? 2 : among(first + rest) ? 1 : 0
    }
}

extension Setting {
    static let notes: [String: String] = [
        "Open it by": "How the notch opens", "Place": "Where it sits on the screen", "Screen": "Which display has the notch",
        "Hide in full screen": "Stays away from games and films", "Tap on the trackpad when it opens": "A small click you can feel",
        "Open when I sign in": "Starts with your Mac", "Icon in the menu bar": "A way to open it from the top", "Permissions": "What macOS lets FaceNotch do",
        "⌃⌥ N opens, H hides, K searches, G shows tools": "Works from any app", "⌃⌥ V opens what I copied": "Your clipboard history", "⌃⌥ 1 to 9 open a page": "In the order of the tabs",
        "⌃⌥ M mutes the microphone": "Mutes it for every app", "⌃⌥ T copies text off the screen": "Reads words from a picture", "⌃⌥ R records the screen": "Press again to stop",
        "⌃⌥ C picks a color": "Copies the color under the pointer", "⌃⌥ A asks Claude": "Opens the question box",
        "Surface": "What the notch is made of", "Gradient": "The colors in the notch", "First color": "One end of your gradient", "Second color": "The other end",
        "Shape": "For a screen without a notch", "Tint of the glass": "Darker is easier to read", "Color of the glass": "Tints the liquid glass", "Background": "The color behind everything", "See-through": "How much shines through",
        "Corners": "How round the notch is", "Color": "For what's switched on", "Your own color": "Any hue you like", "Size": "How large the open notch is", "Animations": "How lively it moves",
        "Looks": "Wallpaper, notch, dock, clock and font in one click",
        "Font": "The letters in the notch", "Hours": "12 or 24 hour time",
        "Seconds": "Where seconds are shown", "Closed notch in your color": "Instead of white", "Date when closed": "How the date is written",
        "It shows": "What's beside the camera", "When nothing goes on": "While it's quiet", "Left": "Left of the camera", "Middle": "Beside the camera", "Right": "Right of the camera",
        "Weather when nothing goes on": "A small temperature", "Bluetooth device while connected": "Its sign stays", "Mic and camera in use": "A dot while they're on",
        "Line for timers and downloads": "Shows how far they are", "Own bubble for a second thing": "Two things at once", "Slim strip over maximized windows": "Takes less room",
        "Title of what is playing": "The name of the song", "Line that follows the song": "Shows how far it is", "Time while music plays": "Keeps the clock there", "Sound bars follow the real sound": "Needs sound recording permission",
        "The row of tabs": "Drag to set the order", "Opens on": "The page you see first", "Music page": "Cover, lyrics and buttons", "Search for apps and files": "Type to find things", "Calendar": "A page with your events",
        "Weather page": "Now, the hours and the week", "Timer, stopwatch and reminders": "Under More", "Claude page": "Ask and follow your agents", "Tray: files": "Drop files to keep them", "Tray: what I copied": "Your clipboard history", "Tray: note": "A place to jot something",
        "Tools under More, with search": "All tools in one grid", "Calculator": "Sums in the notch", "Voice notes": "Record a thought", "Speed test": "How fast your internet is", "Photo slideshow": "Pictures from a folder",
        "To-do": "A short task list", "Notes, clipboard and snippets on one page": "Everything you keep, together", "Set the timer with a ruler": "Drag to choose the minutes", "Processor temperature on This Mac": "How warm it is",
        "Timer presets on Home": "Start a timer in one click", "Timer presets under More": "Start a timer in one click", "To-do on Home": "Your tasks on the first page", "To-do under More": "Your tasks under More", "Volume and brightness at the screen edge": "Bars at the side of the screen",
        "Weather on the home page": "A tile beside the time", "Weather for": "Your town", "Temperature": "Which scale", "Calendars of this Mac": "Events from the Calendar app",
        "Remember what I copy": "Kept on this Mac only", "Zip, shrink or convert what you drop": "Buttons when you drop a file", "Focus: no pop-ups while it runs": "While a timer counts",
        "Buttons": "Drag to set the order", "Recordings have the Mac's sound": "Not only the picture", "Picked colors are copied as": "The way the color is written",
        "Sound of notifications": "Click one to hear it", "Only those from Claude": "Hides all other apps", "Show what notifications say": "Off hides the words", "Color of the app": "Lights up in it",
        "Volume": "Shows when it changes", "Bluetooth devices": "When one connects", "Charging and low battery": "Power news", "Finished downloads": "When a file has arrived", "Name of a new song": "When the music changes", "Caps Lock": "When it goes on or off",
        "Calendar, 30 minutes before": "A reminder of the meeting", "Rain on its way": "Before it starts", "Sunrise, 30 minutes before": "A heads-up", "Sunset, 30 minutes before": "A heads-up", "Dawn, 30 minutes before": "A heads-up", "Dusk, 30 minutes before": "A heads-up",
        "Dock": "Design, place, colors and what's in it", "On your desktop": "Drag widgets to move them", "Add a widget": "Click one, or drag it out", "Clock on the desktop": "A large clock on the wallpaper",
        "Its style": "What kind of clock", "Its color": "The color of the clock", "Its size": "How large the clock is", "Its font": "The letters of the clock", "Its place": "Nine spots, or drag it",
        "What it shows": "The lines of the clock", "Weather with the clock": "Above or below it", "Music with the clock": "The song that plays", "Which screen shows the clock": "For more than one display", "For all widgets": "Lock them, or give all one surface",
        "Your old wallpaper": "The one from before ours", "Match the wallpaper": "Accent color, letters and corners follow the picture", "Browse": "All pictures in one row", "Animated": "Point to preview, click to use", "Gaming": "Point to preview, click to use", "Live": "Point to preview, click to use", "Moving wallpapers": "Your own videos",
        "Anime": "Click one to use it", "Gradients": "Click one to use it", "Calm": "Click one to use it", "Nature": "Click one to use it", "Space": "Click one to use it", "Cars": "Click one to use it",
        "Unlock with my face": "Look at the camera when locked", "Faces": "Who can open this Mac", "Test without locking": "Shows whether it knows you",
        "Claude and Codex": "Both assistants", "Ask Claude in the search box": "Type a question there", "It answers with": "Which model", "Claude Code": "Shows its work in the notch", "Answer its requests here": "Allow or deny from the notch",
        "Claude Code's limits": "How much is used", "Codex": "Only reads its log", "Sound when one is done": "A short chime", "Glow around its bubble": "Light while it works",
        "Color while it works": "The glow then", "Color when it is done": "The glow then", "Color when it needs you": "The glow then", "Color when it fails": "The glow then",
        "Discord in the controls": "Mute and leave from the notch", "Discord call beside the notch": "Shows who is talking",
        "Walkthrough": "Everything this can do", "Website": "Downloads and help", "Open-source licenses": "What we build on", "Quit FaceNotch": "Closes the app",
        "Version": "The one you have", "New in this version": "What changed", "What's new": "What changed", "Look for new versions": "Checks every few hours",
    ]
}

/// Rows that belong together. Bare ones have no ground of their own, like the pictures to choose from.
struct SettingGroup: Identifiable {
    var name: String, bare: Bool, rows: [Setting]
    /// Only shown while this part of the page Wallpaper is chosen. Nil is always.
    var tab: Int?
    var id: String { name + "/" + (rows.first?.title ?? "") }
    init(_ name: String, bare: Bool = false, tab: Int? = nil, @Listing _ rows: () -> [Setting]) { (self.name, self.bare, self.tab, self.rows) = (name, bare, tab, rows()) }

    /// Lets rows be written below each other, some of them only sometimes.
    @resultBuilder enum Listing {
        static func buildExpression(_ s: Setting) -> [Setting] { [s] }
        static func buildBlock(_ l: [Setting]...) -> [Setting] { l.flatMap { $0 } }
        static func buildOptional(_ l: [Setting]?) -> [Setting] { l ?? [] }
        static func buildEither(first l: [Setting]) -> [Setting] { l }
        static func buildEither(second l: [Setting]) -> [Setting] { l }
    }
}

struct SettingsView: View {
    @ObservedObject var model: SettingsModel
    let state: NotchState
    @ObservedObject var modes = Modes.shared
    @ObservedObject var agenda = Agenda.shared
    @ObservedObject var weather = Weather.shared
    @ObservedObject var agents = Agents.shared
    @ObservedObject var ask = AskState.shared
    @ObservedObject var updates = Updates.shared
    @ObservedObject var paper = Wallpaper.shared
    @ObservedObject var keeper = DeskKeeper.shared
    @ObservedObject var looks = Looks.shared
    @ObservedObject var history = History.shared
    @Environment(\.accessibilityReduceMotion) private var calm
    @StateObject var behind = Behind()
    @FocusState private var searching: Bool

    var body: some View {
        HStack(spacing: 0) {
            side.frame(width: 228)
            GeometryReader { g in page(g.size) }.background(Surface.rgb(0x141418))
        }
        .overlay { if model.leaving { UninstallCard { withAnimation(.open) { model.leaving = false } }.transition(.opacity) } }
        .foregroundStyle(.white).environment(\.colorScheme, .dark).environment(\.style, modes.style).ignoresSafeArea()
        .onReceive(paper.$name) { _ in behind.look() }
        .onReceive(paper.$own) { _ in DispatchQueue.main.async { behind.look() } }
        // The window has the keyboard, but nothing should be typed into until somebody wants to.
        .onAppear { DispatchQueue.main.async { searching = false } }
    }

    // MARK: The side

    private var side: some View {
        VStack(alignment: .leading, spacing: 8) {
            field
            ScrollView {
                VStack(spacing: 0) { if model.typed.isEmpty { ForEach(Part.shown) { item($0) } } else { results } }.pill(model.part, corner: 9, light: 0.12, upright: true)
            }.scrollIndicators(.never)
            VStack(spacing: 0) {
                quiet(Part.ideas.name, Part.ideas.symbol, on: model.part == .ideas) { model.go(.ideas) }
                Button { withAnimation(.open) { model.leaving = true } } label: { Label("Uninstall FaceNotch", systemImage: "trash") }.buttonStyle(Plainly()).padding(.top, 6)
            }
        }
        .padding(.horizontal, 12).padding(.top, 40).padding(.bottom, 8).frame(maxHeight: .infinity, alignment: .top)
        .background(Color.black)
    }
    private var field: some View {
        HStack(spacing: 8) {
            Image(systemName: "magnifyingglass").font(.system(size: 13, weight: .medium)).foregroundStyle(.white.opacity(0.6))
            TextField("", text: $model.typed, prompt: Text("Search").foregroundColor(.white.opacity(0.6))).textFieldStyle(.plain).font(.system(size: 13)).focused($searching).onSubmit { if let f = found.first { go(f) } }.onExitCommand { model.typed = ""; searching = false }
            if !model.typed.isEmpty { Button { model.typed = "" } label: { Image(systemName: "xmark.circle.fill").font(.system(size: 12)).foregroundStyle(.white.opacity(0.6)) }.buttonStyle(Press()).accessibilityLabel("Clear").transition(.opacity) }
        }.padding(.horizontal, 11).frame(height: 34).background(RoundedRectangle(cornerRadius: 11, style: .continuous).fill(.white.opacity(0.09)))
            .contentShape(Rectangle()).onTapGesture { searching = true }
            .background { Button("") { searching = true }.keyboardShortcut("f").opacity(0).accessibilityHidden(true) }
    }
    /// What's rarely needed stands below the list, smaller.
    private func quiet(_ t: String, _ s: String, on: Bool, _ go: @escaping () -> Void) -> some View {
        Button(action: go) {
            HStack(spacing: 12) { Image(systemName: s).font(.system(size: 13, weight: .medium)).frame(width: 20); Text(t).font(.system(size: 12.5, weight: .medium)); Spacer(minLength: 0) }
                .foregroundStyle(.white.opacity(on ? 1 : 0.7)).padding(.horizontal, 11).frame(height: 28)
                .background(RoundedRectangle(cornerRadius: 10, style: .continuous).fill(.white.opacity(on ? 0.14 : 0))).contentShape(Rectangle()).animation(.small, value: on)
        }.buttonStyle(Press(grow: 1.01)).accessibilityAddTraits(on ? .isSelected : [])
    }
    private func item(_ p: Part) -> some View {
        let on = model.part == p
        return Button { model.go(p) } label: {
            HStack(spacing: 12) {
                Image(systemName: p.symbol).font(.system(size: 14.5, weight: .medium)).frame(width: 20)
                Text(p.name).font(.system(size: 13.5, weight: on ? .semibold : .medium)); Spacer(minLength: 0)
            }.foregroundStyle(.white.opacity(on ? 1 : 0.85)).padding(.horizontal, 11).frame(height: 36)
                .contentShape(Rectangle()).animation(Move.pill, value: on)
        }.buttonStyle(Press(grow: 1.01)).accessibilityAddTraits(on ? .isSelected : []).spot(p)
    }

    struct Hit: Identifiable { var part: Part, title: String, best: Int; var id: String { part.rawValue + title } }
    /// The rows that have what was typed. Those with it in their name come first.
    var found: [Hit] {
        var l: [Hit] = []
        for p in Part.shown + [.ideas] { for g in groups(p) { for r in g.rows {
            let n = Setting.score(model.typed, r.title, [r.detail ?? "", r.words, g.name, p.name].joined(separator: " "))
            if n > 0 { l.append(Hit(part: p, title: r.title, best: n)) }
        } } }
        return l.filter { $0.best == 2 } + l.filter { $0.best == 1 }
    }
    @ViewBuilder private var results: some View {
        let l = found
        if l.isEmpty { Text("Nothing found").font(.system(size: 13)).foregroundStyle(Color.dim).frame(maxWidth: .infinity).padding(.top, 20) }
        ForEach(l) { f in
            Button { go(f) } label: {
                VStack(alignment: .leading, spacing: 1) {
                    Text(f.title).font(.system(size: 13, weight: .medium)); Text(f.part.name).font(.system(size: 11.5)).foregroundStyle(Color.dim)
                }.lineLimit(1).frame(maxWidth: .infinity, alignment: .leading).padding(.horizontal, 11).frame(height: 44)
                    .background { RoundedRectangle(cornerRadius: 11, style: .continuous).fill(.white.opacity(model.part == f.part && model.lit == f.title ? 0.14 : 0)) }.contentShape(Rectangle())
            }.buttonStyle(Press(grow: 1.01))
        }
    }
    private func go(_ f: Hit) { model.go(f.part, to: f.title) }

    // MARK: The page

    private func page(_ z: CGSize) -> some View {
        VStack(spacing: 0) {
            HStack(spacing: 8) {
                Text(model.part.name).font(.system(size: 22, weight: .semibold)).tracking(-0.4).id(model.part).transition(.opacity)
                Spacer()
                // Nothing on these three can be taken back.
                if ![.face, .about, .ideas].contains(model.part) {
                top("Undo", off: history.past.isEmpty, help: "Takes back the last change to the looks") { history.undo { model.say($0, bad: true) } }
                top("Reset", off: !resets, help: "This page as it was at first. Undo brings yours back.") { reset() }
                }
                top("Done", strong: true) { WidgetKeeper.shared.done(); SettingsWindow.shared.close() }
            }.frame(height: 28).padding(.horizontal, 34).padding(.top, 30).padding(.bottom, 14)
            if model.part == .face, let s = model.setup, s.step != .main { FacePage(s: s, room: z).padding(.bottom, 20).transition(.opacity) } else { pinned(z); rows }
        }
        .overlay(alignment: .bottom) { if let m = model.mark { said(m).padding(.bottom, 18).transition(.blurReplace) } }
    }
    private func top(_ t: String, strong: Bool = false, off: Bool = false, help: String = "", go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 13, weight: .semibold)).fixedSize().foregroundStyle(strong ? .black : .white).padding(.horizontal, 14).frame(height: 28).background(Capsule().fill(strong ? Color.white : .white.opacity(0.1))) }
            .buttonStyle(Press()).disabled(off).opacity(off ? 0.4 : 1).help(help)
    }
    /// What each row does is seen here right away, so it doesn't scroll away.
    @ViewBuilder private func pinned(_ z: CGSize) -> some View {
        let high: CGFloat = z.height < 620 ? 130 : 200
        switch model.part {
        case .look, .wallpaper, .fonts, .closed, .pops:
            let over = model.part == .wallpaper ? model.hovered : nil
            SmallNotch(style: modes.style, kind: model.kind, image: over.flatMap { paper.picture($0.kept) } ?? behind.image, height: high, play: Self.paperMoves(model.papers) && !calm ? over : nil)
                .overlay(alignment: .bottomTrailing) { Segments(list: ["Closed", "Open", "Notification"], value: $model.kind).background(.ultraThinMaterial, in: Capsule()).padding(10) }
                .padding(.horizontal, 34).padding(.bottom, 6).transition(.opacity)
            if model.part == .wallpaper {
                ScrollView(.horizontal) { Segments(list: Self.paperTabs, value: $model.papers) }.scrollIndicators(.never).frame(maxWidth: .infinity, alignment: .leading).padding(.horizontal, 34).padding(.top, 8).transition(.opacity)
            }
        case .dock, .widgets:
            DeskStage(image: behind.image, height: high).padding(.horizontal, 34).padding(.bottom, 6).transition(.opacity)
        default: EmptyView()
        }
    }
    private var rows: some View {
        ScrollViewReader { r in
            ScrollView {
                VStack(alignment: .leading, spacing: 20) { ForEach(groups(model.part).filter { $0.tab == nil || $0.tab == model.papers }) { group($0) } }.padding(.horizontal, 34).padding(.top, 12).padding(.bottom, 34).background(Overlaid())
            }.id(model.part).transition(.opacity)
            .mask { VStack(spacing: 0) { LinearGradient(colors: [.clear, .black], startPoint: .top, endPoint: .bottom).frame(height: 10); Color.black } }
            .onChange(of: model.lit) { _, t in
                guard let t else { return }
                // What was searched for may be in another part of the page.
                if let tab = groups(model.part).first(where: { g in g.rows.contains { $0.id == t } })?.tab { model.papers = tab }
                DispatchQueue.main.async { withAnimation(.open) { r.scrollTo(t, anchor: .center) } }
            }
        }
    }
    private func group(_ g: SettingGroup) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            if !g.name.isEmpty { Text(g.name).font(.system(size: 14, weight: .semibold)).accessibilityAddTraits(.isHeader) }
            if g.bare { ForEach(g.rows) { r in if let d = r.about, r.title != "FaceNotch" { Text(d).font(.system(size: 12)).foregroundStyle(Color.dim) }; r.control().frame(maxWidth: .infinity).background { glow(r, 18).padding(-10) }.id(r.id) } }
            else {
                VStack(spacing: 0) { ForEach(g.rows) { r in row(r, last: r.id == g.rows.last?.id).id(r.id).transition(.opacity) } }
                    .background(Surface.rgb(0x1E1E23)).clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
            }
        }
    }
    private func glow(_ r: Setting, _ corner: CGFloat) -> some View { RoundedRectangle(cornerRadius: corner, style: .continuous).fill(.white.opacity(model.lit == r.title ? 0.12 : 0)) }
    private func row(_ r: Setting, last: Bool) -> some View {
        HStack(spacing: 14) {
            VStack(alignment: .leading, spacing: 1) {
                Text(r.title)
                if let d = r.about { Text(d).font(.system(size: 12, weight: .regular)).foregroundStyle(Color.dim).lineLimit(2).fixedSize(horizontal: false, vertical: true).id(d).transition(.opacity) }
            }.padding(.vertical, 5)
            Spacer(minLength: 0)
            r.control().layoutPriority(1)
        }
        .font(.system(size: 14, weight: .medium)).padding(.horizontal, 18).frame(minHeight: r.about == nil ? 48 : 54)
        .background { glow(r, 0) }
        .overlay(alignment: .bottom) { if !last { Rectangle().fill(.white.opacity(0.09)).frame(height: 0.5).padding(.horizontal, 18) } }
    }
    private func said(_ m: Mark) -> some View {
        HStack(spacing: 9) { SignMark(bad: m.bad); Text(m.words).font(.system(size: 13, weight: .semibold)).lineLimit(1) }
            .padding(.leading, 10).padding(.trailing, 16).frame(height: 38).background(Capsule().fill(Surface.rgb(0x2C2C33)).shadow(color: .black.opacity(0.4), radius: 14, y: 6)).id(m.id)
    }
}

// MARK: What's at the right of a row

/// Green when it's on. Where the knob is says it too.
struct GreenSwitch: ToggleStyle {
    func makeBody(configuration c: Configuration) -> some View {
        Button { withAnimation(.small) { c.isOn.toggle() } } label: {
            Capsule().fill(c.isOn ? Surface.rgb(0x34C759) : .white.opacity(0.18)).frame(width: 42, height: 25)
                .overlay(alignment: c.isOn ? .trailing : .leading) { Circle().fill(.white).shadow(color: .black.opacity(0.3), radius: 1.5, y: 1).padding(2) }
        }.buttonStyle(Press()).accessibilityValue(c.isOn ? "On" : "Off")
    }
}

/// A thin line with a knob, for what's set in percent.
struct Dimmer: View {
    var value: Double, live = true, change: (Double) -> Void
    @State private var held: Double?
    init(value: Double, live: Bool = true, change: @escaping (Double) -> Void) { (self.value, self.live, self.change) = (value, live, change) }
    var body: some View {
        GeometryReader { g in
            let v = max(0, min(1, held ?? value)), way = max(1, g.size.width - 18)
            ZStack(alignment: .leading) {
                Capsule().fill(.white.opacity(0.16)).frame(height: 4.5)
                Capsule().fill(.white).frame(width: 9 + way * v, height: 4.5)
                Circle().fill(.white).shadow(color: .black.opacity(0.35), radius: 2, y: 1).frame(width: 18, height: 18).scaleEffect(held == nil ? 1 : 1.12).offset(x: way * v)
            }.frame(maxHeight: .infinity).contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0)
                .onChanged { e in let n = max(0, min(1, (e.location.x - 9) / way)); held = n; if live { change(n) } }
                .onEnded { e in change(max(0, min(1, (e.location.x - 9) / way))); held = nil })
            .animation(.small, value: held == nil).animation(held == nil ? .small : nil, value: value)
        }.frame(width: 196, height: 26)
        .accessibilityElement().accessibilityValue("\(Int((value * 100).rounded()))%")
        .accessibilityAdjustableAction { d in change(max(0, min(1, value + (d == .increment ? 0.05 : -0.05)))) }
    }
}

/// One of many, all of them in sight. They go on in the next line, from the right. Fonts are written in themselves.
struct Steps: View {
    var list: [String]
    @Binding var value: Int
    /// The place of the first font in the list.
    var written: Int?
    private var at: Int { max(0, min(list.count - 1, value)) }
    var body: some View {
        Lines(gap: 6) {
            ForEach(list.indices, id: \.self) { i in
                let font = written.map { i - $0 } ?? -1, on = i == at
                Button { withAnimation(.small) { value = i } } label: {
                    Text(list[i]).font(font >= 0 ? Letters.face(12.5, .semibold, font) : .system(size: 12.5, weight: .semibold)).letters(max(0, font)).lineLimit(1).fixedSize()
                        .foregroundStyle(on ? .white : .white.opacity(0.62)).padding(.horizontal, 12).frame(height: 28)
                        .background(Capsule().fill(.white.opacity(on ? 0.2 : 0.06))).contentShape(Capsule())
                }.buttonStyle(Press()).accessibilityAddTraits(on ? .isSelected : [])
            }
        }.frame(width: 400, alignment: .trailing).padding(.vertical, 10)
    }
}
/// The scroll bar lies on the page and fades, also with a mouse. Otherwise it would take room from the rows.
private struct Overlaid: NSViewRepresentable {
    final class Finder: NSView {
        override func viewDidMoveToWindow() { super.viewDidMoveToWindow(); DispatchQueue.main.async { [weak self] in self?.enclosingScrollView?.scrollerStyle = .overlay } }
        override func hitTest(_ p: NSPoint) -> NSView? { nil }
    }
    func makeNSView(context: Context) -> Finder { Finder() }
    func updateNSView(_ v: Finder, context: Context) { if v.enclosingScrollView?.scrollerStyle == .legacy { v.enclosingScrollView?.scrollerStyle = .overlay } }
}
/// Lines that fill up and begin at the right.
struct Lines: Layout {
    var gap: CGFloat
    private func lines(_ wide: CGFloat, _ l: Subviews) -> [(range: Range<Int>, width: CGFloat, height: CGFloat)] {
        var out: [(range: Range<Int>, width: CGFloat, height: CGFloat)] = [], from = 0, x: CGFloat = 0, high: CGFloat = 0
        for (i, v) in l.enumerated() {
            let z = v.sizeThatFits(.unspecified)
            if i > from, x + gap + z.width > wide { out.append((from..<i, x, high)); from = i; x = 0; high = 0 }
            x += (i > from ? gap : 0) + z.width; high = max(high, z.height)
        }
        if from < l.count { out.append((from..<l.count, x, high)) }
        return out
    }
    func sizeThatFits(proposal p: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let l = lines(p.width ?? .infinity, subviews)
        return CGSize(width: l.map(\.width).max() ?? 0, height: l.map(\.height).reduce(0, +) + gap * CGFloat(max(0, l.count - 1)))
    }
    func placeSubviews(in b: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        var y = b.minY
        for l in lines(b.width + 0.5, subviews) {
            var x = b.maxX - l.width
            for i in l.range { let z = subviews[i].sizeThatFits(.unspecified); subviews[i].place(at: CGPoint(x: x, y: y + (l.height - z.height) / 2), proposal: .unspecified); x += z.width + gap }
            y += l.height + gap
        }
    }
}

/// Round colors. One more than the usual ones is a person's own.
struct Swatches: View {
    var list: [Color]
    @Binding var value: Int
    var body: some View {
        HStack(spacing: 5) {
            ForEach(list.indices, id: \.self) { i in
                let on = value == i, own = list.count > Style.colours.count && i == list.count - 1
                Button { value = i } label: {
                    Circle().fill(list[i]).overlay(Circle().strokeBorder(.white.opacity(0.25), lineWidth: 0.8)).frame(width: 21, height: 21)
                        .overlay { if own { Image(systemName: "eyedropper.halffull").font(.system(size: 9.5, weight: .bold)).foregroundStyle(.black) } }
                        .padding(3.5).overlay { if on { Circle().strokeBorder(.white, lineWidth: 1.8).transition(.scale(scale: 0.6).combined(with: .opacity)) } }
                }.buttonStyle(Press()).accessibilityLabel(own ? "Your own color" : "Color \(i + 1)").accessibilityAddTraits(on ? .isSelected : [])
            }
        }
    }
}

// MARK: Taking it back

/// What the desktop and the notch looked like before each change, for Undo. Only while the settings are open.
final class History: ObservableObject {
    static let shared = History()
    struct Snap: Equatable {
        var style: Style, desk: Desk, list: [DeskWidget], surface: Surface?, locked: Bool, dock: DockBook, wall: String, moving: Moving.Choice, match: Bool, prefs: [Int]
    }
    @Published private(set) var past: [Snap] = []
    private var last: Snap?, ear: AnyCancellable?, quiet = Date.distantPast

    private func now() -> Snap {
        let w = WidgetKeeper.shared
        return Snap(style: Modes.shared.style, desk: DeskKeeper.shared.desk, list: w.list, surface: w.surface, locked: w.locked, dock: DockKeeper.shared.book, wall: Looks.wall(copy: true), moving: Moving.shared.kept.choice, match: WallMatch.shared.on, prefs: Pref.all.map { $0.get() })
    }
    func start() {
        guard ear == nil else { return }
        past = []; last = now()
        let all: [ObservableObjectPublisher] = [Modes.shared.objectWillChange, DeskKeeper.shared.objectWillChange, WidgetKeeper.shared.objectWillChange, DockKeeper.shared.objectWillChange, Weather.shared.objectWillChange, Gizmos.shared.objectWillChange, SettingsWindow.shared.model.objectWillChange, Wallpaper.shared.objectWillChange, Moving.shared.objectWillChange, WallMatch.shared.objectWillChange]
        // A slider that's dragged is one step, not a hundred.
        ear = Publishers.MergeMany(all).debounce(for: .seconds(0.6), scheduler: DispatchQueue.main).sink { [weak self] _ in self?.note() }
    }
    func stop() { ear = nil; past = []; last = nil; Looks.shared.held = [] }
    private func note() {
        let n = now()
        defer { last = n }
        guard let l = last, l != n, Date() > quiet else { return }
        past = Array((past + [l]).suffix(30))
        Looks.shared.held = Set(past.map(\.wall))
    }
    func undo(wrong: @escaping (String) -> Void) {
        guard let s = past.popLast() else { return }
        // What it changes itself isn't a new step.
        quiet = Date().addingTimeInterval(2.5); last = s
        WallMatch.shared.set(s.match)
        withAnimation(.open) { Modes.shared.style = s.style }
        DeskKeeper.shared.change { $0 = s.desk }
        WidgetKeeper.shared.hold(s.list, s.surface, s.locked)
        DockKeeper.shared.change { $0 = s.dock }
        for (p, v) in zip(Pref.all, s.prefs) where p.get() != v { p.set(v) }
        SettingsWindow.shared.state.changed(); SettingsWindow.shared.model.touch()
        Looks.hang(s.wall) { w in
            if let w { wrong(w) } else { Moving.shared.data = try? JSONEncoder().encode(s.moving) }
        }
    }
}

/// A setting that's kept beside the style, as a number, for Undo and Reset.
struct Pref {
    var part: Part, get: () -> Int, set: (Int) -> Void, first: Int
    private static func flag(_ part: Part, _ first: Bool, _ get: @escaping () -> Bool, _ set: @escaping (Bool) -> Void) -> Pref {
        Pref(part: part, get: { get() ? 1 : 0 }, set: { set($0 == 1) }, first: first ? 1 : 0)
    }
    private static func tool(_ name: String, _ first: Bool) -> Pref { flag(.pages, first, { Gizmos.shared.isOn(name) }, { Gizmos.shared.set(name, $0) }) }
    static let all: [Pref] = general + pages + rest
    private static let general: [Pref] = [
        flag(.general, false, { Prefs.byClick }, { Prefs.byClick = $0 }),
        Pref(part: .general, get: { Prefs.screen }, set: { Prefs.screen = $0 }, first: 0),
        flag(.general, true, { Prefs.hideFull }, { Prefs.hideFull = $0 }),
        flag(.general, true, { Prefs.haptics }, { Prefs.haptics = $0 }),
        flag(.general, true, { Prefs.menuIcon }, { Prefs.menuIcon = $0 }),
        flag(.general, true, { Prefs.updates }, { Prefs.updates = $0 }),
        flag(.general, true, { Prefs.openKeys }, { Prefs.openKeys = $0 }),
        flag(.general, true, { Prefs.copyKeys }, { Prefs.copyKeys = $0 }),
        flag(.general, false, { Prefs.pageKeys }, { Prefs.pageKeys = $0 }),
        flag(.general, false, { Prefs.micKeys }, { Prefs.micKeys = $0 }),
        flag(.general, true, { Prefs.wordKeys }, { Prefs.wordKeys = $0 }),
        flag(.general, true, { Prefs.tapeKeys }, { Prefs.tapeKeys = $0 }),
        flag(.general, true, { Prefs.colorKeys }, { Prefs.colorKeys = $0 }),
        flag(.general, true, { Prefs.askKeys }, { Prefs.askKeys = $0 })]
    private static let pages: [Pref] = [
        flag(.pages, false, { Prefs.lyrics }, { Prefs.lyrics = $0 }),
        flag(.pages, true, { Prefs.copies }, { Prefs.copies = $0 }),
        flag(.pages, true, { Prefs.pasteOnClick }, { Prefs.pasteOnClick = $0 }),
        flag(.pages, Locale.current.measurementSystem == .us, { Weather.shared.fahrenheit }, { Weather.shared.fahrenheit = $0 }),
        tool("grid", true), tool("calc", true), tool("voice", true), tool("speed", true), tool("photos", true), tool("todo", true), tool("clips", true), tool("ruler", true), tool("temperature", true),
        tool("homePresets", false), tool("homeTodo", false), tool("morePresets", true), tool("moreTodo", true), tool("edgeBars", false)]
    private static let rest: [Pref] = [
        flag(.controls, true, { Prefs.tapeSound }, { Prefs.tapeSound = $0 }),
        Pref(part: .controls, get: { Prefs.colorAs }, set: { Prefs.colorAs = $0 }, first: 0),
        Pref(part: .pops, get: { Prefs.tone }, set: { Prefs.tone = $0 }, first: 0),
        Pref(part: .pops, get: { Prefs.loud }, set: { Prefs.loud = $0 }, first: 100),
        flag(.ai, true, { Prefs.quickAsk }, { Prefs.quickAsk = $0 }),
        flag(.ai, true, { Prefs.claudeAnswers }, { Prefs.claudeAnswers = $0 }),
        flag(.ai, true, { Prefs.doneSound }, { Prefs.doneSound = $0 }),
        flag(.ai, true, { Prefs.discord }, { Prefs.discord = $0; DiscordCall.shared.look() }),
        flag(.ai, true, { Prefs.callSign }, { Prefs.callSign = $0 }),
        Pref(part: .ai, get: { Prefs.model }, set: { Prefs.model = $0 }, first: 0),
        flag(.wallpaper, true, { Moving.shared.saves }, { Moving.shared.saves = $0 }),
        flag(.widgets, false, { DesktopIcons.hidden }, { DesktopIcons.set($0) })]
}

/// What Reset does to a page.
extension SettingsView {
    var resets: Bool { [.general, .ai, .look, .fonts, .closed, .pages, .controls, .pops, .dock, .widgets, .wallpaper].contains(model.part) }
    func reset() {
        let n = Style()
        var s = modes.style
        switch model.part {
        case .general: s.spot = n.spot
        case .ai: (s.glow, s.glowBusy, s.glowDone, s.glowAsk, s.glowFail) = (n.glow, n.glowBusy, n.glowDone, n.glowAsk, n.glowFail)
        case .look: WallMatch.shared.set(false); s = modes.style.plainLook
        case .fonts: (s.font, s.hours, s.seconds, s.clockColour, s.dateAs) = (n.font, n.hours, n.seconds, n.clockColour, n.dateAs)
        case .closed:
            (s.closed, s.idle, s.left, s.middle, s.right, s.closedWeather, s.gadgetSign, s.sensors) = (n.closed, n.idle, n.left, n.middle, n.right, n.closedWeather, n.gadgetSign, n.sensors)
            (s.progress, s.split, s.strip, s.songTitle, s.songLine, s.keepTime, s.realBars) = (n.progress, n.split, n.strip, n.songTitle, n.songLine, n.keepTime, n.realBars)
        case .pages:
            (s.row, s.opensOn, s.musicPage, s.search, s.calendar, s.weather, s.timer, s.claude) = (n.row, n.opensOn, n.musicPage, n.search, n.calendar, n.weather, n.timer, n.claude)
            (s.shelf, s.copies, s.note, s.homeWeather, s.dropTools, s.focus) = (n.shelf, n.copies, n.note, n.homeWeather, n.dropTools, n.focus)
        case .controls: s.knobs = n.knobs
        case .pops:
            (s.volumePop, s.gadgetPop, s.powerPop, s.downloadPop, s.songPop, s.capsPop, s.meetingPop, s.rainPop) = (n.volumePop, n.gadgetPop, n.powerPop, n.downloadPop, n.songPop, n.capsPop, n.meetingPop, n.rainPop)
            (s.sunrisePop, s.sunsetPop, s.dawnPop, s.duskPop, s.alerts, s.onlyHere, s.onlyClaude, s.alertText, s.appColour) = (n.sunrisePop, n.sunsetPop, n.dawnPop, n.duskPop, n.alerts, n.onlyHere, n.onlyClaude, n.alertText, n.appColour)
        case .dock:
            // Whether it's on, what's in it, and what happens to Apple's stay.
            DockKeeper.shared.change { b in var d = DockBook(); (d.on, d.apps, d.folders, d.firm) = (b.on, b.apps, b.folders, b.firm); b = d }
        case .widgets:
            keeper.change { d in var f = Desk(); (f.on, f.screen) = (d.on, d.screen); d = f }
            WidgetKeeper.shared.plain()
        case .wallpaper: s.takePaper(false); if paper.on { paper.putBack() }
        default: return
        }
        withAnimation(.open) { modes.style = s }
        for p in Pref.all where p.part == model.part && p.get() != p.first { p.set(p.first) }
        state.changed(); model.touch()
        model.say("Back to how it was at first. Undo brings yours back.")
    }
}

/// The wallpaper with the clock, the widgets and the dock where they are, small.
struct DeskStage: View {
    var image: CGImage?, height: CGFloat
    @ObservedObject private var desk = DeskKeeper.shared
    @ObservedObject private var widgets = WidgetKeeper.shared
    @ObservedObject private var dock = DockKeeper.shared
    @ObservedObject private var modes = Modes.shared
    var body: some View {
        let screen = (Place.screen ?? NSScreen.main)?.frame.size ?? CGSize(width: 1440, height: 900), k = height / max(1, screen.height)
        GeometryReader { g in
            ZStack(alignment: .topLeading) {
                Vista(image: image).frame(width: g.size.width, height: height)
                if desk.desk.on {
                    DeskClock(desk: desk.desk, now: desk.now, hours: modes.style.hours, above: desk.lines(1), below: desk.lines(2)).fixedSize().scaleEffect(k)
                        .position(x: g.size.width * desk.desk.x, y: height * desk.desk.y)
                }
                if let feed = widgets.feed, let first = widgets.screens.first {
                    let area = widgets.area(first.screen).size, seats = widgets.seats
                    ForEach(widgets.list.filter { $0.off != true }) { w in
                        if let s = seats[w.id], s.screen == first.id {
                            let z = w.points, on = widgets.ground(w)
                            WidgetPlate(widget: w, surface: on.isGlass ? .graphite : on, feed: feed, live: false).frame(width: z.width, height: z.height).scaleEffect(k)
                                .position(x: s.rect.midX / max(1, area.width) * g.size.width, y: s.rect.midY / max(1, area.height) * height)
                        }
                    }
                }
                if dock.book.on {
                    DockSketch(look: DockLook.all[dock.book.design], fill: dock.book.color.map(Surface.rgb) ?? .black, sky: false, side: dock.book.edge).frame(width: g.size.width, height: height)
                }
            }.frame(width: g.size.width, height: height, alignment: .topLeading)
        }
        .frame(height: height).clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous)).allowsHitTesting(false).environment(\.style, modes.style).accessibilityHidden(true)
    }
}

/// A color of one's own: none, a few ready ones, or any other.
struct Tones: View {
    var none: String, list: [Int], value: Int?, set: (Int?) -> Void
    var body: some View {
        HStack(spacing: 5) {
            Chip(none, on: value == nil) { set(nil) }
            ForEach(list, id: \.self) { c in
                Button { set(c) } label: {
                    Circle().fill(Surface.rgb(c)).overlay(Circle().strokeBorder(.white.opacity(0.3), lineWidth: 0.8)).frame(width: 20, height: 20)
                        .padding(3).overlay { if value == c { Circle().strokeBorder(.white, lineWidth: 1.6) } }
                }.buttonStyle(Press()).accessibilityLabel("Color").accessibilityAddTraits(value == c ? .isSelected : [])
            }
            Chip("Any color", on: value.map { !list.contains($0) } ?? false) { Colours.shared.open(value ?? list.first ?? 0) { set($0) } }
        }
    }
    static let glass = [0x0A84FF, 0x5E5CE6, 0xBF5AF2, 0xFF375F, 0xFF9F0A, 0x30D158]
    static let dark = [0x000000, 0x1A1A1C, 0x10162A, 0x0C2018, 0x201230]
    static let light = [0xFFFFFF, 0xFFD60A, 0x3CD66E, 0x4696FF, 0xAA78FF, 0xFF6EAF]
}

// MARK: Small pictures to choose from

/// A picture of the desktop with a small notch on a surface.
struct Mini: View {
    var style: Style, image: CGImage?, song: (Color, Color)?
    var height: CGFloat = 64
    /// How large the notch is in it.
    var part: CGFloat = 1
    var body: some View {
        let shape = NotchShape(top: height * 0.05 * part, bottom: height * 0.19 * part)
        Vista(image: image).frame(maxWidth: .infinity).frame(height: height)
            // The two glasses are painted from the picture itself, so they look right on every Mac and never alike:
            // frosted is even and milky, liquid is clear and a little larger, like a lens.
            .overlay {
                if style.surface.isGlass {
                    let liquid = style.surface == .liquid
                    Vista(image: image).scaleEffect(liquid ? 1.3 : 1, anchor: .top).blur(radius: liquid ? height * 0.008 : height * 0.11, opaque: true)
                        .overlay { liquid ? Color.black.opacity(0.1) : Color(red: 0.5, green: 0.51, blue: 0.56).opacity(0.42) }
                        .overlay { if liquid, style.glassTint >= 0 { Surface.rgb(style.glassTint).opacity(0.28) } }
                        .mask(alignment: .top) { shape.frame(width: height * 1.05 * part, height: height * 0.53 * part) }
                }
            }
            .overlay(alignment: .top) {
                Group { if style.surface.isGlass { Color.clear } else { Ground(surface: style.surface, corner: shape.bottom, hangs: true, ear: shape.top, song: song) } }.clipShape(shape)
                    .overlay { shape.stroke(LinearGradient(colors: [.clear, .white.opacity(style.surface == .liquid ? 0.75 : style.surface.rim)], startPoint: .top, endPoint: .bottom), lineWidth: 1) }
                    .frame(width: height * 1.05 * part, height: height * 0.53 * part)
            }
            .environment(\.style, style).environment(\.near, true)
    }
}
/// The ring around what's chosen, a little outside of it.
private struct Chosen: ViewModifier {
    var on: Bool, corner: CGFloat = 16
    func body(content: Content) -> some View {
        content.clipShape(RoundedRectangle(cornerRadius: corner, style: .continuous))
            .overlay { RoundedRectangle(cornerRadius: corner, style: .continuous).strokeBorder(.white.opacity(0.12), lineWidth: 0.8) }
            .overlay { if on { RoundedRectangle(cornerRadius: corner + 4, style: .continuous).strokeBorder(.white, lineWidth: 1.8).padding(-4).transition(.scale(scale: 0.94).combined(with: .opacity)) } }
    }
}
private func caption(_ t: String, _ on: Bool) -> some View { Text(t).font(.system(size: 12, weight: on ? .semibold : .medium)).foregroundStyle(.white.opacity(on ? 1 : 0.7)).lineLimit(1).minimumScaleFactor(0.85) }

/// The colors of the gradient. The last one has two of one's own.
struct Gradients: View {
    var style: Style, choose: (Int) -> Void
    var body: some View {
        HStack(spacing: 14) {
            ForEach(Array(0...Surface.gradients.count), id: \.self) { i in
                let on = min(style.gradient, Surface.gradients.count) == i
                let name = i < Surface.gradients.count ? Surface.gradients[i].name : "Your own"
                Button { choose(i) } label: {
                    VStack(spacing: 9) { Ground(surface: .gradient, corner: 0).environment(\.style, with(i)).frame(maxWidth: .infinity).frame(height: 46).modifier(Chosen(on: on, corner: 14)); caption(name, on) }
                }.buttonStyle(Press()).accessibilityAddTraits(on ? .isSelected : [])
            }
        }.padding(.top, 2)
    }
    private func with(_ i: Int) -> Style { var n = style; n.gradient = i; return n }
}

/// The ready-made looks, the saved ones, and the button that saves one.
struct LookPictures: View {
    /// The clock of a look as a picture, drawn once and made small smoothly.
    @MainActor private enum SmallClock {
        private static var kept: [String: CGImage] = [:]
        static func letGo() { kept = [:] }
        static func of(_ d: Desk, _ hours: Int) -> CGImage? {
            let key = "\(d.kind) \(d.tint) \(d.own) \(hours) \(d.font) \(d.date) \(d.weekday) \(d.time)"
            if let i = kept[key] { return i }
            var plain = d; plain.size = 100
            let r = ImageRenderer(content: DeskClock(desk: plain, now: DeskKeeper.shared.now, hours: hours).fixedSize())
            r.scale = 1; let i = r.cgImage; kept[key] = i; return i
        }
    }
    @MainActor static func letGo() { SmallClock.letGo() }
    @ObservedObject var looks: Looks
    var style: Style, behind: CGImage?
    /// How many beside each other, and how high they are.
    var across = 5, high: CGFloat = 78
    var say: (String) -> Void
    @State private var over: String?
    @ObservedObject private var paper = Wallpaper.shared
    var body: some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: across == 5 ? 18 : 14), count: across), spacing: across == 5 ? 18 : 12) {
            ForEach(Looks.ready) { o in tile(o) { caption(o.name, looks.worn(o)) } }
            ForEach(looks.own) { o in
                tile(o) { Rename(name: o.name) { looks.rename(o, $0) } }
                    .overlay(alignment: .topTrailing) {
                        if over == o.id { Button { looks.remove(o) } label: { Image(systemName: "xmark").font(.system(size: 9, weight: .heavy)).foregroundStyle(.black).frame(width: 20, height: 20).background(Circle().fill(.white)) }.buttonStyle(Press()).help("Remove this look").offset(x: 6, y: -6).transition(.scale.combined(with: .opacity)) }
                    }
                    .onHover { h in withAnimation(.small) { over = h ? o.id : over == o.id ? nil : over } }.transition(.scale(scale: 0.9).combined(with: .opacity))
            }
            Button { looks.keep() } label: {
                VStack(spacing: 9) {
                    Image(systemName: "plus").font(.system(size: 18, weight: .medium)).foregroundStyle(Color.dim).frame(maxWidth: .infinity).frame(height: high).background(RoundedRectangle(cornerRadius: 16, style: .continuous).fill(.white.opacity(0.06)))
                    caption("Save this look", false)
                }
            }.buttonStyle(Press())
        }.padding(.top, 2)
    }
    private func tile<C: View>(_ o: Looks.One, @ViewBuilder _ name: () -> C) -> some View {
        VStack(spacing: 9) {
            Button { looks.wear(o) { if let w = $0 { say(w) } } } label: {
                Mini(style: o.on(style), image: looks.picture(o) ?? behind, song: nil, height: high, part: 0.7).overlay { clock(o) }.modifier(Chosen(on: looks.worn(o)))
            }.buttonStyle(Press()).accessibilityLabel(o.name)
            name()
        }
    }
    /// The clock where it would be, in a small desktop of 124 x 78.
    @ViewBuilder private func clock(_ o: Looks.One) -> some View {
        if o.desk.on {
            GeometryReader { g in
                if let p = SmallClock.of(o.desk, style.hours) {
                    let k = min(0.13 * CGFloat(o.desk.size) / 100, 0.64 * g.size.width / CGFloat(p.width), 0.4 * g.size.height / CGFloat(p.height))
                    Image(decorative: p, scale: 1).resizable().interpolation(.high).frame(width: CGFloat(p.width) * k, height: CGFloat(p.height) * k)
                        // Below the small notch, which is much larger than a real one would be here.
                        .position(x: max(26, min(g.size.width - 26, g.size.width * o.desk.x)), y: g.size.height * 0.7)
                }
            }.allowsHitTesting(false)
        }
    }
    /// A name that can be typed over.
    private struct Rename: View {
        var name: String, done: (String) -> Void
        @State private var typed = ""
        @FocusState private var on: Bool
        var body: some View {
            TextField("", text: $typed).textFieldStyle(.plain).multilineTextAlignment(.center).font(.system(size: 12, weight: .medium)).focused($on)
                .onAppear { typed = name }.onSubmit { on = false }.onChange(of: on) { _, o in if !o { done(typed); if typed.trimmingCharacters(in: .whitespaces).isEmpty { typed = name } } }.help("Click to rename")
        }
    }
}

// MARK: Putting things in order

extension Knob {
    /// Its picture and its name while nothing is on.
    var face: (String, String) {
        switch self {
        case .mic: return ("mic", "Mute mic")
        case .shot: return ("camera.viewfinder", "Screenshot")
        case .record: return ("record.circle", "Record")
        case .awake: return ("cup.and.saucer", "Awake")
        case .lock: return ("lock", "Lock")
        case .dark: return ("moon", "Dark mode")
        case .text: return ("text.viewfinder", "Copy text")
        case .color: return ("eyedropper", "Pick color")
        case .mirror: return ("person.crop.square", "Mirror")
        case .mixer: return ("slider.vertical.3", "App volume")
        case .health: return ("cpu", "This Mac")
        }
    }
}

/// Things in the order they have, and below them those that aren't shown. They're dragged, or moved with the buttons.
struct Arrange: View {
    struct Item: Identifiable, Equatable { var id: String, symbol: String, name: String }
    var inside: [Item], outside: [Item]
    /// So many are always shown: one that comes in pushes another one out.
    var most: Int?
    var below: String
    /// The new order of those that are shown.
    var change: ([String]) -> Void
    @State private var held: String?
    @State private var finger = CGPoint.zero
    @State private var chosen: String?
    static let across = 5, gap: CGFloat = 10, tall: CGFloat = 66, middle: CGFloat = 38
    private static func block(_ n: Int) -> CGFloat { CGFloat(max(1, (n + across - 1) / across)) * (tall + gap) - gap }

    /// The shown ones after one of them went to another place.
    static func moved(_ id: String, into: Bool, at: Int, _ inside: [String], _ outside: [String], most: Int?) -> [String] {
        var l = inside.filter { $0 != id }
        if into {
            l.insert(id, at: max(0, min(at, l.count, (most ?? .max) - 1)))
            if let most, l.count > most { l.removeLast(l.count - most) }
            return l
        }
        guard let was = inside.firstIndex(of: id) else { return inside }
        if most != nil {
            guard !outside.isEmpty else { return inside }
            l.insert(outside[max(0, min(at, outside.count - 1))], at: was)
        }
        return l
    }
    /// Which place a point is at.
    static func place(_ p: CGPoint, wide: CGFloat, _ inside: Int, _ outside: Int) -> (into: Bool, at: Int) {
        let top = block(inside), into = p.y < top + middle / 2, y = max(0, p.y - (into ? 0 : top + middle)), n = into ? inside : outside
        let i = Int(y / (tall + gap)) * across + max(0, min(across - 1, Int(max(0, p.x) / (wide + gap))))
        return (into, min(i, max(0, n)))
    }

    var body: some View {
        VStack(spacing: 12) {
            GeometryReader { g in
                let wide = max(1, (g.size.width - Self.gap * CGFloat(Self.across - 1)) / CGFloat(Self.across))
                ZStack(alignment: .topLeading) {
                    Text(below).font(.system(size: 12, weight: .medium)).foregroundStyle(Color.dim).frame(height: Self.middle).offset(y: Self.block(inside.count))
                    if outside.isEmpty { RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(.white.opacity(0.14), style: StrokeStyle(lineWidth: 1, dash: [6, 5])).frame(height: Self.tall).offset(y: Self.block(inside.count) + Self.middle) }
                    ForEach(inside + outside) { tile($0, wide) }
                }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading).coordinateSpace(name: "arrange")
            }.frame(height: Self.block(inside.count) + Self.middle + Self.block(outside.count))
            buttons.frame(height: 30)
        }.animation(.small, value: inside).animation(.small, value: outside)
    }
    private func spot(_ i: Item, _ wide: CGFloat) -> CGPoint {
        let n = inside.firstIndex(of: i), k = n ?? outside.firstIndex(of: i) ?? 0
        return CGPoint(x: CGFloat(k % Self.across) * (wide + Self.gap), y: CGFloat(k / Self.across) * (Self.tall + Self.gap) + (n == nil ? Self.block(inside.count) + Self.middle : 0))
    }
    private func tile(_ i: Item, _ wide: CGFloat) -> some View {
        let up = held == i.id, at = spot(i, wide), shown = inside.contains(i)
        return VStack(spacing: 6) {
            Glyph(name: i.symbol, size: 18, weight: .medium).frame(height: 22)
            Text(i.name).font(.system(size: 12, weight: .medium)).lineLimit(1).minimumScaleFactor(0.8)
        }
        .foregroundStyle(.white.opacity(shown || up ? 1 : 0.6)).padding(.horizontal, 6).frame(width: wide, height: Self.tall)
        .background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Surface.rgb(up ? 0x34343C : shown ? 0x2A2A31 : 0x1E1E23)))
        .overlay { if chosen == i.id { RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(.white.opacity(0.82), lineWidth: 1.5) } }
        .scaleEffect(up ? 1.05 : 1).shadow(color: .black.opacity(up ? 0.45 : 0), radius: 10, y: 5)
        .contentShape(Rectangle())
        .offset(x: up ? finger.x - wide / 2 : at.x, y: up ? finger.y - Self.tall / 2 : at.y).zIndex(up ? 1 : 0)
        .onTapGesture { withAnimation(.small) { chosen = chosen == i.id ? nil : i.id } }
        .gesture(DragGesture(minimumDistance: 3, coordinateSpace: .named("arrange")).onChanged { d in
            finger = d.location
            if held != i.id { withAnimation(.small) { held = i.id; chosen = i.id } }
            let to = Self.place(d.location, wide: wide, inside.count, outside.count)
            move(i.id, to.into, to.at)
        }.onEnded { _ in withAnimation(.small) { held = nil } })
        .accessibilityElement(children: .combine).accessibilityAddTraits(.isButton).accessibilityAction { chosen = i.id }
    }
    private func move(_ id: String, _ into: Bool, _ at: Int) {
        let was = inside.map(\.id), l = Self.moved(id, into: into, at: at, was, outside.map(\.id), most: most)
        if l != was { change(l) }
    }

    @ViewBuilder private var buttons: some View {
        if let c = chosen {
            let i = inside.firstIndex { $0.id == c }
            HStack(spacing: 8) {
                if let i {
                    Chip("Move left", "chevron.left") { move(c, true, i - 1) }.disabled(i == 0).opacity(i == 0 ? 0.4 : 1)
                    Chip("Move right", "chevron.right") { move(c, true, i + 1) }.disabled(i == inside.count - 1).opacity(i == inside.count - 1 ? 0.4 : 1)
                    Chip("Take out", "minus") { move(c, false, 0) }.disabled(most != nil && outside.isEmpty)
                } else { Chip("Put in", "plus") { move(c, true, inside.count) } }
            }.transition(.opacity)
        } else { Text("Drag them where you want them, or click one to move it with buttons").font(.system(size: 12)).foregroundStyle(Color.dim).transition(.opacity) }
    }
}
