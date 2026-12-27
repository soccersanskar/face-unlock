import AppKit
import Combine
import SwiftUI

/// The clock on the desktop, as it was chosen.
struct Desk: Codable, Equatable {
    static let kinds = ["Day", "Time", "Stacked", "Dial"], tints: [Color] = [.white, .black] + Style.colours.dropFirst()
    /// The nine spots, as parts of the screen, row by row.
    static let spots: [CGPoint] = [0.2, 0.5, 0.8].flatMap { y in [0.2, 0.5, 0.8].map { CGPoint(x: $0, y: y) } }
    var on = false, kind = 0, tint = 0
    /// Where the weather and what's playing stand: 0 nowhere, 1 above the clock, 2 below it.
    static let sides = ["Off", "Above", "Below"]
    var weather = 0, song = 0
    /// Any other color, as red, green and blue in one number, for when `tint` is past the list.
    var own = 0xFFC98A
    /// Which screen shows it: 1 is the main one, 2 the second and so on, 0 is all of them.
    var screen = 0
    /// In percent.
    var size = 100
    /// 0 is the clock's own letters, after that Letters.names.
    var font = 0
    /// Which lines it has. The weekday and the time are only for the style Day.
    var date = true, weekday = true, time = true
    /// Where its middle is, as parts of the screen, so it fits every one.
    var x = 0.5, y = 0.34

    static var kept: Desk {
        get { UserDefaults.standard.data(forKey: "desk").flatMap { try? JSONDecoder().decode(Desk.self, from: $0) } ?? Desk() }
        set { UserDefaults.standard.set(try? JSONEncoder().encode(newValue), forKey: "desk") }
    }
    /// Where the clock goes with so many screens. If the chosen one is gone, it's on the main one until it's back.
    func shown(_ count: Int) -> Range<Int> { screen == 0 ? 0..<count : count == 0 ? 0..<0 : screen <= count ? screen - 1..<screen : 0..<1 }
    /// The buttons for it, for two screens or more. The last one is all of them.
    static func places(_ count: Int) -> [String] { ["Main"] + (count < 3 ? ["Second"] : (2...count).map(String.init)) + ["All"] }
    var spot: Int? { Self.spots.firstIndex { abs($0.x - x) < 0.001 && abs($0.y - y) < 0.001 } }
    var ownColour: Color { Color(.sRGB, red: Double(own >> 16 & 255) / 255, green: Double(own >> 8 & 255) / 255, blue: Double(own & 255) / 255) }
    var colour: Color { Self.tints.indices.contains(tint) ? Self.tints[tint] : ownColour }
    /// Whether it's a dark color, which wants a light glow instead of a shadow.
    var dark: Bool { tint == 1 || tint >= Self.tints.count && 0.3 * Double(own >> 16 & 255) + 0.59 * Double(own >> 8 & 255) + 0.11 * Double(own & 255) < 70 }
}
extension Desk {
    private enum Before: String, CodingKey { case extra }
    init(from d: Decoder) throws {
        self.init()
        let c = try d.container(keyedBy: CodingKeys.self)
        on = try c.decodeIfPresent(Bool.self, forKey: .on) ?? on; kind = try c.decodeIfPresent(Int.self, forKey: .kind) ?? kind; tint = try c.decodeIfPresent(Int.self, forKey: .tint) ?? tint; own = try c.decodeIfPresent(Int.self, forKey: .own) ?? own
        weather = try c.decodeIfPresent(Int.self, forKey: .weather) ?? weather; song = try c.decodeIfPresent(Int.self, forKey: .song) ?? song; size = try c.decodeIfPresent(Int.self, forKey: .size) ?? size; screen = max(0, try c.decodeIfPresent(Int.self, forKey: .screen) ?? screen)
        font = try c.decodeIfPresent(Int.self, forKey: .font) ?? font; date = try c.decodeIfPresent(Bool.self, forKey: .date) ?? date
        weekday = try c.decodeIfPresent(Bool.self, forKey: .weekday) ?? weekday; time = try c.decodeIfPresent(Bool.self, forKey: .time) ?? time
        // Up to 4.0 there was one switch for both.
        if !c.contains(.weather), (try? d.container(keyedBy: Before.self).decode(Bool.self, forKey: .extra)) == true { weather = 2; song = 2 }
        x = try c.decodeIfPresent(Double.self, forKey: .x) ?? x; y = try c.decodeIfPresent(Double.self, forKey: .y) ?? y
    }
}

/// Our own capital letters, the same as on Windows. In the file: a letter, its width, and its parts in a box 100 high. A plain part
/// is a filled shape, one with ~ is a line 17 wide, and one with - is cut out of what's there so far.
enum Strokes {
    struct Letter { var width: CGFloat, path: CGPath }
    static let gap: CGFloat = 74
    static let all: [Character: Letter] = Bundle.main.url(forResource: "letters", withExtension: "txt").flatMap { try? String(contentsOf: $0, encoding: .utf8) }.map(read) ?? [:]

    static func read(_ text: String) -> [Character: Letter] {
        var found: [Character: Letter] = [:]
        for l in text.split(separator: "\n") {
            let p = l.split(separator: " ", maxSplits: 2)
            guard p.count == 3, let c = p[0].first, let w = Double(p[1]) else { continue }
            var whole: CGPath = CGMutablePath(), good = true
            for part in String(p[2]).components(separatedBy: " ; ") {
                guard let one = path(part.trimmingCharacters(in: CharacterSet(charactersIn: "~-"))) else { good = false; break }
                switch part.first {
                case "~": whole = whole.union(one.copy(strokingWithWidth: 17, lineCap: .butt, lineJoin: .miter, miterLimit: 4))
                case "-": whole = whole.subtracting(one)
                default: whole = whole.union(one)
                }
            }
            if good, !whole.isEmpty { found[c] = Letter(width: w, path: whole) }
        }
        return found
    }
    /// Lines, and arcs that are parts of a circle.
    static func path(_ s: String) -> CGPath? {
        let p = CGMutablePath(); var at = CGPoint.zero
        var word = "", list: [(Character, [CGFloat])] = []
        func end() { if let v = Double(word), !list.isEmpty { list[list.count - 1].1.append(v) }; word = "" }
        for c in s { if c.isLetter { end(); list.append((c, [])) } else if c == " " { end() } else { word.append(c) } }
        end()
        for (c, n) in list {
            switch (c, n.count) {
            case ("M", 2): at = CGPoint(x: n[0], y: n[1]); p.move(to: at)
            case ("L", 2): at = CGPoint(x: n[0], y: n[1]); p.addLine(to: at)
            case ("H", 1): at.x = n[0]; p.addLine(to: at)
            case ("V", 1): at.y = n[0]; p.addLine(to: at)
            case ("Z", 0): p.closeSubpath()
            case ("A", 7):
                let to = CGPoint(x: n[5], y: n[6]), dx = to.x - at.x, dy = to.y - at.y, far = hypot(dx, dy), r = max(n[0], far / 2)
                guard far > 0 else { return nil }
                // The middle lies beside the line between both ends: on its right when it goes round clockwise.
                let side = sqrt(max(0, r * r - far * far / 4)) * (n[3] == n[4] ? -1 : 1), m = CGPoint(x: (at.x + to.x) / 2 - dy / far * side, y: (at.y + to.y) / 2 + dx / far * side)
                p.addArc(center: m, radius: r, startAngle: atan2(at.y - m.y, at.x - m.x), endAngle: atan2(to.y - m.y, to.x - m.x), clockwise: n[4] == 0)
                at = to
            default: return nil
            }
        }
        return p.isEmpty ? nil : p
    }
    /// How wide a word is when its letters are 100 high, or nil when there's a letter we don't have.
    static func wide(_ word: String) -> CGFloat? {
        var w: CGFloat = 0
        for c in word { guard let l = all[c] else { return nil }; w += l.width + gap }
        return word.isEmpty ? nil : w - gap
    }

    struct Word: Shape {
        var word: String
        func path(in r: CGRect) -> Path {
            let k = r.height / 100; var p = Path(), x: CGFloat = 0
            for c in word { guard let l = Strokes.all[c] else { continue }; p.addPath(Path(l.path), transform: CGAffineTransform(a: k, b: 0, c: 0, d: k, tx: r.minX + x * k, ty: r.minY)); x += l.width + Strokes.gap }
            return p
        }
    }
}

/// What the clock says.
enum DeskWords {
    private static func make(_ f: String, plain: Bool = false) -> DateFormatter { let d = DateFormatter(); if plain { d.dateFormat = f } else { d.setLocalizedDateFormatFromTemplate(f) }; return d }
    private static let day = make("EEEE"), date = Locale.current.language.languageCode == .english ? make("dd  MMMM,  yyyy.", plain: true) : make("dMMMMyyyy"), month = make("EEEEMMMMd")
    private static let local = make("jmm"), twelve = make("h:mm a", plain: true), all = make("HH:mm", plain: true)
    static func weekday(_ d: Date) -> String { day.string(from: d).uppercased() }
    static func full(_ d: Date) -> String { date.string(from: d).uppercased() }
    static func line(_ d: Date) -> String { month.string(from: d) }
    static func time(_ d: Date, _ hours: Int) -> String { (hours == 1 ? twelve : hours == 2 ? all : local).string(from: d) }
    /// Hours and minutes on their own, both with two digits.
    static func parts(_ d: Date, _ hours: Int) -> (String, String) {
        let p = Words.time(d, { var s = Style(); s.hours = hours; return s }()).split { !$0.isNumber }.map(String.init)
        guard p.count > 1 else { return (p.first ?? "", "") }
        return (p[0].count == 1 ? "0" + p[0] : p[0], p[1])
    }
}

/// The clock itself.
struct DeskClock: View {
    var desk: Desk, now: Date, hours: Int
    /// The weather and what's playing, when they're wanted. They look like the line with the date.
    var above: [String] = [], below: [String] = []
    private var k: CGFloat { CGFloat(desk.size) / 100 }
    private func soft(_ size: CGFloat, _ cut: String = "Medium") -> Font {
        desk.font == 0 ? Letters.soft(size * k, cut) : Letters.face(size * k, cut == "Light" ? .light : cut == "Bold" ? .bold : cut == "SemiBold" ? .semibold : .medium, desk.font - 1)
    }

    var body: some View {
        Group {
            switch desk.kind {
            case 1: time
            case 2: stacked
            case 3: dial
            default: day
            }
        }
        .letters(max(0, desk.font - 1)).foregroundStyle(desk.colour).lineLimit(1).fixedSize()
        .shadow(color: desk.dark ? .white.opacity(0.25) : .black.opacity(0.35), radius: 9 * k, y: 2 * k)
    }
    private func line(_ t: String, _ size: CGFloat, _ space: CGFloat) -> some View { Text(t).font(soft(size)).tracking(space * k).contentTransition(.numericText()) }
/// The lines above or below, written like the date of that style.
    @ViewBuilder private func more(_ l: [String], _ size: CGFloat) -> some View {
        if !l.isEmpty { VStack(spacing: 8 * k) { ForEach(l, id: \.self) { line($0, size, 0.5).transition(.blurReplace) } } }
    }

    /// Every line stands on its own baseline, measured from the top of the letters.
    private func on(_ y: CGFloat, _ t: some View) -> some View { t.alignmentGuide(.top) { $0[.firstTextBaseline] - y * k } }
    private func capitals(_ t: String) -> some View { Text(t.uppercased()).font(soft(26, "SemiBold")).tracking(1.6 * k).contentTransition(.numericText()) }
    private var day: some View {
        ZStack(alignment: .top) {
            let w = DeskWords.weekday(now)
            // Something always stays, so the clock can't get lost.
            let clock = desk.time || (!desk.weekday && !desk.date)
            let dateAt: CGFloat = desk.weekday ? 123 : 64, timeAt: CGFloat = desk.date ? dateAt + 64 : dateAt
            let last: CGFloat = clock ? timeAt : desk.date ? dateAt : 64
            if desk.weekday {
                if desk.font == 0, let wide = Strokes.wide(w) { Strokes.Word(word: w).frame(width: wide * 0.64 * k, height: 64 * k).id(w).transition(.blurReplace).accessibilityLabel(w) }
                else { on(64, Text(w).font(soft(90, "SemiBold")).tracking(32 * k).padding(.trailing, -32 * k)) }
            }
            if desk.date { on(dateAt, capitals(DeskWords.full(now))) }
            if clock { on(timeAt, Text("-  \(DeskWords.time(now, hours))  -").font(soft(26, "SemiBold")).tracking(1.6 * k).contentTransition(.numericText())) }
            // As far from each other as the letters need, and written like the date.
            ForEach(Array(below.enumerated()), id: \.element) { i, t in on(last + 60 + 44 * CGFloat(i), capitals(t)) }
            ForEach(Array(above.reversed().enumerated()), id: \.element) { i, t in on(-46 - 44 * CGFloat(i), capitals(t)) }
        }
    }
    private var time: some View {
        VStack(spacing: 0) {
            more(above, 25)
            Text(Words.time(now, { var s = Style(); s.hours = hours; return s }())).font(soft(150, "Light")).monospacedDigit().contentTransition(.numericText())
            if desk.date { line(DeskWords.line(now), 25, 0.5) }
            more(below, 25).padding(.top, 8 * k)
        }
    }
    private var stacked: some View {
        let p = DeskWords.parts(now, hours)
        return VStack(spacing: -58 * k) {
            if !above.isEmpty { more(above, 21).padding(.bottom, 32 * k) }
            Text(p.0).font(soft(170, "Bold")).monospacedDigit().contentTransition(.numericText())
            Text(p.1).font(soft(170, "Light")).monospacedDigit().contentTransition(.numericText())
            VStack(spacing: 8 * k) { if desk.date { line(DeskWords.line(now), 21, 0.5) }; more(below, 21) }.padding(.top, 64 * k)
        }
    }
    private var dial: some View {
        let c = Calendar.current.dateComponents([.hour, .minute], from: now), m = Double(c.minute ?? 0), h = Double((c.hour ?? 0) % 12) + m / 60
        func hand(_ long: CGFloat, _ wide: CGFloat, _ turn: Double) -> some View { Capsule().frame(width: wide * k, height: long * k).offset(y: (-long / 2 + 12) * k).rotationEffect(.degrees(turn)) }
        return VStack(spacing: 20 * k) {
            more(above, 21)
            ZStack {
                ForEach(0..<60, id: \.self) { i in Capsule().frame(width: (i % 5 == 0 ? 3.5 : 1.5) * k, height: (i % 5 == 0 ? 15 : 7) * k).opacity(i % 5 == 0 ? 1 : 0.5).offset(y: -112 * k + (i % 5 == 0 ? 0 : -4 * k)).rotationEffect(.degrees(Double(i) * 6)) }
                hand(72, 7, h * 30); hand(108, 4.5, m * 6); Circle().frame(width: 13 * k, height: 13 * k)
            }.frame(width: 246 * k, height: 246 * k)
            VStack(spacing: 8 * k) { if desk.date { line(DeskWords.line(now), 21, 0.5) }; more(below, 21) }
        }
    }
}

/// Keeps the clock on every desktop, above the picture and under everything else. Between two minutes it does nothing.
final class DeskKeeper: ObservableObject {
    static let shared = DeskKeeper()
    @Published private(set) var desk = Desk.kept
    @Published private(set) var now = Date()
    @Published private(set) var moving = false
    /// How many screens are connected. The page has one row more with two.
    @Published private(set) var screens = max(1, NSScreen.screens.count) { willSet { if newValue != screens { resized.send() } } }
    let resized = ObservableObjectPublisher()
    /// The weather and the song, as the notch knows them.
    @Published var weather: String?
    @Published var song: String?
    func lines(_ side: Int) -> [String] { [desk.weather == side ? weather : nil, desk.song == side ? song : nil].compactMap { $0 } }
    private var panels: [CGDirectDisplayID: DeskPanel] = [:], timer: Timer?, watching: [NSObjectProtocol] = [], links: [AnyCancellable] = []

    /// Whether the clock on the desktop can be clicked and removed there. The lock of the widgets goes for it too.
    var removable: Bool { desk.on && !moving && !WidgetKeeper.shared.locked }
    private func cover() { panels.values.forEach { $0.cover() } }
    /// What a change may make of it: while the widgets are locked, a clock that's on stays on.
    static func allowed(_ new: Desk, after old: Desk, locked: Bool) -> Desk { var d = new; if locked, old.on { d.on = true }; return d }
    /// Takes the clock off the desktop, and gives what brings it back. Not while locked.
    func takeOff() -> () -> Void {
        guard desk.on, !WidgetKeeper.shared.locked else { return {} }
        change { $0.on = false }
        return { [weak self] in self?.change { $0.on = true } }
    }
    /// From the desktop, with "Undo" where it was. Not while locked.
    func erase(at f: CGRect?) {
        guard removable else { return }
        let step = Undo.shared.keep(.widgets, takeOff())
        if let f { UndoPanel(step, at: f, level: NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopIconWindow)) + 1)).stay() }
    }

    func change(_ f: (inout Desk) -> Void) {
        var d = desk; f(&d); d = Self.allowed(d, after: desk, locked: WidgetKeeper.shared.locked); guard d != desk else { return }
        withAnimation(.open) { desk = d }
        Desk.kept = d; put()
    }
    /// For the pictures: nothing is kept and nothing goes on the desktop.
    func pretend(screens n: Int? = nil, _ f: (inout Desk) -> Void) { f(&desk); if let n { screens = n } }
    func start(_ music: Music) {
        guard Edition.notch else { return }
        let w0 = Weather.shared
        w0.$now.combineLatest(w0.$fahrenheit).receive(on: DispatchQueue.main).map { n, _ in n.map { w0.degrees($0.degrees) + " " + $0.sky.words } }.removeDuplicates().sink { [weak self] t in withAnimation(.open) { self?.weather = t } }.store(in: &links)
        music.$track.receive(on: DispatchQueue.main).map { t in t.flatMap { $0.playing ? $0.title : nil }.map { $0.count > 36 ? $0.prefix(35) + "…" : $0 } }.removeDuplicates().sink { [weak self] t in withAnimation(.open) { self?.song = t } }.store(in: &links)
        let c = NotificationCenter.default, w = NSWorkspace.shared.notificationCenter
        for n in [Notification.Name.NSSystemClockDidChange, .NSSystemTimeZoneDidChange, NSLocale.currentLocaleDidChangeNotification] { watching.append(c.addObserver(forName: n, object: nil, queue: .main) { [weak self] _ in self?.tick() }) }
        watching.append(c.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main) { [weak self] _ in
            guard let self else { return }
            let n = max(1, NSScreen.screens.count); if n != self.screens { withAnimation(.open) { self.screens = n } }
            self.put()
        })
        watching.append(w.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: .main) { [weak self] _ in self?.tick() })
        WidgetKeeper.shared.$locked.dropFirst().receive(on: DispatchQueue.main).sink { [weak self] _ in self?.cover() }.store(in: &links)
        put()
    }
    private func tick() {
        timer?.invalidate(); timer = nil
        guard desk.on else { return }
        // One timer and one time for all of them. Behind windows that fill every screen there's nobody to animate it for.
        if panels.values.contains(where: { $0.occlusionState.contains(.visible) }) { withAnimation(.easeInOut(duration: 0.5)) { now = Date() } } else { now = Date() }
        // At the start of the next minute.
        let t = Timer(fire: Date(timeIntervalSinceReferenceDate: (now.timeIntervalSinceReferenceDate / 60).rounded(.down) * 60 + 60.02), interval: 0, repeats: false) { [weak self] _ in self?.tick() }
        t.tolerance = 0.3; RunLoop.main.add(t, forMode: .common); timer = t
        DispatchQueue.main.async { [weak self] in self?.panels.values.forEach { $0.fit() } }
    }
    private func put() {
        guard desk.on else { timer?.invalidate(); timer = nil; moving = false; panels.values.forEach { $0.leave() }; panels = [:]; return }
        let all = NSScreen.screens; var left = panels
        for i in desk.shown(all.count) {
            guard let id = Wallpaper.number(all[i]) else { continue }
            if let p = panels[id] { left[id] = nil; p.on = all[i] } else { let p = DeskPanel(all[i], self); panels[id] = p; p.lift(moving); p.come() }
        }
        for (id, p) in left { p.leave(); panels[id] = nil }
        tick()
    }
    func refit() { DispatchQueue.main.async { [weak self] in self?.panels.values.forEach { $0.fit() } } }

    /// Brings it in front of the windows, so that it can be dragged.
    func move(_ on: Bool) {
        guard desk.on, on != moving else { return }
        withAnimation(.open) { moving = on }
        panels.values.forEach { $0.lift(on) }; cover(); refit()
    }
}

/// One of them, on one screen, never larger than what's in it.
final class DeskPanel: NSPanel {
    /// macOS makes new ones when screens change, so this is kept up to date.
    var on: NSScreen
    private let keeper: DeskKeeper
    private final class Host: NSHostingView<DeskFace> { override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true } }
    private let host: Host
    /// Takes the clicks on the clock while it may be removed, because this window lets them through.
    private var catcher: DeskCatch?
    init(_ s: NSScreen, _ k: DeskKeeper) {
        (on, keeper) = (s, k)
        host = Host(rootView: DeskFace(keeper: k))
        super.init(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false; backgroundColor = .clear; hasShadow = false; isReleasedWhenClosed = false; hidesOnDeactivate = false; animationBehavior = .none
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        // Without this it doesn't know its own size, and the window stays empty.
        host.sizingOptions = [.intrinsicContentSize]; contentView = host
        host.rootView.drag = { [weak self] by, done in self?.drag(by, done) }
        lift(false); fit()
    }
    override var canBecomeKey: Bool { false }
    func lift(_ up: Bool) {
        // Above the picture, but under the icons and all windows.
        level = up ? .floating : NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopWindow)) + 1)
        ignoresMouseEvents = !up
        if up { orderFrontRegardless() }
    }
    func come() { alphaValue = 0; orderFrontRegardless(); NSAnimationContext.runAnimationGroup { $0.duration = 0.5; animator().alphaValue = 1 } }
    func leave() { uncover(); NSAnimationContext.runAnimationGroup({ $0.duration = 0.3; animator().alphaValue = 0 }) { self.orderOut(nil) } }
    private func uncover() { catcher?.drop(); catcher?.orderOut(nil); catcher = nil }
    func cover() {
        guard keeper.removable, frame.width > 1 else { return uncover() }
        let f = DeskCatch.place(frame)
        if let c = catcher { if c.frame != f { c.setFrame(f, display: true) } }
        else {
            let c = DeskCatch(f)
            c.erase = { [weak self] in let at = self?.frame; DispatchQueue.main.async { self?.keeper.erase(at: at) } }
            catcher = c; c.orderFrontRegardless()
        }
    }

    func fit() {
        let z = host.fittingSize, f = on.frame, d = keeper.desk
        guard z.width > 1 else { return }
        setFrame(Self.place(z, f, x: d.x, y: d.y, top: top), display: true)
        cover()
    }
    /// What the menu bar and the notch take at the top, also while the bar hides.
    private var top: CGFloat { Self.top(on.frame, on.visibleFrame, notch: on.safeAreaInsets.top) }
    static func top(_ f: CGRect, _ v: CGRect, notch: CGFloat) -> CGFloat { max(notch, f.maxY - v.maxY, 24) }
    /// Around its middle, but never over an edge, and `top` stays free.
    static func place(_ z: CGSize, _ f: CGRect, x: Double, y: Double, top: CGFloat = 0) -> CGRect {
        func keep(_ v: CGFloat, _ low: CGFloat, _ high: CGFloat) -> CGFloat { high < low ? (low + high) / 2 : max(low, min(high, v)) }
        return CGRect(x: keep(f.minX + f.width * x - z.width / 2, f.minX, f.maxX - z.width), y: keep(f.maxY - f.height * y - z.height / 2, f.minY, f.maxY - top - z.height), width: z.width, height: z.height).integral
    }
    private var from: (NSPoint, NSPoint)?
    /// Follows the pointer itself, because the window moves along under it.
    private func drag(_ begins: Bool, _ done: Bool) {
        let m = NSEvent.mouseLocation
        if from == nil { from = (m, frame.origin) }
        guard let (start, was) = from else { return }
        let f = on.frame, p = NSPoint(x: max(f.minX, min(f.maxX - frame.width, was.x + m.x - start.x)), y: max(f.minY, min(f.maxY - top - frame.height, was.y + m.y - start.y)))
        setFrameOrigin(p)
        if done { from = nil; let x = (frame.midX - f.minX) / f.width, y = (f.maxY - frame.midY) / f.height; keeper.change { $0.x = x; $0.y = y } }
    }
}

/// Everything FaceNotch put on the desktop, taken off again. No file of the person's own is deleted.
enum Desktop {
    /// The widgets and the clock, with all that was chosen for them. Locked ones stay as they are.
    static func clear() {
        DeskKeeper.shared.move(false)
        guard !WidgetKeeper.shared.locked else { return }
        DeskKeeper.shared.change { $0 = Desk() }
        WidgetKeeper.shared.hold([], nil, false)
        // An Undo that's still offered would put the clock or a widget right back.
        WidgetKeeper.shared.done(); Undo.shared.drop(.widgets)
    }
    /// The picture from before ours, and nothing that moves. Their own videos stay in the list.
    static func unpaper() {
        WallMatch.shared.set(false)
        Moving.shared.reset()
        // Also without one chosen: a screen can still show a picture of ours.
        Wallpaper.shared.putBack()
        var s = Modes.shared.style; s.takePaper(false); Modes.shared.style = s
    }
    static func reset() {
        clear(); unpaper()
        DesktopIcons.set(false)
        DockKeeper.shared.change { $0.on = false }
    }
}

/// For a right-click on the desktop. The choice in the small menu is the second click.
struct ResetDesktopMenu: View {
    var body: some View { Menu("Reset desktop") { Button("Yes, reset it all") { Desktop.reset() } } }
}

/// In the settings: the first click asks, the second does it.
struct ResetDesktopButton: View {
    /// What to say afterwards.
    static var said: String { WidgetKeeper.shared.locked ? "Reset. Your widgets and clock are locked, so they stayed." : "Your desktop is as it was" }
    var done: () -> Void
    @State private var sure = false
    var body: some View {
        Chip(sure ? "Click again to reset" : "Reset desktop", "arrow.counterclockwise") {
            if sure { sure = false; Desktop.reset(); done() } else { ask() }
        }
    }
    private func ask() {
        withAnimation(.small) { sure = true }
        DispatchQueue.main.asyncAfter(deadline: .now() + 4) { withAnimation(.small) { sure = false } }
    }
}

/// A window on the desktop that a click selects. Delete then removes what it shows, and Esc or a click elsewhere lets it go.
/// It has the keyboard only while selected, and its app never comes in front.
class PickPanel: NSPanel {
    /// Nothing that's locked can be selected.
    var pickable: () -> Bool = { true }
    var erase: () -> Void = {}
    var marked: (Bool) -> Void = { _ in }
    private(set) var selected = false
    private var outside: Any?
    static func erases(_ key: UInt16) -> Bool { key == 51 || key == 117 }
    override var canBecomeKey: Bool { pickable() }
    override var canBecomeMain: Bool { false }
    func pick() {
        guard pickable() else { return }
        makeKey()
        guard !selected else { return }
        selected = true; marked(true)
        outside = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in self?.drop() }
    }
    func drop() {
        guard selected else { return }
        selected = false; marked(false)
        if let outside { NSEvent.removeMonitor(outside) }
        outside = nil
        // macOS only gives the keyboard back when the window that has it leaves the screen.
        if isKeyWindow, isVisible { orderOut(nil); orderFrontRegardless() }
    }
    override func resignKey() { super.resignKey(); drop() }
    override func sendEvent(_ e: NSEvent) {
        if e.type == .leftMouseDown { pick() }
        if e.type == .keyDown, selected {
            if e.keyCode == 53 { return drop() }
            if Self.erases(e.keyCode) { if !e.isARepeat { drop(); erase() }; return }
        }
        super.sendEvent(e)
    }
}

/// Lies over the clock, above Finder's icons, so a click arrives, and under the widgets and all other windows.
final class DeskCatch: PickPanel {
    private final class Spot: ObservableObject { @Published var selected = false }
    private struct Face: View {
        @ObservedObject var spot: Spot
        var remove: () -> Void
        var body: some View {
            let shape = RoundedRectangle(cornerRadius: 22, style: .continuous)
            // All but clear, so that there's something to click.
            shape.fill(.black.opacity(0.001)).overlay { if spot.selected { shape.strokeBorder(.white.opacity(0.6), lineWidth: 1.5) } }
                .contentShape(shape)
                .contextMenu {
                    Button("Change it in the settings") { SettingsWindow.shared.open(.widgets) }
                    Button("Lock widgets") { WidgetKeeper.shared.lock(true) }
                    Button("Remove clock") { remove() }
                    ResetDesktopMenu()
                }
                .accessibilityElement().accessibilityLabel("Desktop clock").accessibilityAction(named: "Remove") { remove() }
        }
    }
    /// A little around what the clock says.
    static func place(_ f: CGRect) -> CGRect { f.insetBy(dx: 22, dy: 18) }
    init(_ f: CGRect) {
        super.init(contentRect: f, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false; backgroundColor = .clear; hasShadow = false; isReleasedWhenClosed = false; hidesOnDeactivate = false; animationBehavior = .none
        // Set by hand, or clicks on the clear parts would go through.
        ignoresMouseEvents = false
        level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopIconWindow)) + 1)
        collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]; appearance = NSAppearance(named: .darkAqua)
        let spot = Spot()
        marked = { on in withAnimation(.small) { spot.selected = on } }
        contentView = HostView(rootView: Face(spot: spot) { [weak self] in self?.erase() })
    }
    override func constrainFrameRect(_ r: NSRect, to s: NSScreen?) -> NSRect { r }
}

/// The clock in its window, with a frame and a button while it's being moved.
struct DeskFace: View {
    @ObservedObject var keeper: DeskKeeper
    @ObservedObject var modes = Modes.shared
    var drag: (Bool, Bool) -> Void = { _, _ in }
    var body: some View {
        DeskClock(desk: keeper.desk, now: keeper.now, hours: modes.style.hours, above: keeper.lines(1), below: keeper.lines(2))
            .padding(.horizontal, 34).padding(.top, keeper.moving ? 56 : 30).padding(.bottom, 30)
            .background { if keeper.moving { RoundedRectangle(cornerRadius: 22, style: .continuous).fill(.black.opacity(0.35)).overlay(RoundedRectangle(cornerRadius: 22, style: .continuous).strokeBorder(.white.opacity(0.5), style: StrokeStyle(lineWidth: 1.2, dash: [6, 5]))).padding(4).transition(.opacity) } }
            .contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 1, coordinateSpace: .global).onChanged { _ in drag(true, false) }.onEnded { _ in drag(false, true) }, including: keeper.moving ? .all : .subviews)
            .overlay(alignment: .topTrailing) { if keeper.moving { Chip("Done", "checkmark", on: true) { keeper.move(false) }.padding(14).transition(.blurReplace) } }
            .environment(\.colorScheme, .dark)
            .onChange(of: keeper.lines(1) + keeper.lines(2)) { keeper.refit() }.onChange(of: modes.style.hours) { keeper.refit() }.onChange(of: keeper.moving) { keeper.refit() }
    }
}
