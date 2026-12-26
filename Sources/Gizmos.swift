import AppKit
import SwiftUI

// The small tools under More: which there are, what's switched on, and their grid.

/// A tool with a page of its own.
enum Gizmo: String, CaseIterable, Identifiable {
    case calc, voice, speed, photos, todo
    var id: String { rawValue }
    var name: String {
        switch self {
        case .calc: return "Calculator"
        case .voice: return "Voice notes"
        case .speed: return "Speed test"
        case .photos: return "Slideshow"
        case .todo: return "To-do"
        }
    }
    var symbol: String {
        switch self {
        case .calc: return "plus.forwardslash.minus"
        case .voice: return "mic"
        case .speed: return "gauge.with.needle"
        case .photos: return "photo.on.rectangle"
        case .todo: return "checklist"
        }
    }
}

final class Gizmos: ObservableObject {
    static let shared = Gizmos()
    /// What's on until someone switches it off. Everything on the home page and at the screen edge starts off.
    private static let first = ["grid": true, "calc": true, "voice": true, "speed": true, "photos": true, "todo": true, "clips": true, "ruler": true, "temperature": true,
                                "homePresets": false, "homeTodo": false, "morePresets": true, "moreTodo": true, "edgeBars": false]
    /// The tool whose page is open.
    @Published var current = Gizmo.calc
    /// A field was clicked, so the notch may have the keyboard.
    @Published var keys = false
    @Published private var turn = 0

    func isOn(_ k: String) -> Bool { UserDefaults.standard.object(forKey: "gizmo." + k) as? Bool ?? Self.first[k] ?? false }
    func set(_ k: String, _ on: Bool) {
        UserDefaults.standard.set(on, forKey: "gizmo." + k); turn += 1
        if k == "edgeBars" { EdgeBars.shared.follow() }
        if k == "voice", !on { VoiceNotes.shared.stop() }
    }
    var grid: Bool { isOn("grid") }
    var offered: [Gizmo] { Gizmo.allCases.filter { isOn($0.rawValue) } }
}

/// One tile of the grid: a page that has no place in the row, or a tool.
struct ToolTile: Identifiable {
    var id: String, name: String, symbol: String
    var open: (NotchState) -> Void

    static func all(_ s: NotchState) -> [ToolTile] {
        var l = s.rest.map { p in ToolTile(id: p.rawValue, name: p.name, symbol: p.symbol) { $0.go(p) } }
        l += Gizmos.shared.offered.map { g in ToolTile(id: g.rawValue, name: g.name, symbol: g.symbol) { Gizmos.shared.current = g; $0.go(.gizmo) } }
        l.append(ToolTile(id: "mac", name: "This Mac", symbol: "cpu") { $0.go(.health) })
        return l
    }
    static func found(_ s: NotchState, _ typed: String) -> [ToolTile] {
        let t = typed.trimmingCharacters(in: .whitespaces)
        return t.isEmpty || Int(t) != nil ? all(s) : all(s).filter { $0.name.localizedCaseInsensitiveContains(t) }
    }
}

/// A line to type in that only takes the keyboard after a click, so opening a page never takes it from the app in front.
struct KeyField: View {
    @Binding var text: String
    var prompt: String, symbol: String, enter: () -> Void
    @ObservedObject private var gizmos = Gizmos.shared
    @FocusState private var here: Bool
    init(_ text: Binding<String>, prompt: String, symbol: String, enter: @escaping () -> Void) { (_text, self.prompt, self.symbol, self.enter) = (text, prompt, symbol, enter) }
    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: symbol).font(.system(size: 14, weight: .medium)).foregroundStyle(Color.dim).frame(width: 20)
            TextField("", text: $text, prompt: Text(prompt).foregroundColor(.white.opacity(0.4))).textFieldStyle(.plain).font(Letters.face(14)).focused($here).onSubmit(enter)
        }
        .padding(.horizontal, 13).frame(height: 38).background(Capsule().fill(.white.opacity(here ? 0.15 : 0.1)))
        .overlay { if !gizmos.keys { Color.clear.contentShape(Capsule()).onTapGesture { gizmos.keys = true } } }
        .onChange(of: gizmos.keys) { _, on in if on { focus() } else { here = false } }
        .onAppear { if gizmos.keys { focus() } }
    }
    private func focus() { DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) { here = true } }
}

/// What More shows: a search, the tiles, and if wanted the timer presets and the next thing to do.
struct ToolGrid: View {
    @ObservedObject var state: NotchState
    @ObservedObject private var gizmos = Gizmos.shared
    @State private var typed = ""
    private static let tall: CGFloat = 72

    static func height(_ s: NotchState) -> CGFloat {
        let rows = CGFloat((ToolTile.all(s).count + 3) / 4)
        return 38 + 10 + rows * (tall + 10) - 10 + Extras.height(s, "morePresets", "moreTodo")
    }
    var body: some View {
        let l = ToolTile.found(state, typed)
        VStack(spacing: 10) {
            KeyField($typed, prompt: "Find a tool, or press its number", symbol: "magnifyingglass") { if let f = l.first { f.open(state) } }
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 10), count: 4), spacing: 10) {
                ForEach(Array(l.enumerated()), id: \.element.id) { i, t in
                    Button { t.open(state) } label: {
                        VStack(spacing: 7) { Glyph(name: t.symbol, size: 20, weight: .medium).frame(height: 24); Text(t.name).font(Letters.face(12, .semibold)).lineLimit(1) }
                            .frame(maxWidth: .infinity).frame(height: Self.tall).modifier(Plate())
                            .overlay(alignment: .topTrailing) { if gizmos.keys, i < 9 { Text("\(i + 1)").font(Letters.face(10, .semibold)).foregroundStyle(Color.dim).padding(8) } }
                    }.buttonStyle(Press(tile: true)).modifier(Arrives(i))
                }
            }
            Extras(state: state, presets: "morePresets", todo: "moreTodo")
        }
        .onChange(of: typed) { _, t in
            let all = ToolTile.all(state)
            if t.count == 1, let n = Int(t), n >= 1, n <= all.count { typed = ""; all[n - 1].open(state) }
        }
    }
}

/// Timer presets and the next thing to do, on Home and under More.
struct Extras: View {
    @ObservedObject var state: NotchState
    var presets: String, todo: String
    @ObservedObject private var gizmos = Gizmos.shared
    @ObservedObject private var todos = Todos.shared
    private static func timers(_ s: NotchState, _ k: String) -> Bool { s.style.timer && Gizmos.shared.isOn(k) }
    private static func doing(_ k: String) -> Bool { Gizmos.shared.isOn("todo") && Gizmos.shared.isOn(k) }
    static func height(_ s: NotchState, _ presets: String, _ todo: String) -> CGFloat { (timers(s, presets) ? 46 : 0) + (doing(todo) ? 52 : 0) }
    var body: some View {
        if Self.timers(state, presets) || Self.doing(todo) {
            VStack(spacing: 10) {
                if Self.timers(state, presets) { PresetRow(timer: state.timer) { state.timerPart = 0; state.go(.timer) } }
                if Self.doing(todo) { TodoRow { gizmos.current = .todo; state.go(.gizmo) } }
            }
        }
    }
}

struct PresetRow: View {
    @ObservedObject var timer: Countdown
    var started: () -> Void
    static let minutes = [5, 10, 15, 25]
    var body: some View {
        HStack(spacing: 10) {
            ForEach(Self.minutes, id: \.self) { m in
                Button { withAnimation(.open) { timer.start(Double(m * 60)) }; started() } label: {
                    Text("\(m) min").font(Letters.face(12, .semibold)).frame(maxWidth: .infinity).frame(height: 36).modifier(Plate())
                }.buttonStyle(Press(tile: true)).accessibilityLabel("Timer, \(m) minutes")
            }
        }
    }
}

/// The page of the tool that's open.
struct GizmoPage: View {
    @ObservedObject var state: NotchState
    @ObservedObject private var gizmos = Gizmos.shared
    static func height() -> CGFloat {
        let body: CGFloat
        switch Gizmos.shared.current {
        case .calc: body = Calculator.height
        case .voice: body = 210
        case .speed: body = 160
        case .photos: body = 240
        case .todo: body = 230
        }
        return 36 + 22 + 10 + body
    }
    var body: some View {
        VStack(spacing: 10) {
            Heading(title: gizmos.current.name, symbol: gizmos.current.symbol) { state.go(.more) }
            switch gizmos.current {
            case .calc: Calculator(state: state)
            case .voice: VoicePage(state: state)
            case .speed: SpeedPage()
            case .photos: SlidesPage(state: state)
            case .todo: TodoPage()
            }
        }
    }
}
