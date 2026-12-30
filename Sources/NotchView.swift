import ImageIO
import SwiftUI
import UniformTypeIdentifiers

extension Color {
    static let tile = Color.white.opacity(0.09), dim = Color.white.opacity(0.62)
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
    @ObservedObject var backdrop = Backdrop.shared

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
        let shape = NotchShape(top: top, bottom: state.isOpen ? min(58, 46 * CGFloat(state.style.corners) / 100) * state.scale : (state.showsFace ? 28 : card ? 24 : big ? 36 : min(island ? 16 : state.pop == nil ? state.place.real ? 10 : 12 : 17, z.height / 2)) * CGFloat(state.style.corners) / 100, island: island)
        let lit = state.pop.map { $0.kind == .card && !state.isOpen && !state.locked ? state.light($0) : .clear } ?? .clear
        // Closed it's black, like the real one. What opens or pops up is on the chosen ground.
        let own = state.style.surface != .black && !state.locked && (state.isOpen || card || state.pop != nil && !state.place.real)
        // At a side of a small screen its light would reach the camera.
        let tight = state.lean != 0 && abs(state.lean) - z.width / 2 - state.cam.width / 2 < 26
        return ZStack(alignment: .top) {
            if card, !state.isOpen, !state.locked { PileEdges(shape: shape, count: state.pile.count, spread: state.spread).padding(.horizontal, -apart / 2) }
            // On another ground the shape is only there for its shadow.
            ZStack {
                shape.fill(own ? LinearGradient(colors: [.black], startPoint: .top, endPoint: .bottom) : ground(z))
                    .shadow(color: .black.opacity(big ? 0.45 : 0), radius: big ? 16 : 0, y: big ? 7 : 0)
                    // A card shines a little around itself.
                    .shadow(color: lit.opacity(card && !tight ? 0.5 : 0), radius: card ? 13 : 0)
                if own { shape.fill(.black).blendMode(.destinationOut) }
            }.compositingGroup().padding(.horizontal, -apart / 2)
            if own { surface(shape, z, top, island).padding(.horizontal, -apart / 2).transition(.opacity) }
            if !own, !state.isOpen, !card { hem(shape, z).padding(.horizontal, -apart / 2).transition(.opacity) }
            content.frame(width: z.width, height: z.height, alignment: .top)
                .clipShape(shape.inset(by: top))
                .modifier(Legible(on: state.style.surface == .clear || state.style.surface == .gradient && state.style.oatmeal))
            if let p = state.pop, p.kind == .card, !state.isOpen, !state.locked { CardEdge(shape: shape, tint: state.light(p)).id(state.cards).padding(.horizontal, -apart / 2).transition(.opacity) }
            if let l = state.line { Line(line: l).padding(.horizontal, NotchState.edge).frame(width: z.width, height: z.height - 2.5, alignment: .bottom).transition(.opacity) }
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
        .animation(.open, value: state.sign).animation(.open, value: state.second).animation(.open, value: state.bubbles.left).animation(.open, value: state.light)
        .animation(.open, value: state.search.found.count).animation(.open, value: state.search.browsing).animation(.open, value: state.reminders.list.count)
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
            let k = state.scale, w = state.openWidth * k, left = (NotchPanel.area.width - w) / 2 + state.lean + 20 * k, part = (i.location.x - left) / (w - 40 * k)
            return max(0, min(state.choices.count - 1, Int(part * CGFloat(state.choices.count))))
        }
        func validateDrop(info: DropInfo) -> Bool { info.hasItemsConforming(to: [.fileURL]) }
        func dropEntered(info: DropInfo) {
            if Sorter.shared.enter() { return }
            state.choices = Converter.choices(files(), tools: state.style.dropTools)
            withAnimation(.small) { state.over = at(info); state.dropping = true }
        }
        func dropUpdated(info: DropInfo) -> DropProposal? { if Sorter.shared.on { Sorter.shared.over(info.location, state.shelf); return DropProposal(operation: .copy) }; let n = at(info); if n != state.over { state.over = n }; return DropProposal(operation: .copy) }
        func dropExited(info: DropInfo) { if Sorter.shared.leave() { return }; withAnimation(.small) { state.dropping = false } }
        func performDrop(info: DropInfo) -> Bool {
            if Sorter.shared.leave() { return true }
            let what = state.choices.indices.contains(state.over) ? state.choices[state.over].what : .keep, l = files()
            withAnimation(.open) { state.dropping = false }
            if !l.isEmpty { state.drop(l, what); return true }
            for p in info.itemProviders(for: [.fileURL]) { _ = p.loadObject(ofClass: URL.self) { u, _ in if let u { DispatchQueue.main.async { state.drop([u], .keep) } } } }
            return true
        }
    }

    /// The chosen ground, cut by the shape, with light along its lower edge. Around a camera it begins black.
    private func surface(_ shape: NotchShape, _ z: CGSize, _ ear: CGFloat, _ island: Bool) -> some View {
        Ground(surface: state.style.surface, corner: shape.bottom, hangs: !island, ear: ear, song: state.playing ? music.tints : nil)
            .overlay(alignment: .top) {
                if state.place.real { LinearGradient(stops: [.init(color: .black, location: 0), .init(color: .black, location: 0.62), .init(color: .clear, location: 1)], startPoint: .top, endPoint: .bottom).frame(height: state.place.height * 1.6) }
            }
            .clipShape(shape)
            .overlay { shape.stroke(LinearGradient(colors: [.clear, .white.opacity(state.style.surface.rim)], startPoint: .top, endPoint: .bottom), lineWidth: 1) }
    }

    /// The colors of a closed notch on a surface that has some. Nothing for black, graphite and the glasses.
    private var hues: [Color] {
        switch state.style.surface {
        case .paper: return backdrop.trio
        case .gradient: return state.style.lights
        case .music: let c = (state.playing ? music.tints : nil) ?? backdrop.pair; return [c.0, c.1]
        default: return []
        }
    }
    /// Closed, the notch stays black, with those colors along its lower edge: that's what shows below a real one.
    @ViewBuilder private func hem(_ shape: NotchShape, _ z: CGSize) -> some View {
        let c = hues
        if !c.isEmpty, !state.locked, !state.thin, z.height >= 12 {
            // The one at the left, the one in the middle and the one at the right.
            let across = c.count > 2 ? [c[0], c[2], c[1]] : c
            LinearGradient(colors: across, startPoint: .leading, endPoint: .trailing)
                .mask { LinearGradient(stops: [.init(color: .clear, location: max(0, 1 - 9 / z.height)), .init(color: .black, location: max(0, 1 - 2 / z.height))], startPoint: .top, endPoint: .bottom) }
                .clipShape(shape).allowsHitTesting(false)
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
            VStack(spacing: 0) {
                FaceMark(look: state.look)
                if let w = state.faceWords { Text(w).font(Letters.face(12.5, .medium)).foregroundStyle(.white.opacity(0.85)).lineLimit(1).fixedSize().id(w).transition(.opacity.animation(.easeOut(duration: 0.2).delay(0.1))) }
            }
            // The lock's middle is 70 from the top, or lower under a camera, so that the open shackle stays clear of it.
            .padding(.top, real ? max(24, state.place.height) : 24).frame(width: state.size.width, height: state.size.height, alignment: .top).transition(appear)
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
                let row = state.pieces, last = row.last ?? []
                if real {
                    let left = row.first ?? []
                    if song {
                        // The cover and the bars sit at the outer ends, like in the Dynamic Island.
                        around(group(left, t.date).padding(.leading, NotchState.edge).padding(.trailing, 8).frame(width: state.wing, alignment: .leading), group(last, t.date).padding(.trailing, NotchState.edge).frame(width: state.wing, alignment: .trailing))
                    } else {
                        // Each side sits in the middle of its wing, so the space left and right of it is the same.
                        around(group(left, t.date).padding(.horizontal, 6).frame(width: state.wing), group(last, t.date).padding(.horizontal, 6).frame(width: state.wing)).minimumScaleFactor(0.7)
                    }
                } else if song {
                    // The title gets all the room up to the bars.
                    HStack(spacing: 12) { group(row[0], t.date).frame(maxWidth: .infinity, alignment: .leading); group(last, t.date) }.padding(.horizontal, NotchState.edge)
                } else {
                    // In layers, so that the middle is the middle however long the sides are.
                    ZStack {
                        if row.count != 1, let l = row.first { group(l, t.date).frame(maxWidth: .infinity, alignment: .leading) }
                        if row.count != 2, !row.isEmpty { group(row[row.count / 2], t.date) }
                        if row.count > 1 { group(last, t.date).frame(maxWidth: .infinity, alignment: .trailing) }
                    }.padding(.horizontal, NotchState.edge)
                }
            }
        }
        .font(Letters.face(12.5, .semibold)).lineLimit(1).fixedSize(horizontal: false, vertical: true)
        .frame(height: state.pop.map { $0.kind == .card || state.hang($0) != nil } == true ? nil : state.place.height)
    }

    private func group(_ l: [NotchState.Piece], _ now: Date) -> some View { HStack(spacing: NotchState.between) { ForEach(l, id: \.self) { piece($0, now) } } }
    @ViewBuilder private func piece(_ p: NotchState.Piece, _ now: Date) -> some View {
        switch p {
        case .dot: InUse(watch: state.watch, on: state.style.sensors, muted: state.controls.micMuted == true)
        case .sign: if let s = state.sign { mark(s).transition(.blurReplace) }
        case .title: if let m = music.track { Glide(text: m.title, size: 12.5) }
        case .gadget: SignOf(sign: .device, state: state).font(.system(size: 11.5))
        case .bars: Bars(tint: music.tint, real: state.style.realBars, still: music.track?.playing != true)
        case .count: middle(now)
        case .slot(let n): slot(n, now)
        }
    }
    /// The time, or what counts at the moment in its place.
    @ViewBuilder private func middle(_ now: Date) -> some View {
        switch state.sign {
        case .timer: Text(Countdown.text(timer.left(now))).font(Letters.face(12.5, .semibold)).monospacedDigit().foregroundStyle(Color.orange).rolls(Countdown.text(timer.left(now)))
        case .watch: Text(Lapse.text(state.lapse.time(now))).monospacedDigit().rolls(Lapse.text(state.lapse.time(now)))
        case .tape: Text(Recorder.text(recorder.since, now)).monospacedDigit().rolls(Recorder.text(recorder.since, now))
        case .load: if let l = state.watch.loading, l >= 0 { Text("\(Int(l * 100))%").monospacedDigit().rolls(Int(l * 100)) }
        default: slot(state.slots.1, now)
        }
    }
    private func time(_ now: Date) -> some View {
        let t = Words.time(now, state.style, seconds: state.style.seconds == 2)
        return Text(t).font(Letters.face(12.5, state.style.clockWeight, state.style.font)).letters(state.style.font).monospacedDigit().foregroundStyle(state.style.clockTint).rolls(t, by: now.timeIntervalSinceReferenceDate)
    }
    /// As bright and as strong as the time, so the two belong together.
    private func date(_ now: Date) -> some View {
        Text(Words.date(now, state.style.dateAs)).font(Letters.face(12.5, state.style.clockWeight, state.style.font)).letters(state.style.font).foregroundStyle(state.style.clockTint)
    }
    @ViewBuilder private func slot(_ s: Int, _ now: Date) -> some View {
        if state.shows(s) {
            switch s {
            case 1: time(now)
            case 2: date(now)
            case 8: HStack(spacing: 9) { date(now); time(now) }
            case 3: if let p = battery.power { BatteryMark(power: p, tint: state.style.clockTint) }
            case 4: if let w = weather.now { HStack(spacing: 4) { SkyMark(sky: w.sky, size: 11.5, tint: state.style.clockColour ? state.style.tint : nil); Text(weather.degrees(w.degrees)).monospacedDigit().rolls(w.degrees) }.foregroundStyle(state.style.clockTint) }
            case 5: if let l = state.limit { HStack(spacing: 4) { Glyph(name: "sparkle", size: 10.5); Text("\(l)%").monospacedDigit().rolls(l) }.foregroundStyle(l >= 90 ? .orange : state.style.clockTint) }
            case 7: if let m = state.next { HStack(spacing: 4) { Image(systemName: "calendar").font(.system(size: 10.5, weight: .semibold)); Text(m.when(now)) }.foregroundStyle(state.style.clockTint) }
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
        if p.kind == .card { card(p) } else if let d = state.hang(p) { hanging(p, d) } else {
            switch p.kind {
            case .plain, .card:
                around(HStack(spacing: 6) { Glyph(name: p.symbol, size: 12.5).foregroundStyle(p.tint).modifier(Leap()); Fit(text: p.left) }.padding(.horizontal, 8).modifier(beside).modifier(Wash(tint: state.light(p))),
                       Fit(text: p.right).monospacedDigit().foregroundStyle(p.tint).padding(.horizontal, 8).modifier(beside))
            case .level(let v):
                around(HStack(spacing: 6) { Image(systemName: p.symbol).morphs(p.symbol).modifier(Leap()); Text(p.left) }.modifier(beside).modifier(Wash(tint: state.style.tint)),
                       ZStack(alignment: .leading) { Capsule().fill(.white.opacity(0.2)); Capsule().fill(state.style.tint).frame(width: 62 * max(0, min(1, v))) }.frame(width: 62, height: 5).modifier(beside))
            case .done, .wrong:
                around(SignMark(bad: p.kind == .wrong, swatch: p.swatch).modifier(beside), Fit(text: p.right).padding(.horizontal, 10).modifier(beside))
            case .song where !state.place.real:
                // The title gets all the room that the artist leaves.
                HStack(spacing: 10) {
                    HStack(spacing: 7) { Cover(image: music.cover, size: 20, corner: 5); Glide(text: p.left, size: 12.5) }.frame(maxWidth: .infinity, alignment: .leading)
                    if !p.right.isEmpty { Text(p.right).foregroundStyle(.white.opacity(0.7)).truncationMode(.tail).frame(width: min(110, ceil(Letters.wide(p.right, 12.5, .semibold)) + 1), alignment: .trailing) }
                }.padding(.horizontal, NotchState.edge)
            case .song:
                around(HStack(spacing: 7) { Cover(image: music.cover, size: 20, corner: 5); Glide(text: p.left, size: 12.5) }.padding(.leading, 12).padding(.trailing, 8).modifier(beside),
                       Text(p.right).foregroundStyle(.white.opacity(0.7)).truncationMode(.tail).padding(.leading, 8).padding(.trailing, 12).modifier(beside))
            }
        }
    }
    /// Long words below the camera, with the picture beside it.
    @ViewBuilder private func hanging(_ p: Pop, _ d: NotchState.Hang) -> some View {
        let words = Text(d.words).font(Letters.face(12.5, .semibold)).lineLimit(d.rows).multilineTextAlignment(state.place.real ? .center : .leading).minimumScaleFactor(0.9).fixedSize(horizontal: false, vertical: true)
        if state.place.real {
            let side = (d.size.width - state.place.width) / 2
            VStack(spacing: 2) {
                around(hung(p).frame(width: side), Color.clear.frame(width: side, height: 1)).frame(height: state.place.height)
                words.frame(width: d.room)
            }.frame(width: d.size.width, height: d.size.height, alignment: .top)
        } else {
            HStack(spacing: 10) { hung(p).frame(width: 20); words.frame(maxWidth: d.room, alignment: .leading) }.frame(width: d.size.width, height: d.size.height)
        }
    }
    @ViewBuilder private func hung(_ p: Pop) -> some View {
        switch p.kind {
        case .done, .wrong: SignMark(bad: p.kind == .wrong, swatch: p.swatch)
        case .song: Cover(image: music.cover, size: 20, corner: 5)
        default: Glyph(name: p.symbol, size: 12.5).foregroundStyle(p.tint).modifier(Leap())
        }
    }
    /// Lines under the notch, for what has to be read. The next one pushes the last one up.
    private func card(_ p: Pop) -> some View {
        let up = Animation.motion == 0 || !Animation.flows ? 0.0 : 26
        let push = AnyTransition.asymmetric(insertion: .opacity.combined(with: .offset(y: up)), removal: .opacity.combined(with: .offset(y: -up)))
        return VStack(spacing: 0) {
            ZStack {
                // By itself a card can't be swiped, and a click on it never gets this far.
                CardView(pop: p, tint: state.light(p)).contentShape(Rectangle()).onTapGesture { if !state.pile.isEmpty { state.lead(p) } }
                    .modifier(Swipes(axis: .horizontal, length: CardView.width, corner: 20, symbol: "xmark", on: !state.pile.isEmpty) { state.toss(p) })
                    .id(state.cards).transition(push)
            }
            if state.spread { Piled(state: state) }
        }
        .transition(push)
        .padding(.top, state.place.real ? state.place.height - 6 : 6)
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
        case .call: CallMark()
        case .song: Cover(image: state.music.cover, size: ring ? 18 : 20, corner: ring ? 9 : 5)
        case .tape: Circle().fill(state.style.tint).frame(width: 8, height: 8)
        case .timer:
            if ring, state.timer.total > 0 {
                TimelineView(.periodic(from: .now, by: 1)) { t in
                    Circle().trim(from: 0, to: state.timer.left(t.date) / max(1, state.timer.total)).stroke(Color.orange, style: StrokeStyle(lineWidth: 2.4, lineCap: .round)).rotationEffect(.degrees(-90)).frame(width: 15, height: 15)
                }
            } else { Image(systemName: "timer").foregroundStyle(Color.orange) }
        case .watch: Image(systemName: "stopwatch")
        case .load: Image(systemName: "arrow.down.circle")
        case .device: if let g = state.monitor.gadgets.first(where: \.worn) { Image(systemName: g.symbol).foregroundStyle(g.battery ?? 100 <= 15 ? .orange : .white.opacity(0.8)) }
        case .weather: if let w = Weather.shared.now { HStack(spacing: 4) { SkyMark(sky: w.sky, size: 11.5, tint: state.style.clockColour ? state.style.tint : nil); Text(Weather.shared.degrees(w.degrees)).monospacedDigit().rolls(w.degrees) }.foregroundStyle(state.style.clockTint) }
        }
    }
}

/// A small orange dot while some app uses the microphone or the camera. It's pale while the microphone is muted.
struct InUse: View {
    @ObservedObject var watch: Watch
    var on: Bool, muted = false, tips = true
    var body: some View {
        if on, watch.mic || watch.camera { Circle().fill(muted && !watch.camera ? .white.opacity(0.5) : Color.sensor).frame(width: 6, height: 6).transition(.scale.combined(with: .opacity)).help(tips ? (watch.camera ? "The camera is in use" : "The microphone is in use") : "") }
    }
}

/// The same dot in the open notch. Pointing at it says who is listening, as far as macOS tells.
struct InUseHint: View {
    @ObservedObject var watch: Watch
    var muted: Bool
    @State private var over = false
    @State private var apps: [String] = []
    private var words: String {
        let mic = apps.isEmpty ? "Microphone in use" : "Microphone: " + apps.joined(separator: ", ")
        return watch.camera ? (watch.mic ? "Camera in use \u{00B7} " + mic : "Camera in use") : mic
    }
    var body: some View {
        InUse(watch: watch, on: true, muted: muted, tips: false).frame(width: 22, height: 30).contentShape(Rectangle())
            .overlay(alignment: .bottomTrailing) {
                if over {
                    Text(words).font(Letters.face(11, .semibold)).lineLimit(1).fixedSize().padding(.horizontal, 8).frame(height: 18)
                        .background(Capsule().fill(.black.opacity(0.92))).offset(y: 24).allowsHitTesting(false).transition(.opacity)
                }
            }
            .onHover { h in
                if h, watch.mic {
                    DispatchQueue.global(qos: .userInitiated).async {
                        let found = Watch.micUsers()
                        DispatchQueue.main.async { apps = found }
                    }
                }
                withAnimation(.small) { over = h }
            }
            .accessibilityElement().accessibilityLabel(words)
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
    var power: Power, tint = Color.white
    var body: some View {
        let c: Color = power.plugged ? .green : power.percent <= 20 ? .orange : tint
        HStack(spacing: 1.5) {
            ZStack(alignment: .leading) {
                RoundedRectangle(cornerRadius: 4, style: .continuous).fill(.white.opacity(0.28))
                Rectangle().fill(c).frame(width: 25 * CGFloat(power.percent) / 100)
                Text("\(power.percent)").font(Letters.face(9.5, .bold)).monospacedDigit().rolls(power.percent).foregroundStyle(.black).frame(width: 25)
            }
            .frame(width: 25, height: 13).clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
            Capsule().fill(.white.opacity(0.4)).frame(width: 1.6, height: 4.5)
        }
    }
}

// MARK: Open

/// Every button: a little bigger and brighter when it's pointed at, and pushed in while it's pressed. Tiles and wide rows go in less.
struct Press: ButtonStyle {
    /// How much it grows. Wide ones grow less, or they'd touch what's beside them.
    var grow = 1.03, tile = false
    func makeBody(configuration c: Configuration) -> some View { Pushed(label: c.label, down: c.isPressed, grow: tile ? min(grow, 1.015) : grow, into: tile || grow <= 1.02 ? 0.98 : 0.96) }
}
struct Pushed<L: View>: View {
    var label: L, down: Bool, grow = 1.03, into = 0.96
    @State private var over = false
    @State private var count = 0
    @Environment(\.isEnabled) private var on
    @Environment(\.accessibilityReduceMotion) private var still
    var body: some View {
        label.environment(\.presses, count).contentShape(Rectangle())
            .scaleEffect(still && !Glide.always ? 1 : down ? into : over && on ? grow : 1)
            .brightness(over && on && !down ? 0.07 : 0).opacity(down ? 0.75 : 1)
            .animation(down ? Move.down : Move.up, value: down).animation(Move.still ? Move.fade : .easeOut(duration: 0.15), value: over)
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
    var body: some View { Image(systemName: name).morphs(name).symbolEffect(.bounce, value: still ? 0 : presses) }
}
struct OpenView: View {
    /// Handed over, so what's drawn always changes together with the size around it.
    let page: Page
    @ObservedObject var state: NotchState
    @ObservedObject var music: Music
    @ObservedObject var battery: Battery
    @ObservedObject var timer: Countdown
    @ObservedObject var recorder: Recorder
    @ObservedObject private var updates = Updates.shared
    @State private var over: Page?
    @State private var gear = false
    @State private var pin = false

    private func tab(_ p: Page) -> some View {
        let on = page.tab == p, named = over == p || state.named == p
        // One of the pages under More leads back there.
        return Button { state.go(on && p != .more && state.rest.contains(p) && state.rest.count > 1 ? .more : p) } label: {
            Glyph(name: p.symbol, size: 17, weight: .medium).frame(width: Self.across, height: 30)
                .foregroundStyle(on || named ? .white : .white.opacity(0.5)).contentShape(Rectangle())
        }
        .buttonStyle(Press()).accessibilityLabel(p.name)
        // Where the line stands while it's the open one.
        .overlay(alignment: .bottom) { Color.clear.frame(width: 16, height: 2.5).spot(p).offset(y: 4).allowsHitTesting(false) }
        // Its name, just below it. It takes no room, so nothing moves under the pointer.
        .overlay(alignment: .bottom) {
            if named {
                Text(p.name).font(Letters.face(11, .semibold)).lineLimit(1).fixedSize().padding(.horizontal, 8).frame(height: 18)
                    .background(Capsule().fill(.black.opacity(0.92))).offset(y: 24).allowsHitTesting(false).transition(.opacity)
            }
        }
        .onHover { h in withAnimation(.small) { if h { over = p } else if over == p { over = nil } } }
        .aim("tab " + p.rawValue).fontDesign(nil).fontWidth(nil).transition(.blurReplace)
    }
    /// How wide a tab is, and the room between two.
    private static let across: CGFloat = 32, between: CGFloat = 6
    /// The part of the settings that belongs to what's open.
    private var part: Part? {
        switch page {
        case .home: return nil
        case .claude, .ask: return .ai
        case .update, .news: return .about
        default: return .notch
        }
    }

    /// The tabs, and at the right the time, what's being done, the pin and the settings.
    private var bar: some View {
        let l = state.row + (state.last.map { [$0] } ?? [])
        let tabs = (Self.across + Self.between) * CGFloat(l.count) - Self.between
        let speaks = Spoken.enabled
        let room = state.openWidth - 2 * NotchState.inset - (speaks ? 92 : 62) - (state.inUse ? 22 : 0)
        let recorded = Letters.wide("88:88", 12, .semibold) + 5, taped = state.taping ? 31 + recorded : 0
        let offers = updates.found != nil && state.mark == nil && page != .update, offered = offers ? Letters.wide("Update", 12, .semibold) + 38 : 0
        // What has to be read takes the place of the tabs for a moment, if there's no room next to them.
        let words = state.mark.flatMap { $0.bad || $0.says ? $0.words : nil }.map { Glide.width($0, 12, .semibold) + 1 }
        let covers = tabs + taped + (words ?? 0) + 8 > room && words != nil, free = room - (covers ? 0 : tabs) - taped - 8
        return HStack(spacing: 0) {
            if !covers {
                HStack(spacing: Self.between) { ForEach(l) { tab($0) } }
                    // A line under the open one, which slides to the next and stretches on its way.
                    .pill(page.tab, light: 1)
                    .aim("tabs").transition(.blurReplace)
            }
            Spacer(minLength: 0)
            if state.taping {
                Button { state.tool(.record) } label: {
                    TimelineView(.periodic(from: Date(timeIntervalSinceReferenceDate: 0), by: 1)) { t in
                        HStack(spacing: 5) { RoundedRectangle(cornerRadius: 2).fill(state.style.tint).frame(width: 8, height: 8); Text(Recorder.text(recorder.since, t.date)).font(Letters.face(12, .semibold)).monospacedDigit().rolls(Recorder.text(recorder.since, t.date)).fixedSize() }
                            .padding(.horizontal, 9).frame(height: 24).background(Capsule().fill(.white.opacity(0.14)))
                    }
                }.buttonStyle(Press()).help("Stop the recording").padding(.trailing, 5).transition(.blurReplace)
            }
            // After Later, the update waits here.
            if offers, free >= 30 {
                Button { state.page = .update } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "arrow.down.circle.fill").font(.system(size: 14, weight: .medium))
                        if free >= offered { Text("Update").font(Letters.face(12, .semibold)).fixedSize() }
                    }.foregroundStyle(state.style.tint).padding(.horizontal, 7).frame(height: 30)
                }.buttonStyle(Press()).help("FaceNotch \(updates.found?.version ?? "") is out")
            }
            // What went wrong needs words, a tick doesn't.
            // Words that are longer than the room take a second line, so that none of them are cut off at the side.
            if let m = state.mark, let w = words {
                Group {
                    if w <= max(40, free) { Glide(text: m.words, size: 12).frame(width: max(40, w)) }
                    else { Text(m.words).font(Letters.face(12, .semibold)).lineLimit(2).multilineTextAlignment(.trailing).minimumScaleFactor(0.8).frame(width: max(40, free), alignment: .trailing) }
                }.transition(.opacity)
            }
            else if !state.taping {
                if let p = battery.power, p.percent <= 20, !p.charging { BatteryMark(power: p).padding(.trailing, 6) }
                if page != .home, free > offered + 60 {
                    TimelineView(.everyMinute) { t in Text(Words.time(t.date, state.style)).font(Letters.face(12.5, .semibold)).monospacedDigit().rolls(Words.time(t.date, state.style), by: t.date.timeIntervalSinceReferenceDate).foregroundStyle(.white.opacity(0.9)).lineLimit(1).fixedSize() }.padding(.trailing, 3).transition(.opacity)
                }
            }
            if state.inUse { InUseHint(watch: state.watch, muted: state.controls.micMuted == true).transition(.opacity) }
            if speaks {
                Button { Spoken.shared.toggle() } label: {
                    Image(systemName: "mic").font(.system(size: 14, weight: .medium)).foregroundStyle(page == .listen ? state.style.tint : .white.opacity(0.66)).frame(width: 30, height: 30).contentShape(Rectangle())
                }.buttonStyle(Press()).help("Say a command" + (Spoken.keyName.map { " (\($0))" } ?? "")).accessibilityLabel("Say a command").aim("mic")
            }
            // Keeps the notch open while the pointer is elsewhere.
            Button { withAnimation(.small) { state.pinned.toggle() } } label: {
                Image(systemName: state.pinned ? "pin.fill" : "pin").font(.system(size: 13, weight: .medium)).morphs(state.pinned ? "pin.fill" : "pin").foregroundStyle(state.pinned ? state.style.tint : pin ? .white : .white.opacity(0.66)).frame(width: 30, height: 30).contentShape(Rectangle())
            }.buttonStyle(Press()).help(state.pinned ? "Let it close again" : "Keep it open").accessibilityLabel("Keep it open").onHover { h in withAnimation(.small) { pin = h } }
            if let m = state.mark { SignMark(bad: m.bad, swatch: m.swatch).id(m.id).frame(width: 30, height: 30).transition(.opacity) }
            else {
                Button { state.settings(part) } label: {
                    Image(systemName: "gearshape").font(.system(size: 15, weight: .medium)).foregroundStyle(gear ? .white : .white.opacity(0.66)).frame(width: 30, height: 30)
                        .contentShape(Rectangle())
                }.buttonStyle(Press()).help("Settings").aim("gear").onHover { h in withAnimation(.small) { gear = h } }
            }
        }.padding(.horizontal, NotchState.inset).frame(height: 30).animation(.small, value: covers)
    }

    /// Copies, files and the note. The parts above them stay where they are.
    @ViewBuilder private var tray: some View {
        switch page {
        case .shelf: ShelfPart(state: state).aim("files")
        case .note: NotePage(note: state.note)
        default: if state.merged { ClipsPage(state: state, note: state.note) } else { CopiesPage(state: state, copies: state.copies) }
        }
    }

    var body: some View {
        VStack(spacing: 0) {
            VStack(spacing: 0) {
                bar.padding(.top, state.above - 34).zIndex(1)
                Group {
                    switch page {
                    case .home: HomePage(state: state, battery: battery, music: music)
                    case .controls: ControlsPage(state: state, c: state.controls, recorder: recorder, monitor: state.monitor, timer: timer)
                    case .health: HealthPage(monitor: state.monitor) { state.go(.controls) }
                    case .more: MorePage(state: state)
                    case .gizmo: GizmoPage(state: state)
                    case .weather: WeatherPage { state.settings(.notch) }
                    case .mixer: MixerPage(mixer: state.mixer) { state.page = .controls }
                    case .discord: DiscordPage(call: .shared) { state.page = .controls }
                    case .music: MusicPage(state: state, music: music, c: state.controls)
                    case .tray, .copies, .shelf, .note: TrayPart(state: state) { tray.transition(Paging()) }.animation(Move.page, value: page)
                    case .timer: TimerPage(state: state, timer: timer, lapse: state.lapse, reminders: state.reminders)
                    case .search: SearchPage(search: state.search) { state.open($0) }
                    case .calendar: CalendarPage(state: state)
                    case .mirror: MirrorPage(mirror: state.mirror) { state.page = .controls }
                    // These two measure their words to be sure that all of them can be seen, so they keep the normal letters.
                    case .claude: AgentsPage(state: state, agents: state.agents, ask: state.ask).fontDesign(nil).fontWidth(nil)
                    case .ask: AskPage(state: state, ask: state.ask).fontDesign(nil).fontWidth(nil)
                    case .update: UpdatePage(u: updates, later: state.later)
                    case .news: NewsPage(lessons: state.news, show: { state.walk(state.news) }, later: state.later)
                    case .listen: SpokenPage()
                    }
                }
                .coordinateSpace(.named("page")).transition(Paging())
                .padding(.horizontal, NotchState.inset).padding(.top, 16).padding(.bottom, 20)
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top).animation(Move.paging, value: page)
            }
            .environment(\.aims, state.guide?.aims ?? [])
            .overlayPreferenceValue(AimSpots.self) { l in
                if state.guide != nil { GeometryReader { g in AimRing(at: l.map { g[$0] }.first { $0.height > 4 }) } }
            }
            if let g = state.guide { GuideBar(state: state, guide: g).transition(.opacity.combined(with: .move(edge: .bottom))) }
        }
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
    var value: Double, tint: Color?, height: CGFloat = 6, live = true, hold: ((Bool) -> Void)?, change: (Double) -> Void
    @Environment(\.style) private var style
    init(value: Double, tint: Color? = nil, height: CGFloat = 6, live: Bool = true, wave: Bool? = nil, hold: ((Bool) -> Void)? = nil, change: @escaping (Double) -> Void) { (self.value, self.tint, self.height, self.live, self.wave, self.hold, self.change) = (value, tint, height, live, wave, hold, change) }
    /// For a song: whether it plays. It gets a wave instead of a straight line then.
    var wave: Bool?
    @State private var held: Double?
    var body: some View {
        GeometryReader { g in
            let v = max(0, min(1, held ?? value))
            Group {
                if let wave { Wave(part: v, tint: tint ?? style.tint, rolls: wave && held == nil) } else {
                    ZStack(alignment: .leading) {
                        Capsule().fill(.white.opacity(0.18))
                        Capsule().fill(tint ?? style.tint).frame(width: max(held == nil ? 0 : height, g.size.width * v))
                    }.frame(height: held == nil ? height : height + 3)
                }
            }
            .frame(maxHeight: .infinity).contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0)
                .onChanged { e in let n = max(0, min(1, e.location.x / g.size.width)); if held == nil { hold?(true) }; held = n; if live { change(n) } }
                .onEnded { e in let n = max(0, min(1, e.location.x / g.size.width)); change(n); held = nil; hold?(false) })
            .animation(.small, value: held == nil).animation(live && held == nil ? .small : nil, value: value)
        }.frame(height: 14)
    }
}

/// The line above a page that was opened from the controls. One that grows out of its tile has the symbol of that.
struct Heading: View {
    var title: String, symbol: String?, back: () -> Void
    init(title: String, symbol: String? = nil, back: @escaping () -> Void) { (self.title, self.symbol, self.back) = (title, symbol, back) }
    var body: some View {
        HStack {
            HStack(spacing: 7) {
                if let symbol { Image(systemName: symbol).font(.system(size: 13, weight: .medium)).frame(width: 18) }
                Text(title).font(Letters.face(13, .semibold))
            }.modifier(FromTile(wide: Letters.wide(title, 13, .semibold) + (symbol == nil ? 0 : 25)))
            Spacer()
            Button(action: back) { Text("Done").font(Letters.face(12, .semibold)).foregroundStyle(Color.dim).padding(.horizontal, 6).frame(height: 22) }.buttonStyle(Press())
        }.frame(height: 22)
    }
}

struct MixerPage: View {
    @ObservedObject var mixer: Mixer
    var back: () -> Void
    /// The app whose slider is being dragged.
    @State private var held: String?
    var body: some View {
        VStack(spacing: 8) {
            Heading(title: "App volume", symbol: "slider.vertical.3", back: back)
            VStack(spacing: 8) { list }.modifier(AfterTile())
        }.modifier(Grown()).animation(.open, value: mixer.refused).animation(.open, value: mixer.apps.isEmpty)
    }
    @ViewBuilder private var list: some View {
        if mixer.refused {
            Empty(symbol: "speaker.slash", title: "macOS doesn't allow it yet", detail: "Switch on FaceNotch under Screen & System Audio Recording.").transition(.blurReplace)
            Button { Permission.openSettings() } label: { Text("Open the settings").font(Letters.face(12, .semibold)).padding(.horizontal, 16).frame(height: 32).background(Capsule().fill(Fill.blue)) }.buttonStyle(Press())
        } else if mixer.apps.isEmpty {
            Empty(symbol: "speaker.wave.2", title: "Nothing is playing", detail: "Apps show up here as soon as they make a sound.").transition(.blurReplace)
        } else {
            ScrollView { VStack(spacing: 5) { ForEach(mixer.apps) { row($0).transition(.opacity) } }.animation(.open, value: mixer.apps.map(\.id)) }.scrollIndicators(.never).transition(.blurReplace)
            if Permission.sound == .unknown { Text("macOS asks once to record sound. That's how one app can be turned down. Nothing is kept.").font(Letters.face(11)).foregroundStyle(Color.dim).lineLimit(1).minimumScaleFactor(0.85) }
        }
    }
    private func row(_ a: AppVolume) -> some View {
        HStack(spacing: 11) {
            Button { mixer.mute(a.id) } label: {
                Image(nsImage: NSWorkspace.shared.icon(forFile: a.path)).resizable().frame(width: 28, height: 28).opacity(a.muted ? 0.35 : 1)
                    .overlay(alignment: .bottomTrailing) { if a.muted { Image(systemName: "speaker.slash.fill").font(.system(size: 8, weight: .bold)).foregroundStyle(.black).frame(width: 15, height: 15).background(Circle().fill(.white)).transition(.scale.combined(with: .opacity)) } }
            }.buttonStyle(Press()).help(a.muted ? "Unmute" : "Mute")
            Text(a.name).font(Letters.face(12.5, .semibold)).lineLimit(1).frame(width: 112, alignment: .leading).opacity(a.playing ? 1 : 0.6)
            Slide(value: a.muted ? 0 : a.level, hold: { held = $0 ? a.id : nil }) { mixer.set(a.id, level: $0) }
            Text("\(Int(((a.muted ? 0 : a.level) * 100).rounded()))").font(Letters.face(12.5, .semibold)).monospacedDigit().rolls(Int(((a.muted ? 0 : a.level) * 100).rounded()), live: held == a.id).frame(width: 28, alignment: .trailing)
        }.frame(height: 36).animation(.small, value: a.muted).animation(.small, value: a.playing)
    }
}

/// The files, and while some hang over the notch what can be done with them.
private struct ShelfPart: View {
    @ObservedObject var state: NotchState
    var body: some View {
        ZStack { if state.dropping, state.choices.count > 1 { DropZones(choices: state.choices, over: state.over).transition(.blurReplace) } else { ShelfPage(shelf: state.shelf, dropping: state.dropping) } }
    }
}

/// The parts of the tray above what's in the open one.
struct TrayPart<C: View>: View {
    @ObservedObject var state: NotchState
    @ViewBuilder var content: C
    var body: some View {
        VStack(spacing: 10) {
            if state.trayParts.count > 1 {
                Parts(names: state.trayParts.map { $0 == .copies && state.merged ? "Notes & clips" : $0.name }, at: state.trayParts.firstIndex(of: state.page) ?? 0) { state.page = state.trayParts[$0] }.aim("parts")
            }
            // A download that's on its way.
            if let d = state.watch.loading {
                Tile { TwoLines(symbol: "arrow.down.circle", title: "Download", detail: d < 0 ? "Coming in" : "\(Int(d * 100))%") }.frame(height: 44).transition(.opacity)
            }
            content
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
    private static let small = NSCache<NSUUID, NSImage>()
    /// A copied screenshot is large. Read whole with every redraw, the page would stutter, so a small one is made once.
    private static func picture(_ c: Copy, _ d: Data) -> NSImage? {
        if let i = small.object(forKey: c.id as NSUUID) { return i }
        let how: [CFString: Any] = [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceCreateThumbnailWithTransform: true, kCGImageSourceThumbnailMaxPixelSize: 480]
        guard let s = CGImageSourceCreateWithData(d as CFData, nil), let t = CGImageSourceCreateThumbnailAtIndex(s, 0, how as CFDictionary) else { return NSImage(data: d) }
        let i = NSImage(cgImage: t, size: .zero)
        small.countLimit = Copies.most
        small.setObject(i, forKey: c.id as NSUUID)
        return i
    }
    var body: some View {
        if copies.list.isEmpty {
            Empty(symbol: "doc.on.clipboard", title: Prefs.copies ? "Nothing copied yet" : "Remembering copies is off", detail: Prefs.copies ? "What you copy shows up here. Click it to copy it again." : "You can switch it on in the settings.").overlay(alignment: .bottom) { UndoWord(.copies, alone: true).padding(.bottom, 10) }.transition(.blurReplace)
        } else {
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 12) {
                    Text(Prefs.pasteOnClick && Typist.allowed ? "Click to paste" : "Click to copy again").font(Letters.face(11.5)).foregroundStyle(Color.dim)
                    Spacer()
                    UndoWord(.copies)
                    Button("Clear") { withAnimation(.gap) { copies.clear() } }.buttonStyle(Press()).font(Letters.face(11.5, .semibold)).foregroundStyle(Color.dim)
                }
                ScrollView(.horizontal) {
                    HStack(spacing: 9) { ForEach(copies.list) { c in card(c).modifier(Swipes(axis: .vertical, length: 128, corner: 18, symbol: "xmark") { take(c) }).contextMenu { menu(c) }.transition(.row) } }.gaps(copies.list.map(\.id))
                }.scrollIndicators(.never)
            }.transition(.blurReplace)
        }
    }
    private func take(_ c: Copy) { withAnimation(.gap) { copies.remove(c) } }
    @ViewBuilder private func menu(_ c: Copy) -> some View {
        Button("Copy again") { state.use(c) }
        Button(copies.pinned.contains(c.id) ? "Don\u{2019}t keep in front" : "Keep in front") { withAnimation(.open) { copies.pin(c) } }
        Divider()
        Button("Remove") { take(c) }
    }
    private func card(_ c: Copy) -> some View {
        let done = copies.justCopied == c.id
        return Button { state.use(c) } label: {
            VStack(alignment: .leading, spacing: 6) {
                if case .image(let d) = c.kind, let i = Self.picture(c, d) {
                    Image(nsImage: i).resizable().aspectRatio(contentMode: .fill).frame(width: 112, height: 84).clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
                } else if case .files(let f) = c.kind, f.count > 1 {
                    FileStack(files: f, spread: over == c.id, size: 40).frame(maxWidth: .infinity, maxHeight: .infinity)
                    Text(c.words).font(Letters.face(11.5, .medium)).lineLimit(1)
                } else {
                    Text(c.words).font(Letters.face(11.5, .medium)).lineLimit(5).multilineTextAlignment(.leading).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                }
                HStack {
                    Image(systemName: done ? "checkmark" : c.symbol).font(.system(size: 10, weight: .semibold))
                    if done { Text("Copied").font(Letters.face(11, .semibold)) }
                    Spacer()
                }.opacity(done ? 1 : 0.5)
            }
            .padding(12).frame(width: 136, height: 128)
            .foregroundStyle(.white).modifier(Plate(on: done))
        }
        .buttonStyle(Press())
        .overlay(alignment: .bottomTrailing) {
            if over == c.id || copies.pinned.contains(c.id) {
                Button { withAnimation(.open) { copies.pin(c) } } label: { Image(systemName: copies.pinned.contains(c.id) ? "pin.fill" : "pin").font(.system(size: 9.5, weight: .bold)).frame(width: 22, height: 22) }.buttonStyle(Press()).padding(.vertical, 6).padding(.trailing, over == c.id ? 28 : 6).foregroundStyle(done ? .black : .white).help("Keep it in front")
            }
        }
        .overlay(alignment: .bottomTrailing) {
            if over == c.id { Button { take(c) } label: { Image(systemName: "xmark").font(.system(size: 9, weight: .bold)).frame(width: 22, height: 22) }.buttonStyle(Press()).padding(6) }
        }
        .animation(.small, value: done)
        .onHover { on in withAnimation(.easeOut(duration: 0.14)) { over = on ? c.id : over == c.id ? nil : over } }
    }
}

struct ShelfPage: View {
    @ObservedObject var shelf: Shelf
    var dropping: Bool
    @ObservedObject var sender = Sender.shared
    @ObservedObject var sorter = Sorter.shared
    @State private var over: URL?
    @State private var fan = false
    private static func size(_ u: URL) -> String {
        guard let v = try? u.resourceValues(forKeys: [.isDirectoryKey, .fileSizeKey]) else { return "Gone" }
        if v.isDirectory == true { let n = (try? FileManager.default.contentsOfDirectory(atPath: u.path).count) ?? 0; return n == 1 ? "1 file" : "\(n) files" }
        return ByteCountFormatter.string(fromByteCount: Int64(v.fileSize ?? 0), countStyle: .file)
    }
    var body: some View {
        Group {
            if sender.on { SenderView().transition(.blurReplace) }
            else if shelf.files.isEmpty { Empty(symbol: "tray.and.arrow.down", title: dropping ? "Let go to keep it here" : "Drop files here", detail: "Drag them out again wherever you need them.").overlay(alignment: .bottom) { UndoWord(.shelf, alone: true).padding(.bottom, 14) }.transition(.blurReplace) }
            else {
                VStack(spacing: 10) {
                    ScrollView(.horizontal) { HStack(spacing: 10) { if shelf.files.count > 1 { all.transition(.row) }; ForEach(shelf.files, id: \.self) { u in file(u).transition(.row) } }.gaps(shelf.files) }.scrollIndicators(.never).frame(height: 104).clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
                    if let t = sender.trouble { Text(t).font(Letters.face(11.5)).foregroundStyle(Color.dim).frame(height: 44).transition(.opacity) }
                    else {
                        HStack(spacing: 10) {
                            small("Phone", "iphone") { sender.start(shelf.files) }.help("Send them to a phone in the same Wi-Fi")
                            small("AirDrop", "dot.radiowaves.left.and.right") { shelf.share() }
                            clear
                        }.transition(.opacity)
                    }
                }.transition(.blurReplace)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background { if shelf.files.isEmpty || dropping || sender.on { RoundedRectangle(cornerRadius: 22, style: .continuous).fill(.white.opacity(dropping ? 0.14 : 0.06)) } }
        .overlay { if shelf.files.isEmpty || dropping || sender.on { RoundedRectangle(cornerRadius: 22, style: .continuous).strokeBorder(.white.opacity(dropping ? 0.7 : 0.18), style: StrokeStyle(lineWidth: 1.2, dash: shelf.files.isEmpty ? [6, 5] : [])) } }
        .animation(.open, value: shelf.files.isEmpty).animation(.small, value: dropping)
    }
    /// Clears the tray, and for a moment brings back what went.
    private var clear: some View { TrayClear { back in small(back ? "Undo" : "Clear", back ? "arrow.uturn.backward" : "xmark") { if back { Undo.shared.back(.shelf) } else { withAnimation(.gap) { shelf.clear() } } } } }
    /// All of them as one thing to drag.
    private var all: some View {
        VStack(spacing: 0) {
            FileStack(files: shelf.files, spread: fan, size: 40).padding(.bottom, 9)
            Text("\(shelf.files.count) files").font(Letters.face(12, .semibold))
            Text("Drag them all").font(Letters.face(11)).foregroundStyle(Color.dim)
        }.lineLimit(1).frame(width: 99.5, height: 104).modifier(Plate()).overlay { if !Alive.flat { AllGrip(files: shelf.files) } }.onHover { fan = $0 }.accessibilityLabel("All files")
    }
    private func take(_ u: URL) { withAnimation(.gap) { shelf.remove(u) } }
    private func small(_ t: String, _ s: String, go: @escaping () -> Void) -> some View {
        Button(action: go) { HStack(spacing: 7) { Image(systemName: s).font(.system(size: 13, weight: .medium)); Text(t).font(Letters.face(13, .semibold)) }.frame(maxWidth: .infinity).frame(height: 44).modifier(Plate()) }.buttonStyle(Press())
    }
    private func file(_ u: URL) -> some View {
        VStack(spacing: 0) {
            Image(nsImage: NSWorkspace.shared.icon(forFile: u.path)).resizable().frame(width: 44, height: 44).padding(.bottom, 7)
            Text(u.lastPathComponent).font(Letters.face(12, .semibold)).truncationMode(.middle)
            Text(Self.size(u)).font(Letters.face(11)).foregroundStyle(Color.dim)
        }.lineLimit(1).padding(.horizontal, 8).frame(width: 99.5, height: 104).modifier(Plate())
        .overlay(alignment: .topTrailing) { if over == u { Button { take(u) } label: { Image(systemName: "xmark.circle.fill").font(.system(size: 14)) }.buttonStyle(Press()).padding(6) } }
        .onHover { on in withAnimation(.easeOut(duration: 0.14)) { over = on ? u : over == u ? nil : over } }
        .onTapGesture(count: 2) { NSWorkspace.shared.open(u) }
        .opacity(sorter.lifted == u ? 0.25 : 1)
        .onDrag { Sorter.shared.begin([u]); return NSItemProvider(contentsOf: u) ?? NSItemProvider() }
        .modifier(Swipes(axis: .vertical, length: 104, corner: 18, symbol: "xmark", drags: false) { take(u) })
        .modifier(Placed(file: u))
        .contextMenu {
            Button("Open") { NSWorkspace.shared.open(u) }
            Button("Show in Finder") { NSWorkspace.shared.activateFileViewerSelecting([u]) }
            Divider()
            Button("Remove from the tray") { take(u) }
        }
    }
}

/// Draws the button that clears the tray anew when there's something to take back.
private struct TrayClear<C: View>: View {
    @ViewBuilder var button: (Bool) -> C
    @ObservedObject private var undo = Undo.shared
    init(@ViewBuilder button: @escaping (Bool) -> C) { self.button = button }
    var body: some View { button(undo.can(.shelf)) }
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
