import Foundation

/// What a hook passes on: only what the notch shows, never the whole conversation.
struct AgentEvent: Codable, Equatable {
    var session = "", project = "", event = "", tool = "", detail = "", kind = "", at = Date(), agent = "Claude"
    var limits: Limits?
}

/// How much of a plan has been used, in percent.
struct Limits: Codable, Equatable {
    var agent = "Claude", hours: Double?, hoursReset: Date?, week: Double?, weekReset: Date?
}

/// The link with Claude Code. When connected, its settings have hooks that start this app with --claude for each event.
/// That short run hands the event to the notch through a socket that only this account can open. If the notch isn't
/// there, or doesn't answer, Claude Code carries on and asks in its own window as always.
enum Claude {
    static let flag = "--claude", statusFlag = "--claude-status"
    /// How long a request waits in the notch before it goes back to Claude Code's own window.
    static let askSeconds = 60.0
    static let cut = "\n… and more, not shown here"
    private static let most = 1500
    static var socket: String { ProcessInfo.processInfo.environment["FACE_UNLOCK_SOCKET"] ?? Store.folder.appendingPathComponent("claude.sock").path }

    // MARK: The short run

    /// Whatever goes wrong here must not get in Claude Code's way, so it always ends well and says nothing.
    static func hook() {
        guard let o = try? JSONSerialization.jsonObject(with: FileHandle.standardInput.readDataToEndOfFile()) as? [String: Any], let e = event(o),
              let line = try? JSONEncoder().encode(e), let s = Wire.connect(socket) else { return }
        defer { close(s) }
        guard Wire.send(s, line + [10]), e.event == "PermissionRequest" else { return }
        guard let a = Wire.line(s, wait: askSeconds + 8), let answer = String(data: a, encoding: .utf8), let said = decision(answer) else { return }
        FileHandle.standardOutput.write(Data(said.utf8))
    }

    static func decision(_ answer: String) -> String? {
        switch answer {
        case "allow": return #"{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"allow"}}}"#
        case "deny": return #"{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"deny","message":"Denied by the user from the notch."}}}"#
        default: return nil
        }
    }

    /// The tools whose requests are told in full by one of their values.
    private static let telling = ["Bash": "command", "PowerShell": "command", "Edit": "file_path", "Write": "file_path", "MultiEdit": "file_path", "NotebookEdit": "notebook_path", "Read": "file_path", "Grep": "pattern", "Glob": "pattern", "WebFetch": "url", "WebSearch": "query"]

    static func event(_ o: [String: Any]) -> AgentEvent? {
        func get(_ n: String) -> String { o[n] as? String ?? "" }
        var e = AgentEvent(session: get("session_id"), project: last(get("cwd")), event: get("hook_event_name"), tool: get("tool_name"), kind: get("notification_type"))
        if e.event.isEmpty { return nil }
        let input = o["tool_input"] as? [String: Any] ?? [:]
        switch e.event {
        case "Stop": e.detail = get("last_assistant_message")
        case "StopFailure": e.detail = get("error")
        default: if let k = telling[e.tool] { e.detail = input[k] as? String ?? "" }
        }
        if e.event == "PermissionRequest" {
            // Someone else's tool can do anything with any of its values, so all of them are shown.
            if e.detail.isEmpty, !input.isEmpty, let d = try? JSONSerialization.data(withJSONObject: input, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]) { e.detail = String(decoding: d, as: UTF8.self) }
            if input["dangerouslyDisableSandbox"] as? Bool == true { e.detail = "Outside the sandbox:\n" + e.detail }
        }
        // Marked, so that a cut-off request can't be mistaken for the whole of it.
        if e.detail.count > most { e.detail = String(e.detail.prefix(most)) + cut }
        return e
    }

    static func last(_ path: String) -> String { path.split(separator: "/").last.map(String.init) ?? path }

    /// Claude Code's status line. Passes on how much of the plan has been used, and says it in the status line itself.
    static func status() {
        let said = FileHandle.standardInput.readDataToEndOfFile()
        // A status line that was there before still gets its turn, and its words come first.
        var theirs = Data()
        if let c = before(settings)?["command"]?.text, !c.contains(statusFlag) { theirs = others(c, said) }
        FileHandle.standardOutput.write(theirs)
        guard let l = limits(said) else { return }
        if String(decoding: theirs, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            let words = [l.hours.map { "5 h \(Int($0.rounded()))%" }, l.week.map { "week \(Int($0.rounded()))%" }].compactMap { $0 }
            FileHandle.standardOutput.write(Data(words.joined(separator: "  ").utf8))
        }
        var e = AgentEvent(event: "Limits"); e.limits = l
        guard let line = try? JSONEncoder().encode(e), let s = Wire.connect(socket) else { return }
        _ = Wire.send(s, line + [10])
        close(s)
    }

    static func limits(_ d: Data) -> Limits? {
        guard let o = try? JSONSerialization.jsonObject(with: d) as? [String: Any], let all = o["rate_limits"] as? [String: Any] else { return nil }
        func one(_ n: String) -> (Double?, Date?) {
            let w = all[n] as? [String: Any]
            return ((w?["used_percentage"] as? NSNumber)?.doubleValue, (w?["resets_at"] as? NSNumber).map { Date(timeIntervalSince1970: $0.doubleValue) })
        }
        let h = one("five_hour"), w = one("seven_day")
        return h.0 == nil && w.0 == nil ? nil : Limits(hours: h.0, hoursReset: h.1, week: w.0, weekReset: w.1)
    }

    /// Runs someone's own status line the way Claude Code does. Returns what it says.
    private static func others(_ command: String, _ said: Data) -> Data {
        let p = Process(), i = Pipe(), o = Pipe()
        p.executableURL = URL(fileURLWithPath: "/bin/sh"); p.arguments = ["-c", command]
        p.standardInput = i; p.standardOutput = o; p.standardError = FileHandle.nullDevice
        signal(SIGPIPE, SIG_IGN) // it may not want to hear it
        guard (try? p.run()) != nil else { return Data() }
        DispatchQueue.global().async { try? i.fileHandleForWriting.write(contentsOf: said); try? i.fileHandleForWriting.close() }
        DispatchQueue.global().asyncAfter(deadline: .now() + 5) { if p.isRunning { p.terminate() } }
        return o.fileHandleForReading.readDataToEndOfFile()
    }

    // MARK: Connecting

    static var settings: URL {
        let own = ProcessInfo.processInfo.environment["CLAUDE_CONFIG_DIR"].flatMap { $0.isEmpty ? nil : URL(fileURLWithPath: $0) }
        return (own ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".claude")).appendingPathComponent("settings.json")
    }
    static var exe: String { Bundle.main.executablePath ?? CommandLine.arguments[0] }
    private static let events = ["SessionStart", "UserPromptSubmit", "PreToolUse", "PermissionRequest", "Notification", "Stop", "StopFailure", "SessionEnd"]

    struct Problem: LocalizedError { var errorDescription: String?; init(_ s: String) { errorDescription = s } }

    /// Adds the hooks to Claude Code's settings, or takes them out again. Everything else in the file stays.
    /// Returns whether anything of ours was there.
    @discardableResult static func connect(_ on: Bool, exe: String = Claude.exe, file: URL = Claude.settings, failures: Bool = true) throws -> Bool {
        try change(on, file) { all in
            if let h = all["hooks"], !h.isObject { throw Problem("Can't read Claude Code's settings") }
            var hooks = all["hooks"] ?? .object([])
            let had = remove(&hooks)
            if on {
                for n in events where failures || n != "StopFailure" {
                    var h = Json.object([.init(name: "type", value: .text("command")), .init(name: "command", value: .text(exe)), .init(name: "args", value: .array([.text(flag)]))])
                    if n == "PermissionRequest" { h["timeout"] = .raw("\(Int(askSeconds) + 15)") } else { h["async"] = .raw("true"); h["timeout"] = .raw("10") }
                    hooks[n] = .array((hooks[n]?.list ?? []) + [.object([.init(name: "hooks", value: .array([h]))])])
                }
            }
            all["hooks"] = hooks == .object([]) ? nil : hooks
            return had
        }
    }

    private static func remove(_ hooks: inout Json) -> Bool {
        guard case .object(let names) = hooks else { return false }
        var found = false
        for n in names {
            guard let groups = n.value.list else { continue }
            var mine = false
            let kept: [Json] = groups.compactMap { g in
                guard let l = g["hooks"]?.list else { return g }
                let rest = l.filter { !($0["command"]?.text?.hasSuffix("/FaceNotch") == true && $0["args"]?.list?.first?.text == flag) }
                if rest.count == l.count { return g }
                mine = true
                var g = g; g["hooks"] = .array(rest)
                return rest.isEmpty ? nil : g
            }
            if mine { found = true; hooks[n.name] = kept.isEmpty ? nil : .array(kept) }
        }
        return found
    }

    /// Where someone's own status line is kept while the notch's is there.
    private static func beforeFile(_ s: URL) -> URL { s.deletingLastPathComponent().appendingPathComponent("statusline.before-notch.json") }
    private static func before(_ s: URL) -> Json? { (try? String(contentsOf: beforeFile(s), encoding: .utf8)).flatMap { Json($0) } }

    /// Puts the notch in Claude Code's status line, or takes it out. Someone's own status line keeps working, and comes back as it was.
    @discardableResult static func statusLine(_ on: Bool, exe: String = Claude.exe, file: URL = Claude.settings) throws -> Bool {
        let had = try change(on, file) { all in
            let line = all["statusLine"], ours = line?["command"]?.text?.contains(statusFlag) == true
            if on {
                var new = line?.isObject == true ? line! : .object([.init(name: "type", value: .text("command"))])
                if !ours {
                    if let line { try Data((line.written() + "\n").utf8).write(to: beforeFile(file), options: .atomic) } else { try? FileManager.default.removeItem(at: beforeFile(file)) }
                }
                // This one goes through a shell.
                new["command"] = .text("'" + exe.replacingOccurrences(of: "'", with: "'\\''") + "' " + statusFlag)
                all["statusLine"] = new
            } else if ours { all["statusLine"] = before(file) }
            return ours
        }
        if !on, had { try? FileManager.default.removeItem(at: beforeFile(file)) }
        return had
    }

    private static let changing = NSLock()
    private static func change(_ on: Bool, _ file: URL, _ body: (inout Json) throws -> Bool) throws -> Bool {
        changing.lock(); defer { changing.unlock() }
        let files = FileManager.default
        // The settings can be a link into a folder where someone keeps them all. The link has to stay one.
        let real = file.resolvingSymlinksInPath(), there = files.fileExists(atPath: real.path)
        if !there {
            if !on { return false }
            if !files.fileExists(atPath: file.deletingLastPathComponent().path) { throw Problem("Claude Code isn't on this Mac") }
        }
        var text = "{}"
        if there { guard let t = try? String(contentsOf: real, encoding: .utf8) else { throw Problem("Can't read Claude Code's settings") }; if !t.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { text = t } }
        guard var all = Json(text), all.isObject else { throw Problem("Can't read Claude Code's settings") }
        let old = all, had = try body(&all)
        if all == old { return had }
        do {
            let rights = there ? (try? files.attributesOfItem(atPath: real.path))?[.posixPermissions] : nil
            // Only of a file without the notch in it, so that a second change doesn't replace the copy of the original.
            if there, !(text.contains("/FaceNotch") && text.contains(flag)) {
                let copy = URL(fileURLWithPath: file.path + ".before-notch")
                try? files.removeItem(at: copy)
                try files.copyItem(at: real, to: copy)
            }
            try Data((all.written() + "\n").utf8).write(to: real, options: .atomic)
            if let rights { try? files.setAttributes([.posixPermissions: rights], ofItemAtPath: real.path) }
        } catch { throw Problem("Can't change Claude Code's settings") }
        return had
    }

    /// False only if this Mac has a Claude Code from before 2.1.78, which can't tell when it fails and may leave out
    /// all its settings over a name it doesn't know. It keeps itself up to date, so that's rare.
    static func tellsFailure() -> Bool {
        let home = NSHomeDirectory(), places = ["\(home)/.local/bin", "/opt/homebrew/bin", "/usr/local/bin", "\(home)/.claude/local"]
        guard let at = places.first(where: { FileManager.default.isExecutableFile(atPath: $0 + "/claude") }) else { return true }
        let p = Process(), o = Pipe()
        p.executableURL = URL(fileURLWithPath: at + "/claude"); p.arguments = ["--version"]
        p.environment = ProcessInfo.processInfo.environment.merging(["PATH": (places + ["/usr/bin", "/bin"]).joined(separator: ":")]) { $1 }
        p.standardInput = FileHandle.nullDevice; p.standardOutput = o; p.standardError = FileHandle.nullDevice
        guard (try? p.run()) != nil else { return true }
        DispatchQueue.global().asyncAfter(deadline: .now() + 10) { if p.isRunning { p.terminate() } }
        return newEnough(String(decoding: o.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self))
    }
    static func newEnough(_ said: String) -> Bool {
        let n = said.trimmingCharacters(in: .whitespacesAndNewlines).prefix { $0.isNumber || $0 == "." }.split(separator: ".").compactMap { Int($0) }
        return n.count < 3 || !n.lexicographicallyPrecedes([2, 1, 78])
    }
}

/// A Unix socket, as little of it as this needs.
enum Wire {
    private static func address(_ path: String) -> sockaddr_un? {
        var a = sockaddr_un()
        a.sun_family = sa_family_t(AF_UNIX)
        let b = Array(path.utf8)
        guard b.count < MemoryLayout.size(ofValue: a.sun_path) else { return nil }
        withUnsafeMutableBytes(of: &a.sun_path) { $0.copyBytes(from: b) }
        return a
    }
    private static func open(_ path: String, _ go: (Int32, UnsafePointer<sockaddr>, socklen_t) -> Int32) -> Int32? {
        guard var a = address(path) else { return nil }
        let s = Darwin.socket(AF_UNIX, SOCK_STREAM, 0)
        if s < 0 { return nil }
        var yes: Int32 = 1
        setsockopt(s, SOL_SOCKET, SO_NOSIGPIPE, &yes, socklen_t(MemoryLayout<Int32>.size))
        _ = fcntl(s, F_SETFD, FD_CLOEXEC)
        let r = withUnsafePointer(to: &a) { $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { go(s, $0, socklen_t(MemoryLayout<sockaddr_un>.size)) } }
        if r != 0 { close(s); return nil }
        return s
    }
    static func connect(_ path: String) -> Int32? { open(path) { Darwin.connect($0, $1, $2) } }
    static func listen(_ path: String) -> Int32? {
        unlink(path)
        guard let s = open(path, { Darwin.bind($0, $1, $2) }) else { return nil }
        chmod(path, 0o600)
        if Darwin.listen(s, 32) != 0 { close(s); return nil }
        return s
    }
    static func send(_ s: Int32, _ d: Data) -> Bool {
        var d = d
        while !d.isEmpty {
            let n = d.withUnsafeBytes { Darwin.write(s, $0.baseAddress!, $0.count) }
            if n <= 0 { if n < 0, errno == EINTR { continue }; return false }
            d = Data(d.dropFirst(n))
        }
        return true
    }
    /// One line without its end. Nil if none came in time.
    static func line(_ s: Int32, wait: Double) -> Data? {
        let end = Date().addingTimeInterval(wait); var d = Data(), b = [UInt8](repeating: 0, count: 4096)
        while d.count < 100_000 {
            let left = end.timeIntervalSinceNow
            if left <= 0 { return nil }
            var p = pollfd(fd: s, events: Int16(POLLIN), revents: 0)
            if poll(&p, 1, Int32(min(left, 60) * 1000) + 1) <= 0 { continue }
            let n = read(s, &b, b.count)
            if n <= 0 { return nil }
            d.append(contentsOf: b[0..<n])
            if let i = d.firstIndex(of: 10) { return d.prefix(upTo: i) }
        }
        return nil
    }
    /// Whether the other side has gone away.
    static func gone(_ s: Int32, wait ms: Int32) -> Bool {
        var p = pollfd(fd: s, events: Int16(POLLIN), revents: 0)
        guard poll(&p, 1, ms) > 0 else { return false }
        var b: UInt8 = 0
        return read(s, &b, 1) <= 0
    }
}

/// The notch's side of the link.
final class ClaudeListener {
    /// A request that waits for a yes or a no. An empty answer leaves it to Claude Code's own window.
    final class Wait {
        private let lock = NSLock()
        private var said: String?
        var answer: String? { lock.lock(); defer { lock.unlock() }; return said }
        func end(_ s: String) { lock.lock(); if said == nil { said = s }; lock.unlock() }
    }
    var heard: (AgentEvent) -> Void = { _ in }, ask: (AgentEvent, Wait) -> Void = { _, _ in }, over: (Wait) -> Void = { _ in }
    private var server: Int32 = -1

    /// All three are called on the main thread.
    func start(_ path: String = Claude.socket) -> Bool {
        guard server < 0, let s = Wire.listen(path) else { return server >= 0 }
        server = s
        let t = Thread { [weak self] in
            while true {
                let c = accept(s, nil, nil)
                if c < 0 { if errno == EINTR || errno == ECONNABORTED { continue }; if errno == EMFILE { sleep(1); continue }; return }
                var yes: Int32 = 1, uid = uid_t.max, gid = gid_t.max
                setsockopt(c, SOL_SOCKET, SO_NOSIGPIPE, &yes, socklen_t(MemoryLayout<Int32>.size))
                _ = fcntl(c, F_SETFD, FD_CLOEXEC)
                guard getpeereid(c, &uid, &gid) == 0, uid == getuid() else { close(c); continue }
                let own = Thread { self?.serve(c); close(c) }
                own.start()
            }
        }
        t.name = "Claude Code"; t.start()
        return true
    }
    func stop() { if server >= 0 { shutdown(server, SHUT_RDWR); close(server); server = -1 } }

    private func serve(_ c: Int32) {
        guard let d = Wire.line(c, wait: 3), let e = try? JSONDecoder().decode(AgentEvent.self, from: d) else { return }
        let w = Wait()
        DispatchQueue.main.async { self.heard(e); if e.event == "PermissionRequest" { self.ask(e, w) } }
        guard e.event == "PermissionRequest" else { return }
        let end = Date().addingTimeInterval(Claude.askSeconds)
        // If it was answered in Claude Code's own window, the other side goes away and the request with it.
        while w.answer == nil { if Date() > end || Wire.gone(c, wait: 100) { w.end("") } }
        let said = w.answer ?? ""
        DispatchQueue.main.async { self.over(w) }
        if Wire.send(c, Data((said + "\n").utf8)) { _ = Wire.gone(c, wait: 2000) }
    }
}
