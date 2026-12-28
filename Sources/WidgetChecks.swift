import AppKit
import SwiftUI

/// Tests for the widgets on the desktop, and pictures of all of them. Nothing here needs a mouse or a permission.
enum WidgetChecks {
    static func run(_ check: (Bool, String) -> Void) {
        grid(check); screens(check); saving(check); words(check); more(check); stocks(check); windows(check)
    }

    private static func box(_ x: CGFloat, _ y: CGFloat, _ s: WidgetSize = .small) -> CGRect { CGRect(origin: CGPoint(x: x, y: y), size: s.points) }

    private static func grid(_ check: (Bool, String) -> Void) {
        let area = CGSize(width: 1400, height: 840), a = box(0, 0)
        check(WidgetKind.allCases.allSatisfy { !$0.sizes.isEmpty && Set($0.sizes).count == $0.sizes.count }, "every widget has its sizes")
        check(WidgetSize.small.points.width * 2 + WidgetGrid.gap == WidgetSize.wide.points.width, "two small widgets are as wide as a wide one")
        check(WidgetGrid.land(box(37, 41), [], area) == box(32, 48), "a widget goes to the nearest step")
        check(WidgetGrid.land(box(-50, 9), [], area) == box(0, 0), "and to the edge, but never over it")
        check(WidgetGrid.land(box(1233, 655), [], area) == box(1240, 664), "at the right and below as well")
        check(WidgetGrid.land(box(170, 6), [a], area) == box(176, 0), "beside another one there's a gap of 16")
        check(WidgetGrid.land(box(206, 34), [a], area) == box(176, 0), "a near miss beside another lines up exactly")
        check(WidgetGrid.land(box(40, 100), [a], area).map { !WidgetGrid.clash($0, a) } == true, "on top of another one there's no room, so it goes beside it")
        check(WidgetGrid.clash(a, box(170, 0)) && !WidgetGrid.clash(a, box(176, 0)), "16 apart is far enough")
        var full: [CGRect] = [], count = 0
        while let r = WidgetGrid.free(box(0, 0), full, area), count < 200 { full.append(r); count += 1 }
        let screen = CGRect(origin: .zero, size: area)
        let apart = full.indices.allSatisfy { i in full.indices.allSatisfy { i == $0 || !WidgetGrid.clash(full[i], full[$0]) } }
        check(count >= 28 && count < 200 && apart && full.allSatisfy { screen.contains($0) }, "a full desktop takes no more: \(count)")
        check(WidgetGrid.free(box(0, 0, .wide), [], CGSize(width: 200, height: 200)) == nil, "nothing goes where it's too small")
    }

    private static func screens(_ check: (Bool, String) -> Void) {
        let big = (id: "big", area: CGSize(width: 1400, height: 840)), side = (id: "side", area: CGSize(width: 1000, height: 600))
        var one = DeskWidget(.clock), two = DeskWidget(.weather)
        one.screen = "big"; one.sit(box(0, 0), big.area); two.screen = "side"; two.sit(box(664, 440, .wide), side.area)
        check(two.right && two.low && two.x == 0 && two.y == 0, "a place counts from the nearest corner")
        let both = WidgetGrid.lay([one, two], [big, side]), alone = WidgetGrid.lay([two, one], [big])
        check(both[one.id] == WidgetSeat(screen: "big", rect: box(0, 0)) && both[two.id] == WidgetSeat(screen: "side", rect: box(664, 440, .wide)), "each widget is on its own screen")
        check(alone[two.id] == WidgetSeat(screen: "big", rect: box(1064, 680, .wide)) && alone[one.id]?.rect == box(0, 0), "one whose screen is gone moves to the main one")
        check(WidgetGrid.lay([one, two], [big, side])[two.id] == both[two.id], "and it finds back when the screen is there again")
        var three = DeskWidget(.batteries); three.screen = "gone"
        let guest = WidgetGrid.lay([three, one], [big])
        check(guest[one.id]?.rect == box(0, 0) && guest[three.id].map { !WidgetGrid.clash($0.rect, box(0, 0)) } == true, "a guest never takes the place of one that lives there")
        check(WidgetGrid.lay([one], []).isEmpty, "without a screen there's nothing to do")
        let f = CGRect(x: 0, y: 0, width: 1440, height: 900), none = NSEdgeInsets()
        let r = WidgetKeeper.room(f, CGRect(x: 0, y: 80, width: 1440, height: 795), notch: 0, none)
        check(r.minY == 96 && r.maxY == 854 && r.minX == 24 && r.maxX == 1416, "below the menu bar and above the Dock")
        check(WidgetKeeper.room(f, f, notch: 38, NSEdgeInsets(top: 0, left: 0, bottom: 92, right: 0)) == CGRect(x: 24, y: 108, width: 1392, height: 738), "also when both hide, and above our own dock")
        if let m = NSScreen.main { check(WidgetKeeper.name(m) != nil && WidgetKeeper.name(m) == WidgetKeeper.name(m), "a screen keeps its name") }
    }

    private static func saving(_ check: (Bool, String) -> Void) {
        let name = "widget-check-\(getpid())"
        guard let d = UserDefaults(suiteName: name) else { return check(false, "a place to save the widgets") }
        defer { d.removePersistentDomain(forName: name) }
        let k = WidgetKeeper(d)
        check(k.list.isEmpty && k.data == nil && !k.locked, "nothing is on the desktop at first")
        let id = UUID().uuidString
        k.data = Data(#"{"list":[{"id":"\#(id)","kind":"mac","size":"wide","right":true,"low":false,"screen":"x","x":0,"y":32,"photo":"../../secret"},{"id":"\#(id)","kind":"clock","size":"small","right":false,"low":false,"screen":"","x":0,"y":0},{"id":"\#(UUID().uuidString)","kind":"lava","size":"small"},7],"surface":3,"locked":true}"#.utf8)
        check(k.list.count == 1 && k.list.first?.kind == .mac && k.list.first?.size == .small, "takes from a look what it knows, once")
        check(k.list.first?.photo == nil, "and no file from anywhere else")
        check(k.surface == .liquid && k.locked, "with its surface and the lock")
        let again = WidgetKeeper(d)
        check(again.list == k.list && again.surface == .liquid && again.locked, "it's all there after a restart")
        if let w = k.list.first {
            k.erase(w.id); check(k.list.count == 1, "a locked widget can't be removed from the desktop")
            k.remove(w.id); k.removeAll(); check(k.list == [w], "nor from anywhere else")
            k.data = nil; check(k.list == [w] && k.locked, "an empty look leaves it, and locked")
            k.hold([], nil, false); check(k.list == [w] && !k.locked, "a step back unlocks without taking it")
            k.lock(true)
            var on = Desk(); on.on = true
            check(DeskKeeper.allowed(Desk(), after: on, locked: true).on && !DeskKeeper.allowed(Desk(), after: on, locked: false).on && DeskKeeper.allowed(on, after: Desk(), locked: true).on, "a locked clock stays on, and one that's off can be switched on")
            k.lock(false); k.erase(w.id); check(k.list.isEmpty, "an unlocked one can")
            Undo.shared.back(.widgets); check(k.list == [w], "and Undo brings it back"); Undo.shared.drop(.widgets)
        }
        check(PickPanel.erases(51) && PickPanel.erases(117) && !PickPanel.erases(53) && !PickPanel.erases(36), "Delete and Backspace remove, no other key")
        if let w = k.list.first { k.change(w.id) { $0.size = .flat; $0.surface = .black }; check(k.list.first?.size == .flat && k.ground(k.list[0]) == .black, "one can have its own surface") }
        k.lay(on: .graphite); check(k.list.first.map { k.ground($0) } == .graphite, "until all of them get the same")
        let look = k.data; k.removeAll(); check(k.list.isEmpty && WidgetKeeper(d).list.isEmpty, "all removed")
        k.data = look; check(k.list.count == 1 && k.list.first?.size == .flat, "a look brings them back"); k.data = Data("no".utf8); check(k.list.isEmpty, "nonsense is an empty desktop")
    }

    private static func words(_ check: (Bool, String) -> Void) {
        var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: "UTC") ?? .current; c.firstWeekday = 1; c.locale = Locale(identifier: "en_US")
        let at = Date(timeIntervalSince1970: 1_798_243_200), sunday = MonthDays.of(at, c)
        check(sunday.days.count == 33 && sunday.days[1] == nil && sunday.days[2] == 1 && sunday.today == 26, "December 2026 begins on a Tuesday")
        c.firstWeekday = 2; check(MonthDays.of(at, c).days.firstIndex(of: 1) == 1 && MonthDays.names(c).first == "M" && MonthDays.names(c).count == 7, "weeks may begin on Monday")
        let l = WidgetCell.all(Power(percent: 14, charging: true, plugged: true), [Gadget(id: "1", name: "Buds", kind: "Headphones", battery: 12), Gadget(id: "2", name: "Keys", kind: "Keyboard", battery: nil)])
        check(l.map(\.id) == ["mac", "1"] && !l[0].low && l[1].low, "batteries of what tells about them, and which are low")
    }

    private static func more(_ check: (Bool, String) -> Void) {
        check(WidgetKind.allCases.allSatisfy { $0.sizes.contains(.small) && ($0.sizes.contains(.flat) || $0.sizes.contains(.wide)) }, "every widget has a small and a full size")
        var old = DeskWidget(.clock); old.face = 3
        check(old.sound.face == nil && old.clockFace == .date, "a clock in words gets the usual face")
        check(WidgetGallery.found("tim minutes", .all).contains(.timer) && WidgetGallery.found("", .mac).allSatisfy { $0.shelf == .mac } && WidgetGallery.found("zzz", .all).isEmpty, "the library is searched and sorted")
        check(WidgetKeeper.needs([.clock, .date]).isEmpty && WidgetKeeper.needs([.network]) == [.net] && WidgetKeeper.needs([.disk]) == [.disk], "only what's shown is measured")
        var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: "UTC") ?? .current
        check(DayGone.part(Date(timeIntervalSince1970: 1_798_243_200), c) == 0 && DayGone.part(Date(timeIntervalSince1970: 1_798_243_200 + 43_200), c) == 0.5, "how much of the day is gone")
        let k = WidgetKeeper(nil)
        k.lay(on: .black); k.lay(on: .graphite)
        check(k.changed && k.surface == .graphite, "changes can be taken back")
        k.back(); check(k.surface == .black, "one at a time")
        k.lay(on: .graphite); k.reset(); check(k.surface == nil && !k.changed, "or all of them")
    }

    private static func stocks(_ check: (Bool, String) -> Void) {
        func json(_ s: String) -> Data { Data(s.utf8) }
        let day = Stocks.readSeries(json(#"{"meta":{"symbol":"AAPL","exchange_timezone":"America/New_York"},"values":[{"datetime":"2026-12-24 09:45:00","close":"110.0"},{"datetime":"2026-12-24 09:30:00","close":"105.0"},{"datetime":"2026-12-23 15:45:00","close":"100.0"}],"status":"ok"}"#), month: false, at: Date())
        check(day?.points == [105, 110] && day?.price == 110 && day?.before == 100 && day?.day == "2026-12-24" && day?.zone == "America/New_York", "a day of prices is read, oldest first")
        let month = Stocks.readSeries(json(#"{"values":[{"datetime":"2026-12-24","close":"21"},{"datetime":"2026-12-23","close":"20"},{"datetime":"2026-11-27","close":"18"}]}"#), month: true, at: Date())
        check(month?.points == [18, 20, 21] && month?.before == 20 && Stocks.readSeries(json("no"), month: true, at: Date()) == nil, "and a month of them")
        check(Stocks.readQuote(json(#"{"symbol":"AAPL","datetime":"2026-12-24","close":"110","previous_close":"99.5"}"#)) == Stocks.Before(day: "2026-12-24", value: 99.5), "the close of the day before")
        let found = Stocks.readSearch(json(#"{"data":[{"symbol":"AAPL","instrument_name":"Apple Inc","exchange":"VSE","country":"Austria"},{"symbol":"AAPL","instrument_name":"Apple Inc","exchange":"NASDAQ","country":"United States"}],"status":"ok"}"#))
        check(found.map(\.id) == ["AAPL", "AAPL:VSE"] && found.first?.name == "Apple Inc", "a search, with those of the United States first")
        check(Stocks.fault(json(#"{"code":401,"message":"bad key","status":"error"}"#), status: 200) == .key
              && Stocks.fault(json(#"{"code":429,"message":"You have run out of API credits for the current minute.","status":"error"}"#), status: 429) == .minute
              && Stocks.fault(json(#"{"code":429,"message":"You have run out of API credits for the day.","status":"error"}"#), status: 429) == .day
              && Stocks.fault(json(#"{"code":404,"message":"symbol not found","status":"error"}"#), status: 200) == .symbol
              && Stocks.fault(json(#"{"status":"ok"}"#), status: 200) == nil, "what went wrong is told apart")
        var w = DeskWidget(.stocks, .flat)
        w.stocks = (0..<8).map { StockPick(symbol: "S\($0)", name: "", exchange: "NYSE") } + [StockPick(symbol: "no good&apikey=", name: "", exchange: "")]
        check(w.sound.stocks?.count == Stocks.most, "six stocks at most, and only real symbols")
        var one = w.sound; one.size = .small
        check(Stocks.wants([one]).map(\.asked) == ["S0"] && Stocks.wants([w.sound]).count == 6 && Stocks.wants([DeskWidget(.clock)]).isEmpty, "only what's shown is asked for")
        check(Stocks.every(6) * 800 >= 6 * 86_400 && Stocks.every(30) * Double(Stocks.perDay) >= 30 * 86_400, "a day's credits are enough")
        check(Stocks.change(5.214) == "+5.21%" && Stocks.change(-0.5) == "\u{2212}0.50%", "a change in words")
    }

    private static func windows(_ check: (Bool, String) -> Void) {
        guard let m = NSScreen.main else { return }
        let s = NotchState(), feed = WidgetFeed(s), k = WidgetKeeper(nil), a = WidgetKeeper.area(m), z = WidgetSize.wide.points
        let f = CGRect(x: a.minX, y: a.maxY - z.height, width: z.width, height: z.height), p = WidgetPanel(DeskWidget(.clock, .wide), k, feed, f)
        p.orderFrontRegardless(); RunLoop.main.run(until: Date().addingTimeInterval(0.4))
        check(p.frame == f && p.contentView?.frame.size == z, "a widget's window is as large as the widget: \(Int(p.frame.width)) by \(Int(p.frame.height))")
        check(p.level.rawValue < NSWindow.Level.normal.rawValue && p.level.rawValue > Int(CGWindowLevelForKey(.desktopIconWindow)) && !p.ignoresMouseEvents && p.canBecomeKey && !p.selected, "under every window, and it takes clicks")
        k.lock(true); p.pick(); check(!p.canBecomeKey && !p.selected, "a locked one can't be selected")
        p.orderOut(nil)
    }

    // MARK: Pictures

    private static func save(_ v: some View, _ path: String) {
        guard let c = MainActor.assumeIsolated({ () -> CGImage? in let r = ImageRenderer(content: v); r.scale = 2; return r.cgImage }) else { print("no picture for \(path)"); return }
        try? NSBitmapImageRep(cgImage: c).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: path))
    }
    private struct Sheet: View {
        var feed: WidgetFeed, surface: Surface, photo: String?, style: Style
        private func one(_ k: WidgetKind, _ s: WidgetSize) -> some View {
            var w = DeskWidget(k, s); w.photo = photo
            return WidgetPlate(widget: w, surface: surface, feed: feed).frame(width: s.points.width, height: s.points.height)
        }
        var body: some View {
            VStack(alignment: .leading, spacing: 16) {
                ForEach(WidgetSize.allCases) { s in
                    LazyVGrid(columns: Array(repeating: GridItem(.fixed(s.points.width), spacing: 16), count: s == .small ? 10 : 5), alignment: .leading, spacing: 16) {
                        ForEach(WidgetKind.allCases.filter { $0.sizes.contains(s) }) { one($0, s) }
                    }
                }
            }.padding(30).frame(width: 1830, alignment: .leading)
                .background { if let c = Scenery.all.first?.small() { Image(decorative: c, scale: 1).resizable().scaledToFill() } else { Color.indigo } }.clipped()
                .environment(\.style, style).environment(\.colorScheme, .dark)
        }
    }
    private struct Notch: View {
        var state: NotchState
        var body: some View { VStack(spacing: 24) { DesktopMap(); WidgetGallery(state: state); WidgetOptions() }.frame(width: 704).padding(20).background(Color.black).foregroundStyle(.white).environment(\.style, state.style).environment(\.colorScheme, .dark) }
    }
    /// Every widget in every size, full and empty, on all surfaces, and what's in the notch. Changes the pretend data of `s`.
    static func pictures(_ out: String, _ s: NotchState) {
        let flat = Alive.flat; Alive.flat = true; defer { Alive.flat = flat }
        let feed = WidgetFeed(s), now = Date(), start = Calendar.current.startOfDay(for: now), weather = Weather.shared
        feed.minute.now = now
        func sheet(_ name: String, _ surface: Surface, _ photo: String? = nil) { save(Sheet(feed: feed, surface: surface, photo: photo, style: s.style), "\(out)/widgets-\(name).png") }

        s.battery.power = nil; s.monitor.pretend(Health(), []); s.music.track = nil; s.timer.stop(); s.reminders.pretend([]); s.note.text = ""; Agenda.shared.pretend([]); weather.pretend(nil, nil)
        sheet("empty", .graphite)

        var hours: [Forecast.Hour] = [], days: [Forecast.Day] = []
        for i in 1...8 { hours.append(Forecast.Hour(at: now.addingTimeInterval(Double(i) * 3600), degrees: Double(16 + i % 5), sky: Sky(code: i % 3), rain: 10)) }
        for i in 0..<5 { days.append(Forecast.Day(at: start.addingTimeInterval(Double(i) * 86_400 + 3600), low: 12, high: 21, sky: Sky(code: 2))) }
        weather.pretend(Spot(lat: 52.5, lon: 13.4, name: "Berlin", zone: nil), Forecast(degrees: 17, sky: Sky(code: 2), feels: 16, humidity: 60, wind: 9, hours: hours, days: days))
        s.battery.power = Power(percent: 82, charging: true, plugged: true)
        s.monitor.pretend(Health(), [Gadget(id: "1", name: "Buds", kind: "Headphones", battery: 80), Gadget(id: "2", name: "Phone", kind: "Phone", battery: 64), Gadget(id: "3", name: "Keys", kind: "Keyboard", battery: 18)])
        feed.health.pretend(Health(cpu: 23, gpu: 8, memory: 61, disk: 93, free: 212_000_000_000))
        s.music.cover = NSImage(size: NSSize(width: 200, height: 200), flipped: false) { r in NSGradient(starting: .systemOrange, ending: .systemPurple)?.draw(in: r, angle: -60); return true }
        s.music.tint = .orange; s.music.track = Track(title: "Paper Boats", artist: "Nora Lind", app: "", playing: true, length: 243, at: 91)
        func reminder(_ t: String, _ hours: Double) -> Reminder { Reminder(text: t, at: now.addingTimeInterval(hours * 3600 - 60)) }
        s.reminders.pretend([reminder("Finish the physics lab", 0), reminder("Call Anna", 1.5), reminder("Water the plants", 3), reminder("Send the letter that has been lying here for weeks", 30)])
        s.note.text = "Milk, bread, apples\nAsk about the tickets for Friday, and whether there are still seats together"
        func meeting(_ t: String, _ hours: Double, _ link: URL? = nil) -> Meeting { let at = now.addingTimeInterval(hours * 3600 - 600); return Meeting(title: t, start: at, end: at.addingTimeInterval(3600), link: link) }
        Agenda.shared.pretend([meeting("Physics review", 0), meeting("Lunch with Anna", 2, URL(string: "https://meet.google.com/a")), meeting("Football", 5)])
        s.timer.start(1500)
        let picture = Scenery.all.dropFirst(8).first.flatMap { Bundle.main.url(forResource: $0.id, withExtension: "webp", subdirectory: "walls") }.flatMap { WidgetPhotos.take($0) }
        for g in Surface.allCases { sheet("\(g)", g, picture) }
        s.timer.toggle(); s.music.track?.playing = false; sheet("paused", .black, picture); s.timer.stop()
        if let picture { try? FileManager.default.removeItem(at: WidgetPhotos.folder.appendingPathComponent(picture)) }
        save(Notch(state: s), "\(out)/widgets-notch.png")
    }
}
