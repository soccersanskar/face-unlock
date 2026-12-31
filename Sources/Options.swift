import ServiceManagement
import SwiftUI

/// The settings by subject, in the order they have at the left of their window.
enum Part: String, CaseIterable, Identifiable {
    case general = "General", look = "Look", cursor = "Cursor", notch = "Notch", pops = "Notifications", dock = "Dock"
    case widgets = "Widgets", wallpaper = "Wallpaper", face = "Face unlock", ai = "AI", about = "About"
    var id: String { rawValue }
    /// The dock and the widgets have a page as soon as there's something for it. AI has one where there is any.
    static var shown: [Part] { allCases.filter(\.there) }
    private var there: Bool {
        switch self {
        case .dock, .widgets: return SettingsWindow.extra[self] != nil
        case .face: return Edition.face
        case .cursor: return Edition.notch
        case .ai: return Edition.ai || Edition.chooses
        default: return true
        }
    }
    var name: String { rawValue }
    var symbol: String {
        switch self {
        case .general: return "square.grid.2x2"
        case .look: return "paintpalette"
        case .cursor: return "cursorarrow"
        case .notch: return "rectangle.topthird.inset.filled"
        case .pops: return "bell"
        case .dock: return "dock.rectangle"
        case .widgets: return "puzzlepiece.extension"
        case .wallpaper: return "photo"
        case .face: return "lock"
        case .ai: return "sparkles"
        case .about: return "info.circle"
        }
    }
}

/// All rows of the settings. The search looks through the same ones.
extension SettingsView {
    func groups(_ p: Part) -> [SettingGroup] {
        let l: [SettingGroup]
        switch p {
        case .general: l = general
        case .look: l = look
        case .cursor: l = cursor
        case .notch: l = notch
        case .pops: l = pops
        case .dock: l = [slot(p, p.name)]
        case .widgets: l = widgets
        case .wallpaper: l = wallpaper
        case .face:
            #if NOTCHONLY
            l = face
            #else
            l = face + lockGroups
            #endif
        case .ai: l = assistants
        case .about: l = about
        }
        return l.filter { !$0.rows.isEmpty }
    }
    /// The place for a page or a part of one that lives in another file.
    private func slot(_ p: Part, _ name: String) -> SettingGroup {
        SettingGroup(name, bare: true) { if let v = SettingsWindow.extra[p] { Setting(name, words: (SettingsWindow.words[p] ?? []).joined(separator: " ")) { v() } } }
    }

    // MARK: General

    private var general: [SettingGroup] { [opening, startup, newVersions, slot(.general, "Permissions"), shortcuts] }
    private var opening: SettingGroup {
        SettingGroup("Opening") {
            choice("Open it by", ["Pointing", "Clicking"], kept({ Prefs.byClick ? 1 : 0 }, { Prefs.byClick = $0 == 1 }), words: "hover click mouse")
            choice("Place", ["Middle", "Left", "Right"], style(\.spot), words: "position side")
            Setting("Screen", NSScreen.screens.count < 2 ? "Only one is connected" : nil, words: "display monitor") { Segments(list: ["Main", "Second", "All", "Follow pointer"], value: kept({ Prefs.screen }, { Prefs.screen = $0 })) }
            toggle("Hide in full screen", kept({ Prefs.hideFull }, { Prefs.hideFull = $0 }), words: "games films")
            toggle("Tap on the trackpad when it opens", kept({ Prefs.haptics }, { Prefs.haptics = $0 }), words: "haptic")
        }
    }
    private var startup: SettingGroup {
        SettingGroup("Startup") {
            toggle("Open when I sign in", Binding(get: { SMAppService.mainApp.status == .enabled }, set: { signIn($0) }), words: "start login startup")
            toggle("Icon in the menu bar", kept({ Prefs.menuIcon }, { Prefs.menuIcon = $0 }))
        }
    }
    private var newVersions: SettingGroup {
        SettingGroup("Updates") {
            toggle("Look for new versions", "You have \(Updates.named)", kept({ Prefs.updates }, { Prefs.updates = $0 }), words: "update")
        }
    }
    private var shortcuts: SettingGroup {
        SettingGroup("Keyboard shortcuts") {
            keys("N opens, H hides, K searches, G shows tools", "openKeys")
            keys("V opens what I copied", "copyKeys")
            keys("1 to 9 open a page", "pageKeys")
            keys("M mutes the microphone", "micKeys")
            keys("T copies text off the screen", "wordKeys")
            keys("R records the screen", "tapeKeys")
            keys("C picks a color", "colorKeys")
            if Edition.ai { keys("A asks Claude", "askKeys") }
        }
    }
    private func signIn(_ on: Bool) {
        do { if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } } catch { SMAppService.openSystemSettingsLoginItems(); model.say("Allow FaceNotch under Login Items", bad: true) }
        model.touch()
    }
    private func keys(_ t: String, _ name: String) -> Setting { toggle("⌃⌥ " + t, kept({ UserDefaults.standard.bool(forKey: name) }, { UserDefaults.standard.set($0, forKey: name) }), words: "keys keyboard control option") }

    // MARK: Look

    private var real: Bool { state.place.real }
    private var look: [SettingGroup] { [theme, gradients, colors, shapeAndSize, textAndClock, savedLooks] }
    private var theme: SettingGroup {
        SettingGroup("Theme") {
            Setting("Surface", words: "color black graphite frosted liquid clear glass gradient music wallpaper background material") {
                // Black is the plain color in its darkest, on a tile of its own.
                Segments(list: ["Black", "Color", "Graphite", "Frosted", "Glass", "Gradient", "Music", "Wallpaper"], pad: 7, value: Binding(get: { modes.style.tile }, set: { i in withAnimation(.small) { modes.style.pick(i) } }))
            }
        }
    }
    private var gradients: SettingGroup {
        let s = modes.style
        return SettingGroup("Gradient", bare: true) {
            if s.surface == .gradient { Setting("Gradient", words: "" + Surface.gradients.map(\.name).joined(separator: " ")) { Gradients(style: s) { v in change(\.gradient, v) } } }
        }
    }
    private var colors: SettingGroup {
        let s = modes.style, own = s.accent >= Style.colours.count
        return SettingGroup("Colors") {
            if s.surface == .gradient, s.gradient >= Surface.gradients.count { well("First color", \.gradientOne); well("Second color", \.gradientTwo) }
            if s.surface.isGlass, s.surface != .clear { slider("Tint of the glass", 0...100, \.shade, words: "dark transparent") }
            if s.surface == .liquid || s.surface == .clear { Setting("Color of the glass", words: "liquid tint colour") { Tones(none: "None", list: Tones.glass, value: s.surface == .clear || s.glassTint < 0 ? nil : s.glassTint, clear: (s.surface == .clear, { withAnimation(.small) { modes.style.surface = .clear; modes.style.glassTint = -1 } })) { v in withAnimation(.small) { modes.style.surface = .liquid; modes.style.glassTint = v ?? -1 } } } }
            // One plain color, black to begin with.
            if s.surface == .black {
                swatches("Background", Style.backs + [Style.shade(s.deep)], style(\.ground), words: "black plain any color", mine: true)
                if s.ground == Style.backs.count { Setting("Your own background", words: "any color rainbow hue") {
                    Rainbow(value: s.deep) { v in change(\.deep, v) }.frame(width: 190)
                } }
                slider("See-through", 0...60, \.through, words: "transparent opacity")
            }
            swatches("Color", Style.colours + [mine], style(\.accent), words: "accent tint", mine: true)
            if own { Setting("Your own color", words: "accent pipette") {
                Rainbow(value: s.own) { v in var n = modes.style; n.own = v; n.exact = -1; modes.style = n }.frame(width: 190)
                pill("Pick") { pick() }.help("Any color on the screen")
            } }
        }
    }
    private var shapeAndSize: SettingGroup {
        SettingGroup("Shape and size") {
            if !real { choice("Shape", ["Notch", "Island"], style(\.shape)) }
            slider("Corners", 0...100, \.corners, words: "round radius")
            // The panel has to be laid out anew for each step, so its size changes when the slider is let go.
            slider("Size", 75...150, \.size, live: false, words: "scale larger smaller")
            choice("Animations", ["Calm", "Normal", "Lively"], style(\.motion), words: "movement motion")
        }
    }
    private var textAndClock: SettingGroup {
        SettingGroup("Text and clock") {
            steps("Font", Letters.names, style(\.font), written: 0)
            choice("Hours", ["Like macOS", "12", "24"], style(\.hours), words: "clock time")
            choice("Seconds", ["Off", "Home page", "Always"], style(\.seconds), words: "clock")
            steps("Date when closed", Style.dates, style(\.dateAs))
            toggle("Closed notch in your color", style(\.clockColour), words: "clock battery weather text tint")
        }
    }
    private var savedLooks: SettingGroup {
        SettingGroup("Saved looks") {
            Setting("Save this look", "Notch, clock, wallpaper, widgets and dock", words: "looks theme preset keep") { pill("Save") { looks.keep() } }
            if !looks.own.isEmpty { Setting("Saved looks", words: "looks theme preset use remove rename " + looks.own.map(\.name).joined(separator: " ")) { SavedLooks(looks: looks, say: { model.say($0, bad: true) }) } }
            if looks.before != nil { Setting("The look before", "Click again to come back to this one", words: "undo back") { pill("Put it back") { looks.back { if let w = $0 { model.say(w, bad: true) } } } } }
        }
    }
    private var mine: Color { var n = modes.style; n.accent = Style.colours.count; return n.tint }
    /// macOS' own magnifying glass.
    private func pick() {
        let p = NSColorSampler()
        model.sampler = p
        p.show { c in
            model.sampler = nil
            guard let c = c?.usingColorSpace(.sRGB) else { return }
            func n(_ v: CGFloat) -> Int { Int((max(0, min(1, v)) * 255).rounded()) }
            var s = modes.style
            s.exact = n(c.redComponent) << 16 | n(c.greenComponent) << 8 | n(c.blueComponent); s.own = Double(c.hueComponent)
            withAnimation(.small) { modes.style = s }
        }
    }
    /// A color that opens macOS' window for colors.
    private func well(_ t: String, _ k: WritableKeyPath<Style, Int>) -> Setting {
        Setting(t, words: "gradient") {
            Button { Colours.shared.open(modes.style[keyPath: k]) { v in modes.style[keyPath: k] = v } } label: {
                Capsule().fill(Surface.rgb(modes.style[keyPath: k])).overlay(Capsule().strokeBorder(.white.opacity(0.35), lineWidth: 0.8)).frame(width: 52, height: 24)
            }.buttonStyle(Press()).accessibilityLabel(t)
        }
    }

    // MARK: Notch

    /// The closed notch, then the open one.
    private var notch: [SettingGroup] { [beside, signs, whileMusic, tabRow, whichPages, homeAndMore, weatherAndCalendar, tray, tools, buttonRow, buttonOptions, discordGroup] + (Edition.notch ? voiceCommands : []) }
    private var beside: SettingGroup {
        SettingGroup("Closed notch") {
            choice("It shows", ["Everything", "What goes on", "Nothing"], style(\.closed))
            if modes.style.closed == 0 {
                choice("When nothing goes on", ["Time", "Date and time", "All three"], style(\.idle))
                place("Left", \.left); place("Middle", \.middle); place("Right", \.right)
            }
            toggle("Weather when nothing goes on", style(\.closedWeather))
            toggle("Slim strip over maximized windows", style(\.strip))
        }
    }
    private var signs: SettingGroup {
        SettingGroup("Signs in the closed notch") {
            toggle("Bluetooth device while connected", style(\.gadgetSign), words: "headphones")
            toggle("Mic and camera in use", style(\.sensors), words: "orange dot microphone privacy")
            toggle("Line for timers and downloads", style(\.progress))
            toggle("Own bubble for a second thing", style(\.split))
        }
    }
    private var whileMusic: SettingGroup {
        SettingGroup("While music plays") {
            toggle("Title of what is playing", style(\.songTitle), words: "song")
            toggle("Line that follows the song", style(\.songLine), words: "music progress")
            toggle("Time while music plays", style(\.keepTime), words: "clock")
            toggle("Sound bars follow the real sound", style(\.realBars), words: "visualizer music") { on in
                if on { Permission.askForSound { ok in state.changed(); if !ok { modes.style.realBars = false; Permission.openSettings(); model.say("Allow it under Screen & System Audio Recording", bad: true) } } }
            }
        }
    }
    /// Made anew each time, because the AI parts can be switched on and off while the app runs.
    private static var places: [(Int, String)] { [(0, "Nothing"), (1, "Clock"), (2, "Date"), (3, "Battery"), (4, "Weather"), (8, "Date and time")] + (Edition.ai ? [(5, "Claude limit")] : []) + [(7, "Next meeting")] }
    private func place(_ t: String, _ k: WritableKeyPath<Style, Int>) -> Setting {
        let v = style(k)
        return steps(t, Self.places.map(\.1), Binding(get: { Self.places.firstIndex { $0.0 == v.wrappedValue } ?? 0 }, set: { i in withAnimation(.open) { modes.style.put(Self.places[i].0, k) } }), words: "clock date battery weather meeting")
    }

    private var tabRow: SettingGroup {
        SettingGroup("Tabs", bare: true) {
            Setting("The row of tabs", words: "order arrange sort pages six " + state.tabs.map(\.name).joined(separator: " ")) {
                Arrange(inside: state.chosen.map(Self.item), outside: state.tabs.filter { !state.chosen.contains($0) }.map(Self.item), most: NotchState.across, below: "Under More", change: setRow)
            }
        }
    }
    private var whichPages: SettingGroup {
        SettingGroup("Open pages") {
            steps("Opens on", ["Home", "Last page"] + Page.landings.map(\.name), style(\.opensOn), words: "first page start")
            toggle("Music page", style(\.musicPage), words: "song shuffle repeat")
            toggle("Controls page", style(\.controls), words: "buttons switches brightness volume")
            toggle("Lyrics while a song plays", "From lrclib.net", kept({ Prefs.lyrics }, { Prefs.lyrics = $0 }), words: "music text")
            toggle("Search for apps and files", style(\.search))
            toggle("Calendar", style(\.calendar))
            toggle("Weather page", style(\.weather))
            toggle("Timer, stopwatch and reminders", style(\.timer))
            if Edition.ai { toggle("Claude page", style(\.claude)) }
        }
    }
    private var homeAndMore: SettingGroup {
        SettingGroup("Home and timer") {
            toggle("Weather on the home page", style(\.homeWeather))
            spots("Timer presets", "homePresets", "morePresets", words: "home more")
            spots("Next to-do", "homeTodo", "moreTodo", words: "tasks list home more")
            gizmo("Set the timer with a ruler", "ruler")
            toggle("Focus: no pop-ups while it runs", style(\.focus), words: "timer disturb")
        }
    }
    /// Where something small is shown: on Home, under More, both or neither.
    private func spots(_ t: String, _ home: String, _ more: String, words: String) -> Setting {
        let g = Gizmos.shared
        return choice(t, ["Off", "Home", "More", "Both"], kept({ () -> Int in (g.isOn(home) ? 1 : 0) + (g.isOn(more) ? 2 : 0) }, { g.set(home, $0 & 1 != 0); g.set(more, $0 & 2 != 0) }), words: words)
    }
    private var weatherAndCalendar: SettingGroup {
        SettingGroup("Weather and calendar") {
            Setting("Weather for", words: "town city place location") { townRow }
            choice("Temperature", ["°C", "°F"], Binding(get: { weather.fahrenheit ? 1 : 0 }, set: { weather.fahrenheit = $0 == 1 }), words: "celsius fahrenheit weather")
            toggle("Calendars of this Mac", Binding(get: { Prefs.macCalendar }, set: { on in agenda.useMac(on) { wrong in model.touch(); if let wrong { model.say(wrong, bad: true) } } }), words: "events meetings")
            if agenda.link == .on || agenda.hasAddress {
                Setting("Google Calendar", "Connected", words: "events meetings sign out disconnect") { pill("Disconnect") { if agenda.link == .on { agenda.signOut() } else { agenda.removeAddress() }; model.say("Calendar disconnected") } }
            }
        }
    }
    private var tray: SettingGroup {
        SettingGroup("Tray") {
            toggle("Tray: files", style(\.shelf), words: "shelf")
            toggle("Tray: what I copied", style(\.copies), words: "clipboard")
            toggle("Tray: note", style(\.note))
            gizmo("Notes, clipboard and snippets on one page", "clips", words: "tray pin")
            toggle("Remember what I copy", kept({ Prefs.copies }, { Prefs.copies = $0 }), words: "clipboard")
            toggle("Clicking a copy pastes it", Typist.allowed ? nil : "Needs Accessibility", kept({ Prefs.pasteOnClick }, { Prefs.pasteOnClick = $0; if $0, !Typist.allowed { Permits.shared.ask(.accessibility) } }), words: "clipboard")
            toggle("Zip, shrink or convert what you drop", style(\.dropTools), words: "files")
        }
    }
    private var tools: SettingGroup {
        SettingGroup("Tools") {
            gizmo("Tools under More, with search", "grid", words: "grid hotkeys")
            gizmo("Calculator", "calc")
            gizmo("Voice notes", "voice", words: "microphone record")
            gizmo("Speed test", "speed", words: "internet network")
            gizmo("Photo slideshow", "photos", words: "pictures folder")
            gizmo("To-do", "todo", words: "tasks list")
            gizmo("Processor temperature on This Mac", "temperature")
            gizmo("Volume and brightness at the screen edge", "edgeBars", words: "bars hud")
        }
    }
    private static func item(_ p: Page) -> Arrange.Item { Arrange.Item(id: p.rawValue, symbol: p.symbol, name: p.name) }
    /// What's switched off at the moment keeps its place behind the others.
    private func setRow(_ l: [String]) { let all = state.tabs.map(\.rawValue); change(\.row, l + modes.style.row.filter { !all.contains($0) }) }
    @ViewBuilder private var townRow: some View {
        TextField("", text: $model.town, prompt: Text(weather.spot?.name ?? "Your town").foregroundColor(.white.opacity(weather.spot == nil ? 0.35 : 0.9))).textFieldStyle(.plain).multilineTextAlignment(.trailing).frame(maxWidth: 260).onSubmit(setTown)
        if weather.busy { ProgressView().controlSize(.small) }
        else if !model.town.isEmpty { pill("Set", go: setTown) }
        else if weather.spot != nil { pill("Remove") { weather.put(nil); model.say("Weather is off") } }
        else { pill("Find me") { weather.findMe(then: told) }.help("Asks ipwho.is where your internet address is") }
    }
    private func setTown() { weather.choose(model.town, then: told) }
    private func told(_ wrong: String?) { if let wrong { model.say(wrong, bad: true) } else { model.town = ""; model.say("Weather for \(weather.spot?.name ?? "")") } }

    private var buttonRow: SettingGroup {
        SettingGroup("Buttons under Controls", bare: true) {
            Setting("Buttons", words: "order arrange sort controls " + Knob.allCases.map { $0.face.1 }.joined(separator: " ")) {
                Arrange(inside: Knob.shown(state).map(Self.item), outside: Knob.spare(state).map(Self.item), below: "Not shown", change: setKnobs)
            }
        }
    }
    private var buttonOptions: SettingGroup {
        SettingGroup("Recording and color picker") {
            toggle("Recordings have the Mac's sound", kept({ Prefs.tapeSound }, { Prefs.tapeSound = $0 }), words: "record screen audio")
            choice("Picked colors are copied as", Tools.ways, kept({ Prefs.colorAs }, { Prefs.colorAs = $0 }), words: "pipette hex")
        }
    }
    private static func item(_ k: Knob) -> Arrange.Item { Arrange.Item(id: k.rawValue, symbol: k.face.0, name: k.face.1) }
    /// A button this Mac has nothing for at the moment, such as one for the microphone, isn't lost.
    private func setKnobs(_ l: [String]) { let all = (Knob.shown(state) + Knob.spare(state)).map(\.rawValue); change(\.knobs, l + modes.style.knobs.filter { !all.contains($0) }) }

    // MARK: Notifications

    private var pops: [SettingGroup] { [otherApps, addMail, mailList, fromMac, reminders, popSound] }
    private var otherApps: SettingGroup {
        SettingGroup("From other apps") {
            toggle("Notifications of other apps", Typist.allowed ? nil : "Needs Accessibility", allowed(\.alerts), words: "messages") { on in if on { reading() } else { modes.style.onlyHere = false } }
            toggle("Only in the notch", "No banner at the side", allowed(\.onlyHere), words: "notifications") { on in if on { modes.style.alerts = true; reading() } }
            toggle("Show what notifications say", style(\.alertText), words: "text private")
            toggle("Color of the app", "Lights up in it", style(\.appColour), words: "glow")
        }
    }
    private var addMail: SettingGroup {
        SettingGroup("Email", bare: true) {
            Setting("Add account", words: "email mail inbox gmail icloud yahoo outlook imap app password sign in") { MailAdd { model.say($0, bad: $1) } }
        }
    }
    private var mailList: SettingGroup {
        SettingGroup("") {
            for a in mail.rows {
                Setting(a.address, Self.says(a.state), words: "email mail account remove") { pill("Remove") { mail.remove(a.address); model.say("Account removed") } }
            }
            if mail.unreadable { Setting("Saved mail account", "It can't be read any more. Add it again", words: "email mail remove") { pill("Remove") { mail.forget() } } }
        }
    }
    private var fromMac: SettingGroup {
        SettingGroup("From your Mac") {
            toggle("Volume", style(\.volumePop))
            toggle("Bluetooth devices", style(\.gadgetPop))
            toggle("Charging and low battery", style(\.powerPop), words: "power")
            toggle("Finished downloads", style(\.downloadPop))
            toggle("Name of a new song", style(\.songPop), words: "music")
            toggle("Caps Lock", style(\.capsPop))
        }
    }
    private var reminders: SettingGroup {
        SettingGroup("Reminders") {
            toggle("Calendar, 30 minutes before", Self.calendarHint(connected: agenda.connected, page: modes.style.calendar), style(\.meetingPop), words: "events meetings")
            toggle("Rain on its way", style(\.rainPop), words: "weather")
            toggle("Sunrise and sunset", weather.spot == nil ? "Needs your town, under Notch" : "30 minutes before", sunPops, words: "sun dawn dusk")
        }
    }
    /// Where a calendar is connected, while there's none. Without its page only the Mac's own calendars are left.
    static func calendarHint(connected: Bool, page: Bool) -> String? {
        connected ? nil : page ? "Needs a calendar, on the notch\u{2019}s Calendar page" : "Needs Calendars of this Mac, under Notch"
    }
    /// One switch for the sun. Dawn and dusk, which older versions could add, go off with it.
    private var sunPops: Binding<Bool> {
        Binding(get: { let s = modes.style; return s.sunrisePop || s.sunsetPop || s.dawnPop || s.duskPop },
                set: { v in var s = modes.style; (s.sunrisePop, s.sunsetPop, s.dawnPop, s.duskPop) = (v, v, false, false); withAnimation(.small) { modes.style = s } })
    }
    private var popSound: SettingGroup {
        SettingGroup("Sound") {
            steps("Sound of notifications", Chime.order.map { Chime.tones[$0] }, kept({ Chime.order.firstIndex(of: Prefs.tone) ?? 0 }, { Prefs.tone = Chime.order[$0]; Chime.play(.good) }))
            if Prefs.tone != Chime.none {
                Setting("Volume of notifications", "This app's own sounds", words: "loud quiet") {
                    Dimmer(value: Double(Prefs.loud) / 100, live: false) { x in Prefs.loud = Int((x * 20).rounded()) * 5; model.touch(); Chime.play(.good) }
                    percent(Prefs.loud)
                }
            }
        }
    }
    private static func says(_ s: MailState) -> String {
        switch s {
        case .connecting: return "Connecting"
        case .on: return "New mail shows in the notch"
        case .trouble: return "Can't reach the server. It tries again"
        case .refused: return "The password was refused. Remove it and add it again"
        }
    }
    /// On only counts with the permission. Without it, the switch asks for it.
    private func allowed(_ k: WritableKeyPath<Style, Bool>) -> Binding<Bool> { let b = style(k); return Binding(get: { b.wrappedValue && Typist.allowed }, set: { b.wrappedValue = $0 }) }
    /// macOS lets an app read the banners of others only with this.
    private func reading() { if !Typist.allowed { Permits.shared.ask(.accessibility) } }

    // MARK: Widgets

    private var widgets: [SettingGroup] {
        [resetting,
         SettingGroup("On your desktop", bare: true) { Setting("On your desktop", words: "arrange move place size remove surface widgets") { DesktopMap() } },
         clockGroup,
         slot(.widgets, "Add a widget"),
         desktopIcons,
         SettingGroup("For all widgets", bare: true) { Setting("For all widgets", words: "lock surface glass remove all") { WidgetOptions() } }]
    }
    private var desktopIcons: SettingGroup {
        SettingGroup("Desktop") {
            toggle("Hide the desktop icons", "Finder restarts for it. Quitting FaceNotch brings them back.", kept({ DesktopIcons.hidden }, { DesktopIcons.set($0) }), words: "finder files clean")
        }
    }
    private var clockGroup: SettingGroup {
        SettingGroup("The clock") {
            // The lock keeps a clock that's on. One that's off can still be switched on.
            let stays = widgetsKept.locked && keeper.desk.on
            toggle("Clock on the desktop", stays ? "Unlock widgets to remove it" : nil, Binding(get: { keeper.desk.on }, set: { v in withAnimation(.open) { keeper.change { $0.on = v } } }), words: "day time date", off: stays)
            // Also while it's off: a click on a style puts it on the desktop.
            choice("Its style", Desk.kinds, Binding(get: { keeper.desk.on ? keeper.desk.kind : -1 }, set: { v in keeper.change { $0.on = true; $0.kind = v } }), words: "clock")
            if keeper.desk.on {
                Setting("Its color", words: "clock tint") {
                    Swatches(list: Desk.tints, value: desk(\.tint))
                    OwnColor(color: keeper.desk.tint >= Desk.tints.count ? Surface.rgb(keeper.desk.own) : nil) { Colours.shared.open(keeper.desk.own) { v in keeper.change { $0.own = v } }; keeper.change { $0.tint = Desk.tints.count } }
                }
                Setting("Its font", words: "clock letters typeface") { Steps(list: ["Its own"] + Letters.names, value: desk(\.font), written: 1) }
                Setting("Its place", words: "clock position move") {
                    VStack(spacing: 3) {
                        ForEach(0..<3, id: \.self) { row in
                            HStack(spacing: 3) {
                                ForEach(0..<3, id: \.self) { column in
                                    let n = row * 3 + column, on = keeper.desk.spot == n
                                    Button { keeper.change { $0.x = Double(Desk.spots[n].x); $0.y = Double(Desk.spots[n].y) } } label: {
                                        RoundedRectangle(cornerRadius: 3).fill(.white.opacity(on ? 0.9 : 0.14)).frame(width: 22, height: 13)
                                    }.buttonStyle(Press()).accessibilityLabel(["Top", "Middle", "Bottom"][row] + " " + ["left", "center", "right"][column]).accessibilityAddTraits(on ? .isSelected : [])
                                }
                            }
                        }
                    }.padding(.vertical, 6)
                    Chip("Drag it") { keeper.change { $0.on = true }; keeper.move(true) }
                }
                Setting("What it shows", words: "clock date weekday time lines") {
                    if keeper.desk.kind == 0 {
                        Chip("Weekday", on: keeper.desk.weekday) { keeper.change { $0.weekday.toggle() } }
                        Chip("Time", on: keeper.desk.time) { keeper.change { $0.time.toggle() } }
                    }
                    Chip("Date", on: keeper.desk.date) { keeper.change { $0.date.toggle() } }
                }
                Setting("Its size", words: "clock large small") {
                    Dimmer(value: Double(keeper.desk.size - 50) / 150) { v in keeper.change { $0.size = 50 + Int((v * 30).rounded()) * 5 } }
                    percent(keeper.desk.size)
                }
                choice("Weather with the clock", Desk.sides, desk(\.weather)); choice("Music with the clock", Desk.sides, desk(\.song), words: "song")
                if keeper.screens > 1 {
                    let n = keeper.screens
                    choice("Which screen shows the clock", Desk.places(n), Binding(get: { keeper.desk.screen == 0 ? n : keeper.desk.shown(n).lowerBound }, set: { v in keeper.change { $0.screen = v == n ? 0 : v + 1 } }), words: "monitor")
                }
            }
         }
    }
    /// At the top of the pages for widgets and wallpapers.
    private var resetting: SettingGroup {
        SettingGroup("") {
            Setting("Reset desktop", WidgetKeeper.shared.locked ? "Puts back your wallpaper, icons and Apple's Dock. Locked widgets and the clock stay." : "Removes widgets and the clock, puts back your wallpaper, icons and Apple's Dock", words: "remove all clear start over clock widgets wallpaper") {
                ResetDesktopButton { model.touch(); model.say(ResetDesktopButton.said) }
            }
        }
    }
    private func desk(_ k: WritableKeyPath<Desk, Int>) -> Binding<Int> { Binding(get: { keeper.desk[keyPath: k] }, set: { v in keeper.change { $0[keyPath: k] = v } }) }

    // MARK: Wallpaper

    /// One row of sections: what moves, the still ones by kind, all of them in one row, and one's own.
    static var paperTabs: [String] { Scenery.videoSections + Scenery.stillSections + ["All", "Yours"] }
    /// Whether what's in a section moves, so the preview above plays it.
    static func paperMoves(_ tab: Int) -> Bool { tab < Scenery.videoSections.count }

    private var wallpaper: [SettingGroup] {
        let moving = Moving.shared, tabs = Self.paperTabs
        var l: [SettingGroup] = [resetting, matching]
        for (i, k) in tabs.dropLast(2).enumerated() {
            let live = Self.paperMoves(i)
            let pictures = Scenery.of(k)
            l.append(SettingGroup("", bare: true, tab: i) { Setting(k, words: "wallpaper " + (live ? "animated moving video " : "still picture ") + pictures.map(\.name).joined(separator: " ")) { gallery(pictures, live: live) } })
        }
        l.append(SettingGroup("", bare: true, tab: tabs.count - 2) {
            Setting("Browse", words: "wallpaper carousel all pictures") { WallCarousel(state: state) }
        })
        l.append(SettingGroup("", tab: tabs.count - 1) {
            Setting("Your own picture", "Any picture on this Mac", words: "photo wallpaper") { pill("Choose") { paper.pick { model.say($0 ? "Your picture is on the desktop" : "Couldn't use that picture", bad: !$0) } } }
            if paper.on { Setting("Your old wallpaper", words: "back undo") { pill("Put it back") { model.say(paper.putBack() ? "Your old wallpaper is back" : "macOS' own wallpaper is back") } } }
        })
        l.append(SettingGroup("Your own video", bare: true, tab: tabs.count - 1) {
            if let v = SettingsWindow.extra[.wallpaper] { Setting("Moving wallpapers", words: (SettingsWindow.words[.wallpaper] ?? []).joined(separator: " ")) { v() } }
        })
        // Only a link: their terms are for one's own use, so nothing of theirs comes with the app.
        l.append(SettingGroup("") {
            Setting("Need wallpapers?", "Opens DesktopHut. Save one, then add it here as your own", words: "more download get new desktophut website") {
                pill("Open") { if let u = URL(string: "https://www.desktophut.com/") { NSWorkspace.shared.open(u) } }
            }
        })
        l.append(SettingGroup("") {
            toggle("Rest on battery and in full screen", moving.resting.flatMap { $0 == .away ? nil : $0.words } ?? "Behind a full screen it always rests", kept({ moving.saves }, { moving.saves = $0 }), words: "power pause moving animated")
        })
        return l
    }
    private var matching: SettingGroup {
        SettingGroup("") {
            toggle("Match the wallpaper", Binding(get: { WallMatch.shared.on }, set: { v in withAnimation(.open) { WallMatch.shared.set(v); model.touch() } }), words: "accent color colour font gradient notch")
        }
    }
    private func gallery(_ pictures: [Scenery], live: Bool) -> some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 5), spacing: 10) {
            ForEach(pictures, id: \.id) { w in
                WallTile(s: w, live: live, state: state, paper: paper, hover: { over in model.point(w, over != nil) }).frame(height: 66)
            }
        }
    }

    // MARK: Face unlock and AI

    private var face: [SettingGroup] {
        let u = model.faces(state), on = Prefs.face, missing = on ? Unlocker.missing : nil, n = Visitors.shared.new
        let words = !on ? "The notch works without it." : missing.map { $0 + "." } ?? (n == 0 ? "Just look at the camera when your Mac is locked." : n == 1 ? "Someone else tried to get in." : "Someone else tried to get in \(n) times.")
        return [SettingGroup("", bare: true) {
            Setting("Lock now and try it", words: "test status face id") {
                FaceHead(on: on, title: !on ? "Face unlock is off" : missing == nil ? "Face unlock is on" : "Almost there", words: words, button: !on ? nil : missing == nil ? "Lock now and try it" : "Finish the setup") { if missing == nil { Unlocker.lockNow() } else { u.next() } }
            }
        }, SettingGroup("") {
            toggle("Unlock with my face", kept({ Prefs.face }, { Prefs.face = $0 }), words: "face unlock on off")
            toggle("Stricter photo check", "Harder to fool with a picture, but slower in poor light", kept({ Prefs.careful }, { Prefs.careful = $0 }), words: "careful photo video fool")
            if Camera.all().count > 1 { Setting("Camera", "For face unlock and the mirror", words: "webcam iphone external choose other") { CameraChips() } }
        }, SettingGroup("Faces that open this Mac", bare: true) {
            Setting("Faces", words: "add remove rename person learn camera") { FaceList(s: u) }
        }, SettingGroup("") {
            if !u.faces.isEmpty { Setting("Test without locking", "Shows whether it knows you", words: "try camera") { pill("Test") { u.test(home: true) } } }
            Setting("Password of this Mac", Vault.shared.hasPassword ? "Saved, encrypted" : "Not saved yet", words: "change type") { pill(Vault.shared.hasPassword ? "Change" : "Add") { u.changePassword() } }
            Setting("Who tried to get in", n == 0 ? "Pictures of strangers, only on this Mac" : n == 1 ? "1 new" : "\(n) new", words: "visitors pictures strangers intruder") { pill("Show") { u.go(.visitors) } }
        }]
    }
    private var assistants: [SettingGroup] { [aiSwitch, asking, keySteps, codingSteps, coding] }
    private var aiSwitch: SettingGroup {
        SettingGroup("") {
            if Edition.chooses { toggle("Claude and Codex", agents.ai ? "Off disconnects both" : "Off", Binding(get: { agents.ai }, set: { agents.setAI($0) }), words: "ai", off: agents.busy) }
        }
    }
    private var coding: SettingGroup {
        SettingGroup("Claude Code and Codex") {
            if Edition.ai {
                toggle("Claude Code", agents.claude ? "Switch off before you delete the app" : "Changes its settings", Binding(get: { agents.claude }, set: { agents.connect($0) }), off: agents.busy)
                toggle("Answer its requests here", kept({ Prefs.claudeAnswers }, { Prefs.claudeAnswers = $0 }), words: "claude code allow deny")
                toggle("Claude Code's limits", Binding(get: { agents.showsLimits }, set: { agents.setLimits($0) }), off: agents.busy || !agents.claude)
                toggle("Codex", "Only reads its log", Binding(get: { agents.codex }, set: { agents.setCodex($0) }))
                toggle("Sound when one is done", kept({ Prefs.doneSound }, { Prefs.doneSound = $0 }), words: "claude codex")
                toggle("Glow around its bubble", style(\.glow), words: "light claude")
            }
        }
    }
    private var codingSteps: SettingGroup {
        SettingGroup("How to connect", bare: true) {
            if Edition.ai, !agents.claude {
                Setting("Steps for Claude Code", words: "connect claude code") { NumberedSteps(steps: ["Switch on Claude Code below. It changes its settings.", "Start a new Claude Code session.", "It shows up in the notch."], size: 12) }
            }
            if Edition.ai, !agents.codex {
                Setting("Steps for Codex", words: "connect codex chatgpt openai") { NumberedSteps(steps: ["Install Codex and use it once on this Mac.", "Switch on Codex below. No sign-in, it only reads its log.", "Start a Codex session. It shows up in the notch."], size: 12) }
            }
        }
    }
    private var asking: SettingGroup {
        SettingGroup("Ask Claude") {
            if Edition.ai {
                toggle("Ask Claude in the search box", kept({ Prefs.quickAsk }, { Prefs.quickAsk = $0 }))
                Setting("Claude API key", ask.hasKey ? "Saved, encrypted" : model.errand == .key ? "Copy it, that's all" : "Paid from your API account") {
                    if ask.hasKey { pill("Remove") { ask.removeKey(); model.say("API key removed") } } else {
                        pill("Paste") { if let k = pasted() {
                            // Something that isn't a key leaves nothing behind that seems to be waiting for one.
                            let was = state.errand; state.errand = .key; state.take(k); if state.errand != nil { state.errand = was }
                        } }
                        pill("Get key", strong: true) { state.fetch(.key) }
                    }
                }
                choice("It answers with", Answers.models.map(\.1), kept({ Prefs.model }, { Prefs.model = $0 }), words: "model opus sonnet haiku")
            }
        }
    }
    private var keySteps: SettingGroup {
        SettingGroup("How to add your key", bare: true) {
            if Edition.ai, !ask.hasKey {
                Setting("Steps for the Claude API key", words: "connect claude") { NumberedSteps(steps: ["Press Get key above. Claude's site opens.", "Create a key there and copy it.", "FaceNotch adds it by itself. Or press Paste."], size: 12) }
            }
        }
    }
    private var discordGroup: SettingGroup {
        SettingGroup("Discord") {
            toggle("Discord in the controls", kept({ Prefs.discord }, { Prefs.discord = $0; DiscordCall.shared.look() }))
            toggle("Discord call beside the notch", kept({ Prefs.callSign }, { Prefs.callSign = $0 }), words: "voice bubble")
            Setting("Connect Discord", "See who's talking, and leave a call from the notch") { pill("Open") { SettingsWindow.shared.show(.discord) } }
        }
    }
    private func pasted() -> String? {
        let t = NSPasteboard.general.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        if t.isEmpty { model.say("Copy it first", bad: true); return nil }
        return t
    }

    // MARK: About

    private var about: [SettingGroup] { [badgeGroup, helpGroup, versionGroup, suggestionGroup, moreGroup] }
    private var badgeGroup: SettingGroup {
        SettingGroup("", bare: true) {
            Setting("FaceNotch", words: "about app") {
                VStack(spacing: 0) {
                    Badge(size: 84)
                    Text("FaceNotch").font(.system(size: 22, weight: .semibold)).tracking(-0.4).padding(.top, 12)
                    Text(Edition.face ? "A notch and face unlock for your Mac" : "A notch for your Mac").font(.system(size: 13)).foregroundStyle(Color.dim).padding(.top, 4)
                }.padding(.vertical, 14)
            }
        }
    }
    private var helpGroup: SettingGroup {
        let fresh = Lesson.fresh(state.tabs, after: "3.4")
        return SettingGroup("Help") {
            Setting("Walkthrough", "Everything this can do", words: "help tour guide") { pill("Start") { SettingsWindow.shared.walk(Lesson.all(state.tabs)) } }
            if !state.news.isEmpty || !fresh.isEmpty { Setting("What's new", "In \(Updates.named)", words: "changes news new version") { pill("Show") { SettingsWindow.shared.walk(state.news.isEmpty ? fresh : state.news) } } }
            Setting("Website", words: "page download help") { pill("Open") { if let u = URL(string: "https://soccersanskar.github.io/face-unlock/") { NSWorkspace.shared.open(u) } } }
        }
    }
    private var versionGroup: SettingGroup {
        SettingGroup("") {
            Setting("Version", Updates.named, words: "update beta") { pill(updates.found.map { "Update to \($0.version)" } ?? "Look for updates") { SettingsWindow.shared.update() }.disabled(updates.part != nil) }
        }
    }
    private var suggestionGroup: SettingGroup {
        SettingGroup("Suggestions and bugs", bare: true) {
            Setting("Suggestions and bugs", words: "feedback help problem report idea contact form github") { FeedbackView { model.say($0, bad: $1) } }
        }
    }
    private var moreGroup: SettingGroup {
        SettingGroup("More") {
            Setting("Open-source licenses", words: "credits license") { pill("Show") { if let u = Bundle.main.url(forResource: "Credits", withExtension: "txt") { NSWorkspace.shared.open(u) } } }
            Setting("Log", "What the app did, for a report", words: "copy bug") { pill("Copy") { let b = NSPasteboard.general; b.clearContents(); b.setString(Log.text, forType: .string); model.say("Log copied") } }
            if Edition.face || AskState.kept { Setting(Edition.face ? "My data" : "My API key", Edition.face ? "Your face, the password and pictures" : nil, words: "delete remove privacy") {
                pill(model.sure ? "Really delete?" : "Delete") { if model.sure { model.sure = false; model.faces(state).deleteAll { model.say("Deleted") } } else { model.ask() } }
            } }
            Setting("Quit FaceNotch", words: "close exit stop") { pill("Quit") { NSApp.terminate(nil) } }
            Setting("Uninstall FaceNotch", "Takes it off this Mac", words: "remove delete app") { pill("Uninstall") { withAnimation(.open) { model.leaving = true } } }
        }
    }

    // MARK: The rows

    private func change<T>(_ k: WritableKeyPath<Style, T>, _ v: T) { withAnimation(.small) { modes.style[keyPath: k] = v } }
    private func style<T>(_ k: WritableKeyPath<Style, T>) -> Binding<T> { Binding(get: { modes.style[keyPath: k] }, set: { change(k, $0) }) }
    /// Not everything that's kept tells when it changes.
    private func kept<T>(_ get: @escaping () -> T, _ set: @escaping (T) -> Void) -> Binding<T> { Binding(get: get, set: { v in set(v); model.touch(); state.changed() }) }

    private func gizmo(_ t: String, _ k: String, words: String = "") -> Setting { toggle(t, kept({ Gizmos.shared.isOn(k) }, { Gizmos.shared.set(k, $0) }), words: "tools " + words) }
    private func toggle(_ t: String, _ v: Binding<Bool>, words: String = "", off: Bool = false, _ change: @escaping (Bool) -> Void = { _ in }) -> Setting { toggle(t, nil, v, words: words, off: off, change) }
    private func toggle(_ t: String, _ more: String?, _ v: Binding<Bool>, words: String = "", off: Bool = false, _ change: @escaping (Bool) -> Void = { _ in }) -> Setting {
        Setting(t, more, words: words) { Toggle("", isOn: Binding(get: { v.wrappedValue }, set: { v.wrappedValue = $0; change($0) })).labelsHidden().toggleStyle(GreenSwitch()).accessibilityLabel(t).disabled(off).opacity(off ? 0.45 : 1) }
    }
    func choice(_ t: String, _ list: [String], _ v: Binding<Int>, words: String = "") -> Setting { Setting(t, words: words + " " + list.joined(separator: " ")) { Segments(list: list, value: v) } }
    private func steps(_ t: String, _ list: [String], _ v: Binding<Int>, written: Int? = nil, words: String = "") -> Setting { Setting(t, words: words + (written == nil ? "" : " letters typeface")) { Steps(list: list, value: v, written: written) } }
    private func swatches(_ t: String, _ list: [Color], _ v: Binding<Int>, words: String = "", mine: Bool = false) -> Setting { Setting(t, words: words + " color") { Swatches(list: list, value: v, mine: mine) } }
    private func slider(_ t: String, _ r: ClosedRange<Int>, _ k: WritableKeyPath<Style, Int>, more: String? = nil, live: Bool = true, words: String = "") -> Setting {
        let now = modes.style[keyPath: k]
        return Setting(t, more, words: words) {
            Dimmer(value: Double(now - r.lowerBound) / Double(r.count - 1), live: live) { x in
                let n = r.lowerBound + Int((x * Double(r.count - 1)).rounded())
                if n != modes.style[keyPath: k] { if live { modes.style[keyPath: k] = n } else { withAnimation(.open) { modes.style[keyPath: k] = n } } }
            }
            percent(now)
        }
    }
    private func percent(_ n: Int) -> some View { Text("\(n)%").monospacedDigit().foregroundStyle(Color.dim).contentTransition(.numericText()).frame(width: 46, alignment: .trailing) }
    func pill(_ t: String, strong: Bool = false, go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 13, weight: .semibold)).fixedSize().foregroundStyle(strong ? .black : .white).padding(.horizontal, 15).frame(height: 30).background(Capsule().fill(strong ? Color.white : .white.opacity(0.12))) }.buttonStyle(Press())
    }
}

/// A few choices side by side. What's chosen has a light behind it, which slides to the next one.
struct Segments: View {
    var list: [String]
    var pad: CGFloat = 14
    @Binding var value: Int
    var body: some View {
        HStack(spacing: 0) {
            ForEach(list.indices, id: \.self) { i in
                let on = value == i
                Button { withAnimation(.small) { value = i } } label: {
                    Text(list[i]).font(.system(size: 12.5, weight: .semibold)).fixedSize().foregroundStyle(on ? .white : .white.opacity(0.69)).padding(.horizontal, pad).frame(height: 26)
                        .contentShape(Capsule()).animation(Move.pill, value: on)
                }.buttonStyle(Press()).accessibilityAddTraits(on ? .isSelected : []).spot(i)
            }
        }.padding(3).pill(value, light: 0.24, shadow: true).background(Capsule().fill(.white.opacity(0.08)))
    }
}

/// The walkthrough of the edition without a notch, in its window.
struct Tour: View {
    @ObservedObject var s: Setup
    @State var at = 0
    var body: some View {
        let l = s.lessons, p = l[min(at, l.count - 1)], last = at >= l.count - 1
        VStack(alignment: .leading, spacing: 0) {
            Spacer()
            VStack(alignment: .leading, spacing: 8) {
                Image(systemName: p.symbol).font(.system(size: 26, weight: .medium)).frame(height: 38, alignment: .leading).id(at).transition(.blurReplace)
                Text(p.title).font(.system(size: 30, weight: .semibold)).tracking(-0.6).lineLimit(1).minimumScaleFactor(0.8).id(p.title).transition(.blurReplace)
                Text(p.words).font(.system(size: 15)).foregroundStyle(.white.opacity(0.8)).lineSpacing(4).frame(maxWidth: .infinity, minHeight: 66, alignment: .topLeading).id(p.words).transition(.blurReplace)
            }.floor().arrives(0)
            Button(last ? "Done" : "Next") { if last { end() } else { withAnimation(.open) { at += 1 } } }.buttonStyle(Big()).keyboardShortcut(.defaultAction).padding(.top, 14).arrives(1)
            ZStack {
                Dots(count: l.count, at: at)
                HStack { Button("Skip") { end() }.buttonStyle(Quiet()).opacity(last ? 0 : 1).disabled(last); Spacer() }
            }.padding(.top, 10).arrives(2)
        }.padding(.horizontal, 36).padding(.bottom, 30)
    }
    private func end() { Prefs.toured = true; s.go(.main) }
}
