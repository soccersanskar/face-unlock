import CryptoKit
import Foundation

/// Someone in the voice channel. The picture is where theirs is, or nothing if they have none.
struct Talker: Equatable, Identifiable { var id: String, name: String, picture = "", muted = false, deaf = false, talking = false }
/// The voice channel the person is in.
struct VoiceRoom: Equatable { var id: String, name: String, people: [Talker] }
/// What the notch knows of Discord's voice call.
struct VoiceNow: Equatable { var muted = false, deaf = false, room: VoiceRoom? }
/// Who has a place on the page. Nobody moves while there is room for all. In a full channel, whoever talks takes the place
/// of the one who has been quiet for longest.
struct Seats {
    static let most = 6
    private(set) var ids: [String] = []
    private var spoke: [String: Int] = [:], turn = 0
    mutating func take(_ all: [Talker]) -> [Talker] {
        turn += 1
        let who = Dictionary(all.map { ($0.id, $0) }) { a, _ in a }
        for p in all where p.talking { spoke[p.id] = turn }
        spoke = spoke.filter { who[$0.key] != nil }
        ids.removeAll { who[$0] == nil }
        // The last place says how many more there are.
        let places = all.count > Self.most ? Self.most - 1 : Self.most
        ids = Array(ids.prefix(places))
        for p in all where !ids.contains(p.id) {
            if ids.count < places { ids.append(p.id) }
            else if p.talking, let i = ids.indices.filter({ who[ids[$0]]?.talking != true }).min(by: { spoke[ids[$0]] ?? -1 < spoke[ids[$1]] ?? -1 }) { ids[i] = p.id }
        }
        return ids.compactMap { who[$0] }
    }
}
/// What is kept to be let in again: the app's number, and what Discord gave for it.
struct DiscordPass: Codable, Equatable { var app: String, access: String, refresh: String, till: Date }

/// The Discord app on this Mac, over the connection that it has for other apps. Discord only lets an app read and change
/// the voice call for the person who made that app, or once Discord itself has approved it. So everyone who wants this
/// makes an app of their own, which is free. Nothing here sees a password or Discord's own sign-in.
/// Everything but reading and writing happens on the main thread.
final class Discord {
    struct Wrong: Error, Equatable {
        var words: String
        /// Trying again by itself wouldn't help. The person has to do something.
        var final = false
        var code = 0
        static let lost = Wrong(words: "Lost the connection to Discord"), notThere = Wrong(words: "Start Discord first, then copy the ID again")
    }
    static let appsPage = URL(string: "https://discord.com/developers/applications")!
    /// What has to be written on the app's page. Discord never opens it for this.
    static let back = "http://localhost"
    private static let scopes = ["rpc", "rpc.voice.read", "rpc.voice.write"]
    private static let ofRoom = ["VOICE_STATE_CREATE", "VOICE_STATE_UPDATE", "VOICE_STATE_DELETE", "SPEAKING_START", "SPEAKING_STOP"]

    /// The number of an app, if that is what the text is.
    static func app(in text: String) -> String? {
        let t = text.trimmingCharacters(in: .whitespacesAndNewlines)
        return (17...20).contains(t.count) && t.allSatisfy { $0.isASCII && $0.isNumber } ? t : nil
    }
    /// Where Discord waits for other apps. The first one that answers is it.
    static var doors: [String] { (0..<10).map { FileManager.default.temporaryDirectory.appendingPathComponent("discord-ipc-\($0)").path } }

    var told: (VoiceNow) -> Void = { _ in }, keep: (DiscordPass) -> Void = { _ in }, ready: () -> Void = {}
    /// Once, when the connection is over for any reason but `stop`.
    var ended: (Wrong) -> Void = { _ in }

    private let doors: [String], tokens: URL, web: URLSession
    private var way: Way?, over = false, app = ""
    private var asked: [String: (Result<[String: Any], Wrong>) -> Void] = [:]
    private var people: [Talker] = [], talking: Set<String> = [], room: String?, roomName = "", muted = false, deaf = false, last: VoiceNow?

    /// The tests have a pretend Discord somewhere else.
    init(doors: [String] = Discord.doors, tokens: URL = URL(string: "https://discord.com/api/oauth2/token")!, web: URLSession = URLSession(configuration: .ephemeral)) { (self.doors, self.tokens, self.web) = (doors, tokens, web) }

    /// Connects, and tells what happens until Discord closes or it's stopped. Without a pass, Discord asks the person first.
    func start(_ app: String, _ pass: DiscordPass?) {
        self.app = app
        let doors = self.doors
        DispatchQueue.global(qos: .utility).async { [self] in
            var w: Way?
            for d in doors where w == nil { w = Way(d) }
            DispatchQueue.main.async { [self, w] in
                guard !over else { w?.close(); return }
                guard let w else { return end(.notThere) }
                way = w
                // It's ready as soon as Discord has said hello.
                asked["hello"] = { [weak self] r in switch r { case .success: self?.enter(pass); case .failure(let e): self?.end(e) } }
                hurry("hello", 15)
                w.hear({ [weak self] kind, d in DispatchQueue.main.async { self?.got(kind, d) } }, end: { [weak self] in DispatchQueue.main.async { self?.end(.lost) } })
                send(0, ["v": 1, "client_id": app])
            }
        }
    }
    func stop() { over = true; way?.close(); way = nil; asked = [:] }
    private func end(_ w: Wrong) { guard !over else { return }; stop(); ended(w) }

    // MARK: Being let in

    private func enter(_ pass: DiscordPass?) {
        guard let pass else { return signIn() }
        if pass.till < Date().addingTimeInterval(300) { return renew(pass) }
        ask("AUTHENTICATE", ["access_token": pass.access]) { [weak self] r in
            // It may have been taken back, or just be too old by Discord's own clock.
            if case .success = r { self?.begin() } else { self?.renew(pass) }
        }
    }
    private func renew(_ old: DiscordPass) { trade(["grant_type": "refresh_token", "refresh_token": old.refresh]) }

    /// Discord asks the person in its own window. That can take as long as they like, up to five minutes.
    private func signIn() {
        let proof = SymmetricKey(size: .init(bitCount: 384)).withUnsafeBytes { Self.safe(Data($0)) }
        ask("AUTHORIZE", ["client_id": app, "scopes": Self.scopes, "code_challenge": Self.safe(Data(SHA256.hash(data: Data(proof.utf8)))), "code_challenge_method": "S256"], seconds: 300) { [weak self] r in
            switch r {
            case .success(let d): self?.trade(["grant_type": "authorization_code", "code": Self.word(d, "code"), "code_verifier": proof])
            case .failure(let e):
                let w = e.words
                self?.end(Wrong(words: w.contains("access_denied") ? "Discord wasn't connected" : w.contains("invalid_scope") ? "That isn't your own app. Make one first"
                    : w.lowercased().contains("redirect") ? "Add the redirect http://localhost first" : "Discord said no. Check the three steps", final: true))
            }
        }
    }
    private static func safe(_ d: Data) -> String { d.base64EncodedString().replacingOccurrences(of: "=", with: "").replacingOccurrences(of: "+", with: "-").replacingOccurrences(of: "/", with: "_") }

    private func trade(_ what: [String: String]) {
        var r = URLRequest(url: tokens); r.httpMethod = "POST"; r.timeoutInterval = 20
        r.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        var plain = CharacterSet.alphanumerics; plain.insert(charactersIn: "-._~")
        r.httpBody = Data(what.merging(["client_id": app]) { a, _ in a }.map { "\($0)=\($1.addingPercentEncoding(withAllowedCharacters: plain) ?? "")" }.joined(separator: "&").utf8)
        web.dataTask(with: r) { [weak self] d, a, _ in
            let code = (a as? HTTPURLResponse)?.statusCode ?? 0, said = d.flatMap { try? JSONSerialization.jsonObject(with: $0) as? [String: Any] } ?? [:]
            DispatchQueue.main.async { [weak self] in
                guard let self, !self.over else { return }
                let access = Self.word(said, "access_token")
                guard (200..<300).contains(code), !access.isEmpty else {
                    switch Self.word(said, "error") {
                    case "invalid_client", "unauthorized_client": return self.end(Wrong(words: "Turn on Public Client, then try again", final: true))
                    case "invalid_grant": return self.end(Wrong(words: "Discord has signed the notch out", final: true))
                    default: return self.end(Wrong(words: "Can't reach Discord right now", final: (400..<500).contains(code) && code != 429))
                    }
                }
                self.keep(DiscordPass(app: self.app, access: access, refresh: Self.word(said, "refresh_token"), till: Date().addingTimeInterval((said["expires_in"] as? NSNumber)?.doubleValue ?? 3600)))
                self.ask("AUTHENTICATE", ["access_token": access]) { [weak self] r in
                    switch r { case .success: self?.begin(); case .failure(let e): self?.end(e) }
                }
            }
        }.resume()
    }

    /// Listening comes before asking for how it is now, so nothing can happen in between unseen.
    private func begin() {
        ask("SUBSCRIBE", [:], about: "VOICE_SETTINGS_UPDATE") { [weak self] r in if case .failure(let e) = r { self?.end(e) } }
        ask("SUBSCRIBE", [:], about: "VOICE_CHANNEL_SELECT")
        ask("GET_VOICE_SETTINGS", [:]) { [weak self] r in if case .success(let d) = r { self?.settings(d) } }
        ask("GET_SELECTED_VOICE_CHANNEL", [:]) { [weak self] r in
            switch r { case .success(let d): self?.enter(room: d); self?.ready(); case .failure(let e): self?.end(e) }
        }
    }

    // MARK: What the notch wants

    /// Discord keeps this only for as long as the notch is connected, so its own shortcut comes first. This is for when that did nothing.
    func mute(_ on: Bool) { ask("SET_VOICE_SETTINGS", ["mute": on]) { [weak self] r in if case .success(let d) = r { self?.settings(d) } } }
    func deafen(_ on: Bool) { ask("SET_VOICE_SETTINGS", ["deaf": on]) { [weak self] r in if case .success(let d) = r { self?.settings(d) } } }
    func leave() { ask("SELECT_VOICE_CHANNEL", ["channel_id": NSNull()]) }

    // MARK: The messages

    private func ask(_ what: String, _ with: [String: Any], about: String? = nil, seconds: Double = 15, then: @escaping (Result<[String: Any], Wrong>) -> Void = { _ in }) {
        let id = UUID().uuidString
        asked[id] = then
        hurry(id, seconds)
        var m: [String: Any] = ["cmd": what, "args": with, "nonce": id]
        if let about { m["evt"] = about }
        send(1, m)
    }
    private func hurry(_ id: String, _ seconds: Double) {
        DispatchQueue.main.asyncAfter(deadline: .now() + seconds) { [weak self] in self?.asked.removeValue(forKey: id)?(.failure(.lost)) }
    }
    private func send(_ kind: Int32, _ m: [String: Any]) { if let d = try? JSONSerialization.data(withJSONObject: m) { way?.send(kind, d) } }

    private func got(_ kind: Int32, _ d: Data) {
        guard !over, let m = try? JSONSerialization.jsonObject(with: d) as? [String: Any] else { return }
        let data = m["data"] as? [String: Any] ?? [:], about = Self.word(m, "evt")
        switch kind {
        case 3: send(4, m)
        case 2:
            let code = (m["code"] as? NSNumber)?.intValue ?? 0
            end(code == 4000 ? Wrong(words: "Discord doesn't know that ID. Copy it again", final: true, code: code) : Wrong(words: "Discord closed the connection", code: code))
        case 1:
            if let id = m["nonce"] as? String, !id.isEmpty {
                asked.removeValue(forKey: id)?(about == "ERROR" ? .failure(Wrong(words: Self.word(data, "message"), code: (data["code"] as? NSNumber)?.intValue ?? 0)) : .success(data))
            } else if about == "READY" { asked.removeValue(forKey: "hello")?(.success(data)) } else { happened(about, data) }
        default: break
        }
    }

    private func happened(_ what: String, _ d: [String: Any]) {
        // Someone can still be heard of in the channel that was just left.
        let at = Self.word(d, "channel_id"), here = room != nil && (at.isEmpty || at == room)
        switch what {
        case "VOICE_SETTINGS_UPDATE": settings(d)
        case "VOICE_CHANNEL_SELECT": if at.isEmpty { enter(room: [:]) } else { look() }
        case "VOICE_STATE_CREATE" where room != nil, "VOICE_STATE_UPDATE" where room != nil: seat(d); tell()
        case "VOICE_STATE_DELETE": let id = Self.word(d["user"] as? [String: Any] ?? [:], "id"); people.removeAll { $0.id == id }; talking.remove(id); tell()
        case "SPEAKING_START" where here: talking.insert(Self.word(d, "user_id")); tell()
        case "SPEAKING_STOP" where here: talking.remove(Self.word(d, "user_id")); tell()
        default: break
        }
    }
    private func look() { ask("GET_SELECTED_VOICE_CHANNEL", [:]) { [weak self] r in if case .success(let d) = r { self?.enter(room: d) } } }
    private func settings(_ d: [String: Any]) {
        if let m = d["mute"] as? Bool { muted = m }
        if let f = d["deaf"] as? Bool { deaf = f }
        tell()
    }
    /// Another channel, or none.
    private func enter(room d: [String: Any]) {
        let id = Self.word(d, "id")
        if id != room ?? "" {
            // What Discord says about the old one isn't wanted any more.
            if let left = room { for e in Self.ofRoom { ask("UNSUBSCRIBE", ["channel_id": left], about: e) } }
            talking = []; room = id.isEmpty ? nil : id
            if room != nil {
                for e in Self.ofRoom { ask("SUBSCRIBE", ["channel_id": id], about: e) }
                // Who came while that was being arranged is in this one.
                look()
            }
        }
        people = []; roomName = Self.word(d, "name")
        for one in d["voice_states"] as? [[String: Any]] ?? [] { seat(one) }
        tell()
    }
    private func seat(_ s: [String: Any]) {
        guard let user = s["user"] as? [String: Any] else { return }
        let id = Self.word(user, "id"), v = s["voice_state"] as? [String: Any] ?? [:], face = Self.word(user, "avatar")
        guard !id.isEmpty else { return }
        func on(_ k: String) -> Bool { v[k] as? Bool == true }
        let name = [Self.word(s, "nick"), Self.word(user, "global_name"), Self.word(user, "username")].first { !$0.isEmpty } ?? ""
        let good = !face.isEmpty && face.allSatisfy { $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "_") } && id.allSatisfy { $0.isASCII && $0.isNumber }
        let t = Talker(id: id, name: name, picture: good ? "https://cdn.discordapp.com/avatars/\(id)/\(face).png?size=128" : "", muted: on("mute") || on("self_mute") || on("suppress"), deaf: on("deaf") || on("self_deaf"))
        if let i = people.firstIndex(where: { $0.id == id }) { people[i] = t } else { people.append(t) }
    }
    private func tell() {
        let n = VoiceNow(muted: muted || deaf, deaf: deaf, room: room.map { VoiceRoom(id: $0, name: roomName.isEmpty ? "Voice call" : roomName, people: people.map { var p = $0; p.talking = talking.contains(p.id); return p }) })
        if n == last { return }
        last = n; told(n)
    }
    private static func word(_ d: [String: Any], _ k: String) -> String { d[k] as? String ?? "" }
}

/// One connection to a place on this Mac. Each message has its kind, its length, and then its text.
private final class Way {
    private let to: Int32, out = DispatchQueue(label: "discord"), lock = NSLock()
    private var closed = false, heard = false

    init?(_ path: String) {
        let s = socket(AF_UNIX, SOCK_STREAM, 0)
        guard s >= 0 else { return nil }
        var a = sockaddr_un(); a.sun_family = sa_family_t(AF_UNIX)
        let name = Array(path.utf8)
        guard name.count < MemoryLayout.size(ofValue: a.sun_path) else { Foundation.close(s); return nil }
        withUnsafeMutableBytes(of: &a.sun_path) { $0.copyBytes(from: name) }
        // Without this, Discord closing in the middle of a message would end this app.
        var yes: Int32 = 1; setsockopt(s, SOL_SOCKET, SO_NOSIGPIPE, &yes, socklen_t(MemoryLayout<Int32>.size))
        let done = withUnsafePointer(to: &a) { $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { connect(s, $0, socklen_t(MemoryLayout<sockaddr_un>.size)) } }
        guard done == 0 else { Foundation.close(s); return nil }
        to = s
    }
    func send(_ kind: Int32, _ text: Data) {
        var all = Data()
        for n in [kind, Int32(text.count)] { withUnsafeBytes(of: n.littleEndian) { all.append(contentsOf: $0) } }
        all.append(text)
        out.async { [self, all] in
            // Only this queue closes it, so it stays open for as long as this takes.
            guard !lock.withLock({ closed }) else { return }
            all.withUnsafeBytes { p in
                var at = 0
                while at < p.count { let n = write(to, p.baseAddress! + at, p.count - at); if n > 0 { at += n } else if errno != EINTR { return } }
            }
        }
    }
    /// Reads on a thread of its own, until either side closes.
    func hear(_ got: @escaping (Int32, Data) -> Void, end: @escaping () -> Void) {
        heard = true
        let t = Thread { [self] in
            func read(_ n: Int) -> Data? {
                var d = Data(count: n), at = 0
                while at < n {
                    let r = d.withUnsafeMutableBytes { Foundation.read(to, $0.baseAddress! + at, n - at) }
                    if r > 0 { at += r } else if r == 0 || errno != EINTR { return nil }
                }
                return d
            }
            func number(_ d: Data, _ i: Int) -> Int32 { Int32(littleEndian: d.withUnsafeBytes { $0.loadUnaligned(fromByteOffset: i, as: Int32.self) }) }
            while let head = read(8) {
                let n = number(head, 4)
                guard (0...16_000_000).contains(n), let text = read(Int(n)) else { break }
                got(number(head, 0), text)
            }
            end()
            shut()
        }
        t.name = "discord"; t.start()
    }
    /// Ends the reading, and that closes it.
    func close() { lock.withLock { if !closed { shutdown(to, Int32(SHUT_RDWR)) } }; if !heard { shut() } }
    /// The number may belong to another file right after this, so nothing may use it any more.
    private func shut() { out.async { [self] in lock.withLock { if !closed { closed = true; Foundation.close(to) } } } }
}

/// Whether a call is on, from the outside: Discord uses the microphone. Muted it may let go of it, but it still plays
/// the others, so a call that is on stays on until both are over.
struct CallSense {
    private(set) var on = false
    private var quiet = 0
    mutating func look(records: Bool, plays: Bool) -> Bool {
        if records { on = true }
        if records || plays { quiet = 0; return on }
        // Changing the channel takes a moment.
        quiet += 1
        if quiet >= 2 { on = false }
        return on
    }
}
