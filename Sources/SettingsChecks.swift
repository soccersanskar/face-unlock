import AppKit
import SwiftUI

/// Tests of the settings window and of the looks, and pictures of all of its pages.
enum SettingsChecks {
    /// Every row that the settings inside the notch had up to 4.0. None of them may get lost.
    private static let before: [Part: [String]] = [
        .general: ["Open it by", "Place", "Screen", "Open when I sign in", "Icon in the menu bar", "Look for new versions", "Walkthrough", "Hide in full screen", "Tap on the trackpad when it opens",
                   "⌃⌥ N opens, H hides, K searches", "⌃⌥ V opens what I copied", "⌃⌥ 1 to 9 open a page", "⌃⌥ M mutes the microphone", "⌃⌥ T copies text off the screen", "⌃⌥ R records the screen", "⌃⌥ C picks a color"],
        .look: ["Size", "Color", "Your own color", "Background", "See-through", "Corners", "Animations", "The look as it was at first"],
        .fonts: ["Font", "Font of the clock", "Font of the date", "Clock", "Hours", "Seconds", "Closed notch in your color", "Date when closed"],
        .closed: ["It shows", "When nothing goes on", "Left", "Middle", "Right", "Bluetooth device while connected", "Weather when nothing goes on", "Mic and camera in use", "Line for timers and downloads", "Time while music plays", "Title of what is playing",
                  "Sound bars follow the real sound", "Own bubble for a second thing", "Slim strip over maximized windows", "Line that follows the song"],
        .pages: ["Opens on", "Lyrics while a song plays", "Search for apps and files", "Weather on the home page", "Weather page", "Desktop page", "Weather for", "Temperature", "Calendars of this Mac", "Calendar", "Tray: what I copied", "Remember what I copy",
                 "Clicking a copy pastes it", "Tray: files", "Zip, shrink or convert what you drop", "Timer, stopwatch and reminders", "Focus: no pop-ups while it runs", "Tray: note"],
        .controls: ["Recordings have the Mac's sound", "Picked colors are copied as"],
        .ai: ["Discord in the controls", "Discord call beside the notch"],
        .pops: ["Sound of notifications", "Volume", "Bluetooth devices", "Charging and low battery", "Notifications of other apps", "Only in the notch", "Show what notifications say", "Color of the app", "Calendar, 30 minutes before", "Finished downloads", "Rain on its way",
                "Sunrise, 30 minutes before", "Sunset, 30 minutes before", "Dawn, 30 minutes before", "Dusk, 30 minutes before", "Name of a new song", "Caps Lock"],
        .wallpaper: ["Desktop"],
    ]
    private static let withAI: [Part: [String]] = [
        .general: ["⌃⌥ A asks Claude"], .pages: ["Claude page"], .pops: ["Only those from Claude"],
        .ai: ["Ask Claude in the search box", "Claude API key", "It answers with", "Claude Code", "Answer its requests here", "Claude Code's limits", "Codex", "Sound when one is done", "Glow around its bubble",
              "Color while it works", "Color when it is done", "Color when it needs you", "Color when it fails"],
    ]

    static func run(_ check: (Bool, String) -> Void) {
        rows(check); search(check); order(check); looks(check)
        let small = SettingsWindow.fit(CGSize(width: 1024, height: 640)), large = SettingsWindow.fit(CGSize(width: 1728, height: 1040))
        check(small == CGSize(width: 1000, height: 616) && large == SettingsWindow.size, "the settings fit on a small screen")
    }

    /// The view of the settings with a style of its own that nobody keeps.
    private static func view(_ change: (inout Style) -> Void = { _ in }) -> SettingsView {
        let m = Modes(nil), s = NotchState()
        var n = Style(); change(&n); m.style = n; s.style = n
        s.place = Place(width: 60, height: 26, real: false)
        return SettingsView(model: SettingsModel(), state: s, modes: m)
    }
    private static func titles(_ v: SettingsView, _ p: Part) -> [String] { v.groups(p).flatMap(\.rows).map(\.title) }

    private static func rows(_ check: (Bool, String) -> Void) {
        let v = view { $0.accent = Style.colours.count }
        var gone: [String] = [], twice: [String] = []
        for p in Part.allCases {
            let now = titles(v, p)
            let all = (before[p] ?? []) + (Edition.ai ? withAI[p] ?? [] : []) + (Edition.chooses && p == .ai ? ["Claude and Codex"] : [])
            for t in all where !now.contains(t) { gone.append("\(p.rawValue): \(t)") }
            if Set(now).count != now.count { twice.append(p.rawValue) }
            let ids = v.groups(p).map(\.id)
            if Set(ids).count != ids.count { twice.append(p.rawValue + ", parts") }
        }
        check(gone.isEmpty, "every row of the old settings is there\(gone.isEmpty ? "" : ", but \(gone)")")
        check(twice.isEmpty, "no page has two rows with one name\(twice.isEmpty ? "" : ": \(twice)")")
        check(titles(v, .look).contains("Shape") && !titles(v, .look).contains("Tint of the glass"), "black has a background, no tint")
        let glass = titles(view { $0.surface = .liquid }, .look), own = titles(view { $0.surface = .gradient; $0.gradient = Surface.gradients.count }, .look)
        check(glass.contains("Tint of the glass") && !glass.contains("See-through") && own.contains("First color") && own.contains("Second color"), "each surface has its own rows")
        check(!Part.shown.contains(.dock) || SettingsWindow.extra[.dock] != nil, "no empty page")
    }

    private static func search(_ check: (Bool, String) -> Void) {
        check(Setting.score("rain", "Rain on its way", "") == 2 && Setting.score("wea rain", "Rain on its way", "weather") == 1 && Setting.score("snow", "Rain on its way", "weather") == 0 && Setting.score("  ", "Rain", "") == 0, "finds a row by its words")
        let v = view()
        v.model.typed = "caps"; let one = v.found
        v.model.typed = "CORNER"; let two = v.found
        v.model.typed = "color"; let many = v.found
        check(one.first?.part == .pops && one.first?.title == "Caps Lock" && two.first?.title == "Corners", "the search knows where a row is")
        check(many.count > 3 && many.first?.best == 2 && zip(many, many.dropFirst()).allSatisfy { $0.best >= $1.best } && Set(many.map(\.id)).count == many.count, "names come before other words")
    }

    private static func order(_ check: (Bool, String) -> Void) {
        let five = ["a", "b", "c", "d", "e"], more = ["f", "g"]
        func m(_ id: String, _ into: Bool, _ at: Int, _ l: [String]? = nil, _ out: [String]? = nil, _ most: Int? = 5) -> String { Arrange.moved(id, into: into, at: at, l ?? five, out ?? more, most: most).joined() }
        check(m("a", true, 2) == "bcade" && m("e", true, 0) == "eabcd" && m("a", true, 9) == "bcdea" && m("c", true, 2) == "abcde", "a page moves in the row")
        check(m("g", true, 1) == "agbcd" && m("g", true, 9) == "abcdg" && m("b", false, 1) == "agcde" && m("b", false, 0, five, []) == "abcde", "there are always five of them")
        check(m("b", false, 0, five, more, nil) == "acde" && m("f", true, 9, five, more, nil) == "abcdef" && m("a", false, 0, ["a"], [], nil) == "", "buttons come and go")
        let w: CGFloat = 100
        let a = Arrange.place(CGPoint(x: 5, y: 5), wide: w, 5, 2), b = Arrange.place(CGPoint(x: 335, y: 30), wide: w, 5, 2), c = Arrange.place(CGPoint(x: 120, y: 120), wide: w, 5, 2), d = Arrange.place(CGPoint(x: -40, y: -40), wide: w, 5, 0)
        check(a.into && a.at == 0 && b.into && b.at == 3 && !c.into && c.at == 1 && d.into && d.at == 0, "a point is at the right place")
    }

    private static func looks(_ check: (Bool, String) -> Void) {
        check(Looks.ready.count == 5 && Set(Looks.ready.map(\.id)).count == 5 && Set(Looks.ready.map(\.surface)).count == 5, "five different looks")
        check(Looks.ready.allSatisfy { o in Scenery.all.contains { $0.kept == o.wall } }, "with wallpapers that are there")
        var s = Style(); s.accent = 3; s.font = 2; s.row = ["home"]
        let n = Looks.ready[1].on(s)
        check(n.surface == .liquid && n.accent == 3 && n.font == 2 && n.row == ["home"], "a look changes nothing else")
        var d = Desk(); d.screen = 2; d.extra = true
        let e = Looks.ready[1].on(d)
        check(e.on && e.kind == 1 && e.screen == 2 && e.extra, "nor where the clock is shown")
        var o = Looks.One(name: "Mine", surface: .gradient); o.widgets = Data([1, 2]); o.corners = 40
        check((try? JSONDecoder().decode(Looks.One.self, from: JSONEncoder().encode(o))) == o && o.on(Style()).corners == 40, "a saved look comes back")
        let name = "FaceNotch looks \(UUID().uuidString)"
        guard let store = UserDefaults(suiteName: name) else { return check(false, "has a place for a test") }
        defer { store.removePersistentDomain(forName: name) }
        // Without a wallpaper of one's own nothing outside is touched.
        guard Wallpaper.shared.own == nil else { return }
        let l = Looks(store); l.keep(); l.keep()
        if let one = l.own.first { l.rename(one, "  Evening ") }
        let again = Looks(store)
        check(again.own.map(\.name) == ["Evening", "My look 2"], "looks are kept with their names")
        if let one = again.own.first { again.remove(one); check(Looks(store).own.map(\.name) == ["My look 2"], "and can go") }
    }

    /// Every page in its real window, with its rows, the other surfaces, and the search. `shot` changes something, waits a moment and takes a picture.
    static func draw(_ s: NotchState, _ shot: (String, () -> Void) -> Void) {
        let w = SettingsWindow.shared, m = w.model, plain = Modes.shared.style
        func put(_ f: (inout Style) -> Void) { var n = plain; f(&n); Modes.shared.style = n; s.style = n }
        func low() { scrolls(w.window?.contentView).forEach { v in
            guard let d = v.documentView, d.frame.height > v.contentView.bounds.height + 1, v.frame.width > 300 else { return }
            v.contentView.scroll(to: NSPoint(x: 0, y: d.isFlipped ? d.frame.height - v.contentView.bounds.height : 0)); v.reflectScrolledClipView(v.contentView)
        } }
        w.state = s
        for p in Part.shown {
            let name = p.rawValue.lowercased().replacingOccurrences(of: " ", with: "-")
            shot("33-settings-\(name)") { w.open(p) }
            shot("33-settings-\(name)-low") { low() }
        }
        shot("34-look-open") { w.open(.look); m.kind = 1 }
        shot("34-look-notification") { m.kind = 2 }
        for x in Surface.allCases { shot("34-look-\(x)") { m.kind = x == .black ? 0 : 1; put { $0.surface = x } } }
        shot("34-look-oatmeal") { put { $0.surface = .gradient; $0.gradient = Surface.gradients.count - 1 } }
        shot("34-look-own-gradient") { put { $0.surface = .gradient; $0.gradient = Surface.gradients.count; $0.accent = Style.colours.count } }
        shot("35-look-changed") { put { $0.accent = 8; $0.font = 1; $0.ground = 2; $0.size = 115; $0.clockColour = true } }
        put { _ in }
        shot("35-search") { m.kind = 0; m.typed = "color" }
        shot("35-search-nothing") { m.typed = "zebra" }
        shot("35-found") { m.typed = "rain"; m.go(.pops, to: "Rain on its way") }
        shot("35-said") { m.typed = ""; m.say("Weather for Berlin") }
        shot("35-said-bad") { m.say("Allow FaceNotch under Login Items", bad: true) }
        shot("35-small") { w.window?.setContentSize(SettingsWindow.least); w.open(.look) }
        w.close()
    }
    private static func scrolls(_ v: NSView?) -> [NSScrollView] { guard let v else { return [] }; return ((v as? NSScrollView).map { [$0] } ?? []) + v.subviews.flatMap { scrolls($0) } }
}
