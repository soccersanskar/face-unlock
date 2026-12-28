import SwiftUI

/// The library of widgets in the settings. A click puts one on the desktop, and it can be pulled there too.
struct WidgetGallery: View {
    let state: NotchState
    @ObservedObject private var keeper = WidgetKeeper.shared
    @State private var feed: WidgetFeed
    @State private var typed = ""
    @State private var shelf = 0
    /// The tiles come one after another.
    @State private var there = false
    init(state: NotchState) { self.state = state; _feed = State(initialValue: WidgetKeeper.shared.feed ?? WidgetFeed(state)) }

    /// Those on the shelf that have every typed word in their name or their line.
    static func found(_ typed: String, _ shelf: WidgetShelf, _ kinds: [WidgetKind] = WidgetKind.offered) -> [WidgetKind] {
        let want = typed.lowercased().split(separator: " ")
        return kinds.filter { k in
            let all = (k.name + " " + k.about).lowercased()
            return (shelf == .all || k.shelf == shelf) && want.allSatisfy { all.contains($0) }
        }
    }

    var body: some View {
        let list = Self.found(typed, WidgetShelf(rawValue: shelf) ?? .all)
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 8) {
                HStack(spacing: 7) {
                    Image(systemName: "magnifyingglass").font(.system(size: 12, weight: .semibold)).foregroundStyle(Color.dim)
                    TextField("", text: $typed, prompt: Text("Search widgets").foregroundColor(.white.opacity(0.4))).textFieldStyle(.plain).font(.system(size: 13)).accessibilityLabel("Search widgets")
                    if !typed.isEmpty { Button { typed = "" } label: { Image(systemName: "xmark.circle.fill").foregroundStyle(Color.dim) }.buttonStyle(Press()).accessibilityLabel("Clear the search") }
                }.padding(.horizontal, 11).frame(height: 30).background(Capsule().fill(.white.opacity(0.09)))
            }
            Segments(list: WidgetShelf.allCases.map(\.name), value: $shelf)
            if list.isEmpty { Text("No widget by that name").font(.system(size: 13)).foregroundStyle(Color.dim).frame(maxWidth: .infinity).frame(height: 80) }
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 14), count: 3), spacing: 14) {
                ForEach(Array(list.enumerated()), id: \.element) { i, k in
                    WidgetCard(kind: k, count: keeper.list.filter { $0.kind == k }.count, feed: feed) {
                        if keeper.add(k) { keeper.chosen = keeper.list.last?.id } else { SettingsWindow.shared.model.say("There's no room left on your desktop", bad: true) }
                    } pull: { keeper.pull(k, from: SettingsWindow.shared.window?.frame ?? .null) }
                    .opacity(there ? 1 : 0).scaleEffect(there ? 1 : 0.94)
                    .animation(.open.delay(Animation.flows ? Double(min(i, 14)) * 0.03 : 0), value: there)
                }
            }
        }
        .onAppear { feed.minute.now = Date(); keeper.peeks = true; there = true }.onDisappear { keeper.peeks = false; there = false }
    }
}
private struct WidgetCard: View {
    var kind: WidgetKind, count: Int, feed: WidgetFeed
    var add: () -> Void, pull: () -> Void
    @State private var over = false
    @State private var pulled = false
    private var size: WidgetSize { kind.sizes.contains(.flat) ? .flat : kind.sizes[0] }
    var body: some View {
        let z = size.points, k = min(190 / z.width, 108 / z.height)
        Button(action: add) {
            WidgetPlate(widget: DeskWidget(kind, size), surface: .graphite, feed: feed, live: false).frame(width: z.width, height: z.height)
                .scaleEffect(k).frame(width: z.width * k, height: z.height * k).allowsHitTesting(false)
                .scaleEffect(over ? 1.03 : 1).frame(maxWidth: .infinity).frame(height: 140)
                .overlay(alignment: .bottom) {
                    if over {
                        HStack(spacing: 6) { Image(systemName: "plus").font(.system(size: 10, weight: .bold)); Text(kind.name).font(.system(size: 12, weight: .semibold)).lineLimit(1) }
                            .foregroundStyle(.black).padding(.horizontal, 11).frame(height: 24).background(Capsule().fill(.white)).padding(.bottom, 8).transition(.opacity)
                    }
                }
                .overlay(alignment: .topTrailing) {
                    if count > 0 { Text("\(count)").font(.system(size: 11, weight: .bold)).monospacedDigit().frame(width: 20, height: 20).background(Circle().fill(.white.opacity(0.18))).padding(7).transition(.blurReplace) }
                }
                .background(Surface.rgb(0x1E1E23)).clipShape(RoundedRectangle(cornerRadius: 20, style: .continuous)).contentShape(Rectangle())
        }
        .buttonStyle(Press(tile: true)).onHover { h in withAnimation(.small) { over = h } }.animation(.small, value: count)
        .simultaneousGesture(DragGesture(minimumDistance: 10).onChanged { _ in if !pulled { pulled = true; pull() } }.onEnded { _ in pulled = false })
        .help(kind.about + ". Click to add it, or drag it onto your desktop.").accessibilityLabel(kind.name + ", " + kind.about).accessibilityHint("Adds it to the desktop")
    }
}

/// A small picture of every screen with what's on it. The widgets can be pushed around here, and the one that's clicked shows its choices.
struct DesktopMap: View {
    @ObservedObject private var keeper = WidgetKeeper.shared
    @ObservedObject private var desk = DeskKeeper.shared
    @ObservedObject private var modes = Modes.shared
    @StateObject private var behind = Behind()
    @State private var held: (id: UUID, by: CGSize)?
    init() {}

    private struct Board: Identifiable { var id: String, screen: CGRect, room: CGRect, at: CGRect; var k: CGFloat { at.width / screen.width } }
    private static let gap: CGFloat = 16, most: CGFloat = 270
    private func boards(_ wide: CGFloat) -> [Board] {
        let l = keeper.screens
        guard !l.isEmpty else { return [] }
        let each = (wide - Self.gap * CGFloat(l.count - 1)) / CGFloat(l.count)
        let sizes = l.map { s -> CGSize in let f = s.screen.frame, k = min(each / f.width, Self.most / f.height); return CGSize(width: f.width * k, height: f.height * k) }
        var x = (wide - sizes.map(\.width).reduce(0, +) - Self.gap * CGFloat(l.count - 1)) / 2, out: [Board] = []
        for (s, z) in zip(l, sizes) { out.append(Board(id: s.id, screen: s.screen.frame, room: keeper.area(s.screen), at: CGRect(origin: CGPoint(x: x, y: 0), size: z))); x += z.width + Self.gap }
        return out
    }
    /// Where a widget is in the picture. Places on the desktop count from the upper left corner of its room.
    private func place(_ r: CGRect, _ b: Board) -> CGRect {
        let left = b.room.minX - b.screen.minX, top = b.screen.maxY - b.room.maxY
        return CGRect(x: b.at.minX + (left + r.minX) * b.k, y: b.at.minY + (top + r.minY) * b.k, width: r.width * b.k, height: r.height * b.k)
    }
    private func real(_ r: CGRect, _ b: Board) -> CGRect {
        let left = b.room.minX - b.screen.minX, top = b.screen.maxY - b.room.maxY
        return CGRect(x: (r.minX - b.at.minX) / b.k - left, y: (r.minY - b.at.minY) / b.k - top, width: r.width / b.k, height: r.height / b.k)
    }

    var body: some View {
        VStack(spacing: 14) {
            GeometryReader { g in
                let all = boards(g.size.width), seats = keeper.seats
                ZStack(alignment: .topLeading) {
                    ForEach(Array(all.enumerated()), id: \.element.id) { i, b in board(b, i, all.count) }
                    ForEach(keeper.list) { w in if let s = seats[w.id], let b = all.first(where: { $0.id == s.screen }) { tile(w, place(s.rect, b), b, all) } }
                }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            }.frame(height: Self.most)
            if let w = keeper.list.first(where: { $0.id == keeper.chosen }) { WidgetChoices(w: w).id(w.id).transition(.opacity) }
            else { Text(!keeper.list.isEmpty ? "Drag them where you like. Click one for its size and surface." : desk.desk.on ? (keeper.locked ? "The desktop clock is on. Change it below." : "The desktop clock is on. Remove it here, or change it below.") : "Your desktop is empty. Click a widget below to add it.").font(.system(size: 12.5)).foregroundStyle(Color.dim).frame(height: 24).transition(.opacity) }
            onIt
        }.animation(.open, value: keeper.chosen)
    }
    /// Everything that's on the desktop, each with its own Remove.
    @ViewBuilder private var onIt: some View {
        if !keeper.list.isEmpty || desk.desk.on {
            VStack(spacing: 0) {
                HStack(spacing: 10) {
                    Text("On your desktop").font(.system(size: 13.5, weight: .semibold)); Spacer(minLength: 0)
                    if keeper.locked { Text("Unlock to remove").font(.system(size: 11.5)).foregroundStyle(Color.dim) }
                    UndoWord(.widgets); Chip("Remove all") { removeEverything() }.disabled(keeper.locked).opacity(keeper.locked ? 0.4 : 1)
                }.frame(height: 40)
                if desk.desk.on { item("Desktop clock") { Undo.shared.keep(.widgets, desk.takeOff()) } }
                ForEach(keeper.list) { w in item(w.kind.name) { if keeper.chosen == w.id { keeper.chosen = nil }; keeper.remove(w.id) } }
            }.padding(.horizontal, 18).background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Surface.rgb(0x1E1E23)))
        } else { UndoWord(.widgets, alone: true) }
    }
    private func item(_ name: String, _ go: @escaping () -> Void) -> some View {
        HStack(spacing: 10) { Text(name).font(.system(size: 13)); Spacer(minLength: 0); Chip("Remove", "xmark", go: go).disabled(keeper.locked).opacity(keeper.locked ? 0.4 : 1) }.frame(height: 38)
    }
    private func removeEverything() {
        guard !keeper.locked else { return }
        keeper.chosen = nil
        let clock = desk.takeOff()
        if keeper.list.isEmpty { Undo.shared.keep(.widgets, clock) } else { keeper.removeAll(clock) }
    }
    private func board(_ b: Board, _ i: Int, _ count: Int) -> some View {
        let shape = RoundedRectangle(cornerRadius: 14, style: .continuous)
        return Color.black.overlay { if let p = behind.image { Image(decorative: p, scale: 1).resizable().scaledToFill() } else { LinearGradient(colors: [Surface.rgb(0x2B3350), Surface.rgb(0x54406A)], startPoint: .top, endPoint: .bottom) } }
            .overlay {
                if desk.desk.on, desk.desk.shown(count).contains(i) {
                    DeskClock(desk: desk.desk, now: desk.now, hours: modes.style.hours, above: desk.lines(1), below: desk.lines(2)).fixedSize().scaleEffect(b.k)
                        .position(x: b.at.width * desk.desk.x, y: b.at.height * desk.desk.y)
                }
            }
            .frame(width: b.at.width, height: b.at.height).clipShape(shape).overlay { shape.strokeBorder(.white.opacity(0.16), lineWidth: 1) }
            .contentShape(shape).onTapGesture { keeper.chosen = nil }.offset(x: b.at.minX, y: b.at.minY)
    }
    private func tile(_ w: DeskWidget, _ r: CGRect, _ b: Board, _ all: [Board]) -> some View {
        let z = w.points, on = keeper.chosen == w.id, by = held?.id == w.id ? held?.by ?? .zero : .zero, s = keeper.ground(w)
        return Group {
            if let f = keeper.feed { WidgetPlate(widget: w, surface: s.isGlass ? .graphite : s, feed: f, live: false).frame(width: z.width, height: z.height).scaleEffect(b.k).frame(width: r.width, height: r.height).opacity(s.isGlass ? 0.85 : 1) }
            else { RoundedRectangle(cornerRadius: 28 * b.k, style: .continuous).fill(Surface.rgb(0x26282D)) }
        }.allowsHitTesting(false).frame(width: r.width, height: r.height)
            .overlay { RoundedRectangle(cornerRadius: 28 * b.k + 2, style: .continuous).strokeBorder(.white.opacity(on ? 1 : 0), lineWidth: 1.8).padding(-2.5) }
            .opacity(w.off == true ? 0.35 : 1).shadow(color: .black.opacity(by == .zero ? 0 : 0.45), radius: 10, y: 5).scaleEffect(by == .zero ? 1 : 1.05)
            .contentShape(Rectangle()).onTapGesture { keeper.chosen = on ? nil : w.id }
            .gesture(DragGesture(minimumDistance: 4, coordinateSpace: .global)
                .onChanged { d in if held == nil { withAnimation(.small) { held = (w.id, d.translation) } } else { held = (w.id, d.translation) } }
                .onEnded { d in
                    let to = r.offsetBy(dx: d.translation.width, dy: d.translation.height), middle = CGPoint(x: to.midX, y: to.midY)
                    let b = all.first { $0.at.contains(middle) } ?? b
                    withAnimation(.open) {
                        held = nil
                        if !keeper.locked, let spot = keeper.land(w.id, CGRect(origin: real(CGRect(origin: to.origin, size: r.size), b).origin, size: z), on: b.id) { keeper.sit(w.id, spot, on: b.id) }
                    }
                })
            .offset(x: r.minX + by.width, y: r.minY + by.height).zIndex(by == .zero ? 0 : 1).animation(.open, value: r)
            .transition(.scale(scale: 0.8).combined(with: .opacity)).help(w.kind.name).accessibilityLabel(w.kind.name).accessibilityAddTraits(.isButton)
    }
}

/// What can be chosen for one widget.
private struct WidgetChoices: View {
    var w: DeskWidget
    @ObservedObject private var keeper = WidgetKeeper.shared
    @State private var name = ""
    @FocusState private var typing: Bool
    private var line: some View { Rectangle().fill(.white.opacity(0.07)).frame(height: 1) }
    private func row<C: View>(_ t: String, @ViewBuilder _ c: () -> C) -> some View { HStack(spacing: 8) { Text(t).font(.system(size: 13.5, weight: .medium)); Spacer(minLength: 0); c() }.frame(minHeight: 48) }
    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 8) {
                Text(w.kind.name).font(.system(size: 14, weight: .semibold)); Spacer(minLength: 0)
                if keeper.locked { Text("Unlock to remove").font(.system(size: 11.5)).foregroundStyle(Color.dim) }
                Chip("Remove") { let id = w.id; keeper.chosen = nil; keeper.remove(id) }.disabled(keeper.locked).opacity(keeper.locked ? 0.4 : 1)
            }.frame(height: 48)
            if w.kind.sizes.count > 1 {
                line; row("Size") { Segments(list: w.kind.sizes.map(\.name), value: Binding(get: { w.kind.sizes.firstIndex(of: w.size) ?? 0 }, set: { i in resize(w.kind.sizes[i]) })) }
            }
            line; row("On the desktop") {
                Toggle("On the desktop", isOn: Binding(get: { w.off != true }, set: { v in keeper.change(w.id) { $0.off = v ? nil : true } })).toggleStyle(GreenSwitch()).labelsHidden().disabled(keeper.locked && w.off != true).help(keeper.locked && w.off != true ? "Unlock to remove" : "")
            }
            if !w.kind.bare {
                line; row("Surface") {
                    Steps(list: ["Like the others"] + Surface.allCases.map(\.name), value: Binding(get: { w.surface.map { $0.rawValue + 1 } ?? 0 }, set: { v in keeper.change(w.id) { $0.surface = Surface(rawValue: v - 1); $0.back = nil } }))
                }
                line; row("Color") { Tones(none: "Surface", list: Tones.dark, value: w.back) { c in keeper.change(w.id) { $0.back = c } } }
            }
            line; row("Width") {
                Dimmer(value: part(w.points.width, \.width), live: false) { x in keeper.resize(w.id, to: CGSize(width: at(x, \.width), height: w.points.height)) }
                Text("\(Int(w.points.width))").font(.system(size: 13)).monospacedDigit().foregroundStyle(Color.dim).frame(width: 40, alignment: .trailing)
            }
            line; row("Height") {
                Dimmer(value: part(w.points.height, \.height), live: false) { x in keeper.resize(w.id, to: CGSize(width: w.points.width, height: at(x, \.height))) }
                Text("\(Int(w.points.height))").font(.system(size: 13)).monospacedDigit().foregroundStyle(Color.dim).frame(width: 40, alignment: .trailing)
            }
            if w.wide != nil || w.tall != nil { line; row("Own size") { Chip("Back to the usual one") { keeper.change(w.id) { $0.wide = nil; $0.tall = nil } } } }
            line; row("Font") { Steps(list: ["Like the notch"] + Letters.names, value: Binding(get: { w.font.map { $0 + 1 } ?? 0 }, set: { n in keeper.change(w.id) { $0.font = n == 0 ? nil : n - 1 } }), written: 1) }
            line; row("Accent") { Tones(none: "Usual", list: Tones.light, value: w.accent) { c in keeper.change(w.id) { $0.accent = c } } }
            line; row("Text") { Tones(none: "Usual", list: Tones.light, value: w.ink) { c in keeper.change(w.id) { $0.ink = c } } }
            line; row("Colors and font") { Chip("Use these for all widgets") { keeper.paint(like: w) } }
            if w.kind == .clock {
                line; row("Face") {
                    Steps(list: ClockFace.allCases.map(\.name), value: Binding(get: { ClockFace.allCases.firstIndex(of: w.clockFace) ?? 0 }, set: { n in keeper.change(w.id) { $0.face = n == 0 ? nil : ClockFace.allCases[n].rawValue } }))
                }
            }
            if w.kind == .world || (w.kind == .clock && w.clockFace == .cities) {
                line; row("Towns") {
                    let now = w.kind == .clock ? Array((w.zones ?? ClockFace.towns).prefix(2)) : w.zones ?? Towns.first
                    ForEach(now.indices, id: \.self) { i in
                        Menu(Towns.name(now[i])) { ForEach(Towns.all, id: \.self) { z in Button(Towns.name(z)) { keeper.change(w.id) { var l = now; l[i] = z; $0.zones = l } } } }.fixedSize()
                    }
                }
            }
            if w.kind == .days {
                line; row("What for") {
                    TextField("", text: $name, prompt: Text("Holidays, a birthday").foregroundColor(.white.opacity(0.4))).textFieldStyle(.plain).font(.system(size: 13)).focused($typing).padding(.horizontal, 11).frame(width: 220, height: 30)
                        .background(RoundedRectangle(cornerRadius: 10, style: .continuous).fill(.white.opacity(0.09)))
                        .onAppear { name = w.title ?? "" }.onSubmit { typing = false }.onChange(of: name) { _, n in keeper.change(w.id) { $0.title = n.isEmpty ? nil : String(n.prefix(40)) } }
                }
                line; row("When") { DatePicker("", selection: Binding(get: { w.day ?? Countdowns.newYear(Date()) }, set: { d in keeper.change(w.id) { $0.day = d } }), displayedComponents: .date).labelsHidden().datePickerStyle(.field) }
            }
            if w.kind == .stocks { line; StockChoices(w: w) }
            if w.kind == .photo { line; row("Picture") { Chip(w.photo == nil ? "Choose" : "Choose another") { keeper.pick(w.id) } } }
        }.padding(.horizontal, 18).background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Surface.rgb(0x1E1E23)))
    }
    /// A larger one may need another place.
    private func resize(_ s: WidgetSize) { keeper.change(w.id) { $0.size = s; $0.wide = nil; $0.tall = nil } }
    /// Between the smallest and the largest it may be, for the sliders.
    private func span(_ k: KeyPath<CGSize, CGFloat>) -> (CGFloat, CGFloat) { (w.bounded(.zero)[keyPath: k], w.bounded(CGSize(width: 9999, height: 9999))[keyPath: k]) }
    private func part(_ v: CGFloat, _ k: KeyPath<CGSize, CGFloat>) -> Double { let s = span(k); return Double((v - s.0) / max(1, s.1 - s.0)) }
    private func at(_ x: Double, _ k: KeyPath<CGSize, CGFloat>) -> CGFloat { let s = span(k); return (s.0 + CGFloat(x) * (s.1 - s.0)).rounded() }
}

/// The key, the stocks and the chart of a stocks widget.
private struct StockChoices: View {
    var w: DeskWidget
    @ObservedObject private var keeper = WidgetKeeper.shared
    @ObservedObject private var stocks = Stocks.shared
    @State private var key = ""
    @State private var typed = ""
    @State private var found: [StockPick] = []
    @State private var note: String?
    @State private var looking = false
    private var line: some View { Rectangle().fill(.white.opacity(0.07)).frame(height: 1) }
    private var picks: [StockPick] { w.stocks ?? [] }
    private func row<C: View>(_ t: String, @ViewBuilder _ c: () -> C) -> some View { HStack(spacing: 8) { Text(t).font(.system(size: 13.5, weight: .medium)); Spacer(minLength: 0); c() }.frame(minHeight: 48) }
    private func box<C: View>(_ c: () -> C) -> some View { c().textFieldStyle(.plain).font(.system(size: 13)).padding(.horizontal, 11).frame(width: 220, height: 30).background(RoundedRectangle(cornerRadius: 10, style: .continuous).fill(.white.opacity(0.09))) }
    private func small(_ t: String) -> some View { Text(t).font(.system(size: 11.5)).foregroundStyle(Color.dim).fixedSize(horizontal: false, vertical: true) }
    var body: some View {
        VStack(alignment: .leading, spacing: 0) { keys; line; adding; picked; line; choices }
    }
    @ViewBuilder private var keys: some View {
        row("Your key") {
            if stocks.hasKey { small("Saved, encrypted"); Chip("Remove key") { stocks.removeKey(); found = []; note = nil } }
            else { box { SecureField("", text: $key, prompt: Text("Twelve Data API key").foregroundColor(.white.opacity(0.4))).onSubmit(save) }; Chip("Save", go: save) }
        }
        if !stocks.hasKey { Link("Get a free key", destination: URL(string: "https://twelvedata.com/pricing")!).font(.system(size: 12, weight: .semibold)).padding(.bottom, 10) }
        else if stocks.trouble == .key { small("That key didn't work. Remove it and paste it again.").padding(.bottom, 10) }
        else if let t = stocks.trouble { small(Stocks.words(t) + ". It tries again by itself.").padding(.bottom, 10) }
    }
    @ViewBuilder private var adding: some View {
        row("Add a stock") {
            if picks.count >= Stocks.most { small("\(Stocks.most) is the most") }
            else { box { TextField("", text: $typed, prompt: Text("Name or symbol, then Return").foregroundColor(.white.opacity(0.4))).onSubmit(search).accessibilityLabel("Search stocks") }; Chip("Search", go: search) }
        }
        if let note { small(note).padding(.bottom, 8) }
        ForEach(found) { p in
            if picks.count < Stocks.most, !picks.contains(where: { $0.id == p.id }) {
                listed(p) { Chip("Add", "plus") { set(picks + [p]); found = []; typed = ""; note = nil } }
            }
        }
    }
    @ViewBuilder private var picked: some View {
        if !picks.isEmpty {
            line
            ForEach(Array(picks.enumerated()), id: \.element.id) { i, p in
                listed(p) {
                    Chip("", "arrow.up") { move(i, -1) }.disabled(i == 0).opacity(i == 0 ? 0.35 : 1).accessibilityLabel("Move up")
                    Chip("", "arrow.down") { move(i, 1) }.disabled(i == picks.count - 1).opacity(i == picks.count - 1 ? 0.35 : 1).accessibilityLabel("Move down")
                    Chip("", "xmark") { set(picks.filter { $0.id != p.id }) }.accessibilityLabel("Remove " + p.symbol)
                }
            }
            small(w.size == .small ? "The small widget shows the first one." : "Three at a time. With more, click the number at the bottom.").padding(.vertical, 8)
        }
    }
    @ViewBuilder private var choices: some View {
        row("Chart") { Segments(list: ["1 day", "1 month"], value: Binding(get: { w.month == true ? 1 : 0 }, set: { v in keeper.change(w.id) { $0.month = v == 1 ? true : nil } })) }
        line
        row("Tell me when one moves 5% in a day") {
            Toggle("Tell me when one moves 5% in a day", isOn: Binding(get: { w.tell == true }, set: { v in keeper.change(w.id) { $0.tell = v ? true : nil } })).toggleStyle(GreenSwitch()).labelsHidden()
        }
        small("Data by Twelve Data").padding(.bottom, 12)
    }
    private func listed<C: View>(_ p: StockPick, @ViewBuilder _ c: () -> C) -> some View {
        HStack(spacing: 8) {
            Text(p.symbol).font(.system(size: 13, weight: .semibold))
            Text(p.far == true ? p.name + " \u{00B7} " + p.exchange : p.name).font(.system(size: 12)).foregroundStyle(Color.dim).lineLimit(1)
            Spacer(minLength: 0); c()
        }.frame(minHeight: 36)
    }
    private func save() {
        do { try stocks.save(key); key = ""; note = nil }
        catch { SettingsWindow.shared.model.say(error.localizedDescription, bad: true) }
    }
    private func search() {
        guard !looking else { return }
        looking = true; note = nil
        stocks.search(typed) { l, wrong in looking = false; found = l; note = wrong }
    }
    private func set(_ l: [StockPick]) { keeper.change(w.id) { $0.stocks = l.isEmpty ? nil : l } }
    private func move(_ i: Int, _ by: Int) {
        var l = picks
        guard l.indices.contains(i), l.indices.contains(i + by) else { return }
        l.swapAt(i, i + by); set(l)
    }
}

/// What the settings show for face unlock, and the setup when it's running there.
struct FacePage: View {
    @ObservedObject var s: Setup
    var room: CGSize
    var body: some View {
        let z = CGSize(width: min(460, room.width - 68), height: max(280, min(Landscape.size.height, room.height - 96)))
        MainWindow(s: s).frame(width: z.width, height: z.height).clipShape(RoundedRectangle(cornerRadius: 26, style: .continuous))
            .overlay { RoundedRectangle(cornerRadius: 26, style: .continuous).strokeBorder(.white.opacity(0.1), lineWidth: 1) }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}
struct FaceHead: View {
    var on: Bool, title: String, words: String, button: String?, go: () -> Void
    var body: some View {
        HStack(spacing: 18) {
            Badge(size: 64).saturation(on ? 1 : 0.4).opacity(on ? 1 : 0.6)
            VStack(alignment: .leading, spacing: 3) {
                Text(title).font(.system(size: 17, weight: .semibold)).tracking(-0.2).id(title).transition(.blurReplace)
                Text(words).font(.system(size: 13)).foregroundStyle(Color.dim).fixedSize(horizontal: false, vertical: true).id(words).transition(.blurReplace)
            }
            Spacer(minLength: 12)
            if let button { Button(action: go) { Text(button).font(.system(size: 13.5, weight: .semibold)).fixedSize().foregroundStyle(.black).padding(.horizontal, 18).frame(height: 36).background(Capsule().fill(.white)) }.buttonStyle(Press()) }
        }.padding(18).background(RoundedRectangle(cornerRadius: 22, style: .continuous).fill(Surface.rgb(0x1E1E23)))
    }
}
struct FaceList: View {
    @ObservedObject var s: Setup
    private var line: some View { Rectangle().fill(.white.opacity(0.09)).frame(height: 0.5) }
    var body: some View {
        VStack(spacing: 0) {
            ForEach(s.faces) { f in FaceRow(s: s, f: f); if s.faces.count < 5 || f.id != s.faces.last?.id { line } }
            if s.faces.count < 5 {
                Button { s.addFace() } label: { HStack(spacing: 10) { Image(systemName: "plus").font(.system(size: 13, weight: .semibold)).frame(width: 18); Text(s.faces.isEmpty ? "Add your face" : "Add a face"); Spacer() }.frame(height: 48).contentShape(Rectangle()) }.buttonStyle(Press(grow: 1.01))
            }
        }.font(.system(size: 14, weight: .medium)).padding(.horizontal, 18).background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Surface.rgb(0x1E1E23)))
    }
}
