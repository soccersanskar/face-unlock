import AppKit
import SwiftUI

// What every page is made of, and the pages Home, Controls and More.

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

/// The ground of a tile: a breath of white, without a border. All cards are rounded alike.
struct Plate: ViewModifier {
    static let card: CGFloat = 18
    var corner: CGFloat = Plate.card, on = false
    @Environment(\.style) private var style
    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: corner, style: .continuous)
        content.background { ZStack { shape.fill(Color.tile); shape.fill(style.fill).opacity(on ? 1 : 0) } }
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
    var tint = Color.white
    var body: some View {
        HStack(spacing: 11) {
            Glyph(name: symbol, size: 17, weight: .medium).foregroundStyle(tint).frame(width: 22)
            VStack(alignment: .leading, spacing: 1) {
                Text(title).font(Letters.face(13, .semibold)).rolls(title)
                Text(detail).font(Letters.face(11.5)).foregroundStyle(Color.dim).rolls(detail)
            }.lineLimit(1)
        }
    }
}

// MARK: Music

extension View {
    /// A cover steps back while its song stands still.
    func dimmed(_ d: Bool) -> some View { scaleEffect(d ? 0.88 : 1).brightness(d ? -0.15 : 0).animation(.small, value: d) }
}

/// What every music player is made of.
enum Player {
    static func clock(_ s: Double) -> String { let n = Int(max(0, s)); return n >= 3600 ? String(format: "%d:%02d:%02d", n / 3600, n / 60 % 60, n % 60) : String(format: "%d:%02d", n / 60, n % 60) }
    static func button(_ s: String, _ size: CGFloat, _ box: CGFloat, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Image(systemName: s).font(.system(size: size)).morphs(s).frame(width: box, height: max(34, box)) }.buttonStyle(Press())
    }
}

/// Tiles come one after another when their page opens. It's one short fade each, and nothing runs afterwards.
struct Arrives: ViewModifier {
    var n: Int
    @State private var here = Alive.flat
    init(_ n: Int) { self.n = n }
    func body(content: Content) -> some View {
        content.opacity(here || Move.still ? 1 : 0).offset(y: here || Move.still ? 0 : 7)
            .onAppear { if !here { withAnimation(Move.page.delay(0.025 * Double(n))) { here = true } } }
    }
}

// MARK: Home

struct HomePage: View {
    @ObservedObject var state: NotchState
    @ObservedObject var battery: Battery
    @ObservedObject var music: Music
    @ObservedObject var weather = Weather.shared
    @ObservedObject var agenda = Agenda.shared
    /// The time, the date, the weather, what's next and the battery. A call adds its buttons while it lasts.
    static func height(_ s: NotchState) -> CGFloat { 30 + 112 + 70 + (DiscordCall.shared.inCall ? 54 : 0) + (song(s) ? 64 : 0) + Extras.height(s, "homePresets", "homeTodo") }
    /// With the music page switched off, what plays still has a way in from here.
    private static func song(_ s: NotchState) -> Bool { !s.style.musicPage && s.music.track != nil }
    var body: some View {
        VStack(spacing: 10) {
            HStack(spacing: 10) { clock.modifier(Arrives(0)); if state.style.homeWeather { sky.aim("sky").modifier(Arrives(1)) } }.frame(height: 112)
            TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: 20)) { t in
                HStack(spacing: 10) {
                    event(t.date).modifier(Arrives(2))
                    if let p = battery.power { charge(p).modifier(Arrives(3)) }
                }
            }.frame(height: 60)
            if !state.style.musicPage, let t = music.track {
                Button { state.go(.music) } label: { Tile { TwoLines(symbol: "music.note", title: t.title, detail: t.artist, tint: state.style.tint) } }.buttonStyle(Press(tile: true)).frame(height: 54)
            }
            CallRow(state: state).aim("call")
            Extras(state: state, presets: "homePresets", todo: "homeTodo")
        }
    }
    /// The next event, or without one the date and the week.
    private func event(_ now: Date) -> some View {
        let m = state.style.calendar ? agenda.list.first : nil, when = m.map { $0.when(now) } ?? ""
        let title: String = m?.title ?? Words.day(now)
        let detail: String = m == nil ? "Week \(Calendar(identifier: .iso8601).component(.weekOfYear, from: now))" : when.prefix(1).uppercased() + when.dropFirst()
        return Button { if state.style.calendar { state.go(.calendar) } } label: {
            Tile { TwoLines(symbol: "calendar", title: title, detail: detail, tint: state.style.tint) }
        }.buttonStyle(Press(tile: true))
    }
    private func charge(_ p: Power) -> some View {
        Button { state.go(.controls) } label: {
            Tile { TwoLines(symbol: p.plugged ? "bolt.fill" : "battery.75percent", title: "\(p.percent)%", detail: p.minutes.map { "\($0 / 60) h \($0 % 60) min \(p.plugged ? "to full" : "left")" } ?? (p.plugged ? "Plugged in" : "On battery"), tint: p.percent <= 20 && !p.plugged ? .orange : .green) }
        }.buttonStyle(Press(tile: true))
    }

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
}

/// A sky in one color, for a ground that has one of its own.
struct PlainSky: View {
    var sky: Sky, size: CGFloat
    var body: some View { Image(systemName: sky.symbol.replacingOccurrences(of: ".fill", with: "")).font(.system(size: size, weight: .medium)) }
}

/// The colors of the sky at the moment.
struct Air: ViewModifier {
    var sky: Sky?
    var corner: CGFloat = Plate.card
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
            .contentShape(shape)
    }
}

// MARK: Controls

/// A button under Controls. Which ones there are, and in which order, is up to the person.
enum Knob: String, CaseIterable, Identifiable {
    case mic, shot, record, awake, lock, dark, text, color, mirror, mixer, health
    var id: String { rawValue }
    static let first = ["mic", "shot", "record", "awake", "lock", "dark", "text", "color", "mirror", "mixer"]
    static func shown(_ s: NotchState) -> [Knob] { s.style.knobs.compactMap(Knob.init).filter { $0.able(s) } }
    static func spare(_ s: NotchState) -> [Knob] { allCases.filter { $0.able(s) && !s.style.knobs.contains($0.rawValue) } }
    private func able(_ s: NotchState) -> Bool { self == .mic ? s.controls.micMuted != nil : self == .mixer ? Mixer.able : self != .health }
}

struct ControlsPage: View {
    @ObservedObject var state: NotchState
    @ObservedObject var c: Controls
    @ObservedObject var recorder: Recorder
    @ObservedObject var monitor: Monitor
    @ObservedObject var timer: Countdown
    @State private var list = false
    /// The switch that the pointer is on.
    @State private var pointed: String?
    @State private var held: Knob?
    /// Where in the button it was taken, and the order before.
    @State private var grip = CGPoint.zero
    @State private var before: [String] = []
    @State private var finger = CGPoint.zero
    private static let across = 4, gap: CGFloat = 10, tall: CGFloat = 66, slider: CGFloat = 44

    private static func rows(_ n: Int) -> CGFloat { CGFloat((n + across - 1) / across) }
    private static func block(_ n: Int) -> CGFloat { n == 0 ? 0 : rows(n) * (tall + gap) - gap }
    /// Wi-Fi, Bluetooth and the focus timer come before the buttons, in the same grid.
    private static func lead(_ c: Controls) -> Int { c.wifi == nil ? 2 : 3 }
    /// Main has two rows: the switches and the first buttons. The other buttons are under Tools.
    private static func main(_ s: NotchState) -> [Knob] { Array(Knob.shown(s).prefix(2 * across - lead(s.controls))) }
    private static func more(_ s: NotchState) -> [Knob] { Array(Knob.shown(s).dropFirst(2 * across - lead(s.controls))) }
    private static func gridHeight(_ s: NotchState) -> CGFloat { s.controlPart == 1 ? block(max(1, more(s).count)) : block(lead(s.controls) + main(s).count) }
    static func height(_ s: NotchState) -> CGFloat {
        let top: CGFloat = 30 + 32 + gap
        if s.controlPart == 2 { return top + 132 + (Edition.face ? gap + 52 : 0) }
        let spare = s.editing ? Knob.spare(s).count : 0
        let below = gap + 16 + (spare == 0 ? 0 : gap + 26 + block(spare))
        if s.controlPart == 1 { return top + gridHeight(s) + below }
        let sliders = (s.controls.brightness == nil ? 1 : 2) * (slider + gap)
        return top + sliders + gridHeight(s) + below + (DiscordCall.shared.row ? 52 : 0)
    }

    var body: some View {
        VStack(spacing: Self.gap) {
            Parts(names: ["Main", "Tools", "This Mac"], at: state.controlPart) { state.editing = false; list = false; state.controlPart = $0 }.frame(height: 32)
            Group {
                switch state.controlPart {
                case 1: buttons
                case 2: thisMac
                default: home
                }
            }.transition(.blurReplace)
        }
        .onDisappear { state.editing = false }
    }
    private var home: some View {
        VStack(spacing: Self.gap) {
            sliders.aim("sliders")
            Group { if list { devices.transition(.blurReplace) } else { grid(Self.main(state), lead: Self.lead(c)).transition(.blurReplace) } }
                .frame(height: Self.gridHeight(state))
            editor
            DiscordRow(state: state).aim("discord")
        }
    }
    private var buttons: some View {
        VStack(spacing: Self.gap) {
            Group {
                if Self.more(state).isEmpty { Text("Edit on Main adds more buttons").font(Letters.face(11.5)).foregroundStyle(Color.dim).frame(maxWidth: .infinity, maxHeight: .infinity) }
                else { grid(Self.more(state), lead: 0) }
            }.frame(height: Self.gridHeight(state)).aim("knobs")
            editor
        }
    }
    private var thisMac: some View {
        VStack(spacing: Self.gap) {
            HealthRow(monitor: monitor).aim("health")
            if Edition.face {
                Button { state.openSettings() } label: { Tile { TwoLines(symbol: "faceid", title: "Face unlock", detail: state.faceReady ? "On" : "Set up") }.frame(height: 52) }.buttonStyle(Press(tile: true))
            }
        }
    }
    @ViewBuilder private var editor: some View {
        if state.editing { spare.transition(.opacity) }
        Button { withAnimation(.open) { list = false; state.editing.toggle() } } label: { Text(state.editing ? "Done" : "Edit").font(Letters.face(12, .semibold)).foregroundStyle(state.editing ? .white : Color.dim).padding(.horizontal, 14).frame(height: 16).contentShape(Rectangle()) }.buttonStyle(Press())
    }
    private var sliders: some View {
        VStack(spacing: Self.gap) {
            if let b = c.brightness {
                ThickSlider(value: Double(b), symbol: "sun.max.fill", name: "Brightness") { c.setBrightness(Float($0)) }.frame(height: Self.slider).modifier(Arrives(0))
            }
            ThickSlider(value: c.muted ? 0 : Double(c.volume), symbol: c.muted || c.volume == 0 ? "speaker.slash.fill" : "speaker.wave.2.fill", name: "Volume", tap: { c.toggleMute() }, hold: Mixer.able ? {
                Move.tile = CGRect(x: 0, y: c.brightness == nil ? 0 : Self.slider + Self.gap, width: state.openWidth - 2 * NotchState.inset, height: Self.slider); state.go(.mixer)
            } : nil) { c.setVolume(Float($0)) }.frame(height: Self.slider).help("Volume. Hold it for each app.").modifier(Arrives(1))
        }
    }

    // Wi-Fi, Bluetooth and the focus timer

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
    /// A click switches it, and the dots lead to more about it.
    private func wire(_ s: String, _ title: String, _ detail: String, _ on: Bool, toggle: @escaping () -> Void, open: @escaping () -> Void) -> some View {
        Button(action: toggle) {
            VStack(spacing: 5) {
                Hop(name: s).font(.system(size: 18, weight: .medium)).frame(height: 22)
                Text(title).font(Letters.face(11, .medium)).foregroundStyle(.white.opacity(on ? 1 : 0.77)).lineLimit(1).minimumScaleFactor(0.8).contentTransition(.interpolate)
            }.padding(.horizontal, 4).frame(maxWidth: .infinity, maxHeight: .infinity).modifier(Plate(on: on))
        }
        .buttonStyle(Press(tile: true)).help(detail).accessibilityValue(detail)
        // While it's pointed at, the dots lead to more.
        .overlay(alignment: .topTrailing) {
            Button(action: open) { Image(systemName: "ellipsis").font(.system(size: 10, weight: .bold)).foregroundStyle(.white.opacity(0.7)).frame(width: 28, height: 22).contentShape(Rectangle()) }.buttonStyle(Press()).help("More about " + title).opacity(pointed == String(s.prefix(3)) ? 1 : 0)
        }
        .onHover { h in withAnimation(.small) { if h { pointed = String(s.prefix(3)) } else if pointed == String(s.prefix(3)) { pointed = nil } } }
        .contextMenu { Button("More about " + title, action: open) }
        .animation(.small, value: on).animation(.small, value: title)
    }
    @ViewBuilder private func fixed(_ i: Int) -> some View {
        // Without Wi-Fi the others move up.
        switch i + 3 - Self.lead(c) {
        case 0:
            let w = c.wifi == true
            wire(w ? "wifi" : "wifi.slash", "Wi-Fi", w ? "On" : "Off", w, toggle: { if c.toggleWifi() { state.did(c.wifi == true ? "Wi-Fi is on" : "Wi-Fi is off") } else { state.did("macOS didn't allow it", bad: true) } }) {
                if let u = URL(string: "x-apple.systempreferences:com.apple.wifi-settings-extension") { NSWorkspace.shared.open(u) }
            }
        case 1:
            wire("dot.radiowaves.left.and.right", "Bluetooth", blue, monitor.power == true, toggle: { monitor.toggleBluetooth() }) { withAnimation(Move.grow) { list = true } }
        default:
            TimelineView(.periodic(from: .now, by: 20)) { _ in
                wire("moon.fill", focused ? focus : "Focus", focus, focused, toggle: flipFocus) { state.timerPart = 0; state.go(.timer) }
            }
        }
    }
    /// What's connected and what was before. A click connects or disconnects.
    private var devices: some View {
        VStack(spacing: 2) {
            Button { withAnimation(Move.grow) { list = false } } label: {
                HStack(spacing: 6) { Image(systemName: "chevron.left").font(.system(size: 11, weight: .bold)).foregroundStyle(Color.dim); Image(systemName: "dot.radiowaves.left.and.right").font(.system(size: 12, weight: .medium)).frame(width: 20); Text("Bluetooth").font(Letters.face(13, .semibold)).frame(height: 17); Spacer(minLength: 0) }.frame(height: 30).contentShape(Rectangle())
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
        }.padding(.horizontal, 14).padding(.vertical, 6).modifier(Plate())
    }

    // The buttons

    /// `l` is one part of the buttons, so a button is only dragged among those that are seen with it.
    private func grid(_ l: [Knob], lead: Int) -> some View {
        GeometryReader { g in
            let n = Self.across, wide = (g.size.width - Self.gap * CGFloat(n - 1)) / CGFloat(n)
            let spot: (Int) -> CGPoint = { j in CGPoint(x: CGFloat(j % n) * (wide + Self.gap), y: CGFloat(j / n) * (Self.tall + Self.gap)) }
            ZStack(alignment: .topLeading) {
                ForEach(0..<lead, id: \.self) { i in
                    fixed(i).frame(width: wide, height: Self.tall).offset(x: spot(i).x, y: spot(i).y).opacity(state.editing ? 0.45 : 1).disabled(state.editing).modifier(Arrives(2 + i))
                }
                ForEach(Array(l.enumerated()), id: \.element) { i, k in
                    let home = spot(lead + i), up = held == k
                    let x: CGFloat = up ? finger.x - grip.x : home.x, y: CGFloat = up ? finger.y - grip.y : home.y
                    // The others make room one after the other.
                    let ease: Animation? = up ? nil : Animation.hand(22, 0.85).delay(0.015 * Double(i % n))
                    knob(k, CGRect(origin: home, size: CGSize(width: wide, height: Self.tall)), g).frame(width: wide, height: Self.tall)
                        .overlay(alignment: .topLeading) { if state.editing { badge("minus") { drop(k) }.offset(x: -5, y: -5).transition(.scale.combined(with: .opacity)) } }
                        .scaleEffect(up ? 1.04 : 1).shadow(color: .black.opacity(up ? 0.4 : 0), radius: up ? 18 : 0, y: up ? 6 : 0)
                        .offset(x: x, y: y).zIndex(up ? 1 : 0).animation(ease, value: i)
                        .gesture(DragGesture(minimumDistance: 2, coordinateSpace: .named("knobs")).onChanged { d in
                            finger = d.location
                            if held != k { grip = CGPoint(x: d.startLocation.x - home.x, y: d.startLocation.y - home.y); before = Modes.shared.style.knobs; withAnimation(.easeOut(duration: 0.12)) { held = k } }
                            let row = Int(max(0, d.location.y) / (Self.tall + Self.gap)), column = max(0, min(n - 1, Int(d.location.x / (wide + Self.gap))))
                            let to = max(0, min(l.count - 1, row * n + column - lead))
                            if to != i { move(k, l[to]) }
                        }.onEnded { _ in withAnimation(.hand(24, 0.8)) { held = nil }; moved() }, including: state.editing ? .all : .subviews)
                        .modifier(Arrives(2 + lead + i))
                }
            }.coordinateSpace(name: "knobs").animation(.small, value: l)
        }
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
        }.padding(.horizontal, 4).frame(maxWidth: .infinity, maxHeight: .infinity).modifier(Plate(on: on)).animation(.small, value: on).animation(.small, value: t)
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

/// A thick slider that fills from the left. It's dragged anywhere, or turned with the wheel.
struct ThickSlider: View {
    var value: Double, symbol: String, name: String
    /// A click on the picture, and holding still.
    var tap: (() -> Void)?, hold: (() -> Void)?
    var change: (Double) -> Void
    @State private var from: Double?
    @State private var wait: DispatchWorkItem?
    @State private var moved = false
    init(value: Double, symbol: String, name: String, tap: (() -> Void)? = nil, hold: (() -> Void)? = nil, change: @escaping (Double) -> Void) { (self.value, self.symbol, self.name, self.tap, self.hold, self.change) = (value, symbol, name, tap, hold, change) }

    var body: some View {
        GeometryReader { g in
            let w = g.size.width, v = max(0, min(1, value))
            ZStack(alignment: .leading) {
                Color.tile
                Rectangle().fill(.white).frame(width: w * v)
                HStack {
                    Image(systemName: symbol).font(.system(size: 17, weight: .medium)).morphs(symbol).foregroundStyle(w * v > 34 ? .black : .white).frame(width: 24)
                    Spacer()
                    Text("\(Int((v * 100).rounded()))").font(Letters.face(12.5, .semibold)).monospacedDigit().foregroundStyle(v > 0.91 ? .black : .white)
                }.padding(.horizontal, 17)
            }
            .frame(width: w, height: g.size.height).clipShape(Capsule()).contentShape(Rectangle())
            .animation(from == nil ? .small : nil, value: value)
            .gesture(DragGesture(minimumDistance: 0).onChanged { d in
                if from == nil {
                    from = v; moved = false
                    if let hold {
                        let work = DispatchWorkItem { if !moved { from = nil; hold() } }
                        wait = work; DispatchQueue.main.asyncAfter(deadline: .now() + 0.45, execute: work)
                    }
                }
                guard moved || abs(d.translation.width) > 2 else { return }
                if !moved { moved = true; wait?.cancel() }
                let began: Double = from ?? v, by: Double = Double(d.translation.width) / Double(w)
                change(max(0, min(1, began + by)))
            }.onEnded { d in
                let still = !moved && from != nil
                wait?.cancel(); from = nil
                guard still else { return }
                // A click goes there, or on the picture to what it does.
                if let tap, d.location.x < 46 { tap() } else { let to = Double(d.location.x / w); withAnimation(.open) { change(max(0.0, min(1.0, to))) } }
            })
            .background(Wheel { change(max(0, min(1, value + $0 / 160))) })
        }
        .accessibilityElement().accessibilityLabel(name).accessibilityValue("\(Int((value * 100).rounded())) percent")
        .accessibilityAdjustableAction { d in change(max(0, min(1, value + (d == .increment ? 0.1 : -0.1)))) }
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
    /// A timer or stopwatch that runs, and the next reminder.
    private static func going(_ s: NotchState, _ now: Date) -> [Glimpse] { Glimpse.all(s, now).filter { $0.page == .timer && (s.timer.active || $0.part != 0) } }
    static func height(_ s: NotchState) -> CGFloat {
        let tiles: CGFloat = Gizmos.shared.grid ? ToolGrid.height(s) : CGFloat(max(1, (s.rest.count + 3) / 4)) * 94 - 10
        let running: CGFloat = going(s, Date()).isEmpty ? 0 : 70
        return 30 + tiles + running
    }
    var body: some View {
        VStack(spacing: 10) {
            if Gizmos.shared.grid { ToolGrid(state: state) } else { LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 4), spacing: 10) {
                ForEach(Array(state.rest.enumerated()), id: \.element) { i, p in
                    Button { state.go(p) } label: {
                        VStack(spacing: 9) { Glyph(name: p.symbol, size: 22, weight: .medium).frame(height: 28); Text(p.name).font(Letters.face(12, .semibold)).lineLimit(1) }
                            .frame(maxWidth: .infinity).frame(height: 84).modifier(Plate())
                    }.buttonStyle(Press(tile: true)).modifier(Arrives(i))
                }
            } }
            TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: state.timer.active || state.lapse.running ? 1 : 20)) { t in
                let l = Self.going(state, t.date)
                if !l.isEmpty {
                    HStack(spacing: 10) {
                        ForEach(l) { g in
                            Button { if let p = g.part { state.timerPart = p }; state.go(.timer) } label: { Tile { TwoLines(symbol: g.symbol, title: g.title, detail: g.detail) } }.buttonStyle(Press(tile: true))
                        }
                    }.frame(height: 60)
                }
            }
        }
    }
}
