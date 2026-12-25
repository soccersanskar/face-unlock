import SwiftUI

/// The settings that don't fit on the first page of the window, by subject.
enum Part: Equatable, CaseIterable {
    case closed, pages, pops, keys
    var title: String { switch self { case .closed: return "Closed notch"; case .pages: return "Pages"; case .pops: return "What pops up"; case .keys: return "Shortcuts and opening" } }
}

struct OptionsPage: View, Rows {
    @ObservedObject var s: Setup
    var part: Part
    @ObservedObject private var modes = Modes.shared
    @ObservedObject private var agenda = Agenda.shared
    @State private var address = ""
    @State private var lyrics = Prefs.lyrics
    @State private var paste = Prefs.pasteOnClick
    @State private var quick = Prefs.quickAsk
    @State private var macs = Prefs.macCalendar
    @State private var click = Prefs.byClick
    @State private var follow = Prefs.followPointer
    @State private var full = Prefs.hideFull
    @State private var icon = Prefs.menuIcon
    @State private var haptics = Prefs.haptics
    @State private var apps = Prefs.followApps
    @State private var way = Prefs.colorAs

    private var real: Bool { Place.screen.map { Place($0).real } == true }

    var body: some View {
        VStack(spacing: 0) {
            HStack {
                Button { s.go(.main) } label: { Image(systemName: "chevron.left").font(.system(size: 13, weight: .semibold)).frame(width: 30, height: 30).background(Circle().fill(.white.opacity(0.1))) }.buttonStyle(Press()).help("Back")
                Spacer()
                Text(part.title).font(.system(size: 17, weight: .semibold))
                Spacer()
                Color.clear.frame(width: 30, height: 30)
            }.padding(.horizontal, 22).padding(.top, 40)
            ScrollView {
                VStack(spacing: 0) {
                    switch part {
                    case .closed: closed
                    case .pages: pages
                    case .pops: pops
                    case .keys: keys
                    }
                }.frame(maxWidth: .infinity).padding(.bottom, 22)
            }.scrollIndicators(.never)
        }
    }

    // MARK: Closed

    @ViewBuilder private var closed: some View {
        group {
            choice("It shows", ["Everything", "Only what's going on", "Nothing"], style(\.closed))
            if modes.style.closed == 0 {
                line; place("Left", \.left)
                line; place(real ? "Right of the camera" : "Middle", \.middle)
                line; place(real ? "Far right" : "Right", \.right)
            }
        }
        note("Only one thing goes on at a time. A second one gets a small bubble\(Edition.ai ? ", and Claude always has its own" : ""). Point at one to open its page. The rest waits until you open the notch.")
        group {
            toggle("Time while music plays", "Otherwise it leaves, so that music has the notch to itself", style(\.keepTime))
            line
            toggle("Name of the song", nil, style(\.songTitle))
            line
            toggle("Line for the song", "How far it is, along the lower edge", style(\.songLine))
            line
            toggle("Bars follow the sound", "macOS asks for the sound of this Mac. Nothing is kept", style(\.realBars)) { on in
                if on { Permission.askForSound { ok in s.changed(); if !ok { Modes.shared.style.realBars = false; s.say("Allow it under Screen & System Audio Recording", true) } } }
            }
        }
        group {
            toggle("Second thing in a bubble", nil, style(\.split))
            line
            toggle("Dot for microphone and camera", "Red while some app uses them", style(\.sensors))
            line
            toggle("Headphones", "While they're connected and nothing else goes on", style(\.gadgetSign))
            line
            toggle("Progress of downloads", nil, style(\.progress))
        }
        if Edition.ai {
            group {
                toggle("Glow around Claude's bubble", "Shows from afar how it's doing", style(\.glow))
                if modes.style.glow {
                    line; light("Working", \.glowBusy)
                    line; light("Done", \.glowDone)
                    line; light("Needs you", \.glowAsk)
                    line; light("Failed", \.glowFail)
                }
            }
        }
    }
    private static let places: [(Int, String)] = [(0, "Nothing"), (1, "Time"), (2, "Date"), (3, "Battery"), (4, "Weather"), (7, "Next meeting")] + (Edition.ai ? [(5, "Claude's limit")] : [])
    private func place(_ t: String, _ k: WritableKeyPath<Style, Int>) -> some View {
        HStack { Text(t); Spacer(); Picker("", selection: style(k)) { ForEach(Self.places, id: \.0) { Text($0.1).tag($0.0) } }.labelsHidden().fixedSize() }.frame(height: 46)
    }
    private func light(_ t: String, _ k: WritableKeyPath<Style, Int>) -> some View {
        HStack(spacing: 7) {
            Text(t); Spacer(minLength: 4)
            ForEach(Style.colours.indices, id: \.self) { i in
                Button { style(k).wrappedValue = i } label: { Circle().fill(Style.colours[i]).frame(width: 16, height: 16).padding(3).overlay(Circle().strokeBorder(.white, lineWidth: modes.style[keyPath: k] == i ? 1.6 : 0)) }.buttonStyle(Press())
            }
        }.frame(height: 42)
    }

    // MARK: Pages

    @ViewBuilder private var pages: some View {
        group {
            VStack(alignment: .leading, spacing: 8) {
                Text("Tabs in the open notch")
                HStack(spacing: 6) { tab("Search", \.search); tab("Weather", \.weather); if Edition.ai { tab("Claude", \.claude) }; tab("Calendar", \.calendar) }
                HStack(spacing: 6) { tab("Copies", \.copies); tab("Shelf", \.shelf); tab("Timer", \.timer); tab("Note", \.note) }
            }.frame(maxWidth: .infinity, alignment: .leading).padding(.vertical, 14)
            line
            choice("Opens on", ["Home", "The last page"] + Page.landings.map(\.name), style(\.opensOn))
        }
        group {
            toggle("Lyrics", "Sends the names of song and singer to lrclib.net", $lyrics) { Prefs.lyrics = $0; s.changed() }
            line
            toggle("Click a copy to paste it", Typist.allowed ? "Where your cursor is" : "Needs Accessibility, for pressing Command V", $paste) { Prefs.pasteOnClick = $0; if $0, !Typist.allowed { Typist.ask() } }
            line
            toggle("More for dropped files", "Zip them, shrink pictures, or turn them into JPG", style(\.dropTools))
            if Edition.ai { line; toggle("Ask Claude from the search", "Only when you choose it", $quick) { Prefs.quickAsk = $0 } }
            line
            toggle("Break after the timer", "Five minutes, by itself", style(\.breaks))
            line
            toggle("Quiet while the timer runs", "Only what's important pops up", style(\.focus))
        }
        group {
            toggle("Calendars of this Mac", "With everything the Calendar app shows", $macs) { on in agenda.useMac(on) { wrong in macs = Prefs.macCalendar; if let wrong { s.say(wrong, true) } } }
            line
            if agenda.hasAddress {
                HStack { Text("Calendar by address"); Spacer(); Text(agenda.trouble ?? "Saved, encrypted").font(.system(size: 12)).foregroundStyle(Color.dim).lineLimit(1); small("Remove") { agenda.removeAddress(); s.say("Calendar removed", false) } }.frame(height: 46)
            } else {
                HStack(spacing: 8) {
                    SecureField("", text: $address, prompt: Text("Secret iCal address").foregroundColor(.white.opacity(0.35))).textFieldStyle(.plain).onSubmit(save)
                    if !address.isEmpty { small("Save", save) }
                }.frame(height: 46)
                Text("In Google Calendar: Settings, your calendar, Secret address in iCal format. It's kept encrypted on this Mac.").font(.system(size: 11.5)).foregroundStyle(Color.dim).frame(maxWidth: .infinity, alignment: .leading).fixedSize(horizontal: false, vertical: true).padding(.bottom, 12)
            }
        }
    }
    private func tab(_ t: String, _ k: WritableKeyPath<Style, Bool>) -> some View { let v = style(k); return chip(t, v.wrappedValue) { v.wrappedValue.toggle() } }
    private func save() {
        let a = address
        if a.isEmpty { return }
        if let wrong = agenda.save(a) { s.say(wrong, true) } else { address = ""; s.say("Calendar saved", false) }
    }

    // MARK: Pops

    @ViewBuilder private var pops: some View {
        group {
            toggle("Name of a new song", nil, style(\.songPop))
            line
            toggle("Volume", "macOS shows its own as well", style(\.volumePop))
            line
            toggle("Caps Lock", nil, style(\.capsPop))
            line
            toggle("Charging and low battery", nil, style(\.powerPop))
            line
            toggle("Bluetooth devices", "When one connects or leaves", style(\.gadgetPop))
            line
            toggle("Finished downloads", "They go on the shelf too", style(\.downloadPop))
            line
            toggle("Rain is on its way", nil, style(\.rainPop))
            line
            toggle("Meetings", "Ten minutes before, and when they start", style(\.meetingPop))
        }
        group {
            toggle("Notifications of other apps", Typist.allowed ? "Read from the banner macOS shows" : "Needs Accessibility, to read the banner macOS shows", style(\.alerts)) { if $0, !Typist.allowed { Typist.ask(); Typist.openSettings() } }
            if modes.style.alerts {
                line
                toggle("With their text", "Off shows only which app it was", style(\.alertText))
                if Edition.ai { line; toggle("Only from Claude", nil, style(\.onlyClaude)) }
            }
        }
        note("Apple lets no app replace its banners, so those stay. The notch shows them a second time.")
    }

    // MARK: Keys

    @ViewBuilder private var keys: some View {
        group {
            toggle("Open it with a click", "Instead of pointing at it", $click) { Prefs.byClick = $0; s.changed() }
            line
            toggle("On the screen with the pointer", real ? "Otherwise around the camera" : nil, $follow) { Prefs.followPointer = $0; s.changed() }
            if !real { line; choice("Place", ["Middle", "Left", "Right"], style(\.spot)) }
            line
            toggle("Hide in full screen", "For films and games", $full) { Prefs.hideFull = $0; s.changed() }
            line
            toggle("Icon in the menu bar", "Without it, open FaceNotch from Applications", $icon) { Prefs.menuIcon = $0; s.changed() }
            line
            toggle("Tap on the trackpad", "A light one when it opens", $haptics) { Prefs.haptics = $0 }
            line
            toggle("Profiles follow the app", "Each profile can have its own apps", $apps) { Prefs.followApps = $0; s.changed() }
        }
        group {
            key("Open, hide, search", "N, H, K", "openKeys")
            line; key("Copies", "V", "copyKeys")
            line; key("Record the screen", "R", "tapeKeys")
            line; key("Text from the screen", "T", "wordKeys")
            line; key("Color from the screen", "C", "colorKeys")
            if Edition.ai { line; key("Ask Claude", "A", "askKeys") }
            line; key("Microphone on and off", "M", "micKeys")
            line; key("Pages", "1 to 9", "pageKeys")
        }
        note("All of them with Control and Option.")
        group { choice("Copy colors as", Tools.ways, Binding(get: { way }, set: { way = $0; Prefs.colorAs = $0 })) }
    }
    private func key(_ t: String, _ k: String, _ name: String) -> some View { KeyRow(title: t, keys: k, name: name) { s.changed() } }
    private struct KeyRow: View, Rows {
        var title: String, keys: String, name: String, changed: () -> Void
        @State private var on: Bool
        init(title: String, keys: String, name: String, changed: @escaping () -> Void) { self.title = title; self.keys = keys; self.name = name; self.changed = changed; _on = State(initialValue: UserDefaults.standard.bool(forKey: name)) }
        var body: some View {
            HStack(spacing: 12) {
                Text(title); Spacer()
                Text("⌃⌥ " + keys).font(.system(size: 12, weight: .semibold)).foregroundStyle(on ? .white.opacity(0.75) : .white.opacity(0.3))
                Toggle("", isOn: $on).labelsHidden().toggleStyle(Switch())
            }.frame(height: 46).onChange(of: on) { _, v in UserDefaults.standard.set(v, forKey: name); changed() }
        }
    }
    private func note(_ t: String) -> some View { Text(t).font(.system(size: 11.5)).foregroundStyle(Color.dim).multilineTextAlignment(.center).lineSpacing(1.5).frame(width: 330).fixedSize(horizontal: false, vertical: true).padding(.top, 10) }
}

/// What the notch can do, once, before the settings.
struct Tour: View {
    @ObservedObject var s: Setup
    @State var at = 0
    static let pages: [(String, String, String)] = [
        ("cursorarrow.rays", "Point at the notch", "It opens by itself and closes when you leave. Control Option N does the same from the keyboard."),
        ("music.note", "Music comes first", "While something plays, the notch shows the cover and nothing in the way. Everything else comes back when it stops."),
        ("tray.and.arrow.down", "Drop files on it", "Keep them on the shelf, zip them, or make pictures smaller."),
        ("magnifyingglass", "Search with Control Option K", "Apps, files and quick sums. Control Option V opens what you've copied."),
        ("slider.horizontal.3", "Make it yours", "Choose what it shows, which pages it has, and its colors and fonts."),
    ]
    var body: some View {
        let p = Self.pages[at]
        VStack(spacing: 0) {
            Spacer()
            SmallNotch(style: Modes.shared.style).padding(.bottom, 54)
            Image(systemName: p.0).font(.system(size: 38, weight: .medium)).frame(height: 56).id(at).transition(.blurReplace)
            Text(p.1).font(.system(size: 26, weight: .semibold)).tracking(-0.4).padding(.top, 20).id(p.1).transition(.blurReplace)
            Text(p.2).font(.system(size: 14.5)).foregroundStyle(Color.dim).multilineTextAlignment(.center).lineSpacing(2.5).frame(width: 340, height: 66, alignment: .top).padding(.top, 9).id(p.2).transition(.blurReplace)
            Spacer()
            HStack(spacing: 7) { ForEach(Self.pages.indices, id: \.self) { i in Capsule().fill(.white.opacity(i == at ? 1 : 0.25)).frame(width: i == at ? 18 : 6, height: 6) } }.padding(.bottom, 26)
            Button(at == Self.pages.count - 1 ? "Done" : "Next") { if at == Self.pages.count - 1 { end() } else { withAnimation(.open) { at += 1 } } }.buttonStyle(Big()).keyboardShortcut(.defaultAction)
            Button("Skip") { end() }.buttonStyle(Quiet()).opacity(at == Self.pages.count - 1 ? 0 : 1).padding(.top, 6)
        }.padding(.bottom, 26)
    }
    private func end() { Prefs.toured = true; s.go(.main) }
}
