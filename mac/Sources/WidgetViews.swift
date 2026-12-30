import AppKit
import SwiftUI

private struct PaleKey: EnvironmentKey { static let defaultValue = Color.white.opacity(0.62) }
extension EnvironmentValues {
    /// The second line of a widget. On glass it's lighter, because there's a picture behind.
    var pale: Color { get { self[PaleKey.self] } set { self[PaleKey.self] = newValue } }
}
/// The colors of the widgets. A widget with an accent of its own has that in place of all of them.
struct Hues {
    var own: Color?, font: Int?
    var green: Color { own ?? Surface.rgb(0x46E07A) }
    var orange: Color { own ?? Surface.rgb(0xFF9F43) }
    var blue: Color { own ?? Surface.rgb(0x5AA8FF) }
    var violet: Color { own ?? Surface.rgb(0xA78BFF) }
    var amber: Color { own ?? Surface.rgb(0xFFD27A) }
    var pink: Color { own ?? Surface.rgb(0xFF9DC0) }
    var rose: LinearGradient { LinearGradient(colors: own.map { [$0, $0] } ?? [Surface.rgb(0xFF7EB0), Surface.rgb(0xE8457F)], startPoint: .topLeading, endPoint: .bottomTrailing) }
}
private struct HuesKey: EnvironmentKey { static let defaultValue = Hues() }
extension EnvironmentValues { var hues: Hues { get { self[HuesKey.self] } set { self[HuesKey.self] = newValue } } }
/// The letters of the widget, or else the ones of the notch.
private struct Lettered: ViewModifier {
    var size: CGFloat, weight: Font.Weight
    @Environment(\.style) private var style
    func body(content: Content) -> some View { content.font(Letters.face(size, weight, style.font)) }
}
private extension View {
    func lettered(_ size: CGFloat, _ weight: Font.Weight = .regular) -> some View { modifier(Lettered(size: size, weight: weight)) }
}

/// A widget in its window: its ground, what a click does, and the menu.
struct WidgetFace: View {
    @ObservedObject var spot: WidgetSpot
    @ObservedObject var keeper: WidgetKeeper
    let feed: WidgetFeed
    @ObservedObject private var modes = Modes.shared
    var pull: () -> Void
    @State private var over = false
    @State private var sizing = false
    init(spot: WidgetSpot, keeper: WidgetKeeper, feed: WidgetFeed, pull: @escaping () -> Void) { self.spot = spot; self.keeper = keeper; self.feed = feed; self.pull = pull }

    private var leads: Bool { spot.widget.kind.page != nil && keeper.open != nil && !([.music, .record].contains(spot.widget.kind) && feed.music.track != nil) }
    var body: some View {
        WidgetPlate(widget: spot.widget, surface: keeper.ground(spot.widget), feed: feed, live: spot.seen, pick: { keeper.pick(spot.widget.id) })
            .environment(\.style, modes.style).environment(\.colorScheme, .dark).id(modes.style.font)
            // A page that takes the keyboard would take it from the selection, so it opens with a second click.
            .onTapGesture { if leads, let p = spot.widget.kind.page, keeper.locked || spot.again || ![.note, .timer].contains(p) { keeper.open?(p, spot.widget.kind == .reminders ? 2 : spot.widget.kind == .timer ? 0 : nil) } }
            .gesture(DragGesture(minimumDistance: 4, coordinateSpace: .global).onChanged { _ in pull() }, including: keeper.locked ? .subviews : .all)
            .overlay(alignment: .bottomTrailing) { if (over || sizing) && !keeper.locked { grip } }
            .overlay { if spot.selected { RoundedRectangle(cornerRadius: WidgetPlate.corner, style: .continuous).strokeBorder(.white.opacity(0.75), lineWidth: 1.5).allowsHitTesting(false) } }
            .onHover { over = $0 }
            .contextMenu { menu }
            .accessibilityElement(children: .contain).accessibilityLabel(spot.widget.kind.name)
            .accessibilityAction(named: "Remove") { keeper.erase(spot.widget.id) }
    }
    /// Pulling this corner gives it any size.
    private var grip: some View {
        Image(systemName: "arrow.up.left.and.arrow.down.right").font(.system(size: 9, weight: .bold)).foregroundStyle(.white).frame(width: 20, height: 20)
            .background(Circle().fill(.black.opacity(0.55))).padding(7).contentShape(Rectangle())
            .highPriorityGesture(DragGesture(minimumDistance: 1, coordinateSpace: .global)
                .onChanged { _ in sizing = true; keeper.stretch(spot.widget.id) }
                .onEnded { _ in sizing = false; keeper.stretched() })
            .help("Drag to resize").accessibilityLabel("Resize")
    }
    @ViewBuilder private var menu: some View {
        let w = spot.widget
        if w.kind == .photo { Button("Choose a picture") { keeper.pick(w.id) }; Divider() }
        if w.kind.sizes.count > 1 {
            Picker("Size", selection: Binding<WidgetSize>(get: { spot.widget.size }, set: { n in keeper.change(w.id) { $0.size = n; $0.wide = nil; $0.tall = nil } })) { ForEach(w.kind.sizes) { Text($0.name).tag($0) } }.pickerStyle(.menu)
        }
        if w.kind == .clock {
            Picker("Face", selection: Binding<ClockFace>(get: { spot.widget.clockFace }, set: { n in keeper.change(w.id) { $0.face = n == .date ? nil : n.rawValue } })) { ForEach(ClockFace.allCases, id: \.self) { Text($0.name).tag($0) } }.pickerStyle(.menu)
        }
        if w.wide != nil || w.tall != nil { Button("Usual size") { keeper.change(w.id) { $0.wide = nil; $0.tall = nil } } }
        Picker("Surface", selection: Binding<Surface?>(get: { spot.widget.surface }, set: { n in keeper.change(w.id) { $0.surface = n } })) {
            Text("Same as the others").tag(Surface?.none)
            ForEach(Surface.offered) { Text($0.name).tag(Surface?.some($0)) }
        }.pickerStyle(.menu)
        Divider()
        Button(keeper.locked ? "Unlock widgets" : "Lock widgets") { keeper.lock(!keeper.locked) }
        Button("Change it in the settings") { keeper.chosen = w.id; SettingsWindow.shared.open(.widgets) }
        // Locked ones can't be removed from here, one by one or all at once.
        if !keeper.locked {
            Button("Remove widget") { keeper.erase(w.id) }
            ResetDesktopMenu()
        }
    }
}

/// A widget on its ground, as large as the room it gets.
struct WidgetPlate: View {
    var widget: DeskWidget, surface: Surface, feed: WidgetFeed
    /// Whether anyone can see it. Otherwise nothing in it counts seconds.
    var live = true
    var pick: () -> Void = {}
    static let corner: CGFloat = 28
    @Environment(\.style) var style
    /// The notch's style with what this widget has of its own.
    private var mine: Style {
        var s = style
        if let n = widget.font { s.font = n }
        if let c = widget.accent { (s.accent, s.exact, s.clockColour) = (Style.colours.count, c, true) }
        return s
    }
    private var strong: Bool { NSWorkspace.shared.accessibilityDisplayShouldIncreaseContrast }

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Self.corner, style: .continuous)
        let ink = widget.ink.map(Surface.rgb) ?? .white
        return fitted.foregroundStyle(ink).environment(\.pale, ink.opacity(strong ? 0.85 : surface.drawn.isGlass || surface == .gradient || surface == .music || surface == .paper ? 0.77 : 0.62))
            .frame(maxWidth: .infinity, maxHeight: .infinity).clipShape(shape).contentShape(shape)
            .modifier(WidgetGround(surface: surface, music: feed.music, bare: widget.kind.bare, colour: widget.back)).modifier(FontFace())
            .environment(\.style, mine).environment(\.hues, Hues(own: widget.accent.map(Surface.rgb), font: widget.font))
    }
    /// At a size of one's own the layout of its size is made larger or smaller, and gets the room that's left over.
    @ViewBuilder private var fitted: some View {
        if widget.wide == nil && widget.tall == nil { filled }
        else {
            GeometryReader { g in
                let b = widget.size.points, k = max(0.01, min(g.size.width / b.width, g.size.height / b.height))
                filled.frame(width: g.size.width / k, height: g.size.height / k).scaleEffect(k).frame(width: g.size.width, height: g.size.height)
            }
        }
    }
    @ViewBuilder private var filled: some View {
        if widget.kind == .photo { PhotoWidget(photo: widget.photo, pick: pick) }
        else { inner.padding(.horizontal, sides).padding(.vertical, 18).id(widget.size).transition(.opacity) }
    }
    /// The grid of a month needs a little more room than the rest.
    private var sides: CGFloat { widget.kind == .calendar && widget.size == .small ? 13 : widget.size == .small ? 18 : 20 }
    @ViewBuilder private var inner: some View {
        let z = widget.size
        switch widget.kind {
        case .clock: ClockWidget(size: z, face: widget.clockFace, zones: widget.zones ?? ClockFace.towns, minute: feed.minute)
        case .weather: WeatherWidget(size: z)
        case .calendar: if z == .small { MonthWidget(minute: feed.minute) } else { EventsWidget(size: z, minute: feed.minute) }
        case .batteries: BatteryWidget(size: z, battery: feed.battery, monitor: feed.monitor)
        case .music: MusicWidget(size: z, music: feed.music)
        case .mac: MacWidget(size: z, source: feed.health)
        case .photo: EmptyView()
        case .note: NoteWidget(size: z, note: feed.note)
        case .reminders: TodoWidget(size: z, reminders: feed.reminders, minute: feed.minute)
        case .timer: TimerWidget(size: z, timer: feed.timer, live: live)
        case .date: DateWidget(size: z, minute: feed.minute)
        case .week: WeekWidget(size: z, minute: feed.minute)
        case .sun: SunWidget(size: z, minute: feed.minute)
        case .world: WorldWidget(size: z, zones: widget.zones ?? Towns.first, minute: feed.minute)
        case .record: RecordWidget(size: z, music: feed.music, live: live)
        case .lyrics: LyricsWidget(size: z, music: feed.music, live: live)
        case .days: DaysWidget(size: z, title: widget.title, day: widget.day, minute: feed.minute)
        case .graphs: GraphsWidget(size: z, source: feed.health)
        case .daygone: DayGoneWidget(size: z, minute: feed.minute)
        case .next: NextWidget(size: z, minute: feed.minute)
        case .rings: RingsWidget(size: z, source: feed.health)
        case .network: NetworkWidget(size: z, source: feed.health)
        case .disk: DiskWidget(size: z, source: feed.health)
        case .stocks: StocksWidget(size: z, picks: widget.stocks ?? [], month: widget.month == true)
        case .usage: UsageWidget(size: z, minute: feed.minute)
        }
    }
}

/// The letters that were chosen for the notch.
private struct FontFace: ViewModifier {
    @Environment(\.style) private var style
    func body(content: Content) -> some View { content.letters(style.font) }
}
/// Only the ground with the colors of the music has to listen to it. The shadow is the window's own, so it takes no clicks.
private struct WidgetGround: ViewModifier {
    var surface: Surface, music: Music, bare = false, colour: Int?
    @ViewBuilder func body(content: Content) -> some View {
        if bare { content } else if let colour { content.background(RoundedRectangle(cornerRadius: WidgetPlate.corner, style: .continuous).fill(Surface.rgb(colour))) } else if surface == .music { content.modifier(Song(music: music)) } else { content.ground(surface, corner: WidgetPlate.corner, shadow: false) }
    }
    private struct Song: ViewModifier {
        @ObservedObject var music: Music
        func body(content: Content) -> some View { content.ground(.music, corner: WidgetPlate.corner, song: music.cover == nil ? nil : music.tints, shadow: false).animation(.easeOut(duration: 0.4), value: music.tint) }
    }
}

/// The large number of a widget. The clock, the weather and the date all have the letters that were chosen for the clock.
private struct BigNumber: ViewModifier {
    var size: CGFloat = 46
    @Environment(\.style) private var style
    func body(content: Content) -> some View { content.font(Letters.face(size, style.clockWeight, style.font)).letters(style.font).monospacedDigit().tracking(-0.03 * size) }
}
/// The first line of a widget.
private struct Caption: View {
    var text: String, tint = Color.white
    var body: some View { Text(text).lettered(13, .semibold).foregroundStyle(tint).lineLimit(1).frame(height: 17) }
}
/// What stands there while there's nothing to show.
private struct Nothing: View {
    var symbol: String, title: String, detail: String
    @Environment(\.pale) private var pale
    var body: some View {
        VStack(spacing: 3) {
            Image(systemName: symbol).font(.system(size: 21, weight: .regular)).foregroundStyle(pale).frame(height: 28).padding(.bottom, 2)
            Text(title).lettered(13, .semibold).multilineTextAlignment(.center)
            Text(detail).lettered(11.5).foregroundStyle(pale).multilineTextAlignment(.center)
        }.lineLimit(2).minimumScaleFactor(0.85).frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

// MARK: Clock

private struct ClockWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize, face: ClockFace, zones: [String]
    @ObservedObject var minute: WidgetMinute
    @Environment(\.style) private var style
    @Environment(\.pale) private var pale
    var body: some View {
        switch face {
        case .date: dated
        case .large: large
        case .analog: analog
        case .cities: cities
        }
    }
    private var dated: some View {
        let now = minute.now, t = Words.time(now, style)
        return VStack(alignment: .leading, spacing: 0) {
            Caption(text: Words.weekday(now), tint: hue.pink)
            Spacer(minLength: 0)
            Text(t).modifier(BigNumber(size: size == .small ? 46 : 78))
                .foregroundStyle(style.clockTint).lineLimit(1).minimumScaleFactor(0.5).rolls(t).frame(height: size == .small ? 54 : 84)
            Text(Words.day(now)).lettered(size == .small ? 11.5 : 13).foregroundStyle(pale).lineLimit(1).frame(height: 17)
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }
    /// Only the time, as large as it fits. In the small one the hours stand over the minutes.
    @ViewBuilder private var large: some View {
        if size == .small {
            let p = DeskWords.parts(minute.now, style.hours)
            VStack(spacing: -8) {
                Text(p.0).modifier(BigNumber(size: 70)).foregroundStyle(style.clockTint).rolls(p.0)
                Text(p.1).modifier(BigNumber(size: 70)).foregroundStyle(pale).rolls(p.1)
            }.lineLimit(1).frame(maxWidth: .infinity, maxHeight: .infinity).accessibilityElement(children: .ignore).accessibilityLabel(Words.time(minute.now, style))
        } else {
            let t = Words.time(minute.now, style)
            Text(t).modifier(BigNumber(size: 108)).foregroundStyle(style.clockTint).lineLimit(1).minimumScaleFactor(0.5).rolls(t).frame(maxWidth: .infinity, maxHeight: .infinity)
        }
    }
    @ViewBuilder private var analog: some View {
        let dial = Dial(date: minute.now, tint: style.clockTint).accessibilityLabel(Words.time(minute.now, style))
        if size == .small { dial.frame(width: 132, height: 132).frame(maxWidth: .infinity, maxHeight: .infinity) }
        else {
            HStack(spacing: 22) {
                dial.frame(width: 124, height: 124)
                VStack(alignment: .leading, spacing: 2) {
                    Caption(text: Words.weekday(minute.now), tint: hue.pink)
                    Text(Words.day(minute.now)).lettered(13).foregroundStyle(pale).lineLimit(1)
                }
                Spacer(minLength: 0)
            }.frame(maxHeight: .infinity)
        }
    }
    @ViewBuilder private var cities: some View {
        let l = Array(zones.compactMap { TimeZone(identifier: $0) }.prefix(2))
        let rows = ForEach(l.indices, id: \.self) { i in
            let t = Towns.time(minute.now, style.hours, l[i])
            VStack(alignment: .leading, spacing: 0) {
                Text(Towns.name(l[i].identifier)).lettered(13, .semibold).foregroundStyle(pale).frame(height: 16)
                Text(t).modifier(BigNumber(size: size == .small ? 36 : 48)).foregroundStyle(style.clockTint).minimumScaleFactor(0.6).rolls(t).frame(height: size == .small ? 44 : 58)
                if size != .small { Text(Towns.off(l[i], minute.now)).lettered(11.5).foregroundStyle(pale).frame(height: 15) }
            }.lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
        }
        if size == .small { VStack(spacing: 8) { rows }.frame(maxHeight: .infinity) } else { HStack(spacing: 16) { rows }.frame(maxHeight: .infinity) }
    }
}

/// A clock with hands. There's no hand for the seconds, so it moves once a minute.
private struct Dial: View {
    var date: Date, tint: Color
    var body: some View {
        let c = Calendar.current.dateComponents([.hour, .minute], from: date), m = Double(c.minute ?? 0), h = Double((c.hour ?? 0) % 12) + m / 60
        GeometryReader { g in
            let r = min(g.size.width, g.size.height) / 2
            ZStack {
                Circle().fill(.white.opacity(0.08))
                ForEach(0..<12, id: \.self) { i in Capsule().fill(.white.opacity(i % 3 == 0 ? 0.85 : 0.35)).frame(width: 2, height: i % 3 == 0 ? r * 0.13 : r * 0.08).offset(y: -r * 0.83).rotationEffect(.degrees(Double(i) * 30)) }
                Capsule().fill(.white).frame(width: r * 0.09, height: r * 0.5).offset(y: -r * 0.21).rotationEffect(.degrees(h * 30))
                Capsule().fill(tint).frame(width: r * 0.06, height: r * 0.74).offset(y: -r * 0.33).rotationEffect(.degrees(m * 6))
                Circle().fill(.white).frame(width: r * 0.12, height: r * 0.12)
            }.frame(width: g.size.width, height: g.size.height)
        }.accessibilityElement(children: .ignore)
    }
}

// MARK: Weather

private struct WeatherWidget: View {
    var size: WidgetSize
    @ObservedObject private var weather = Weather.shared
    @Environment(\.pale) private var pale
    init(size: WidgetSize) { self.size = size }
    var body: some View {
        Group {
            if let f = weather.now, let s = weather.spot { if size == .small { small(f, s) } else { wide(f, s) } }
            else { Nothing(symbol: "cloud.sun", title: weather.spot == nil ? "Weather" : weather.trouble ?? "On its way", detail: weather.spot?.name ?? "Choose your town in the notch") }
        }.animation(.open, value: weather.now == nil)
    }
    private func town(_ s: Spot) -> String { s.name.components(separatedBy: ",").first ?? s.name }
    private func range(_ f: Forecast) -> String { f.days.first { Calendar.current.isDate($0.at, inSameDayAs: f.at) }.map { "H " + weather.degrees($0.high) + "  L " + weather.degrees($0.low) } ?? "" }
    private func large(_ f: Forecast) -> some View { Text(weather.degrees(f.degrees)).modifier(BigNumber()).lineLimit(1).rolls(f.degrees).frame(height: 50) }

    private func small(_ f: Forecast, _ s: Spot) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            Caption(text: town(s))
            large(f)
            Spacer(minLength: 0)
            PlainSky(sky: f.sky, size: 20).frame(height: 26)
            Text(f.sky.words).lettered(13, .semibold).lineLimit(1).frame(height: 17).padding(.top, 4)
            Text(range(f)).lettered(11.5).foregroundStyle(pale).lineLimit(1).frame(height: 15)
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }
    private func wide(_ f: Forecast, _ s: Spot) -> some View {
        let hours = Array(f.hours.filter { $0.at > f.at }.prefix(6))
        return VStack(spacing: 0) {
            HStack(alignment: .top, spacing: 8) {
                VStack(alignment: .leading, spacing: 0) { Caption(text: town(s)); large(f) }
                Spacer(minLength: 0)
                VStack(alignment: .trailing, spacing: 6) {
                    PlainSky(sky: f.sky, size: 22).frame(height: 28)
                    Text(range(f)).lettered(11.5).foregroundStyle(pale).lineLimit(1).frame(height: 15)
                }
            }
            Spacer(minLength: 0)
            HStack(spacing: 0) {
                ForEach(hours.indices, id: \.self) { i in
                    hour(hours[i], s)
                    if i < hours.count - 1 { Spacer(minLength: 0) }
                }
            }.frame(height: 54)
        }
    }
    private func hour(_ h: Forecast.Hour, _ s: Spot) -> some View {
        VStack(spacing: 2) {
            Text(Words.hour(h.at, s.time)).lettered(11).foregroundStyle(pale).frame(height: 15)
            PlainSky(sky: h.sky, size: 14).frame(height: 19)
            Text(weather.degrees(h.degrees)).lettered(13, .semibold).frame(height: 17)
        }.lineLimit(1).fixedSize()
    }
}

// MARK: Calendar

/// The days of a month in rows of seven. Nil is an empty place before the first.
enum MonthDays {
    static func of(_ d: Date, _ c: Calendar) -> (days: [Int?], today: Int) {
        guard let n = c.range(of: .day, in: .month, for: d)?.count, let first = c.date(from: c.dateComponents([.year, .month], from: d)) else { return ([], 0) }
        let before = (c.component(.weekday, from: first) - c.firstWeekday + 7) % 7
        return ([Int?](repeating: nil, count: before) + (1...max(1, n)).map { Optional($0) }, c.component(.day, from: d))
    }
    static func names(_ c: Calendar) -> [String] { let s = c.veryShortStandaloneWeekdaySymbols, f = min(max(0, c.firstWeekday - 1), s.count); return Array(s[f...] + s[..<f]) }
    private static let word: DateFormatter = { let f = DateFormatter(); f.setLocalizedDateFormatFromTemplate("LLLL"); return f }()
    static func month(_ d: Date) -> String { word.string(from: d) }
}
private struct MonthWidget: View {
    @Environment(\.hues) var hue
    @ObservedObject var minute: WidgetMinute
    @Environment(\.pale) private var pale
    var body: some View {
        let c = Calendar.current, m = MonthDays.of(minute.now, c), names = MonthDays.names(c), rows = max(1, (m.days.count + 6) / 7)
        // Some months touch six weeks.
        let tall = min(20.5, 120 / CGFloat(rows + 1))
        VStack(alignment: .leading, spacing: 0) {
            Text(MonthDays.month(minute.now)).lettered(13, .semibold).foregroundStyle(hue.pink).lineLimit(1).frame(height: 17).padding(.leading, 5)
            Spacer(minLength: 2)
            HStack(spacing: 0) { ForEach(names.indices, id: \.self) { i in Text(names[i]).lettered(11).foregroundStyle(pale).frame(maxWidth: .infinity).frame(height: tall) } }
            ForEach(0..<rows, id: \.self) { r in
                HStack(spacing: 0) { ForEach(0..<7, id: \.self) { i in day(r * 7 + i < m.days.count ? m.days[r * 7 + i] : nil, m.today, tall) } }
            }
        }.padding(.vertical, -4).accessibilityElement(children: .ignore).accessibilityLabel(Words.weekday(minute.now) + ", " + Words.day(minute.now))
    }
    private func day(_ n: Int?, _ today: Int, _ tall: CGFloat) -> some View {
        Text(n.map { "\($0)" } ?? "").lettered(11, n == today ? .semibold : .regular).monospacedDigit().lineLimit(1).fixedSize().frame(maxWidth: .infinity).frame(height: tall)
            .background { if n == today { Circle().fill(hue.rose).frame(width: tall, height: tall) } }
    }
}
private struct EventsWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var minute: WidgetMinute
    @ObservedObject private var agenda = Agenda.shared
    @Environment(\.style) private var style
    @Environment(\.pale) private var pale
    init(size: WidgetSize, minute: WidgetMinute) { self.size = size; self.minute = minute }
    private var bars: [Color] { [hue.blue, hue.pink, hue.green] }
    var body: some View {
        let now = minute.now, list = Array(agenda.list.filter { $0.end > now }.prefix(size == .wide ? 3 : 2))
        HStack(spacing: 18) {
            VStack(alignment: .leading, spacing: 0) {
                Text(Words.weekday(now)).lettered(13, .semibold).foregroundStyle(hue.pink).lineLimit(1).minimumScaleFactor(0.75).frame(height: 17)
                Text("\(Calendar.current.component(.day, from: now))").modifier(BigNumber()).rolls(Calendar.current.component(.day, from: now)).frame(height: 50)
                Spacer(minLength: 0)
            }.frame(width: 76, alignment: .leading)
            Group {
                if list.isEmpty { none } else {
                    VStack(alignment: .leading, spacing: 9) { ForEach(Array(list.enumerated()), id: \.element.id) { i, m in row(m, bars[i % 3], now) } }.frame(maxHeight: .infinity, alignment: .top)
                }
            }.frame(maxWidth: .infinity, alignment: .leading)
        }.frame(maxHeight: .infinity).animation(.open, value: list.map(\.id))
    }
    private var none: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(agenda.connected ? "Nothing coming up" : "No calendar yet").lettered(13, .semibold).frame(height: 17)
            Text(agenda.connected ? "The next seven days are free." : "Connect one in the notch.").lettered(11.5).foregroundStyle(pale).lineLimit(2)
        }.frame(maxHeight: .infinity, alignment: .center)
    }
    private func row(_ m: Meeting, _ c: Color, _ now: Date) -> some View {
        HStack(spacing: 10) {
            Capsule().fill(c).frame(width: 3.5, height: 30)
            VStack(alignment: .leading, spacing: 0) {
                Text(m.title).lettered(13, .semibold).frame(height: 17)
                Text(m.start <= now ? "Until " + Words.time(m.end, style) : m.when(now)).lettered(11.5).foregroundStyle(pale).frame(height: 15)
            }.lineLimit(1)
            Spacer(minLength: 0)
            if m.link != nil { Button { CalendarPage.meet(m) } label: { Image(systemName: "video.fill").font(.system(size: 11, weight: .semibold)).frame(width: 28, height: 28).background(Circle().fill(.white.opacity(0.14))) }.buttonStyle(Press()).help("Join").accessibilityLabel("Join") }
        }.frame(height: 34)
    }
}

// MARK: Batteries

/// One battery in the widget.
struct WidgetCell: Identifiable, Equatable {
    var id: String, name: String, symbol: String, percent: Int, charging = false
    static func all(_ p: Power?, _ g: [Gadget]) -> [WidgetCell] {
        (p.map { [WidgetCell(id: "mac", name: "This Mac", symbol: "laptopcomputer", percent: $0.percent, charging: $0.charging)] } ?? []) + g.compactMap { d in d.battery.map { WidgetCell(id: d.id, name: d.name, symbol: d.symbol, percent: max(0, min(100, $0))) } }
    }
    /// Low, unless it's being filled.
    var low: Bool { percent <= 20 && !charging }
}
private struct Ring: View {
    var part: Double, tint: Color, line: CGFloat = 5.5
    var body: some View {
        ZStack {
            Circle().inset(by: line / 2).stroke(.white.opacity(0.16), lineWidth: line)
            Circle().inset(by: line / 2).trim(from: 0, to: max(0.001, min(1, part))).stroke(tint, style: StrokeStyle(lineWidth: line, lineCap: .round)).rotationEffect(.degrees(-90)).animation(.open, value: part)
        }
    }
}
private struct BatteryWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var battery: Battery
    @ObservedObject var monitor: Monitor
    var body: some View {
        let l = Array(WidgetCell.all(battery.power, monitor.gadgets).prefix(4))
        Group {
            if l.isEmpty { Nothing(symbol: "battery.75percent", title: "No batteries", detail: "Bluetooth devices show up here") }
            else if size == .flat { row(l) } else if l.count == 1 { one(l[0]) } else { four(l) }
        }.frame(maxWidth: .infinity, maxHeight: .infinity).animation(.open, value: l.map(\.id))
    }
    private func tint(_ c: WidgetCell) -> Color { c.low ? hue.orange : hue.green }
    private func ring(_ c: WidgetCell, _ side: CGFloat) -> some View {
        ZStack {
            Ring(part: Double(c.percent) / 100, tint: tint(c), line: side * 0.1)
            Image(systemName: c.symbol).font(.system(size: side * 0.32, weight: .medium))
        }.frame(width: side, height: side).overlay(alignment: .top) { if c.charging { Image(systemName: "bolt.fill").font(.system(size: side * 0.2)).shadow(color: .black.opacity(0.6), radius: 2).offset(y: -side * 0.06) } }
            .help("\(c.name) \(c.percent)%").accessibilityElement(children: .ignore).accessibilityLabel("\(c.name), \(c.percent) percent")
    }
    private func one(_ c: WidgetCell) -> some View {
        VStack(spacing: 10) { ring(c, 98); Text("\(c.percent)%").lettered(18, .semibold).monospacedDigit().rolls(c.percent).frame(height: 23) }
    }
    private func four(_ l: [WidgetCell]) -> some View {
        VStack(spacing: 14) { ForEach(0..<2, id: \.self) { r in HStack(spacing: 12) { ForEach(0..<2, id: \.self) { i in place(l, r * 2 + i) } } } }
    }
    @ViewBuilder private func place(_ l: [WidgetCell], _ i: Int) -> some View {
        if i < l.count { ring(l[i], 56) } else { Circle().inset(by: 2.8).stroke(.white.opacity(0.1), lineWidth: 5.6).frame(width: 56, height: 56) }
    }
    private func row(_ l: [WidgetCell]) -> some View {
        HStack(spacing: 0) {
            ForEach(l) { c in VStack(spacing: 8) { ring(c, 60); Text("\(c.percent)%").lettered(13, .semibold).monospacedDigit().rolls(c.percent).frame(height: 17) }.frame(maxWidth: .infinity) }
        }
    }
}

// MARK: Music

private struct MusicWidget: View {
    var size: WidgetSize
    @ObservedObject var music: Music
    @Environment(\.pale) private var pale
    var body: some View {
        Group {
            if let t = music.track { if size == .small { small(t) } else { flat(t) } } else { Nothing(symbol: "music.note", title: "Nothing playing", detail: "Start a song in any app") }
        }.animation(.open, value: music.track == nil)
    }
    private func words(_ t: Track) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            Text(t.title).lettered(13, .semibold).frame(height: 17)
            Text(t.artist).lettered(11.5).foregroundStyle(pale).frame(height: 15)
        }.lineLimit(1).turns(t.title + t.artist).animation(.small, value: t.title + t.artist)
    }
    private func cover(_ t: Track, _ side: CGFloat, _ corner: CGFloat) -> some View {
        Button { music.openPlayer() } label: { Cover(image: music.cover, size: side, corner: corner).scaleEffect(t.playing ? 1 : 0.88).brightness(t.playing ? 0 : -0.15).animation(.small, value: t.playing) }.buttonStyle(Press()).help("Open the app it plays in")
    }
    private func buttons(_ t: Track) -> some View {
        HStack(spacing: 8) {
            Player.button("backward.end.fill", 16, 30) { music.previous() }.accessibilityLabel("Previous song")
            Player.button(t.playing ? "pause.fill" : "play.fill", 22, 32) { music.toggle() }.accessibilityLabel(t.playing ? "Pause" : "Play")
            Player.button("forward.end.fill", 16, 30) { music.next() }.accessibilityLabel("Next song")
        }.frame(height: 32)
    }
    private func small(_ t: Track) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            cover(t, 60, 14)
            Spacer(minLength: 0)
            words(t)
            buttons(t).frame(maxWidth: .infinity).padding(.top, 6).padding(.bottom, -4)
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }
    private func flat(_ t: Track) -> some View {
        HStack(spacing: 16) {
            cover(t, 92, 18)
            VStack(alignment: .leading, spacing: 0) { words(t); Spacer(minLength: 0); buttons(t).padding(.leading, -7) }.padding(.vertical, 4).frame(maxWidth: .infinity, alignment: .leading)
        }
    }
}

// MARK: This Mac

private struct MacWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var source: WidgetHealth
    @Environment(\.pale) private var pale
    private struct Meter: Identifiable { var id: String, short: String, value: Int?, tint: Color }
    private var all: [Meter] {
        let h = source.health
        return [Meter(id: "Processor", short: "Processor", value: h.cpu, tint: hue.blue), Meter(id: "Memory", short: "Memory", value: h.memory, tint: hue.violet), Meter(id: "Graphics", short: "Graphics", value: h.gpu, tint: hue.green), Meter(id: "Drive", short: "Drive", value: h.disk, tint: hue.amber)]
    }
    private func says(_ v: Int?) -> String { v.map { "\($0)%" } ?? "\u{2013}" }
    var body: some View {
        if size == .small { VStack(spacing: 11) { ForEach(all) { bar($0) } }.frame(maxHeight: .infinity) }
        else { HStack(spacing: 0) { ForEach(all) { ring($0) } }.frame(maxHeight: .infinity) }
    }
    private func bar(_ m: Meter) -> some View {
        VStack(spacing: 4) {
            HStack(spacing: 4) {
                Text(m.short).lettered(11.5).foregroundStyle(pale)
                Spacer(minLength: 0)
                Text(says(m.value)).lettered(11.5, .semibold).monospacedDigit().rolls(m.value)
            }.lineLimit(1).frame(height: 15)
            GeometryReader { g in
                ZStack(alignment: .leading) { Capsule().fill(.white.opacity(0.16)); Capsule().fill((m.value ?? 0) >= 90 ? hue.orange : m.tint).frame(width: wide(m.value, g.size.width)) }.animation(.open, value: m.value)
            }.frame(height: 6)
        }.accessibilityElement(children: .combine)
    }
    private func wide(_ v: Int?, _ all: CGFloat) -> CGFloat { guard let v, v > 0 else { return 0 }; return max(6, all * CGFloat(min(100, v)) / 100) }
    private func ring(_ m: Meter) -> some View {
        VStack(spacing: 8) {
            ZStack {
                Ring(part: Double(m.value ?? 0) / 100, tint: (m.value ?? 0) >= 90 ? hue.orange : m.tint, line: 6)
                Text(m.value.map { "\($0)" } ?? "\u{2013}").lettered(18, .semibold).monospacedDigit().rolls(m.value)
            }.frame(width: 60, height: 60)
            Text(m.short).lettered(11.5).foregroundStyle(pale).lineLimit(1).frame(height: 15)
        }.frame(maxWidth: .infinity).accessibilityElement(children: .ignore).accessibilityLabel("\(m.id) \(m.value ?? 0) percent")
    }
}

// MARK: Photo

private struct PhotoWidget: View {
    var photo: String?, pick: () -> Void
    @Environment(\.pale) private var pale
    var body: some View {
        if let i = photo.flatMap(WidgetPhotos.image) {
            Color.clear.overlay { Image(nsImage: i).resizable().aspectRatio(contentMode: .fill) }.clipped().id(photo).transition(.opacity).accessibilityLabel("Your picture")
        } else {
            Button(action: pick) { Nothing(symbol: "photo", title: "Choose a picture", detail: "Any one on this Mac").padding(18).contentShape(Rectangle()) }.buttonStyle(Press(grow: 1.01))
        }
    }
}

// MARK: Note, reminders and timer

private struct NoteWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var note: Note
    @Environment(\.pale) private var pale
    var body: some View {
        // Only as much as could ever fit.
        let t = String(note.text.prefix(700)).trimmingCharacters(in: .whitespacesAndNewlines)
        VStack(alignment: .leading, spacing: 7) {
            Caption(text: "Note", tint: hue.amber)
            Text(t.isEmpty ? "Write something down in the notch. It shows up here." : t).lettered(13).foregroundStyle(t.isEmpty ? pale : .white).lineSpacing(1.5).truncationMode(.tail).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        }
    }
}

private struct TodoWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var reminders: Reminders
    @ObservedObject var minute: WidgetMinute
    @State private var ticked: Set<UUID> = []
    @Environment(\.pale) private var pale
    private var most: Int { size == .flat ? 2 : size == .wide ? 3 : 4 }
    var body: some View {
        let l = reminders.list
        VStack(alignment: .leading, spacing: 0) {
            HStack { Caption(text: "To do", tint: hue.amber); Spacer(minLength: 0); UndoWord(.reminders); if !l.isEmpty { Text("\(l.count)").lettered(13, .semibold).monospacedDigit().foregroundStyle(pale).rolls(l.count) } }.frame(height: 17)
            if l.isEmpty { none } else { VStack(alignment: .leading, spacing: 10) { ForEach(l.prefix(most)) { row($0).transition(.row) } }.padding(.top, 12); Spacer(minLength: 0) }
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading).gaps(l.map(\.id))
    }
    private var none: some View {
        Text(size == .small ? "All done" : "All done. Add something in the notch.").lettered(13).foregroundStyle(pale).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }
    private func row(_ r: Reminder) -> some View {
        let done = ticked.contains(r.id), late = r.at <= minute.now
        return HStack(spacing: 10) {
            Button { tick(r) } label: {
                ZStack { Circle().strokeBorder(.white.opacity(0.56), lineWidth: 1.5); if done { Circle().fill(hue.green); Tick().stroke(.black, style: StrokeStyle(lineWidth: 2, lineCap: .round, lineJoin: .round)).padding(1) } }.frame(width: 18, height: 18).contentShape(Rectangle().inset(by: -5))
            }.buttonStyle(Press()).accessibilityLabel("Done: " + r.text)
            Text(r.text).lettered(13).lineLimit(1).opacity(done ? 0.5 : 1)
            Spacer(minLength: 0)
            if size != .small { Text(r.when(minute.now)).lettered(11.5).foregroundStyle(late ? hue.amber : pale).lineLimit(1).fixedSize() }
        }.frame(height: 20)
    }
    /// The tick can be seen for a moment before the line goes.
    private func tick(_ r: Reminder) {
        guard !ticked.contains(r.id) else { return }
        withAnimation(.small) { _ = ticked.insert(r.id) }
        let all = reminders
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) { all.remove(r); ticked.remove(r.id) }
    }
}

private struct TimerWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var timer: Countdown
    var live: Bool
    @Environment(\.pale) private var pale
    private static let choices = [5, 15, 25]
    var body: some View {
        Group { if timer.active { going } else { idle } }.animation(.open, value: timer.active)
    }
    private func pill(_ n: Int) -> some View {
        Button { withAnimation(.open) { timer.start(Double(n) * 60) } } label: {
            Text(size == .small ? "\(n) min" : "\(n)").lettered(size == .small ? 13 : 18, .semibold).monospacedDigit().frame(maxWidth: .infinity, maxHeight: .infinity).background(RoundedRectangle(cornerRadius: size == .small ? 16 : 20, style: .continuous).fill(.white.opacity(0.13)))
        }.buttonStyle(Press()).accessibilityLabel("\(n) minutes")
    }
    private var idle: some View {
        VStack(alignment: .leading, spacing: 11) {
            HStack { Caption(text: "Timer", tint: hue.orange); Spacer(minLength: 0); if size == .flat { Text("Minutes").lettered(11.5).foregroundStyle(pale) } }.frame(height: 17)
            if size == .small { VStack(spacing: 7) { ForEach(Self.choices, id: \.self) { pill($0) } } } else { HStack(spacing: 10) { ForEach(Self.choices, id: \.self) { pill($0) } } }
        }
    }
    /// It only counts while it runs and someone can see it.
    @ViewBuilder private var going: some View {
        if live, timer.held == nil { TimelineView(.periodic(from: .now, by: 1)) { t in face(timer.left(t.date)) } } else { face(timer.left()) }
    }
    @ViewBuilder private func face(_ left: Double) -> some View {
        if size == .small { VStack(spacing: 10) { ring(left, 98); buttons } } else { HStack(spacing: 18) { ring(left, 92); VStack(alignment: .leading, spacing: 8) { Caption(text: timer.held == nil ? "Timer" : "Paused", tint: hue.orange); buttons }; Spacer(minLength: 0) } }
    }
    private func ring(_ left: Double, _ side: CGFloat) -> some View {
        let t = Countdown.text(left)
        return ZStack {
            Ring(part: timer.total > 0 ? left / timer.total : 0, tint: hue.orange, line: 7)
            Text(t).lettered(22, .semibold).monospacedDigit().tracking(-0.4).lineLimit(1).minimumScaleFactor(0.6).rolls(t).padding(.horizontal, 14)
        }.frame(width: side, height: side).opacity(timer.held == nil ? 1 : 0.6)
    }
    private var buttons: some View {
        HStack(spacing: 10) {
            button(timer.held == nil ? "pause.fill" : "play.fill", timer.held == nil ? "Pause" : "Go on") { timer.toggle() }
            button("xmark", "Stop") { timer.stop() }
        }
    }
    private func button(_ s: String, _ name: String, _ go: @escaping () -> Void) -> some View {
        Button { withAnimation(.open) { go() } } label: { Image(systemName: s).font(.system(size: 12, weight: .bold)).contentTransition(.symbolEffect(.replace)).frame(width: 44, height: 30).background(Capsule().fill(.white.opacity(0.14))) }.buttonStyle(Press()).help(name).accessibilityLabel(name)
    }
}

// MARK: In the settings

/// A widget in very small, only to tell which one it is.
struct WidgetHint: View {
    @Environment(\.hues) var hue
    var kind: WidgetKind, style: Style
    @ObservedObject var weather: Weather
    private func sign(_ s: String, _ c: Color) -> some View { Image(systemName: s).font(.system(size: 22, weight: .medium)).foregroundStyle(c) }
    private func line(_ part: CGFloat, _ c: Color) -> some View { Capsule().fill(.white.opacity(0.16)).frame(width: 46, height: 5).overlay(alignment: .leading) { Capsule().fill(c).frame(width: 46 * part) } }
    var body: some View {
        switch kind {
        case .clock: Text(Words.time(Date(), style)).lettered(22, .semibold).monospacedDigit().tracking(-0.6).lineLimit(1).minimumScaleFactor(0.7).padding(.horizontal, 8)
        case .weather:
            VStack(spacing: 1) { if let w = weather.now { Text(weather.degrees(w.degrees)).lettered(18, .semibold); PlainSky(sky: w.sky, size: 15) } else { sign("cloud.sun", .white) } }
        case .calendar:
            VStack(spacing: 0) { Text(Words.date(Date(), 1).prefix(3)).lettered(11, .semibold).foregroundStyle(hue.pink); Text("\(Calendar.current.component(.day, from: Date()))").lettered(22, .semibold).monospacedDigit() }
        case .batteries: Ring(part: 0.8, tint: hue.green, line: 5).frame(width: 36, height: 36)
        case .music: sign("music.note", hue.violet)
        case .mac: VStack(spacing: 6) { line(0.62, hue.blue); line(0.38, hue.violet); line(0.5, hue.green) }
        case .photo: sign("photo", hue.blue)
        case .note: sign("note.text", hue.amber)
        case .reminders: sign("checklist", hue.amber)
        case .timer: sign("timer", hue.orange)
        case .date: Text(Words.weekday(Date()).prefix(3).uppercased()).lettered(18, .semibold).tracking(2)
        case .week: Text("\(Calendar.current.component(.day, from: Date()))").lettered(22, .semibold).monospacedDigit()
        case .sun: sign("sunset", hue.amber)
        case .world: sign("globe", hue.blue)
        case .record: sign("opticaldisc", hue.violet)
        case .lyrics: sign("quote.bubble", hue.pink)
        case .days: sign("flag.checkered", hue.pink)
        case .graphs: sign("waveform.path.ecg", hue.green)
        case .daygone: Ring(part: 0.6, tint: hue.violet, line: 5).frame(width: 36, height: 36)
        case .next: sign("calendar.badge.clock", hue.pink)
        case .rings: HStack(spacing: 5) { Ring(part: 0.3, tint: hue.blue, line: 4).frame(width: 22, height: 22); Ring(part: 0.6, tint: hue.violet, line: 4).frame(width: 22, height: 22) }
        case .network: sign("arrow.up.arrow.down", hue.green)
        case .disk: sign("internaldrive", hue.amber)
        case .stocks: sign("chart.line.uptrend.xyaxis", hue.green)
        case .usage: sign("gauge.with.needle", hue.orange)
        }
    }
}

/// What goes for all widgets: whether they can be moved, what they lie on, and a way to be rid of them.
struct WidgetOptions: View {
    @ObservedObject private var keeper = WidgetKeeper.shared
    @Environment(\.style) private var style
    @State private var sure = false
    init() {}
    var body: some View { listed }
    private var listed: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                VStack(alignment: .leading, spacing: 1) { Text("Lock widgets").font(.system(size: 13, weight: .semibold)); Text("The widgets and the clock stay, and can't be removed").font(.system(size: 11)).foregroundStyle(Color.dim) }
                Spacer(minLength: 0)
                Toggle("Lock widgets", isOn: Binding(get: { keeper.locked }, set: { keeper.lock($0) })).toggleStyle(GreenSwitch()).labelsHidden()
            }.frame(height: 48)
            Rectangle().fill(.white.opacity(0.07)).frame(height: 1)
            HStack(spacing: 5) {
                Text("Surface").font(.system(size: 13, weight: .semibold))
                Spacer(minLength: 0)
                Chip("Same as the notch", on: keeper.surface == nil) { keeper.lay(on: nil) }.padding(.trailing, 6)
                ForEach(Surface.offered) { swatch($0) }
            }.frame(height: 48)
            if !keeper.list.isEmpty {
                Rectangle().fill(.white.opacity(0.07)).frame(height: 1)
                HStack(spacing: 10) {
                    Text("On your desktop").font(.system(size: 13, weight: .semibold))
                    Spacer(minLength: 0); UndoWord(.widgets)
                    if keeper.locked { Text("Unlock to remove").font(.system(size: 11)).foregroundStyle(Color.dim) }
                    Chip(sure && !keeper.locked ? "Remove all \(keeper.list.count)?" : "Remove all") { if sure { keeper.removeAll(); sure = false } else { ask() } }.disabled(keeper.locked).opacity(keeper.locked ? 0.4 : 1)
                }.frame(height: 48)
            }
        }.padding(.horizontal, 16).modifier(Plate(corner: 18)).animation(.small, value: keeper.list.isEmpty)
    }
    /// The second click does it. Without one it's calm again after a moment.
    private func ask() {
        withAnimation(.small) { sure = true }
        DispatchQueue.main.asyncAfter(deadline: .now() + 4) { withAnimation(.small) { sure = false } }
    }
    private func swatch(_ s: Surface) -> some View {
        let on = keeper.surface == s, shape = RoundedRectangle(cornerRadius: 11, style: .continuous)
        return Button { keeper.lay(on: s) } label: {
            look(s).frame(width: 32, height: 30).clipShape(shape).overlay { shape.strokeBorder(.white.opacity(0.2), lineWidth: 0.8) }
                .padding(3).overlay { RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(.white.opacity(on ? 0.82 : 0), lineWidth: 1.5) }.animation(.small, value: on)
        }.buttonStyle(Press()).help(s.name).accessibilityLabel(s.name)
    }
    /// Glass on glass would look like nothing, so those two are painted.
    @ViewBuilder private func look(_ s: Surface) -> some View {
        switch s {
        case .black: Color.black
        case .graphite: LinearGradient(colors: [Surface.rgb(0x2A2C31), Surface.rgb(0x3A3D44)], startPoint: .top, endPoint: .bottom)
        case .frosted: LinearGradient(colors: [Surface.rgb(0x8C93A8), Surface.rgb(0x5A6078)], startPoint: .top, endPoint: .bottom)
        case .liquid: LinearGradient(colors: [.white.opacity(0.6), Surface.rgb(0x6D8FC8).opacity(0.5), .white.opacity(0.35)], startPoint: .topLeading, endPoint: .bottomTrailing)
        case .clear: LinearGradient(colors: [.white.opacity(0.14), .white.opacity(0.04)], startPoint: .topLeading, endPoint: .bottomTrailing)
        case .gradient: LinearGradient(colors: style.lights, startPoint: .leading, endPoint: .trailing)
        case .paper: ZStack { LinearGradient(colors: Backdrop.shared.trio, startPoint: .leading, endPoint: .trailing); Image(systemName: "photo").font(.system(size: 12, weight: .semibold)).foregroundStyle(.white) }
        case .music: ZStack { LinearGradient(colors: [Surface.rgb(0xE0653A), Surface.rgb(0xA53A78)], startPoint: .leading, endPoint: .trailing); Image(systemName: "music.note").font(.system(size: 12, weight: .semibold)).foregroundStyle(.white) }
        }
    }
}


// MARK: More of them

/// The day in our own capitals, right on the wallpaper.
private struct DateWidget: View {
    var size: WidgetSize
    @ObservedObject var minute: WidgetMinute
    @Environment(\.hues) var hue
    @Environment(\.style) private var style
    private func soft(_ size: CGFloat) -> Font { Letters.face(size, .semibold, hue.font ?? style.font) }
    var body: some View {
        if size == .small { small } else { wide }
    }
    private var small: some View {
        VStack(spacing: 0) {
            Text(String(DeskWords.weekday(minute.now).prefix(3))).font(soft(24)).tracking(4).lineLimit(1)
            Text("\(Calendar.current.component(.day, from: minute.now))").font(soft(72)).monospacedDigit().contentTransition(.numericText())
            Text(MonthDays.month(minute.now).uppercased()).font(soft(13)).tracking(2).lineLimit(1).minimumScaleFactor(0.6)
        }.frame(maxWidth: .infinity, maxHeight: .infinity).shadow(color: .black.opacity(0.35), radius: 7, y: 2)
            .accessibilityElement(children: .ignore).accessibilityLabel(Words.weekday(minute.now) + ", " + Words.day(minute.now))
    }
    private var wide: some View {
        return VStack(spacing: 14) {
            Text(DeskWords.weekday(minute.now)).font(soft(44)).tracking(10).lineLimit(1).minimumScaleFactor(0.4)
            Text(DeskWords.full(minute.now)).font(soft(17)).tracking(1.2).lineLimit(1).contentTransition(.numericText())
        }.frame(maxWidth: .infinity, maxHeight: .infinity).shadow(color: .black.opacity(0.35), radius: 7, y: 2)
            .accessibilityElement(children: .ignore).accessibilityLabel(Words.weekday(minute.now) + ", " + Words.day(minute.now))
    }
}

private struct WeekWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var minute: WidgetMinute
    @Environment(\.pale) private var pale
    var body: some View {
        if size == .small { small } else { strip }
    }
    private var small: some View {
        let c = Calendar.current, now = minute.now, start = c.dateInterval(of: .weekOfYear, for: now)?.start ?? now
        let day = c.dateComponents([.day], from: start, to: c.startOfDay(for: now)).day ?? 0
        return VStack(alignment: .leading, spacing: 0) {
            Caption(text: Words.weekday(now), tint: hue.pink)
            Spacer(minLength: 0)
            Text("\(c.component(.weekOfYear, from: now))").modifier(BigNumber(size: 58)).rolls(c.component(.weekOfYear, from: now)).frame(height: 64)
            Text("Week of the year").lettered(11.5).foregroundStyle(pale).lineLimit(1).frame(height: 17)
            HStack(spacing: 4) { ForEach(0..<7, id: \.self) { i in Capsule().fill(i == day ? AnyShapeStyle(hue.rose) : AnyShapeStyle(Color.white.opacity(i < day ? 0.55 : 0.18))).frame(height: 5) } }.padding(.top, 8)
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }
    private var strip: some View {
        let c = Calendar.current, now = minute.now, start = c.dateInterval(of: .weekOfYear, for: now)?.start ?? now, names = MonthDays.names(c)
        return VStack(spacing: 0) {
            HStack(alignment: .center, spacing: 12) {
                Text("\(c.component(.day, from: now))").modifier(BigNumber()).rolls(c.component(.day, from: now)).frame(height: 46)
                VStack(alignment: .leading, spacing: 1) {
                    Text(Words.weekday(now)).lettered(13, .semibold).foregroundStyle(hue.pink).frame(height: 17)
                    Text(MonthDays.month(now)).lettered(13).foregroundStyle(pale).frame(height: 17)
                }.lineLimit(1)
                Spacer(minLength: 0)
                Text("Week \(c.component(.weekOfYear, from: now))").lettered(13).foregroundStyle(pale).lineLimit(1)
            }
            Spacer(minLength: 0)
            HStack(spacing: 0) {
                ForEach(0..<7, id: \.self) { i in
                    let d = c.date(byAdding: .day, value: i, to: start) ?? start, on = c.isDate(d, inSameDayAs: now)
                    VStack(spacing: 1) {
                        Text(names.indices.contains(i) ? names[i] : "").lettered(11).foregroundStyle(on ? .white : pale)
                        Text("\(c.component(.day, from: d))").lettered(13, on ? .semibold : .regular).monospacedDigit()
                    }.frame(width: 32, height: 36).background { if on { RoundedRectangle(cornerRadius: 12, style: .continuous).fill(hue.rose) } }.frame(maxWidth: .infinity)
                }
            }.padding(.horizontal, -8)
        }
    }
}

/// The way of the sun over the day.
private struct SunWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var minute: WidgetMinute
    @ObservedObject private var weather = Weather.shared
    @Environment(\.style) private var style
    @Environment(\.pale) private var pale
    init(size: WidgetSize, minute: WidgetMinute) { self.size = size; self.minute = minute }
    var body: some View {
        if let s = weather.spot {
            let l = Sun.times(s.lat, s.lon, minute.now, zone: s.time), up = l.first { $0.turn == .sunrise }?.at, down = l.first { $0.turn == .sunset }?.at
            if let up, let down { day(up, down, s) } else { Nothing(symbol: "sun.horizon", title: "No sunrise today", detail: "It stays \((s.lat > 0) == (4...9).contains(Calendar.current.component(.month, from: minute.now)) ? "light" : "dark") in \(s.name.components(separatedBy: ",").first ?? s.name)") }
        } else { Nothing(symbol: "sun.horizon", title: "Sun", detail: "Choose your town in the notch") }
    }
    private func day(_ up: Date, _ down: Date, _ s: Spot) -> some View {
        let now = minute.now, part = now.timeIntervalSince(up) / max(1, down.timeIntervalSince(up)), light = part >= 0 && part <= 1
        return VStack(alignment: .leading, spacing: 0) {
            HStack {
                Caption(text: now < up ? "Sunrise" : light ? "Sunset" : "The sun is down", tint: hue.amber)
                Spacer(minLength: 0)
                if size == .flat { Text(left(now < up ? up : down, now)).lettered(13).foregroundStyle(pale).lineLimit(1).opacity(now > down ? 0 : 1) }
            }
            Arc(part: CGFloat(max(0, min(1, part))), light: light).padding(.vertical, 8)
            HStack { time("sunrise", up); Spacer(minLength: 4); time("sunset", down) }
        }.frame(maxWidth: .infinity, maxHeight: .infinity)
    }
    private func left(_ d: Date, _ now: Date) -> String { let m = max(0, Int(d.timeIntervalSince(now) / 60)); return m >= 60 ? "in \(m / 60) h \(m % 60) min" : "in \(m) min" }
    private func time(_ s: String, _ d: Date) -> some View { Text(Words.time(d, style)).lettered(13, .semibold).monospacedDigit().lineLimit(1).fixedSize().accessibilityLabel(s + " " + Words.time(d, style)) }
    private struct Arc: View {
        @Environment(\.hues) var hue
        var part: CGFloat, light: Bool
        private struct Way: Shape {
            func path(in r: CGRect) -> Path { var p = Path(); for i in 0...48 { let x = CGFloat(i) / 48, q = CGPoint(x: r.minX + r.width * x, y: r.maxY - r.height * sin(x * .pi)); if i == 0 { p.move(to: q) } else { p.addLine(to: q) } }; return p }
        }
        var body: some View {
            GeometryReader { g in
                Way().stroke(.white.opacity(0.2), style: StrokeStyle(lineWidth: 3, lineCap: .round))
                Way().trim(from: 0, to: part).stroke(hue.amber.opacity(light ? 1 : 0.4), style: StrokeStyle(lineWidth: 3, lineCap: .round))
                Circle().fill(light ? hue.amber : .white.opacity(0.5)).frame(width: 13, height: 13).shadow(color: light ? hue.amber.opacity(0.7) : .clear, radius: 7).position(x: g.size.width * part, y: g.size.height * (1 - sin(part * .pi)))
            }.padding(.horizontal, 6)
        }
    }
}

/// Towns for the world clock, from west to east.
enum Towns {
    static let first = ["America/New_York", "Europe/London", "Asia/Tokyo"]
    static let all = ["Pacific/Honolulu", "America/Los_Angeles", "America/Denver", "America/Chicago", "America/New_York", "America/Toronto", "America/Sao_Paulo", "Europe/London", "Europe/Lisbon", "Europe/Paris", "Europe/Berlin", "Europe/Madrid", "Europe/Rome", "Africa/Cairo", "Africa/Johannesburg", "Europe/Istanbul", "Europe/Moscow", "Asia/Dubai", "Asia/Kolkata", "Asia/Bangkok", "Asia/Singapore", "Asia/Shanghai", "Asia/Seoul", "Asia/Tokyo", "Australia/Sydney", "Pacific/Auckland"]
    static func time(_ d: Date, _ hours: Int, _ z: TimeZone) -> String {
        let f = DateFormatter(); if hours == 0 { f.setLocalizedDateFormatFromTemplate("jmm") } else { f.dateFormat = hours == 1 ? "h:mm a" : "HH:mm" }; f.timeZone = z
        return f.string(from: d)
    }
    static func name(_ id: String) -> String { (id.split(separator: "/").last.map(String.init) ?? id).replacingOccurrences(of: "_", with: " ") }
    /// How far it is ahead or behind, and whether it's another day there.
    static func off(_ z: TimeZone, _ now: Date, from here: TimeZone = .current) -> String {
        let m = (z.secondsFromGMT(for: now) - here.secondsFromGMT(for: now)) / 60
        if m == 0 { return "Same time" }
        let h = abs(m) / 60, r = abs(m) % 60
        return (m > 0 ? "+" : "\u{2212}") + "\(h)" + (r == 0 ? "" : ":" + String(format: "%02d", r)) + " h"
    }
}
private struct WorldWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize, zones: [String]
    @ObservedObject var minute: WidgetMinute
    @Environment(\.style) private var style
    @Environment(\.pale) private var pale
    private func time(_ z: TimeZone) -> String { Towns.time(minute.now, style.hours, z) }
    private func night(_ z: TimeZone) -> Bool { var c = Calendar(identifier: .gregorian); c.timeZone = z; return !(6..<19).contains(c.component(.hour, from: minute.now)) }
    var body: some View {
        let l = zones.compactMap(TimeZone.init(identifier:))
        if size == .small {
            VStack(alignment: .leading, spacing: 0) {
                ForEach(l.indices, id: \.self) { i in
                    VStack(alignment: .leading, spacing: 0) {
                        Text(Towns.name(zones[i])).lettered(11.5).foregroundStyle(pale).frame(height: 15)
                        Text(time(l[i])).lettered(18, .semibold).monospacedDigit().contentTransition(.numericText()).frame(height: 23)
                    }.lineLimit(1)
                    if i < l.count - 1 { Spacer(minLength: 0) }
                }
            }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
        } else {
            HStack(spacing: 10) {
                ForEach(l.indices, id: \.self) { i in
                    VStack(alignment: .leading, spacing: 0) {
                        Image(systemName: night(l[i]) ? "moon.fill" : "sun.max.fill").font(.system(size: 13)).foregroundStyle(night(l[i]) ? hue.violet : hue.amber).frame(height: 18)
                        Spacer(minLength: 0)
                        Text(time(l[i])).lettered(18, .semibold).monospacedDigit().tracking(-0.4).contentTransition(.numericText()).minimumScaleFactor(0.7).frame(height: 26)
                        Text(Towns.name(zones[i])).lettered(13, .semibold).minimumScaleFactor(0.8).frame(height: 17)
                        Text(Towns.off(l[i], minute.now)).lettered(11.5).foregroundStyle(pale).frame(height: 15)
                    }.lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
                }
            }.frame(maxHeight: .infinity)
        }
    }
}

/// The cover as the label of a record, which turns while the song plays.
private struct RecordWidget: View {
    var size: WidgetSize
    @ObservedObject var music: Music
    var live: Bool
    @Environment(\.pale) private var pale
    /// How far it had turned when it last stopped.
    @State private var rest = 0.0
    @State private var since = Date()
    private func turned(_ now: Date) -> Double { rest + max(0, now.timeIntervalSince(since)) * 30 }
    private var turns: Bool { live && music.track?.playing == true && Animation.flows && !Alive.flat }
    private func disc(_ side: CGFloat) -> some View {
        ZStack {
            Circle().fill(RadialGradient(colors: [Surface.rgb(0x2B2B30), Surface.rgb(0x0C0C0E)], center: .center, startRadius: side * 0.2, endRadius: side * 0.5))
            ForEach(0..<5, id: \.self) { i in Circle().strokeBorder(.white.opacity(0.07), lineWidth: 0.8).padding(side * (0.03 + 0.04 * CGFloat(i))) }
            // The light on it stands still while it turns.
            Circle().fill(AngularGradient(colors: [.white.opacity(0.16), .clear, .clear, .white.opacity(0.12), .clear, .clear, .white.opacity(0.16)], center: .center))
            TimelineView(.animation(minimumInterval: 1 / 20, paused: !turns)) { t in
                Cover(image: music.cover, size: side * 0.48, corner: side * 0.24).rotationEffect(.degrees(turns ? turned(t.date) : rest))
            }
            Circle().fill(.black.opacity(0.75)).frame(width: side * 0.06, height: side * 0.06)
        }.frame(width: side, height: side)
            .onAppear { since = Date() }.onChange(of: turns) { _, on in if on { since = Date() } else { rest = turned(Date()).truncatingRemainder(dividingBy: 360) } }
    }
    private func buttons(_ t: Track) -> some View {
        HStack(spacing: 8) {
            Player.button("backward.end.fill", 16, 30) { music.previous() }.accessibilityLabel("Previous song")
            Player.button(t.playing ? "pause.fill" : "play.fill", 22, 32) { music.toggle() }.accessibilityLabel(t.playing ? "Pause" : "Play")
            Player.button("forward.end.fill", 16, 30) { music.next() }.accessibilityLabel("Next song")
        }.frame(height: 32)
    }
    var body: some View {
        Group {
            if let t = music.track {
                if size == .small { VStack(spacing: 6) { disc(106); buttons(t).padding(.bottom, -6) }.frame(maxHeight: .infinity) }
                else {
                    HStack(spacing: 18) {
                        disc(96)
                        VStack(alignment: .leading, spacing: 0) {
                            VStack(alignment: .leading, spacing: 0) {
                                Text(t.title).lettered(13, .semibold).frame(height: 17)
                                Text(t.artist).lettered(11.5).foregroundStyle(pale).frame(height: 15)
                            }.lineLimit(1).turns(t.title + t.artist)
                            Spacer(minLength: 0); buttons(t).padding(.leading, -7)
                        }.padding(.vertical, 6).frame(maxWidth: .infinity, alignment: .leading)
                    }
                }
            } else { Nothing(symbol: "opticaldisc", title: "Nothing playing", detail: "Start a song in any app") }
        }.animation(.open, value: music.track == nil)
    }
}

private struct LyricsWidget: View {
    var size: WidgetSize
    @ObservedObject var music: Music
    var live: Bool
    @ObservedObject private var lyrics = Lyrics.shared
    @Environment(\.pale) private var pale
    init(size: WidgetSize, music: Music, live: Bool) { self.size = size; self.music = music; self.live = live }
    var body: some View {
        if let t = music.track {
            if let l = lyrics.lines, !l.isEmpty {
                TimelineView(.animation(minimumInterval: 0.25, paused: !live || !t.playing)) { now in
                    let at = t.position(now.date), i = Lyrics.now(l, at), begun = at + 0.2 >= l[0].at
                    VStack(alignment: .leading, spacing: 6) {
                        line(begun ? l[i].words : t.title, size == .small ? 16 : 17, .white).id(begun ? i : -1).transition(.push(from: .bottom).combined(with: .opacity))
                        line(begun ? (l.indices.contains(i + 1) ? l[i + 1].words : "") : l[0].words, 13, pale).id(begun ? i + 1 : 0).transition(.push(from: .bottom).combined(with: .opacity))
                    }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading).clipped().animation(.open, value: i)
                }
            } else { Nothing(symbol: "quote.bubble", title: t.title, detail: lyrics.lines == nil ? "Looking for the lyrics" : "No lyrics for this one") }
        } else { Nothing(symbol: "quote.bubble", title: "Nothing playing", detail: "The lyrics of your song show here") }
    }
    private func line(_ t: String, _ points: CGFloat, _ c: Color) -> some View { Text(t.isEmpty ? "\u{266A}" : t).lettered(points, .semibold).foregroundStyle(c).lineLimit(size == .small ? 3 : 2).minimumScaleFactor(0.8).fixedSize(horizontal: false, vertical: true) }
}

private struct DaysWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize, title: String?, day: Date?
    @ObservedObject var minute: WidgetMinute
    @Environment(\.pale) private var pale
    var body: some View {
        let to = day ?? Countdowns.newYear(minute.now), n = Countdowns.days(to, minute.now)
        VStack(alignment: .leading, spacing: 0) {
            Caption(text: title.flatMap { $0.isEmpty ? nil : $0 } ?? (day == nil ? "New Year" : "Countdown"), tint: hue.pink)
            Spacer(minLength: 0)
            Text(n == 0 ? "Today" : "\(abs(n))").modifier(BigNumber(size: n == 0 ? 38 : 58)).lineLimit(1).minimumScaleFactor(0.5).rolls(n).frame(height: 64)
            Text((n == 0 ? "" : n == 1 ? "day to go, " : n > 1 ? "days to go, " : n == -1 ? "day ago, " : "days ago, ") + Words.day(to)).lettered(size == .small ? 11.5 : 13).foregroundStyle(pale).lineLimit(1).minimumScaleFactor(0.8).frame(height: 17)
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }
}
enum Countdowns {
    static func days(_ d: Date, _ now: Date, _ c: Calendar = .current) -> Int { c.dateComponents([.day], from: c.startOfDay(for: now), to: c.startOfDay(for: d)).day ?? 0 }
    static func newYear(_ now: Date, _ c: Calendar = Calendar(identifier: .gregorian)) -> Date { c.date(from: DateComponents(year: c.component(.year, from: now) + 1, month: 1, day: 1)) ?? now }
}

private struct GraphsWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var source: WidgetHealth
    @Environment(\.pale) private var pale
    var body: some View {
        let p = source.past, h = source.health
        VStack(spacing: size == .small ? 9 : 8) {
            line("Processor", h.cpu, p.cpu, hue.blue); line("Graphics", h.gpu, p.gpu, hue.green); line("Memory", h.memory, p.memory, hue.violet)
            HStack(spacing: 6) {
                speed("arrow.down", p.down); if size == .small { Spacer(minLength: 0) }; speed("arrow.up", p.up)
                if size != .small { Spacer(minLength: 0) }
            }.frame(height: 15)
        }.frame(maxHeight: .infinity)
    }
    private func line(_ t: String, _ v: Int?, _ l: [Int], _ c: Color) -> some View {
        HStack(spacing: 10) {
            if size != .small { Text(t).lettered(11.5).foregroundStyle(pale).frame(width: 66, alignment: .leading) }
            else { Text(t == "Processor" ? "CPU" : t == "Graphics" ? "GPU" : "RAM").lettered(11, .semibold).foregroundStyle(pale).frame(width: 26, alignment: .leading) }
            Trace(values: l, tint: c).frame(maxWidth: .infinity)
            Text(v.map { "\($0)%" } ?? "\u{2013}").lettered(11.5, .semibold).monospacedDigit().rolls(v).frame(width: 38, alignment: .trailing)
        }.lineLimit(1).frame(maxHeight: .infinity).accessibilityElement(children: .ignore).accessibilityLabel("\(t) \(v ?? 0) percent")
    }
    private func speed(_ s: String, _ v: Double) -> some View { HStack(spacing: 3) { Image(systemName: s).font(.system(size: 9, weight: .bold)); Text(Speeds.words(v)).monospacedDigit().contentTransition(.numericText()) }.lettered(11.5).foregroundStyle(pale).lineLimit(1).fixedSize() }
}
/// The last minutes as a line. It fills up from the right. Shapes, not a canvas: a canvas in a resized widget is drawn
/// at its old size and stretched, which shows as blocks.
private struct Trace: View {
    var values: [Int], tint: Color
    var body: some View {
        ZStack {
            TraceLine(values: values, closed: true).fill(LinearGradient(colors: [tint.opacity(0.35), tint.opacity(0)], startPoint: .top, endPoint: .bottom))
            TraceLine(values: values, closed: false).stroke(tint, style: StrokeStyle(lineWidth: 1.8, lineCap: .round, lineJoin: .round))
        }.background(alignment: .bottom) { Rectangle().fill(.white.opacity(0.12)).frame(height: 1) }
    }
}
private struct TraceLine: Shape {
    var values: [Int], closed: Bool
    func path(in r: CGRect) -> Path {
        var p = Path()
        guard values.count > 1 else { return p }
        let step = r.width / CGFloat(WidgetHealth.most - 1), from = r.width - step * CGFloat(values.count - 1)
        for (i, v) in values.enumerated() { let q = CGPoint(x: r.minX + from + step * CGFloat(i), y: r.minY + 1.5 + (r.height - 3) * (1 - CGFloat(max(0, min(100, v))) / 100)); if i == 0 { p.move(to: q) } else { p.addLine(to: q) } }
        if closed { p.addLine(to: CGPoint(x: r.maxX, y: r.maxY)); p.addLine(to: CGPoint(x: r.minX + from, y: r.maxY)); p.closeSubpath() }
        return p
    }
}
enum Speeds {
    static func words(_ v: Double) -> String { v >= 1_000_000 ? String(format: "%.1f MB/s", v / 1_000_000) : "\(Int(v / 1000)) KB/s" }
    static func short(_ v: Double) -> String { v >= 1_000_000 ? String(format: v >= 10_000_000 ? "%.0fM" : "%.1fM", v / 1_000_000) : "\(Int(v / 1000))K" }
}

// MARK: The day, the next event, rings, network, drive, stocks and plans

private struct DayGoneWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var minute: WidgetMinute
    @Environment(\.pale) private var pale
    var body: some View {
        let part = DayGone.part(minute.now), n = Int(part * 100), left = DayGone.left(minute.now)
        if size == .small {
            VStack(spacing: 8) { ring(part, n, 100); Text("Today").lettered(12, .semibold).foregroundStyle(pale).frame(height: 16) }.frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            HStack(spacing: 20) {
                ring(part, n, 92)
                VStack(alignment: .leading, spacing: 2) {
                    Caption(text: "Today", tint: hue.violet)
                    Text(left).lettered(13).foregroundStyle(pale).lineLimit(1)
                }
                Spacer(minLength: 0)
            }.frame(maxHeight: .infinity)
        }
    }
    private func ring(_ part: Double, _ n: Int, _ side: CGFloat) -> some View {
        ZStack {
            Ring(part: part, tint: hue.violet, line: 7)
            Text("\(n)%").lettered(22, .semibold).monospacedDigit().rolls(n)
        }.frame(width: side, height: side).accessibilityElement(children: .ignore).accessibilityLabel("\(n) percent of today is over")
    }
}
enum DayGone {
    /// From 0 at midnight to 1 at the next one, also on days with 23 or 25 hours.
    static func part(_ now: Date, _ c: Calendar = .current) -> Double {
        guard let d = c.dateInterval(of: .day, for: now), d.duration > 0 else { return 0 }
        return max(0, min(1, now.timeIntervalSince(d.start) / d.duration))
    }
    static func left(_ now: Date, _ c: Calendar = .current) -> String {
        let m = max(0, Int((c.dateInterval(of: .day, for: now)?.end.timeIntervalSince(now) ?? 0) / 60))
        return m >= 60 ? "\(m / 60) h \(m % 60) min left" : "\(m) min left"
    }
}

private struct NextWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var minute: WidgetMinute
    @ObservedObject private var agenda = Agenda.shared
    @Environment(\.style) private var style
    @Environment(\.pale) private var pale
    init(size: WidgetSize, minute: WidgetMinute) { self.size = size; self.minute = minute }
    var body: some View {
        let now = minute.now
        Group {
            if let m = agenda.list.first(where: { $0.end > now }) { event(m, now) }
            else { Nothing(symbol: "calendar.badge.clock", title: agenda.connected ? "Nothing coming up" : "No calendar yet", detail: agenda.connected ? "Seven free days" : "Connect one in the notch") }
        }
    }
    private func event(_ m: Meeting, _ now: Date) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack { Caption(text: m.start <= now ? "Now" : "Next", tint: hue.blue); Spacer(minLength: 0); if m.link != nil { join(m) } }.frame(height: 17)
            Spacer(minLength: 6)
            Text(m.title).lettered(size == .small ? 18 : 22, .semibold).lineLimit(size == .small ? 3 : 2).minimumScaleFactor(0.85)
            Spacer(minLength: 4)
            Text(m.start <= now ? "Until " + Words.time(m.end, style) : m.when(now)).lettered(13).foregroundStyle(pale).lineLimit(1).frame(height: 17)
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }
    private func join(_ m: Meeting) -> some View {
        Button { CalendarPage.meet(m) } label: { Image(systemName: "video.fill").font(.system(size: 11, weight: .semibold)).frame(width: 30, height: 24).background(Capsule().fill(.white.opacity(0.14))) }.buttonStyle(Press()).help("Join").accessibilityLabel("Join")
    }
}

private struct RingsWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var source: WidgetHealth
    @Environment(\.pale) private var pale
    var body: some View {
        let h = source.health
        if size == .small {
            ZStack {
                Ring(part: Double(h.cpu ?? 0) / 100, tint: hue.blue, line: 11).frame(width: 130, height: 130)
                Ring(part: Double(h.memory ?? 0) / 100, tint: hue.violet, line: 11).frame(width: 102, height: 102)
                VStack(spacing: 0) { value(h.cpu, hue.blue); value(h.memory, hue.violet) }
            }.frame(maxWidth: .infinity, maxHeight: .infinity).accessibilityElement(children: .ignore).accessibilityLabel("Processor \(h.cpu ?? 0) percent, memory \(h.memory ?? 0) percent")
        } else {
            HStack(spacing: 0) { one("Processor", h.cpu, hue.blue); one("Memory", h.memory, hue.violet) }.frame(maxHeight: .infinity)
        }
    }
    private func value(_ v: Int?, _ c: Color) -> some View { Text(v.map { "\($0)%" } ?? "\u{2013}").lettered(18, .semibold).monospacedDigit().foregroundStyle(c).rolls(v) }
    private func one(_ name: String, _ v: Int?, _ c: Color) -> some View {
        HStack(spacing: 12) {
            Ring(part: Double(v ?? 0) / 100, tint: c, line: 8).frame(width: 70, height: 70)
            VStack(alignment: .leading, spacing: 0) {
                Text(v.map { "\($0)%" } ?? "\u{2013}").lettered(18, .semibold).monospacedDigit().rolls(v)
                Text(name).lettered(11.5).foregroundStyle(pale)
            }.lineLimit(1).fixedSize()
        }.frame(maxWidth: .infinity).accessibilityElement(children: .ignore).accessibilityLabel("\(name) \(v ?? 0) percent")
    }
}

private struct NetworkWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var source: WidgetHealth
    @Environment(\.pale) private var pale
    var body: some View {
        let p = source.past
        VStack(alignment: .leading, spacing: 0) {
            Caption(text: "Network", tint: hue.green)
            Spacer(minLength: 0)
            if size == .small { VStack(alignment: .leading, spacing: 12) { one("arrow.down", "Download", p.down); one("arrow.up", "Upload", p.up) } }
            else { HStack(spacing: 12) { one("arrow.down", "Download", p.down); one("arrow.up", "Upload", p.up) } }
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }
    private func one(_ symbol: String, _ name: String, _ v: Double) -> some View {
        VStack(alignment: .leading, spacing: 1) {
            HStack(spacing: 4) { Image(systemName: symbol).font(.system(size: 10, weight: .bold)); Text(name).lettered(11.5) }.foregroundStyle(pale).frame(height: 15)
            Text(Speeds.words(v)).lettered(size == .small ? 18 : 22, .semibold).monospacedDigit().contentTransition(.numericText()).minimumScaleFactor(0.7).frame(height: size == .small ? 23 : 28)
        }.lineLimit(1).frame(maxWidth: .infinity, alignment: .leading).accessibilityElement(children: .combine)
    }
}

private struct DiskWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var source: WidgetHealth
    @Environment(\.pale) private var pale
    var body: some View {
        let h = source.health, used = h.disk, free = used == nil ? "\u{2013}" : DiskWords.size(h.free)
        // Nearly full is worth a warmer color.
        let tint = (used ?? 0) >= 90 ? hue.orange : hue.amber
        if size == .small {
            VStack(spacing: 8) {
                ZStack { Ring(part: Double(used ?? 0) / 100, tint: tint, line: 7); Image(systemName: "internaldrive").font(.system(size: 26, weight: .medium)) }.frame(width: 92, height: 92)
                Text(free + " free").lettered(13, .semibold).monospacedDigit().lineLimit(1).frame(height: 17)
            }.frame(maxWidth: .infinity, maxHeight: .infinity).accessibilityElement(children: .combine)
        } else {
            VStack(alignment: .leading, spacing: 0) {
                Caption(text: "Disk space", tint: hue.amber)
                Spacer(minLength: 0)
                Text(free + " free").lettered(22, .semibold).monospacedDigit().lineLimit(1).contentTransition(.numericText())
                GeometryReader { g in ZStack(alignment: .leading) { Capsule().fill(.white.opacity(0.16)); Capsule().fill(tint).frame(width: g.size.width * CGFloat(used ?? 0) / 100) } }.frame(height: 7).padding(.vertical, 6)
                Text(used.map { "\($0)% used" } ?? "").lettered(11.5).foregroundStyle(pale).frame(height: 15)
            }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading).accessibilityElement(children: .combine)
        }
    }
}
enum DiskWords {
    /// Whole gigabytes, as short as it can be said.
    static func size(_ b: Int64) -> String { b >= 1_000_000_000_000 ? String(format: "%.1f TB", Double(b) / 1e12) : "\(b / 1_000_000_000) GB" }
}

/// A line through the closing prices, and a dashed one where the day before ended.
private struct PriceLine: Shape {
    var values: [Double], level: Double?, onlyLevel = false
    func path(in r: CGRect) -> Path {
        var p = Path()
        let all = values + (level.map { [$0] } ?? [])
        guard let low = all.min(), let high = all.max() else { return p }
        func y(_ v: Double) -> CGFloat { high > low ? r.maxY - CGFloat((v - low) / (high - low)) * r.height : r.midY }
        if onlyLevel {
            if let level { p.move(to: CGPoint(x: r.minX, y: y(level))); p.addLine(to: CGPoint(x: r.maxX, y: y(level))) }
        } else if values.count > 1 {
            for (i, v) in values.enumerated() {
                let at = CGPoint(x: r.minX + r.width * CGFloat(i) / CGFloat(values.count - 1), y: y(v))
                if i == 0 { p.move(to: at) } else { p.addLine(to: at) }
            }
        }
        return p
    }
}

private struct StocksWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize, picks: [StockPick], month: Bool
    @ObservedObject private var stocks = Stocks.shared
    @Environment(\.pale) private var pale
    /// The flat one has room for three, so more of them are on a second page.
    @State private var page = 0
    init(size: WidgetSize, picks: [StockPick], month: Bool) { self.size = size; self.picks = picks; self.month = month }
    var body: some View {
        let known = picks.contains { stocks.line($0, month: month) != nil }
        if picks.isEmpty { Nothing(symbol: "chart.line.uptrend.xyaxis", title: "Stocks", detail: "Pick some in the settings") }
        else if !stocks.hasKey { Nothing(symbol: "key", title: "Stocks", detail: "Add your free key in the settings") }
        else if !known, let t = stocks.trouble { Nothing(symbol: t == .offline ? "wifi.slash" : "exclamationmark.circle", title: Stocks.words(t), detail: t == .key ? "Paste it again in the settings" : "It tries again by itself") }
        else {
            Group { if size == .small { one(picks[0]) } else { rows } }
                // Old prices stay, with a word about why they're old.
                .overlay(alignment: .topTrailing) { if let t = stocks.trouble { Text(Stocks.words(t)).lettered(9.5).foregroundStyle(pale).offset(y: -13) } }
        }
    }
    private var rows: some View {
        let pages = max(1, (picks.count + 2) / 3), at = min(page, pages - 1)
        let shown = Array(picks.dropFirst(at * 3).prefix(3))
        return VStack(spacing: 4) {
            ForEach(shown) { row($0) }
            Spacer(minLength: 0)
        }.frame(maxWidth: .infinity, maxHeight: .infinity)
            .overlay(alignment: .bottomTrailing) {
                if pages > 1 {
                    Button { page = (at + 1) % pages } label: { Text("\(at + 1) of \(pages)").lettered(9.5, .semibold).foregroundStyle(pale).padding(.horizontal, 8).frame(height: 14).contentShape(Rectangle()) }
                        .buttonStyle(Press()).offset(y: 15).accessibilityLabel("More stocks")
                }
            }
    }
    private func tint(_ p: Double?) -> Color { p.map { $0 < 0 ? Surface.rgb(0xFF6B6B) : Surface.rgb(0x46E07A) } ?? pale }
    private func chart(_ p: StockPick) -> some View {
        let l = stocks.line(p, month: month), level = month ? nil : stocks.before(p.id, month: false)
        // The line of a month is green or red by the month, the one of a day by the day.
        let way = month ? l.flatMap { l in l.points.first.map { l.price - $0 } } : stocks.percent(p.id, month: false)
        return ZStack {
            PriceLine(values: l?.points ?? [], level: level, onlyLevel: true).stroke(pale.opacity(0.5), style: StrokeStyle(lineWidth: 1, dash: [2, 3]))
            PriceLine(values: l?.points ?? [], level: level).stroke(tint(way), style: StrokeStyle(lineWidth: 1.6, lineCap: .round, lineJoin: .round))
        }.padding(.vertical, 1).accessibilityHidden(true)
    }
    private func price(_ p: StockPick) -> String { stocks.line(p, month: month).map { Stocks.money($0.price) } ?? "\u{2013}" }
    private func moved(_ p: StockPick) -> String {
        if let v = stocks.percent(p.id, month: month) { return Stocks.change(v) }
        return stocks.missing.contains(p.id) ? Stocks.words(.symbol) : stocks.line(p, month: month) == nil ? "On its way" : ""
    }
    private func open<C: View>(_ p: StockPick, @ViewBuilder _ c: () -> C) -> some View {
        Button { if let u = Stocks.page(p) { NSWorkspace.shared.open(u) } } label: { c().contentShape(Rectangle()) }
            .buttonStyle(Press(grow: 1.01)).help(p.name.isEmpty ? p.symbol : p.name)
            .accessibilityLabel("\(p.name.isEmpty ? p.symbol : p.name), \(price(p)), \(moved(p))").accessibilityHint("Opens its page in the browser")
    }
    private func one(_ p: StockPick) -> some View {
        open(p) {
            VStack(alignment: .leading, spacing: 0) {
                HStack(spacing: 4) { Caption(text: p.symbol); Spacer(minLength: 0); Text(month ? "1 month" : "1 day").lettered(11.5).foregroundStyle(pale).lineLimit(1) }
                Text(price(p)).lettered(28, .semibold).monospacedDigit().lineLimit(1).minimumScaleFactor(0.6).contentTransition(.numericText()).frame(height: 36)
                Text(moved(p)).lettered(13, .semibold).monospacedDigit().foregroundStyle(tint(stocks.percent(p.id, month: month))).lineLimit(1).frame(height: 17)
                chart(p).frame(maxHeight: .infinity).padding(.top, 8)
            }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
        }
    }
    private func row(_ p: StockPick) -> some View {
        open(p) {
            HStack(spacing: 10) {
                VStack(alignment: .leading, spacing: 0) {
                    Text(p.symbol).lettered(13, .semibold).frame(height: 16)
                    Text(p.name).lettered(9.5).foregroundStyle(pale).frame(height: 12)
                }.lineLimit(1).frame(width: 92, alignment: .leading)
                chart(p).frame(maxWidth: .infinity).frame(height: 20)
                VStack(alignment: .trailing, spacing: 0) {
                    Text(price(p)).lettered(13, .semibold).monospacedDigit().contentTransition(.numericText()).frame(height: 16)
                    Text(moved(p)).lettered(11).monospacedDigit().foregroundStyle(tint(stocks.percent(p.id, month: month))).frame(height: 12)
                }.lineLimit(1).minimumScaleFactor(0.7).frame(width: 80, alignment: .trailing)
            }.frame(height: 28)
        }
    }
}

private struct UsageWidget: View {
    @Environment(\.hues) var hue
    var size: WidgetSize
    @ObservedObject var minute: WidgetMinute
    @ObservedObject private var agents = Agents.shared
    @Environment(\.pale) private var pale
    init(size: WidgetSize, minute: WidgetMinute) { self.size = size; self.minute = minute }
    var body: some View {
        let l = Array(agents.limits.prefix(2))
        if l.isEmpty { Nothing(symbol: "gauge.with.needle", title: "No usage yet", detail: agents.on ? "It shows after the next answer" : "Connect in the notch") }
        else if size == .small { VStack(spacing: 10) { ForEach(l, id: \.agent) { plan($0, short: true) } }.frame(maxHeight: .infinity) }
        else { HStack(spacing: 18) { ForEach(l, id: \.agent) { plan($0, short: false) } }.frame(maxHeight: .infinity) }
    }
    private func plan(_ l: Limits, short: Bool) -> some View {
        VStack(alignment: .leading, spacing: short ? 5 : 9) {
            Text(l.agent).lettered(13, .semibold).frame(height: 17)
            bar(short ? "5 h" : "Five hours", l.hours)
            bar("Week", l.week)
        }.frame(maxWidth: .infinity, alignment: .leading)
    }
    private func bar(_ name: String, _ v: Double?) -> some View {
        VStack(spacing: 3) {
            HStack { Text(name).foregroundStyle(pale); Spacer(minLength: 0); Text(v.map { "\(Int($0.rounded()))%" } ?? "\u{2013}").monospacedDigit() }.lettered(11.5).lineLimit(1).frame(height: 14)
            GeometryReader { g in ZStack(alignment: .leading) { Capsule().fill(.white.opacity(0.16)); Capsule().fill((v ?? 0) >= 90 ? hue.orange : hue.blue).frame(width: g.size.width * CGFloat(max(0, min(100, v ?? 0))) / 100) } }.frame(height: 4)
        }.accessibilityElement(children: .combine)
    }
}
