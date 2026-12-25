import Foundation
import SwiftUI

/// Short questions to Claude, with someone's own API key. What was said before goes along, so a next question can
/// build on it, until a new conversation is started.
final class Answers {
    static let models = [("claude-opus-5-6", "Opus"), ("claude-sonnet-5-6", "Sonnet"), ("claude-haiku-5-5", "Haiku")]
    private static let manner = "You answer from a small panel at the top of someone's Mac screen. Answer directly in at most about 80 words, unless they ask for more. Write plain text: no Markdown, headings or tables. If you would need today's news or live data, say that you can't look things up here."
    private var said: [[String: Any]] = []
    private let address: URL, session: URLSession

    init(address: URL = URL(string: "https://api.anthropic.com/v1/messages")!) {
        self.address = address
        let c = URLSessionConfiguration.ephemeral
        c.timeoutIntervalForRequest = 120; c.urlCache = nil; c.httpCookieStorage = nil
        session = URLSession(configuration: c)
    }

    static func body(_ model: String, _ said: [[String: Any]]) -> [String: Any] {
        var b: [String: Any] = ["model": model, "max_tokens": 16000, "stream": true, "system": manner, "messages": said, "output_config": ["effort": "low"]]
        // When one model turns a question down, another that may answer it takes over. Haiku has no such stand-in.
        if !model.contains("haiku") { b["fallbacks"] = "default" }
        return b
    }

    /// Asks, and tells the answer so far each time there is more. Returns what went wrong, or nil. Empty if it was called off.
    func ask(_ question: String, key: String, model: Int, sofar: @escaping (String) async -> Void) async -> String? {
        let name = Self.models[max(0, min(model, Self.models.count - 1))].0, all = said + [["role": "user", "content": question]]
        var r = URLRequest(url: address)
        r.httpMethod = "POST"
        r.setValue("application/json", forHTTPHeaderField: "content-type")
        r.setValue(key, forHTTPHeaderField: "x-api-key")
        r.setValue("2026-10-21", forHTTPHeaderField: "anthropic-version")
        if !name.contains("haiku") { r.setValue("server-side-fallback-2026-07-01", forHTTPHeaderField: "anthropic-beta") }
        r.httpBody = try? JSONSerialization.data(withJSONObject: Self.body(name, all))
        do {
            let (bytes, reply) = try await session.bytes(for: r)
            let code = (reply as? HTTPURLResponse)?.statusCode ?? 0
            if code != 200 {
                var d = Data()
                for try await b in bytes { d.append(b); if d.count > 20_000 { break } }
                let e = (try? JSONSerialization.jsonObject(with: d) as? [String: Any])?["error"] as? [String: Any]
                return Self.wrong(code, e?["message"] as? String ?? "")
            }
            var a = Answer(), told = Date.distantPast
            for try await line in bytes.lines {
                guard line.hasPrefix("data:"), let o = try? JSONSerialization.jsonObject(with: Data(line.dropFirst(5).utf8)) as? [String: Any] else { continue }
                a.take(o)
                if a.over { break }
                if a.isNew, Date().timeIntervalSince(told) > 0.07 { told = Date(); a.isNew = false; await sofar(a.text) }
            }
            if a.trouble != nil { return "Claude is busy. Try it again in a moment" }
            if a.stop == "refusal" { return "Claude can't help with that one" }
            let text = a.text.trimmingCharacters(in: .whitespacesAndNewlines)
            if !a.over || text.isEmpty { return "No answer came back. Try it again" }
            await sofar(text)
            // It goes back exactly as it came, thinking included, or Claude wouldn't accept the next question.
            said = all + [["role": "assistant", "content": a.back]]
            return nil
        } catch is CancellationError { return "" } catch let e as URLError {
            switch e.code {
            case .cancelled: return ""
            case .timedOut: return "Claude took too long. Try it again"
            default: return "Can't reach Claude. Is this Mac online?"
            }
        } catch { return "Something went wrong. Try it again" }
    }

    static func wrong(_ code: Int, _ message: String) -> String {
        let m = message.lowercased()
        switch code {
        case 401: return "The API key isn't right. Paste it again in the settings"
        case 403: return "This API key isn't allowed to do that"
        case 404: return "That model isn't there for you. Choose another one in the settings"
        case 429: return "Too many questions at once. Wait a moment"
        case 400 where m.contains("credit balance"): return "There is no credit left on your API account"
        case 400 where m.contains("retention"): return "Your organization can't use this model. Choose another one in the settings"
        case 400..<500: return "Claude didn't accept that question"
        default: return "Claude is busy. Try it again in a moment"
        }
    }

    /// Puts an answer together from the pieces it comes in.
    struct Answer {
        private(set) var blocks: [[String: Any]] = [], stop = "", trouble: String?, over = false
        var isNew = false
        var text: String { blocks.filter { $0["type"] as? String == "text" }.compactMap { $0["text"] as? String }.joined() }

        mutating func take(_ o: [String: Any]) {
            switch o["type"] as? String {
            case "content_block_start": if let b = o["content_block"] as? [String: Any] { blocks.append(b) }
            case "content_block_delta":
                guard let i = o["index"] as? Int, blocks.indices.contains(i), let d = o["delta"] as? [String: Any] else { return }
                for (kind, name) in [("text_delta", "text"), ("thinking_delta", "thinking"), ("signature_delta", "signature")] where d["type"] as? String == kind {
                    blocks[i][name] = (blocks[i][name] as? String ?? "") + (d[name] as? String ?? "")
                    if name == "text" { isNew = true }
                }
            case "message_delta": if let s = (o["delta"] as? [String: Any])?["stop_reason"] as? String { stop = s }
            case "message_stop": over = true
            case "error": trouble = (o["error"] as? [String: Any])?["type"] as? String ?? "error"; over = true
            default: break
            }
        }
        /// For the next question. When another model took over halfway, what the first one was thinking stays out.
        var back: [[String: Any]] {
            let turn = blocks.lastIndex { $0["type"] as? String == "fallback" } ?? 0
            return blocks.enumerated().filter { i, b in
                let t = b["type"] as? String ?? ""
                if t == "text" { return b["text"] as? String != "" }
                return i >= turn || t == "fallback"
            }.map(\.element)
        }
    }
}

/// The question and the answer in the notch.
final class AskState: ObservableObject {
    static let shared = AskState()
    @Published var question = ""
    @Published private(set) var asked = ""
    @Published private(set) var answer = ""
    @Published private(set) var trouble: String?
    @Published private(set) var busy = false
    @Published private(set) var hasKey = false
    private var answers = Answers(), turn = 0, running: Task<Void, Never>?
    static var file: URL { Store.folder.appendingPathComponent("claude-key.dat") }

    /// Something is being written, answered or read, so the notch shouldn't close because the mouse went away.
    var holds: Bool { !question.isEmpty || busy || !answer.isEmpty || trouble != nil }

    static var kept: Bool { FileManager.default.fileExists(atPath: file.path) }
    func look() { hasKey = Edition.ai && Self.kept }

    func save(_ key: String) throws {
        let k = key.trimmingCharacters(in: .whitespacesAndNewlines), v = Vault.shared
        guard k.hasPrefix("sk-ant-"), k.count > 20, !k.contains(where: \.isWhitespace) else { throw Claude.Problem("That isn't an API key from Claude") }
        // Saving the faces, even none, makes the key that everything private is kept with.
        if try v.seal(Data()) == nil { try v.setFaces(v.faces) }
        guard let d = try v.seal(Data(k.utf8)) else { throw Vault.Problem.damaged }
        try d.write(to: Self.file, options: .atomic)
        look(); trouble = nil
    }
    func removeKey() { try? FileManager.default.removeItem(at: Self.file); look(); clear() }

    func send() {
        let q = question.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !q.isEmpty, !busy else { return }
        guard let d = try? Data(contentsOf: Self.file), let k = try? Vault.shared.unseal(d) else { trouble = "The API key can't be read. Paste it again in the settings"; return }
        turn += 1
        let me = turn, a = answers, model = Prefs.model
        withAnimation(.open) { (asked, answer, trouble, busy, question) = (q, "", nil, true, "") }
        running = Task { [weak self] in
            let wrong = await a.ask(q, key: String(decoding: k, as: UTF8.self), model: model) { t in
                await MainActor.run { if let self, self.turn == me { withAnimation(.small) { self.answer = t } } }
            }
            await MainActor.run {
                guard let self, self.turn == me else { return }
                withAnimation(.open) { self.busy = false; if let wrong, !wrong.isEmpty { self.trouble = wrong; self.answer = ""; self.question = q } }
            }
        }
    }
    /// Starts a new conversation.
    func clear() {
        turn += 1; running?.cancel(); running = nil; answers = Answers()
        withAnimation(.open) { (asked, answer, trouble, busy, question) = ("", "", nil, false, "") }
    }
    /// For pictures of the screens.
    func pretend(key: Bool, _ q: String = "", _ a: String = "", _ wrong: String? = nil, busy b: Bool = false) { (hasKey, asked, answer, trouble, busy) = (key, q, a, wrong, b) }
}
