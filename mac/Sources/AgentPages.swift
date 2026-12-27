import SwiftUI

/// The small light for Claude in the closed notch. It breathes while something is running.
struct Spark: View {
    var doing: AgentSession.Doing, size = 13.0
    var body: some View {
        if doing == .working || doing == .asking {
            // It breathes, but never gets so dark that it's hard to see.
            Breathing(low: 0.78, once: 1.1, size: CGSize(width: size + 3, height: size + 3)) { mark }
        } else { mark }
    }
    private var mark: some View {
        Glyph(name: doing == .done ? "checkmark" : doing == .failed ? "xmark" : "sparkle", size: size, weight: .bold).foregroundStyle(doing.tone).frame(width: size + 3, height: size + 3)
    }
}

/// How tall a text gets, so that the notch can make room for it.
enum Measure {
    static let code = NSFont.monospacedSystemFont(ofSize: 11.5, weight: .regular), text = NSFont.systemFont(ofSize: 13)
    private static var known: [String: CGFloat] = [:]
    /// Laid out by SwiftUI itself, because AppKit's lines are a little lower and the last one would be cut off.
    static func height(_ s: String, _ f: NSFont, _ width: CGFloat) -> CGFloat {
        let k = "\(f.pointSize) \(width) " + s
        if let h = known[k] { return h }
        let h = MainActor.assumeIsolated { ceil(NSHostingController(rootView: Text(s).font(Font(f)).frame(width: width, alignment: .leading).fixedSize(horizontal: false, vertical: true)).sizeThatFits(in: CGSize(width: width, height: 100_000)).height) }
        if known.count > 200 { known = [:] }
        known[k] = h
        return h
    }
    static func line(_ f: NSFont) -> CGFloat { height("X", f, 1000) }
}

/// How to connect something, one short step after the other.
struct NumberedSteps: View {
    var steps: [String]
    var size: CGFloat = 11.5
    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            ForEach(Array(steps.enumerated()), id: \.offset) { i, s in
                HStack(alignment: .top, spacing: 7) {
                    Text("\(i + 1)").font(Letters.face(10, .semibold)).frame(width: 16, height: 16).background(Circle().fill(.white.opacity(0.14)))
                    Text(s).font(Letters.face(size)).foregroundStyle(.white.opacity(0.75)).frame(maxWidth: .infinity, minHeight: 16, alignment: .leading).fixedSize(horizontal: false, vertical: true)
                }
            }
        }.frame(maxWidth: .infinity, alignment: .leading)
    }
}

private struct Pill: View {
    var title: String, strong = false, go: () -> Void
    var body: some View {
        Button(action: go) {
            Text(title).font(.system(size: 12.5, weight: .semibold)).foregroundStyle(strong ? .black : .white).padding(.horizontal, 18).frame(minWidth: 96).frame(height: 32)
                .background(Capsule().fill(strong ? Color.white : .white.opacity(0.13)))
        }.buttonStyle(Press())
    }
}

/// Sessions of Claude Code and Codex, what they ask for, and how much of the plan is used.
struct AgentsPage: View {
    @ObservedObject var state: NotchState
    @ObservedObject var agents: Agents
    @ObservedObject var ask: AskState
    private static let most: CGFloat = 9

    /// What a request says, whether all of it can be seen, and how tall it is.
    static func detail(_ a: AgentAsk, _ width: CGFloat) -> (String, Bool, CGFloat) {
        let t = visible(a.detail), h = Measure.height(t, Measure.code, width - 28), room = Measure.line(Measure.code) * most
        return (t, h <= room + 1 && !a.detail.hasSuffix(Claude.cut), min(max(h, 15), room))
    }
    private static func read(_ s: AgentSession, _ width: CGFloat) -> CGFloat { min(Measure.height(visible(s.line), Measure.text, width - 28), 170) }
    private static func meters(_ a: Agents) -> Int { max(a.limits.count, a.claude && a.showsLimits ? 1 : 0) }

    static func height(_ a: Agents, _ width: CGFloat) -> CGFloat {
        if let q = a.ask { return 126 + detail(q, width).2 }
        if !a.on { return 206 }
        if let r = a.reading { return 82 + read(r, width) }
        let rows = a.sessions.isEmpty ? 70 : CGFloat(min(3, a.sessions.count)) * 44 - 6
        return 30 + rows + (meters(a) > 0 ? CGFloat(meters(a)) * 20 + 8 : 0) + 44
    }

    var body: some View {
        Group {
            if let a = agents.ask { request(a).transition(.blurReplace) }
            else if !agents.on { offer.transition(.blurReplace) }
            else if let r = agents.reading { whole(r).transition(.blurReplace) }
            else { list.transition(.blurReplace) }
        }.animation(.open, value: agents.ask == nil).animation(.open, value: agents.on)
    }

    private var offer: some View {
        HStack(spacing: 10) {
            card("terminal", "Claude Code", ["Press Connect (changes its settings).", "Start a new Claude Code session.", "It shows up here."], agents.busy ? "Connecting" : "Connect") { agents.connect(true) }
            card("sparkle", "Ask Claude", ask.hasKey ? ["Press Ask.", "Type your question."] : ["Press Get key.", "Create a key on Claude's page.", "Copy it. FaceNotch adds it."], ask.hasKey ? "Ask" : "Get key") { if ask.hasKey { state.page = .ask } else { state.fetch(.key) } }
        }.frame(height: 176)
    }
    private func card(_ symbol: String, _ title: String, _ steps: [String], _ button: String, _ go: @escaping () -> Void) -> some View {
        Tile {
            VStack(alignment: .leading, spacing: 5) {
                HStack(spacing: 8) { Glyph(name: symbol, size: 13.5, weight: .medium); Text(title).font(.system(size: 13.5, weight: .semibold)) }
                NumberedSteps(steps: steps).padding(.top, 3)
                Spacer(minLength: 0)
                Pill(title: button, strong: true, go: go)
            }.padding(.vertical, 13)
        }
    }

    private func request(_ a: AgentAsk) -> some View {
        GeometryReader { g in
            let (text, all, tall) = Self.detail(a, g.size.width)
            VStack(alignment: .leading, spacing: 0) {
                HStack(spacing: 8) {
                    Spark(doing: .asking)
                    Text("Claude " + visible(a.what)).font(.system(size: 14, weight: .semibold))
                    Spacer()
                    Text(visible(a.project)).font(.system(size: 12)).foregroundStyle(Color.dim).truncationMode(.middle).frame(maxWidth: 160, alignment: .trailing)
                }.lineLimit(1).frame(height: 22)
                box { Text(text).font(Font(Measure.code)).fixedSize(horizontal: false, vertical: true).frame(height: tall, alignment: .topLeading).clipped() }.padding(.top, 8)
                HStack(spacing: 8) {
                    // Nobody should allow something they can't see all of. That is left to Claude Code's own window.
                    if all { Pill(title: "Allow", strong: true) { agents.answer("allow") } }
                    Pill(title: "Deny") { agents.answer("deny") }
                    Pill(title: "In its window") { agents.answer("") }
                    if !all { Text("Too long to allow from here").font(.system(size: 12)).foregroundStyle(Color.dim) }
                }.padding(.top, 10)
            }
        }
    }
    private func box<C: View>(@ViewBuilder _ c: () -> C) -> some View {
        c().frame(maxWidth: .infinity, alignment: .topLeading).padding(.horizontal, 14).padding(.vertical, 10).background(RoundedRectangle(cornerRadius: 15, style: .continuous).fill(Color.tile))
    }

    private func whole(_ s: AgentSession) -> some View {
        VStack(spacing: 8) {
            Heading(title: visible(s.project)) { withAnimation(.open) { agents.reading = nil } }
            box { ScrollView { Text(visible(s.line)).font(.system(size: 13)).textSelection(.enabled).frame(maxWidth: .infinity, alignment: .leading) }.scrollIndicators(.never) }
        }
    }

    private var list: some View {
        VStack(spacing: 0) {
            if agents.sessions.isEmpty { Empty(symbol: "moon.zzz", title: "All quiet", detail: "Sessions you start from now on show up here.").frame(height: 70).transition(.blurReplace) }
            else { VStack(spacing: 6) { ForEach(agents.sessions.prefix(3)) { row($0).transition(.opacity) } }.animation(.open, value: agents.sessions.map(\.id)) }
            if Self.meters(agents) > 0 {
                VStack(spacing: 0) {
                    ForEach(agents.limits, id: \.agent) { meter($0) }
                    if agents.limits.isEmpty { Text("Claude's limits show after its next answer in a terminal").font(.system(size: 11.5)).foregroundStyle(Color.dim).frame(height: 20) }
                }.padding(.top, 8)
            }
            Button { if ask.hasKey { state.page = .ask } else { state.settings(.ai) } } label: {
                HStack(spacing: 8) { Glyph(name: "sparkle", size: 12.5); Text("Ask Claude"); Spacer() }.font(.system(size: 12.5, weight: .medium)).foregroundStyle(Color.dim).padding(.horizontal, 14).frame(height: 34).background(Capsule().fill(Color.tile))
            }.buttonStyle(Press()).padding(.top, 10)
        }
    }
    private func row(_ s: AgentSession) -> some View {
        let long = s.doing == .done && s.line.count > 12
        return Button { if long { withAnimation(.open) { agents.reading = s } } } label: {
            HStack(spacing: 10) {
                Spark(doing: s.doing, size: 12)
                Text(Self.short(visible(s.project))).font(.system(size: 12.5, weight: .semibold)).fixedSize()
                Text(visible(s.line).replacingOccurrences(of: "\n", with: " ")).font(.system(size: 12)).foregroundStyle(s.doing == .asking || s.doing == .failed ? s.doing.tone : .white.opacity(0.65))
                Spacer(minLength: 0)
                TimelineView(.everyMinute) { t in Text((s.agent == "Claude" ? "" : s.agent + ", ") + Self.age(t.date.timeIntervalSince(s.at))).font(.system(size: 11)).foregroundStyle(.white.opacity(0.45)) }.fixedSize()
            }
            .lineLimit(1).padding(.horizontal, 13).frame(height: 38).background(RoundedRectangle(cornerRadius: 13, style: .continuous).fill(Color.tile))
        }.buttonStyle(Press()).help(long ? "Read all of it" : "")
    }
    private static func short(_ s: String) -> String { s.count > 20 ? String(s.prefix(19)) + "…" : s }
    static func age(_ s: Double) -> String { s < 60 ? "now" : s < 3600 ? "\(Int(s / 60)) min" : "\(Int(s / 3600)) h" }

    private func meter(_ l: Limits) -> some View {
        HStack(spacing: 8) {
            Text(l.agent).foregroundStyle(Color.dim).frame(width: 48, alignment: .leading)
            if let h = l.hours { part("5 h", h, l.hoursReset) }
            if let w = l.week { part("Week", w, l.weekReset) }
            Spacer(minLength: 0)
        }.font(.system(size: 11.5)).lineLimit(1).frame(height: 20).padding(.horizontal, 6)
    }
    private func part(_ n: String, _ used: Double, _ until: Date?) -> some View {
        HStack(spacing: 6) {
            ZStack { Circle().stroke(.white.opacity(0.2), lineWidth: 2.4); Circle().trim(from: 0, to: min(1, used / 100)).stroke(used > 90 ? Color.alarm : .white, style: StrokeStyle(lineWidth: 2.4, lineCap: .round)).rotationEffect(.degrees(-90)) }.frame(width: 11, height: 11)
            Text("\(n) \(Int(used.rounded()))%").fontWeight(.semibold).monospacedDigit()
            if let u = until { Text("until " + (u.timeIntervalSinceNow > 72_000 ? Words.date(u) : Words.time(u))).foregroundStyle(Color.dim) }
        }.frame(width: 190, alignment: .leading)
    }
}

/// A short question, and its answer.
struct AskPage: View {
    @ObservedObject var state: NotchState
    @ObservedObject var ask: AskState
    @FocusState private var here: Bool

    private static func room(_ a: AskState, _ width: CGFloat) -> CGFloat {
        if let t = a.trouble { return Measure.height(t, Measure.text, width - 28) + 20 }
        if a.answer.isEmpty { return a.busy ? 36 : 0 }
        return min(Measure.height(visible(a.answer), Measure.text, width - 28), 190) + 20
    }
    static func height(_ a: AskState, _ width: CGFloat) -> CGFloat {
        guard a.hasKey else { return 196 }
        let r = room(a, width)
        return 30 + 22 + 8 + (r > 0 ? r + 10 : 0) + 38
    }

    var body: some View {
        if !ask.hasKey {
            VStack(spacing: 10) {
                Text("Ask Claude needs your own API key, once").font(.system(size: 13, weight: .semibold))
                NumberedSteps(steps: ["Press Add your key.", "In Settings, press Get key.", "Create a key on Claude's page and copy it."]).frame(width: 300)
                Pill(title: "Add your key", strong: true) { state.settings(.ai) }
            }
        } else {
            GeometryReader { g in
                VStack(spacing: 0) {
                    HStack(spacing: 4) {
                        Text(ask.asked.isEmpty ? "Ask Claude" : visible(ask.asked)).font(.system(size: 13, weight: .semibold)).lineLimit(1)
                        Spacer(minLength: 12)
                        if !ask.asked.isEmpty { quiet("New") { ask.clear(); here = true } }
                        if !ask.answer.isEmpty, !ask.busy { quiet("Copy") { let b = NSPasteboard.general; b.clearContents(); let ok = b.setString(ask.answer, forType: .string); state.did(ok ? "Copied" : "Couldn't copy it", bad: !ok) } }
                        quiet("Done") { state.page = .claude }
                    }.frame(height: 22)
                    let r = Self.room(ask, g.size.width)
                    if r > 0 {
                        Group {
                            if let t = ask.trouble { Text(t).foregroundStyle(AgentSession.Doing.asking.tone).transition(.blurReplace) }
                            else if ask.answer.isEmpty { HStack(spacing: 8) { Spark(doing: .working); Text("Thinking").foregroundStyle(Color.dim) }.transition(.blurReplace) }
                            else { ScrollView { Text(visible(ask.answer)).textSelection(.enabled).frame(maxWidth: .infinity, alignment: .leading) }.scrollIndicators(.never) }
                        }
                        .font(.system(size: 13)).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading).padding(.horizontal, 14).padding(.vertical, 10).frame(height: r)
                        .background(RoundedRectangle(cornerRadius: 15, style: .continuous).fill(Color.tile)).padding(.top, 8).transition(.blurReplace)
                    }
                    HStack(spacing: 8) {
                        TextField("", text: $ask.question, prompt: Text(ask.asked.isEmpty ? "Ask something" : "Ask something about it").foregroundColor(.white.opacity(0.4))).textFieldStyle(.plain).font(.system(size: 13.5)).focused($here).onSubmit { ask.send(); here = true }
                        Button { ask.send(); here = true } label: { Image(systemName: "arrow.up").font(.system(size: 12, weight: .bold)).foregroundStyle(.black).frame(width: 26, height: 26).background(Circle().fill(.white.opacity(ask.question.isEmpty || ask.busy ? 0.35 : 1))) }.buttonStyle(Press())
                    }
                    .padding(.leading, 16).padding(.trailing, 6).frame(height: 38).background(Capsule().fill(.white.opacity(0.12))).padding(.top, r > 0 ? 10 : 8)
                }.animation(.open, value: Self.room(ask, g.size.width)).animation(.open, value: ask.asked)
            }
            .onAppear { DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) { here = true } }
        }
    }
    private func quiet(_ t: String, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 12, weight: .semibold)).foregroundStyle(Color.dim).padding(.horizontal, 6).frame(height: 22) }.buttonStyle(Press())
    }
}
