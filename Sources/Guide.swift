import SwiftUI

/// One short step of the walkthrough: where it is, and what to know about it. The words are the same as on Windows.
struct Lesson: Equatable {
    var title: String, words: String, symbol: String
    /// The part is the subject of the settings it's about, which open from there.
    var page = Page.home, part: Part?, deskPart: Int?
    /// The version it came in, for what's new after an update.
    var since = "1.0"

    /// Everything this edition has, without the tabs that are switched off.
    static func all(_ tabs: [Page]) -> [Lesson] {
        guard Edition.notch else { return face }
        var l = [
            Lesson(title: "This is your notch", words: "Point at the top of the screen and it opens. Move away and it closes.", symbol: "cursorarrow.rays"),
            Lesson(title: "Everything has a tab", words: "Point at a picture above to see its name. Click it to go there.", symbol: "hand.point.up.left"),
            Lesson(title: "Controls", words: "Click a round button to switch it, its name to open it. Edit chooses the buttons.", symbol: "slider.horizontal.3", page: .controls, since: "3.0"),
            Lesson(title: "New controls", words: "Pull the tall sliders for volume and brightness. Hold the volume for each app.", symbol: "slider.vertical.3", page: .controls, since: "4.0"),
            Lesson(title: "Calmer while nothing goes on", words: "Only the time now. The date and the battery can come back, in the settings.", symbol: "clock", part: .closed, since: "3.3"),
            Lesson(title: "Rain and the sun at a glance", words: "When rain comes, or when the sun rises or sets next.", symbol: "sunset", page: .home, since: "3.3"),
            Lesson(title: "Your Discord call, right here", words: "In a call it's beside the notch, and here with mute and deafen.", symbol: "headphones", page: .home, since: "3.2"),
            Lesson(title: "Discord, easier to find", words: "It has a row under Controls, and opens from there too.", symbol: "headphones", page: .controls, since: "3.4"),
            Lesson(title: "Search", words: "Type an app, a file or a sum.", symbol: "magnifyingglass", page: .search),
        ]
        if Edition.ai { l.append(Lesson(title: "Ask Claude", words: "Type a question in the same box. It needs an API key.", symbol: "sparkle", page: .search)) }
        l += [
            Lesson(title: "The tray", words: "What you copied, your files and a note, together in one tab.", symbol: "tray", page: .copies, since: "3.0"),
            Lesson(title: "Send to your phone", words: "Drop files on the notch, choose Phone and scan the code.", symbol: "iphone", page: .shelf, since: "3.0"),
            Lesson(title: "Widgets for your desktop", words: "Drag one onto the desktop: weather, calendar, music, batteries and more.", symbol: "square.grid.2x2", page: .desktop, deskPart: 0, since: "4.0"),
            Lesson(title: "A clock on your desktop", words: "Four styles. Choose its place, size and color.", symbol: "clock", page: .desktop, deskPart: 1, since: "3.0"),
            Lesson(title: "Clock on the screens you choose", words: "With two or more: the main one, another one, or all of them.", symbol: "display.2", page: .desktop, deskPart: 1, since: "3.1"),
            Lesson(title: "New wallpapers", words: "Nine kinds with nine pictures each. Open a card and pick one.", symbol: "photo", page: .desktop, deskPart: 2, since: "3.4"),
            Lesson(title: "Wallpapers that move", words: "Rain, snow, stars, or a video of your own. They rest on battery.", symbol: "sparkles", page: .desktop, deskPart: 3, since: "4.0"),
            Lesson(title: "Looks", words: "One click changes the notch, the clock and the wallpaper. Save your own.", symbol: "wand.and.stars", page: .desktop, deskPart: 4, since: "4.0"),
            Lesson(title: "Timer and reminders", words: "Write \u{201C}call home at 5\u{201D} and it reminds you.", symbol: "timer", page: .timer),
            Lesson(title: "Google Calendar", words: Google.own == nil ? "Choose Connect, and your next meeting shows here." : "Sign in with Google, and your next meeting shows here.", symbol: "calendar", page: .calendar, since: Google.own == nil ? "2.0" : "2.3"),
            Lesson(title: "Reminded in time", words: "30 minutes before an event, and when your calendar says so.", symbol: "bell", page: .calendar, since: "3.3"),
            Lesson(title: "Only in the notch", words: Typist.allowed ? "Notifications show here, not at the side. You can change that." : "Notifications can show here, not at the side. Switch it on.", symbol: "bell.badge", part: .pops, since: "4.0"),
            Lesson(title: "Notifications that light up", words: "Bigger, livelier, and in the color of the app they're from.", symbol: "sparkles", since: "4.0"),
            Lesson(title: "Before the sun sets", words: "A heads-up 30 minutes before. Dawn and dusk can be added.", symbol: "sunset", part: .pops, since: "3.3"),
            Lesson(title: "Weather", words: "The next hours and days for your town.", symbol: "cloud.sun", page: .weather),
            Lesson(title: "Claude Code and Codex", words: "See what they're doing, and answer their requests here.", symbol: "sparkle", page: .claude),
            Lesson(title: "An orange dot", words: "It shows while an app uses your microphone or camera.", symbol: "circle.fill", since: "2.0"),
            Lesson(title: "Make it yours", words: "Colors, fonts, what the closed notch shows and which tabs there are.", symbol: "paintpalette", part: .look),
            Lesson(title: "Six surfaces", words: "Black, graphite, frosted, liquid glass, gradients, or the colors of your music.", symbol: "circle.lefthalf.filled", part: .look, since: "4.0"),
            Lesson(title: "A window for the settings", words: "Everything in one place, with a search at the top.", symbol: "gearshape", part: .general, since: "4.0"),
            Lesson(title: "A dock of our own", words: "It's off until you switch it on. Then Apple's Dock hides, and comes back after.", symbol: "dock.rectangle", part: .dock, since: "4.0"),
            Lesson(title: "Left, middle or right", words: "Put it where you like. At a side, it makes way when you use the menu bar.", symbol: "arrow.left.and.right", part: .general, since: "2.2"),
            Lesson(title: "A slim strip", words: "The closed notch can shrink while a window fills the screen.", symbol: "minus", part: .closed, since: "2.2"),
            Lesson(title: "More than one screen", words: "Choose the main one, the second, all of them, or the one with the pointer.", symbol: "display.2", part: .general, since: "2.0"),
            Lesson(title: "From screen to screen", words: "With Follow pointer, the notch slides over to where you are.", symbol: "arrow.right", part: .general, since: "2.2"),
            Lesson(title: "Everything moves now", words: "What changes fades, rolls or slides into place, on every page.", symbol: "arrow.triangle.2.circlepath", since: "2.2"),
            Lesson(title: "Faster", words: "It opens right away, and needs far less power while music plays.", symbol: "bolt", since: "2.2"),
            Lesson(title: "New versions find you", words: "It looks for one every few hours and after you unlock. You choose when.", symbol: "arrow.down.circle", part: .general, since: "2.4"),
        ]
        if Edition.face { l.append(Lesson(title: "Your face opens this Mac", words: "Lock it, look at the camera, and it opens.", symbol: "face.smiling")) }
        l.append(Lesson(title: "See this again", words: "Walkthrough and What's new are in the settings, under General.", symbol: "arrow.counterclockwise", part: .general, since: "2.1"))
        return l.filter { $0.page == .home || tabs.contains($0.page.tab) }
    }
    /// The edition without a notch shows these in its window.
    private static let face = [
        Lesson(title: "Lock it and look", words: "Lock your Mac, look at the camera, and it opens. There's nothing to press.", symbol: "lock.open"),
        Lesson(title: "More than one face", words: "Up to five people can open this Mac. Choose Add a face.", symbol: "person.2"),
        Lesson(title: "Who tried to get in", words: "When someone else tries, you find their picture here. It never leaves this Mac.", symbol: "eye"),
        Lesson(title: "Stricter photo check", words: "It's harder to fool with a picture, but slower in poor light. You can switch it on any time.", symbol: "checkmark.shield"),
        Lesson(title: "After a restart", words: "macOS always asks for your password the first time. From then on, your face is enough.", symbol: "power"),
        Lesson(title: "New versions find you", words: "It looks for one every few hours and after you unlock. You choose when.", symbol: "arrow.down.circle", since: "2.4"),
        Lesson(title: "See this again", words: "Walkthrough and What's new are at the bottom of this window.", symbol: "arrow.counterclockwise", since: "2.1"),
    ]
    /// Only what came after a version.
    static func fresh(_ tabs: [Page], after v: String) -> [Lesson] { all(tabs).filter { Release.newer($0.since, than: v) } }

    /// The version that was there before this one, once after each update. Up to 2.0 nothing wrote it down.
    static func before(_ now: String, known: String?, used: Bool) -> String? {
        guard used else { return nil }
        let k = known ?? "1.5"
        return Release.newer(now, than: k) ? k : nil
    }
}

/// A walk through some of them, below the page they're about.
struct Guide: Equatable {
    var lessons: [Lesson], at = 0
    var lesson: Lesson { lessons[at] }
    var last: Bool { at == lessons.count - 1 }
    static let height: CGFloat = 112
}

extension NotchState {
    /// What's new since the version that was there before.
    var news: [Lesson] { Lesson.fresh(tabs, after: Prefs.since) }
    func walk(_ l: [Lesson]) {
        guard !l.isEmpty else { return }
        turn(Guide(lessons: l))
    }
    func onward() { if var g = guide { if g.last { endGuide() } else { g.at += 1; turn(g) } } }
    func endGuide() { withAnimation(.open) { guide = nil; named = nil; page = .home } }

    private func turn(_ g: Guide) {
        let l = g.lesson
        withAnimation(.open) { named = nil; guide = g; if let d = l.deskPart { deskPart = d }; page = l.page }
        // The names of the tabs slide out one after the other, as if somebody pointed at them.
        guard l.title == "Everything has a tab" else { return }
        for (i, p) in (tabs.map { Optional($0) } + [nil]).enumerated() {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.7 + 0.55 * Double(i)) { [weak self] in
                guard let self, self.guide == g else { return }
                withAnimation(.small) { self.named = p }
            }
        }
    }
}

/// What the open page is for: a title, one line, and the way on.
struct GuideBar: View {
    @ObservedObject var state: NotchState
    var guide: Guide
    var body: some View {
        let l = guide.lesson
        VStack(spacing: 0) {
            Rectangle().fill(.white.opacity(0.1)).frame(height: 1)
            HStack(spacing: 12) {
                Glyph(name: l.symbol, size: 15, weight: .medium).foregroundStyle(l.symbol == "circle.fill" ? Color.sensor : .white).scaleEffect(l.symbol == "circle.fill" ? 0.6 : 1)
                    .frame(width: 34, height: 34).background(Circle().fill(.white.opacity(0.12)))
                VStack(alignment: .leading, spacing: 2) {
                    Text(l.title).font(.system(size: 14, weight: .semibold))
                    Text(l.words).font(.system(size: 12)).foregroundStyle(Color.dim).minimumScaleFactor(0.85)
                }.lineLimit(1)
                Spacer(minLength: 0)
                if let p = l.part { Button { SettingsWindow.shared.open(p) } label: { Text("Show").font(.system(size: 12, weight: .semibold)).padding(.horizontal, 14).frame(height: 28).background(Capsule().fill(.white.opacity(0.13))) }.buttonStyle(Press()) }
            }.frame(height: 40).id(guide.at).transition(.blurReplace).padding(.top, 12)
            ZStack {
                Dots(count: guide.lessons.count, at: guide.at)
                HStack {
                    Button { state.endGuide() } label: { Text("Skip").font(.system(size: 12, weight: .semibold)).foregroundStyle(Color.dim).padding(.trailing, 14).frame(height: 28).contentShape(Rectangle()) }.buttonStyle(Press()).opacity(guide.last ? 0 : 1).disabled(guide.last)
                    Spacer()
                    Button { state.onward() } label: { Text(guide.last ? "Done" : "Next").contentTransition(.opacity).font(.system(size: 12, weight: .semibold)).foregroundStyle(.black).padding(.horizontal, 18).frame(height: 28).background(Capsule().fill(.white)) }.buttonStyle(Press())
                }
            }.padding(.top, 10)
        }
        .padding(.horizontal, 24).frame(height: Guide.height, alignment: .top).fontDesign(nil).fontWidth(nil)
    }
}

struct Dots: View {
    var count: Int, at: Int
    /// More dots than this would reach the buttons beside them. Then it's a bar that fills up.
    static let most = 14
    var body: some View {
        Group {
            if count > Self.most {
                let wide = 132.0
                Capsule().fill(.white.opacity(0.2)).frame(width: wide, height: 4).overlay(alignment: .leading) { Capsule().fill(.white.opacity(0.95)).frame(width: max(8, wide * Double(at + 1) / Double(count)), height: 4) }
            } else { dots }
        }.animation(.small, value: at).accessibilityElement().accessibilityLabel("\(at + 1) of \(count)")
    }
    private var dots: some View {
        HStack(spacing: 5) { ForEach(0..<count, id: \.self) { i in Capsule().fill(.white.opacity(i == at ? 0.95 : 0.25)).frame(width: i == at ? 14 : 5, height: 5) } }
    }
}

/// Once after an update. Nothing happens if it's left alone.
struct NewsPage: View {
    var lessons: [Lesson]
    var show: () -> Void, later: () -> Void
    static let height: CGFloat = 142
    var body: some View {
        HStack(alignment: .top, spacing: 16) {
            Badge()
            VStack(alignment: .leading, spacing: 4) {
                HStack(spacing: 8) { Text("Updated to FaceNotch \(Updates.mine)").font(.system(size: 17, weight: .semibold)); BetaTag() }
                Text((lessons.filter { $0.page == .desktop } + lessons.filter { $0.page != .desktop }).prefix(3).map(\.title).joined(separator: ", ")).font(.system(size: 12)).foregroundStyle(Color.dim).lineLimit(1)
                Spacer(minLength: 0)
                HStack(spacing: 8) {
                    Spacer(minLength: 0)
                    pill("Not now", false, later); pill("See what's new", true, show)
                }.frame(height: 30)
            }
        }
    }
    private func pill(_ t: String, _ strong: Bool, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 12, weight: .semibold)).foregroundStyle(strong ? Color.black : .white).padding(.horizontal, 16).frame(height: 30).background(Capsule().fill(strong ? Color.white : .white.opacity(0.13))) }.buttonStyle(Press())
    }
}
