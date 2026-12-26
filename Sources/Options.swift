import ServiceManagement
import SwiftUI

/// The settings by subject, in the order they have at the left of their window.
enum Part: String, CaseIterable, Identifiable {
    case general = "General", look = "Look", fonts = "Clock and fonts", closed = "Closed notch", pages = "Pages", controls = "Controls", pops = "Notifications"
    case dock = "Dock", widgets = "Widgets", wallpaper = "Wallpaper", face = "Face unlock", ai = "AI and apps", about = "About", ideas = "Suggestions and bugs"
    var id: String { rawValue }
    /// The dock and the widgets have a page as soon as there's something for it.
    static var shown: [Part] { allCases.filter { $0 != .ideas && ($0 != .dock && $0 != .widgets || SettingsWindow.extra[$0] != nil) && ($0 != .face || Edition.face) } }
    var name: String { self == .ai && !Edition.ai && !Edition.chooses ? "Apps" : rawValue }
    var symbol: String {
        switch self {
        case .general: return "square.grid.2x2"
        case .look: return "paintpalette"
        case .fonts: return "textformat"
        case .closed: return "rectangle.topthird.inset.filled"
        case .pages: return "macwindow"
        case .controls: return "slider.horizontal.3"
        case .pops: return "bell"
        case .dock: return "dock.rectangle"
        case .widgets: return "puzzlepiece.extension"
        case .wallpaper: return "photo"
        case .face: return "lock"
        case .ai: return "sparkles"
        case .about: return "info.circle"
        case .ideas: return "bubble.left"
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
        case .fonts: l = fonts
        case .closed: l = closed
        case .pages: l = pages
        case .controls: l = controls
        case .pops: l = pops
        case .dock: l = [slot(p, p.name)]
        case .widgets: l = widgets
        case .ideas: l = [SettingGroup("", bare: true) { Setting(p.name, words: "feedback help problem report idea contact form github") { FeedbackView { model.say($0, bad: $1) } } }]
        case .wallpaper: l = wallpaper
        case .face: l = face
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

    private var general: [SettingGroup] {
        [SettingGroup("Opening") {
            choice("Open it by", ["Pointing", "Clicking"], kept({ Prefs.byClick ? 1 : 0 }, { Prefs.byClick = $0 == 1 }), words: "hover click mouse")
            choice("Place", ["Middle", "Left", "Right"], style(\.spot), words: "position side")
            Setting("Screen", NSScreen.screens.count < 2 ? "Only one is connected" : nil, words: "display monitor") { Segments(list: ["Main", "Second", "All", "Follow pointer"], value: kept({ Prefs.screen }, { Prefs.screen = $0 })) }
            toggle("Hide in full screen", kept({ Prefs.hideFull }, { Prefs.hideFull = $0 }), words: "games films")
            toggle("Tap on the trackpad when it opens", kept({ Prefs.haptics }, { Prefs.haptics = $0 }), words: "haptic")
        }, SettingGroup("The app") {
            toggle("Open when I sign in", Binding(get: { SMAppService.mainApp.status == .enabled }, set: { signIn($0) }), words: "start login startup")
            toggle("Icon in the menu bar", kept({ Prefs.menuIcon }, { Prefs.menuIcon = $0 }))
            toggle("Look for new versions", "You have \(Updates.named)", kept({ Prefs.updates }, { Prefs.updates = $0 }), words: "update")
        }, slot(.general, "Permissions"), SettingGroup("Shortcuts") {
            keys("N opens, H hides, K searches", "openKeys")
            keys("V opens what I copied", "copyKeys")
            keys("1 to 9 open a page", "pageKeys")
            keys("M mutes the microphone", "micKeys")
            keys("T copies text off the screen", "wordKeys")
            keys("R records the screen", "tapeKeys")
            keys("C picks a color", "colorKeys")
            if Edition.ai { keys("A asks Claude", "askKeys") }
        }, SettingGroup("Getting around") {
            Setting("Walkthrough", "Everything this can do", words: "help tour guide") { pill("Start") { SettingsWindow.shared.walk(Lesson.all(state.tabs)) } }
            if !state.news.isEmpty { Setting("What's new", "In \(Updates.named)", words: "changes") { pill("Show") { SettingsWindow.shared.walk(state.news) } } }
        }]
    }
    private func signIn(_ on: Bool) {
        do { if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } } catch { SMAppService.openSystemSettingsLoginItems(); model.say("Allow FaceNotch under Login Items", bad: true) }
        model.touch()
    }
    private func keys(_ t: String, _ name: String) -> Setting { toggle("⌃⌥ " + t, kept({ UserDefaults.standard.bool(forKey: name) }, { UserDefaults.standard.set($0, forKey: name) }), words: "keys keyboard control option") }

    // MARK: Look

    private var real: Bool { state.place.real }
    private var look: [SettingGroup] {
        let s = modes.style, own = s.accent >= Style.colours.count
        return [SettingGroup("Surface", bare: true) {
            Setting("Surface", words: "black graphite frosted liquid glass gradient music background material") { Surfaces(style: s, image: behind.image, song: state.playing ? state.music.tints : nil) { v in change(\.surface, v) } }
        }, SettingGroup("Gradient", bare: true) {
            if s.surface == .gradient { Setting("Gradient", words: "wallpaper match " + Surface.gradients.map(\.name).joined(separator: " ")) { Gradients(style: s) { v in change(\.gradient, v) } } }
        }, SettingGroup("") {
            if s.surface == .gradient, s.gradient >= Surface.gradients.count, s.gradient != Surface.paper { well("First color", \.gradientOne); well("Second color", \.gradientTwo) }
            if !real { choice("Shape", ["Notch", "Island"], style(\.shape)) }
            if s.surface.isGlass { slider("Tint of the glass", 0...100, \.shade, more: "Darker is easier to read", words: "dark transparent") }
            if s.surface == .black {
                swatches("Background", Style.backs, style(\.ground))
                slider("See-through", 0...60, \.through, words: "transparent opacity")
            }
            slider("Corners", 0...100, \.corners, words: "round radius")
            swatches("Color", Style.colours + [mine], style(\.accent), words: "accent tint")
            if own { Setting("Your own color", words: "accent pipette") {
                Rainbow(value: s.own) { v in var n = modes.style; n.own = v; n.exact = -1; modes.style = n }.frame(width: 190)
                pill("Pick") { pick() }.help("Any color on the screen")
            } }
            // The panel has to be laid out anew for each step, so its size changes when the slider is let go.
            slider("Size", 75...150, \.size, live: false, words: "scale larger smaller")
            choice("Animations", ["Calm", "Normal", "Lively"], style(\.motion), words: "movement motion")
        }, SettingGroup("Looks", bare: true) {
            Setting("Looks", words: "theme preset save " + Looks.ready.map(\.name).joined(separator: " ")) { LookPictures(looks: looks, style: s, behind: behind.image, say: { model.say($0, bad: true) }) }
        }, SettingGroup("") {
            if looks.before != nil { Setting("The look before", "Click again to come back to this one", words: "undo back") { pill("Put it back") { looks.back { if let w = $0 { model.say(w, bad: true) } } } } }
            Setting("The look as it was at first", "Colors, fonts, size and shape", words: "reset default") { pill("Start over") { withAnimation(.open) { modes.style = modes.style.plainLook } } }
        }]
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

    // MARK: Clock and fonts

    private var fonts: [SettingGroup] {
        [SettingGroup("Fonts") {
            steps("Font", Letters.names, style(\.font), written: 0)
            steps("Font of the clock", ["Same"] + Letters.names, style(\.clockFont), written: 1)
            steps("Font of the date", ["Same"] + Letters.names, style(\.dateFont), written: 1)
        }, SettingGroup("Clock and date") {
            choice("Clock", ["Thin", "Normal", "Bold"], style(\.bold), words: "weight")
            choice("Hours", ["Like macOS", "12", "24"], style(\.hours), words: "time")
            choice("Seconds", ["Off", "Home page", "Always"], style(\.seconds))
            toggle("Closed notch in your color", style(\.clockColour), words: "battery weather text tint")
            steps("Date when closed", Style.dates, style(\.dateAs))
        }]
    }

    // MARK: Closed

    private var closed: [SettingGroup] {
        [SettingGroup("") {
            choice("It shows", ["Everything", "What goes on", "Nothing"], style(\.closed))
            if modes.style.closed == 0 {
                choice("When nothing goes on", ["Time", "Date and time", "All three"], style(\.idle))
                place("Left", \.left); place("Middle", \.middle); place("Right", \.right)
            }
            toggle("Weather when nothing goes on", style(\.closedWeather))
            toggle("Bluetooth device while connected", style(\.gadgetSign), words: "headphones")
            toggle("Mic and camera in use", style(\.sensors), words: "orange dot microphone privacy")
            toggle("Line for timers and downloads", style(\.progress))
            toggle("Own bubble for a second thing", style(\.split))
            toggle("Slim strip over maximized windows", style(\.strip))
        }, SettingGroup("While music plays") {
            toggle("Title of what is playing", style(\.songTitle), words: "song")
            toggle("Line that follows the song", style(\.songLine), words: "music progress")
            toggle("Time while music plays", style(\.keepTime), words: "clock")
            toggle("Sound bars follow the real sound", style(\.realBars), words: "visualizer music") { on in
                if on { Permission.askForSound { ok in state.changed(); if !ok { modes.style.realBars = false; Permission.openSettings(); model.say("Allow it under Screen & System Audio Recording", bad: true) } } }
            }
        }]
    }
    private static let places: [(Int, String)] = [(0, "Nothing"), (1, "Clock"), (2, "Date"), (3, "Battery"), (4, "Weather"), (8, "Date and time")] + (Edition.ai ? [(5, "Claude limit")] : []) + [(7, "Next meeting")]
    private func place(_ t: String, _ k: WritableKeyPath<Style, Int>) -> Setting {
        let v = style(k)
        return steps(t, Self.places.map(\.1), Binding(get: { Self.places.firstIndex { $0.0 == v.wrappedValue } ?? 0 }, set: { i in withAnimation(.open) { modes.style.put(Self.places[i].0, k) } }), words: "clock date battery weather meeting")
    }

    // MARK: Pages

    private var pages: [SettingGroup] {
        [SettingGroup("The row of tabs", bare: true) {
            Setting("The row of tabs", words: "order arrange sort pages six " + state.tabs.map(\.name).joined(separator: " ")) {
                Arrange(inside: state.chosen.map(Self.item), outside: state.tabs.filter { !state.chosen.contains($0) }.map(Self.item), most: NotchState.across, below: "Under More", change: setRow)
            }
        }, SettingGroup("") {
            steps("Opens on", ["Home", "Last page"] + Page.landings.map(\.name), style(\.opensOn), words: "first page start")
            toggle("Music page", style(\.musicPage), words: "song shuffle repeat")
            toggle("Search for apps and files", style(\.search))
            toggle("Calendar", style(\.calendar))
            toggle("Weather page", style(\.weather))
            toggle("Timer, stopwatch and reminders", style(\.timer))
            if Edition.ai { toggle("Claude page", style(\.claude)) }
            toggle("Tray: files", style(\.shelf), words: "shelf")
            toggle("Tray: what I copied", style(\.copies), words: "clipboard")
            toggle("Tray: note", style(\.note))
        }, SettingGroup("Home and music") {
            toggle("Weather on the home page", style(\.homeWeather))
            toggle("Lyrics while a song plays", "From lrclib.net", kept({ Prefs.lyrics }, { Prefs.lyrics = $0 }), words: "music text")
        }, SettingGroup("Weather and calendar") {
            Setting("Weather for", words: "town city place location") { townRow }
            choice("Temperature", ["°C", "°F"], Binding(get: { weather.fahrenheit ? 1 : 0 }, set: { weather.fahrenheit = $0 == 1 }), words: "celsius fahrenheit weather")
            toggle("Calendars of this Mac", Binding(get: { Prefs.macCalendar }, set: { on in agenda.useMac(on) { wrong in model.touch(); if let wrong { model.say(wrong, bad: true) } } }), words: "events meetings")
            if agenda.link == .on || agenda.hasAddress {
                Setting("Google Calendar", "Connected", words: "events meetings sign out disconnect") { pill("Disconnect") { if agenda.link == .on { agenda.signOut() } else { agenda.removeAddress() }; model.say("Calendar disconnected") } }
            }
        }, SettingGroup("Tray and timer") {
            toggle("Remember what I copy", kept({ Prefs.copies }, { Prefs.copies = $0 }), words: "clipboard")
            toggle("Clicking a copy pastes it", Typist.allowed ? nil : "Needs Accessibility", kept({ Prefs.pasteOnClick }, { Prefs.pasteOnClick = $0; if $0, !Typist.allowed { Permits.shared.ask(.accessibility) } }), words: "clipboard")
            toggle("Zip, shrink or convert what you drop", style(\.dropTools), words: "files")
            toggle("Focus: no pop-ups while it runs", style(\.focus), words: "timer disturb")
        }]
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

    // MARK: Controls

    private var controls: [SettingGroup] {
        [SettingGroup("Buttons", bare: true) {
            Setting("Buttons", words: "order arrange sort " + Knob.allCases.map { $0.face.1 }.joined(separator: " ")) {
                Arrange(inside: Knob.shown(state).map(Self.item), outside: Knob.spare(state).map(Self.item), below: "Not shown", change: setKnobs)
            }
        }, SettingGroup("Tools") {
            toggle("Recordings have the Mac's sound", kept({ Prefs.tapeSound }, { Prefs.tapeSound = $0 }), words: "record screen audio")
            choice("Picked colors are copied as", Tools.ways, kept({ Prefs.colorAs }, { Prefs.colorAs = $0 }), words: "pipette hex")
        }]
    }
    private static func item(_ k: Knob) -> Arrange.Item { Arrange.Item(id: k.rawValue, symbol: k.face.0, name: k.face.1) }
    /// A button this Mac has nothing for at the moment, such as one for the microphone, isn't lost.
    private func setKnobs(_ l: [String]) { let all = (Knob.shown(state) + Knob.spare(state)).map(\.rawValue); change(\.knobs, l + modes.style.knobs.filter { !all.contains($0) }) }

    // MARK: Notifications

    private var pops: [SettingGroup] {
        let town = weather.spot == nil ? "Needs your town, under Pages" : nil
        return [SettingGroup("Sound") {
            steps("Sound of notifications", Chime.order.map { Chime.tones[$0] }, kept({ Chime.order.firstIndex(of: Prefs.tone) ?? 0 }, { Prefs.tone = Chime.order[$0]; Chime.play(.good) }))
            if Prefs.tone != Chime.none {
                Setting("Volume of notifications", "This app's own sounds", words: "loud quiet") {
                    Dimmer(value: Double(Prefs.loud) / 100, live: false) { x in Prefs.loud = Int((x * 20).rounded()) * 5; model.touch(); Chime.play(.good) }
                    percent(Prefs.loud)
                }
            }
        }, SettingGroup("From other apps") {
            toggle("Notifications of other apps", Typist.allowed ? nil : "Needs Accessibility", allowed(\.alerts), words: "messages") { on in if on { reading() } else { modes.style.onlyHere = false } }
            toggle("Only in the notch", "No banner at the side", allowed(\.onlyHere), words: "notifications") { on in if on { modes.style.alerts = true; reading() } }
            if Edition.ai { toggle("Only those from Claude", style(\.onlyClaude)) }
            toggle("Show what notifications say", style(\.alertText), words: "text private")
            toggle("Color of the app", "Lights up in it", style(\.appColour), words: "glow")
        }, SettingGroup("The Mac") {
            toggle("Volume", style(\.volumePop))
            toggle("Bluetooth devices", style(\.gadgetPop))
            toggle("Charging and low battery", style(\.powerPop), words: "power")
            toggle("Finished downloads", style(\.downloadPop))
            toggle("Name of a new song", style(\.songPop), words: "music")
            toggle("Caps Lock", style(\.capsPop))
        }, SettingGroup("The day") {
            toggle("Calendar, 30 minutes before", style(\.meetingPop), words: "events meetings")
            toggle("Rain on its way", style(\.rainPop), words: "weather")
            toggle("Sunrise, 30 minutes before", town, style(\.sunrisePop)); toggle("Sunset, 30 minutes before", town, style(\.sunsetPop))
            toggle("Dawn, 30 minutes before", town, style(\.dawnPop)); toggle("Dusk, 30 minutes before", town, style(\.duskPop))
        }]
    }
    /// On only counts with the permission. Without it, the switch asks for it.
    private func allowed(_ k: WritableKeyPath<Style, Bool>) -> Binding<Bool> { let b = style(k); return Binding(get: { b.wrappedValue && Typist.allowed }, set: { b.wrappedValue = $0 }) }
    /// macOS lets an app read the banners of others only with this.
    private func reading() { if !Typist.allowed { Permits.shared.ask(.accessibility) } }

    // MARK: Widgets

    private var widgets: [SettingGroup] {
        [SettingGroup("On your desktop", bare: true) { Setting("On your desktop", words: "arrange move place size remove surface widgets") { DesktopMap() } },
         slot(.widgets, "Add a widget"),
         SettingGroup("The clock") {
            toggle("Clock on the desktop", Binding(get: { keeper.desk.on }, set: { v in keeper.change { $0.on = v } }), words: "day time date")
            choice("Its style", Desk.kinds, desk(\.kind), words: "clock")
            Setting("Its color", words: "clock tint") {
                Swatches(list: Desk.tints, value: desk(\.tint))
                Chip("Any color", on: keeper.desk.tint >= Desk.tints.count) { Colours.shared.open(keeper.desk.own) { v in keeper.change { $0.own = v } }; keeper.change { $0.tint = Desk.tints.count } }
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
         }, SettingGroup("For all widgets", bare: true) { Setting("For all widgets", words: "lock surface glass remove all") { WidgetOptions() } }]
    }
    private func desk(_ k: WritableKeyPath<Desk, Int>) -> Binding<Int> { Binding(get: { keeper.desk[keyPath: k] }, set: { v in keeper.change { $0[keyPath: k] = v } }) }

    // MARK: Wallpaper

    private var wallpaper: [SettingGroup] {
        var l = [SettingGroup("") {
            Setting("Your own picture", "Any picture on this Mac", words: "photo wallpaper") { pill("Choose") { paper.pick { model.say($0 ? "Your picture is on the desktop" : "Couldn't use that picture", bad: !$0) } } }
            if paper.on { Setting("Your old wallpaper", "The one from before ours", words: "back undo") { pill("Put it back") { model.say(paper.putBack() ? "Your old wallpaper is back" : "macOS' own wallpaper is back") } } }
            toggle("Notch in the colors of the wallpaper", "A gradient that changes with the picture", Binding(get: { modes.style.fromPaper }, set: { v in withAnimation(.open) { modes.style.takePaper(v) } }), words: "gradient match")
            toggle("Match the wallpaper", "Accent color, letters and corners follow the picture", Binding(get: { WallMatch.shared.on }, set: { v in withAnimation(.open) { WallMatch.shared.set(v); model.touch() } }), words: "accent color colour font")
        }, SettingGroup("Browse", bare: true) {
            Setting("Browse", words: "wallpaper carousel all pictures") { WallCarousel(state: state) }
        }, SettingGroup("Animated", bare: true) {
            // Your own videos, then ours.
            if let v = SettingsWindow.extra[.wallpaper] { Setting("Moving wallpapers", words: (SettingsWindow.words[.wallpaper] ?? []).joined(separator: " ")) { v() } }
            Setting("Animated", words: "wallpaper moving live " + MovingScene.all.map(\.name).joined(separator: " ")) { gallery(MovingScene.all.compactMap(\.picture), live: true) }
        }]
        // The still ones, in the sections of the list and in its order.
        for k in Scenery.stillSections {
            let pictures = Scenery.stills(k)
            l.append(SettingGroup(k, bare: true) { Setting(k, words: "wallpaper still picture " + pictures.map(\.name).joined(separator: " ")) { gallery(pictures, live: false) } })
        }
        return l
    }
    private func gallery(_ pictures: [Scenery], live: Bool) -> some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 3), spacing: 10) {
            ForEach(pictures, id: \.id) { w in WallTile(s: w, live: live, state: state, paper: paper).frame(height: 100) }
        }
    }

    // MARK: Face unlock, AI and apps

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
    private var assistants: [SettingGroup] {
        [SettingGroup("") {
            if Edition.chooses { toggle("Claude and Codex", agents.ai ? "Off disconnects both" : "Off", Binding(get: { agents.ai }, set: { agents.setAI($0) }), words: "ai", off: agents.busy) }
        }, SettingGroup("Ask Claude") {
            if Edition.ai {
                toggle("Ask Claude in the search box", kept({ Prefs.quickAsk }, { Prefs.quickAsk = $0 }))
                Setting("Claude API key", ask.hasKey ? "Saved, encrypted" : model.errand == .key ? "Copy it, that's all" : "Paid from your API account") {
                    if ask.hasKey { pill("Remove") { ask.removeKey(); model.say("API key removed") } } else {
                        pill("Paste") { if let k = pasted() { state.errand = .key; state.take(k) } }
                        pill("Get key", strong: true) { state.fetch(.key) }
                    }
                }
                choice("It answers with", Answers.models.map(\.1), kept({ Prefs.model }, { Prefs.model = $0 }), words: "model opus sonnet haiku")
            }
        }, SettingGroup("Claude Code and Codex") {
            if Edition.ai {
                toggle("Claude Code", agents.claude ? "Switch off before you delete the app" : "Changes its settings", Binding(get: { agents.claude }, set: { agents.connect($0) }), off: agents.busy)
                toggle("Answer its requests here", kept({ Prefs.claudeAnswers }, { Prefs.claudeAnswers = $0 }), words: "claude code allow deny")
                toggle("Claude Code's limits", Binding(get: { agents.showsLimits }, set: { agents.setLimits($0) }), off: agents.busy || !agents.claude)
                toggle("Codex", "Only reads its log", Binding(get: { agents.codex }, set: { agents.setCodex($0) }))
                toggle("Sound when one is done", kept({ Prefs.doneSound }, { Prefs.doneSound = $0 }), words: "claude codex")
                toggle("Glow around its bubble", style(\.glow), words: "light claude")
                swatches("Color while it works", Style.colours, style(\.glowBusy), words: "claude")
                swatches("Color when it is done", Style.colours, style(\.glowDone), words: "claude")
                swatches("Color when it needs you", Style.colours, style(\.glowAsk), words: "claude")
                swatches("Color when it fails", Style.colours, style(\.glowFail), words: "claude")
            }
        }, SettingGroup("Discord") {
            toggle("Discord in the controls", kept({ Prefs.discord }, { Prefs.discord = $0; DiscordCall.shared.look() }))
            toggle("Discord call beside the notch", kept({ Prefs.callSign }, { Prefs.callSign = $0 }), words: "voice bubble")
            Setting("Connect Discord", "See who's talking, and leave a call from the notch") { pill("Open") { SettingsWindow.shared.show(.discord) } }
        }]
    }
    private func pasted() -> String? {
        let t = NSPasteboard.general.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        if t.isEmpty { model.say("Copy it first", bad: true); return nil }
        return t
    }

    // MARK: About

    private var about: [SettingGroup] {
        [SettingGroup("", bare: true) {
            Setting("FaceNotch", words: "about app") {
                VStack(spacing: 0) {
                    Badge(size: 84)
                    Text("FaceNotch").font(.system(size: 22, weight: .semibold)).tracking(-0.4).padding(.top, 12)
                    Text(Edition.face ? "A notch and face unlock for your Mac" : "A notch for your Mac").font(.system(size: 13)).foregroundStyle(Color.dim).padding(.top, 4)
                }.padding(.vertical, 14)
            }
        }, SettingGroup("") {
            Setting("Version", Updates.named, words: "update beta") { pill(updates.found.map { "Update to \($0.version)" } ?? "Look for updates") { SettingsWindow.shared.update() }.disabled(updates.part != nil) }
            if !Lesson.fresh(state.tabs, after: "3.4").isEmpty { Setting("New in this version", words: "changes news") { pill("Show") { SettingsWindow.shared.walk(state.news.isEmpty ? Lesson.fresh(state.tabs, after: "3.4") : state.news) } } }
        }, SettingGroup("More") {
            Setting("Website", words: "page download help") { pill("Open") { if let u = URL(string: "https://soccersanskar.github.io/face-unlock/") { NSWorkspace.shared.open(u) } } }
            Setting("Open-source licenses", words: "credits license") { pill("Show") { if let u = Bundle.main.url(forResource: "Credits", withExtension: "txt") { NSWorkspace.shared.open(u) } } }
            Setting("Log", "What the app did, for a report", words: "copy bug") { pill("Copy") { let b = NSPasteboard.general; b.clearContents(); b.setString(Log.text, forType: .string); model.say("Log copied") } }
            if Edition.face || AskState.kept { Setting(Edition.face ? "My data" : "My API key", Edition.face ? "Your face, the password and pictures" : nil, words: "delete remove privacy") {
                pill(model.sure ? "Really delete?" : "Delete") { if model.sure { model.sure = false; model.faces(state).deleteAll(); model.say("Deleted") } else { model.ask() } }
            } }
            Setting("Quit FaceNotch", words: "close exit stop") { pill("Quit") { NSApp.terminate(nil) } }
        }]
    }

    // MARK: The rows

    private func change<T>(_ k: WritableKeyPath<Style, T>, _ v: T) { withAnimation(.small) { modes.style[keyPath: k] = v } }
    private func style<T>(_ k: WritableKeyPath<Style, T>) -> Binding<T> { Binding(get: { modes.style[keyPath: k] }, set: { change(k, $0) }) }
    /// Not everything that's kept tells when it changes.
    private func kept<T>(_ get: @escaping () -> T, _ set: @escaping (T) -> Void) -> Binding<T> { Binding(get: get, set: { v in set(v); model.touch(); state.changed() }) }

    private func toggle(_ t: String, _ v: Binding<Bool>, words: String = "", off: Bool = false, _ change: @escaping (Bool) -> Void = { _ in }) -> Setting { toggle(t, nil, v, words: words, off: off, change) }
    private func toggle(_ t: String, _ more: String?, _ v: Binding<Bool>, words: String = "", off: Bool = false, _ change: @escaping (Bool) -> Void = { _ in }) -> Setting {
        Setting(t, more, words: words) { Toggle("", isOn: Binding(get: { v.wrappedValue }, set: { v.wrappedValue = $0; change($0) })).labelsHidden().toggleStyle(GreenSwitch()).accessibilityLabel(t).disabled(off).opacity(off ? 0.45 : 1) }
    }
    private func choice(_ t: String, _ list: [String], _ v: Binding<Int>, words: String = "") -> Setting { Setting(t, words: words + " " + list.joined(separator: " ")) { Segments(list: list, value: v) } }
    private func steps(_ t: String, _ list: [String], _ v: Binding<Int>, written: Int? = nil, words: String = "") -> Setting { Setting(t, words: words + (written == nil ? "" : " letters typeface")) { Steps(list: list, value: v, written: written) } }
    private func swatches(_ t: String, _ list: [Color], _ v: Binding<Int>, words: String = "") -> Setting { Setting(t, words: words + " color") { Swatches(list: list, value: v) } }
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
    private func pill(_ t: String, strong: Bool = false, go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 13, weight: .semibold)).fixedSize().foregroundStyle(strong ? .black : .white).padding(.horizontal, 15).frame(height: 30).background(Capsule().fill(strong ? Color.white : .white.opacity(0.12))) }.buttonStyle(Press())
    }
}

/// A few choices side by side. What's chosen has a light behind it, which slides to the next one.
struct Segments: View {
    var list: [String]
    @Binding var value: Int
    var body: some View {
        HStack(spacing: 0) {
            ForEach(list.indices, id: \.self) { i in
                let on = value == i
                Button { withAnimation(.small) { value = i } } label: {
                    Text(list[i]).font(.system(size: 12.5, weight: .semibold)).fixedSize().foregroundStyle(on ? .white : .white.opacity(0.69)).padding(.horizontal, 14).frame(height: 26)
                        .contentShape(Capsule()).animation(Move.pill, value: on)
                }.buttonStyle(Press()).accessibilityAddTraits(on ? .isSelected : []).spot(i)
            }
        }.padding(3).pill(value, light: 0.24, shadow: true).background(Capsule().fill(.white.opacity(0.08)))
    }
}

/// The closed notch, or the clock, in front of a wallpaper.
struct Sample: View {
    var style: Style, clock: Bool, width: CGFloat
    @StateObject private var model = SmallNotch.Model(open: false)
    var body: some View {
        ZStack(alignment: .top) {
            if clock {
                HStack(spacing: 12) {
                    let now = Date()
                    Text(Words.time(now, style, seconds: style.seconds > 0)).font(Letters.face(28, style.clockWeight, style.clockLetters)).letters(style.clockLetters).monospacedDigit().foregroundStyle(style.clockTint).contentTransition(.numericText())
                    VStack(alignment: .leading, spacing: 0) {
                        Text(Words.weekday(now)).font(Letters.face(12.5, .semibold, style.dateLetters))
                        Text(Words.day(now)).font(Letters.face(12.5, .regular, style.dateLetters)).foregroundStyle(Color.dim)
                    }.letters(style.dateLetters)
                    Spacer(minLength: 0)
                    Text(Words.date(now, style.dateAs)).font(Letters.face(12.5, .semibold, style.dateLetters)).letters(style.dateLetters).foregroundStyle(Color.dim)
                }.lineLimit(1).minimumScaleFactor(0.6).padding(.horizontal, 20).frame(width: min(width - 40, 400), height: 48)
                    .background(UnevenRoundedRectangle(bottomLeadingRadius: 18, bottomTrailingRadius: 18, style: .continuous).fill(.black)).transition(.blurReplace)
            } else {
                NotchView(state: model.state, music: model.state.music, battery: model.state.battery, timer: model.state.timer, recorder: model.state.recorder, monitor: model.state.monitor)
                    .frame(width: 820, height: 58).frame(width: width, alignment: .top).transition(.blurReplace)
            }
        }
        .frame(width: width, height: 58, alignment: .top)
        .background { Landscape.dawn?.resizable().scaledToFill().frame(width: width, height: 58).clipped() }
        .clipShape(RoundedRectangle(cornerRadius: 13, style: .continuous)).allowsHitTesting(false)
        .onAppear(perform: put).onChange(of: style) { put() }
    }
    private func put() { var s = style; s.spot = 0; s.size = 100; withAnimation(.open) { model.state.style = s } }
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
