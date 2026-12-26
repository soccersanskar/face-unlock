import ServiceManagement
import SwiftUI

/// The settings by subject, in the same order and with the same names as on Windows.
enum Part: String, CaseIterable {
    case look = "Look", fonts = "Fonts", closed = "Closed", pages = "Pages", ai = "AI", pops = "Pop-ups", general = "General"
    /// The edition with only the notch can switch the AI parts on.
    static var shown: [Part] { allCases.filter { $0 != .ai || Edition.ai || Edition.chooses } }
    /// These have the closed notch or the clock above, to see what each row does.
    var preview: Bool { self == .look || self == .fonts || self == .closed }
    /// The subjects, sometimes the picture, and five rows.
    var height: CGFloat { preview ? 322 : 254 }
}

/// The settings, inside the open notch: a row of subjects, and below it one plain row for each thing.
struct SettingsPage: View {
    @ObservedObject var state: NotchState
    /// Only for the pictures from the build machine: all rows below each other.
    var tall = false
    @ObservedObject private var modes = Modes.shared
    @ObservedObject private var agenda = Agenda.shared
    @ObservedObject private var weather = Weather.shared
    @ObservedObject private var agents = Agents.shared
    @ObservedObject private var ask = AskState.shared
    @Namespace private var space
    @State private var town = ""
    @State private var sampler: NSColorSampler?
    /// Not everything that's kept tells when it changes.
    @State private var turn = 0

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 4) {
                ForEach(Part.shown, id: \.self) { p in
                    let on = state.part == p
                    Button { withAnimation(.open) { state.part = p } } label: {
                        Text(p.rawValue).font(.system(size: 12.5, weight: .semibold)).fixedSize().foregroundStyle(on ? .white : Color.dim).padding(.horizontal, 10).frame(height: 27)
                            .background { if on { Capsule().fill(.white.opacity(0.15)).matchedGeometryEffect(id: "part", in: space) } }.contentShape(Capsule())
                    }.buttonStyle(Press())
                }
                Spacer(minLength: 0)
            }
            if state.part.preview { Sample(style: modes.style, clock: state.part == .fonts, width: state.openWidth - 48).padding(.top, 10).transition(.opacity) }
            if tall { VStack(spacing: 0) { rows } } else { ScrollView {
                VStack(spacing: 0) { rows }.id(state.part).transition(.blurReplace).padding(.vertical, 6)
            }.scrollIndicators(.never).padding(.top, 4)
                .mask { VStack(spacing: 0) { LinearGradient(colors: [.clear, .black], startPoint: .top, endPoint: .bottom).frame(height: 8); Color.black; LinearGradient(colors: [.black, .clear], startPoint: .top, endPoint: .bottom).frame(height: 12) } } }
        }
        .font(.system(size: 13, weight: .medium)).padding(.bottom, -14)
    }

    @ViewBuilder private var rows: some View {
        let _ = turn
        switch state.part {
        case .look: look
        case .fonts: fonts
        case .closed: closed
        case .pages: pages
        case .ai: assistants
        case .pops: pops
        case .general: general
        }
    }

    // MARK: Look

    private var real: Bool { state.place.real }

    @ViewBuilder private var look: some View {
        row("Desktop", "clock and wallpaper") { pill("Open") { withAnimation(.open) { state.page = .desktop } } }
        // The notch would run away from under the pointer, so its size changes when the slider is let go.
        slider("Size", 75...150, \.size, live: false)
        swatches("Color", Style.colours + [mine], style(\.accent))
        if modes.style.accent >= Style.colours.count {
            row("Your own color") {
                Rainbow(value: modes.style.own) { v in var n = modes.style; n.own = v; n.exact = -1; modes.style = n }.frame(width: 150)
                pill("Pick") { pick() }.help("Any color on the screen")
            }.transition(.blurReplace)
        }
        if !real { choice("Shape", ["Notch", "Island"], style(\.shape)) }
        swatches("Background", Style.backs, style(\.ground))
        slider("See-through", 0...60, \.through)
        slider("Corners", 0...100, \.corners)
        choice("Animations", ["Calm", "Normal", "Lively"], style(\.motion))
        row("The look as it was at first") { pill("Start over") { withAnimation(.open) { modes.style = modes.style.plainLook } } }
    }
    private var mine: Color { var n = modes.style; n.accent = Style.colours.count; return n.tint }
    /// macOS' own magnifying glass.
    private func pick() {
        let p = NSColorSampler()
        sampler = p; state.stay(60)
        p.show { c in
            sampler = nil; state.stay(3)
            guard let c = c?.usingColorSpace(.sRGB) else { return }
            func n(_ v: CGFloat) -> Int { Int((max(0, min(1, v)) * 255).rounded()) }
            var s = modes.style
            s.exact = n(c.redComponent) << 16 | n(c.greenComponent) << 8 | n(c.blueComponent); s.own = Double(c.hueComponent)
            withAnimation(.small) { modes.style = s }
        }
    }

    @ViewBuilder private var fonts: some View {
        steps("Font", Letters.names, style(\.font), written: 0)
        steps("Font of the clock", ["Same"] + Letters.names, style(\.clockFont), written: 1)
        steps("Font of the date", ["Same"] + Letters.names, style(\.dateFont), written: 1)
        choice("Clock", ["Thin", "Normal", "Bold"], style(\.bold))
        choice("Hours", ["Like macOS", "12", "24"], style(\.hours))
        choice("Seconds", ["Off", "Home page", "Always"], style(\.seconds))
        toggle("Clock in your color", style(\.clockColour))
        steps("Date when closed", Style.dates, style(\.dateAs))
    }

    // MARK: Closed and pages

    @ViewBuilder private var closed: some View {
        choice("It shows", ["Everything", "What goes on", "Nothing"], style(\.closed))
        if modes.style.closed == 0 {
            choice("When nothing goes on", ["Time", "Date and time", "All three"], style(\.idle))
            Group { place("Left", \.left); place("Middle", \.middle); place("Right", \.right) }.transition(.blurReplace)
        }
        toggle("Bluetooth device while connected", style(\.gadgetSign))
        toggle("Weather when nothing goes on", style(\.closedWeather))
        toggle("Mic and camera in use", style(\.sensors))
        toggle("Line for timers and downloads", style(\.progress))
        toggle("Time while music plays", style(\.keepTime))
        toggle("Title of what is playing", style(\.songTitle))
        toggle("Sound bars follow the real sound", style(\.realBars)) { on in
            if on { state.stay(30); Permission.askForSound { ok in state.changed(); if !ok { Modes.shared.style.realBars = false; Permission.openSettings(); state.did("Allow it under Screen & System Audio Recording", bad: true) } } }
        }
        toggle("Own bubble for a second thing", style(\.split))
        toggle("Slim strip over maximized windows", style(\.strip))
        toggle("Line that follows the song", style(\.songLine))
    }
    private static let places: [(Int, String)] = [(0, "Nothing"), (1, "Clock"), (2, "Date"), (3, "Battery"), (4, "Weather"), (8, "Date and time")] + (Edition.ai ? [(5, "Claude limit")] : []) + [(7, "Next meeting")]
    private func place(_ t: String, _ k: WritableKeyPath<Style, Int>) -> some View {
        let v = style(k)
        return steps(t, Self.places.map(\.1), Binding(get: { Self.places.firstIndex { $0.0 == v.wrappedValue } ?? 0 }, set: { v.wrappedValue = Self.places[$0].0 }))
    }

    @ViewBuilder private var pages: some View {
        steps("Opens on", ["Home", "Last page"] + Page.landings.map(\.name), style(\.opensOn))
        toggle("Lyrics while a song plays", "from lrclib.net", kept({ Prefs.lyrics }, { Prefs.lyrics = $0 }))
        toggle("Search for apps and files", style(\.search))
        toggle("Weather on the home page", style(\.homeWeather))
        toggle("Weather page", style(\.weather))
        toggle("Desktop page", style(\.desktop))
        row("Weather for") {
            TextField("", text: $town, prompt: Text(weather.spot?.name ?? "Your town").foregroundColor(.white.opacity(weather.spot == nil ? 0.35 : 0.9))).textFieldStyle(.plain).multilineTextAlignment(.trailing).frame(maxWidth: 190).onSubmit(setTown)
            if weather.busy { ProgressView().controlSize(.small) }
            else if !town.isEmpty { pill("Set", setTown) }
            else if weather.spot != nil { pill("Remove") { weather.put(nil); state.did("Weather is off") } }
            else { pill("Find me") { weather.findMe(then: told) }.help("Asks ipwho.is where your internet address is") }
        }
        choice("Temperature", ["°C", "°F"], Binding(get: { weather.fahrenheit ? 1 : 0 }, set: { weather.fahrenheit = $0 == 1 }))
        toggle("Calendars of this Mac", Binding(get: { Prefs.macCalendar }, set: { on in state.stay(30); agenda.useMac(on) { wrong in withAnimation(.small) { turn += 1 }; if let wrong { state.did(wrong, bad: true) } } }))
        toggle("Calendar", style(\.calendar))
        toggle("Discord in the controls", kept({ Prefs.discord }, { Prefs.discord = $0; DiscordCall.shared.look() }))
        toggle("Discord call beside the notch", kept({ Prefs.callSign }, { Prefs.callSign = $0 }))
        toggle("Tray: what I copied", style(\.copies))
        toggle("Remember what I copy", kept({ Prefs.copies }, { Prefs.copies = $0 }))
        toggle("Clicking a copy pastes it", Typist.allowed ? nil : "needs Accessibility", kept({ Prefs.pasteOnClick }, { Prefs.pasteOnClick = $0; if $0, !Typist.allowed { Typist.ask() } }))
        toggle("Tray: files", style(\.shelf))
        toggle("Zip, shrink or convert what you drop", style(\.dropTools))
        toggle("Timer, stopwatch and reminders", style(\.timer))
        toggle("Focus: no pop-ups while it runs", style(\.focus))
        toggle("Tray: note", style(\.note))
    }
    private func setTown() { weather.choose(town, then: told) }
    private func told(_ wrong: String?) { if let wrong { state.did(wrong, bad: true) } else { town = ""; state.did("Weather for \(weather.spot?.name ?? "")", says: true) } }
    private func pasted() -> String? {
        let t = NSPasteboard.general.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        if t.isEmpty { state.did("Copy it first", bad: true); return nil }
        return t
    }

    // MARK: AI and pop-ups

    @ViewBuilder private var assistants: some View {
        if Edition.chooses { toggle("Claude and Codex", agents.ai ? "off disconnects both" : "off", Binding(get: { agents.ai }, set: { agents.setAI($0) })).disabled(agents.busy) }
        if Edition.ai {
            Group {
                toggle("Ask Claude in the search box", kept({ Prefs.quickAsk }, { Prefs.quickAsk = $0 }))
                row("Claude API key", ask.hasKey ? "saved, encrypted" : state.errand == .key ? "copy it, that's all" : "paid from your API account") {
                    if ask.hasKey { pill("Remove") { ask.removeKey(); state.did("API key removed") } } else {
                        pill("Paste") { if let k = pasted() { state.errand = .key; state.take(k) } }
                        pill("Get key", strong: true) { state.fetch(.key) }
                    }
                }
                choice("It answers with", Answers.models.map(\.1), kept({ Prefs.model }, { Prefs.model = $0 }))
                toggle("Claude Code", agents.claude ? "switch off before you delete the app" : "changes its settings", Binding(get: { agents.claude }, set: { agents.connect($0) })).disabled(agents.busy)
                toggle("Answer its requests here", kept({ Prefs.claudeAnswers }, { Prefs.claudeAnswers = $0 }))
                toggle("Claude Code's limits", Binding(get: { agents.showsLimits }, set: { agents.setLimits($0) })).disabled(agents.busy || !agents.claude)
                toggle("Codex", "only reads its log", Binding(get: { agents.codex }, set: { agents.setCodex($0) }))
                toggle("Sound when one is done", kept({ Prefs.doneSound }, { Prefs.doneSound = $0 }))
                toggle("Claude page", style(\.claude))
                toggle("Glow around its bubble", style(\.glow))
                swatches("Color while it works", Style.colours, style(\.glowBusy))
                swatches("Color when it is done", Style.colours, style(\.glowDone))
                swatches("Color when it needs you", Style.colours, style(\.glowAsk))
                swatches("Color when it fails", Style.colours, style(\.glowFail))
            }.transition(.blurReplace)
        }
    }

    @ViewBuilder private var pops: some View {
        steps("Sound of notifications", Chime.tones, kept({ Prefs.tone }, { Prefs.tone = $0; Chime.play(.good) }))
        if Prefs.tone != Chime.none {
            row("Volume of notifications", "this app's own sounds") {
                Slide(value: Double(Prefs.loud) / 100, tint: .white, live: false) { x in Prefs.loud = Int((x * 20).rounded()) * 5; withAnimation(.small) { turn += 1 }; Chime.play(.good) }.frame(width: 150)
                Text("\(Prefs.loud)%").monospacedDigit().foregroundStyle(Color.dim).contentTransition(.numericText()).frame(width: 42, alignment: .trailing)
            }.transition(.blurReplace)
        }
        toggle("Volume", style(\.volumePop))
        toggle("Bluetooth devices", style(\.gadgetPop))
        toggle("Charging and low battery", style(\.powerPop))
        toggle("Notifications of other apps", Typist.allowed ? nil : "needs Accessibility", allowed(\.alerts)) { on in if on { reading() } else { modes.style.onlyHere = false } }
        toggle("Only in the notch", "no banner at the side", allowed(\.onlyHere)) { on in if on { modes.style.alerts = true; reading() } }
        if Edition.ai { toggle("Only those from Claude", style(\.onlyClaude)) }
        toggle("Show what notifications say", style(\.alertText))
        toggle("Color of the app", "lights up in it", style(\.appColour))
        toggle("Calendar, 30 minutes before", style(\.meetingPop))
        toggle("Finished downloads", style(\.downloadPop))
        toggle("Rain on its way", style(\.rainPop))
        let town = weather.spot == nil ? "needs your town, under Pages" : nil
        toggle("Sunrise, 30 minutes before", town, style(\.sunrisePop)); toggle("Sunset, 30 minutes before", town, style(\.sunsetPop))
        toggle("Dawn, 30 minutes before", town, style(\.dawnPop)); toggle("Dusk, 30 minutes before", town, style(\.duskPop))
        toggle("Name of a new song", style(\.songPop))
        toggle("Caps Lock", style(\.capsPop))
    }

    // MARK: General

    @ViewBuilder private var general: some View {
        choice("Open it by", ["Pointing", "Clicking"], kept({ Prefs.byClick ? 1 : 0 }, { Prefs.byClick = $0 == 1 }))
        choice("Place", ["Middle", "Left", "Right"], Binding(get: { modes.style.spot }, set: { state.stay(8); Modes.shared.style.spot = $0 }))
        row("Screen", NSScreen.screens.count < 2 ? "only one is connected" : nil) { Segments(list: ["Main", "Second", "All", "Follow pointer"], value: kept({ Prefs.screen }, { state.stay(3); Prefs.screen = $0 })) }
        toggle("Open when I sign in", Binding(get: { SMAppService.mainApp.status == .enabled }, set: { on in
            do { if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } } catch { SMAppService.openSystemSettingsLoginItems(); state.did("Allow FaceNotch under Login Items", bad: true) }
            withAnimation(.small) { turn += 1 }
        }))
        toggle("Icon in the menu bar", kept({ Prefs.menuIcon }, { Prefs.menuIcon = $0 }))
        toggle("Look for new versions", "you have \(Updates.named)", kept({ Prefs.updates }, { Prefs.updates = $0 }))
        row("Walkthrough", "everything this can do") { pill("Start") { state.walk(Lesson.all(state.tabs)) } }
        if !state.news.isEmpty { row("What's new", "in \(Updates.named)") { pill("Show") { state.walk(state.news) } } }
        toggle("Hide in full screen", kept({ Prefs.hideFull }, { Prefs.hideFull = $0 }))
        toggle("Tap on the trackpad when it opens", kept({ Prefs.haptics }, { Prefs.haptics = $0 }))
        keys("N opens, H hides, K searches", "openKeys")
        keys("V opens what I copied", "copyKeys")
        keys("1 to 9 open a page", "pageKeys")
        keys("M mutes the microphone", "micKeys")
        keys("T copies text off the screen", "wordKeys")
        keys("R records the screen", "tapeKeys")
        keys("C picks a color", "colorKeys")
        if Edition.ai { keys("A asks Claude", "askKeys") }
        toggle("Recordings have the Mac's sound", kept({ Prefs.tapeSound }, { Prefs.tapeSound = $0 }))
        choice("Picked colors are copied as", Tools.ways, kept({ Prefs.colorAs }, { Prefs.colorAs = $0 }))
        row(Edition.face ? "Face unlock and password" : "The app's window") { pill("Open") { state.openSettings() } }
    }
    private func keys(_ t: String, _ name: String) -> some View { toggle("⌃⌥ " + t, kept({ UserDefaults.standard.bool(forKey: name) }, { UserDefaults.standard.set($0, forKey: name) })) }

    // MARK: The rows

    private func style<T>(_ k: WritableKeyPath<Style, T>) -> Binding<T> { Binding(get: { modes.style[keyPath: k] }, set: { v in withAnimation(.small) { Modes.shared.style[keyPath: k] = v } }) }
    private func kept<T>(_ get: @escaping () -> T, _ set: @escaping (T) -> Void) -> Binding<T> { Binding(get: get, set: { v in set(v); withAnimation(.small) { turn += 1 }; state.changed() }) }

    private func row<C: View>(_ t: String, _ more: String? = nil, @ViewBuilder _ control: () -> C) -> some View {
        HStack(spacing: 8) {
            Text(t).fixedSize()
            if let more { Text(more).font(.system(size: 11)).foregroundStyle(Color.dim).lineLimit(1).truncationMode(.tail).id(more).transition(.opacity) }
            Spacer(minLength: 8)
            control()
        }.lineLimit(1).frame(height: 36)
    }
    /// On only counts with the permission. Without it, the switch asks for it.
    private func allowed(_ k: WritableKeyPath<Style, Bool>) -> Binding<Bool> { let b = style(k); return Binding(get: { b.wrappedValue && Typist.allowed }, set: { b.wrappedValue = $0 }) }
    /// macOS lets an app read the banners of others only with this.
    private func reading() { if !Typist.allowed { Typist.ask(); Typist.openSettings() } }
    private func toggle(_ t: String, _ v: Binding<Bool>, _ change: @escaping (Bool) -> Void = { _ in }) -> some View { toggle(t, nil, v, change) }
    private func toggle(_ t: String, _ more: String?, _ v: Binding<Bool>, _ change: @escaping (Bool) -> Void = { _ in }) -> some View {
        row(t, more) { Toggle("", isOn: Binding(get: { v.wrappedValue }, set: { v.wrappedValue = $0; change($0) })).labelsHidden().toggleStyle(Switch()).accessibilityLabel(t) }
    }
    private func choice(_ t: String, _ list: [String], _ v: Binding<Int>) -> some View { row(t) { Segments(list: list, value: v) } }
    /// One of many, with an arrow on each side. Fonts are written in themselves.
    private func steps(_ t: String, _ list: [String], _ v: Binding<Int>, written: Int? = nil) -> some View {
        let n = max(0, min(list.count - 1, v.wrappedValue)), font = written.map { n - $0 } ?? -1
        func go(_ by: Int) { withAnimation(.small) { v.wrappedValue = (n + by + list.count) % list.count } }
        func arrow(_ s: String, _ by: Int) -> some View { Button { go(by) } label: { Image(systemName: s).font(.system(size: 10.5, weight: .semibold)).foregroundStyle(Color.dim).frame(width: 32, height: 27) }.buttonStyle(Press()) }
        return row(t) {
            HStack(spacing: 0) {
                arrow("chevron.left", -1)
                Text(list[n]).font(font >= 0 ? Letters.face(12.5, .semibold, font) : .system(size: 12.5, weight: .semibold)).letters(max(0, font)).minimumScaleFactor(0.7).frame(maxWidth: .infinity).id(n).transition(.blurReplace)
                    .contentShape(Rectangle()).onTapGesture { go(1) }
                arrow("chevron.right", 1)
            }.frame(width: 178, height: 27).background(Capsule().fill(.white.opacity(0.1)).overlay(Capsule().strokeBorder(.white.opacity(0.12), lineWidth: 0.8))).clipShape(Capsule())
        }
    }
    private func pill(_ t: String, strong: Bool = false, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 12, weight: .semibold)).fixedSize().foregroundStyle(strong ? .black : .white).padding(.horizontal, 13).frame(height: 27).background(Capsule().fill(strong ? Color.white : .white.opacity(0.13))) }.buttonStyle(Press())
    }
    private func swatches(_ t: String, _ list: [Color], _ v: Binding<Int>) -> some View {
        row(t) {
            HStack(spacing: 4) {
                ForEach(list.indices, id: \.self) { i in
                    Button { v.wrappedValue = i } label: {
                        Circle().fill(list[i]).frame(width: 15, height: 15).overlay(Circle().strokeBorder(.white.opacity(0.3), lineWidth: 0.8))
                            .padding(3).overlay { if v.wrappedValue == i { Circle().strokeBorder(.white, lineWidth: 1.6).transition(.scale(scale: 0.6).combined(with: .opacity)) } }
                            .overlay { if list.count > Style.colours.count, i == list.count - 1 { Image(systemName: "eyedropper.halffull").font(.system(size: 7.5, weight: .bold)).foregroundStyle(.black) } }
                    }.buttonStyle(Press())
                }
            }
        }
    }
    private func slider(_ t: String, _ r: ClosedRange<Int>, _ k: WritableKeyPath<Style, Int>, live: Bool = true) -> some View {
        row(t) {
            Slide(value: Double(modes.style[keyPath: k] - r.lowerBound) / Double(r.count - 1), tint: .white, live: live) { x in
                let n = r.lowerBound + Int((x * Double(r.count - 1)).rounded())
                if n == modes.style[keyPath: k] { return }
                if live { Modes.shared.style[keyPath: k] = n } else { state.stay(4); withAnimation(.open) { Modes.shared.style[keyPath: k] = n } }
            }.frame(width: 150)
            Text("\(modes.style[keyPath: k])%").monospacedDigit().foregroundStyle(Color.dim).contentTransition(.numericText()).frame(width: 42, alignment: .trailing)
        }
    }
}

/// A few choices side by side. What's chosen is white, and slides to the next one.
struct Segments: View {
    var list: [String]
    @Binding var value: Int
    @Namespace private var space
    var body: some View {
        HStack(spacing: 0) {
            ForEach(list.indices, id: \.self) { i in
                let on = value == i
                Button { withAnimation(.small) { value = i } } label: {
                    Text(list[i]).font(.system(size: 12, weight: .semibold)).fixedSize().foregroundStyle(on ? .black : .white.opacity(0.7)).padding(.horizontal, 12).frame(height: 27)
                        .background { if on { Capsule().fill(.white).matchedGeometryEffect(id: "on", in: space) } }.contentShape(Capsule())
                }.buttonStyle(Press())
            }
        }.background(Capsule().fill(.white.opacity(0.12)))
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
