import AppKit
import SwiftUI

/// What a profile remembers: how the notch looks, which tabs it has and what pops up.
struct Style: Codable, Equatable {
    /// 0 shows the date, time and battery, 1 only what's going on, such as music, and 2 nothing.
    var closed = 0
    /// What stands at the left, in the middle and at the right. The middle one goes to the right of a real notch.
    var left = 2, middle = 1, right = 3
    /// Music comes first: while it plays, the time leaves too, unless someone wants to keep it.
    var songTitle = true, songLine = true, keepTime = false, realBars = false, strip = false
    var split = true, sensors = true, gadgetSign = true, progress = true
    var copies = true, shelf = true, timer = true, songPop = true, powerPop = true
    var claude = true, calendar = true, note = true, search = true
    var volumePop = true, gadgetPop = true, alerts = false, onlyClaude = false, alertText = true, meetingPop = true, downloadPop = true, rainPop = true, capsPop = true
    var breaks = false, focus = false, dropTools = true
    /// 0 is the home page, 1 the last page, and after that Copies, Shelf, Timer, Calendar, Note and Search.
    var opensOn = 0
    // The light around the notch
    var glow = true, glowBusy = 5, glowDone = 4, glowAsk = 3, glowFail = 1
    // The weather
    var weather = true, homeWeather = true, closedWeather = false
    // The look
    var accent = 0, own = 0.55, ground = 0, through = 0, corners = 100, size = 100
    /// A color from the screen, as 0xRRGGBB. It goes before the one from the rainbow.
    var exact = -1
    /// Calm, normal or lively.
    var motion = 1
    /// A notch or an island, only where there is no real notch. And in the middle, at the left or at the right.
    var shape = 0, spot = 0
    var font = 0, clockFont = 0, dateFont = 0, bold = 1, hours = 0, dateAs = 0
    /// Never, on the home page, or always.
    var seconds = 0
    var clockColour = false

    /// Everything else stays.
    var plainLook: Style {
        var s = self
        let n = Style()
        (s.accent, s.own, s.exact, s.ground, s.through, s.corners, s.size, s.motion, s.shape) = (n.accent, n.own, n.exact, n.ground, n.through, n.corners, n.size, n.motion, n.shape)
        (s.font, s.clockFont, s.dateFont, s.bold, s.hours, s.dateAs, s.seconds, s.clockColour) = (n.font, n.clockFont, n.dateFont, n.bold, n.hours, n.dateAs, n.seconds, n.clockColour)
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
        try get(.weather, &weather); try get(.homeWeather, &homeWeather); try get(.closedWeather, &closedWeather)
        try get(.accent, &accent); try get(.own, &own); try get(.ground, &ground); try get(.through, &through); try get(.corners, &corners); try get(.size, &size)
        try get(.font, &font); try get(.clockFont, &clockFont); try get(.dateFont, &dateFont); try get(.bold, &bold); try get(.hours, &hours); try get(.dateAs, &dateAs)
        // It was only on or off before.
        if let n = try? c.decodeIfPresent(Int.self, forKey: .seconds) { seconds = n } else if (try? c.decodeIfPresent(Bool.self, forKey: .seconds)) == true { seconds = 1 }
        try get(.clockColour, &clockColour)
        try get(.left, &left); try get(.middle, &middle); try get(.right, &right); try get(.songTitle, &songTitle); try get(.songLine, &songLine); try get(.keepTime, &keepTime); try get(.strip, &strip); try get(.realBars, &realBars)
        try get(.split, &split); try get(.sensors, &sensors); try get(.gadgetSign, &gadgetSign); try get(.progress, &progress); try get(.calendar, &calendar); try get(.note, &note); try get(.search, &search)
        try get(.volumePop, &volumePop); try get(.gadgetPop, &gadgetPop); try get(.alerts, &alerts); try get(.onlyClaude, &onlyClaude); try get(.alertText, &alertText); try get(.meetingPop, &meetingPop); try get(.downloadPop, &downloadPop); try get(.rainPop, &rainPop); try get(.capsPop, &capsPop)
        try get(.breaks, &breaks); try get(.focus, &focus); try get(.dropTools, &dropTools); try get(.opensOn, &opensOn); try get(.glow, &glow); try get(.glowBusy, &glowBusy); try get(.glowDone, &glowDone); try get(.glowAsk, &glowAsk); try get(.glowFail, &glowFail)
        try get(.exact, &exact); try get(.motion, &motion); try get(.shape, &shape); try get(.spot, &spot)
    }
}

struct Profile: Codable, Equatable {
    struct App: Codable, Equatable { var id: String, name: String }
    var style: Style
    /// The apps that bring it along.
    var apps: [App] = []

    static let all = [("house", "Everyday"), ("briefcase", "Work"), ("gamecontroller", "Gaming"), ("book", "School")]
    static func first(_ s: Style) -> [Profile] {
        var work = s, game = s, school = s
        work.songPop = false; school.songPop = false; work.songTitle = false
        school.breaks = true; school.focus = true; school.downloadPop = false
        (game.left, game.middle, game.right, game.calendar, game.note, game.meetingPop, game.downloadPop, game.rainPop, game.capsPop) = (0, 1, 3, false, false, false, false, false, false)
        game.closed = 1; game.copies = false; game.shelf = false; game.songPop = false
        return [Profile(style: s), Profile(style: work), Profile(style: game), Profile(style: school)]
    }
}

/// The profiles, and which one is on. Switches along with the app in use, and back again. A choice by hand wins until
/// another app comes in front.
final class Modes: ObservableObject {
    static let shared = Modes()
    struct Kept: Codable { var list: [Profile]; var active = 0; var chosen = 0 }
    @Published private(set) var kept: Kept
    /// The app that was used last, for adding it to a profile.
    @Published var front: Profile.App?
    var onChange: ((Style) -> Void)?, onTurn: ((String) -> Void)?, isBusy: () -> Bool = { false }
    private let store: UserDefaults?
    private var except: String?, turn = 0
    static let settle = 1.2 // passing by an app shouldn't change anything

    init(_ store: UserDefaults? = .standard) {
        self.store = store
        if let d = store?.data(forKey: "profiles"), let k = try? JSONDecoder().decode(Kept.self, from: d), k.list.count == Profile.all.count, k.list.indices.contains(k.active), k.list.indices.contains(k.chosen) { kept = k }
        else { var s = Style(); s.closed = store?.integer(forKey: "closed") ?? 0; kept = Kept(list: Profile.first(s)) }
    }

    var active: Int { kept.active }
    var name: String { Profile.all[active].1 }
    var style: Style {
        get { kept.list[active].style }
        set { kept.list[active].style = newValue; save(); onChange?(newValue) }
    }

    func choose(_ i: Int) { except = front?.id; turn += 1; kept.chosen = i; go(i) }

    func toggleFront(_ i: Int) {
        guard let f = front, i > 0 else { return }
        let had = kept.list[i].apps.contains { $0.id == f.id }
        for k in kept.list.indices { kept.list[k].apps.removeAll { $0.id == f.id } }
        if !had { kept.list[i].apps.append(f) }
        // It shows that it works right away, instead of waiting for the next change of app.
        except = nil
        go(wanted(f.id))
    }

    private func go(_ i: Int) { kept.active = i; save(); onChange?(style) }
    private func save() { if let d = try? JSONEncoder().encode(kept) { store?.set(d, forKey: "profiles") } }
    private func wanted(_ app: String) -> Int {
        if except == app { return kept.active }
        if !Prefs.followApps { return kept.chosen }
        return kept.list.firstIndex { p in p.apps.contains { $0.id == app } } ?? kept.chosen
    }

    func start() {
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { [weak self] n in
            guard let a = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication, let id = a.bundleIdentifier, a.processIdentifier != getpid() else { return }
            self?.came(Profile.App(id: id, name: a.localizedName ?? id))
        }
    }

    /// Another app came in front.
    func came(_ app: Profile.App) {
        front = app
        if app.id != except { except = nil }
        turn += 1
        wait(turn)
    }
    private func wait(_ n: Int) {
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.settle) { [weak self] in
            guard let self, self.turn == n else { return }
            // Nothing changes under the pointer.
            if self.isBusy() { self.wait(n); return }
            self.arrive()
        }
    }
    func arrive() {
        guard let f = front else { return }
        let to = wanted(f.id)
        if to != active { go(to); onTurn?(name) }
    }
}
