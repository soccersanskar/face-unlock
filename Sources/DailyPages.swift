import AppKit
import SwiftUI

/// A small button, colored when it's the one to press.
struct Chip: View {
    var title: String, symbol: String?, on = false, go: () -> Void
    @Environment(\.style) private var style
    init(_ title: String, _ symbol: String? = nil, on: Bool = false, go: @escaping () -> Void) { (self.title, self.symbol, self.on, self.go) = (title, symbol, on, go) }
    var body: some View {
        Button(action: go) {
            HStack(spacing: 5) { if let symbol { Image(systemName: symbol).font(.system(size: 10.5, weight: .semibold)).morphs(symbol) }; if !title.isEmpty { Text(title).font(Letters.face(11.5, .semibold)).lineLimit(1).fixedSize() } }
                .foregroundStyle(.white).padding(.horizontal, 12).frame(height: 28).background { ZStack { Capsule().fill(.white.opacity(0.13)); Capsule().fill(style.fill).opacity(on ? 1 : 0) } }
                .animation(.small, value: on).animation(.small, value: title)
        }.buttonStyle(Press())
    }
}

/// The parts of a page, side by side. What's open has a light behind it, which slides to the next one.
struct Parts: View {
    var names: [String], at: Int, go: (Int) -> Void
    var body: some View {
        HStack(spacing: 2) {
            ForEach(names.indices, id: \.self) { i in
                Button { Move.turn(i - at); withAnimation(.open) { go(i) } } label: {
                    Text(names[i]).font(Letters.face(11.5, .semibold)).lineLimit(1).minimumScaleFactor(0.8).foregroundStyle(at == i ? .white : Color.dim).padding(.horizontal, 8).frame(maxWidth: .infinity).frame(height: 28)
                        .contentShape(Capsule()).animation(Move.pill, value: at == i)
                }.buttonStyle(Press(grow: 1.01)).accessibilityAddTraits(at == i ? .isSelected : []).spot(i).aim("part \(i)")
            }
        }.padding(2).frame(height: 32).pill(at, light: 0.18).background(Capsule().fill(.white.opacity(0.07)))
    }
}

/// A line to type in.
struct Box: View {
    @Binding var text: String
    var prompt: String, symbol: String, enter: () -> Void
    var take = true
    /// When this changes, the box takes the cursor again.
    var again = 0
    @FocusState private var here: Bool
    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: symbol).font(.system(size: 14, weight: .medium)).foregroundStyle(Color.dim).frame(width: 20)
            TextField("", text: $text, prompt: Text(prompt).foregroundColor(.white.opacity(0.4))).textFieldStyle(.plain).font(Letters.face(14)).focused($here).onSubmit(enter)
            if !text.isEmpty { Button { text = ""; here = true } label: { Image(systemName: "xmark.circle.fill").font(.system(size: 13)).foregroundStyle(Color.dim) }.buttonStyle(Press()).transition(.scale(scale: 0.6).combined(with: .opacity)) }
        }
        .animation(.small, value: text.isEmpty).animation(.easeOut(duration: 0.16), value: here)
        .padding(.horizontal, 13).frame(height: 38).background(Capsule().fill(.white.opacity(here ? 0.15 : 0.1))).contentShape(Capsule()).onTapGesture { here = true }.aim("box")
        .onAppear { if take { DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) { here = true } } }
        // Opened again before it was gone, it doesn't appear anew, and the cursor would stay away.
        .onChange(of: again) { _, _ in here = false; DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) { here = true } }
    }
}

// MARK: Search

struct SearchPage: View {
    @ObservedObject var search: Search
    var open: (Found) -> Void
    /// With all apps below, it has one height and scrolls. With the walkthrough under it, it still fits on the screen.
    static func height(_ s: Search) -> CGFloat { 30 + 38 + 10 + (s.browsing ? shelf : CGFloat(max(1, s.found.count)) * 40) }
    private static let shelf: CGFloat = 290
    var body: some View {
        VStack(spacing: 10) {
            Box(text: $search.typed, prompt: Edition.ai && Prefs.quickAsk ? "Open something, or ask Claude" : "Open an app or a file", symbol: "magnifyingglass", enter: { if search.found.indices.contains(search.chosen) { open(search.found[search.chosen]) } }, again: search.begun)
            if search.browsing {
                everything.transition(.blurReplace)
            } else if search.found.isEmpty {
                Text(search.typed.isEmpty ? "Apps, files and sums. What you open often shows up here." : "Nothing found").font(Letters.face(12.5)).foregroundStyle(Color.dim).frame(maxWidth: .infinity, minHeight: 40, alignment: .leading).padding(.leading, 13).transition(.blurReplace)
            } else {
                rows.transition(.blurReplace)
            }
        }
    }
    private var rows: some View {
        VStack(spacing: 0) { ForEach(Array(search.found.enumerated()), id: \.element.id) { row($0.offset, $0.element).transition(.blurReplace) } }
            .background(alignment: .top) { RoundedRectangle(cornerRadius: 12, style: .continuous).fill(.white.opacity(0.13)).frame(height: 38).offset(y: CGFloat(search.chosen) * 40 + 1) }
            .animation(.small, value: search.chosen).animation(.small, value: search.found.map(\.id))
    }
    /// What is opened often, and below it every app under its heading.
    private var everything: some View {
        ScrollViewReader { scroll in
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    if !search.found.isEmpty {
                        VStack(alignment: .leading, spacing: 6) {
                            Text("Often opened").font(Letters.face(11.5, .semibold)).foregroundStyle(Color.dim).padding(.leading, 13).accessibilityAddTraits(.isHeader)
                            rows
                        }.id("often")
                    }
                    LazyVStack(alignment: .leading, spacing: 14) {
                        ForEach(search.shelves) { s in
                            VStack(alignment: .leading, spacing: 6) {
                                Text(s.title).font(Letters.face(11.5, .semibold)).foregroundStyle(Color.dim).padding(.leading, 13).accessibilityAddTraits(.isHeader)
                                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 4), count: 5), spacing: 6) { ForEach(s.apps) { cell($0) } }
                            }
                        }
                    }
                }.padding(.horizontal, 8).padding(.bottom, 4)
            }.scrollIndicators(.never)
                .onChange(of: search.stepped) { _, _ in withAnimation(.small) { scroll.scrollTo("often", anchor: .top) } }
        // A little wider than the box, so a row that grows under the pointer isn't cut off.
        }.padding(.horizontal, -8).frame(height: Self.shelf).aim("apps")
    }
    private func cell(_ f: Found) -> some View {
        Button { open(f) } label: {
            VStack(spacing: 5) {
                Group { if let i = search.pictures[f.open] { Image(nsImage: i).resizable().interpolation(.high) } else { Color.clear } }.frame(width: 40, height: 40)
                Text(f.name).font(Letters.face(11)).lineLimit(1).truncationMode(.tail)
            }.padding(.horizontal, 3).frame(maxWidth: .infinity).frame(height: 68).contentShape(Rectangle())
        }.buttonStyle(Press()).help(f.name)
    }
    private func row(_ i: Int, _ f: Found) -> some View {
        Button { open(f) } label: {
            HStack(spacing: 11) {
                Group {
                    switch f.kind {
                    case .app, .file: Image(nsImage: search.pictures[f.open] ?? NSWorkspace.shared.icon(forFile: f.open)).resizable()
                    case .sum: Image(systemName: "equal").font(.system(size: 14, weight: .semibold))
                    case .ask: Glyph(name: "sparkle", size: 14)
                    }
                }.frame(width: 24, height: 24)
                Text(f.name).font(Letters.face(13.5, .semibold)).truncationMode(.middle)
                Spacer(minLength: 10)
                Text(f.more).font(Letters.face(11.5)).foregroundStyle(Color.dim).frame(maxWidth: 130, alignment: .trailing)
            }.lineLimit(1).padding(.horizontal, 12).frame(height: 40).contentShape(Rectangle())
        }.buttonStyle(Press()).onHover { if $0 { search.chosen = i } }
    }
}

// MARK: Calendar

struct CalendarPage: View {
    @ObservedObject var agenda = Agenda.shared
    @ObservedObject var state: NotchState
    @State private var month = 0
    @Environment(\.style) private var style

    static func meet(_ m: Meeting) { if let l = m.link { NSWorkspace.shared.open(l) } }

    var body: some View {
        HStack(alignment: .top, spacing: 10) {
            grid.padding(.horizontal, 10).padding(.top, 9).frame(width: 232).frame(maxHeight: .infinity, alignment: .top).modifier(Plate())
            VStack(alignment: .leading, spacing: 7) {
                if !agenda.connected {
                    Spacer(minLength: 0)
                    Text("Your meetings here").font(Letters.face(13, .semibold))
                    NumberedSteps(steps: connectSteps)
                    VStack(alignment: .leading, spacing: 7) {
                        if agenda.google != nil, agenda.link == .off, state.errand != .calendar { Chip("Sign in with Google", on: true, go: signIn) }
                        if agenda.link != .waiting {
                            Chip(agenda.google == nil ? "This Mac\u{2019}s calendars" : "This Mac\u{2019}s", on: agenda.google == nil) { agenda.useMac(true) { wrong in state.did(wrong ?? "Calendars connected", bad: wrong != nil) } }
                            if agenda.google == nil, state.errand != .calendar { Chip("Connect Google") { state.fetch(.calendar) } }
                        }
                    }.aim("connect").padding(.top, 4)
                    if agenda.link == .waiting || state.errand == .calendar { google.padding(.top, 4) }
                    else if agenda.google != nil { address.padding(.top, 2) }
                    Spacer(minLength: 0)
                } else if agenda.list.isEmpty {
                    Empty(symbol: "calendar", title: agenda.trouble ?? "Nothing coming up", detail: agenda.trouble == nil ? "The next seven days are free." : "It tries again in a few minutes.").transition(.blurReplace)
                } else {
                    TimelineView(.periodic(from: .now, by: 20)) { t in
                        ScrollView { VStack(spacing: 6) { ForEach(agenda.list) { row($0, t.date).transition(.blurReplace) } } }.scrollIndicators(.never)
                    }.transition(.blurReplace)
                }
                // Once it works, there's nothing to press here. It's removed in the settings.
                if agenda.connected, agenda.link == .again || agenda.trouble != nil { google }
            }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                .animation(.open, value: agenda.connected).animation(.open, value: agenda.list.map(\.id)).animation(.open, value: state.errand).animation(.open, value: agenda.hasAddress).animation(.open, value: agenda.link)
        }
    }

    /// By signing in, when this copy of the app can, and otherwise with the calendar's secret address.
    private var connectSteps: [String] {
        agenda.google != nil && state.errand != .calendar
            ? ["Press Sign in with Google.", "Allow it in your browser.", "Come back. Your meetings show here."]
            : [state.errand == .calendar ? "Google Calendar\u{2019}s settings are open." : "Press Connect Google.", "Click your calendar at the left, scroll down.", "Copy \u{201C}Secret address in iCal format\u{201D}."]
    }
    /// Google Calendar is connected and removed here, where its meetings are.
    private var google: some View {
        let two = agenda.link == .waiting || agenda.link == .again || state.errand == .calendar && agenda.link != .on && !agenda.hasAddress
        let lay = two ? AnyLayout(VStackLayout(alignment: .leading, spacing: 5)) : AnyLayout(HStackLayout(spacing: 7))
        return lay {
            Text(says).font(Letters.face(11)).foregroundStyle(Color.dim).lineLimit(1).contentTransition(.opacity)
            if !two { Spacer(minLength: 4) }
            HStack(spacing: 7) {
            if agenda.link == .waiting {
                Chip("Cancel") { agenda.cancelSignIn() }
                Chip("Open again", go: signIn)
            }
            else if agenda.link == .again { Chip("Disconnect") { agenda.signOut() }; Chip("Sign in again", on: true, go: signIn) }
            else if agenda.link == .on { Chip("Disconnect") { agenda.signOut(); state.did("Calendar disconnected") } }
            else if agenda.hasAddress { Chip("Disconnect") { agenda.removeAddress(); state.did("Calendar disconnected") } }
            else if state.errand == .calendar {
                Chip("Paste") {
                    let t = NSPasteboard.general.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                    if t.isEmpty { state.did("Copy it first", bad: true) } else { state.take(t) }
                }
                Chip("Open again") { state.fetch(.calendar) }
            }
            else if agenda.google != nil { Chip("Sign in", go: signIn) }
            else { Chip("Connect") { state.fetch(.calendar) } }
            }
        }.frame(height: two ? 48 : 28)
    }
    private var says: String {
        switch agenda.link {
        case .waiting: return "Finish in your browser"
        case .again: return "Google signed you out"
        case .on: return agenda.trouble ?? "Google Calendar"
        case .off: return agenda.hasAddress ? agenda.trouble ?? "Google Calendar" : state.errand == .calendar ? "Copy its secret address" : "Google Calendar"
        }
    }
    /// For other calendars, and for whoever doesn't want to sign in.
    private var address: some View {
        Button { state.fetch(.calendar) } label: { Text("Use a calendar address").font(Letters.face(11)).foregroundStyle(Color.dim).lineLimit(1).fixedSize().contentShape(Rectangle()) }.buttonStyle(Press())
    }
    private func signIn() {
        state.later()
        agenda.signIn { wrong in state.did(wrong ?? "Calendar connected", bad: wrong != nil) }
    }

    private func row(_ m: Meeting, _ now: Date) -> some View {
        let on = m.start <= now
        return HStack(spacing: 10) {
            Capsule().fill(Surface.rgb(m.tint ?? 0x4D94FF)).frame(width: 4, height: 32)
            VStack(alignment: .leading, spacing: m.link == nil ? 1 : 0) {
                Text(m.title).font(Letters.face(12.5, .semibold))
                HStack(spacing: 6) {
                    Text(on ? "Until " + Words.time(m.end, style) : m.when(now)).font(Letters.face(11)).foregroundStyle(Color.dim)
                    Spacer(minLength: 0)
                    if m.link != nil {
                        let soon = m.start.timeIntervalSince(now) < 900
                        Button { Self.meet(m) } label: { Text("Join").font(Letters.face(11, .semibold)).foregroundStyle(.white).padding(.horizontal, 11).frame(height: 21).background(Capsule().fill(soon ? AnyShapeStyle(Fill.blue) : AnyShapeStyle(.white.opacity(0.14)))) }.buttonStyle(Press())
                    }
                }
            }.lineLimit(1).frame(maxWidth: .infinity, alignment: .leading)
        }.padding(.leading, 12).padding(.trailing, 9).frame(height: 54).modifier(Plate(corner: 18))
    }

    private var grid: some View {
        let c = Calendar.current, today = Date(), shown = c.date(byAdding: .month, value: month, to: c.dateInterval(of: .month, for: today)!.start)!
        let first = (c.component(.weekday, from: shown) - c.firstWeekday + 7) % 7, count = c.range(of: .day, in: .month, for: shown)!.count, names = c.veryShortStandaloneWeekdaySymbols
        return VStack(spacing: 4) {
            HStack(spacing: 2) {
                Button { Move.turn(-month); withAnimation(Move.page) { month = 0 } } label: { Text(Words.month(shown)).font(Letters.face(13, .semibold)) }.buttonStyle(Press()).help("Back to today")
                Spacer()
                arrow("chevron.left", -1); arrow("chevron.right", 1)
            }.frame(height: 22)
            // Plain rows. A lazy grid takes a moment to appear the first time.
            HStack(spacing: 2) { ForEach(0..<7, id: \.self) { Text(names[($0 + c.firstWeekday - 1) % 7]).font(Letters.face(11, .semibold)).foregroundStyle(Color.dim).frame(width: 28.5, height: 18) } }
            VStack(spacing: 1) { ForEach(0..<6, id: \.self) { week in HStack(spacing: 2) { ForEach(0..<7, id: \.self) { day in
                    let d = week * 7 + day - first + 1, here = month == 0 && d == c.component(.day, from: today)
                    Text(d > 0 && d <= count ? "\(d)" : "").font(Letters.face(11.5, here ? .bold : .medium)).monospacedDigit().foregroundStyle(.white.opacity(here ? 1 : 0.85)).frame(width: 24, height: 24).background { if here { Circle().fill(style.fill) } }.frame(width: 28.5)
            } } } }.id(month).transition(Paging())
        }
    }
    private func arrow(_ s: String, _ by: Int) -> some View {
        Button { Move.turn(by); withAnimation(Move.page) { month += by } } label: { Image(systemName: s).font(.system(size: 10.5, weight: .bold)).foregroundStyle(Color.dim).frame(width: 24, height: 22) }.buttonStyle(Press())
    }
}

// MARK: Note

struct NotePage: View {
    @ObservedObject var note: Note
    @FocusState private var here: Bool
    var body: some View {
        ZStack(alignment: .topLeading) {
            RoundedRectangle(cornerRadius: 18, style: .continuous).fill(.white.opacity(here ? 0.11 : 0.07))
            TextEditor(text: $note.text).font(Letters.face(14)).lineSpacing(3).scrollContentBackground(.hidden).scrollIndicators(.never).focused($here).padding(.horizontal, 10).padding(.vertical, 12)
            if note.text.isEmpty { Text("Write something down. It stays here.").font(Letters.face(14)).foregroundStyle(Color.dim).padding(.leading, 15).padding(.top, 12).allowsHitTesting(false).transition(.opacity) }
        }
        .animation(.easeOut(duration: 0.16), value: here).animation(.easeOut(duration: 0.12), value: note.text.isEmpty)
        .overlay(alignment: .bottom) { UndoWord(.note, alone: true).padding(.bottom, 12) }
        .onAppear { note.load(); if Gizmos.shared.keys { DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) { here = true } } }.onDisappear { note.save() }
        .contentShape(Rectangle()).onTapGesture { here = true }
    }
}

// MARK: Timer, stopwatch and reminders

struct TimerPage: View {
    @ObservedObject var state: NotchState
    @ObservedObject var timer: Countdown
    @ObservedObject var lapse: Lapse
    @ObservedObject var reminders: Reminders
    @Environment(\.style) private var style
    static let names = ["Timer", "Stopwatch", "Reminders"]

    var body: some View {
        VStack(spacing: 10) {
            HStack(spacing: 10) {
                Parts(names: Self.names, at: state.timerPart) { state.timerPart = $0 }
                if state.timerPart == 0 {
                    Chip(style.focus ? "Focus on" : "Focus", on: style.focus) { flip(\.focus) }.help("No pop-ups while it runs")
                }
            }.frame(height: 32)
            Group { if state.timerPart == 0 { countdown } else if state.timerPart == 1 { stopwatch } else { RemindersPart(state: state, reminders: reminders) } }.transition(Paging()).animation(Move.page, value: state.timerPart)
        }
    }
    private func flip(_ k: WritableKeyPath<Style, Bool>) { withAnimation(.small) { Modes.shared.style[keyPath: k].toggle() } }

    @ViewBuilder private var countdown: some View {
        if timer.active {
            TimelineView(.periodic(from: .now, by: 0.25)) { t in
                let left = timer.left(t.date)
                HStack(spacing: 24) {
                    ZStack {
                        Circle().stroke(.white.opacity(0.14), lineWidth: 7)
                        Circle().trim(from: 0, to: timer.total > 0 ? left / timer.total : 0).stroke(style.accent == 0 ? Color.orange : style.tint, style: StrokeStyle(lineWidth: 7, lineCap: .round)).rotationEffect(.degrees(-90)).animation(.linear(duration: 0.25), value: left)
                        VStack(spacing: 0) {
                            Text(Countdown.text(left)).font(Letters.face(24, .semibold)).monospacedDigit().rolls(Countdown.text(left))
                        }
                    }.frame(width: 116, height: 116)
                    VStack(spacing: 8) {
                        big(timer.held == nil ? "Pause" : "Go on", timer.held == nil ? "pause.fill" : "play.fill", on: true) { timer.toggle() }
                        HStack(spacing: 8) { big("1 min", "plus") { timer.add(60) }; big("Stop", "xmark") { withAnimation(.open) { timer.stop() } } }
                    }.animation(.small, value: timer.held == nil)
                }
            }.transition(.blurReplace)
        } else if Gizmos.shared.isOn("ruler") {
            RulerTimer(timer: timer).transition(.blurReplace)
        } else {
            VStack(spacing: 9) {
                ForEach([[1, 3, 5, 10], [15, 25, 45, 60]], id: \.self) { row in
                    HStack(spacing: 9) {
                        ForEach(row, id: \.self) { m in
                            Button { withAnimation(.open) { timer.start(Double(m * 60)) } } label: {
                                Tile { VStack(spacing: -1) { Text("\(m)").font(Letters.face(20, .semibold)); Text("min").font(Letters.face(11)).opacity(0.55) }.frame(maxWidth: .infinity) }.frame(height: 54)
                            }.buttonStyle(Press(tile: true))
                        }
                    }
                }
            }
        }
    }

    private var stopwatch: some View {
        HStack(spacing: 24) {
            VStack(spacing: 12) {
                TimelineView(.animation(minimumInterval: 1 / 15, paused: !lapse.running)) { t in
                    Text(Lapse.text(lapse.time(lapse.running ? t.date : Date()), fine: true)).font(Letters.face(42, .semibold)).monospacedDigit().lineLimit(1).minimumScaleFactor(0.5).frame(maxWidth: .infinity)
                }.frame(height: 58)
                HStack(spacing: 8) {
                    big(lapse.running ? "Stop" : lapse.active ? "Go on" : "Start", lapse.running ? "pause.fill" : "play.fill", on: true) { withAnimation(.small) { lapse.toggle() } }
                    if lapse.running { big("Round", "flag") { withAnimation(.small) { lapse.round() } } } else if lapse.active { big("Reset", "arrow.counterclockwise") { withAnimation(.small) { lapse.reset() } } }
                }
            }
            if !lapse.rounds.isEmpty {
                ScrollView {
                    VStack(spacing: 5) {
                        ForEach(lapse.rounds.indices.reversed(), id: \.self) { i in
                            HStack { Text("Round \(i + 1)").foregroundStyle(Color.dim); Spacer(); Text(Lapse.text(lapse.rounds[i] - (i > 0 ? lapse.rounds[i - 1] : 0), fine: true)).monospacedDigit() }.font(Letters.face(12, .semibold)).transition(.move(edge: .top).combined(with: .opacity))
                        }
                    }
                }.scrollIndicators(.never).frame(width: 150, height: 112).transition(.opacity)
            }
        }
    }
    private func big(_ t: String, _ s: String, on: Bool = false, go: @escaping () -> Void) -> some View {
        Button(action: go) { Tile(on: on) { HStack(spacing: 7) { Image(systemName: s).morphs(s); Text(t).contentTransition(.interpolate) }.font(Letters.face(13, .semibold)).lineLimit(1).frame(maxWidth: .infinity) }.frame(height: 46) }.buttonStyle(Press(tile: true))
    }
}

struct RemindersPart: View {
    var state: NotchState
    @ObservedObject var reminders: Reminders
    @State private var typed = ""
    @Environment(\.style) private var style

    static func height(_ n: Int) -> CGFloat { n == 0 ? 0 : CGFloat(min(3, n)) * 38 + 8 }
    private func add(_ at: Date?) {
        if let wrong = reminders.add(typed, at: at) { state.did(wrong, bad: true) } else { typed = ""; state.did("Reminder set") }
    }
    var body: some View {
        VStack(spacing: 9) {
            Box(text: $typed, prompt: "Call home at 5", symbol: "bell", enter: { if !typed.isEmpty { add(nil) } })
            HStack(spacing: 6) {
                ForEach(Reminder.choices.indices, id: \.self) { i in Chip(Reminder.choices[i]) { if typed.trimmingCharacters(in: .whitespaces).isEmpty { state.did("Write what it's about first", bad: true) } else { add(Reminder.chosen(i, Date())) } } }
                Spacer(minLength: 0)
                UndoWord(.reminders).padding(.trailing, 2)
            }
            if !reminders.list.isEmpty {
                TimelineView(.periodic(from: .now, by: 20)) { t in
                    ScrollView {
                        VStack(spacing: 4) {
                            ForEach(reminders.list) { r in
                                HStack(spacing: 10) {
                                    Button { withAnimation(.gap) { reminders.remove(r) } } label: { Image(systemName: "circle").font(.system(size: 15)).foregroundStyle(r.at <= t.date ? style.tint : Color.dim).frame(width: 24, height: 30) }.buttonStyle(Press()).help("Done")
                                    Text(r.text).font(Letters.face(13, .medium)).lineLimit(1)
                                    Spacer(minLength: 8)
                                    Text(r.when(t.date)).font(Letters.face(11.5, .semibold)).foregroundStyle(r.at <= t.date ? .white : Color.dim)
                                }.padding(.horizontal, 6).frame(height: 34).contentShape(Rectangle())
                                    .modifier(Swipes(axis: .horizontal, length: state.openWidth - 40, corner: 12, symbol: "checkmark") { withAnimation(.gap) { reminders.remove(r) } })
                                    .contextMenu { Button("Done") { withAnimation(.gap) { reminders.remove(r) } } }.transition(.row)
                            }
                        }.gaps(reminders.list.map(\.id))
                    }.scrollIndicators(.never)
                }.frame(height: Self.height(reminders.list.count) - 8).gaps(reminders.list.map(\.id)).transition(.blurReplace)
            }
        }
    }
}

// MARK: Files over the notch

struct DropZones: View {
    var choices: [Converter.Choice], over: Int
    var body: some View {
        HStack(spacing: 9) {
            ForEach(Array(choices.enumerated()), id: \.element.id) { i, c in
                let on = over == i
                VStack(spacing: 11) {
                    Image(systemName: c.symbol).font(.system(size: 27, weight: .regular)).frame(height: 32).offset(y: on ? -2 : 0)
                    Text(c.name).font(Letters.face(13, .semibold))
                }
                .foregroundStyle(.white).frame(maxWidth: .infinity, maxHeight: .infinity).modifier(Plate(on: on)).scaleEffect(on ? 1.02 : 1)
            }
        }.animation(.small, value: over)
    }
}

// MARK: Small cards on the home page

struct Glimpse: Identifiable {
    var id: String { page.rawValue + symbol }
    var symbol: String, title: String, detail: String, page: Page, part: Int? = nil

    /// What there is to tell right now, the most useful first. There's only room for three.
    static func all(_ s: NotchState, _ now: Date) -> [Glimpse] {
        var l: [Glimpse] = []
        let look = s.style
        if look.timer {
            if s.timer.active { l.append(Glimpse(symbol: "timer", title: Countdown.text(s.timer.left(now)), detail: s.timer.held != nil ? "Timer, paused" : "Timer", page: .timer, part: 0)) }
            if s.lapse.active { l.append(Glimpse(symbol: "stopwatch", title: Lapse.text(s.lapse.time(now)), detail: s.lapse.running ? "Stopwatch" : "Stopwatch, paused", page: .timer, part: 1)) }
            if let r = s.reminders.list.first, r.at.timeIntervalSince(now) < 43_200 { l.append(Glimpse(symbol: "bell", title: r.text, detail: r.when(now), page: .timer, part: 2)) }
        }
        // The sky: rain on its way, or when the sun rises or sets next.
        if look.weather, let spot = Weather.shared.spot {
            if let at = Weather.shared.now?.rain(now, within: 10_800) { l.append(Glimpse(symbol: "cloud.rain", title: "Rain", detail: "In about " + Ahead.left(at, now).dropFirst(3), page: .weather)) }
            else if let s = Sun.soon(spot, now).first(where: { $0.turn == .sunrise || $0.turn == .sunset }) {
                l.append(Glimpse(symbol: s.turn == .sunrise ? "sunrise" : "sunset", title: "\(s.turn.name) \(Words.time(s.at, look))", detail: "I" + Ahead.left(s.at, now).dropFirst(), page: .weather))
            }
        }
        if look.calendar, let m = Agenda.shared.list.first, m.start.timeIntervalSince(now) < 43_200 { l.append(Glimpse(symbol: "calendar", title: m.title, detail: m.when(now) == "now" ? "Now" : m.when(now).prefix(1).uppercased() + m.when(now).dropFirst(), page: .calendar)) }
        if let d = s.watch.loading { l.append(Glimpse(symbol: "arrow.down.circle", title: "Download", detail: d < 0 ? "Coming in" : "\(Int(d * 100))%", page: .shelf)) }
        if let p = s.battery.power { l.append(Glimpse(symbol: p.plugged ? "bolt.fill" : "battery.75percent", title: "\(p.percent)%", detail: p.minutes.map { "\($0 / 60) h \($0 % 60) min \(p.plugged ? "to full" : "left")" } ?? (p.plugged ? "Plugged in" : "On battery"), page: .controls)) }
        if let g = s.monitor.gadgets.first(where: \.worn) { l.append(Glimpse(symbol: g.symbol, title: g.name, detail: g.battery.map { "\($0)%" } ?? "Connected", page: .controls)) }
        if look.shelf, !s.shelf.files.isEmpty { l.append(Glimpse(symbol: "tray", title: s.shelf.files.count == 1 ? "1 file" : "\(s.shelf.files.count) files", detail: "In the tray", page: .shelf)) }
        if Edition.face { l.append(Glimpse(symbol: "lock.fill", title: "Face unlock", detail: s.faceReady ? "On" : "Set up", page: .home)) }
        if look.timer, !s.timer.active { l.append(Glimpse(symbol: "timer", title: "Timer", detail: "Start one", page: .timer, part: 0)) }
        if look.copies { l.append(Glimpse(symbol: "doc.on.clipboard", title: "Copied", detail: s.copies.list.isEmpty ? "Nothing yet" : s.copies.list.count == 1 ? "1 thing" : "\(s.copies.list.count) things", page: .copies)) }
        if look.calendar, !l.contains(where: { $0.page == .calendar }) { l.append(Glimpse(symbol: "calendar", title: "Week \(Calendar(identifier: .iso8601).component(.weekOfYear, from: now))", detail: Words.month(now), page: .calendar)) }
        return Array(l.prefix(3))
    }
}
