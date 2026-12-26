import AppKit
import SwiftUI

// What every page is made of, and the pages Home, Controls and More. Windows has the same numbers.

/// The gradients of what's on.
enum Fill {
    static let blue = make(Color(red: 0.353, green: 0.659, blue: 1), Color(red: 0.165, green: 0.427, blue: 0.961))
    static let violet = make(Color(red: 0.655, green: 0.545, blue: 1), Color(red: 0.416, green: 0.282, blue: 0.941))
    static func make(_ a: Color, _ b: Color) -> LinearGradient { LinearGradient(colors: [a, b], startPoint: .topLeading, endPoint: .bottomTrailing) }
}
extension Style {
    /// What's on: blue, or the color that was chosen, dark enough for white words.
    var fill: LinearGradient {
        if accent == 0 { return Fill.blue }
        let c = NSColor(tint).usingColorSpace(.sRGB) ?? .systemBlue
        func shade(_ v: CGFloat) -> Color { Color(nsColor: NSColor(hue: c.hueComponent, saturation: min(1, c.saturationComponent * 1.12), brightness: v, alpha: 1)) }
        return Fill.make(shade(0.9), shade(0.7))
    }
}

/// The ground of a tile: a breath of white, and light along its upper edge.
struct Plate: ViewModifier {
    var corner: CGFloat = 22, on = false
    @Environment(\.style) private var style
    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: corner, style: .continuous)
        content.background { ZStack { shape.fill(Color.tile); shape.fill(style.fill).opacity(on ? 1 : 0) } }
            .overlay { shape.strokeBorder(LinearGradient(stops: [.init(color: .white.opacity(0.14), location: 0), .init(color: .clear, location: 0.3)], startPoint: .top, endPoint: .bottom), lineWidth: 0.5).allowsHitTesting(false) }
            .contentShape(shape).modifier(PointerLight(corner: corner, on: style.surface.drawn == .liquid))
    }
}

struct Tile<C: View>: View {
    var on = false, corner: CGFloat = 18
    @ViewBuilder var content: C
    var body: some View {
        content.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading).padding(.horizontal, 14).foregroundStyle(.white).modifier(Plate(corner: corner, on: on))
    }
}

struct TwoLines: View {
    var symbol: String, title: String, detail: String
    var body: some View {
        HStack(spacing: 11) {
            Glyph(name: symbol, size: 17, weight: .medium).frame(width: 22)
            VStack(alignment: .leading, spacing: 1) {
                Text(title).font(Letters.face(13, .semibold)).rolls(title)
                Text(detail).font(Letters.face(11.5)).foregroundStyle(Color.dim).rolls(detail)
            }.lineLimit(1)
        }
    }
}

// MARK: Music

/// The song in one row, washed in the colors of its cover.
struct MusicRow: View {
    @ObservedObject var music: Music
    let track: Track
    var open: () -> Void
    var body: some View {
        let shape = RoundedRectangle(cornerRadius: 22, style: .continuous), two = music.tints
        HStack(spacing: 12) {
            Button(action: open) {
                HStack(spacing: 12) {
                    Cover(image: music.cover, size: 44, corner: 12).dimmed(!track.playing)
                    VStack(alignment: .leading, spacing: 0) {
                        Glide(text: track.title, size: 13).frame(height: 17)
                        Glide(text: track.artist, size: 11.5, weight: .regular).foregroundStyle(Color.dim).frame(height: 15)
                    }.turns(track.title + track.artist)
                }.contentShape(Rectangle())
            }.buttonStyle(Press(grow: 1.01))
            HStack(spacing: 8) {
                Player.button("backward.end.fill", 16, 30) { music.previous() }
                Player.button(track.playing ? "pause.fill" : "play.fill", 22, 32) { music.toggle() }
                Player.button("forward.end.fill", 16, 30) { music.next() }
            }
        }
        .padding(.leading, 10).padding(.trailing, 10).frame(height: 64)
        .background { shape.fill(LinearGradient(stops: [.init(color: two.0.opacity(0.5), location: 0), .init(color: two.1.opacity(0.3), location: 0.55), .init(color: .white.opacity(0.07), location: 1)], startPoint: .leading, endPoint: .trailing)) }
        .overlay { shape.strokeBorder(.white.opacity(0.06), lineWidth: 0.5) }
        .animation(.easeOut(duration: 0.3), value: music.tint)
    }
}
extension View {
    /// A cover steps back while its song stands still.
    func dimmed(_ d: Bool) -> some View { scaleEffect(d ? 0.88 : 1).brightness(d ? -0.15 : 0).animation(.small, value: d) }
}

/// The song on the home page, large.
struct Player: View {
    @ObservedObject var music: Music
    let track: Track
    var small: () -> Void
    /// Opens the page with everything about it.
    var more: (() -> Void)?
    @State private var lyrics = Prefs.lyrics
    static func clock(_ s: Double) -> String { let n = Int(max(0, s)); return n >= 3600 ? String(format: "%d:%02d:%02d", n / 3600, n / 60 % 60, n % 60) : String(format: "%d:%02d", n / 60, n % 60) }
    static func button(_ s: String, _ size: CGFloat, _ box: CGFloat, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Image(systemName: s).font(.system(size: size)).morphs(s).frame(width: box, height: max(34, box)) }.buttonStyle(Press())
    }
    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 16) {
                Button { music.openPlayer() } label: { Cover(image: music.cover, size: 108, corner: 20).dimmed(!track.playing) }.buttonStyle(Press()).help("Open the app it plays in")
                VStack(alignment: .leading, spacing: 0) {
                    VStack(alignment: .leading, spacing: 0) {
                        Glide(text: track.title, size: 18).frame(height: 23)
                        Glide(text: track.artist, size: 13.5, weight: .regular).foregroundStyle(music.tint == .white ? Color.dim : music.tint).frame(height: 18).padding(.top, 2)
                    }.turns(track.title + track.artist).contentShape(Rectangle()).onTapGesture { more?() }.help(more == nil ? "" : "Shuffle, repeat, volume and more")
                    Spacer(minLength: 0)
                    HStack(spacing: 14) {
                        Self.button("backward.end.fill", 21, 38) { music.previous() }.padding(.leading, -8)
                        Self.button(track.playing ? "pause.fill" : "play.fill", 31, 42) { music.toggle() }
                        Self.button("forward.end.fill", 21, 38) { music.next() }
                        Spacer(minLength: 0)
                        quiet("quote.bubble", lyrics, "Lyrics, from lrclib.net") { withAnimation(.open) { Prefs.lyrics.toggle(); lyrics = Prefs.lyrics }; if lyrics { Lyrics.shared.follow(track) }; Lyrics.shared.objectWillChange.send() }
                        quiet("rectangle.grid.1x2", false, "Show time and weather too", small)
                    }.frame(height: 42)
                }.padding(.vertical, 6)
            }.frame(height: 108)
            TimelineView(.periodic(from: .now, by: 0.5)) { now in
                let at = track.position(now.date)
                VStack(spacing: 4) {
                    Slide(value: track.length > 0 ? at / track.length : 0, tint: music.tint, height: 5, live: false, wave: track.playing) { music.seek($0 * track.length) }.frame(height: 14).disabled(track.length <= 0)
                    HStack { Text(Self.clock(at)); Spacer(); if track.length > 0 { Text("-" + Self.clock(track.length - at)) } }.font(Letters.face(11.5)).monospacedDigit().foregroundStyle(Color.dim)
                }
            }.padding(.top, 13)
        }.animation(.small, value: track.title + track.artist).animation(.small, value: music.tint)
    }
    private func quiet(_ s: String, _ on: Bool, _ help: String, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Image(systemName: s).font(.system(size: 15, weight: .medium)).foregroundStyle(on ? .white : Color.dim).frame(width: 28, height: 34) }.buttonStyle(Press()).help(help).padding(.leading, -6)
    }
}

// MARK: Home

struct HomePage: View {
    @ObservedObject var state: NotchState
    @ObservedObject var music: Music
    @ObservedObject var battery: Battery
    @ObservedObject var timer: Countdown
    @ObservedObject var weather = Weather.shared
    private static func words(_ s: NotchState) -> Bool { Prefs.lyrics && Lyrics.shared.lines?.isEmpty == false }
    static func height(_ s: NotchState) -> CGFloat {
        let large = s.music.track != nil && s.style.player
        return 30 + (large ? 156 : 186) + (s.music.track != nil && words(s) ? 83 : 0) + (DiscordCall.shared.inCall ? 54 : 0)
    }
    var body: some View {
        VStack(spacing: 10) {
            if let t = music.track, state.style.player {
                Player(music: music, track: t, small: { flip(false) }, more: state.style.musicPage ? { state.go(.music) } : nil).frame(height: 156, alignment: .top).transition(.blurReplace)
            } else {
                HStack(spacing: 10) { clock; if state.style.homeWeather { sky.aim("sky") } }.frame(height: 112).transition(.blurReplace)
                if let t = music.track { MusicRow(music: music, track: t) { flip(true) }.transition(.blurReplace) } else { glimpses.transition(.blurReplace) }
            }
            if let t = music.track, Self.words(state) { Singing(track: t).transition(.opacity) }
            CallRow(state: state).aim("call")
        }.animation(.open, value: music.track == nil).animation(.open, value: state.style.player)
    }
    private func flip(_ large: Bool) { withAnimation(.open) { Modes.shared.style.player = large } }

    private var clock: some View {
        let look = state.style
        return TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: look.seconds > 0 ? 1 : 60)) { t in
            let now = Words.time(t.date, look, seconds: look.seconds > 0)
            VStack(alignment: .leading, spacing: 0) {
                Text(now).font(Letters.face(40, look.clockWeight, look.clockLetters)).letters(look.clockLetters).monospacedDigit().tracking(-1.2).foregroundStyle(look.clockTint).rolls(now, by: t.date.timeIntervalSinceReferenceDate).minimumScaleFactor(0.5).frame(height: 44)
                Spacer(minLength: 0)
                Text(Words.weekday(t.date) + ", " + Words.day(t.date)).font(Letters.face(13, .regular, look.dateLetters)).letters(look.dateLetters).foregroundStyle(.white.opacity(0.7)).minimumScaleFactor(0.7).padding(.bottom, 4)
            }.lineLimit(1).padding(.vertical, 14).padding(.horizontal, 16).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading).modifier(Plate())
        }
    }
    private var sky: some View {
        Button { state.go(.weather) } label: {
            VStack(alignment: .leading, spacing: 0) {
                if let w = weather.now, let spot = weather.spot {
                    HStack(alignment: .top) {
                        Text(weather.degrees(w.degrees)).font(Letters.face(32, .semibold)).monospacedDigit().tracking(-1).rolls(w.degrees).frame(height: 38)
                        Spacer(minLength: 0)
                        PlainSky(sky: w.sky, size: 25).frame(height: 38)
                    }
                    Spacer(minLength: 0)
                    Text(w.sky.words).font(Letters.face(13, .semibold)).frame(height: 17)
                    Text(soon(w, spot)).font(Letters.face(11.5)).foregroundStyle(.white.opacity(0.8)).frame(height: 15)
                } else {
                    Image(systemName: "cloud.sun").font(.system(size: 25, weight: .medium)).frame(height: 38)
                    Spacer(minLength: 0)
                    Text("Weather").font(Letters.face(13, .semibold)).frame(height: 17)
                    Text(weather.spot == nil ? "Choose your town" : weather.trouble ?? "On its way").font(Letters.face(11.5)).foregroundStyle(.white.opacity(0.8)).frame(height: 15)
                }
            }.lineLimit(1).padding(.vertical, 14).padding(.horizontal, 16).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading).modifier(Air(sky: weather.now?.sky))
        }.buttonStyle(Press(grow: 1.015)).help(weather.spot?.name ?? "").animation(.open, value: weather.now == nil)
    }
    /// Rain on its way, or when the sun rises or sets next.
    private func soon(_ w: Forecast, _ spot: Spot) -> String {
        let now = Date()
        if let r = w.rain(now, within: 10_800) { return "Rain at " + Words.time(r, state.style) }
        guard let s = Sun.soon(spot, now).first(where: { $0.turn == .sunrise || $0.turn == .sunset }) else { return spot.name }
        return "\(s.turn.name) \(Words.time(s.at, state.style))"
    }
    private var glimpses: some View {
        TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: timer.active || state.lapse.running ? 1 : 20)) { now in
            let list = Array(Glimpse.all(state, now.date).filter { $0.page != .weather || !state.style.homeWeather }.prefix(2))
            HStack(spacing: 10) {
                ForEach(list) { g in
                    Button {
                        if g.symbol == "face.smiling" { state.openSettings(); return }
                        if let p = g.part { state.timerPart = p }
                        state.go(g.page)
                    } label: { Tile(corner: 22) { TwoLines(symbol: g.symbol, title: g.title, detail: g.detail) } }.buttonStyle(Press(tile: true)).transition(.blurReplace)
                }
            }.animation(.open, value: list.map(\.id))
        }.frame(height: 64)
    }
}

/// A sky in one color, for a ground that has one of its own.
struct PlainSky: View {
    var sky: Sky, size: CGFloat
    var body: some View { Image(systemName: sky.symbol.replacingOccurrences(of: ".fill", with: "")).font(.system(size: size, weight: .medium)) }
}

/// The colors of the sky at the moment.
struct Air: ViewModifier {
    var sky: Sky?
    var corner: CGFloat = 22
    private var colours: [Color] {
        func c(_ r: Double, _ g: Double, _ b: Double, _ o: Double) -> Color { Color(red: r / 255, green: g / 255, blue: b / 255).opacity(o) }
        guard let s = sky else { return [c(70, 140, 255, 0.4), c(120, 110, 240, 0.28), c(255, 170, 110, 0.2)] }
        if s.code >= 51 { return [c(62, 104, 160, 0.75), c(60, 74, 120, 0.6), c(92, 126, 150, 0.42)] }
        if !s.day { return [c(44, 58, 140, 0.8), c(72, 52, 140, 0.5), c(30, 34, 84, 0.6)] }
        if s.code >= 3 { return [c(84, 124, 180, 0.66), c(92, 102, 150, 0.5), c(150, 156, 180, 0.36)] }
        return [c(70, 140, 255, 0.62), c(120, 110, 240, 0.38), c(255, 170, 110, 0.42)]
    }
    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: corner, style: .continuous), l = colours
        content.background { shape.fill(LinearGradient(stops: [.init(color: l[0], location: 0), .init(color: l[1], location: 0.6), .init(color: l[2], location: 1)], startPoint: .topLeading, endPoint: .bottomTrailing)) }
            .overlay { shape.strokeBorder(LinearGradient(stops: [.init(color: .white.opacity(0.18), location: 0), .init(color: .clear, location: 0.3)], startPoint: .top, endPoint: .bottom), lineWidth: 0.5) }.contentShape(shape)
    }
}

// MARK: Controls

/// A button under Controls. Which ones there are, and in which order, is up to the person.
enum Knob: String, CaseIterable, Identifiable {
    case mic, shot, record, awake, lock, dark, text, color, mirror, mixer, health
    var id: String { rawValue }
    static let first = ["mic", "dark", "shot", "record", "awake", "lock", "text", "color", "mirror"]
    static func shown(_ s: NotchState) -> [Knob] { s.style.knobs.compactMap(Knob.init).filter { $0.able(s) } }
    static func spare(_ s: NotchState) -> [Knob] { allCases.filter { $0.able(s) && !s.style.knobs.contains($0.rawValue) } }
    private func able(_ s: NotchState) -> Bool { self == .mic ? s.controls.micMuted != nil : self == .mixer ? Mixer.able : self != .health }
}

struct ControlsPage: View {
    @ObservedObject var state: NotchState
    @ObservedObject var c: Controls
    @ObservedObject var recorder: Recorder
    @ObservedObject var monitor: Monitor
    @ObservedObject var music: Music
    @ObservedObject var timer: Countdown
    @State private var list = false
    @State private var held: Knob?
    /// Where in the button it was taken, and the order before.
    @State private var grip = CGPoint.zero
    @State private var before: [String] = []
    @State private var finger = CGPoint.zero
    @Namespace private var space
    private static let across = 5, gap: CGFloat = 10, tall: CGFloat = 62

    private static func rows(_ n: Int) -> CGFloat { CGFloat((n + across - 1) / across) }
    private static func block(_ n: Int) -> CGFloat { n == 0 ? 0 : rows(n) * (tall + gap) - gap }
    static func height(_ s: NotchState) -> CGFloat {
        let n = Knob.shown(s).count, more = s.editing ? Knob.spare(s).count : 0, top: CGFloat = 26 + gap
        if s.controlPart == 1 { return top + block(n) + 30 + (more == 0 ? 0 : 26 + block(more) + gap) }
        if s.controlPart == 2 { return top + 170 }
        return top + 156 + (s.music.track != nil ? 74 : 0) + (DiscordCall.shared.row ? 52 : 0)
    }

    var body: some View {
        VStack(spacing: Self.gap) {
            HStack(spacing: 0) { Parts(names: ["Main", "Tools", "This Mac"], at: state.controlPart) { state.editing = false; state.controlPart = $0 }; Spacer(minLength: 0) }.frame(height: 26)
            Group { switch state.controlPart { case 1: tools; case 2: HealthRow(monitor: monitor).aim("health"); default: main } }.transition(.blurReplace)
        }
        .onDisappear { state.editing = false }
    }
    private var main: some View {
        VStack(spacing: Self.gap) {
            HStack(spacing: Self.gap) {
                connections
                HStack(spacing: Self.gap) {
                    if let b = c.brightness { Pillar(value: Double(b), symbol: "sun.max.fill") { c.setBrightness(Float($0)) }.frame(width: 90).help("Brightness") }
                    Pillar(value: c.muted ? 0 : Double(c.volume), symbol: c.muted || c.volume == 0 ? "speaker.slash.fill" : "speaker.wave.2.fill", tap: { c.toggleMute() }, hold: Mixer.able ? { Move.tile = CGRect(x: state.openWidth - 2 * NotchState.inset - 90, y: 0, width: 90, height: 156); state.go(.mixer) } : nil) { c.setVolume(Float($0)) }.frame(width: 90).help("Volume. Hold it for each app.")
                }.fixedSize(horizontal: true, vertical: false).aim("sliders")
            }.frame(height: 156)
            if let t = music.track { MusicRow(music: music, track: t) { if state.style.musicPage { state.go(.music) } else { Modes.shared.style.player = true; state.go(.home) } }.transition(.blurReplace) }
            DiscordRow(state: state).aim("discord")
        }.animation(.open, value: music.track == nil)
    }
    private var tools: some View {
        VStack(spacing: Self.gap) {
            knobs.aim("knobs")
            if state.editing { spare.transition(.opacity) }
            Button { withAnimation(.open) { state.editing.toggle() } } label: { Text(state.editing ? "Done" : "Edit").font(Letters.face(12, .semibold)).foregroundStyle(state.editing ? .white : Color.dim).padding(.horizontal, 14).frame(height: 22).contentShape(Rectangle()) }.buttonStyle(Press()).frame(height: 20)
        }
    }

    // Wi-Fi, Bluetooth and the focus timer

    private var connections: some View {
        ZStack {
            if list { devices.transition(.blurReplace) } else {
                VStack(spacing: 0) {
                    if let w = c.wifi {
                        wire(w ? "wifi" : "wifi.slash", "Wi-Fi", w ? "On" : "Off", w, toggle: { if c.toggleWifi() { state.did(c.wifi == true ? "Wi-Fi is on" : "Wi-Fi is off") } else { state.did("macOS didn't allow it", bad: true) } }) {
                            if let u = URL(string: "x-apple.systempreferences:com.apple.wifi-settings-extension") { NSWorkspace.shared.open(u) }
                        }
                    }
                    wire("dot.radiowaves.left.and.right", "Bluetooth", blue, monitor.power == true, toggle: { monitor.toggleBluetooth() }) { withAnimation(Move.grow) { list = true } }
                    TimelineView(.periodic(from: .now, by: 20)) { _ in
                        wire("moon.fill", "Focus timer", focus, focused, violet: true, toggle: flipFocus) { state.timerPart = 0; state.go(.timer) }
                    }
                }.padding(.vertical, 6).transition(.blurReplace)
            }
        }.frame(maxWidth: .infinity, maxHeight: .infinity).modifier(Plate())
    }
    private var blue: String {
        guard monitor.power != false else { return "Off" }
        guard let g = monitor.gadgets.first(where: \.worn) ?? monitor.gadgets.first else { return monitor.power == nil ? "Looking" : "On" }
        return g.name + (g.battery.map { ", \($0)%" } ?? "")
    }
    private var focused: Bool { timer.active && state.style.focus }
    private var focus: String { !focused ? "Off" : timer.held != nil ? "Paused" : "Until " + Words.time(Date().addingTimeInterval(timer.left()), state.style) }
    /// macOS doesn't let an app switch its own Focus, so it's the notch's timer without pop-ups.
    private func flipFocus() {
        withAnimation(.small) {
            if focused { timer.stop(); Modes.shared.style.focus = false } else { Modes.shared.style.focus = true; if !timer.active { timer.start(1500) } }
        }
    }
    private func wire(_ s: String, _ title: String, _ detail: String, _ on: Bool, violet: Bool = false, toggle: @escaping () -> Void, open: @escaping () -> Void) -> some View {
        HStack(spacing: 11) {
            Button(action: toggle) {
                Hop(name: s).font(.system(size: 15, weight: .medium)).matchedGeometryEffect(id: "icon " + title, in: space, properties: .position).frame(width: 34, height: 34)
                    .background { ZStack { Circle().fill(.white.opacity(0.13)); Circle().fill(violet ? Fill.violet : Fill.blue).opacity(on ? 1 : 0) } }.contentShape(Circle())
            }.buttonStyle(Press(grow: 1.06)).accessibilityLabel(title)
            Button(action: open) {
                VStack(alignment: .leading, spacing: 0) {
                    Text(title).font(Letters.face(13, .semibold)).frame(height: 17).matchedGeometryEffect(id: title, in: space, properties: .position, anchor: .leading)
                    Text(detail).font(Letters.face(11.5)).foregroundStyle(Color.dim).frame(height: 15).contentTransition(.interpolate)
                }.lineLimit(1).frame(maxWidth: .infinity, alignment: .leading).contentShape(Rectangle())
            }.buttonStyle(Press(grow: 1.02))
        }.padding(.horizontal, 14).frame(maxHeight: .infinity).animation(.small, value: on).animation(.small, value: detail)
    }
    /// What's connected and what was before. A click connects or disconnects.
    private var devices: some View {
        VStack(spacing: 2) {
            Button { withAnimation(Move.grow) { list = false } } label: {
                HStack(spacing: 6) { Image(systemName: "chevron.left").font(.system(size: 11, weight: .bold)).foregroundStyle(Color.dim); Image(systemName: "dot.radiowaves.left.and.right").font(.system(size: 12, weight: .medium)).matchedGeometryEffect(id: "icon Bluetooth", in: space, properties: .position).frame(width: 20); Text("Bluetooth").font(Letters.face(13, .semibold)).frame(height: 17).matchedGeometryEffect(id: "Bluetooth", in: space, properties: .position, anchor: .leading); Spacer(minLength: 0) }.frame(height: 30).contentShape(Rectangle())
            }.buttonStyle(Press(grow: 1.01))
            let all = monitor.gadgets.map { ($0, true) } + monitor.paired.map { ($0, false) }
            if all.isEmpty { Text(monitor.power == false ? "Bluetooth is off" : "No devices yet").font(Letters.face(11.5)).foregroundStyle(Color.dim).frame(maxWidth: .infinity, maxHeight: .infinity) }
            else {
                ScrollView { VStack(spacing: 0) { ForEach(all, id: \.0.id) { g, here in
                    Button { if here { monitor.disconnect(g) } else { monitor.connect(g) } } label: {
                        HStack(spacing: 9) {
                            Image(systemName: g.symbol).font(.system(size: 13, weight: .medium)).frame(width: 20)
                            Text(g.name).font(Letters.face(12, .medium)).truncationMode(.tail)
                            Spacer(minLength: 4)
                            Text(g.leaving ? "Wait" : here ? g.battery.map { "\($0)%" } ?? "On" : "Connect").font(Letters.face(11.5)).foregroundStyle(Color.dim).fixedSize()
                        }.lineLimit(1).foregroundStyle(here ? .white : .white.opacity(0.75)).frame(height: 30).contentShape(Rectangle())
                    }.buttonStyle(Press(grow: 1.01)).disabled(g.leaving).help(here ? "Disconnect" : "Connect")
                } } }.scrollIndicators(.never)
            }
        }.padding(.horizontal, 14).padding(.vertical, 6)
    }

    // The buttons

    private var knobs: some View {
        let l = Knob.shown(state)
        return GeometryReader { g in
            let w = (g.size.width - Self.gap * CGFloat(Self.across - 1)) / CGFloat(Self.across)
            ZStack(alignment: .topLeading) {
                ForEach(Array(l.enumerated()), id: \.element) { i, k in
                    // A short last row fills the whole width when it's the only one.
                    let n = l.count < Self.across ? l.count : Self.across, wide = l.count < Self.across ? (g.size.width - Self.gap * CGFloat(n - 1)) / CGFloat(n) : w
                    let spot = CGPoint(x: CGFloat(i % n) * (wide + Self.gap), y: CGFloat(i / n) * (Self.tall + Self.gap)), up = held == k
                    let x: CGFloat = up ? finger.x - grip.x : spot.x, y: CGFloat = up ? finger.y - grip.y : spot.y
                    // The others make room one after the other.
                    let ease: Animation? = up ? nil : Animation.hand(22, 0.85).delay(0.015 * Double(i % n))
                    knob(k, CGRect(origin: spot, size: CGSize(width: wide, height: Self.tall)), g).frame(width: wide, height: Self.tall)
                        .overlay(alignment: .topLeading) { if state.editing { badge("minus") { drop(k) }.offset(x: -5, y: -5).transition(.scale.combined(with: .opacity)) } }
                        .scaleEffect(up ? 1.04 : 1).shadow(color: .black.opacity(up ? 0.4 : 0), radius: up ? 18 : 4, y: up ? 6 : 1)
                        .offset(x: x, y: y).zIndex(up ? 1 : 0).animation(ease, value: i)
                        .gesture(DragGesture(minimumDistance: 2, coordinateSpace: .named("knobs")).onChanged { d in
                            finger = d.location
                            if held != k { grip = CGPoint(x: d.startLocation.x - spot.x, y: d.startLocation.y - spot.y); before = Modes.shared.style.knobs; withAnimation(.easeOut(duration: 0.12)) { held = k } }
                            let to = max(0, min(l.count - 1, Int(max(0, d.location.y) / (Self.tall + Self.gap)) * n + max(0, min(n - 1, Int(d.location.x / (wide + Self.gap))))))
                            if to != i { move(k, l[to]) }
                        }.onEnded { _ in withAnimation(.hand(24, 0.8)) { held = nil }; moved() }, including: state.editing ? .all : .subviews)
                }
            }.coordinateSpace(name: "knobs").animation(.small, value: l)
        }.frame(height: Self.block(l.count))
    }
    private var spare: some View {
        let l = Knob.spare(state)
        return Group { if !l.isEmpty {
            VStack(spacing: 8) {
                HStack(spacing: 10) { Text("Click to add, drag to move").font(Letters.face(11.5)).foregroundStyle(Color.dim); UndoWord(.knobs) }.frame(height: 18)
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: Self.gap), count: Self.across), spacing: Self.gap) {
                    ForEach(l) { k in
                        Button { withAnimation(.open) { Modes.shared.style.knobs.append(k.rawValue) } } label: { face(k).frame(height: Self.tall).opacity(0.7).overlay(alignment: .topLeading) { mark("plus").offset(x: -5, y: -5) } }.buttonStyle(Press(tile: true))
                    }
                }
            }
        } }
    }
    private func drop(_ k: Knob) {
        guard let at = Modes.shared.style.knobs.firstIndex(of: k.rawValue) else { return }
        withAnimation(.gap) { Modes.shared.style.knobs.removeAll { $0 == k.rawValue } }
        Undo.shared.keep(.knobs) { Modes.shared.style.knobs = Places.back(Modes.shared.style.knobs, [(at: at, one: k.rawValue)]) }
    }
    /// The old order can be had back, as long as it's still about the same buttons.
    private func moved() {
        let old = before
        guard old != Modes.shared.style.knobs, !old.isEmpty else { return }
        Undo.shared.keep(.knobs) { if Set(Modes.shared.style.knobs) == Set(old) { Modes.shared.style.knobs = old } }
    }
    private func move(_ k: Knob, _ to: Knob) {
        var l = Modes.shared.style.knobs
        guard let a = l.firstIndex(of: k.rawValue), let b = l.firstIndex(of: to.rawValue) else { return }
        l.insert(l.remove(at: a), at: b)
        withAnimation(.small) { Modes.shared.style.knobs = l }
    }
    private func mark(_ s: String) -> some View { Image(systemName: s).font(.system(size: 9, weight: .heavy)).foregroundStyle(.black).frame(width: 18, height: 18).background(Circle().fill(.white)) }
    private func badge(_ s: String, _ go: @escaping () -> Void) -> some View { Button(action: go) { mark(s).padding(4).contentShape(Circle()) }.buttonStyle(Press()).padding(-4).help("Remove") }

    /// `at` is where it lies among the others, so that its page can grow out of it.
    @ViewBuilder private func knob(_ k: Knob, _ at: CGRect, _ g: GeometryProxy) -> some View {
        if state.editing { face(k) } else {
            Button { let all = g.frame(in: .named("page")); Move.tile = at.offsetBy(dx: all.minX, dy: all.minY); press(k) } label: { face(k) }.buttonStyle(Press(tile: true)).help(help(k))
        }
    }
    private func face(_ k: Knob) -> some View {
        let (s, t, on) = look(k)
        return VStack(spacing: 5) {
            Hop(name: s).font(.system(size: 18, weight: .medium)).frame(height: 22)
            Text(t).font(Letters.face(11, .medium)).foregroundStyle(.white.opacity(on ? 1 : 0.77)).lineLimit(1).minimumScaleFactor(0.8).contentTransition(.interpolate)
        }.padding(.horizontal, 4).frame(maxWidth: .infinity, maxHeight: .infinity).modifier(Plate(corner: 20, on: on)).animation(.small, value: on).animation(.small, value: t)
    }
    private func look(_ k: Knob) -> (String, String, Bool) {
        switch k {
        case .mic: return (c.micMuted == true ? "mic.slash" : "mic", c.micMuted == true ? "Mic is off" : "Mute mic", c.micMuted == true)
        case .shot: return ("camera.viewfinder", "Screenshot", false)
        case .record: return (state.taping ? "stop.fill" : "record.circle", state.taping ? "Stop" : recorder.state == .saving ? "Saving" : "Record", state.taping)
        case .awake: return ("cup.and.saucer", "Awake", c.awake)
        case .lock: return ("lock", "Lock", false)
        case .dark: return (c.dark ? "sun.max" : "moon", c.dark ? "Light mode" : "Dark mode", false)
        case .text: return ("text.viewfinder", "Copy text", false)
        case .color: return ("eyedropper", "Pick color", false)
        case .mirror: return ("person.crop.square", "Mirror", false)
        case .mixer: return ("slider.vertical.3", "App volume", false)
        case .health: return ("cpu", "This Mac", false)
        }
    }
    private func help(_ k: Knob) -> String {
        switch k {
        case .awake: return "The Mac doesn't fall asleep"
        case .record: return "Record the screen, Control Option R"
        case .text: return "Copy words from the screen, Control Option T"
        case .color: return "Copy a color from the screen, Control Option C"
        case .health: return "How busy the Mac is"
        default: return ""
        }
    }
    private func press(_ k: Knob) {
        switch k {
        case .mic: c.toggleMic(); state.did(c.micMuted == true ? "Mic is off" : "Mic is on")
        case .shot: c.screenshot()
        case .record: state.tool(.record)
        case .awake: let was = c.awake; c.toggleAwake(); state.did(c.awake ? "Staying awake" : "May sleep again", bad: was == c.awake)
        case .lock: Unlocker.lockNow()
        case .dark: c.toggleDark(); state.did(c.dark ? "Dark mode is on" : "Light mode is on")
        case .text: state.tool(.text)
        case .color: state.tool(.color)
        case .mirror: state.go(.mirror)
        case .mixer: state.go(.mixer)
        case .health: state.go(.health)
        }
    }
}

/// A tall slider that fills from below. It's dragged anywhere, or turned with the wheel.
struct Pillar: View {
    var value: Double, symbol: String
    /// A click on the picture, and holding still.
    var tap: (() -> Void)?, hold: (() -> Void)?
    var change: (Double) -> Void
    @State private var from: Double?
    @State private var wait: DispatchWorkItem?
    @State private var moved = false
    @State private var shown = false
    init(value: Double, symbol: String, tap: (() -> Void)? = nil, hold: (() -> Void)? = nil, change: @escaping (Double) -> Void) { (self.value, self.symbol, self.tap, self.hold, self.change) = (value, symbol, tap, hold, change) }

    var body: some View {
        GeometryReader { g in
            let h = g.size.height, v = max(0, min(1, value))
            ZStack(alignment: .bottom) {
                Color.white.opacity(0.1)
                Rectangle().fill(LinearGradient(colors: [.white.opacity(0.98), .white.opacity(0.86)], startPoint: .top, endPoint: .bottom)).frame(height: h * v)
                Image(systemName: symbol).font(.system(size: 20, weight: .medium)).morphs(symbol).foregroundStyle(h * v > 32 ? Color(red: 0.227, green: 0.239, blue: 0.271) : .white).frame(height: 24).padding(.bottom, 15)
                Text("\(Int((v * 100).rounded()))").font(Letters.face(12, .semibold)).monospacedDigit().foregroundStyle(v > 0.86 ? .black.opacity(0.6) : .white.opacity(0.8)).frame(maxHeight: .infinity, alignment: .top).padding(.top, 13).opacity(shown ? 1 : 0)
            }
            .frame(width: g.size.width, height: h).clipShape(RoundedRectangle(cornerRadius: 22, style: .continuous)).contentShape(Rectangle())
            .overlay { RoundedRectangle(cornerRadius: 22, style: .continuous).strokeBorder(LinearGradient(stops: [.init(color: .white.opacity(0.14), location: 0), .init(color: .clear, location: 0.3)], startPoint: .top, endPoint: .bottom), lineWidth: 0.5) }
            .scaleEffect(x: from == nil ? 1 : 0.985, y: from == nil ? 1 : 1.015).animation(.small, value: from == nil).animation(from == nil ? .small : nil, value: value).animation(.easeOut(duration: 0.15), value: shown)
            .gesture(DragGesture(minimumDistance: 0).onChanged { d in
                if from == nil {
                    from = v; moved = false
                    if let hold {
                        let w = DispatchWorkItem { if !moved { from = nil; shown = false; hold() } }
                        wait = w; DispatchQueue.main.asyncAfter(deadline: .now() + 0.45, execute: w)
                    }
                }
                guard moved || abs(d.translation.height) > 2 else { return }
                if !moved { moved = true; shown = true; wait?.cancel() }
                let began: Double = from ?? v, by: Double = Double(d.translation.height) / Double(h), next: Double = began - by
                change(max(0, min(1, next)))
            }.onEnded { d in
                let still = !moved && from != nil
                wait?.cancel(); from = nil; shown = false
                guard still else { return }
                // A click goes there, or on the picture to what it does.
                if let tap, d.location.y > h - 44 { tap() } else { let to = Double(1 - d.location.y / h); withAnimation(.open) { change(max(0.0, min(1.0, to))) } }
            })
            .background(Wheel { change(max(0, min(1, value + $0 / 160))) })
        }
    }
}

/// Listens to the wheel while the pointer is over it, without taking clicks away.
private struct Wheel: NSViewRepresentable {
    var turned: (Double) -> Void
    final class Ear: NSView {
        var turned: (Double) -> Void = { _ in }
        private var watch: Any?
        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            if let watch { NSEvent.removeMonitor(watch) }
            watch = window == nil ? nil : NSEvent.addLocalMonitorForEvents(matching: .scrollWheel) { [weak self] e in
                guard let self, e.window === self.window, self.bounds.contains(self.convert(e.locationInWindow, from: nil)) else { return e }
                let d = e.scrollingDeltaY * (e.hasPreciseScrollingDeltas ? 1 : 8)
                self.turned(e.isDirectionInvertedFromDevice ? -d : d)
                return nil
            }
        }
        deinit { if let watch { NSEvent.removeMonitor(watch) } }
        override func hitTest(_ p: NSPoint) -> NSView? { nil }
    }
    func makeNSView(context: Context) -> Ear { Ear() }
    func updateNSView(_ v: Ear, context: Context) { v.turned = turned }
}

/// How busy the Mac is, opened from the controls.
struct HealthPage: View {
    @ObservedObject var monitor: Monitor
    var back: () -> Void
    var body: some View { VStack(spacing: 10) { Heading(title: "This Mac", symbol: "cpu", back: back); HealthRow(monitor: monitor).modifier(AfterTile()) }.modifier(Grown()) }
}

// MARK: More

/// The pages that have no place in the row.
struct MorePage: View {
    @ObservedObject var state: NotchState
    static func height(_ n: Int) -> CGFloat { 30 + CGFloat(max(1, (n + 3) / 4)) * 94 - 10 }
    var body: some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 4), spacing: 10) {
            ForEach(state.rest) { p in
                Button { state.go(p) } label: {
                    VStack(spacing: 9) { Glyph(name: p.symbol, size: 22, weight: .medium).frame(height: 28); Text(p.name).font(Letters.face(12, .semibold)).lineLimit(1) }
                        .frame(maxWidth: .infinity).frame(height: 84).modifier(Plate())
                }.buttonStyle(Press(tile: true))
            }
        }
    }
}
