import AppKit
import SwiftUI

/// Tests of the settings window and of the looks, and pictures of all of its pages.
enum SettingsChecks {
    /// Every row that the settings inside the notch had up to 4.0. None of them may get lost.
    private static let before: [Part: [String]] = [
        .general: ["Open it by", "Place", "Screen", "Open when I sign in", "Icon in the menu bar", "Look for new versions", "Walkthrough", "Hide in full screen", "Tap on the trackpad when it opens",
                   "⌃⌥ N opens, H hides, K searches, G shows tools", "⌃⌥ V opens what I copied", "⌃⌥ 1 to 9 open a page", "⌃⌥ M mutes the microphone", "⌃⌥ T copies text off the screen", "⌃⌥ R records the screen", "⌃⌥ C picks a color"],
        .look: ["Size", "Color", "Your own color", "Background", "See-through", "Corners", "Animations", "The look as it was at first"],
        .fonts: ["Font", "Hours", "Seconds", "Closed notch in your color", "Date when closed"],
        .closed: ["It shows", "When nothing goes on", "Left", "Middle", "Right", "Bluetooth device while connected", "Weather when nothing goes on", "Mic and camera in use", "Line for timers and downloads", "Time while music plays", "Title of what is playing",
                  "Sound bars follow the real sound", "Own bubble for a second thing", "Slim strip over maximized windows", "Line that follows the song"],
        .pages: ["Opens on", "Lyrics while a song plays", "Search for apps and files", "Weather on the home page", "Weather page", "Music page", "Weather for", "Temperature", "Calendars of this Mac", "Calendar", "Tray: what I copied", "Remember what I copy",
                 "Clicking a copy pastes it", "Tray: files", "Zip, shrink or convert what you drop", "Timer, stopwatch and reminders", "Focus: no pop-ups while it runs", "Tray: note"],
        .controls: ["Recordings have the Mac's sound", "Picked colors are copied as"],
        .ai: ["Discord in the controls", "Discord call beside the notch"],
        .pops: ["Sound of notifications", "Volume", "Bluetooth devices", "Charging and low battery", "Notifications of other apps", "Only in the notch", "Show what notifications say", "Color of the app", "Calendar, 30 minutes before", "Finished downloads", "Rain on its way",
                "Sunrise, 30 minutes before", "Sunset, 30 minutes before", "Dawn, 30 minutes before", "Dusk, 30 minutes before", "Name of a new song", "Caps Lock"],
        .wallpaper: ["Your own picture", "Notch in the colors of the wallpaper", "Rest on battery and in full screen"],
        .face: Edition.face ? ["Unlock with my face", "Stricter photo check", "Faces", "Password of this Mac", "Who tried to get in"] : [],
    ]
    private static let withAI: [Part: [String]] = [
        .general: ["⌃⌥ A asks Claude"], .pages: ["Claude page"], .pops: ["Only those from Claude"],
        .ai: ["Ask Claude in the search box", "Claude API key", "It answers with", "Claude Code", "Answer its requests here", "Claude Code's limits", "Codex", "Sound when one is done", "Glow around its bubble",
              "Color while it works", "Color when it is done", "Color when it needs you", "Color when it fails"],
    ]

    static func run(_ check: (Bool, String) -> Void) {
        rows(check); search(check); order(check); looks(check); newer(check)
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

    /// What came with 4.0: the way to every lesson, the colors of the wallpaper, the music page, ideas and bugs, and the new widgets.
    private static func newer(_ check: (Bool, String) -> Void) {
        SettingsWindow.offer(NotchState())
        let v = view(), l = Lesson.all(Page.allCases)
        let lost = l.filter { l in guard let p = l.part else { return false }; if p != .ideas, !Part.shown.contains(p) { return true }; return l.row.map { !titles(v, p).contains($0) } ?? false }.map(\.title)
        check(lost.isEmpty, "the walkthrough finds every row it points at\(lost.isEmpty ? "" : ", but \(lost)")")
        check(Array(titles(v, .wallpaper).prefix(Scenery.sections.count)) == Array(SettingsView.paperTabs.dropLast(2)) && Set(SettingsView.paperTabs.dropLast(2)) == Set(Scenery.sections), "one row of sections, with every one of the list")

        func picture(_ f: (Int, Int) -> (UInt8, UInt8, UInt8)) -> [UInt8] { var b: [UInt8] = []; for y in 0..<12 { for x in 0..<20 { let c = f(x, y); b += [c.0, c.1, c.2, 255] } }; return b }
        let two = Backdrop.three(picture { x, _ in x < 10 ? (20, 60, 220) : (240, 120, 30) }, 20, 12), gray = Backdrop.three(picture { x, _ in let g = UInt8(x * 12); return (g, g, g) }, 20, 12)
        check(two.count == 3 && two[0].blueComponent > two[0].redComponent && two[1].redComponent > two[1].blueComponent, "the notch takes the two sides of the wallpaper")
        check(gray.count == 3 && gray.allSatisfy { abs($0.redComponent - $0.blueComponent) < 0.02 }, "a gray one gives grays")
        let white = Backdrop.three(picture { x, _ in x < 10 ? (255, 240, 120) : (140, 255, 240) }, 20, 12)
        check(white.allSatisfy { 0.3 * $0.redComponent + 0.59 * $0.greenComponent + 0.11 * $0.blueComponent < 0.56 }, "and none too bright for white words")
        if let d = UserDefaults(suiteName: "paper-\(getpid())") {
            defer { d.removePersistentDomain(forName: "paper-\(getpid())") }
            var s = Style(); s.surface = .liquid; s.gradient = 2; let was = s
            s.takePaper(true, d); let on = s.fromPaper; s.takePaper(false, d)
            check(on && s == was, "switched off, the notch is as it was before")
        }
        check(Looks.ready[0].on({ var s = Style(); s.accent = 1; s.ground = 3; return s }()).accent == 0, "nothing red stays on the black one")

        let next = ComingUp.read("Blue\tNora\nRed\t\n")
        check(next.map(\.title) == ["Blue", "Red"] && next[0].artist == "Nora" && ComingUp.read("").isEmpty, "reads the next songs")
        let p = Played(nil); for i in 0..<15 { p.add(Track(title: "Song \(i % 14)", artist: "A", app: "", playing: true, length: 200, at: 20), nil) }
        check(p.list.count == Played.most && p.list.first?.title == "Song 0" && Set(p.list.map(\.id)).count == p.list.count, "remembers the last songs, each once")
        check(Played.link(Heard(title: "A & B", artist: "C", app: "com.spotify.client"))?.absoluteString == "spotify:search:A%20%26%20B%20C" && Played.link(Heard(title: "A", artist: "", app: "x")) == nil, "finds a song again in its app")

        let u = Feedback.gitHub(1, "It's & broken\nHere"), q = u.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false)?.queryItems } ?? []
        check(u?.host == "github.com" && q.first?.value == "Bug: It's & broken" && q.last?.value?.contains("Here") == true && q.last?.value?.contains(NSUserName()) == false, "a bug goes to GitHub with its words, and nobody's name")
        check(String(decoding: Feedback.body(0, "a&b=c"), as: UTF8.self).contains("=a%26b%3Dc&"), "and into the form as it was written")
        check(Uninstall.goes.count == 4 && Uninstall.isInstaller("FaceNotch-Mac.dmg") && Uninstall.isInstaller("FaceNotch-Mac-NoAI (1).dmg") && !Uninstall.isInstaller("Other.dmg") && !Uninstall.isInstaller("FaceNotch-Mac.zip"), "says what goes, and only our own installers do")

        var w = DeskWidget(.world); w.zones = ["Asia/Tokyo", "nowhere", "Europe/London"]; w.title = String(repeating: "a", count: 90)
        check(w.sound.zones == ["Asia/Tokyo", "Europe/London"] && w.sound.title?.count == 40, "a widget only keeps what it knows")
        check(Towns.all.allSatisfy { TimeZone(identifier: $0) != nil } && Towns.first.allSatisfy(Towns.all.contains), "every town has its time")
        if let a = TimeZone(identifier: "UTC"), let b = TimeZone(identifier: "Asia/Kolkata") { check(Towns.off(b, Date(), from: a) == "+5:30 h" && Towns.off(a, Date(), from: b) == "\u{2212}5:30 h" && Towns.off(a, Date(), from: a) == "Same time", "how far away a town is") }
        let day = Date(timeIntervalSince1970: 1_798_243_200); var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: "UTC") ?? .current
        check(Countdowns.days(day.addingTimeInterval(86_400 * 3 + 100), day, c) == 3 && Countdowns.days(day, day, c) == 0 && Countdowns.days(Countdowns.newYear(day, c), day, c) == 6, "counts the days")
        check(Speeds.words(1_500_000) == "1.5 MB/s" && Speeds.words(42_300) == "42 KB/s", "how fast the network is")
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
        // With the weather and a song above it, which makes it as tall as it gets.
        let macs: [(Int, Int, Int)] = [(1280, 800, 24), (1440, 900, 24), (1470, 956, 37), (1512, 982, 37), (1728, 1117, 37), (1920, 1080, 24), (2560, 1440, 24)]
        let clear = Looks.ready.allSatisfy { o in
            let z = NSHostingView(rootView: DeskClock(desk: o.desk, now: Date(), hours: 1, above: ["72\u{B0} Clear", "Paper Boats"]).padding(30)).fittingSize
            return macs.allSatisfy { w, h, top in
                let f = CGRect(x: 0, y: 0, width: w, height: h), r = DeskPanel.place(z, f, x: o.desk.x, y: o.desk.y, top: CGFloat(top))
                return r.minX >= 0 && r.maxX <= f.maxX && r.minY >= 0 && r.maxY <= f.maxY - CGFloat(top)
            }
        }
        check(clear, "no ready look puts its clock under the menu bar or the notch")
        var s = Style(); s.accent = 3; s.font = 2; s.row = ["home"]
        let n = Looks.ready[1].on(s)
        check(Style.weatherIn(["home", "music", "controls", "timer", "calendar"]) == ["home", "music", "controls", "weather", "calendar"] && Style.weatherIn(["home", "weather", "timer"]) == ["home", "weather"], "the weather takes the timer's place in the row")
        check(Style.tidied(["home", "music", "controls", "weather", "tray", "calendar"]) == Style().row && Style.tidied(["home", "search", "timer"]) == ["home", "music", "search", "controls", "tray", "calendar", "weather"], "six tabs, and an order of one's own stays")
        check(n.surface == .liquid && n.accent == 7 && n.font == 2 && n.row == ["home"], "a look changes nothing else")
        var d = Desk(); d.screen = 2; d.weather = 1
        let e = Looks.ready[1].on(d)
        check(e.on && e.kind == 1 && e.screen == 2 && e.weather == 1, "nor where the clock is shown")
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
