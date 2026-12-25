import SwiftUI
import UniformTypeIdentifiers

extension Color {
    static let tile = Color.white.opacity(0.09), dim = Color.white.opacity(0.55)
    static let alarm = Color(red: 1, green: 0.27, blue: 0.23)
}

enum Words {
    private static func make(_ f: String) -> DateFormatter { let d = DateFormatter(); d.setLocalizedDateFormatFromTemplate(f); return d }
    private static func plain(_ f: String) -> DateFormatter { let d = DateFormatter(); d.dateFormat = f; return d }
    private static let clock = make("jmm"), exact = make("jmmss"), short = make("EEEd"), weekday = make("EEEE"), day = make("MMMMd"), month = make("MMMd")
    private static let twelve = plain("h:mm"), twelveExact = plain("h:mm:ss"), all = plain("HH:mm"), allExact = plain("HH:mm:ss")
    private static var zones: [String: DateFormatter] = [:]
    private static func there(_ f: String, _ z: TimeZone) -> DateFormatter {
        let k = f + z.identifier
        if let d = zones[k] { return d }
        let d = make(f); d.timeZone = z; zones[k] = d
        return d
    }
    /// The hour and the day somewhere else.
    static func hour(_ d: Date, _ z: TimeZone) -> String { there("j", z).string(from: d) }
    static func dayName(_ d: Date, _ z: TimeZone) -> String { there("EEE", z).string(from: d) }
    /// The time without AM or PM, which nobody needs from a clock.
    static func time(_ d: Date, _ style: Style = Style(), seconds: Bool = false) -> String {
        if style.hours == 1 { return (seconds ? twelveExact : twelve).string(from: d) }
        if style.hours == 2 { return (seconds ? allExact : all).string(from: d) }
        var s = (seconds ? exact : clock).string(from: d)
        for m in [clock.amSymbol, clock.pmSymbol] { if let m { s = s.replacingOccurrences(of: m, with: "") } }
        return s.trimmingCharacters(in: .whitespacesAndNewlines.union(CharacterSet(charactersIn: "\u{202f}")))
    }
    static func date(_ d: Date, _ way: Int = 0) -> String { way == 1 ? weekday(d) : (way == 2 ? month : short).string(from: d).replacingOccurrences(of: ",", with: "") }
    static func weekday(_ d: Date) -> String { weekday.string(from: d) }
    static func day(_ d: Date) -> String { day.string(from: d) }
}

struct NotchView: View {
    @ObservedObject var state: NotchState
    @ObservedObject var music: Music
    @ObservedObject var battery: Battery
    @ObservedObject var timer: Countdown
    @ObservedObject var recorder: Recorder
    @ObservedObject var monitor: Monitor
    @ObservedObject var agents = Agents.shared
    @ObservedObject var ask = AskState.shared
    @ObservedObject var weather = Weather.shared
    @ObservedObject var updates = Updates.shared

    var body: some View {
        let z = state.size, big = state.isOpen || state.showsFace, top: CGFloat = big ? 14 : z.height < 12 ? 2 : 7
        let shape = NotchShape(top: top, bottom: (state.isOpen ? 34 * state.style.scale : big ? 36 : min(12, z.height / 2)) * CGFloat(state.style.corners) / 100)
        ZStack(alignment: .top) {
            shape.fill(ground(z))
                .shadow(color: .black.opacity(big ? 0.45 : 0), radius: big ? 16 : 0, y: big ? 7 : 0)
                // A glow in the colour of how it goes with Claude.
                .shadow(color: glow ?? .clear, radius: 9)
            content.frame(width: z.width, height: z.height, alignment: .top)
                .clipShape(shape.inset(by: top))
        }
        .frame(width: z.width + 2 * top, height: z.height)
        .opacity(z.height < 1 ? 0 : 1)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        .animation(.open, value: state.page)
        .animation(.open, value: music.track?.playing)
        .animation(.open, value: timer.active)
        .animation(.open, value: recorder.state)
        .foregroundStyle(.white)
        .letters(state.style.font).environment(\.style, state.style)
        .environment(\.colorScheme, .dark)
        .onDrop(of: [.fileURL], isTargeted: Binding(get: { state.dropping }, set: { v in withAnimation(.small) { state.dropping = v } })) { list in
            for p in list { _ = p.loadObject(ofClass: URL.self) { u, _ in if let u { DispatchQueue.main.async { state.shelf.add([u]) } } } }
            return true
        }
    }

    /// Black beside a real notch, which can't be any other colour. What was chosen begins below it.
    private func ground(_ z: CGSize) -> LinearGradient {
        let own = state.isOpen, top = own && state.place.real && z.height > 0 ? min(0.9, state.place.height / z.height) : 0, c = own ? state.style.back.opacity(1 - Double(state.style.through) / 100) : .black
        return LinearGradient(stops: [.init(color: own && !state.place.real ? c : .black, location: 0), .init(color: own && !state.place.real ? c : .black, location: top), .init(color: c, location: min(1, top + 0.12)), .init(color: c, location: 1)], startPoint: .top, endPoint: .bottom)
    }
    private var glow: Color? { state.locked || state.isOpen || state.pop != nil ? nil : state.light.map { $0.tone.opacity(0.55) } }
    private var appear: AnyTransition { AnyTransition(.blurReplace).combined(with: .scale(scale: 0.94, anchor: .top)) }

    @ViewBuilder private var content: some View {
        if state.showsFace {
            HStack(spacing: 10) {
                FaceMark(look: state.look, size: 32)
                if case .no(let s) = state.look { Text(s).font(.system(size: 12, weight: .medium)).foregroundStyle(Color.dim).transition(.opacity.animation(.easeOut(duration: 0.2).delay(0.16))) }
                if case .paused(let s) = state.look { Text(s).font(.system(size: 12, weight: .medium)).foregroundStyle(Color.dim).transition(.opacity.animation(.easeOut(duration: 0.2).delay(0.16))) }
            }
            .padding(.top, state.place.height + 3).transition(appear)
        } else if state.locked { EmptyView() }
        else if state.isOpen { OpenView(page: state.page, state: state, music: music, battery: battery, timer: timer, recorder: recorder)
                .frame(width: state.openWidth, height: state.size.height / state.style.scale).scaleEffect(state.style.scale, anchor: .top).transition(appear) }
        else { ClosedView(state: state, music: music, battery: battery, timer: timer, recorder: recorder).transition(.blurReplace) }
    }
}

extension NotchShape {
    /// The same outline for the content, which is narrower by the curves at the top.
    func inset(by t: CGFloat) -> Clip { Clip(bottom: bottom) }
    struct Clip: Shape {
        var bottom: CGFloat
        var animatableData: CGFloat { get { bottom } set { bottom = newValue } }
        func path(in r: CGRect) -> Path { UnevenRoundedRectangle(bottomLeadingRadius: min(bottom, r.height / 2), bottomTrailingRadius: min(bottom, r.height / 2), style: .continuous).path(in: r) }
    }
}

// MARK: Closed

struct ClosedView: View {
    @ObservedObject var state: NotchState
    @ObservedObject var music: Music
    @ObservedObject var battery: Battery
    @ObservedObject var timer: Countdown
    @ObservedObject var recorder: Recorder
    @ObservedObject var weather = Weather.shared
    @ObservedObject var agents = Agents.shared

    var body: some View {
        let playing = music.track?.playing == true, all = state.closedStyle == 0, real = state.place.real
        TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: state.timer.active || state.taping ? 1 : 60)) { t in
            if let p = state.pop { pop(p) }
            else if state.taping || state.closedStyle != 2, state.size.height > 12, !real || state.wing > 0 {
                let left = HStack(spacing: 7) {
                    if state.taping { RedDot(); Text(Recorder.text(recorder.since, t.date)).monospacedDigit() }
                    else {
                        // One sign and the date here, the time and one more there. Everything else is a glance away in the open notch.
                        switch state.sign {
                        case .claude: if let l = state.light { Spark(doing: l) }
                        case .song: Cover(image: music.cover, size: 20, corner: 5)
                        case .timer: Image(systemName: "timer").foregroundStyle(.orange)
                        case .weather: if let w = weather.now { HStack(spacing: 4) { SkyMark(sky: w.sky, size: 11.5); Text(weather.degrees(w.degrees)) } }
                        case nil: EmptyView()
                        }
                        if all { Text(Words.date(t.date, state.style.dateAs)).letters(state.style.dateLetters).foregroundStyle(.white.opacity(0.75)) }
                    }
                }
                let right = HStack(spacing: 7) {
                    if real, all || timer.active { clock(t.date) }
                    if playing { Bars(tint: music.tint) }
                    else if all, let p = battery.power { BatteryMark(power: p) }
                }
                if real {
                    // Each side sits in the middle of its wing, so the space left and right of it is the same.
                    HStack(spacing: 0) { left.frame(maxWidth: .infinity); gap; right.frame(maxWidth: .infinity) }
                } else {
                    // The same gap on both sides of the time, however long the date is.
                    HStack(spacing: 0) { left; Spacer(minLength: 6); if all || timer.active { clock(t.date); Spacer(minLength: 6) }; right }.padding(.horizontal, 13)
                }
            }
        }
        .font(.system(size: 12.5, weight: .semibold)).lineLimit(1).fixedSize(horizontal: false, vertical: true)
        .frame(height: state.place.height)
    }

    @ViewBuilder private func pop(_ p: Pop) -> some View {
        HStack(spacing: 0) {
            switch p.kind {
            case .plain:
                HStack(spacing: 6) { Image(systemName: p.symbol).foregroundStyle(p.tint); Text(p.left).truncationMode(.tail) }.padding(.horizontal, 8).frame(maxWidth: .infinity)
                gap
                Text(p.right).monospacedDigit().foregroundStyle(p.tint).frame(maxWidth: .infinity)
            case .done, .wrong:
                SignMark(bad: p.kind == .wrong, swatch: p.swatch).frame(maxWidth: .infinity)
                gap
                Text(p.right).frame(maxWidth: .infinity)
            case .song:
                HStack(spacing: 7) { Cover(image: music.cover, size: 20, corner: 5); Glide(text: p.left, size: 12.5) }.padding(.leading, 12).padding(.trailing, 8).frame(maxWidth: .infinity)
                gap
                Text(p.right).foregroundStyle(.white.opacity(0.7)).truncationMode(.tail).padding(.leading, 8).padding(.trailing, 12).frame(maxWidth: .infinity)
            }
        }
    }
    private var gap: some View { Color.clear.frame(width: state.place.real ? state.place.width : 12, height: 1) }
    private func clock(_ d: Date) -> some View {
        Text(timer.active ? Countdown.text(timer.left(d)) : Words.time(d, state.style)).font(.system(size: 12.5, weight: state.style.clockWeight)).letters(state.style.clockLetters).monospacedDigit().foregroundStyle(timer.active ? Color.orange : state.style.clockTint).contentTransition(.numericText())
    }
}

struct Cover: View {
    var image: NSImage?
    var size: CGFloat, corner: CGFloat
    var body: some View {
        Group {
            if let image { Image(nsImage: image).resizable().aspectRatio(contentMode: .fill) }
            else { ZStack { Color.white.opacity(0.14); Image(systemName: "music.note").font(.system(size: size * 0.42, weight: .medium)).foregroundStyle(Color.dim) } }
        }
        .frame(width: size, height: size).clipShape(RoundedRectangle(cornerRadius: corner, style: .continuous))
    }
}

struct Bars: View {
    var tint = Color.white
    @Environment(\.accessibilityReduceMotion) private var still
    var body: some View {
        TimelineView(.animation(minimumInterval: 1 / 24, paused: still)) { t in
            let now = t.date.timeIntervalSinceReferenceDate
            HStack(spacing: 2.2) {
                ForEach(0..<4, id: \.self) { i in
                    let v = 0.5 + 0.28 * sin(now * (5.1 + Double(i) * 1.3) + Double(i) * 1.7) + 0.22 * sin(now * (8.3 - Double(i)) + Double(i))
                    Capsule().fill(tint).frame(width: 2.6, height: 3.5 + 10 * max(0, min(1, v)))
                }
            }.frame(width: 18, height: 14)
        }
    }
}

/// A battery with the number inside, so it fits beside the notch.
struct BatteryMark: View {
    var power: Power
    var body: some View {
        let c: Color = power.plugged ? .green : power.percent <= 20 ? .alarm : .white
        HStack(spacing: 1.5) {
            ZStack(alignment: .leading) {
                RoundedRectangle(cornerRadius: 4, style: .continuous).fill(.white.opacity(0.28))
                Rectangle().fill(c).frame(width: 25 * CGFloat(power.percent) / 100)
                Text("\(power.percent)").font(.system(size: 9.5, weight: .bold)).monospacedDigit().foregroundStyle(.black).frame(width: 25)
            }
            .frame(width: 25, height: 13).clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
            Capsule().fill(.white.opacity(0.4)).frame(width: 1.6, height: 4.5)
        }
    }
}

// MARK: Open

struct Press: ButtonStyle {
    func makeBody(configuration c: Configuration) -> some View {
        c.label.contentShape(Rectangle()).scaleEffect(c.isPressed ? 0.92 : 1).opacity(c.isPressed ? 0.7 : 1).animation(.small, value: c.isPressed)
    }
}

struct OpenView: View {
    /// Handed over, so what's drawn always changes together with the size around it.
    let page: Page
    @ObservedObject var state: NotchState
    @ObservedObject var music: Music
    @ObservedObject var battery: Battery
    @ObservedObject var timer: Countdown
    @ObservedObject var recorder: Recorder
    @Namespace private var space
    @ObservedObject private var updates = Updates.shared
    /// The tab that's pointed at. Its name slides open next to it, and the others move aside.
    @State private var over: Page?

    private func tab(_ p: Page) -> some View {
        let on = page.tab == p, open = over == p || state.named == p
        return Button { state.page = p } label: {
            HStack(spacing: 0) {
                Image(systemName: p.symbol).font(.system(size: 12.5, weight: .medium)).frame(width: 29, height: 24)
                if open { Text(p.name).font(.system(size: 11.5, weight: .semibold)).lineLimit(1).fixedSize().padding(.leading, -2).padding(.trailing, 10).transition(.opacity.combined(with: .move(edge: .leading))) }
            }
            .foregroundStyle(on || open ? .white : Color.dim).clipShape(Capsule())
            .background { if on { Capsule().fill(state.style.tint.opacity(state.style.accent == 0 ? 0.16 : 0.3)).matchedGeometryEffect(id: "tab", in: space) } else if open { Capsule().fill(.white.opacity(0.09)) } }
        }
        .buttonStyle(Press()).accessibilityLabel(p.name)
        .onHover { h in withAnimation(.small) { if h { over = p } else if over == p { over = nil } } }
        .fontDesign(nil).fontWidth(nil)
    }

    var body: some View {
        let tabs = state.tabs, first = state.place.real ? min(NotchState.beside, tabs.count) : tabs.count
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                HStack(spacing: 0) { ForEach(tabs.prefix(first)) { tab($0) }; Spacer(minLength: 0) }
                if state.place.real { Color.clear.frame(width: state.inner.width, height: 1) }
                HStack(spacing: 0) {
                ForEach(tabs.dropFirst(first)) { tab($0) }
                Spacer(minLength: 0)
                if state.taping {
                    Button { state.tool(.record) } label: {
                        TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: 1)) { t in
                            HStack(spacing: 5) { RoundedRectangle(cornerRadius: 2).fill(Color.alarm).frame(width: 8, height: 8); Text(Recorder.text(recorder.since, t.date)).font(.system(size: 11.5, weight: .semibold)).monospacedDigit() }
                                .padding(.horizontal, 9).frame(height: 22).background(Capsule().fill(.white.opacity(0.14)))
                        }
                    }.buttonStyle(Press()).help("Stop the recording").padding(.trailing, 5)
                }
                // After Later, the update waits here.
                if updates.found != nil, state.mark == nil, !state.taping, page != .update {
                    Button { state.page = .update } label: {
                        HStack(spacing: 4) {
                            Image(systemName: "arrow.down.circle.fill").font(.system(size: 13, weight: .medium))
                            if page == .home, over == nil { Text("Update").font(.system(size: 11.5, weight: .semibold)).fixedSize() }
                        }.foregroundStyle(state.style.tint).padding(.horizontal, 7).frame(height: 24)
                    }.buttonStyle(Press()).help("Version \(updates.found?.version ?? "") is here")
                }
                // What went wrong needs words, a tick doesn't.
                if let m = state.mark, m.bad { Text(m.words).font(.system(size: 12, weight: .semibold)).lineLimit(1).transition(.opacity) }
                else if let p = battery.power, !state.taping { BatteryMark(power: p) }
                if let m = state.mark { SignMark(bad: m.bad, swatch: m.swatch).id(m.id).frame(width: 29, height: 24).transition(.opacity) }
                else { Button { state.openSettings() } label: { Image(systemName: "gearshape").font(.system(size: 12.5, weight: .medium)).foregroundStyle(Color.dim).frame(width: 29, height: 24) }
                    .buttonStyle(Press()).help("Settings") }
                }.frame(maxWidth: state.place.real ? .infinity : nil)
            }
            .padding(.horizontal, 16).frame(height: max(30, state.inner.height)).padding(.top, 2)
            Group {
                switch page {
                case .home: HomePage(state: state, music: music, battery: battery, timer: timer)
                case .controls: ControlsPage(state: state, c: state.controls, modes: state.modes, recorder: recorder, monitor: state.monitor)
                case .weather: WeatherPage(openSettings: state.openSettings)
                case .mixer: MixerPage(mixer: state.mixer) { state.page = .controls }
                case .profiles: ProfilesPage(modes: state.modes) { state.page = .controls }
                case .copies: CopiesPage(copies: state.copies)
                case .shelf: ShelfPage(shelf: state.shelf, dropping: state.dropping)
                case .timer: TimerPage(timer: timer)
                // These two measure their words to be sure that all of them can be seen, so they keep the normal letters.
                case .claude: AgentsPage(state: state, agents: state.agents, ask: state.ask).fontDesign(nil).fontWidth(nil)
                case .ask: AskPage(state: state, ask: state.ask).fontDesign(nil).fontWidth(nil)
                case .update: UpdatePage(u: updates, later: state.later)
                }
            }
            .transition(.blurReplace)
            .padding(.horizontal, 24).padding(.top, 10).padding(.bottom, 20)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        }
    }
}

struct Tile<C: View>: View {
    var on = false
    @ViewBuilder var content: C
    @Environment(\.style) private var style
    var body: some View {
        content.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading).padding(.horizontal, 13)
            .foregroundStyle(on ? .black : .white)
            .background(RoundedRectangle(cornerRadius: 15, style: .continuous).fill(on ? style.tint : .tile))
            .overlay(RoundedRectangle(cornerRadius: 15, style: .continuous).strokeBorder(.white.opacity(0.08), lineWidth: 0.8))
    }
}

struct TwoLines: View {
    var symbol: String, title: String, detail: String
    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: symbol).font(.system(size: 15, weight: .medium)).frame(width: 20)
            VStack(alignment: .leading, spacing: 1) {
                Text(title).font(.system(size: 12.5, weight: .semibold))
                Text(detail).font(.system(size: 11)).opacity(0.55)
            }.lineLimit(1)
        }
    }
}

struct HomePage: View {
    @ObservedObject var state: NotchState
    @ObservedObject var music: Music
    @ObservedObject var battery: Battery
    @ObservedObject var timer: Countdown
    @ObservedObject var weather = Weather.shared
    var body: some View {
        let look = state.style
        VStack(spacing: 14) {
            TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: look.seconds ? 1 : 60)) { t in
                HStack(spacing: 16) {
                    Text(Words.time(t.date, look, seconds: look.seconds)).font(.system(size: 50, weight: look.clockWeight)).letters(look.clockLetters).monospacedDigit().tracking(-1.5).foregroundStyle(look.clockTint)
                        .lineLimit(1).minimumScaleFactor(0.6).layoutPriority(1)
                    VStack(alignment: .leading, spacing: 0) {
                        Text(Words.weekday(t.date)).font(.system(size: 18, weight: .semibold))
                        Text(Words.day(t.date)).font(.system(size: 18)).foregroundStyle(Color.dim)
                    }.letters(look.dateLetters).lineLimit(1).minimumScaleFactor(0.6)
                    Spacer(minLength: 0)
                    if look.homeWeather, let w = weather.now {
                        Button { state.page = .weather } label: {
                            HStack(spacing: 9) {
                                SkyMark(sky: w.sky, size: 24)
                                VStack(alignment: .leading, spacing: 0) {
                                    Text(weather.degrees(w.degrees)).font(.system(size: 18, weight: .semibold))
                                    Text(w.sky.words).font(.system(size: 11.5)).foregroundStyle(Color.dim)
                                }.lineLimit(1).fixedSize()
                            }
                        }.buttonStyle(Press()).help(weather.spot?.name ?? "")
                    }
                }.frame(height: 54)
            }
            if let t = music.track { player(t) } else {
                HStack(spacing: 10) {
                    if let p = battery.power {
                        Tile { TwoLines(symbol: p.plugged ? "bolt.fill" : "battery.75percent", title: "\(p.percent)%", detail: p.minutes.map { "\($0 / 60) h \($0 % 60) min \(p.plugged ? "to full" : "left")" } ?? (p.plugged ? "Plugged in" : "On battery")) }
                    }
                    if Edition.face { Button { state.openSettings() } label: { Tile { TwoLines(symbol: "face.smiling", title: "Face unlock", detail: state.faceReady ? "On" : "Not ready") } }.buttonStyle(Press()) }
                    else if state.style.shelf { Button { state.page = .shelf } label: { Tile { TwoLines(symbol: "tray", title: "Shelf", detail: state.shelf.files.isEmpty ? "Empty" : state.shelf.files.count == 1 ? "1 file" : "\(state.shelf.files.count) files") } }.buttonStyle(Press()) }
                    else { Button { state.openSettings() } label: { Tile { TwoLines(symbol: "gearshape", title: "Settings", detail: "Make it yours") } }.buttonStyle(Press()) }
                    if state.style.timer { Button { state.page = .timer } label: { Tile { TwoLines(symbol: "timer", title: "Timer", detail: timer.active ? "Running" : "Start one") } }.buttonStyle(Press()) }
                }.frame(height: 54)
            }
        }
    }

    private func player(_ t: Track) -> some View {
        HStack(spacing: 16) {
            Button { music.openPlayer() } label: { Cover(image: music.cover, size: 104, corner: 16).shadow(color: music.tint.opacity(0.25), radius: 14) }.buttonStyle(Press())
            VStack(alignment: .leading, spacing: 0) {
                Glide(text: t.title, size: 15)
                Glide(text: t.artist, size: 12.5, weight: .regular).foregroundStyle(Color.dim).padding(.top, 1)
                Spacer(minLength: 4)
                TimelineView(.periodic(from: .now, by: 0.5)) { now in
                    let at = t.position(now.date)
                    VStack(spacing: 5) {
                        Slide(value: t.length > 0 ? at / t.length : 0, tint: music.tint, height: 5, live: false) { music.seek($0 * t.length) }.disabled(t.length <= 0)
                        HStack { Text(clock(at)); Spacer(); if t.length > 0 { Text("-" + clock(t.length - at)) } }
                            .font(.system(size: 10.5)).monospacedDigit().foregroundStyle(Color.dim)
                    }
                }
                HStack(spacing: 34) {
                    button("backward.fill", 17) { music.previous() }
                    button(t.playing ? "pause.fill" : "play.fill", 25) { music.toggle() }
                    button("forward.fill", 17) { music.next() }
                }.frame(maxWidth: .infinity).padding(.top, -6)
            }
        }.frame(height: 104)
    }
    private func clock(_ s: Double) -> String { let n = Int(max(0, s)); return n >= 3600 ? String(format: "%d:%02d:%02d", n / 3600, n / 60 % 60, n % 60) : String(format: "%d:%02d", n / 60, n % 60) }
    private func button(_ s: String, _ size: CGFloat, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Image(systemName: s).font(.system(size: size)).contentTransition(.symbolEffect(.replace)).frame(width: 40, height: 34) }.buttonStyle(Press())
    }
}

/// A slider in the style of the notch.
struct Slide: View {
    var value: Double, tint: Color?, height: CGFloat = 6, live = true, change: (Double) -> Void
    @Environment(\.style) private var style
    init(value: Double, tint: Color? = nil, height: CGFloat = 6, live: Bool = true, change: @escaping (Double) -> Void) { (self.value, self.tint, self.height, self.live, self.change) = (value, tint, height, live, change) }
    @State private var held: Double?
    var body: some View {
        GeometryReader { g in
            let v = max(0, min(1, held ?? value))
            ZStack(alignment: .leading) {
                Capsule().fill(.white.opacity(0.18))
                Capsule().fill(tint ?? style.tint).frame(width: max(held == nil ? 0 : height, g.size.width * v))
            }
            .frame(height: held == nil ? height : height + 3).frame(maxHeight: .infinity).contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0)
                .onChanged { e in let n = max(0, min(1, e.location.x / g.size.width)); held = n; if live { change(n) } }
                .onEnded { e in let n = max(0, min(1, e.location.x / g.size.width)); change(n); held = nil })
            .animation(.small, value: held == nil)
        }.frame(height: 14)
    }
}

struct ControlsPage: View {
    @ObservedObject var state: NotchState
    @ObservedObject var c: Controls
    @ObservedObject var modes: Modes
    @ObservedObject var recorder: Recorder
    @ObservedObject var monitor: Monitor
    var body: some View {
        VStack(spacing: 9) {
            HStack(spacing: 12) {
                row(c.muted || c.volume == 0 ? "speaker.slash" : "speaker.wave.2", Double(c.muted ? 0 : c.volume), tap: { c.toggleMute() }) { c.setVolume(Float($0)) }
                if Mixer.able {
                    Button { state.page = .mixer } label: { HStack(spacing: 4) { Text("Apps"); Image(systemName: "chevron.right").font(.system(size: 9, weight: .bold)) }.font(.system(size: 11.5, weight: .semibold)).padding(.horizontal, 10).frame(height: 24).background(Capsule().fill(Color.tile)) }
                        .buttonStyle(Press()).help("Volume of each app")
                }
            }
            if let b = c.brightness { row("sun.max", Double(b)) { c.setBrightness(Float($0)) } }
            VStack(spacing: 8) {
                HStack(spacing: 8) {
                    tile("lock", "Lock Mac") { Unlocker.lockNow() }
                    tile("camera.viewfinder", "Screenshot") { c.screenshot() }
                    tile(state.taping ? "stop.fill" : "record.circle", state.taping ? "Stop" : recorder.state == .saving ? "Saving" : "Record", state.taping, "Record the screen, Control Option R") { state.tool(.record) }
                }
                HStack(spacing: 8) {
                    tile("text.viewfinder", "Copy text", false, "Copy words from the screen, Control Option T") { state.tool(.text) }
                    tile("eyedropper", "Pick a color", false, "Control Option C") { state.tool(.color) }
                    tile(Profile.all[modes.active].0, modes.name, false, "Profiles") { state.page = .profiles }
                }
                HStack(spacing: 8) {
                    tile("moon", "Dark mode", c.dark) { c.toggleDark(); state.did(c.dark ? "Dark mode is on" : "Dark mode is off") }
                    tile("cup.and.saucer", "Stay awake", c.awake) { let was = c.awake; c.toggleAwake(); state.did(c.awake ? "Staying awake" : "May sleep again", bad: was == c.awake) }
                    if c.micMuted != nil { tile(c.micMuted == true ? "mic.slash" : "mic", c.micMuted == true ? "Mic is off" : "Mute mic", c.micMuted == true) { c.toggleMic(); state.did(c.micMuted == true ? "Mic is off" : "Mic is on") } }
                    else { tile("gearshape", "Settings") { NSWorkspace.shared.open(URL(fileURLWithPath: "/System/Applications/System Settings.app")) } }
                }
                HealthRow(monitor: monitor)
                ForEach(monitor.gadgets.prefix(3)) { GadgetRow(monitor: monitor, g: $0).transition(.opacity) }
            }.padding(.top, 3)
        }
    }
    private func row(_ s: String, _ v: Double, tap: @escaping () -> Void = {}, change: @escaping (Double) -> Void) -> some View {
        HStack(spacing: 12) {
            Button(action: tap) { Image(systemName: s).font(.system(size: 14, weight: .medium)).frame(width: 22, height: 22) }.buttonStyle(Press())
            Slide(value: v, change: change)
            Text("\(Int((v * 100).rounded()))").font(.system(size: 12.5, weight: .semibold)).monospacedDigit().frame(width: 28, alignment: .trailing)
        }
    }
    private func tile(_ s: String, _ t: String, _ on: Bool = false, _ help: String = "", go: @escaping () -> Void) -> some View {
        Button(action: go) { Tile(on: on) { HStack(spacing: 9) { Image(systemName: s).font(.system(size: 14, weight: .medium)).frame(width: 20); Text(t).font(.system(size: 12.5, weight: .semibold)).lineLimit(1) } }.frame(height: 42) }.buttonStyle(Press()).help(help)
    }
}

/// The line above a page that was opened from the controls.
struct Heading: View {
    var title: String, back: () -> Void
    var body: some View {
        HStack {
            Text(title).font(.system(size: 13, weight: .semibold))
            Spacer()
            Button(action: back) { Text("Done").font(.system(size: 12, weight: .semibold)).foregroundStyle(Color.dim).padding(.horizontal, 6).frame(height: 22) }.buttonStyle(Press())
        }.frame(height: 22)
    }
}

struct MixerPage: View {
    @ObservedObject var mixer: Mixer
    var back: () -> Void
    var body: some View {
        VStack(spacing: 8) {
            Heading(title: "App volume", back: back)
            if mixer.refused {
                Empty(symbol: "speaker.slash", title: "macOS doesn't allow it yet", detail: "Switch on FaceNotch under Screen & System Audio Recording.")
                Button { Permission.openSettings() } label: { Text("Open the settings").font(.system(size: 12, weight: .semibold)).foregroundStyle(.black).padding(.horizontal, 16).frame(height: 30).background(Capsule().fill(.white)) }.buttonStyle(Press())
            } else if mixer.apps.isEmpty {
                Empty(symbol: "speaker.wave.2", title: "Nothing is playing", detail: "Apps show up here as soon as they make a sound.")
            } else {
                ScrollView { VStack(spacing: 5) { ForEach(mixer.apps) { row($0) } } }.scrollIndicators(.never)
                if Permission.sound == .unknown { Text("macOS asks once to record sound. That's how one app can be turned down. Nothing is kept.").font(.system(size: 11)).foregroundStyle(Color.dim).lineLimit(1).minimumScaleFactor(0.85) }
            }
        }
    }
    private func row(_ a: AppVolume) -> some View {
        HStack(spacing: 11) {
            Button { mixer.mute(a.id) } label: {
                Image(nsImage: NSWorkspace.shared.icon(forFile: a.path)).resizable().frame(width: 28, height: 28).opacity(a.muted ? 0.35 : 1)
                    .overlay(alignment: .bottomTrailing) { if a.muted { Image(systemName: "speaker.slash.fill").font(.system(size: 8, weight: .bold)).foregroundStyle(.black).frame(width: 15, height: 15).background(Circle().fill(.white)) } }
            }.buttonStyle(Press()).help(a.muted ? "Unmute" : "Mute")
            Text(a.name).font(.system(size: 12.5, weight: .semibold)).lineLimit(1).frame(width: 112, alignment: .leading).opacity(a.playing ? 1 : 0.6)
            Slide(value: a.muted ? 0 : a.level) { mixer.set(a.id, level: $0) }
            Text("\(Int(((a.muted ? 0 : a.level) * 100).rounded()))").font(.system(size: 12.5, weight: .semibold)).monospacedDigit().frame(width: 28, alignment: .trailing)
        }.frame(height: 36)
    }
}

struct ProfilesPage: View {
    @ObservedObject var modes: Modes
    var back: () -> Void
    var body: some View {
        VStack(spacing: 6) {
            Heading(title: "Profiles", back: back)
            ForEach(Profile.all.indices, id: \.self) { row($0) }
        }
    }
    private func row(_ i: Int) -> some View {
        let on = modes.active == i, apps = modes.kept.list[i].apps, has = apps.contains { $0.id == modes.front?.id }
        return ZStack(alignment: .trailing) {
            Button { withAnimation(.small) { modes.choose(i) } } label: {
                HStack(spacing: 11) {
                    Image(systemName: Profile.all[i].0).font(.system(size: 14, weight: .medium)).frame(width: 22)
                    VStack(alignment: .leading, spacing: 1) {
                        HStack(spacing: 6) { Text(Profile.all[i].1).font(.system(size: 12.5, weight: .semibold)); if on { SignMark(size: 13).transition(.opacity) } }
                        Text(i == 0 ? "When no other one fits" : apps.isEmpty ? "By hand, or add the app you're using" : "With " + apps.map(\.name).joined(separator: ", ")).font(.system(size: 10.5)).foregroundStyle(Color.dim)
                    }.lineLimit(1)
                    Spacer(minLength: 130)
                }
                .padding(.horizontal, 12).frame(height: 42)
                .background(RoundedRectangle(cornerRadius: 14, style: .continuous).fill(Color.tile))
                .overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(.white.opacity(on ? 0.75 : 0.08), lineWidth: on ? 1.3 : 0.8))
            }.buttonStyle(Press())
            if i > 0, let f = modes.front {
                Button { withAnimation(.small) { modes.toggleFront(i) } } label: {
                    Text((has ? "Remove " : "Add ") + (f.name.count > 13 ? String(f.name.prefix(12)) + "…" : f.name)).font(.system(size: 11.5, weight: .semibold)).padding(.horizontal, 11).frame(height: 26).background(Capsule().fill(.white.opacity(0.13)))
                }.buttonStyle(Press()).padding(.trailing, 8)
            }
        }
    }
}

struct Empty: View {
    var symbol: String, title: String, detail: String
    var body: some View {
        VStack(spacing: 5) {
            Image(systemName: symbol).font(.system(size: 22, weight: .regular)).foregroundStyle(Color.dim).padding(.bottom, 3)
            Text(title).font(.system(size: 13, weight: .semibold))
            Text(detail).font(.system(size: 11.5)).foregroundStyle(Color.dim)
        }.frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

struct CopiesPage: View {
    @ObservedObject var copies: Copies
    @State private var over: UUID?
    var body: some View {
        if copies.list.isEmpty {
            Empty(symbol: "doc.on.clipboard", title: Prefs.copies ? "Nothing copied yet" : "Remembering copies is off", detail: Prefs.copies ? "What you copy shows up here. Click it to copy it again." : "You can switch it on in the settings.")
        } else {
            VStack(alignment: .leading, spacing: 8) {
                HStack {
                    Text("Click to copy again").font(.system(size: 11.5)).foregroundStyle(Color.dim)
                    Spacer()
                    Button("Clear") { withAnimation(.small) { copies.clear() } }.buttonStyle(Press()).font(.system(size: 11.5, weight: .semibold)).foregroundStyle(Color.dim)
                }
                ScrollView(.horizontal) {
                    HStack(spacing: 9) { ForEach(copies.list) { card($0) } }
                }.scrollIndicators(.never)
            }
        }
    }
    private func card(_ c: Copy) -> some View {
        let done = copies.justCopied == c.id
        return Button { withAnimation(.small) { copies.use(c) } } label: {
            VStack(alignment: .leading, spacing: 6) {
                if case .image(let d) = c.kind, let i = NSImage(data: d) {
                    Image(nsImage: i).resizable().aspectRatio(contentMode: .fill).frame(width: 118, height: 82).clipShape(RoundedRectangle(cornerRadius: 9, style: .continuous))
                } else {
                    Text(c.words).font(.system(size: 11.5, weight: .medium)).lineLimit(5).multilineTextAlignment(.leading).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                }
                HStack {
                    Image(systemName: done ? "checkmark" : c.symbol).font(.system(size: 10, weight: .semibold))
                    if done { Text("Copied").font(.system(size: 10.5, weight: .semibold)) }
                    Spacer()
                }.opacity(done ? 1 : 0.5)
            }
            .padding(11).frame(width: 140, height: 124)
            .foregroundStyle(done ? .black : .white)
            .background(RoundedRectangle(cornerRadius: 15, style: .continuous).fill(done ? Color.white : over == c.id ? .white.opacity(0.15) : .tile))
        }
        .buttonStyle(Press())
        .overlay(alignment: .bottomTrailing) {
            if over == c.id { Button { withAnimation(.small) { copies.remove(c) } } label: { Image(systemName: "xmark").font(.system(size: 9, weight: .bold)).frame(width: 22, height: 22) }.buttonStyle(Press()).padding(6) }
        }
        .onHover { over = $0 ? c.id : over == c.id ? nil : over }
    }
}

struct ShelfPage: View {
    @ObservedObject var shelf: Shelf
    var dropping: Bool
    @State private var over: URL?
    var body: some View {
        Group {
            if shelf.files.isEmpty { Empty(symbol: "tray.and.arrow.down", title: dropping ? "Let go to keep it here" : "Drop files here", detail: "Drag them out again wherever you need them.") }
            else {
                HStack(spacing: 12) {
                    ScrollView(.horizontal) { HStack(spacing: 8) { ForEach(shelf.files, id: \.self) { file($0) } }.padding(.horizontal, 10) }.scrollIndicators(.never)
                    VStack(spacing: 8) {
                        small("AirDrop", "dot.radiowaves.left.and.right") { shelf.share() }
                        small("Clear", "xmark") { withAnimation(.small) { shelf.clear() } }
                    }.frame(width: 88).padding(.trailing, 10)
                }
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(dropping ? Color.white.opacity(0.14) : .white.opacity(0.05)))
        .overlay(RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(.white.opacity(dropping ? 0.7 : 0.18), style: StrokeStyle(lineWidth: 1.2, dash: shelf.files.isEmpty ? [6, 5] : [])))
    }
    private func small(_ t: String, _ s: String, go: @escaping () -> Void) -> some View {
        Button(action: go) { HStack(spacing: 5) { Image(systemName: s).font(.system(size: 10.5, weight: .semibold)); Text(t).font(.system(size: 11.5, weight: .semibold)) }.frame(maxWidth: .infinity).frame(height: 32).background(Capsule().fill(Color.tile)) }.buttonStyle(Press())
    }
    private func file(_ u: URL) -> some View {
        VStack(spacing: 5) {
            Image(nsImage: NSWorkspace.shared.icon(forFile: u.path)).resizable().frame(width: 52, height: 52)
            Text(u.lastPathComponent).font(.system(size: 10.5, weight: .medium)).lineLimit(1).truncationMode(.middle).frame(width: 76)
        }
        .padding(7).background(RoundedRectangle(cornerRadius: 12, style: .continuous).fill(over == u ? Color.tile : .clear))
        .overlay(alignment: .topTrailing) { if over == u { Button { withAnimation(.small) { shelf.remove(u) } } label: { Image(systemName: "xmark.circle.fill").font(.system(size: 13)) }.buttonStyle(Press()).padding(3) } }
        .onHover { over = $0 ? u : over == u ? nil : over }
        .onTapGesture(count: 2) { NSWorkspace.shared.open(u) }
        .onDrag { NSItemProvider(contentsOf: u) ?? NSItemProvider() }
    }
}

struct TimerPage: View {
    @ObservedObject var timer: Countdown
    @Environment(\.style) private var style
    var body: some View {
        if timer.active {
            TimelineView(.periodic(from: .now, by: 0.25)) { t in
                let left = timer.left(t.date)
                HStack(spacing: 24) {
                    ZStack {
                        Circle().stroke(.white.opacity(0.14), lineWidth: 7)
                        Circle().trim(from: 0, to: timer.total > 0 ? left / timer.total : 0).stroke(style.accent == 0 ? Color.orange : style.tint, style: StrokeStyle(lineWidth: 7, lineCap: .round)).rotationEffect(.degrees(-90))
                        Text(Countdown.text(left)).font(.system(size: 24, weight: .semibold)).monospacedDigit().contentTransition(.numericText(countsDown: true))
                    }.frame(width: 116, height: 116)
                    VStack(spacing: 8) {
                        big(timer.held == nil ? "Pause" : "Go on", timer.held == nil ? "pause.fill" : "play.fill", on: true) { timer.toggle() }
                        HStack(spacing: 8) { big("1 min", "plus") { timer.add(60) }; big("Stop", "xmark") { timer.stop() } }
                    }
                }
            }.padding(.top, 4)
        } else {
            VStack(spacing: 9) {
                ForEach([[1, 3, 5, 10], [15, 25, 45, 60]], id: \.self) { row in
                    HStack(spacing: 9) {
                        ForEach(row, id: \.self) { m in
                            Button { withAnimation(.open) { timer.start(Double(m * 60)) } } label: {
                                Tile { VStack(spacing: 0) { Text("\(m)").font(.system(size: 20, weight: .semibold)); Text("min").font(.system(size: 10.5)).opacity(0.55) }.frame(maxWidth: .infinity) }.frame(height: 58)
                            }.buttonStyle(Press())
                        }
                    }
                }
            }.padding(.top, 4)
        }
    }
    private func big(_ t: String, _ s: String, on: Bool = false, go: @escaping () -> Void) -> some View {
        Button(action: go) { Tile(on: on) { HStack(spacing: 7) { Image(systemName: s); Text(t) }.font(.system(size: 13, weight: .semibold)).frame(maxWidth: .infinity) }.frame(height: 46) }.buttonStyle(Press())
    }
}
