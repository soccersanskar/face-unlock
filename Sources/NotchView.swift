import SwiftUI
import UniformTypeIdentifiers

extension Color {
    static let tile = Color.white.opacity(0.09), dim = Color.white.opacity(0.55)
    static let sensor = Color(red: 1, green: 0.624, blue: 0.039)
    static let alarm = Color(red: 1, green: 0.27, blue: 0.23)
}

enum Words {
    private static func make(_ f: String) -> DateFormatter { let d = DateFormatter(); d.setLocalizedDateFormatFromTemplate(f); return d }
    private static func plain(_ f: String) -> DateFormatter { let d = DateFormatter(); d.dateFormat = f; return d }
    private static let full = make("EEEMMMd"), numbers = make("Md"), monthYear = make("yMMMM")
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
    static func date(_ d: Date, _ way: Int = 0) -> String { way == 1 ? weekday(d) : (way == 2 ? month : way == 3 ? full : way == 4 ? numbers : short).string(from: d).replacingOccurrences(of: ",", with: "") }
    static func month(_ d: Date) -> String { monthYear.string(from: d) }
    /// "14:00" for today, "tomorrow 14:00", and "Fri 14:00" for later.
    static func moment(_ at: Date, _ now: Date) -> String {
        let c = Calendar.current, t = time(at, Modes.shared.style), days = c.dateComponents([.day], from: c.startOfDay(for: now), to: c.startOfDay(for: at)).day ?? 0
        return days <= 0 ? t : days == 1 ? "tomorrow \(t)" : days < 7 ? dayName(at, .current) + " " + t : date(at, 2) + " " + t
    }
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
        let right = state.flowsRight, out = state.awayRight
        // Each edge has a spring of its own. The one in front leaves first, and the other follows.
        Edge(at: state.goal) { l in
            Edge(at: state.goal) { r in
                // The same two edges on the way to another screen.
                Edge(at: state.away) { a in
                    Edge(at: state.away) { b in notch(l * state.reach + a, r * state.reach + b) }.animation(out ? .front : .back, value: state.away)
                }.animation(out ? .back : .front, value: state.away)
            }.animation(right ? .front : .back, value: state.goal)
        }.animation(right ? .back : .front, value: state.goal)
    }
    /// Between two edges that are on their way: 0 is the middle, -1 the left, 1 the right.
    private struct Edge<C: View>: View, Animatable {
        var at: CGFloat
        @ViewBuilder var content: (CGFloat) -> C
        var animatableData: CGFloat { get { at } set { at = newValue } }
        var body: some View { content(at) }
    }

    /// Its left and right edge are this far from where they are in the middle.
    private func notch(_ l: CGFloat, _ r: CGFloat) -> some View {
        let apart = abs(r - l), z = state.size, card = state.pop?.kind == .card, big = state.isOpen || state.showsFace || card, island = state.style.shape == 1 && !state.place.real && !state.locked, top: CGFloat = big ? 14 : z.height < 12 ? 2 : 7
        let shape = NotchShape(top: top, bottom: (state.isOpen ? 34 * state.scale : big ? 36 : card ? 24 : min(island ? 16 : 12, z.height / 2)) * CGFloat(state.style.corners) / 100, island: island)
        return ZStack(alignment: .top) {
            shape.fill(ground(z))
                .shadow(color: .black.opacity(big ? 0.45 : 0), radius: big ? 16 : 0, y: big ? 7 : 0).padding(.horizontal, -apart / 2)
            content.frame(width: z.width, height: z.height, alignment: .top)
                .clipShape(shape.inset(by: top))
            if let l = state.line { Line(line: l).padding(.horizontal, 18).frame(width: z.width, height: z.height - 2.5, alignment: .bottom).transition(.opacity) }
        }
        .frame(width: z.width + 2 * top, height: z.height)
        .overlay(alignment: .topTrailing) {
            HStack(spacing: 4) { ForEach(state.bubbles.right, id: \.self) { bubble($0, .leading) } }
                .fixedSize().alignmentGuide(.trailing) { $0[.leading] }.offset(x: 4 - top + apart / 2, y: island ? 0 : 3)
        }
        .overlay(alignment: .topLeading) {
            HStack(spacing: 4) { ForEach(state.bubbles.left, id: \.self) { bubble($0, .trailing) } }
                .fixedSize().alignmentGuide(.leading) { $0[.trailing] }.offset(x: top - 4 - apart / 2, y: island ? 0 : 3)
        }
        .opacity(z.height < 1 ? 0 : 1)
        .padding(.top, island ? 5 : 0).offset(x: (l + r) / 2, y: state.up && !state.locked ? -z.height - 40 : 0)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        .animation(.open, value: state.sign).animation(.open, value: state.second).animation(.open, value: state.light)
        .animation(.open, value: state.search.found.count).animation(.open, value: state.reminders.list.count)
        .animation(.open, value: state.page)
        .animation(.open, value: music.track?.playing)
        .animation(.open, value: timer.active)
        .animation(.open, value: recorder.state)
        .foregroundStyle(.white)
        .letters(state.style.font).environment(\.style, state.style)
        .environment(\.colorScheme, .dark)
        .modifier(Takes(state: state))
    }

    /// Takes files. A picture for the tests can't have that: SwiftUI paints a yellow sign over all of it instead.
    private struct Takes: ViewModifier {
        let state: NotchState
        @ViewBuilder func body(content: Content) -> some View {
            if Alive.flat { content } else { content.onDrop(of: [.fileURL], delegate: Dropping(state: state)) }
        }
    }

    /// Files over the notch. Where they are chooses what happens with them.
    struct Dropping: DropDelegate {
        let state: NotchState
        private func files() -> [URL] { NSPasteboard(name: .drag).readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL] ?? [] }
        private func at(_ i: DropInfo) -> Int {
            let k = state.scale, w = state.openWidth * k, left = (NotchPanel.area.width - w) / 2 + state.lean + 24 * k, part = (i.location.x - left) / (w - 48 * k)
            return max(0, min(state.choices.count - 1, Int(part * CGFloat(state.choices.count))))
        }
        func validateDrop(info: DropInfo) -> Bool { info.hasItemsConforming(to: [.fileURL]) }
        func dropEntered(info: DropInfo) {
            state.choices = Converter.choices(files(), tools: state.style.dropTools)
            withAnimation(.small) { state.over = at(info); state.dropping = true }
        }
        func dropUpdated(info: DropInfo) -> DropProposal? { let n = at(info); if n != state.over { state.over = n }; return DropProposal(operation: .copy) }
        func dropExited(info: DropInfo) { withAnimation(.small) { state.dropping = false } }
        func performDrop(info: DropInfo) -> Bool {
            let what = state.choices.indices.contains(state.over) ? state.choices[state.over].what : .keep, l = files()
            withAnimation(.open) { state.dropping = false }
            if !l.isEmpty { state.drop(l, what); return true }
            for p in info.itemProviders(for: [.fileURL]) { _ = p.loadObject(ofClass: URL.self) { u, _ in if let u { DispatchQueue.main.async { state.drop([u], .keep) } } } }
            return true
        }
    }

    /// Black beside a real notch, which can't be any other colour. What was chosen begins below it.
    private func ground(_ z: CGSize) -> LinearGradient {
        let own = state.isOpen, top = own && state.place.real && z.height > 0 ? min(0.9, state.place.height / z.height) : 0, c = own ? state.style.back.opacity(1 - Double(state.style.through) / 100) : .black
        return LinearGradient(stops: [.init(color: own && !state.place.real ? c : .black, location: 0), .init(color: own && !state.place.real ? c : .black, location: top), .init(color: c, location: min(1, top + 0.12)), .init(color: c, location: 1)], startPoint: .top, endPoint: .bottom)
    }
    /// Something small beside the closed notch. Around Claude's there's a glow in the colour of how it goes.
    private func bubble(_ s: NotchState.Sign, _ from: UnitPoint) -> some View {
        let r = state.bubbleHeight, told = s == .claude ? state.told : nil, tone = (told?.doing ?? state.light)?.tone
        return HStack(spacing: 6) {
            if let t = told {
                Spark(doing: t.doing, size: 12)
                Text(t.name).frame(maxWidth: 120).fixedSize(horizontal: Letters.wide(t.name, 12, .semibold) < 120, vertical: true)
                Text(t.words).foregroundStyle(t.doing.tone).fixedSize()
            } else if s == .claude, let l = state.light { Spark(doing: l) } else { SignOf(sign: s, state: state, ring: true) }
        }
        .font(Letters.face(12, .semibold)).lineLimit(1).frame(width: state.wide(s), height: r)
        .background(Capsule().fill(.black).shadow(color: s == .claude && state.style.glow ? tone?.opacity(0.7) ?? .clear : .clear, radius: 6))
        .transition(.scale(scale: 0.3, anchor: from).combined(with: .opacity))
    }
    private var appear: AnyTransition { AnyTransition(.blurReplace).combined(with: .scale(scale: 0.94, anchor: .top)) }

    @ViewBuilder private var content: some View {
        let real = state.place.real
        if state.showsFace {
            HStack(spacing: 10) {
                FaceMark(look: state.look, size: 32)
                if case .no(let s) = state.look { Text(s).font(Letters.face(12, .medium)).foregroundStyle(Color.dim).transition(.opacity.animation(.easeOut(duration: 0.2).delay(0.16))) }
                if case .paused(let s) = state.look { Text(s).font(Letters.face(12, .medium)).foregroundStyle(Color.dim).transition(.opacity.animation(.easeOut(duration: 0.2).delay(0.16))) }
            }
            // In the middle of all the black that can be seen: below a camera, or of the whole notch without one.
            .frame(width: state.size.width, height: state.size.height - (real ? state.place.height : 0)).padding(.top, real ? state.place.height : 0).transition(appear)
        } else if state.locked { EmptyView() }
        else if state.isOpen { OpenView(page: state.page, state: state, music: music, battery: battery, timer: timer, recorder: recorder)
                .frame(width: state.openWidth, height: state.size.height / state.scale).scaleEffect(state.scale, anchor: .top).transition(appear) }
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
        let real = state.place.real, song = state.sign == .song, exact = state.timer.active || state.lapse.active || state.taping || state.style.seconds == 2
        TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: exact ? 1 : state.next == nil ? 60 : 20)) { t in
            if let p = state.pop { pop(p) }
            else if state.size.height > 12, !real || state.wing > 0 {
                let left = HStack(spacing: 7) {
                    if !song { InUse(watch: state.watch, on: state.style.sensors, muted: state.controls.micMuted == true) }
                    if let s = state.sign { mark(s).transition(.blurReplace) }
                    if song { if state.style.songTitle, state.closedStyle == 0, let m = music.track { Glide(text: m.title, size: 12.5) } } else { slot(state.style.left, t.date) }
                }
                let right = HStack(spacing: 7) {
                    if song { if state.style.keepTime { slot(1, t.date) }; if state.lowGadget { SignOf(sign: .device, state: state).font(.system(size: 11.5)) }; Bars(tint: music.tint, real: state.style.realBars, still: music.track?.playing != true) }
                    else {
                        if real { middle(t.date) }
                        slot(state.style.right, t.date)
                    }
                    if song { InUse(watch: state.watch, on: state.style.sensors, muted: state.controls.micMuted == true) }
                }
                if real {
                    if song {
                        // The cover and the bars sit at the outer ends, like in the Dynamic Island.
                        around(left.padding(.leading, 12).frame(width: state.wing, alignment: .leading), right.padding(.trailing, 12).frame(width: state.wing, alignment: .trailing))
                    } else {
                        // Each side sits in the middle of its wing, so the space left and right of it is the same.
                        around(left.padding(.horizontal, 6).frame(width: state.wing), right.padding(.horizontal, 6).frame(width: state.wing)).minimumScaleFactor(0.7)
                    }
                } else {
                    // The same gap on both sides of the time, however long the date is.
                    HStack(spacing: 0) { left; Spacer(minLength: 6); if !song { middle(t.date); Spacer(minLength: 6) }; right }.padding(.horizontal, 13)
                }
            }
        }
        .font(Letters.face(12.5, .semibold)).lineLimit(1).fixedSize(horizontal: false, vertical: true)
        .frame(height: state.pop?.kind == .card ? nil : state.place.height)
    }

    /// The time, or what counts at the moment in its place.
    @ViewBuilder private func middle(_ now: Date) -> some View {
        switch state.sign {
        case .timer: Text(Countdown.text(timer.left(now))).font(Letters.face(12.5, .semibold)).monospacedDigit().foregroundStyle(timer.rest ? Color.green : .orange).contentTransition(.numericText())
        case .watch: Text(Lapse.text(state.lapse.time(now))).monospacedDigit()
        case .tape: Text(Recorder.text(recorder.since, now)).monospacedDigit()
        case .load: if let l = state.watch.loading, l >= 0 { Text("\(Int(l * 100))%").monospacedDigit() }
        default: slot(state.style.middle, now)
        }
    }
    @ViewBuilder private func slot(_ s: Int, _ now: Date) -> some View {
        if state.shows(s) {
            switch s {
            case 1: Text(Words.time(now, state.style, seconds: state.style.seconds == 2)).font(Letters.face(12.5, state.style.clockWeight, state.style.clockLetters)).letters(state.style.clockLetters).monospacedDigit().foregroundStyle(state.style.clockTint).contentTransition(.numericText())
            case 2: Text(Words.date(now, state.style.dateAs)).font(Letters.face(12.5, .semibold, state.style.dateLetters)).letters(state.style.dateLetters).foregroundStyle(.white.opacity(0.75))
            case 3: if let p = battery.power { BatteryMark(power: p) }
            case 4: if let w = weather.now { HStack(spacing: 4) { SkyMark(sky: w.sky, size: 11.5); Text(weather.degrees(w.degrees)) } }
            case 5: if let l = state.limit { HStack(spacing: 4) { Glyph(name: "sparkle", size: 10.5); Text("\(l)%").monospacedDigit() }.foregroundStyle(l >= 90 ? .orange : .white.opacity(0.75)) }
            case 7: if let m = state.next { HStack(spacing: 4) { Image(systemName: "calendar").font(.system(size: 10.5, weight: .semibold)); Text(m.when(now)) }.foregroundStyle(m.start.timeIntervalSince(now) < 600 ? .white : .white.opacity(0.75)) }
            default: EmptyView()
            }
        }
    }
    @ViewBuilder private func mark(_ s: NotchState.Sign) -> some View { SignOf(sign: s, state: state) }

    /// One side of the notch. Beside a real one it has a fixed width, so nothing can get behind the camera.
    private struct Beside: ViewModifier {
        var width: CGFloat?
        func body(content: Content) -> some View { if let width { content.frame(width: width) } else { content.frame(maxWidth: .infinity) } }
    }
    private var beside: Beside { Beside(width: state.place.real ? state.wing : nil) }
    @ViewBuilder private func pop(_ p: Pop) -> some View {
        if p.kind == .card { card(p) } else {
            switch p.kind {
            case .plain, .card:
                around(HStack(spacing: 6) { Glyph(name: p.symbol, size: 12.5).foregroundStyle(p.tint); Fit(text: p.left) }.padding(.horizontal, 8).modifier(beside),
                       Fit(text: p.right).monospacedDigit().foregroundStyle(p.tint).padding(.horizontal, 8).modifier(beside))
            case .level(let v):
                around(HStack(spacing: 6) { Image(systemName: p.symbol).contentTransition(.symbolEffect(.replace)); Text(p.left) }.modifier(beside),
                       ZStack(alignment: .leading) { Capsule().fill(.white.opacity(0.2)); Capsule().fill(state.style.tint).frame(width: 62 * max(0, min(1, v))) }.frame(width: 62, height: 5).modifier(beside))
            case .done, .wrong:
                around(SignMark(bad: p.kind == .wrong, swatch: p.swatch).modifier(beside), Fit(text: p.right).padding(.horizontal, 10).modifier(beside))
            case .song:
                around(HStack(spacing: 7) { Cover(image: music.cover, size: 20, corner: 5); Glide(text: p.left, size: 12.5) }.padding(.leading, 12).padding(.trailing, 8).modifier(beside),
                       Text(p.right).foregroundStyle(.white.opacity(0.7)).truncationMode(.tail).padding(.leading, 8).padding(.trailing, 12).modifier(beside))
            }
        }
    }
    /// Two lines under the notch, for what has to be read.
    private func card(_ p: Pop) -> some View {
        HStack(spacing: 12) {
            Group {
                if let i = p.picture { Image(nsImage: i).resizable().frame(width: 34, height: 34) }
                else { Glyph(name: p.symbol, size: 15).foregroundStyle(p.tint).frame(width: 34, height: 34).background(Circle().fill(.white.opacity(0.13))) }
            }
            VStack(alignment: .leading, spacing: 2) {
                Glide(text: p.left, size: 13.5)
                if !p.right.isEmpty { Glide(text: p.right, size: 12, weight: .regular).foregroundStyle(Color.dim) }
            }
            Spacer(minLength: 0)
        }.padding(.horizontal, 20).frame(height: 54).padding(.top, state.place.real ? state.place.height - 4 : 6)
    }
    private var gap: some View { Color.clear.frame(width: state.place.real ? state.place.width : 12, height: 1) }
    /// Both sides of what's shown, with the camera between them.
    private func around<L: View, R: View>(_ l: L, _ r: R) -> some View {
        HStack(spacing: 0) { l; gap; r }
    }
}

/// What goes on, as one small picture.
struct SignOf: View {
    var sign: NotchState.Sign
    @ObservedObject var state: NotchState
    /// In the bubble there's room for a ring around it.
    var ring = false
    var body: some View {
        switch sign {
        case .claude: if let l = state.light { Spark(doing: l) }
        case .song: Cover(image: state.music.cover, size: ring ? 18 : 20, corner: ring ? 9 : 5)
        case .tape: RedDot()
        case .timer:
            if ring, state.timer.total > 0 {
                TimelineView(.periodic(from: .now, by: 1)) { t in
                    Circle().trim(from: 0, to: state.timer.left(t.date) / max(1, state.timer.total)).stroke(state.timer.rest ? Color.green : .orange, style: StrokeStyle(lineWidth: 2.4, lineCap: .round)).rotationEffect(.degrees(-90)).frame(width: 15, height: 15)
                }
            } else { Image(systemName: "timer").foregroundStyle(state.timer.rest ? Color.green : .orange) }
        case .watch: Image(systemName: "stopwatch")
        case .load: Image(systemName: "arrow.down.circle")
        case .device: if let g = state.monitor.gadgets.first(where: \.worn) { Image(systemName: g.symbol).foregroundStyle(g.battery ?? 100 <= 15 ? .orange : .white.opacity(0.8)) }
        case .weather: if let w = Weather.shared.now { HStack(spacing: 4) { SkyMark(sky: w.sky, size: 11.5); Text(Weather.shared.degrees(w.degrees)) } }
        }
    }
}

/// A small orange dot while some app uses the microphone or the camera. It's pale while the microphone is muted.
struct InUse: View {
    @ObservedObject var watch: Watch
    var on: Bool, muted = false
    var body: some View {
        if on, watch.mic || watch.camera { Circle().fill(muted && !watch.camera ? .white.opacity(0.5) : Color.sensor).frame(width: 6, height: 6).transition(.scale.combined(with: .opacity)).help(watch.camera ? "The camera is in use" : "The microphone is in use") }
    }
}

struct Cover: View {
    var image: NSImage?
    var size: CGFloat, corner: CGFloat
    var body: some View {
        Group {
            if let image { Image(nsImage: image).resizable().aspectRatio(contentMode: .fill).id(ObjectIdentifier(image)).transition(.opacity) }
            else { ZStack { Color.white.opacity(0.14); Image(systemName: "music.note").font(.system(size: size * 0.42, weight: .medium)).foregroundStyle(Color.dim) } }
        }
        .frame(width: size, height: size).clipShape(RoundedRectangle(cornerRadius: corner, style: .continuous)).animation(.easeOut(duration: 0.3), value: image.map(ObjectIdentifier.init))
    }
}

struct Bars: View {
    var tint = Color.white
    /// They follow the real sound, where macOS allows that.
    var real = false
    var still = false
    @Environment(\.accessibilityReduceMotion) private var calm
    var body: some View {
        let calm = calm && !Glide.always
        if Alive.flat { Rising(heights: (0..<4).map { still ? 0 : LiveBars.Four.sway($0, 1) }).fill(tint).frame(width: 18, height: 14) }
        else { LiveBars(tint: tint, real: real && Beat.shared.on, still: still, calm: calm).frame(width: 18, height: 14) }
    }
    /// The same without a window, for pictures.
    private struct Rising: Shape {
        var heights: [Double]
        func path(in r: CGRect) -> Path {
            var p = Path(), x = r.midX - (4 * 2.6 + 3 * 2.2) / 2
            for v in heights {
                let h = 3.5 + 10 * max(0, min(1, v))
                p.addRoundedRect(in: CGRect(x: x, y: r.midY - h / 2, width: 2.6, height: h), cornerSize: CGSize(width: 1.3, height: 1.3)); x += 4.8
            }
            return p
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
                Text("\(power.percent)").font(Letters.face(9.5, .bold)).monospacedDigit().foregroundStyle(.black).frame(width: 25)
            }
            .frame(width: 25, height: 13).clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
            Capsule().fill(.white.opacity(0.4)).frame(width: 1.6, height: 4.5)
        }
    }
}

// MARK: Open

/// Every button: a little bigger and brighter when it's pointed at, and pushed in while it's pressed.
struct Press: ButtonStyle {
    /// How much it grows. Wide ones grow less, or they'd touch what's beside them.
    var grow = 1.03
    func makeBody(configuration c: Configuration) -> some View { Pushed(label: c.label, down: c.isPressed, grow: grow) }
}
struct Pushed<L: View>: View {
    var label: L, down: Bool, grow = 1.03
    @State private var over = false
    @State private var count = 0
    @Environment(\.isEnabled) private var on
    @Environment(\.accessibilityReduceMotion) private var still
    var body: some View {
        label.environment(\.presses, count).contentShape(Rectangle())
            .scaleEffect(still && !Glide.always ? 1 : down ? min(0.93, grow - 0.06) : over && on ? grow : 1)
            .brightness(over && on && !down ? 0.07 : 0).opacity(down ? 0.75 : 1)
            .animation(.small, value: down).animation(.easeOut(duration: 0.15), value: over)
            .onHover { over = $0 }
            .onChange(of: down) { _, d in if d { count += 1 } }
    }
}
/// How often the button around it was pressed.
private struct Presses: EnvironmentKey { static let defaultValue = 0 }
extension EnvironmentValues { var presses: Int { get { self[Presses.self] } set { self[Presses.self] = newValue } } }
/// A symbol that hops once when the button around it is pressed, and turns into another one instead of jumping.
struct Hop: View {
    var name: String
    @Environment(\.presses) private var presses
    @Environment(\.accessibilityReduceMotion) private var still
    var body: some View { Image(systemName: name).contentTransition(.symbolEffect(.replace)).symbolEffect(.bounce, value: still ? 0 : presses).animation(.small, value: name) }
}
/// Named after what a press does: a sun while the Mac is dark, a moon while it's light.
struct Daylight: View {
    var dark: Bool
    var body: some View {
        HStack(spacing: 9) {
            ZStack { sign("sun.max", dark, -90); sign("moon", !dark, 90) }.frame(width: 20)
            ZStack(alignment: .leading) { word("Light mode", dark); word("Dark mode", !dark) }
        }.animation(.open, value: dark)
    }
    private func sign(_ s: String, _ here: Bool, _ turn: Double) -> some View { Image(systemName: s).font(.system(size: 14, weight: .medium)).rotationEffect(.degrees(here ? 0 : turn)).scaleEffect(here ? 1 : 0.4).opacity(here ? 1 : 0) }
    private func word(_ s: String, _ here: Bool) -> some View { Text(s).font(Letters.face(12.5, .semibold)).lineLimit(1).blur(radius: here ? 0 : 4).opacity(here ? 1 : 0).accessibilityHidden(!here) }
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
        return Button { state.go(p) } label: {
            HStack(spacing: 0) {
                Glyph(name: p.symbol, size: 12.5, weight: .medium).frame(width: 29, height: 24)
                if open { Text(p.name).font(Letters.face(11.5, .semibold)).lineLimit(1).fixedSize().padding(.leading, -2).padding(.trailing, 10).transition(.opacity.combined(with: .move(edge: .leading))) }
            }
            .foregroundStyle(on || open ? .white : Color.dim).clipShape(Capsule())
            .background { if on { Capsule().fill(state.style.tint.opacity(state.style.accent == 0 ? 0.16 : 0.3)).matchedGeometryEffect(id: "tab", in: space) } else if open { Capsule().fill(.white.opacity(0.09)) } }
        }
        .buttonStyle(Press()).accessibilityLabel(p.name)
        .onHover { h in withAnimation(.small) { if h { over = p } else if over == p { over = nil } } }
        .fontDesign(nil).fontWidth(nil)
    }

    private var camera: some View { Color.clear.frame(width: state.inner.width, height: 1) }
    var body: some View {
        let real = state.place.real, split = real, tabs = state.tabs, first = split ? min(NotchState.beside, tabs.count) : tabs.count, rest = tabs.dropFirst(first)
        // How wide the row beside the camera is, and how many tabs share it with the gear.
        let room = split ? state.side : 2 * state.side, sharing = CGFloat((split ? rest.count : tabs.count) + 1)
        let named = over ?? state.named, recorded = Letters.wide("88:88", 11.5, .semibold) + 5, news = Letters.wide("Update", 11.5, .semibold) + 4
        // What has to be read takes the place of the tabs for a moment, if there's no room next to them.
        let words = state.mark.flatMap { $0.bad || $0.says ? $0.words : nil }.map { Letters.wide($0, 12, .semibold) }
        let offers = updates.found != nil && state.mark == nil && !state.taping && page != .update
        let covers = (words ?? 0) > room - 29 * sharing
        // Even without the tabs a long one may not fit. It glides past then, and never leaves the notch.
        let left = CGFloat(split ? covers ? 0 : rest.count : covers ? min(NotchState.beside, tabs.count) : tabs.count), spare = max(40, room - 29 * (left + 1) - 8 - (state.taping ? 31 + recorded : 0) - (offers ? 31 : 0))
        // What's left beside the tabs and the gear. The least important makes room first: the words, then the battery.
        let free = real ? room - 29 * sharing - (named.map { !split || rest.contains($0) ? NotchState.wide($0) : 0 } ?? 0) : named == nil ? 1000 : 60
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                // Both sides have a fixed width, so whatever is on them, neither can push the other behind the camera.
                HStack(spacing: 0) { ForEach(tabs.prefix(covers && !split ? NotchState.beside : first)) { tab($0) }; Spacer(minLength: 0) }.frame(width: split ? state.side : nil)
                if split { camera }
                HStack(spacing: 0) {
                if !covers { ForEach(rest) { tab($0) } }
                Spacer(minLength: 0)
                if state.taping {
                    Button { state.tool(.record) } label: {
                        TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: 1)) { t in
                            HStack(spacing: 5) { RoundedRectangle(cornerRadius: 2).fill(Color.alarm).frame(width: 8, height: 8); if free >= 31 + recorded { Text(Recorder.text(recorder.since, t.date)).font(Letters.face(11.5, .semibold)).monospacedDigit() } }
                                .padding(.horizontal, 9).frame(height: 22).background(Capsule().fill(.white.opacity(0.14)))
                        }
                    }.buttonStyle(Press()).help("Stop the recording").padding(.trailing, 5)
                }
                // After Later, the update waits here.
                if offers {
                    Button { state.page = .update } label: {
                        HStack(spacing: 4) {
                            Image(systemName: "arrow.down.circle.fill").font(.system(size: 13, weight: .medium))
                            if page == .home, free >= 31 + news { Text("Update").font(Letters.face(11.5, .semibold)).fixedSize() }
                        }.foregroundStyle(state.style.tint).padding(.horizontal, 7).frame(height: 24)
                    }.buttonStyle(Press()).help("FaceNotch \(updates.found?.version ?? "") is out")
                }
                // What went wrong needs words, a tick doesn't.
                if let m = state.mark, m.bad || m.says { Glide(text: m.words, size: 12).frame(width: min(spare, Glide.width(m.words, 12, .semibold) + 1)).transition(.opacity) }
                else if let p = battery.power, !state.taping, free >= (offers ? 31 + (page == .home && free >= 31 + news ? news : 0) : 0) + 28 { BatteryMark(power: p) }
                if let m = state.mark { SignMark(bad: m.bad, swatch: m.swatch).id(m.id).frame(width: 29, height: 24).transition(.opacity) }
                else { Button { if page == .settings { state.go(.home) } else { state.settings(state.part) } } label: { Image(systemName: "gearshape").font(.system(size: 12.5, weight: .medium)).foregroundStyle(page == .settings ? .white : Color.dim).frame(width: 29, height: 24).background { if page == .settings { Capsule().fill(.white.opacity(0.16)).matchedGeometryEffect(id: "tab", in: space) } } }
                    .buttonStyle(Press()).help("Settings") }
                }.frame(width: split ? state.side : nil)
            }
            .padding(.horizontal, 16).frame(height: max(30, state.inner.height)).padding(.top, 2)
            Group {
                switch page {
                case .home: HomePage(state: state, music: music, battery: battery, timer: timer)
                case .controls: ControlsPage(state: state, c: state.controls, modes: state.modes, recorder: recorder, monitor: state.monitor)
                case .weather: WeatherPage { state.settings(.pages) }
                case .mixer: MixerPage(mixer: state.mixer) { state.page = .controls }
                case .profiles: ProfilesPage(modes: state.modes) { state.page = .controls }
                case .copies: CopiesPage(state: state, copies: state.copies)
                case .shelf: if state.dropping, state.choices.count > 1 { DropZones(choices: state.choices, over: state.over).transition(.blurReplace) } else { ShelfPage(shelf: state.shelf, dropping: state.dropping) }
                case .timer: TimerPage(state: state, timer: timer, lapse: state.lapse, reminders: state.reminders)
                case .search: SearchPage(search: state.search) { state.open($0) }
                case .calendar: CalendarPage(state: state)
                case .note: NotePage(note: state.note)
                case .mirror: MirrorPage(mirror: state.mirror) { state.page = .controls }
                // These two measure their words to be sure that all of them can be seen, so they keep the normal letters.
                case .claude: AgentsPage(state: state, agents: state.agents, ask: state.ask).fontDesign(nil).fontWidth(nil)
                case .ask: AskPage(state: state, ask: state.ask).fontDesign(nil).fontWidth(nil)
                case .update: UpdatePage(u: updates, later: state.later)
                case .news: NewsPage(lessons: state.news, show: { state.walk(state.news) }, later: state.later)
                case .settings: SettingsPage(state: state).fontDesign(nil).fontWidth(nil)
                }
            }
            .transition(.blurReplace)
            .padding(.horizontal, 24).padding(.top, 10).padding(.bottom, 20)
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
            if let g = state.guide { GuideBar(state: state, guide: g).transition(.opacity.combined(with: .move(edge: .bottom))) }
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
            Glyph(name: symbol, size: 15, weight: .medium).frame(width: 20)
            VStack(alignment: .leading, spacing: 1) {
                Text(title).font(Letters.face(12.5, .semibold)).rolls(title)
                Text(detail).font(Letters.face(11)).opacity(0.55).rolls(detail)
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
            TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: look.seconds > 0 ? 1 : 60)) { t in
                HStack(spacing: 16) {
                    Text(Words.time(t.date, look, seconds: look.seconds > 0)).font(Letters.face(50, look.clockWeight, look.clockLetters)).letters(look.clockLetters).monospacedDigit().tracking(-1.5).foregroundStyle(look.clockTint).rolls(Words.time(t.date, look, seconds: look.seconds > 0))
                        .lineLimit(1).minimumScaleFactor(0.6).layoutPriority(1)
                    VStack(alignment: .leading, spacing: 0) {
                        Text(Words.weekday(t.date)).font(Letters.face(18, .semibold, look.dateLetters))
                        Text(Words.day(t.date)).font(Letters.face(18, .regular, look.dateLetters)).foregroundStyle(Color.dim)
                    }.letters(look.dateLetters).lineLimit(1).minimumScaleFactor(0.6)
                    Spacer(minLength: 0)
                    if look.homeWeather, let w = weather.now {
                        Button { state.page = .weather } label: {
                            HStack(spacing: 9) {
                                SkyMark(sky: w.sky, size: 24)
                                VStack(alignment: .leading, spacing: 0) {
                                    Text(weather.degrees(w.degrees)).font(Letters.face(18, .semibold)).rolls(w.degrees)
                                    Text(w.rain().map { "Rain at " + Words.time($0, look) } ?? w.sky.words).font(Letters.face(11.5)).foregroundStyle(Color.dim)
                                }.lineLimit(1).fixedSize()
                            }
                        }.buttonStyle(Press()).help(weather.spot?.name ?? "").transition(.blurReplace)
                    }
                }.frame(height: 54).animation(.open, value: weather.now == nil)
            }
            if let t = music.track {
                player(t).transition(.blurReplace)
                if Prefs.lyrics, Lyrics.shared.lines?.isEmpty == false { Singing(track: t).transition(.opacity) }
            } else {
                TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: timer.active || state.lapse.running ? 1 : 20)) { now in
                    HStack(spacing: 10) {
                        ForEach(Glimpse.all(state, now.date)) { g in
                            Button {
                                if g.symbol == "face.smiling" { state.openSettings(); return }
                                if let p = g.part { state.timerPart = p }
                                state.go(g.page)
                            } label: { Tile { TwoLines(symbol: g.symbol, title: g.title, detail: g.detail) } }.buttonStyle(Press()).transition(.blurReplace)
                        }
                    }.animation(.open, value: Glimpse.all(state, now.date).map(\.id))
                }.frame(height: 54).transition(.blurReplace)
            }
        }.animation(.open, value: music.track == nil)
    }

    private func player(_ t: Track) -> some View {
        HStack(spacing: 16) {
            Button { music.openPlayer() } label: { Cover(image: music.cover, size: 104, corner: 16).shadow(color: music.tint.opacity(0.25), radius: 14) }.buttonStyle(Press())
            VStack(alignment: .leading, spacing: 0) {
                VStack(alignment: .leading, spacing: 0) {
                    Glide(text: t.title, size: 15)
                    Glide(text: t.artist, size: 12.5, weight: .regular).foregroundStyle(Color.dim).padding(.top, 1)
                }.turns(t.title + t.artist)
                Spacer(minLength: 4)
                TimelineView(.periodic(from: .now, by: 0.5)) { now in
                    let at = t.position(now.date)
                    VStack(spacing: 5) {
                        Slide(value: t.length > 0 ? at / t.length : 0, tint: music.tint, height: 5, live: false) { music.seek($0 * t.length) }.disabled(t.length <= 0)
                        HStack { Text(clock(at)); Spacer(); if t.length > 0 { Text("-" + clock(t.length - at)) } }
                            .font(Letters.face(10.5)).monospacedDigit().foregroundStyle(Color.dim)
                    }
                }
                HStack(spacing: 34) {
                    button("backward.fill", 17) { music.previous() }
                    button(t.playing ? "pause.fill" : "play.fill", 25) { music.toggle() }
                    button("forward.fill", 17) { music.next() }
                }.frame(maxWidth: .infinity).padding(.top, -6)
            }
        }.frame(height: 104).animation(.small, value: t.title + t.artist).animation(.small, value: music.tint)
    }
    private func clock(_ s: Double) -> String { let n = Int(max(0, s)); return n >= 3600 ? String(format: "%d:%02d:%02d", n / 3600, n / 60 % 60, n % 60) : String(format: "%d:%02d", n / 60, n % 60) }
    private func button(_ s: String, _ size: CGFloat, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Image(systemName: s).font(.system(size: size)).contentTransition(.symbolEffect(.replace)).frame(width: 40, height: 34) }.buttonStyle(Press())
    }
}

/// The thin line at the lower edge of the closed notch.
struct Line: View {
    var line: (from: Date, part: (Date) -> Double, tint: Color)
    var body: some View {
        TimelineView(.periodic(from: .now, by: 1)) { t in
            GeometryReader { g in
                let v = max(0, min(1, line.part(t.date)))
                ZStack(alignment: .leading) { Capsule().fill(.white.opacity(0.16)); Capsule().fill(line.tint).frame(width: max(2, g.size.width * v)) }
            }.frame(height: 2)
        }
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
            .animation(.small, value: held == nil).animation(live && held == nil ? .small : nil, value: value)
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
                    Button { state.page = .mixer } label: { HStack(spacing: 4) { Text("Apps"); Image(systemName: "chevron.right").font(.system(size: 9, weight: .bold)) }.font(Letters.face(11.5, .semibold)).padding(.horizontal, 10).frame(height: 24).background(Capsule().fill(Color.tile)) }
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
                    Button { c.toggleDark(); state.did(c.dark ? "Dark mode is on" : "Light mode is on") } label: { Tile { Daylight(dark: c.dark) }.frame(height: 42) }.buttonStyle(Press()).help("Switch the Mac between dark and light")
                    tile("cup.and.saucer", "Stay awake", c.awake) { let was = c.awake; c.toggleAwake(); state.did(c.awake ? "Staying awake" : "May sleep again", bad: was == c.awake) }
                    if c.micMuted != nil { tile(c.micMuted == true ? "mic.slash" : "mic", c.micMuted == true ? "Mic is off" : "Mute mic", c.micMuted == true) { c.toggleMic(); state.did(c.micMuted == true ? "Mic is off" : "Mic is on") } }
                    else { tile("gearshape", "Settings") { NSWorkspace.shared.open(URL(fileURLWithPath: "/System/Applications/System Settings.app")) } }
                }
                HStack(spacing: 8) {
                    if let w = c.wifi { tile(w ? "wifi" : "wifi.slash", "Wi-Fi", w) { if c.toggleWifi() { state.did(c.wifi == true ? "Wi-Fi is on" : "Wi-Fi is off") } else { state.did("macOS didn't allow it", bad: true) } } }
                    tile("dot.radiowaves.left.and.right", "Bluetooth", monitor.power == true) { monitor.toggleBluetooth() }
                    tile("person.crop.square", "Mirror", false, "See yourself before a call") { state.page = .mirror }
                }
                HealthRow(monitor: monitor)
                ForEach(monitor.gadgets.prefix(3)) { GadgetRow(monitor: monitor, g: $0).transition(.opacity) }
            }.padding(.top, 3).animation(.open, value: monitor.gadgets.map(\.id))
        }
    }
    private func row(_ s: String, _ v: Double, tap: @escaping () -> Void = {}, change: @escaping (Double) -> Void) -> some View {
        HStack(spacing: 12) {
            Button(action: tap) { Hop(name: s).font(.system(size: 14, weight: .medium)).frame(width: 22, height: 22) }.buttonStyle(Press())
            Slide(value: v, change: change)
            Text("\(Int((v * 100).rounded()))").font(Letters.face(12.5, .semibold)).monospacedDigit().rolls(Int((v * 100).rounded())).frame(width: 28, alignment: .trailing)
        }
    }
    private func tile(_ s: String, _ t: String, _ on: Bool = false, _ help: String = "", go: @escaping () -> Void) -> some View {
        Button(action: go) { Tile(on: on) { HStack(spacing: 9) { Hop(name: s).font(.system(size: 14, weight: .medium)).frame(width: 20); Text(t).font(Letters.face(12.5, .semibold)).lineLimit(1).contentTransition(.interpolate) } }.frame(height: 42) }.buttonStyle(Press()).help(help).animation(.small, value: on).animation(.small, value: t)
    }
}

/// The line above a page that was opened from the controls.
struct Heading: View {
    var title: String, back: () -> Void
    var body: some View {
        HStack {
            Text(title).font(Letters.face(13, .semibold))
            Spacer()
            Button(action: back) { Text("Done").font(Letters.face(12, .semibold)).foregroundStyle(Color.dim).padding(.horizontal, 6).frame(height: 22) }.buttonStyle(Press())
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
                Empty(symbol: "speaker.slash", title: "macOS doesn't allow it yet", detail: "Switch on FaceNotch under Screen & System Audio Recording.").transition(.blurReplace)
                Button { Permission.openSettings() } label: { Text("Open the settings").font(Letters.face(12, .semibold)).foregroundStyle(.black).padding(.horizontal, 16).frame(height: 30).background(Capsule().fill(.white)) }.buttonStyle(Press())
            } else if mixer.apps.isEmpty {
                Empty(symbol: "speaker.wave.2", title: "Nothing is playing", detail: "Apps show up here as soon as they make a sound.").transition(.blurReplace)
            } else {
                ScrollView { VStack(spacing: 5) { ForEach(mixer.apps) { row($0).transition(.opacity) } }.animation(.open, value: mixer.apps.map(\.id)) }.scrollIndicators(.never).transition(.blurReplace)
                if Permission.sound == .unknown { Text("macOS asks once to record sound. That's how one app can be turned down. Nothing is kept.").font(Letters.face(11)).foregroundStyle(Color.dim).lineLimit(1).minimumScaleFactor(0.85) }
            }
        }.animation(.open, value: mixer.refused).animation(.open, value: mixer.apps.isEmpty)
    }
    private func row(_ a: AppVolume) -> some View {
        HStack(spacing: 11) {
            Button { mixer.mute(a.id) } label: {
                Image(nsImage: NSWorkspace.shared.icon(forFile: a.path)).resizable().frame(width: 28, height: 28).opacity(a.muted ? 0.35 : 1)
                    .overlay(alignment: .bottomTrailing) { if a.muted { Image(systemName: "speaker.slash.fill").font(.system(size: 8, weight: .bold)).foregroundStyle(.black).frame(width: 15, height: 15).background(Circle().fill(.white)).transition(.scale.combined(with: .opacity)) } }
            }.buttonStyle(Press()).help(a.muted ? "Unmute" : "Mute")
            Text(a.name).font(Letters.face(12.5, .semibold)).lineLimit(1).frame(width: 112, alignment: .leading).opacity(a.playing ? 1 : 0.6)
            Slide(value: a.muted ? 0 : a.level) { mixer.set(a.id, level: $0) }
            Text("\(Int(((a.muted ? 0 : a.level) * 100).rounded()))").font(Letters.face(12.5, .semibold)).monospacedDigit().rolls(Int(((a.muted ? 0 : a.level) * 100).rounded())).frame(width: 28, alignment: .trailing)
        }.frame(height: 36).animation(.small, value: a.muted).animation(.small, value: a.playing)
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
                        HStack(spacing: 6) { Text(Profile.all[i].1).font(Letters.face(12.5, .semibold)); if on { SignMark(size: 13).transition(.opacity) } }
                        Text(i == 0 ? "When no other one fits" : apps.isEmpty ? "By hand, or add the app you're using" : "With " + apps.map(\.name).joined(separator: ", ")).font(Letters.face(10.5)).foregroundStyle(Color.dim)
                    }.lineLimit(1)
                    Spacer(minLength: 130)
                }
                .padding(.horizontal, 12).frame(height: 42)
                .background(RoundedRectangle(cornerRadius: 14, style: .continuous).fill(Color.tile))
                .overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(.white.opacity(on ? 0.75 : 0.08), lineWidth: on ? 1.3 : 0.8))
            }.buttonStyle(Press())
            if i > 0, let f = modes.front {
                Button { withAnimation(.small) { modes.toggleFront(i) } } label: {
                    Text((has ? "Remove " : "Add ") + (f.name.count > 13 ? String(f.name.prefix(12)) + "…" : f.name)).font(Letters.face(11.5, .semibold)).padding(.horizontal, 11).frame(height: 26).background(Capsule().fill(.white.opacity(0.13)))
                }.buttonStyle(Press()).padding(.trailing, 8)
            }
        }
    }
}

struct Empty: View {
    var symbol: String, title: String, detail: String
    var body: some View {
        VStack(spacing: 5) {
            Glyph(name: symbol, size: 22, weight: .regular).foregroundStyle(Color.dim).padding(.bottom, 3)
            Text(title).font(Letters.face(13, .semibold))
            Text(detail).font(Letters.face(11.5)).foregroundStyle(Color.dim)
        }.frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

struct CopiesPage: View {
    var state: NotchState
    @ObservedObject var copies: Copies
    @State private var over: UUID?
    var body: some View {
        if copies.list.isEmpty {
            Empty(symbol: "doc.on.clipboard", title: Prefs.copies ? "Nothing copied yet" : "Remembering copies is off", detail: Prefs.copies ? "What you copy shows up here. Click it to copy it again." : "You can switch it on in the settings.").transition(.blurReplace)
        } else {
            VStack(alignment: .leading, spacing: 8) {
                HStack {
                    Text(Prefs.pasteOnClick && Typist.allowed ? "Click to paste" : "Click to copy again").font(Letters.face(11.5)).foregroundStyle(Color.dim)
                    Spacer()
                    Button("Clear") { withAnimation(.small) { copies.clear() } }.buttonStyle(Press()).font(Letters.face(11.5, .semibold)).foregroundStyle(Color.dim)
                }
                ScrollView(.horizontal) {
                    HStack(spacing: 9) { ForEach(copies.list) { card($0).transition(.scale(scale: 0.85).combined(with: .opacity)) } }.animation(.open, value: copies.list.map(\.id))
                }.scrollIndicators(.never)
            }.transition(.blurReplace)
        }
    }
    private func card(_ c: Copy) -> some View {
        let done = copies.justCopied == c.id
        return Button { state.use(c) } label: {
            VStack(alignment: .leading, spacing: 6) {
                if case .image(let d) = c.kind, let i = NSImage(data: d) {
                    Image(nsImage: i).resizable().aspectRatio(contentMode: .fill).frame(width: 118, height: 82).clipShape(RoundedRectangle(cornerRadius: 9, style: .continuous))
                } else {
                    Text(c.words).font(Letters.face(11.5, .medium)).lineLimit(5).multilineTextAlignment(.leading).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                }
                HStack {
                    Image(systemName: done ? "checkmark" : c.symbol).font(.system(size: 10, weight: .semibold))
                    if done { Text("Copied").font(Letters.face(10.5, .semibold)) }
                    Spacer()
                }.opacity(done ? 1 : 0.5)
            }
            .padding(11).frame(width: 140, height: 124)
            .foregroundStyle(done ? .black : .white)
            .background(RoundedRectangle(cornerRadius: 15, style: .continuous).fill(done ? Color.white : over == c.id ? .white.opacity(0.15) : .tile))
        }
        .buttonStyle(Press())
        .overlay(alignment: .bottomTrailing) {
            if over == c.id || copies.pinned.contains(c.id) {
                Button { withAnimation(.open) { copies.pin(c) } } label: { Image(systemName: copies.pinned.contains(c.id) ? "pin.fill" : "pin").font(.system(size: 9.5, weight: .bold)).frame(width: 22, height: 22) }.buttonStyle(Press()).padding(.vertical, 6).padding(.trailing, over == c.id ? 28 : 6).foregroundStyle(done ? .black : .white).help("Keep it in front")
            }
        }
        .overlay(alignment: .bottomTrailing) {
            if over == c.id { Button { withAnimation(.small) { copies.remove(c) } } label: { Image(systemName: "xmark").font(.system(size: 9, weight: .bold)).frame(width: 22, height: 22) }.buttonStyle(Press()).padding(6) }
        }
        .animation(.small, value: done)
        .onHover { on in withAnimation(.easeOut(duration: 0.14)) { over = on ? c.id : over == c.id ? nil : over } }
    }
}

struct ShelfPage: View {
    @ObservedObject var shelf: Shelf
    var dropping: Bool
    @State private var over: URL?
    var body: some View {
        Group {
            if shelf.files.isEmpty { Empty(symbol: "tray.and.arrow.down", title: dropping ? "Let go to keep it here" : "Drop files here", detail: "Drag them out again wherever you need them.").transition(.blurReplace) }
            else {
                HStack(spacing: 12) {
                    ScrollView(.horizontal) { HStack(spacing: 8) { ForEach(shelf.files, id: \.self) { file($0).transition(.scale(scale: 0.85).combined(with: .opacity)) } }.animation(.open, value: shelf.files).padding(.horizontal, 10) }.scrollIndicators(.never)
                    VStack(spacing: 8) {
                        small("AirDrop", "dot.radiowaves.left.and.right") { shelf.share() }
                        small("Clear", "xmark") { withAnimation(.small) { shelf.clear() } }
                    }.frame(width: 88).padding(.trailing, 10)
                }.transition(.blurReplace)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(dropping ? Color.white.opacity(0.14) : .white.opacity(0.05)))
        .overlay(RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(.white.opacity(dropping ? 0.7 : 0.18), style: StrokeStyle(lineWidth: 1.2, dash: shelf.files.isEmpty ? [6, 5] : [])))
        .animation(.open, value: shelf.files.isEmpty).animation(.small, value: dropping)
    }
    private func small(_ t: String, _ s: String, go: @escaping () -> Void) -> some View {
        Button(action: go) { HStack(spacing: 5) { Image(systemName: s).font(.system(size: 10.5, weight: .semibold)); Text(t).font(Letters.face(11.5, .semibold)) }.frame(maxWidth: .infinity).frame(height: 32).background(Capsule().fill(Color.tile)) }.buttonStyle(Press())
    }
    private func file(_ u: URL) -> some View {
        VStack(spacing: 5) {
            Image(nsImage: NSWorkspace.shared.icon(forFile: u.path)).resizable().frame(width: 52, height: 52)
            Text(u.lastPathComponent).font(Letters.face(10.5, .medium)).lineLimit(1).truncationMode(.middle).frame(width: 76)
        }
        .padding(7).background(RoundedRectangle(cornerRadius: 12, style: .continuous).fill(over == u ? Color.tile : .clear))
        .overlay(alignment: .topTrailing) { if over == u { Button { withAnimation(.small) { shelf.remove(u) } } label: { Image(systemName: "xmark.circle.fill").font(.system(size: 13)) }.buttonStyle(Press()).padding(3) } }
        .onHover { on in withAnimation(.easeOut(duration: 0.14)) { over = on ? u : over == u ? nil : over } }
        .onTapGesture(count: 2) { NSWorkspace.shared.open(u) }
        .onDrag { NSItemProvider(contentsOf: u) ?? NSItemProvider() }
    }
}

/// Claude's burst of rays, drawn by us. Windows has the same.
struct Rays: Shape {
    private static let lines: [(CGFloat, CGFloat, CGFloat, CGFloat)] = [
        (13.2, 12.1, 21.4, 12.7), (13.0, 12.7, 19.2, 16.7), (12.6, 13.1, 16.3, 20.1), (11.9, 13.2, 11.1, 20.4), (11.3, 13.0, 6.7, 19.9), (10.9, 12.6, 4.3, 16.1),
        (10.8, 12.0, 2.7, 11.8), (11.0, 11.4, 4.5, 7.3), (11.5, 10.9, 7.9, 4.0), (12.0, 10.8, 12.2, 2.5), (12.7, 11.0, 16.6, 4.9), (13.1, 11.5, 20.2, 8.0)]
    func path(in r: CGRect) -> Path {
        let k = min(r.width, r.height) / 24
        var p = Path()
        for l in Self.lines { p.move(to: CGPoint(x: r.midX + (l.0 - 12) * k, y: r.midY + (l.1 - 12) * k)); p.addLine(to: CGPoint(x: r.midX + (l.2 - 12) * k, y: r.midY + (l.3 - 12) * k)) }
        return p
    }
}
/// A symbol of macOS, or Claude's own.
struct Glyph: View {
    var name: String, size: CGFloat, weight = Font.Weight.semibold
    var body: some View {
        if name == "sparkle" { let s = size * 1.25; Rays().stroke(style: StrokeStyle(lineWidth: s * 0.085, lineCap: .round)).frame(width: s, height: s) }
        else { Image(systemName: name).font(.system(size: size, weight: weight)) }
    }
}
/// Words as wide as they are, or as wide as there's room. Then they glide past.
struct Fit: View {
    var text: String, size: CGFloat = 12.5
    var body: some View { Glide(text: text, size: size).frame(maxWidth: Glide.width(text, size, .semibold) + 1) }
}
