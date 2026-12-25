import AppKit
import SwiftUI

/// One session of Claude Code, as told by its hooks, or of Codex, as told by its log.
struct AgentSession: Equatable, Identifiable {
    enum Doing { case working, asking, waiting, done, failed }
    var id: String, project: String, doing: Doing, line: String, at: Date, agent = "Claude"
}

extension AgentSession.Doing {
    /// Blue while it works, green when it went well, red when it failed and yellow when it needs you, unless other colors were chosen.
    var tone: Color {
        let s = Modes.shared.style
        func one(_ i: Int) -> Color { Style.colours.indices.contains(i) ? Style.colours[i] : .white }
        switch self {
        case .working: return one(s.glowBusy)
        case .done: return one(s.glowDone)
        case .failed: return one(s.glowFail)
        case .asking: return one(s.glowAsk)
        case .waiting: return .white.opacity(0.5)
        }
    }
}

/// Claude Code wants to do something and asks first.
struct AgentAsk: Equatable { var session: String, project: String, what: String, detail: String }

/// Turns the events into something to look at.
struct Sessions {
    private var all: [String: AgentSession] = [:]

    /// The newest first. One that stopped without saying so drops out after a while.
    func list(_ now: Date = Date()) -> [AgentSession] {
        all.values.filter { now.timeIntervalSince($0.at) < ($0.doing == .working ? 900 : 10_800) }.sorted { $0.at > $1.at }
    }

    /// Returns the session if it has just finished an answer, or had to give up on it.
    mutating func feed(_ e: AgentEvent) -> AgentSession? {
        let old = all[e.session]
        // Hooks run side by side, so an older one can come in late.
        if let old, e.at < old.at { return nil }
        if e.event == "SessionEnd" { all[e.session] = nil; return nil }
        let doing: AgentSession.Doing, line: String
        switch (e.event, e.kind) {
        case ("SessionStart", _): (doing, line) = (.waiting, "Ready")
        case ("UserPromptSubmit", _): (doing, line) = (.working, "Thinking")
        case ("PreToolUse", _): (doing, line) = e.tool == "AskUserQuestion" ? (.asking, "Has a question for you") : (.working, Self.working(e.tool, e.detail))
        case ("PermissionRequest", _): (doing, line) = (.asking, e.tool == "AskUserQuestion" ? "Has a question for you" : e.tool == "ExitPlanMode" ? "Has a plan for you to check" : "Needs your OK")
        case ("Notification", "permission_prompt"): (doing, line) = (.asking, "Needs your OK")
        // This comes a minute after every answer. How that went is still what matters.
        case ("Notification", "idle_prompt"): if old?.doing == .done || old?.doing == .failed { return nil }; (doing, line) = (.waiting, "Waiting for you")
        case ("Stop", _): (doing, line) = (.done, e.detail.isEmpty ? "Done" : e.detail)
        case ("StopFailure", _): (doing, line) = (.failed, Self.wrong(e.detail))
        default: return nil // some other notification
        }
        let now = AgentSession(id: e.session, project: e.project, doing: doing, line: line, at: e.at, agent: e.agent)
        all[e.session] = now
        return doing == .done || doing == .failed ? now : nil
    }

    mutating func forget(_ agent: String) { all = all.filter { $0.value.agent != agent } }
    /// After an answer to a request, until its next event.
    mutating func answered(_ id: String, _ allowed: Bool) { all[id]?.doing = .working; all[id]?.line = allowed ? "Carrying on" : "Trying something else" }

    /// What Claude Code calls the reason, in words.
    private static func wrong(_ r: String) -> String {
        switch r {
        case "rate_limit": return "Reached the limit of the plan"
        case "authentication_failed", "oauth_org_not_allowed": return "Has to sign in again"
        case "account_on_hold", "billing_error": return "There is a problem with the account"
        case "model_not_found": return "Can't find that model"
        case "server_error": return "Claude's servers had a problem"
        case "max_output_tokens": return "The answer got too long"
        default: return "It stopped because of an error"
        }
    }
    private static func working(_ tool: String, _ d: String) -> String {
        switch tool {
        case "Bash", "PowerShell": return "Running " + d
        case "Edit", "Write", "MultiEdit", "NotebookEdit": return "Editing " + Claude.last(d)
        case "Read": return "Reading " + Claude.last(d)
        case "Grep", "Glob": return "Searching " + d
        case "WebFetch", "WebSearch": return "Looking up " + d
        case "Task", "Agent": return "Working with a helper"
        default: return "Using " + tool
        }
    }
    static func wants(_ tool: String) -> String {
        switch tool {
        case "Bash", "PowerShell": return "wants to run a command"
        case "Edit", "Write", "MultiEdit", "NotebookEdit": return "wants to change a file"
        case "Read": return "wants to read a file"
        case "WebFetch", "WebSearch": return "wants to go online"
        default: return "wants to use " + tool
        }
    }
}

private let unseen: Set<Unicode.GeneralCategory> = [.control, .format, .lineSeparator, .paragraphSeparator, .privateUse, .unassigned]
/// Text from elsewhere, with everything that can't be seen or that turns the line around written out.
func visible(_ s: String) -> String {
    var o = String.UnicodeScalarView()
    for u in s.unicodeScalars {
        if u == "\n" { o.append(u) } else if u == "\t" { o.append(contentsOf: "    ".unicodeScalars) }
        else if u == "\u{200D}" || u == "\u{FE0F}" { o.append(u) } // parts of emoji
        else if unseen.contains(u.properties.generalCategory) { o.append(contentsOf: "⟨\(String(u.value, radix: 16, uppercase: true))⟩".unicodeScalars) }
        else { o.append(u) }
    }
    return String(o)
}

/// Everything about Claude Code and Codex that the notch shows.
final class Agents: ObservableObject {
    static let shared = Agents()
    @Published private(set) var sessions: [AgentSession] = []
    @Published var limits: [Limits] = []
    @Published private(set) var ask: AgentAsk?
    /// The answer that is being read whole.
    @Published var reading: AgentSession?
    @Published private(set) var claude = Edition.ai && Prefs.claude
    @Published private(set) var codex = Edition.ai && Prefs.codex
    @Published private(set) var showsLimits = Edition.ai && Prefs.claudeLimits
    @Published private(set) var busy = false
    @Published private var seen = Date()
    /// Tells of a session that finished, failed, or needs someone.
    var news: (AgentSession) -> Void = { _ in }, wants: () -> Void = {}, settled: () -> Void = {}, away: () -> Bool = { false }
    var did: (String, Bool) -> Void = { _, _ in }, switched: () -> Void = {}
    @Published private(set) var ai = Edition.ai

    private var all = Sessions(), listener: ClaudeListener?, asks: [(AgentEvent, ClaudeListener.Wait)] = []
    private var log = Codex(), look: Timer?, pulse: Timer?
    private let work = DispatchQueue(label: "agents", qos: .utility)
    private(set) var askedAt = Date.distantPast

    var on: Bool { claude || codex }

    /// The light in the closed notch: what needs someone first, then what's running, then how the last one went until it was seen.
    var light: AgentSession.Doing? {
        if ask != nil || sessions.contains(where: { $0.doing == .asking }) { return .asking }
        if sessions.contains(where: { $0.doing == .working }) { return .working }
        return sessions.first { ($0.doing == .done || $0.doing == .failed) && $0.at > seen && Date().timeIntervalSince($0.at) < 300 }?.doing
    }
    func saw() { if light == .done || light == .failed { seen = Date() } }

    func start() {
        guard Edition.ai else { Self.leave(); return }
        if Prefs.claudeAway { comeBack() }
        if claude { listen() }
        if codex { follow() }
        beat()
    }

    /// Sessions that went quiet drop out, and the light goes out, without anything happening.
    private func beat() {
        pulse?.invalidate(); pulse = nil
        guard on else { return }
        let t = Timer(timeInterval: 15, repeats: true) { [weak self] _ in self?.fresh() }
        t.tolerance = 5
        RunLoop.main.add(t, forMode: .common); pulse = t
    }
    private func fresh() {
        let l = all.list(), now = Date()
        if l != sessions { withAnimation(.open) { sessions = l } } else if l.contains(where: { $0.doing != .waiting }) { withAnimation(.open) { objectWillChange.send() } }
        if limits.contains(where: { $0.hoursReset ?? .distantFuture < now || $0.weekReset ?? .distantFuture < now }) {
            // What was used up is there again.
            limits = limits.compactMap { (was: Limits) -> Limits? in var l = was; if l.hoursReset ?? .distantFuture < now { l.hours = nil; l.hoursReset = nil }; if l.weekReset ?? .distantFuture < now { l.week = nil; l.weekReset = nil }; return l.hours == nil && l.week == nil ? nil : l }
        }
    }

    // MARK: Claude Code

    private func listen() {
        guard listener == nil else { return }
        let l = ClaudeListener()
        l.heard = { [weak self] e in self?.heard(e) }
        l.ask = { [weak self] e, w in self?.asked(e, w) }
        l.over = { [weak self] w in self?.over(w) }
        if l.start() { listener = l } else { Log.add("Couldn't listen to Claude Code") }
    }

    func heard(_ e: AgentEvent) {
        if e.event == "Limits" { if showsLimits, let l = e.limits { used(l) }; return }
        guard e.agent == "Codex" ? codex : claude else { return }
        let was = sessions.first { $0.id == e.session }?.doing, done = all.feed(e)
        withAnimation(.open) { sessions = all.list(); if let r = reading, !sessions.contains(r) { reading = nil } }
        // Requests open the notch by themselves. Anything else that waits for an answer is told.
        if was != .asking, !here(e), let s = sessions.first(where: { $0.id == e.session && $0.doing == .asking }) { news(s) }
        // What was already finished when the notch started is no news.
        guard let done, Date().timeIntervalSince(done.at) < 20 else { return }
        if Prefs.doneSound, !away() { Chime.play(done.doing == .failed ? .bad : .good) }
        news(done)
    }

    func used(_ l: Limits) { withAnimation(.open) { limits = (limits.filter { $0.agent != l.agent } + [l]).sorted { $0.agent < $1.agent } } }

    /// Whether it can be answered here. A question or a plan needs more than a yes or no.
    private func here(_ e: AgentEvent) -> Bool { e.event == "PermissionRequest" && Prefs.claudeAnswers && !["AskUserQuestion", "ExitPlanMode"].contains(e.tool) && !away() }

    private func asked(_ e: AgentEvent, _ w: ClaudeListener.Wait) {
        guard claude, here(e) else { w.end(""); return }
        asks.append((e, w))
        if asks.count == 1 { next() }
    }
    /// One at a time. The others wait their turn, for as long as Claude Code waits for them.
    private func next() {
        guard let (e, _) = asks.first else { let was = ask != nil; withAnimation(.open) { ask = nil }; if was { settled() }; return }
        askedAt = Date()
        withAnimation(.open) { reading = nil; ask = AgentAsk(session: e.session, project: e.project, what: Sessions.wants(e.tool), detail: e.detail) }
        wants()
    }
    /// Allow, deny, or nothing to leave it to Claude Code's own window.
    func answer(_ s: String) {
        // It opens by itself, so a click that was meant for something else doesn't count.
        guard let (e, w) = asks.first, Date().timeIntervalSince(askedAt) > 0.8 else { return }
        w.end(s)
        if !s.isEmpty { all.answered(e.session, s == "allow"); withAnimation(.open) { sessions = all.list() } }
        over(w)
    }
    private func over(_ w: ClaudeListener.Wait) {
        guard let i = asks.firstIndex(where: { $0.1 === w }) else { return }
        asks.remove(at: i)
        if i == 0 { next() }
    }
    /// When the screen locks, nothing can be answered here any more.
    func dropAsks() { let l = asks; asks = []; for (_, w) in l { w.end("") }; ask = nil }

    /// All of it on or off, in the edition with only the notch. Nothing stays connected when it's off.
    func setAI(_ on: Bool) {
        guard !busy, on != ai else { return }
        func turn() { Prefs.ai = on; AskState.shared.clear(); AskState.shared.look(); withAnimation(.small) { ai = on }; switched() }
        if on {
            // Another edition may have left Claude Code disconnected. It's only connected again by hand.
            if Prefs.claudeAway { (Prefs.claude, Prefs.claudeLimits, Prefs.codex, Prefs.claudeAway) = (false, false, false, false) }
            turn(); return
        }
        if codex { setCodex(false) }
        if claude { connect(false) { ok in if ok { turn() } } } else { turn() }
    }

    func connect(_ on: Bool, then: @escaping (Bool) -> Void = { _ in }) {
        guard !busy else { return }
        busy = true
        work.async {
            var trouble: String?
            do {
                try Claude.connect(on, failures: !on || Claude.tellsFailure())
                // The limits come along. What goes wrong with them shouldn't stop the rest.
                _ = try? Claude.statusLine(on)
            } catch { trouble = error.localizedDescription }
            DispatchQueue.main.async {
                self.busy = false
                if let trouble { self.did(trouble, true); then(false); return }
                (Prefs.claude, Prefs.claudeLimits) = (on, on)
                withAnimation(.open) {
                    (self.claude, self.showsLimits) = (on, on)
                    if !on { self.all.forget("Claude"); self.sessions = self.all.list(); self.limits.removeAll { $0.agent == "Claude" } }
                }
                if on { self.listen() } else { self.dropAsks(); self.listener?.stop(); self.listener = nil }
                self.beat()
                self.did(on ? "Claude Code connected" : "Claude Code disconnected", false)
                then(true)
            }
        }
    }
    func setLimits(_ on: Bool) {
        guard !busy else { return }
        busy = true
        work.async {
            var trouble: String?
            do { try Claude.statusLine(on) } catch { trouble = error.localizedDescription }
            DispatchQueue.main.async {
                self.busy = false
                if let trouble { self.did(trouble, true); return }
                Prefs.claudeLimits = on; self.showsLimits = on
                if !on { withAnimation(.open) { self.limits.removeAll { $0.agent == "Claude" } } }
                self.did(on ? "Limits are on" : "Limits are off", false)
            }
        }
    }

    /// The edition without AI takes everything out of Claude Code's settings that the other one had put there.
    private static func leave() {
        guard Prefs.claude, !Prefs.claudeAway else { return }
        DispatchQueue.global(qos: .utility).async { do { try Claude.connect(false); try Claude.statusLine(false); Prefs.claudeAway = true } catch { Log.add(error.localizedDescription) } }
    }
    /// And when the edition with AI returns, it's as it was.
    private func comeBack() {
        Prefs.claudeAway = false
        work.async {
            do { try Claude.connect(true, failures: Claude.tellsFailure()); if Prefs.claudeLimits { try Claude.statusLine(true) } } catch {
                Log.add(error.localizedDescription)
                DispatchQueue.main.async { (Prefs.claude, Prefs.claudeLimits) = (false, false); (self.claude, self.showsLimits) = (false, false) }
            }
        }
    }

    // MARK: Codex

    func setCodex(_ on: Bool) {
        if on, !FileManager.default.fileExists(atPath: Codex.folder.deletingLastPathComponent().path) { did("Codex isn't on this Mac", true); return }
        Prefs.codex = on
        withAnimation(.open) { codex = on; if !on { all.forget("Codex"); sessions = all.list(); limits.removeAll { $0.agent == "Codex" } } }
        if on { follow() } else { look?.invalidate(); look = nil }
        beat()
        did(on ? "Codex is on" : "Codex is off", false)
    }
    private func follow() {
        guard look == nil else { return }
        log = Codex()
        let t = Timer(timeInterval: 1.5, repeats: true) { [weak self] _ in
            guard let self else { return }
            let log = self.log
            self.work.async {
                let (events, limits) = log.read()
                if events.isEmpty, limits == nil { return }
                DispatchQueue.main.async { guard self.codex else { return }; for e in events { self.heard(e) }; if let limits { self.used(limits) } }
            }
        }
        t.tolerance = 0.5
        RunLoop.main.add(t, forMode: .common); look = t
    }

    /// For pictures of the screens.
    func pretend(_ s: [AgentSession], _ l: [Limits], _ a: AgentAsk? = nil, claude c: Bool = true) { (sessions, limits, ask, claude, codex, showsLimits) = (s, l, a, c, false, c); askedAt = .distantPast; seen = .distantPast }
}
