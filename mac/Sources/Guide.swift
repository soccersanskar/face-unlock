import SwiftUI

/// One short step of the walkthrough: where it is, and what to know about it. The words are the same as on Windows.
struct Lesson: Equatable {
    var title: String, words: String, symbol: String
    /// The part is the subject of the settings it's about, which open from there.
    var page = Page.home, part: Part?
    /// What to point at on the page, by the name it has there, and the row of the settings.
    var aim: String?, row: String?
    /// The version it came in, for what's new after an update.
    var since = "1.0"

    /// Everything this edition has, without the tabs that are switched off.
    static func all(_ tabs: [Page]) -> [Lesson] {
        guard Edition.notch else { return face }
        var l = [
            Lesson(title: "This is your notch", words: "Point at the top of the screen and it opens. Move away and it closes.", symbol: "cursorarrow.rays"),
            Lesson(title: "Everything has a tab", words: "Point at a picture above to see its name. Click it to go there.", symbol: "hand.point.up.left", aim: "tabs"),
            Lesson(title: "Your music", words: "A new page: cover, lyrics, buttons and the songs from before.", symbol: "music.note", page: .music, aim: "song", since: "4.1"),
            Lesson(title: "Controls", words: "Under Tools are more buttons. Edit chooses which ones, and This Mac shows how it's doing.", symbol: "slider.horizontal.3", page: .controls, aim: "knobs", since: "3.0"),
            Lesson(title: "New controls", words: "Pull the thick sliders for brightness and volume. Hold the volume for each app.", symbol: "slider.vertical.3", page: .controls, aim: "sliders", since: "4.0"),
            Lesson(title: "Calmer while nothing goes on", words: "Only the time now. The date and the battery can come back, in the settings.", symbol: "clock", part: .notch, row: "Weather when nothing goes on", since: "3.3"),
            Lesson(title: "Rain and the sun at a glance", words: "When rain comes, or when the sun rises or sets next.", symbol: "sunset", page: .home, aim: "sky", since: "3.3"),
            Lesson(title: "Your Discord call, right here", words: "In a call it's beside the notch, and here with mute and deafen.", symbol: "headphones", page: .home, aim: "call", since: "3.2"),
            Lesson(title: "Discord, easier to find", words: "It has a row under Controls, and opens from there too.", symbol: "headphones", page: .controls, aim: "discord", since: "3.4"),
            Lesson(title: "Search", words: "Type an app, a file or a sum.", symbol: "magnifyingglass", page: .search, aim: "box"),
        ]
        l.append(Lesson(title: "Your own pointer", words: "A new page, Cursor: pointer styles, your own picture and click effects.", symbol: "cursorarrow", part: .cursor, row: "Click effect", since: "4.4"))
        l.append(Lesson(title: "Discord calls show here", words: "With notifications on, click the card to open Discord.", symbol: "phone.fill", part: .pops, row: "Only in the notch", since: "4.3"))
        l.append(Lesson(title: "All your apps, sorted", words: "Before you type, every app is there below, under headings.", symbol: "square.grid.2x2", page: .search, aim: "apps", since: "4.3"))
        if Edition.ai { l.append(Lesson(title: "Ask Claude", words: "Type a question in the same box. It needs an API key.", symbol: "sparkle", page: .search, aim: "box")) }
        l += [
            Lesson(title: "The tray", words: "What you copied, your files and a note, together in one tab.", symbol: "tray", page: .copies, aim: "parts", since: "3.0"),
            Lesson(title: "Send to your phone", words: "Drop files on the notch, choose Phone and scan the code.", symbol: "iphone", page: .shelf, aim: "files", since: "3.0"),
            Lesson(title: "Widgets for your desktop", words: "Click one, or drag it out. On the desktop, drag a widget back onto Settings, or click it and press Delete, to remove it.", symbol: "square.grid.2x2", part: .widgets, row: "Add a widget", since: "4.1"),
            Lesson(title: "Stocks on your desktop", words: "A widget for the prices you pick. It needs a free key of your own.", symbol: "chart.line.uptrend.xyaxis", part: .widgets, row: "Add a widget", since: "4.3"),
            Lesson(title: "A clock on your desktop", words: "Four styles, with your weather and music. Click it and press Delete to remove it.", symbol: "clock", part: .widgets, row: "Clock on the desktop", since: "4.0"),
            Lesson(title: "New wallpapers", words: "Pick a kind and click a picture. The notch can take its colors.", symbol: "photo", part: .wallpaper, since: "3.4"),
            Lesson(title: "Animated wallpapers", words: "Videos, in the first sections. Point to preview, click to use.", symbol: "sparkles", part: .wallpaper, row: "Animated", since: "4.1"),
            Lesson(title: "Leaf through them all", words: "Under All, every wallpaper is in one row. Click one to use it.", symbol: "rectangle.stack", part: .wallpaper, row: "Browse", since: "4.1"),
            Lesson(title: "Match the wallpaper", words: "Colors, letters and corners can follow your picture.", symbol: "eyedropper", part: .wallpaper, row: "Match the wallpaper", since: "4.1"),
            Lesson(title: "Your own looks", words: "Save this look, and put it back on with one click.", symbol: "wand.and.stars", part: .look, row: "Save this look", since: "4.0"),
            Lesson(title: "Timer and reminders", words: "Write \u{201C}call home at 5\u{201D} and it reminds you.", symbol: "timer", page: .timer, aim: "box"),
            Lesson(title: "Google Calendar", words: Google.own == nil ? "Choose Connect, and your next meeting shows here." : "Sign in with Google, and your next meeting shows here.", symbol: "calendar", page: .calendar, aim: "connect", since: Google.own == nil ? "2.0" : "2.3"),
            Lesson(title: "Reminded in time", words: "30 minutes before an event, and when your calendar says so.", symbol: "bell", page: .calendar, since: "3.3"),
            Lesson(title: "Only in the notch", words: Typist.allowed ? "Notifications show here, not at the side. You can change that." : "Notifications can show here, not at the side. Switch it on.", symbol: "bell.badge", part: .pops, row: "Only in the notch", since: "4.0"),
            Lesson(title: "Notifications that light up", words: "Bigger, livelier, and in the color of the app they're from.", symbol: "sparkles", since: "4.0"),
            Lesson(title: "Mail in the notch", words: "Who it's from and the subject. Adding an account is optional.", symbol: "envelope", part: .pops, row: "Add account", since: "4.1.2"),
            Lesson(title: "Before the sun sets", words: "A heads-up 30 minutes before sunrise and sunset.", symbol: "sunset", part: .pops, row: "Sunrise and sunset", since: "3.3"),
            Lesson(title: "Weather", words: "The next hours and days for your town.", symbol: "cloud.sun", page: .weather),
            Lesson(title: "Claude Code and Codex", words: "See what they're doing, and answer their requests here.", symbol: "sparkle", page: .claude),
            Lesson(title: "An orange dot", words: "In the closed notch, while an app uses your microphone or camera.", symbol: "circle.fill", since: "2.0"),
            Lesson(title: "Make it yours", words: "Colors, shape, fonts and the clock. Save a look you like.", symbol: "paintpalette", part: .look),
            Lesson(title: "Seven surfaces", words: "Black, graphite, frosted, liquid glass, gradients, your music or your wallpaper.", symbol: "circle.lefthalf.filled", part: .look, row: "Surface", since: "4.0"),
            Lesson(title: "A window for the settings", words: "Everything in one place, with a search at the top.", symbol: "gearshape", part: .general, since: "4.0"),
            Lesson(title: "A dock of our own", words: "Eight designs. Switch it on and Apple's Dock hides until you switch it off.", symbol: "dock.rectangle", part: .dock, since: "4.0"),
            Lesson(title: "More for the dock", words: "Ready-made styles, a side bar, a large clock and your Mac's numbers.", symbol: "dock.arrow.down.rectangle", part: .dock, since: "4.1"),
            Lesson(title: "Small tools", words: "Calculator, voice notes, speed test, slideshow and to-do, under More.", symbol: "square.grid.3x3", part: .notch, row: "Tools under More, with search", since: "4.1"),
            Lesson(title: "Volume at the side", words: "Volume and brightness can show at the screen edge. Switch it on.", symbol: "speaker.wave.2", part: .notch, row: "Volume and brightness at the screen edge", since: "4.1"),
            Lesson(title: "Left, middle or right", words: "Put it where you like. At a side, it makes way when you use the menu bar.", symbol: "arrow.left.and.right", part: .general, row: "Place", since: "2.2"),
            Lesson(title: "A slim strip", words: "The closed notch can shrink while a window fills the screen.", symbol: "minus", part: .notch, row: "Slim strip over maximized windows", since: "2.2"),
            Lesson(title: "More than one screen", words: "Choose the main one, the second, all of them, or the one with the pointer.", symbol: "display.2", part: .general, row: "Screen", since: "2.0"),
            Lesson(title: "From screen to screen", words: "With Follow pointer, the notch slides over to where you are.", symbol: "arrow.right", part: .general, row: "Screen", since: "2.2"),
            Lesson(title: "Everything moves now", words: "What changes fades, rolls or slides into place, on every page.", symbol: "arrow.triangle.2.circlepath", since: "2.2"),
            Lesson(title: "Faster", words: "It opens right away, and needs far less power while music plays.", symbol: "bolt", since: "2.2"),
            Lesson(title: "New versions find you", words: "It looks for one every few hours and after you unlock. You choose when.", symbol: "arrow.down.circle", part: .general, row: "Look for new versions", since: "2.4"),
        ]
        l.append(Lesson(title: "Say it", words: "Press the mic and say \u{201C}pause the music\u{201D} or \u{201C}set a timer for 5 minutes\u{201D}.", symbol: "mic", part: .notch, row: "Voice commands", since: "4.2"))
        l.append(Lesson(title: "Clear glass", words: "With Glass picked, choose Clear as its color to see right through it.", symbol: "square.dashed", part: .look, row: "Surface", since: "4.3.1"))
        l.append(Lesson(title: "Need wallpapers?", words: "A button under Wallpaper opens DesktopHut.", symbol: "photo.on.rectangle", part: .wallpaper, row: "Need wallpapers?", since: "4.3.1"))
        if Edition.face { l.append(Lesson(title: "Lock an app", words: "Pick apps that only open for your face, such as your chats or your mail.", symbol: "lock.rectangle", part: .face, row: "Locked apps", since: "4.3")) }
        l.append(Lesson(title: "Tell us what you think", words: "Write an idea or a bug right there. You don't need an account.", symbol: "bubble.left", part: .about, row: "Suggestions and bugs", since: "4.0"))
        if Edition.face { l.append(Lesson(title: "Your face opens this Mac", words: "Lock it, look at the camera, and it opens. Faces, password and a test are on this page.", symbol: "lock.fill", part: .face, row: "Lock now and try it")) }
        if Edition.face { l.append(Lesson(title: "A new face scan", words: "Adding a face fills a ring as you turn your head.", symbol: "lock.fill", part: .face, row: "Faces", since: "4.1")) }
        l.append(Lesson(title: "See this again", words: "Walkthrough and What's new are in the settings, under About.", symbol: "arrow.counterclockwise", part: .about, row: "Walkthrough", since: "2.1"))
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
        Lesson(title: "A new face scan", words: "Adding a face fills a ring as you turn your head.", symbol: "lock.fill", since: "4.1"),
        Lesson(title: "Lock an app", words: "Pick apps that only open for your face, such as your chats or your mail.", symbol: "lock.rectangle", since: "4.3"),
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
    static let height: CGFloat = 128
    /// First the tab, a moment later the thing itself. For the settings it's the gear.
    var step = 0
    var aims: [String] {
        let l = lesson
        if l.part != nil { return ["gear"] }
        let own = l.aim
        if l.page == .home { return own.map { [$0] } ?? [] }
        return step == 0 ? ["tab " + l.page.tab.rawValue] : own.map { [$0] } ?? ["tab " + l.page.tab.rawValue]
    }
    /// Where it is, in words.
    var place: String? {
        let l = lesson
        if let p = l.part { return "Settings, " + p.name }
        guard l.page != .home else { return nil }
        return l.page.tab.name
    }
}

/// Things that the walkthrough can point at. Only the one that's asked for says where it is.
private struct AimsKey: EnvironmentKey { static let defaultValue: [String] = [] }
extension EnvironmentValues { var aims: [String] { get { self[AimsKey.self] } set { self[AimsKey.self] = newValue } } }
struct AimSpots: PreferenceKey {
    static let defaultValue: [Anchor<CGRect>] = []
    static func reduce(value: inout [Anchor<CGRect>], nextValue: () -> [Anchor<CGRect>]) { value += nextValue() }
}
private struct Aimed: ViewModifier {
    var names: [String]
    @Environment(\.aims) private var aims
    func body(content: Content) -> some View { content.transformAnchorPreference(key: AimSpots.self, value: .bounds) { l, a in if names.contains(where: aims.contains) { l.append(a) } } }
}
extension View { func aim(_ names: String...) -> some View { modifier(Aimed(names: names)) } }

/// Everything else goes a little darker, and a ring around the thing breathes.
struct AimRing: View {
    /// A copy of the size of the page, and the place of the thing on it.
    var at: CGRect?
    @State private var wide = false
    var body: some View {
        ZStack(alignment: .topLeading) {
            if let r = at?.insetBy(dx: -5, dy: -5) {
                let corner = min(r.height / 2, 20)
                Rectangle().fill(.black.opacity(0.5))
                    .overlay(alignment: .topLeading) { RoundedRectangle(cornerRadius: corner, style: .continuous).frame(width: r.width, height: r.height).offset(x: r.minX, y: r.minY).blendMode(.destinationOut) }
                    .compositingGroup().transition(.opacity)
                RoundedRectangle(cornerRadius: corner, style: .continuous).strokeBorder(.white, lineWidth: 2).frame(width: r.width, height: r.height).offset(x: r.minX, y: r.minY).transition(.opacity)
                RoundedRectangle(cornerRadius: corner + 6, style: .continuous).strokeBorder(.white.opacity(wide ? 0 : 0.6), lineWidth: 2)
                    .frame(width: r.width + (wide ? 16 : 0), height: r.height + (wide ? 16 : 0)).offset(x: r.minX - (wide ? 8 : 0), y: r.minY - (wide ? 8 : 0)).transition(.opacity)
                    .onAppear { if Animation.flows, !Alive.flat { withAnimation(.easeOut(duration: 1.3).repeatForever(autoreverses: false)) { wide = true } } }
                    .onDisappear { wide = false }
            }
        }.animation(.open, value: at).allowsHitTesting(false).accessibilityHidden(true)
    }
}

extension NotchState {
    /// What's new since the version that was there before.
    var news: [Lesson] { Lesson.fresh(tabs, after: Prefs.since) }
    func walk(_ l: [Lesson]) {
        guard !l.isEmpty else { return }
        turn(Guide(lessons: l))
    }
    func onward() { if var g = guide { if g.last { endGuide() } else { g.at += 1; g.step = 0; turn(g) } } }
    func endGuide() { withAnimation(.open) { guide = nil; named = nil; page = .home } }

    private func turn(_ g: Guide) {
        let l = g.lesson
        if l.page == .controls { controlPart = l.aim == "knobs" ? 1 : 0 }
        withAnimation(.open) { named = nil; guide = g; page = l.page }
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { [weak self] in if self?.guide == g { withAnimation(.open) { self?.guide?.step = 1 } } }
        // The names of the tabs slide out one after the other, as if somebody pointed at them.
        guard l.title == "Everything has a tab" else { return }
        for (i, p) in (tabs.map { Optional($0) } + [nil]).enumerated() {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.7 + 0.55 * Double(i)) { [weak self] in
                guard let self, self.guide?.at == g.at else { return }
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
            let at = guide.place
            HStack(spacing: 12) {
                Glyph(name: l.symbol, size: 15, weight: .medium).foregroundStyle(l.symbol == "circle.fill" ? Color.sensor : .white).scaleEffect(l.symbol == "circle.fill" ? 0.6 : 1)
                    .frame(width: 34, height: 34).background(Circle().fill(.white.opacity(0.12)))
                VStack(alignment: .leading, spacing: 2) {
                    HStack(spacing: 7) {
                        Text(l.title).font(.system(size: 14, weight: .semibold)).layoutPriority(1)
                        if let at { Text(at).font(.system(size: 11, weight: .medium)).foregroundStyle(.white.opacity(0.75)).padding(.horizontal, 7).frame(height: 17).background(Capsule().fill(.white.opacity(0.12))) }
                    }
                    Text(l.words).font(.system(size: 12)).foregroundStyle(Color.dim).lineLimit(2).minimumScaleFactor(0.9).fixedSize(horizontal: false, vertical: true)
                }.lineLimit(1)
                Spacer(minLength: 0)
                if let p = l.part { Button { SettingsWindow.shared.open(p); if let r = l.row { SettingsWindow.shared.model.go(p, to: r) } } label: { Text("Show").font(.system(size: 12, weight: .semibold)).padding(.horizontal, 14).frame(height: 28).background(Capsule().fill(.white.opacity(0.13))) }.buttonStyle(Press()) }
            }.frame(height: 56).id(guide.at).transition(.blurReplace).padding(.top, 12)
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
                Text((lessons.filter { $0.part == .widgets } + lessons.filter { $0.part != .widgets }).prefix(3).map(\.title).joined(separator: ", ")).font(.system(size: 12)).foregroundStyle(Color.dim).lineLimit(1)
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
