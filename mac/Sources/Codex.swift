import Foundation

/// Follows Codex by reading the log it writes for each session, as it grows. It only reads. Codex doesn't write down
/// that it is waiting for an answer, so requests can't be shown or answered here.
final class Codex {
    static var folder: URL {
        let own = ProcessInfo.processInfo.environment["CODEX_HOME"].flatMap { $0.isEmpty ? nil : URL(fileURLWithPath: $0) }
        return (own ?? FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".codex")).appendingPathComponent("sessions")
    }
    private struct Log { var at: UInt64 = 0, id = "", project = "", rest = Data(), skip = false, known = false }
    private let folder: URL
    private var logs: [String: Log] = [:], scanned = Date.distantPast
    private static let most: UInt64 = 400_000

    init(_ folder: URL = Codex.folder) { self.folder = folder }

    /// Reads what is new. Returns the events, and the limits if they were mentioned.
    func read(_ now: Date = Date()) -> ([AgentEvent], Limits?) {
        var events: [AgentEvent] = [], limits: Limits?
        if now.timeIntervalSince(scanned) > 12 {
            scanned = now
            let keys: [URLResourceKey] = [.contentModificationDateKey]
            if let all = FileManager.default.enumerator(at: folder, includingPropertiesForKeys: keys) {
                for case let u as URL in all where u.pathExtension == "jsonl" && u.lastPathComponent.hasPrefix("rollout-") && logs[u.path] == nil {
                    if let d = try? u.resourceValues(forKeys: Set(keys)).contentModificationDate, now.timeIntervalSince(d) < 1200 { logs[u.path] = Log() }
                }
            }
        }
        for (path, was) in logs {
            guard let f = FileHandle(forReadingAtPath: path) else { logs[path] = nil; continue }
            defer { try? f.close() }
            var log = was
            guard let size = try? f.seekToEnd() else { continue }
            if !log.known {
                // The first line says which session it is. A long log is then picked up near its end.
                try? f.seek(toOffset: 0)
                var head = Data()
                while head.firstIndex(of: 10) == nil, head.count < 2_000_000, let more = try? f.read(upToCount: 65_536), !more.isEmpty { head.append(more) }
                guard let end = head.firstIndex(of: 10), let meta = Self.object(head[..<end])?["payload"] as? [String: Any] else { continue }
                log.known = true
                log.id = "codex " + (meta["id"] as? String ?? meta["session_id"] as? String ?? path)
                log.project = Claude.last(meta["cwd"] as? String ?? "")
                // Helpers that a session starts have a log too. The session itself says enough.
                log.skip = meta["parent_thread_id"] is String
                log.at = size > Self.most ? size - Self.most : 0
                if log.at > 0 { log.rest = Data([0]) } // begins inside a line, which can't be read
            }
            if !log.skip, size > log.at {
                try? f.seek(toOffset: log.at)
                if let more = try? f.read(upToCount: Int(4 * Self.most)), !more.isEmpty {
                    log.at += UInt64(more.count)
                    let all = log.rest + more, end = (all.lastIndex(of: 10) ?? all.startIndex - 1) + 1
                    log.rest = Data(all[end...])
                    for line in all[..<end].split(separator: 10) { Self.one(log, line, &events, &limits) }
                }
            }
            logs[path] = log
        }
        return (events, limits)
    }

    private static func object(_ d: Data) -> [String: Any]? { try? JSONSerialization.jsonObject(with: Data(d)) as? [String: Any] }
    private static let exact: ISO8601DateFormatter = { let f = ISO8601DateFormatter(); f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]; return f }()
    private static let plain = ISO8601DateFormatter()

    private static func one(_ log: Log, _ line: Data, _ events: inout [AgentEvent], _ limits: inout Limits?) {
        guard let o = object(line), let p = o["payload"] as? [String: Any] else { return }
        let stamp = o["timestamp"] as? String ?? "", at = exact.date(from: stamp) ?? plain.date(from: stamp) ?? Date()
        func add(_ name: String, _ tool: String = "", _ detail: String = "", _ kind: String = "") {
            events.append(AgentEvent(session: log.id, project: log.project, event: name, tool: tool, detail: detail.count > 1500 ? String(detail.prefix(1500)) + "…" : detail, kind: kind, at: at, agent: "Codex"))
        }
        switch (o["type"] as? String ?? "", p["type"] as? String ?? "") {
        case ("event_msg", "task_started"): add("UserPromptSubmit")
        case ("event_msg", "task_complete"): add("Stop", "", p["last_agent_message"] as? String ?? "")
        case ("event_msg", "turn_aborted"): add("Notification", "", "", "idle_prompt")
        case ("event_msg", "token_count"):
            guard let r = p["rate_limits"] as? [String: Any] else { return }
            var l = Limits(agent: "Codex")
            for n in ["primary", "secondary"] {
                // Which of the two is the week differs, so it goes by how long they are.
                guard let w = r[n] as? [String: Any], let used = (w["used_percent"] as? NSNumber)?.doubleValue else { continue }
                let reset = (w["resets_at"] as? NSNumber).map { Date(timeIntervalSince1970: $0.doubleValue) }
                if (w["window_minutes"] as? NSNumber)?.doubleValue ?? 0 > 1440 { (l.week, l.weekReset) = (used, reset) } else { (l.hours, l.hoursReset) = (used, reset) }
            }
            if l.hours != nil || l.week != nil { limits = l }
        case ("response_item", "function_call"), ("response_item", "custom_tool_call"): add("PreToolUse", "Bash", command(p))
        default: break
        }
    }

    /// What a tool call runs, as far as it can be told.
    private static func command(_ p: [String: Any]) -> String {
        let raw = p["arguments"] as? String ?? p["input"] as? String ?? ""
        if let a = object(Data(raw.utf8)) {
            for k in ["command", "cmd"] { if let l = a[k] as? [String] { return l.joined(separator: " ") }; if let s = a[k] as? String { return s } }
        }
        return p["name"] as? String ?? "a tool"
    }
}
