import CryptoKit
import Foundation

/// A pretend Discord on this Mac: it answers the way the real one is documented to, and trades codes without the internet.
private final class PretendDiscord {
    let path: String
    var heard: [String] = [], form = "", renewed = 0, good = "pass-1", challenge = "", room: [String: Any]?, muted = false, deaf = false
    var refuses = false, notYours = false, notPublic = false, signedOut = false, unknown = false
    private let ear: Int32, lock = NSLock()
    private var way: Int32 = -1

    /// What the page for the codes answers.
    final class Page: URLProtocol {
        static var answer: (String) -> (Int, String) = { _ in (500, "") }
        override class func canInit(with r: URLRequest) -> Bool { true }
        override class func canonicalRequest(for r: URLRequest) -> URLRequest { r }
        override func startLoading() {
            var d = request.httpBody ?? Data()
            if let s = request.httpBodyStream {
                s.open(); var b = [UInt8](repeating: 0, count: 4096)
                while case let n = s.read(&b, maxLength: b.count), n > 0 { d.append(contentsOf: b.prefix(n)) }
                s.close()
            }
            let (code, text) = Self.answer(String(decoding: d, as: UTF8.self))
            client?.urlProtocol(self, didReceive: HTTPURLResponse(url: request.url!, statusCode: code, httpVersion: nil, headerFields: nil)!, cacheStoragePolicy: .notAllowed)
            client?.urlProtocol(self, didLoad: Data(text.utf8)); client?.urlProtocolDidFinishLoading(self)
        }
        override func stopLoading() {}
    }
    static var web: URLSession { let c = URLSessionConfiguration.ephemeral; c.protocolClasses = [Page.self]; return URLSession(configuration: c) }

    init() {
        path = FileManager.default.temporaryDirectory.appendingPathComponent("pretend-\(getpid())").path
        unlink(path)
        ear = socket(AF_UNIX, SOCK_STREAM, 0)
        var a = sockaddr_un(); a.sun_family = sa_family_t(AF_UNIX)
        withUnsafeMutableBytes(of: &a.sun_path) { $0.copyBytes(from: Array(path.utf8)) }
        _ = withUnsafePointer(to: &a) { $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { bind(ear, $0, socklen_t(MemoryLayout<sockaddr_un>.size)) } }
        listen(ear, 4)
        Page.answer = { [weak self] f in self?.trade(f) ?? (500, "") }
        Thread { [ear, weak self] in
            while case let c = accept(ear, nil, nil), c >= 0 { guard let self else { return }; self.way = c; self.serve(c); self.lock.withLock { self.way = -1; _ = Foundation.close(c) } }
        }.start()
    }
    func leave() { quit(); shutdown(ear, Int32(SHUT_RDWR)); Foundation.close(ear); unlink(path) }
    func quit() { lock.withLock { if way >= 0 { shutdown(way, Int32(SHUT_RDWR)) } } }
    func knows(_ s: String) -> Bool { lock.withLock { heard.contains(s) } }
    func forget() { lock.withLock { heard = [] } }

    private func trade(_ f: String) -> (Int, String) {
        form = f
        let q = Dictionary(f.split(separator: "&").map { p in let k = p.split(separator: "=", maxSplits: 1); return (String(k[0]), k.count > 1 ? String(k[1]).removingPercentEncoding ?? "" : "") }) { a, _ in a }
        var wrong = notPublic ? "invalid_client" : signedOut ? "invalid_grant" : ""
        let sum = Data(SHA256.hash(data: Data((q["code_verifier"] ?? "").utf8))).base64EncodedString().replacingOccurrences(of: "=", with: "").replacingOccurrences(of: "+", with: "-").replacingOccurrences(of: "/", with: "_")
        if wrong.isEmpty, q["grant_type"] == "authorization_code", sum != challenge { wrong = "invalid_request" }
        if wrong.isEmpty, q["grant_type"] == "refresh_token" { renewed += 1; good = "pass-\(renewed + 1)" }
        return wrong.isEmpty ? (200, "{\"access_token\":\"\(good)\",\"refresh_token\":\"again-\(renewed)\",\"expires_in\":604800,\"token_type\":\"Bearer\"}") : (400, "{\"error\":\"\(wrong)\"}")
    }

    private func serve(_ c: Int32) {
        func take(_ n: Int) -> [UInt8]? { var b = [UInt8](repeating: 0, count: n), at = 0; while at < n { let r = b.withUnsafeMutableBytes { read(c, $0.baseAddress! + at, n - at) }; if r <= 0 { return nil }; at += r }; return b }
        while let head = take(8) {
            let kind = head[0], n = Int(head[4]) | Int(head[5]) << 8 | Int(head[6]) << 16
            guard let text = take(n), let m = try? JSONSerialization.jsonObject(with: Data(text)) as? [String: Any] else { return }
            if kind == 4 { lock.withLock { heard.append("PONG") }; continue }
            if kind == 0 {
                if unknown { send(2, "{\"code\":4000,\"message\":\"Invalid Client ID\"}"); return }
                // In pieces, as it can come.
                send(1, "{\"cmd\":\"DISPATCH\",\"evt\":\"READY\",\"data\":{\"v\":1}}", pieces: 5); send(3, "{}"); continue
            }
            let cmd = m["cmd"] as? String ?? "", with = m["args"] as? [String: Any] ?? [:]
            lock.withLock { heard.append([cmd, m["evt"] as? String ?? "", with["channel_id"] as? String ?? ""].filter { !$0.isEmpty }.joined(separator: " ")) }
            var wrong: String?, data: Any = [String: Any]()
            func set() -> Any { ["mute": muted, "deaf": deaf, "mode": ["type": "VOICE_ACTIVITY"]] }
            switch cmd {
            case "AUTHORIZE":
                challenge = with["code_challenge"] as? String ?? ""
                if notYours { wrong = "OAuth2 Error: invalid_scope: The requested scope is invalid." } else if refuses { wrong = "OAuth2 Error: access_denied: The resource owner denied the request" } else { data = ["code": "a-code"] }
            case "AUTHENTICATE": if with["access_token"] as? String != good { wrong = "Invalid access token" }
            case "GET_VOICE_SETTINGS": data = set()
            case "SET_VOICE_SETTINGS": if let m = with["mute"] as? Bool { muted = m }; if let d = with["deaf"] as? Bool { deaf = d }; data = set()
            case "GET_SELECTED_VOICE_CHANNEL": data = room ?? NSNull()
            case "SELECT_VOICE_CHANNEL": room = nil; data = NSNull()
            default: break
            }
            let a: [String: Any] = ["cmd": cmd, "nonce": m["nonce"] ?? "", "evt": wrong == nil ? NSNull() : "ERROR", "data": wrong.map { ["code": 5000, "message": $0] } ?? data]
            send(1, String(decoding: try! JSONSerialization.data(withJSONObject: a), as: UTF8.self))
            if cmd == "SELECT_VOICE_CHANNEL" { say("VOICE_CHANNEL_SELECT", ["channel_id": NSNull()]) }
        }
    }
    private func send(_ kind: UInt8, _ text: String, pieces: Int = 1) {
        let t = Array(text.utf8), all = [kind, 0, 0, 0, UInt8(t.count & 255), UInt8(t.count >> 8 & 255), 0, 0] + t, size = (all.count + pieces - 1) / pieces
        lock.withLock { for at in stride(from: 0, to: all.count, by: size) { let p = Array(all[at..<min(all.count, at + size)]); _ = write(way, p, p.count); if pieces > 1 { usleep(10_000) } } }
    }
    func say(_ what: String, _ d: Any) { send(1, String(decoding: try! JSONSerialization.data(withJSONObject: ["cmd": "DISPATCH", "evt": what, "data": d]), as: UTF8.self)) }

    static func person(_ id: String, _ name: String, nick: String? = nil, muted: Bool = false, deaf: Bool = false) -> [String: Any] {
        ["nick": nick ?? NSNull(), "voice_state": ["mute": false, "deaf": false, "self_mute": muted, "self_deaf": deaf, "suppress": false], "user": ["id": id, "username": name, "avatar": id == "11" ? "abc123" : NSNull()] as [String: Any]]
    }
    static func channel(_ id: String, _ name: String, _ people: [String: Any]...) -> [String: Any] { ["id": id, "name": name, "type": 2, "voice_states": people] }
}

/// The connection to Discord, with everything that can go wrong. The same checks as on Windows.
enum DiscordChecks {
    static func run(_ check: (Bool, String) -> Void) {
        func who(_ title: String, _ text: String, _ app: String = "Discord") -> String? { DiscordCall.caller(Notice(app: app, title: title, text: text, more: [text])) }
        check(who("Sam", "Incoming call\u{2026}") == "Sam" && who("Sam", "Sam is calling you.") == "Sam" && who("Sam", "started a call") == "Sam" && who("Incoming Call", "Sam", "Discord Canary") == "Sam", "a call that's coming in is known by its banner")
        check(who("Sam", "mom is calling") == nil && who("Sam", "I missed your incoming call") == nil && who("Sam", "You missed a call from Sam") == nil && who("Sam", "hi") == nil && who("Sam", "Incoming call", "Mail") == nil && who("", "") == nil, "a message about calling, or another app, isn't one")
        var c = CallSense(); func look(_ r: Bool, _ p: Bool) -> Bool { c.look(records: r, plays: p) }
        check(!look(false, true) && look(true, true), "a call begins with the microphone, not with a sound"); check(look(false, true) && look(false, true) && look(false, true), "muted, it's still on")
        check(look(false, false) && look(true, false), "changing the channel doesn't end it"); check(look(false, false) && !look(false, false) && !look(false, true), "it's over when nothing is heard any more")
        let d = PretendDiscord(); defer { d.leave() }
        let id = "123456789012345678"
        var now: VoiceNow?, kept: DiscordPass?, told = 0, ready = false, wrong: Discord.Wrong?
        func until(_ so: () -> Bool) -> Bool { for _ in 0..<400 { if so() { return true }; RunLoop.main.run(until: Date().addingTimeInterval(0.01)) }; return false }
        func made(_ pass: DiscordPass? = nil, doors: [String]? = nil) -> Discord {
            let l = Discord(doors: doors ?? ["/nowhere/at-all", d.path], tokens: URL(string: "https://example.com/token")!, web: PretendDiscord.web)
            (ready, wrong) = (false, nil)
            l.told = { now = $0; told += 1 }; l.keep = { kept = $0 }; l.ready = { ready = true }; l.ended = { wrong = $0 }
            l.start(id, pass); return l
        }
        func fails(_ pass: DiscordPass? = nil, doors: [String]? = nil) -> Discord.Wrong? { let l = made(pass, doors: doors); _ = until { wrong != nil }; l.stop(); return wrong }

        var seats = Seats(), many = (0..<9).map { Talker(id: "\($0)", name: "\($0)") }
        check(seats.take(Array(many.prefix(6))).count == 6 && seats.take(many).map(\.id) == ["0", "1", "2", "3", "4"], "six fit, and with more the last place is for how many")
        many[0].talking = true; _ = seats.take(many); many[0].talking = false; many[7].talking = true
        check(seats.take(many).map(\.id) == ["0", "7", "2", "3", "4"], "who talks takes the place of the quietest, and nobody else moves")
        many[7].talking = false; check(seats.take(many).map(\.id) == ["0", "7", "2", "3", "4"] && seats.take(Array(many.prefix(2))).map(\.id) == ["0", "1"], "they keep it until they leave")
        check(Discord.app(in: " \(id)\n") == id && Discord.app(in: "12345") == nil && Discord.app(in: "12345678901234567a") == nil && Discord.app(in: "some words") == nil, "a client ID is known by its look")
        check(fails(doors: ["/nowhere/at-all"]) == .notThere, "without Discord there is nothing to do")
        d.unknown = true; check(fails().map { $0.final && $0.code == 4000 } == true, "a wrong ID says so"); d.unknown = false
        d.notYours = true; check(fails().map { $0.final && $0.words.contains("own app") } == true, "someone else's app says so"); d.notYours = false
        d.refuses = true; check(fails() == .init(words: "Discord wasn't connected", final: true), "no is no"); d.refuses = false
        d.notPublic = true; check(fails().map { $0.final && $0.words.contains("Public Client") } == true, "Public Client that is still off says so"); d.notPublic = false
        check(kept == nil && !ready, "nothing was kept from any of that")

        d.room = PretendDiscord.channel("77", "Study room", PretendDiscord.person("11", "sam", nick: "Sam"), PretendDiscord.person("12", "kim", muted: true))
        let l = made()
        check(until { ready } && kept?.app == id && kept?.access == "pass-1" && kept?.refresh == "again-0" && kept!.till > Date().addingTimeInterval(6 * 86400) && !d.form.contains("secret") && d.form.contains("code_verifier="), "the first time it asks, and keeps what it's given")
        let p = now?.room?.people ?? []
        check(now?.room?.name == "Study room" && p.map(\.name) == ["Sam", "kim"] && p.map(\.muted) == [false, true] && p.first?.picture == "https://cdn.discordapp.com/avatars/11/abc123.png?size=128" && p.last?.picture == "", "it knows the call and who's in it")
        check(until { d.knows("PONG") }, "it answers when Discord asks if it's still there")
        check(until { d.knows("SUBSCRIBE SPEAKING_STOP 77") && d.knows("SUBSCRIBE SPEAKING_START 77") }, "it listens to that channel only")
        func talks(_ id: String) -> Bool? { now?.room?.people.first { $0.id == id }?.talking }
        d.say("SPEAKING_START", ["channel_id": "77", "user_id": "11"]); check(until { talks("11") == true } && talks("12") == false, "it hears who starts talking")
        let before = told
        d.say("SPEAKING_START", ["channel_id": "77", "user_id": "11"]); d.say("SPEAKING_STOP", ["channel_id": "77", "user_id": "11"]); check(until { talks("11") == false } && told == before + 1, "and who stops, without telling the same twice")
        d.say("VOICE_STATE_CREATE", PretendDiscord.person("13", "lee")); check(until { now?.room?.people.count == 3 }, "someone comes")
        d.say("VOICE_STATE_UPDATE", PretendDiscord.person("11", "sam", nick: "Sam", deaf: true)); check(until { now?.room?.people.first?.deaf == true }, "someone deafens, and keeps their place")
        d.say("VOICE_STATE_DELETE", PretendDiscord.person("12", "kim")); check(until { now?.room?.people.map(\.id) == ["11", "13"] }, "someone leaves")
        l.mute(true); check(until { now?.muted == true } && d.muted && now?.deaf == false, "mute"); l.mute(false); check(until { now?.muted == false } && !d.muted, "unmute")
        l.deafen(true); check(until { now?.deaf == true } && d.deaf && now?.muted == true, "who is deafened is muted too, as in Discord"); l.deafen(false); _ = until { now?.deaf == false }
        d.say("VOICE_SETTINGS_UPDATE", ["mute": true, "deaf": false]); check(until { now?.muted == true }, "muted in Discord itself shows as well")

        d.room = PretendDiscord.channel("88", "", PretendDiscord.person("11", "sam")); d.say("VOICE_CHANNEL_SELECT", ["channel_id": "88"])
        check(until { now?.room?.id == "88" && d.knows("UNSUBSCRIBE SPEAKING_START 77") && d.knows("SUBSCRIBE SPEAKING_START 88") } && now?.room?.name == "Voice call", "another channel takes its place")
        d.say("SPEAKING_START", ["channel_id": "77", "user_id": "11"]); d.say("SOMETHING_NEW", ["a": [1, 2]]); d.say("VOICE_STATE_CREATE", NSNull()); d.say("VOICE_STATE_CREATE", PretendDiscord.person("14", "ana"))
        check(until { now?.room?.people.count == 2 } && talks("11") == false, "what belongs to the old one, or isn't known, does no harm")
        l.leave(); check(until { now != nil && now?.room == nil } && d.room == nil, "leaving the call")
        l.stop(); RunLoop.main.run(until: Date().addingTimeInterval(0.3)); check(wrong == nil, "stopping it isn't something that went wrong")

        d.forget(); var again = made(kept); check(until { ready } && !d.knows("AUTHORIZE") && d.renewed == 0, "the next time it just connects")
        d.quit(); check(until { wrong != nil } && wrong?.final == false, "Discord closing ends it, and it may try again"); again.stop()
        var old = kept!; old.till = Date().addingTimeInterval(-60); again = made(old); check(until { ready } && d.renewed == 1 && kept?.access == "pass-2", "an old pass is renewed"); again.stop()
        old = kept!; old.access = "stale"; again = made(old); check(until { ready } && d.renewed == 2, "so is one that Discord doesn't take any more"); again.stop()
        d.signedOut = true; check(fails(old)?.final == true, "taken back in Discord means connecting again")
    }
}
