import AppKit
import SwiftUI

/// How the notch looks, which tabs it has and what pops up.
struct Style: Codable, Equatable {
    /// 0 shows the date, time and battery, 1 only what's going on, such as music, and 2 nothing.
    var closed = 0
    /// What stands at the left, in the middle and at the right. The middle one goes to the right of a real notch.
    /// 8 is the date and the time in one line, which a real notch has between them.
    var left = 0, middle = 1, right = 0
    /// Until 3.2 the date, the time and the battery stood there. Whoever never changed that gets the calmer one, once.
    private var calmer = true
    /// Until 3.4 the notifications of other apps were off. They're switched on once, and then it's up to the person.
    private var noticed = true
    static func weatherIn(_ row: [String]) -> [String] {
        var r = row
        if !r.contains("weather") { r.insert("weather", at: r.firstIndex(of: "timer") ?? min(3, r.count)) }
        r.removeAll { $0 == "timer" }
        return r
    }
    /// Since 4.0 the song fills the home page while there is one. Turned on once for everybody.
    private var songFirst = true
    /// Since 4.0 the weather is in the row and the timer under More. Changed once, then it's up to the person.
    private var weatherFirst = true
    /// Since 4.1 there are six tabs, the music is only on its page, and every button is on one page of controls. Changed once.
    private var tidy = true
    static func tidied(_ row: [String]) -> [String] {
        let now = ["home", "music", "controls", "tray", "calendar", "weather"]
        // Whoever never arranged them gets the new order. An order of one's own stays.
        if row == ["home", "music", "controls", "weather", "tray", "calendar"] { return now }
        var r = row.filter { $0 != "timer" }
        if !r.contains("music") { r.insert("music", at: min(1, r.count)) }
        return r + now.filter { !r.contains($0) }
    }
    /// Music comes first: while it plays, the time leaves too, unless someone wants to keep it.
    var songTitle = true, songLine = true, keepTime = false, realBars = false, strip = false
    var split = true, sensors = true, gadgetSign = true, progress = true
    var copies = true, shelf = true, timer = true, songPop = true, powerPop = true
    var claude = true, calendar = true, note = true, search = true, controls = true
    var volumePop = true, gadgetPop = true, alerts = true, onlyClaude = false, onlyHere = true, alertText = true, appColour = true, meetingPop = true, downloadPop = true, rainPop = true, capsPop = true
    var sunrisePop = true, sunsetPop = true, dawnPop = false, duskPop = false
    var focus = false, dropTools = true
    /// 0 is the home page, 1 the last page, and after that Copies, Shelf, Timer, Calendar, Note, Search, Weather and Music.
    var opensOn = 0
    // The light around the notch
    var glow = true, glowBusy = 5, glowDone = 4, glowAsk = 3, glowFail = 1
    // The weather
    var musicPage = true, weather = true, homeWeather = true, closedWeather = false
    // The look
    var accent = 0, own = 0.55, ground = 0, through = 0, corners = 100, size = 100
    /// A color from the screen, as 0xRRGGBB. It goes before the one from the rainbow.
    var exact = -1
    /// Calm, normal or lively.
    var motion = 1
    /// A notch or an island, only where there is no real notch. And in the middle, at the left or at the right.
    var shape = 0, spot = 0
    var font = 0, hours = 0, dateAs = 0
    /// Never, on the home page, or always.
    var seconds = 0
    var clockColour = false
    // The pages: which of them are in the row, the buttons under Controls, and whether the song on the home page is large
    var row = ["home", "music", "controls", "tray", "calendar", "weather"], knobs = Knob.first, player = true
    /// What the notch is made of, see Surface. Its gradient, two colors of one's own, and how much darker than needed a glass is, in percent.
    var surface = Surface.black, gradient = 0, gradientOne = 0x5B3DF5, gradientTwo = 0xFF5FA2, shade = 0
    /// The color of the liquid glass, as 0xRRGGBB. -1 is none.
    var glassTint = -1

    /// Two of the three places say the same. The date and the time together are both of them.
    static func same(_ a: Int, _ b: Int) -> Bool { a != 0 && (a == b || a == 8 && (b == 1 || b == 2) || b == 8 && (a == 1 || a == 2)) }
    /// Puts something at one of the three places. If it already stands at another one, the two change places.
    mutating func put(_ x: Int, _ at: WritableKeyPath<Style, Int>) {
        var old = self[keyPath: at]; self[keyPath: at] = x
        for k in [\Style.left, \Style.middle, \Style.right] where k != at && Style.same(x, self[keyPath: k]) {
            self[keyPath: k] = Style.same(x, old) ? 0 : old; old = 0
        }
    }

    /// What stands there while nothing goes on: only the time, the date with it, or the battery too. -1 is a layout of one's own.
    var idle: Int {
        get { Self.idles.firstIndex { $0 == (left, middle, right) } ?? -1 }
        set { if Self.idles.indices.contains(newValue) { (left, middle, right) = Self.idles[newValue] } }
    }
    private static let idles = [(0, 1, 0), (0, 8, 0), (2, 1, 3)]

    /// Everything else stays.
    var plainLook: Style {
        var s = self
        let n = Style()
        (s.accent, s.own, s.exact, s.ground, s.through, s.corners, s.size, s.motion, s.shape) = (n.accent, n.own, n.exact, n.ground, n.through, n.corners, n.size, n.motion, n.shape)
        (s.surface, s.gradient, s.gradientOne, s.gradientTwo, s.shade, s.glassTint) = (n.surface, n.gradient, n.gradientOne, n.gradientTwo, n.shade, n.glassTint)
        (s.font, s.hours, s.dateAs, s.seconds, s.clockColour) = (n.font, n.hours, n.dateAs, n.seconds, n.clockColour)
        return s
    }
}
extension Style {
    /// Something added later isn't in what an older version saved.
    init(from d: Decoder) throws {
        self.init()
        let c = try d.container(keyedBy: CodingKeys.self)
        func get<T: Decodable>(_ k: CodingKeys, _ v: inout T) throws { v = try c.decodeIfPresent(T.self, forKey: k) ?? v }
        try get(.closed, &closed)
        try get(.copies, &copies); try get(.shelf, &shelf); try get(.timer, &timer); try get(.songPop, &songPop); try get(.powerPop, &powerPop); try get(.claude, &claude)
        try get(.musicPage, &musicPage); try get(.weather, &weather); try get(.homeWeather, &homeWeather); try get(.closedWeather, &closedWeather)
        try get(.accent, &accent); try get(.own, &own); try get(.ground, &ground); try get(.through, &through); try get(.corners, &corners); try get(.size, &size)
        try get(.font, &font); try get(.hours, &hours); try get(.dateAs, &dateAs)
        // It was only on or off before.
        if let n = try? c.decodeIfPresent(Int.self, forKey: .seconds) { seconds = n } else if (try? c.decodeIfPresent(Bool.self, forKey: .seconds)) == true { seconds = 1 }
        try get(.clockColour, &clockColour)
        if c.contains(.left) {
            left = 2; right = 3
            try get(.left, &left); try get(.middle, &middle); try get(.right, &right)
            if !c.contains(.calmer), (left, middle, right) == (2, 1, 3) { (left, right) = (0, 0) }
        }
        try get(.songTitle, &songTitle); try get(.songLine, &songLine); try get(.keepTime, &keepTime); try get(.strip, &strip); try get(.realBars, &realBars)
        try get(.split, &split); try get(.sensors, &sensors); try get(.gadgetSign, &gadgetSign); try get(.progress, &progress); try get(.calendar, &calendar); try get(.note, &note); try get(.search, &search); try get(.controls, &controls)
        try get(.volumePop, &volumePop); try get(.gadgetPop, &gadgetPop); try get(.onlyClaude, &onlyClaude); if c.contains(.noticed) { try get(.alerts, &alerts); try get(.onlyHere, &onlyHere) }; try get(.alertText, &alertText); try get(.appColour, &appColour); try get(.meetingPop, &meetingPop); try get(.downloadPop, &downloadPop); try get(.rainPop, &rainPop); try get(.capsPop, &capsPop)
        try get(.sunrisePop, &sunrisePop); try get(.sunsetPop, &sunsetPop); try get(.dawnPop, &dawnPop); try get(.duskPop, &duskPop)
        try get(.focus, &focus); try get(.dropTools, &dropTools); try get(.opensOn, &opensOn); try get(.glow, &glow); try get(.glowBusy, &glowBusy); try get(.glowDone, &glowDone); try get(.glowAsk, &glowAsk); try get(.glowFail, &glowFail)
        try get(.surface, &surface); try get(.gradient, &gradient); try get(.gradientOne, &gradientOne); try get(.gradientTwo, &gradientTwo); try get(.shade, &shade); try get(.glassTint, &glassTint); try get(.row, &row); if !c.contains(.musicPage), !row.contains("music") { row.insert("music", at: min(1, row.count)) }; if !c.contains(.weatherFirst) { row = Style.weatherIn(row) }; try get(.knobs, &knobs); if c.contains(.songFirst) { try get(.player, &player) }; try get(.exact, &exact); try get(.motion, &motion); try get(.shape, &shape); try get(.spot, &spot)
        // "Your wallpaper" was one of the gradients before.
        if surface == .gradient, gradient == Surface.oldPaper { (surface, gradient) = (.paper, 0) }
        if !c.contains(.tidy) {
            row = Style.tidied(row); musicPage = true
            // Whoever never arranged the buttons gets the new order, with the first five beside the switches.
            if knobs == ["mic", "dark", "shot", "record", "awake", "lock", "text", "color", "mirror"] { knobs = Knob.first }
            else if !knobs.contains("mixer") { knobs.append("mixer") }
        }
    }
}

/// Keeps how the notch looks. Up to version 2.5 there were four of these, for different apps, and the one chosen by hand lives on.
final class Modes: ObservableObject {
    static let shared = Modes()
    private struct Old: Decodable { struct One: Decodable { var style: Style }; var list: [One]; var chosen = 0 }
    @Published var style: Style { didSet { guard style != oldValue else { return }; save(); onChange?(style) } }
    var onChange: ((Style) -> Void)?
    private let store: UserDefaults?

    init(_ store: UserDefaults? = .standard) {
        self.store = store
        func read<T: Decodable>(_ k: String, _ t: T.Type) -> T? { store?.data(forKey: k).flatMap { try? JSONDecoder().decode(t, from: $0) } }
        if let s = read("style", Style.self) { style = s }
        else if let o = read("profiles", Old.self), let s = o.list.indices.contains(o.chosen) ? o.list[o.chosen] : o.list.first { style = s.style; save() }
        else { style = Style(); style.closed = store?.integer(forKey: "closed") ?? 0 }
    }
    private func save() { if let d = try? JSONEncoder().encode(style) { store?.set(d, forKey: "style") } }
}
