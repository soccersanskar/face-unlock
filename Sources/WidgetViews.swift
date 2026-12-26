import AppKit
import SwiftUI

private struct PaleKey: EnvironmentKey { static let defaultValue = Color.white.opacity(0.62) }
extension EnvironmentValues {
    /// The second line of a widget. On glass it's lighter, because there's a picture behind.
    var pale: Color { get { self[PaleKey.self] } set { self[PaleKey.self] = newValue } }
}
private enum Hue {
    static let green = Surface.rgb(0x46E07A), orange = Surface.rgb(0xFF9F43), blue = Surface.rgb(0x5AA8FF), violet = Surface.rgb(0xA78BFF), amber = Surface.rgb(0xFFD27A), pink = Surface.rgb(0xFF9DC0)
    static let rose = LinearGradient(colors: [Surface.rgb(0xFF7EB0), Surface.rgb(0xE8457F)], startPoint: .topLeading, endPoint: .bottomTrailing)
}

/// A widget in its window: its ground, what a click does, and the menu.
struct WidgetFace: View {
    @ObservedObject var spot: WidgetSpot
    @ObservedObject var keeper: WidgetKeeper
    let feed: WidgetFeed
    @ObservedObject private var modes = Modes.shared
    var pull: () -> Void
    init(spot: WidgetSpot, keeper: WidgetKeeper, feed: WidgetFeed, pull: @escaping () -> Void) { self.spot = spot; self.keeper = keeper; self.feed = feed; self.pull = pull }

    private var leads: Bool { spot.widget.kind.page != nil && keeper.open != nil && !(spot.widget.kind == .music && feed.music.track != nil) }
    var body: some View {
        WidgetPlate(widget: spot.widget, surface: keeper.ground(spot.widget), feed: feed, live: spot.seen, pick: { keeper.pick(spot.widget.id) })
            .environment(\.style, modes.style).environment(\.colorScheme, .dark).id(modes.style.font)
            .onTapGesture { if leads, let p = spot.widget.kind.page { keeper.open?(p, spot.widget.kind == .reminders ? 2 : spot.widget.kind == .timer ? 0 : nil) } }
            .gesture(DragGesture(minimumDistance: 4, coordinateSpace: .global).onChanged { _ in pull() }, including: keeper.locked ? .subviews : .all)
            .contextMenu { menu }
            .accessibilityElement(children: .contain).accessibilityLabel(spot.widget.kind.name)
    }
    @ViewBuilder private var menu: some View {
        let w = spot.widget
        if w.kind == .photo { Button("Choose a picture") { keeper.pick(w.id) }; Divider() }
        if w.kind.sizes.count > 1 {
            Picker("Size", selection: Binding<WidgetSize>(get: { spot.widget.size }, set: { n in keeper.change(w.id) { $0.size = n } })) { ForEach(w.kind.sizes) { Text($0.name).tag($0) } }.pickerStyle(.menu)
        }
        Picker("Surface", selection: Binding<Surface?>(get: { spot.widget.surface }, set: { n in keeper.change(w.id) { $0.surface = n } })) {
            Text("Same as the others").tag(Surface?.none)
            ForEach(Surface.allCases) { Text($0.name).tag(Surface?.some($0)) }
        }.pickerStyle(.menu)
        Divider()
        Button(keeper.locked ? "Unlock widgets" : "Lock widgets") { keeper.lock(!keeper.locked) }
        Button("Remove") { keeper.remove(w.id) }
    }
}

/// A widget on its ground, as large as the room it gets.
struct WidgetPlate: View {
    var widget: DeskWidget, surface: Surface, feed: WidgetFeed
    /// Whether anyone can see it. Otherwise nothing in it counts seconds.
    var live = true
    var pick: () -> Void = {}
    static let corner: CGFloat = 28
    private var strong: Bool { NSWorkspace.shared.accessibilityDisplayShouldIncreaseContrast }

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Self.corner, style: .continuous)
        filled.foregroundStyle(.white).environment(\.pale, .white.opacity(strong ? 0.85 : surface.drawn.isGlass || surface == .gradient || surface == .music ? 0.77 : 0.62))
            .frame(maxWidth: .infinity, maxHeight: .infinity).clipShape(shape).contentShape(shape)
            .modifier(WidgetGround(surface: surface, music: feed.music)).modifier(FontFace())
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
        case .clock: ClockWidget(size: z, minute: feed.minute)
        case .weather: WeatherWidget(size: z)
        case .calendar: if z == .small { MonthWidget(minute: feed.minute) } else { EventsWidget(size: z, minute: feed.minute) }
        case .batteries: BatteryWidget(size: z, battery: feed.battery, monitor: feed.monitor)
        case .music: MusicWidget(size: z, music: feed.music)
        case .mac: MacWidget(size: z, source: feed.health)
        case .photo: EmptyView()
        case .note: NoteWidget(size: z, note: feed.note)
        case .reminders: TodoWidget(size: z, reminders: feed.reminders, minute: feed.minute)
        case .timer: TimerWidget(size: z, timer: feed.timer, live: live)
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
    var surface: Surface, music: Music
    @ViewBuilder func body(content: Content) -> some View {
        if surface == .music { content.modifier(Song(music: music)) } else { content.ground(surface, corner: WidgetPlate.corner, shadow: false) }
    }
    private struct Song: ViewModifier {
        @ObservedObject var music: Music
        func body(content: Content) -> some View { content.ground(.music, corner: WidgetPlate.corner, song: music.cover == nil ? nil : music.tints, shadow: false).animation(.easeOut(duration: 0.4), value: music.tint) }
    }
}

/// The first line of a widget.
private struct Caption: View {
    var text: String, tint = Color.white
    var body: some View { Text(text).font(Letters.face(13, .semibold)).foregroundStyle(tint).lineLimit(1).frame(height: 17) }
}
/// What stands there while there's nothing to show.
private struct Nothing: View {
    var symbol: String, title: String, detail: String
    @Environment(\.pale) private var pale
    var body: some View {
        VStack(spacing: 3) {
            Image(systemName: symbol).font(.system(size: 21, weight: .regular)).foregroundStyle(pale).frame(height: 28).padding(.bottom, 2)
            Text(title).font(Letters.face(13, .semibold)).multilineTextAlignment(.center)
            Text(detail).font(Letters.face(11.5)).foregroundStyle(pale).multilineTextAlignment(.center)
        }.lineLimit(2).minimumScaleFactor(0.85).frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}

// MARK: Clock

private struct ClockWidget: View {
    var size: WidgetSize
    @ObservedObject var minute: WidgetMinute
    @Environment(\.style) private var style
    @Environment(\.pale) private var pale
    var body: some View {
        let now = minute.now, t = Words.time(now, style)
        VStack(alignment: .leading, spacing: 0) {
            Caption(text: Words.weekday(now), tint: Hue.pink)
            Spacer(minLength: 0)
            Text(t).font(Letters.face(size == .small ? 46 : 78, style.clockWeight, style.clockLetters)).letters(style.clockLetters).monospacedDigit().tracking(size == .small ? -1.4 : -2.4)
                .foregroundStyle(style.clockTint).lineLimit(1).minimumScaleFactor(0.5).rolls(t).frame(height: size == .small ? 54 : 84)
            Text(Words.day(now)).font(Letters.face(size == .small ? 12 : 13)).foregroundStyle(pale).lineLimit(1).frame(height: 17)
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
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
    private func large(_ f: Forecast) -> some View { Text(weather.degrees(f.degrees)).font(Letters.face(42, .medium)).tracking(-1.3).lineLimit(1).rolls(f.degrees).frame(height: 46) }

    private func small(_ f: Forecast, _ s: Spot) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            Caption(text: town(s))
            large(f)
            Spacer(minLength: 0)
            PlainSky(sky: f.sky, size: 20).frame(height: 26)
            Text(f.sky.words).font(Letters.face(13, .semibold)).lineLimit(1).frame(height: 17).padding(.top, 4)
            Text(range(f)).font(Letters.face(11.5)).foregroundStyle(pale).lineLimit(1).frame(height: 15)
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
                    Text(range(f)).font(Letters.face(11.5)).foregroundStyle(pale).lineLimit(1).frame(height: 15)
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
            Text(Words.hour(h.at, s.time)).font(Letters.face(11)).foregroundStyle(pale).frame(height: 15)
            PlainSky(sky: h.sky, size: 14).frame(height: 19)
            Text(weather.degrees(h.degrees)).font(Letters.face(12, .semibold)).frame(height: 16)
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
    @ObservedObject var minute: WidgetMinute
    @Environment(\.pale) private var pale
    var body: some View {
        let c = Calendar.current, m = MonthDays.of(minute.now, c), names = MonthDays.names(c), rows = max(1, (m.days.count + 6) / 7)
        // Some months touch six weeks.
        let tall = min(20.5, 120 / CGFloat(rows + 1))
        VStack(alignment: .leading, spacing: 0) {
            Text(MonthDays.month(minute.now)).font(Letters.face(12, .semibold)).foregroundStyle(Hue.pink).lineLimit(1).frame(height: 16).padding(.leading, 5)
            Spacer(minLength: 2)
            HStack(spacing: 0) { ForEach(names.indices, id: \.self) { i in Text(names[i]).font(Letters.face(11)).foregroundStyle(pale).frame(maxWidth: .infinity).frame(height: tall) } }
            ForEach(0..<rows, id: \.self) { r in
                HStack(spacing: 0) { ForEach(0..<7, id: \.self) { i in day(r * 7 + i < m.days.count ? m.days[r * 7 + i] : nil, m.today, tall) } }
            }
        }.padding(.vertical, -4).accessibilityElement(children: .ignore).accessibilityLabel(Words.weekday(minute.now) + ", " + Words.day(minute.now))
    }
    private func day(_ n: Int?, _ today: Int, _ tall: CGFloat) -> some View {
        Text(n.map { "\($0)" } ?? "").font(Letters.face(11, n == today ? .bold : .medium)).monospacedDigit().lineLimit(1).fixedSize().frame(maxWidth: .infinity).frame(height: tall)
            .background { if n == today { Circle().fill(Hue.rose).frame(width: tall, height: tall) } }
    }
}
private struct EventsWidget: View {
    var size: WidgetSize
    @ObservedObject var minute: WidgetMinute
    @ObservedObject private var agenda = Agenda.shared
    @Environment(\.style) private var style
    @Environment(\.pale) private var pale
    init(size: WidgetSize, minute: WidgetMinute) { self.size = size; self.minute = minute }
    private static let bars = [Hue.blue, Hue.pink, Hue.green]
    var body: some View {
        let now = minute.now, list = Array(agenda.list.filter { $0.end > now }.prefix(size == .wide ? 3 : 2))
        HStack(spacing: 18) {
            VStack(alignment: .leading, spacing: 0) {
                Text(Words.weekday(now)).font(Letters.face(12, .semibold)).foregroundStyle(Hue.pink).lineLimit(1).minimumScaleFactor(0.75).frame(height: 16)
                Text("\(Calendar.current.component(.day, from: now))").font(Letters.face(42, .medium)).tracking(-1.3).monospacedDigit().rolls(Calendar.current.component(.day, from: now)).frame(height: 46)
                Spacer(minLength: 0)
            }.frame(width: 76, alignment: .leading)
            Group {
                if list.isEmpty { none } else {
                    VStack(alignment: .leading, spacing: 9) { ForEach(Array(list.enumerated()), id: \.element.id) { i, m in row(m, Self.bars[i % 3], now) } }.frame(maxHeight: .infinity, alignment: .top)
                }
            }.frame(maxWidth: .infinity, alignment: .leading)
        }.frame(maxHeight: .infinity).animation(.open, value: list.map(\.id))
    }
    private var none: some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(agenda.connected ? "Nothing coming up" : "No calendar yet").font(Letters.face(13, .semibold)).frame(height: 17)
            Text(agenda.connected ? "The next seven days are free." : "Connect one in the notch.").font(Letters.face(11.5)).foregroundStyle(pale).lineLimit(2)
        }.frame(maxHeight: .infinity, alignment: .center)
    }
    private func row(_ m: Meeting, _ c: Color, _ now: Date) -> some View {
        HStack(spacing: 10) {
            Capsule().fill(c).frame(width: 3.5, height: 30)
            VStack(alignment: .leading, spacing: 0) {
                Text(m.title).font(Letters.face(13, .semibold)).frame(height: 17)
                Text(m.start <= now ? "Until " + Words.time(m.end, style) : m.when(now)).font(Letters.face(11.5)).foregroundStyle(pale).frame(height: 15)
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
    private func tint(_ c: WidgetCell) -> Color { c.low ? Hue.orange : Hue.green }
    private func ring(_ c: WidgetCell, _ side: CGFloat) -> some View {
        ZStack {
            Ring(part: Double(c.percent) / 100, tint: tint(c), line: side * 0.1)
            Image(systemName: c.symbol).font(.system(size: side * 0.32, weight: .medium))
        }.frame(width: side, height: side).overlay(alignment: .top) { if c.charging { Image(systemName: "bolt.fill").font(.system(size: side * 0.2)).shadow(color: .black.opacity(0.6), radius: 2).offset(y: -side * 0.06) } }
            .help("\(c.name) \(c.percent)%").accessibilityElement(children: .ignore).accessibilityLabel("\(c.name), \(c.percent) percent")
    }
    private func one(_ c: WidgetCell) -> some View {
        VStack(spacing: 10) { ring(c, 98); Text("\(c.percent)%").font(Letters.face(18, .semibold)).monospacedDigit().rolls(c.percent).frame(height: 23) }
    }
    private func four(_ l: [WidgetCell]) -> some View {
        VStack(spacing: 14) { ForEach(0..<2, id: \.self) { r in HStack(spacing: 12) { ForEach(0..<2, id: \.self) { i in place(l, r * 2 + i) } } } }
    }
    @ViewBuilder private func place(_ l: [WidgetCell], _ i: Int) -> some View {
        if i < l.count { ring(l[i], 56) } else { Circle().inset(by: 2.8).stroke(.white.opacity(0.1), lineWidth: 5.6).frame(width: 56, height: 56) }
    }
    private func row(_ l: [WidgetCell]) -> some View {
        HStack(spacing: 0) {
            ForEach(l) { c in VStack(spacing: 8) { ring(c, 60); Text("\(c.percent)%").font(Letters.face(13, .semibold)).monospacedDigit().rolls(c.percent).frame(height: 17) }.frame(maxWidth: .infinity) }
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
            Text(t.title).font(Letters.face(13, .semibold)).frame(height: 17)
            Text(t.artist).font(Letters.face(11.5)).foregroundStyle(pale).frame(height: 15)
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
    var size: WidgetSize
    @ObservedObject var source: WidgetHealth
    @Environment(\.pale) private var pale
    private struct Meter: Identifiable { var id: String, short: String, value: Int?, tint: Color }
    private var all: [Meter] {
        let h = source.health
        return [Meter(id: "Processor", short: "Processor", value: h.cpu, tint: Hue.blue), Meter(id: "Memory", short: "Memory", value: h.memory, tint: Hue.violet), Meter(id: "Graphics", short: "Graphics", value: h.gpu, tint: Hue.green), Meter(id: "Drive", short: "Drive", value: h.disk, tint: Hue.amber)]
    }
    private func says(_ v: Int?) -> String { v.map { "\($0)%" } ?? "\u{2013}" }
    var body: some View {
        if size == .small { VStack(spacing: 11) { ForEach(all) { bar($0) } }.frame(maxHeight: .infinity) }
        else { HStack(spacing: 0) { ForEach(all) { ring($0) } }.frame(maxHeight: .infinity) }
    }
    private func bar(_ m: Meter) -> some View {
        VStack(spacing: 4) {
            HStack(spacing: 4) {
                Text(m.short).font(Letters.face(11.5)).foregroundStyle(pale)
                Spacer(minLength: 0)
                Text(says(m.value)).font(Letters.face(11.5, .semibold)).monospacedDigit().rolls(m.value)
            }.lineLimit(1).frame(height: 15)
            GeometryReader { g in
                ZStack(alignment: .leading) { Capsule().fill(.white.opacity(0.16)); Capsule().fill((m.value ?? 0) >= 90 ? Hue.orange : m.tint).frame(width: wide(m.value, g.size.width)) }.animation(.open, value: m.value)
            }.frame(height: 6)
        }.accessibilityElement(children: .combine)
    }
    private func wide(_ v: Int?, _ all: CGFloat) -> CGFloat { guard let v, v > 0 else { return 0 }; return max(6, all * CGFloat(min(100, v)) / 100) }
    private func ring(_ m: Meter) -> some View {
        VStack(spacing: 8) {
            ZStack {
                Ring(part: Double(m.value ?? 0) / 100, tint: (m.value ?? 0) >= 90 ? Hue.orange : m.tint, line: 6)
                Text(m.value.map { "\($0)" } ?? "\u{2013}").font(Letters.face(16, .semibold)).monospacedDigit().rolls(m.value)
            }.frame(width: 60, height: 60)
            Text(m.short).font(Letters.face(11.5)).foregroundStyle(pale).lineLimit(1).frame(height: 15)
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
    var size: WidgetSize
    @ObservedObject var note: Note
    @Environment(\.pale) private var pale
    var body: some View {
        // Only as much as could ever fit.
        let t = String(note.text.prefix(700)).trimmingCharacters(in: .whitespacesAndNewlines)
        VStack(alignment: .leading, spacing: 7) {
            Caption(text: "Note", tint: Hue.amber)
            Text(t.isEmpty ? "Write something down in the notch. It shows up here." : t).font(Letters.face(13)).foregroundStyle(t.isEmpty ? pale : .white).lineSpacing(1.5).truncationMode(.tail).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        }
    }
}

private struct TodoWidget: View {
    var size: WidgetSize
    @ObservedObject var reminders: Reminders
    @ObservedObject var minute: WidgetMinute
    @State private var ticked: Set<UUID> = []
    @Environment(\.pale) private var pale
    private var most: Int { size == .flat ? 2 : size == .wide ? 3 : 4 }
    var body: some View {
        let l = reminders.list
        VStack(alignment: .leading, spacing: 0) {
            HStack { Caption(text: "To do", tint: Hue.amber); Spacer(minLength: 0); UndoWord(.reminders); if !l.isEmpty { Text("\(l.count)").font(Letters.face(13, .semibold)).monospacedDigit().foregroundStyle(pale).rolls(l.count) } }.frame(height: 17)
            if l.isEmpty { none } else { VStack(alignment: .leading, spacing: 10) { ForEach(l.prefix(most)) { row($0).transition(.row) } }.padding(.top, 12); Spacer(minLength: 0) }
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading).gaps(l.map(\.id))
    }
    private var none: some View {
        Text(size == .small ? "All done" : "All done. Add something in the notch.").font(Letters.face(13)).foregroundStyle(pale).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
    }
    private func row(_ r: Reminder) -> some View {
        let done = ticked.contains(r.id), late = r.at <= minute.now
        return HStack(spacing: 10) {
            Button { tick(r) } label: {
                ZStack { Circle().strokeBorder(.white.opacity(0.56), lineWidth: 1.5); if done { Circle().fill(Hue.green); Tick().stroke(.black, style: StrokeStyle(lineWidth: 2, lineCap: .round, lineJoin: .round)).padding(1) } }.frame(width: 18, height: 18).contentShape(Rectangle().inset(by: -5))
            }.buttonStyle(Press()).accessibilityLabel("Done: " + r.text)
            Text(r.text).font(Letters.face(13.5, .medium)).lineLimit(1).opacity(done ? 0.5 : 1)
            Spacer(minLength: 0)
            if size != .small { Text(r.when(minute.now)).font(Letters.face(11.5)).foregroundStyle(late ? Hue.amber : pale).lineLimit(1).fixedSize() }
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
            Text(size == .small ? "\(n) min" : "\(n)").font(Letters.face(size == .small ? 13 : 18, .semibold)).monospacedDigit().frame(maxWidth: .infinity, maxHeight: .infinity).background(RoundedRectangle(cornerRadius: size == .small ? 16 : 20, style: .continuous).fill(.white.opacity(0.13)))
        }.buttonStyle(Press()).accessibilityLabel("\(n) minutes")
    }
    private var idle: some View {
        VStack(alignment: .leading, spacing: 11) {
            HStack { Caption(text: "Timer", tint: Hue.orange); Spacer(minLength: 0); if size == .flat { Text("Minutes").font(Letters.face(11.5)).foregroundStyle(pale) } }.frame(height: 17)
            if size == .small { VStack(spacing: 7) { ForEach(Self.choices, id: \.self) { pill($0) } } } else { HStack(spacing: 10) { ForEach(Self.choices, id: \.self) { pill($0) } } }
        }
    }
    /// It only counts while it runs and someone can see it.
    @ViewBuilder private var going: some View {
        if live, timer.held == nil { TimelineView(.periodic(from: .now, by: 1)) { t in face(timer.left(t.date)) } } else { face(timer.left()) }
    }
    @ViewBuilder private func face(_ left: Double) -> some View {
        if size == .small { VStack(spacing: 10) { ring(left, 98); buttons } } else { HStack(spacing: 18) { ring(left, 92); VStack(alignment: .leading, spacing: 8) { Caption(text: timer.held == nil ? "Timer" : "Paused", tint: Hue.orange); buttons }; Spacer(minLength: 0) } }
    }
    private func ring(_ left: Double, _ side: CGFloat) -> some View {
        let t = Countdown.text(left)
        return ZStack {
            Ring(part: timer.total > 0 ? left / timer.total : 0, tint: Hue.orange, line: 7)
            Text(t).font(Letters.face(21, .semibold)).monospacedDigit().tracking(-0.4).lineLimit(1).minimumScaleFactor(0.6).rolls(t).padding(.horizontal, 14)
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

// MARK: In the notch

/// The small ones on the Desktop page. One is dragged onto the desktop, or a click puts it at the next free place.
struct WidgetStrip: View {
    var state: NotchState
    @ObservedObject private var keeper = WidgetKeeper.shared
    @ObservedObject private var weather = Weather.shared
    @State private var over: WidgetKind?
    static let height: CGFloat = 186
    private static let wide: CGFloat = 428, tall: CGFloat = 60
    init(state: NotchState) { self.state = state }

    var body: some View {
        let all = WidgetKind.allCases, half = (all.count + 1) / 2
        VStack(spacing: 8) {
            row(Array(all.prefix(half))); row(Array(all.dropFirst(half)))
            Text(keeper.list.count >= WidgetKeeper.most ? "That's as many as there can be" : "Drag one onto your desktop").font(Letters.face(11.5)).foregroundStyle(Color.dim).frame(height: 14)
        }.frame(width: Self.wide, height: Self.height).coordinateSpace(name: "strip")
    }
    private func row(_ l: [WidgetKind]) -> some View { HStack(spacing: 8) { ForEach(l) { item($0) } } }
    private func item(_ k: WidgetKind) -> some View {
        let here = keeper.list.contains { $0.kind == k }
        return Button { put(k) } label: {
            VStack(spacing: 3) {
                WidgetHint(kind: k, style: state.style, weather: weather).frame(maxWidth: .infinity).frame(height: Self.tall).modifier(Plate(corner: 18))
                    .overlay { RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(.white.opacity(here ? 0.82 : 0), lineWidth: 1.5) }.animation(.small, value: here)
                Text(k.name).font(Letters.face(11, .medium)).foregroundStyle(.white.opacity(over == k ? 1 : 0.77)).lineLimit(1).frame(height: 14)
            }.contentShape(Rectangle())
        }.buttonStyle(Press()).onHover { h in if h { over = k } else if over == k { over = nil } }
            .highPriorityGesture(DragGesture(minimumDistance: 4, coordinateSpace: .named("strip")).onChanged { d in WidgetKeeper.shared.pull(k, from: home(d.location)) })
            .help("Click to put it on your desktop, or drag it there").accessibilityHint("Puts it on your desktop")
    }
    private func put(_ k: WidgetKind) { if keeper.add(k) { state.did("\(k.name) is on your desktop") } else { state.did("There's no room for it", bad: true) } }
    /// Where the page is on the screen, worked out from the pointer, which is known in both.
    private func home(_ p: CGPoint) -> CGRect {
        let m = NSEvent.mouseLocation, s = state.scale
        let top = m.y + p.y * s + 100 * s, low = m.y - (Self.height - p.y) * s - 20 * s
        return CGRect(x: m.x - p.x * s - 20 * s, y: low, width: (Self.wide + 40) * s, height: top - low)
    }
}

/// A widget in very small, only to tell which one it is.
private struct WidgetHint: View {
    var kind: WidgetKind, style: Style
    @ObservedObject var weather: Weather
    private func sign(_ s: String, _ c: Color) -> some View { Image(systemName: s).font(.system(size: 22, weight: .medium)).foregroundStyle(c) }
    private func line(_ part: CGFloat, _ c: Color) -> some View { Capsule().fill(.white.opacity(0.16)).frame(width: 46, height: 5).overlay(alignment: .leading) { Capsule().fill(c).frame(width: 46 * part) } }
    var body: some View {
        switch kind {
        case .clock: Text(Words.time(Date(), style)).font(Letters.face(21, .semibold)).monospacedDigit().tracking(-0.6).lineLimit(1).minimumScaleFactor(0.7).padding(.horizontal, 8)
        case .weather:
            VStack(spacing: 1) { if let w = weather.now { Text(weather.degrees(w.degrees)).font(Letters.face(18, .semibold)); PlainSky(sky: w.sky, size: 15) } else { sign("cloud.sun", .white) } }
        case .calendar:
            VStack(spacing: 0) { Text(Words.date(Date(), 1).prefix(3)).font(Letters.face(11, .semibold)).foregroundStyle(Hue.pink); Text("\(Calendar.current.component(.day, from: Date()))").font(Letters.face(22, .semibold)).monospacedDigit() }
        case .batteries: Ring(part: 0.8, tint: Hue.green, line: 5).frame(width: 36, height: 36)
        case .music: sign("music.note", Hue.violet)
        case .mac: VStack(spacing: 6) { line(0.62, Hue.blue); line(0.38, Hue.violet); line(0.5, Hue.green) }
        case .photo: sign("photo", Hue.blue)
        case .note: sign("note.text", Hue.amber)
        case .reminders: sign("checklist", Hue.amber)
        case .timer: sign("timer", Hue.orange)
        }
    }
}

/// What goes for all widgets: whether they can be moved, what they lie on, and a way to be rid of them.
struct WidgetOptions: View {
    @ObservedObject private var keeper = WidgetKeeper.shared
    @Environment(\.style) private var style
    @State private var sure = false
    static let height: CGFloat = 82
    /// In the settings, as rows like all the others there.
    var rows = false
    init(rows: Bool = false) { self.rows = rows }

    var body: some View {
        if rows { listed } else { small }
    }
    private var listed: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                VStack(alignment: .leading, spacing: 1) { Text("Lock widgets").font(.system(size: 13, weight: .semibold)); Text("They stay where they are").font(.system(size: 11)).foregroundStyle(Color.dim) }
                Spacer(minLength: 0)
                Toggle("Lock widgets", isOn: Binding(get: { keeper.locked }, set: { keeper.lock($0) })).toggleStyle(GreenSwitch()).labelsHidden()
            }.frame(height: 48)
            Rectangle().fill(.white.opacity(0.07)).frame(height: 1)
            HStack(spacing: 5) {
                Text("Surface").font(.system(size: 13, weight: .semibold))
                Spacer(minLength: 0)
                Chip("Same as the notch", on: keeper.surface == nil) { keeper.lay(on: nil) }.padding(.trailing, 6)
                ForEach(Surface.allCases) { swatch($0) }
            }.frame(height: 48)
            if !keeper.list.isEmpty {
                Rectangle().fill(.white.opacity(0.07)).frame(height: 1)
                HStack(spacing: 10) {
                    Text("On your desktop").font(.system(size: 13, weight: .semibold))
                    Spacer(minLength: 0); UndoWord(.widgets)
                    Chip(sure ? "Remove all \(keeper.list.count)?" : "Remove all") { if sure { keeper.removeAll(); sure = false } else { ask() } }
                }.frame(height: 48)
            }
        }.padding(.horizontal, 16).modifier(Plate(corner: 18)).animation(.small, value: keeper.list.isEmpty)
    }
    private var small: some View {
        VStack(spacing: 10) {
            HStack(spacing: 10) {
                Text("Lock widgets").font(Letters.face(13, .medium)).lineLimit(1)
                Toggle("Lock widgets", isOn: Binding(get: { keeper.locked }, set: { keeper.lock($0) })).toggleStyle(Switch()).labelsHidden()
                Spacer(minLength: 0)
                UndoWord(.widgets)
                if !keeper.list.isEmpty { Chip(sure ? "Remove all \(keeper.list.count)?" : "Remove all") { if sure { keeper.removeAll(); sure = false } else { ask() } }.transition(.blurReplace) }
            }.frame(height: 30)
            HStack(spacing: 5) {
                Chip("Same as the notch", on: keeper.surface == nil) { keeper.lay(on: nil) }
                Spacer(minLength: 0)
                ForEach(Surface.allCases) { swatch($0) }
            }.frame(height: 42)
        }.animation(.small, value: keeper.list.isEmpty)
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
        case .gradient: LinearGradient(colors: style.lights, startPoint: .leading, endPoint: .trailing)
        case .music: ZStack { LinearGradient(colors: [Surface.rgb(0xE0653A), Surface.rgb(0xA53A78)], startPoint: .leading, endPoint: .trailing); Image(systemName: "music.note").font(.system(size: 12, weight: .semibold)).foregroundStyle(.white) }
        }
    }
}

/// The page Widgets in the settings: all of them to click on, and what goes for all.
struct WidgetPicks: View {
    var state: NotchState
    @ObservedObject private var keeper = WidgetKeeper.shared
    @ObservedObject private var weather = Weather.shared
    var body: some View {
        VStack(alignment: .leading, spacing: 22) {
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 18), count: 5), spacing: 16) {
                ForEach(WidgetKind.allCases) { k in
                    let here = keeper.list.contains { $0.kind == k }
                    Button { if !keeper.add(k) { SettingsWindow.shared.model.say("There's no room for it", bad: true) } } label: {
                        VStack(spacing: 7) {
                            WidgetHint(kind: k, style: state.style, weather: weather).frame(maxWidth: .infinity).frame(height: 78).modifier(Plate(corner: 18))
                                .overlay { RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(.white.opacity(here ? 0.82 : 0), lineWidth: 1.5) }.animation(.small, value: here)
                            Text(k.name).font(.system(size: 12, weight: here ? .semibold : .medium)).foregroundStyle(.white.opacity(here ? 1 : 0.7)).lineLimit(1)
                        }.contentShape(Rectangle())
                    }.buttonStyle(Press()).help("Click to put it on your desktop")
                }
            }
            WidgetOptions(rows: true)
        }.padding(.top, 2)
    }
}
