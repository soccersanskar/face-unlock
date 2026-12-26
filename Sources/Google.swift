import AppKit
import CryptoKit
import Network

/// Signing in with Google for the calendar: in the person's own browser, on Google's own page. The app never sees
/// the password. It may only read events of the person's own calendars, and keeps nothing but the key Google gives it.
final class Google {
    /// What Google knows this app by. It's put in when the app is built, so the source has none, and an app without it offers the calendar's address only.
    struct Client: Equatable {
        var id: String, secret: String?
        /// From the file that Google gives out for it.
        static func read(_ d: Data) -> Client? {
            guard let a = try? JSONSerialization.jsonObject(with: d) as? [String: Any], let i = a["installed"] as? [String: Any], let id = i["client_id"] as? String, id.hasSuffix(".apps.googleusercontent.com") else { return nil }
            return Client(id: id, secret: i["client_secret"] as? String)
        }
    }
    enum Wrong: Error, Equatable {
        /// It was signed out, by the person or by Google.
        case signedOut
        case says(String)
    }

    static let scope = "https://www.googleapis.com/auth/calendar.events.owned.readonly"
    static let door = "https://accounts.google.com/o/oauth2/v2/auth", tokens = "https://oauth2.googleapis.com/token", leaves = "https://oauth2.googleapis.com/revoke"
    static let events = "https://www.googleapis.com/calendar/v3/calendars/primary/events"
    static let own = Bundle.main.url(forResource: "google", withExtension: "json").flatMap { try? Data(contentsOf: $0) }.flatMap(Client.read)

    let client: Client
    private let web: URLSession, browse: (URL) -> Void
    private var pass: (String, Date)?
    private var ear: NWListener?, turn = 0
    init(_ c: Client, web: URLSession = URLSession(configuration: .ephemeral), browse: @escaping (URL) -> Void = { NSWorkspace.shared.open($0) }) { (client, self.web, self.browse) = (c, web, browse) }

    // MARK: Signing in

    /// Opens Google's page and waits for the browser to come back, for ten minutes at most. Gives the key to keep.
    func signIn(then: @escaping (Result<String, Wrong>) -> Void) {
        stop()
        turn += 1
        let mine = turn, state = Self.random(), proof = Self.random()
        // Only this Mac can reach it, at a place that's free right now.
        let p = NWParameters.tcp; p.requiredLocalEndpoint = .hostPort(host: "127.0.0.1", port: .any)
        guard let l = try? NWListener(using: p) else { return then(.failure(.says("Couldn't start signing in"))) }
        ear = l
        func done(_ r: Result<String, Wrong>) { guard self.turn == mine, self.ear != nil else { return }; self.stop(); then(r) }
        l.stateUpdateHandler = { [weak self, weak l] s in
            switch s {
            case .ready: if let self, self.turn == mine, let port = l?.port?.rawValue { self.browse(Self.page(self.client, "http://127.0.0.1:\(port)", state, proof)) }
            case .failed: done(.failure(.says("Couldn't start signing in")))
            default: break
            }
        }
        l.newConnectionHandler = { [weak self, weak l] c in
            c.start(queue: .main)
            Self.hear(c) { ask in
                guard let self, self.turn == mine, let port = l?.port?.rawValue else { return c.cancel() }
                switch Self.answer(ask, state) {
                case nil: Self.tell(c, 404, "Nothing here", "You can close this page.")
                case .failure(let w)?: Self.tell(c, 200, "Not connected", "You can close this page and try again in the notch."); done(.failure(w))
                case .success(let code)?:
                    Task { @MainActor in
                        do {
                            let k = try await self.trade(code, proof, "http://127.0.0.1:\(port)")
                            Self.tell(c, 200, "Connected", "Your meetings are in the notch now. You can close this page.")
                            done(.success(k))
                        } catch {
                            let w = error as? Wrong ?? .says("Can't reach Google")
                            var why = "Try again in the notch."; if case .says(let s) = w { why = s + "." }
                            Self.tell(c, 200, "Not connected", why); done(.failure(w))
                        }
                    }
                }
            }
        }
        l.start(queue: .main)
        DispatchQueue.main.asyncAfter(deadline: .now() + 600) { done(.failure(.says("Signing in took too long"))) }
    }
    func stop() { ear?.cancel(); ear = nil }

    static func page(_ c: Client, _ back: String, _ state: String, _ proof: String) -> URL {
        let sum = Data(SHA256.hash(data: Data(proof.utf8))).urlSafe
        return URL(string: door + "?" + form(["client_id": c.id, "redirect_uri": back, "response_type": "code", "scope": scope, "state": state, "code_challenge": sum, "code_challenge_method": "S256", "prompt": "consent"]))!
    }
    /// The code in what the browser asked for, if that came from the page this app opened. Nil for anything else.
    static func answer(_ ask: String, _ state: String) -> Result<String, Wrong>? {
        let w = ask.split(separator: " ")
        guard w.count >= 2, w[0] == "GET", let u = URLComponents(string: String(w[1])), u.path == "/" || u.path.isEmpty else { return nil }
        var q: [String: String] = [:]
        for i in u.queryItems ?? [] { q[i.name] = i.value }
        guard q["state"] == state else { return nil }
        if let c = q["code"], !c.isEmpty { return .success(c) }
        return .failure(.says(q["error"] == "access_denied" ? "Google Calendar wasn't connected" : "Google couldn't sign you in"))
    }
    /// The first line of what the browser asks for.
    private static func hear(_ c: NWConnection, _ so: Data = Data(), then: @escaping (String) -> Void) {
        c.receive(minimumIncompleteLength: 1, maximumLength: 8192) { d, _, end, wrong in
            let all = so + (d ?? Data())
            if let r = all.range(of: Data("\r\n\r\n".utf8)) { return then(String(decoding: all[..<r.lowerBound].prefix { $0 != 13 }, as: UTF8.self)) }
            if end || wrong != nil || all.count > 32_000 { return c.cancel() }
            hear(c, all, then: then)
        }
    }
    private static func tell(_ c: NWConnection, _ code: Int, _ title: String, _ words: String) {
        let page = """
        <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>FaceNotch</title>
        <style>body{margin:0;height:100vh;display:grid;place-items:center;background:#000;color:#fff;font:17px/1.5 -apple-system,system-ui,sans-serif;text-align:center}h1{font-size:34px;font-weight:600;letter-spacing:-.02em;margin:0 0 6px}p{margin:0;color:#98989d}</style>
        <main><h1>\(title)</h1><p>\(words)</p></main></html>
        """
        let head = "HTTP/1.1 \(code) \(code == 200 ? "OK" : "Not Found")\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: \(page.utf8.count)\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n"
        c.send(content: Data((head + page).utf8), contentContext: .finalMessage, isComplete: true, completion: .contentProcessed { _ in c.cancel() })
    }

    // MARK: Google's answers

    private func trade(_ code: String, _ proof: String, _ back: String) async throws -> String {
        let a = try await token(["grant_type": "authorization_code", "code": code, "code_verifier": proof, "redirect_uri": back])
        // On Google's page, the calendar has a box of its own that can be left empty.
        guard (a["scope"] as? String ?? "").split(separator: " ").contains(Substring(Self.scope)) else { throw Wrong.says("Tick the calendar on Google's page") }
        guard let k = a["refresh_token"] as? String else { throw Wrong.says("Google couldn't sign you in") }
        return k
    }
    private func token(_ what: [String: String]) async throws -> [String: Any] {
        var f = what; f["client_id"] = client.id
        if let s = client.secret { f["client_secret"] = s }
        let (code, d) = try await post(Self.tokens, f)
        let a = (try? JSONSerialization.jsonObject(with: d) as? [String: Any]) ?? [:]
        guard code == 200, let t = a["access_token"] as? String else { throw a["error"] as? String == "invalid_grant" ? Wrong.signedOut : Wrong.says("Can't reach Google") }
        pass = (t, Date().addingTimeInterval((a["expires_in"] as? Double ?? 3600) - 60))
        return a
    }
    private func post(_ to: String, _ f: [String: String]) async throws -> (Int, Data) {
        var r = URLRequest(url: URL(string: to)!); r.httpMethod = "POST"; r.timeoutInterval = 20
        r.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type"); r.httpBody = Data(Self.form(f).utf8)
        let (d, a) = try await web.data(for: r)
        return ((a as? HTTPURLResponse)?.statusCode ?? 0, d)
    }

    /// The meetings of the next seven days.
    func meetings(_ key: String, _ now: Date) async throws -> [Meeting] {
        for again in [false, true] {
            if pass == nil || pass!.1 < Date() || again { _ = try await token(["grant_type": "refresh_token", "refresh_token": key]) }
            let time = ISO8601DateFormatter()
            var r = URLRequest(url: URL(string: Self.events + "?" + Self.form(["singleEvents": "true", "orderBy": "startTime", "maxResults": "60", "timeMin": time.string(from: now), "timeMax": time.string(from: now.addingTimeInterval(7 * 86400)),
                "fields": "defaultReminders,items(reminders,status,eventType,summary,description,location,hangoutLink,start,end,conferenceData/entryPoints/uri,attendees(self,responseStatus))"]))!)
            r.timeoutInterval = 25; r.setValue("Bearer " + pass!.0, forHTTPHeaderField: "Authorization")
            let (d, a) = try await web.data(for: r)
            switch (a as? HTTPURLResponse)?.statusCode ?? 0 {
            case 200: guard let l = Self.read(d, now) else { throw Wrong.says("Can't read the calendar") }; return l
            case 401 where !again: continue
            case 401: throw Wrong.signedOut
            default: throw Wrong.says("Can't read the calendar")
            }
        }
        throw Wrong.signedOut
    }
    /// Whole days, cancelled ones and those the person said no to are left out.
    static func read(_ d: Data, _ now: Date) -> [Meeting]? {
        guard let a = try? JSONSerialization.jsonObject(with: d) as? [String: Any] else { return nil }
        let time = ISO8601DateFormatter(), fine = ISO8601DateFormatter(); fine.formatOptions.insert(.withFractionalSeconds)
        func date(_ v: Any?) -> Date? { ((v as? [String: Any])?["dateTime"] as? String).flatMap { time.date(from: $0) ?? fine.date(from: $0) } }
        func popups(_ v: Any?) -> [Double] { (v as? [[String: Any]] ?? []).filter { $0["method"] as? String == "popup" }.compactMap { ($0["minutes"] as? Double).map { $0 * 60 } }.filter { $0 > 0 } }
        let usual = popups(a["defaultReminders"])
        return (a["items"] as? [[String: Any]] ?? []).compactMap { e in
            guard e["status"] as? String != "cancelled", e["eventType"] as? String != "workingLocation", let from = date(e["start"]), let to = date(e["end"]), to > now else { return nil }
            if (e["attendees"] as? [[String: Any]] ?? []).contains(where: { $0["self"] as? Bool == true && $0["responseStatus"] as? String == "declined" }) { return nil }
            let title = e["summary"] as? String ?? "", ways = ((e["conferenceData"] as? [String: Any])?["entryPoints"] as? [[String: Any]] ?? []).map { $0["uri"] as? String }
            let own = e["reminders"] as? [String: Any]
            return Meeting(title: title.isEmpty ? "Busy" : title, start: from, end: to, link: Meeting.room([e["hangoutLink"] as? String] + ways + [e["location"] as? String, e["description"] as? String]), alarms: own?["useDefault"] as? Bool == true ? usual : popups(own?["overrides"]))
        }
    }

    /// Google forgets the key too.
    func leave(_ key: String) { pass = nil; Task { _ = try? await post(Self.leaves, ["token": key]) } }

    static func form(_ f: [String: String]) -> String {
        let plain = CharacterSet(charactersIn: "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~")
        return f.sorted { $0.key < $1.key }.map { $0.key + "=" + ($0.value.addingPercentEncoding(withAllowedCharacters: plain) ?? "") }.joined(separator: "&")
    }
    private static func random() -> String { SymmetricKey(size: .bits256).withUnsafeBytes { Data($0) }.urlSafe }
}

extension Data {
    var urlSafe: String { base64EncodedString().replacingOccurrences(of: "+", with: "-").replacingOccurrences(of: "/", with: "_").replacingOccurrences(of: "=", with: "") }
}
