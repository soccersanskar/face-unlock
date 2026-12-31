import AppKit
import Network
import SwiftUI

/// Mail in the notch, from two places: the banners of mail apps and web mail, and, if the person adds one, their inbox.
/// Only who sent it and the subject are ever shown.
struct MailService: Equatable {
    var name: String, colour: Int
    /// The server and the page that makes an app password, where one is still taken. And the inbox on the web.
    var host: String?, passwords: URL?, web: URL?

    static let gmail = MailService(name: "Gmail", colour: 0xEA4335, host: "imap.gmail.com", passwords: URL(string: "https://myaccount.google.com/apppasswords"), web: URL(string: "https://mail.google.com/"))
    static let icloud = MailService(name: "iCloud Mail", colour: 0x0A84FF, host: "imap.mail.me.com", passwords: URL(string: "https://account.apple.com/account/manage"), web: URL(string: "https://www.icloud.com/mail"))
    static let yahoo = MailService(name: "Yahoo Mail", colour: 0x785ADC, host: "imap.mail.yahoo.com", passwords: URL(string: "https://login.yahoo.com/account/security"), web: URL(string: "https://mail.yahoo.com/"))
    /// Microsoft ended signing in with a password, so it comes through its notifications only.
    static let outlook = MailService(name: "Outlook", colour: 0x0078D4, web: URL(string: "https://outlook.live.com/mail/"))
    static let mail = MailService(name: "Mail", colour: 0x0A84FF)
    static let thunderbird = MailService(name: "Thunderbird", colour: 0x2B6CDE)

    /// The service of an address that can be added.
    static func of(_ address: String) -> MailService? {
        let parts = address.trimmingCharacters(in: .whitespacesAndNewlines).lowercased().split(separator: "@", omittingEmptySubsequences: false)
        guard parts.count == 2, !parts[0].isEmpty else { return nil }
        switch parts[1] {
        case "gmail.com", "googlemail.com": return gmail
        case "icloud.com", "me.com", "mac.com": return icloud
        case "yahoo.com": return yahoo
        default: return nil
        }
    }
}

enum Mail {
    private static let sites: [String: MailService] = ["mail.google.com": MailService.gmail, "outlook.live.com": .outlook, "outlook.office.com": .outlook, "outlook.office365.com": .outlook,
                                "mail.yahoo.com": .yahoo, "www.icloud.com": .icloud]
    private static let apps: [String: MailService] = ["com.apple.mail": MailService.mail, "com.microsoft.outlook": .outlook, "org.mozilla.thunderbird": .thunderbird]
    private static let names: [String: MailService] = ["Mail": MailService.mail, "Microsoft Outlook": .outlook, "Outlook": .outlook, "Thunderbird": .thunderbird]

    /// A banner that is really a mail: from a mail program, or from web mail in a browser, which names its site in a line of its own.
    /// - Parameter link: Where it leads once the banner is gone. Nil opens the program.
    static func of(_ n: Notice, bundle: String?) -> (service: MailService, from: String, subject: String, link: URL?)? {
        let words = [n.title] + n.more
        let site = words.compactMap { sites[$0.lowercased()] }.first ?? sites[n.app.lowercased()]
        let program = bundle.flatMap { apps[$0.lowercased()] } ?? names[n.app]
        guard let service = site ?? program else { return nil }
        let said = words.filter { sites[$0.lowercased()] == nil }
        // The sender comes first, then the subject. What follows is the mail itself, which is left out.
        guard said.count >= 2, let subject = said[1].split(whereSeparator: \.isNewline).first else { return nil }
        return (service, said[0], String(subject), site?.web)
    }

    /// - Parameter told: Whether the words of pop-ups are shown. Without them only the service is.
    static func card(_ service: MailService, from: String, subject: String, told: Bool, app: String = "", link: URL? = nil, notice: Notice? = nil) -> Pop {
        let about = subject.trimmingCharacters(in: .whitespacesAndNewlines)
        return Pop(symbol: "envelope", left: told ? from : service.name, right: told ? about.isEmpty ? "(no subject)" : about : "New mail", kind: .card,
                   app: app, from: service.name, light: Surface.rgb(service.colour), notice: notice, mail: true, link: link)
    }
}

/// What was told of lately, so that a mail that both places see comes up once.
struct MailSeen {
    private var list: [(what: String, inbox: Bool, key: String, at: Date)] = []
    static let lasts = 120.0
    private static func what(_ from: String, _ subject: String) -> String {
        [from, subject].map { $0.lowercased().split(whereSeparator: \.isWhitespace).joined(separator: " ") }.joined(separator: "\n")
    }
    /// The key of the card that the other place made of it just now. It counts once, so a second mail like it still comes.
    mutating func twin(_ from: String, _ subject: String, inbox: Bool, _ now: Date) -> String? {
        list.removeAll { now.timeIntervalSince($0.at) > Self.lasts }
        let w = Self.what(from, subject)
        guard let i = list.firstIndex(where: { $0.inbox != inbox && $0.what == w }) else { return nil }
        return list.remove(at: i).key
    }
    mutating func add(_ from: String, _ subject: String, inbox: Bool, key: String, _ now: Date) {
        list.append((Self.what(from, subject), inbox, key, now))
        if list.count > 40 { list.removeFirst() }
    }
}

extension NotchState {
    /// Says whether the notch shows it.
    @discardableResult func mail(_ service: MailService, from: String, subject: String, inbox: Bool, app: String = "", link: URL? = nil, notice: Notice? = nil, now: Date = Date()) -> Bool {
        if let key = mails.twin(from, subject, inbox: inbox, now) { return pop?.key == key || pile.contains { $0.key == key } }
        let p = Mail.card(service, from: from, subject: subject, told: style.alertText, app: app, link: link, notice: notice)
        show(p, for: 6)
        guard pop == p else { return false }
        mails.add(from, subject, inbox: inbox, key: p.key, now)
        return true
    }
}

// MARK: Reading the inbox

/// The words of IMAP and of a mail's headers.
enum MailText {
    /// Only what can stand between quotes, so nothing that was typed can end the line and add a command of its own.
    static func quote(_ s: String) -> String? {
        guard !s.isEmpty, s.unicodeScalars.allSatisfy({ $0.value >= 0x20 && $0.value < 0x7F }) else { return nil }
        return "\"" + s.replacingOccurrences(of: "\\", with: "\\\\").replacingOccurrences(of: "\"", with: "\\\"") + "\""
    }
    static func login(_ address: String, _ password: String) -> String? {
        guard let a = quote(address), let p = quote(password) else { return nil }
        return "LOGIN \(a) \(p)"
    }
    /// A "no" to the sign-in that has nothing to do with the password, so it's tried again.
    static func passing(_ words: String) -> Bool {
        let w = words.uppercased()
        return ["[UNAVAILABLE]", "[LIMIT]", "[INUSE]", "[SERVERBUG]", "TOO MANY", "TRY AGAIN", "TEMPORAR"].contains { w.contains($0) }
    }
    static func number(_ text: String, after key: String) -> Int? {
        guard let r = text.range(of: key, options: .caseInsensitive) else { return nil }
        return Int(text[r.upperBound...].prefix { $0.isASCII && $0.isNumber })
    }

    /// One mail in the answer to a fetch. Nil for anything else.
    static func fetched(_ a: MailAnswer) -> (uid: Int, seen: Bool, from: String, subject: String)? {
        let t = a.text.uppercased()
        guard t.hasPrefix("* "), t.contains(" FETCH "), t.contains("BODY[HEADER"), let uid = number(t, after: "UID ") else { return nil }
        var seen = false
        if let r = t.range(of: "FLAGS (") { seen = t[r.upperBound...].prefix { $0 != ")" }.contains("\\SEEN") }
        let h = headers(a.literals.first ?? Data())
        return (uid, seen, sender(h["from"] ?? ""), clean(decode(h["subject"] ?? "")))
    }
    static func headers(_ d: Data) -> [String: String] {
        // A long one goes on in lines that begin with a space.
        let flat = String(decoding: d, as: UTF8.self).replacingOccurrences(of: "\r\n", with: "\n").replacingOccurrences(of: "\n ", with: " ").replacingOccurrences(of: "\n\t", with: " ")
        var all: [String: String] = [:]
        for l in flat.split(separator: "\n") {
            guard let c = l.firstIndex(of: ":") else { continue }
            all[l[..<c].lowercased()] = l[l.index(after: c)...].trimmingCharacters(in: .whitespaces)
        }
        return all
    }
    /// The sender's name, or without one the address.
    static func sender(_ from: String) -> String {
        let f = from.trimmingCharacters(in: .whitespaces)
        var name = f, address = ""
        if f.hasSuffix(">"), let a = f.lastIndex(of: "<") {
            name = f[..<a].trimmingCharacters(in: .whitespaces); address = String(f[f.index(after: a)...].dropLast())
        } else if f.hasSuffix(")"), let a = f.firstIndex(of: "(") {
            name = String(f[f.index(after: a)...].dropLast()); address = f[..<a].trimmingCharacters(in: .whitespaces)
        }
        if name.count >= 2, name.hasPrefix("\""), name.hasSuffix("\"") { name = String(name.dropFirst().dropLast()).replacingOccurrences(of: "\\\"", with: "\"").replacingOccurrences(of: "\\\\", with: "\\") }
        name = clean(decode(name))
        if !name.isEmpty { return name }
        return address.isEmpty ? "Unknown" : clean(address)
    }
    /// Words outside of ASCII come coded, as RFC 2047 says: "=?utf-8?B?...?=".
    static func decode(_ s: String) -> String {
        guard let coded = try? NSRegularExpression(pattern: #"=\?([^?\s]+)\?([bBqQ])\?([^?]*)\?="#) else { return s }
        let t = s as NSString
        var out = "", at = 0, held = Data(), code = ""
        // Kept until the next one is another kind, as one letter can be split between two.
        func flush() { if !held.isEmpty { out += words(held, code); held = Data() } }
        for m in coded.matches(in: s, range: NSRange(location: 0, length: t.length)) {
            let between = t.substring(with: NSRange(location: at, length: m.range.location - at))
            let set = t.substring(with: m.range(at: 1)).lowercased().components(separatedBy: "*")[0]
            // Space between two coded words belongs to neither.
            if at == 0 || !between.allSatisfy(\.isWhitespace) { flush(); out += between } else if set != code { flush() }
            code = set
            let text = t.substring(with: m.range(at: 3))
            held.append(t.substring(with: m.range(at: 2)).lowercased() == "b" ? base(text) : quoted(text))
            at = NSMaxRange(m.range)
        }
        flush()
        return out + t.substring(from: at)
    }
    private static func base(_ s: String) -> Data { Data(base64Encoded: s + String(repeating: "=", count: (4 - s.count % 4) % 4)) ?? Data() }
    private static func quoted(_ s: String) -> Data {
        let b = Array(s.utf8)
        var d = Data(), i = 0
        while i < b.count {
            if b[i] == UInt8(ascii: "="), i + 2 < b.count, let v = UInt8(String(decoding: b[(i + 1)...(i + 2)], as: UTF8.self), radix: 16) { d.append(v); i += 3 }
            else { d.append(b[i] == UInt8(ascii: "_") ? 32 : b[i]); i += 1 }
        }
        return d
    }
    private static func words(_ d: Data, _ set: String) -> String {
        let known = CFStringConvertIANACharSetNameToEncoding(set as CFString)
        if known != 0xFFFF_FFFF, let s = String(data: d, encoding: String.Encoding(rawValue: CFStringConvertEncodingToNSStringEncoding(known))) { return s }
        return String(decoding: d, as: UTF8.self)
    }
    /// On one line, and not endless.
    static func clean(_ s: String) -> String {
        let one = String(String.UnicodeScalarView(s.unicodeScalars.map { (u: Unicode.Scalar) -> Unicode.Scalar in u.properties.generalCategory == .control ? " " : u }))
        return String(one.trimmingCharacters(in: .whitespacesAndNewlines).prefix(300))
    }
}

/// A line to the mail server. The tests have a pretend one.
protocol MailLine: AnyObject {
    func open() async throws
    func send(_ d: Data) async throws
    /// What came next, at least one byte. Throws once the line is closed.
    func receive() async throws -> Data
    func close()
}

enum MailWrong: Error { case closed, refused, odd }

/// TLS on port 993, with the server's certificate checked as macOS always does.
final class MailSocket: MailLine {
    private let c: NWConnection, queue = DispatchQueue(label: "mail"), lock = NSLock()
    private var closed = false

    init(_ host: String) { c = NWConnection(host: NWEndpoint.Host(host), port: 993, using: .tls) }

    func open() async throws {
        try await withCheckedThrowingContinuation { (k: CheckedContinuation<Void, Error>) in
            lock.withLock { () -> Void in
                if closed { return k.resume(throwing: MailWrong.closed) }
                // The answer is given once.
                let once = MailOnce()
                c.stateUpdateHandler = { [c] s in
                    switch s {
                    case .ready: if once.first() { k.resume() }
                    // Without a network it would wait for one. It's tried again later instead.
                    case .failed(let e), .waiting(let e): if once.first() { c.cancel(); k.resume(throwing: e) }
                    case .cancelled: if once.first() { k.resume(throwing: MailWrong.closed) }
                    default: break
                    }
                }
                c.start(queue: queue)
            }
        }
    }
    func send(_ d: Data) async throws {
        try await withCheckedThrowingContinuation { (k: CheckedContinuation<Void, Error>) in
            c.send(content: d, completion: .contentProcessed { e in if let e { k.resume(throwing: e) } else { k.resume() } })
        }
    }
    func receive() async throws -> Data {
        try await withCheckedThrowingContinuation { (k: CheckedContinuation<Data, Error>) in
            c.receive(minimumIncompleteLength: 1, maximumLength: 16_384) { d, _, _, e in
                if let d, !d.isEmpty { k.resume(returning: d) } else { k.resume(throwing: e.map { $0 as Error } ?? MailWrong.closed) }
            }
        }
    }
    func close() { lock.withLock { closed = true; c.cancel() } }
}

/// One thing the server says, with the pieces it gave by their length.
struct MailAnswer {
    var text = "", literals: [Data] = []
    /// "* 23 EXISTS": there's something new.
    var arrived: Bool { let w = text.split(separator: " "); return w.count == 3 && w[0] == "*" && w[2].uppercased() == "EXISTS" }
    var bye: Bool { text.uppercased().hasPrefix("* BYE") }
}

/// One connection: commands with their numbers, and the answers to them.
final class MailTalk {
    let line: MailLine
    private var buffer: [UInt8] = [], count = 0
    init(_ line: MailLine) { self.line = line }

    private func more() async throws {
        let d = try await line.receive()
        buffer.append(contentsOf: d)
    }
    private func row() async throws -> String {
        while true {
            if let end = buffer.firstIndex(of: 10) {
                var one = buffer[..<end]
                if one.last == 13 { one = one.dropLast() }
                let s = String(decoding: one, as: UTF8.self)
                buffer.removeFirst(end + 1)
                return s
            }
            if buffer.count > 65_536 { throw MailWrong.odd }
            try await more()
        }
    }
    private func take(_ n: Int) async throws -> Data {
        while buffer.count < n { try await more() }
        let d = Data(buffer.prefix(n))
        buffer.removeFirst(n)
        return d
    }
    func answer() async throws -> MailAnswer {
        var a = MailAnswer()
        while true {
            let r = try await row()
            guard r.hasSuffix("}"), let open = r.lastIndex(of: "{"), let n = Int(r[r.index(after: open)...].dropLast()) else { a.text += r; return a }
            guard n >= 0, n <= 262_144, a.literals.count < 20 else { throw MailWrong.odd }
            a.text += String(r[..<open])
            a.literals.append(try await take(n))
        }
    }
    /// Closes the line if the server takes longer than this, so nothing waits for ever.
    func within<T>(_ seconds: Double, _ work: () async throws -> T) async throws -> T {
        let line = self.line
        let dog = Task { try await Task.sleep(nanoseconds: UInt64(seconds * 1e9)); line.close() }
        defer { dog.cancel() }
        return try await work()
    }
    /// - Returns: Whether the server did it, and what it said about that.
    @discardableResult func command(_ what: String, patience: Double, each: (MailAnswer) -> Void = { _ in }) async throws -> (ok: Bool, words: String) {
        count += 1
        let tag = "a\(count) "
        return try await within(patience) {
            try await line.send(Data((tag + what + "\r\n").utf8))
            while true {
                let a = try await answer()
                if a.text.hasPrefix(tag) { let w = String(a.text.dropFirst(tag.count)); return (w.uppercased().hasPrefix("OK"), w) }
                if a.bye { throw MailWrong.closed }
                each(a)
            }
        }
    }
    /// Waits for the server's word that something came, for so long at most, and then asks anew.
    func idle(_ seconds: Double, patience: Double) async throws {
        count += 1
        let tag = "a\(count) ", line = self.line
        var news = false
        try await within(patience) { () async throws -> Void in
            try await line.send(Data((tag + "IDLE\r\n").utf8))
            while true {
                let a = try await answer()
                if a.text.hasPrefix("+") { return }
                if a.text.hasPrefix(tag) || a.bye { throw MailWrong.odd }
                if a.arrived { news = true }
            }
        }
        let once = MailOnce()
        func end(after s: Double) -> Task<Void, Never> {
            Task {
                if s > 0 { try? await Task.sleep(nanoseconds: UInt64(s * 1e9)) }
                if Task.isCancelled { return }
                if once.first() { try? await line.send(Data("DONE\r\n".utf8)) }
                try? await Task.sleep(nanoseconds: UInt64(patience * 1e9))
                if !Task.isCancelled { line.close() }
            }
        }
        var timer = end(after: news ? 0 : seconds), ending = news
        defer { timer.cancel() }
        while true {
            let a = try await answer()
            if a.text.hasPrefix(tag) { return }
            if a.bye { throw MailWrong.closed }
            if a.arrived, !ending { ending = true; timer.cancel(); timer = end(after: 0) }
        }
    }
}

private final class MailOnce {
    private let lock = NSLock()
    private var done = false
    func first() -> Bool { lock.withLock { defer { done = true }; return !done } }
}

enum MailState: Equatable { case connecting, on, trouble, refused }

/// Watches one inbox. It opens it for reading only, so nothing gets marked as read, and asks for nothing but who sent a
/// mail and its subject. It waits on the server's word (IDLE) and doesn't ask over and over.
final class MailInbox {
    var came: (String, String) -> Void = { _, _ in }
    var now: (MailState) -> Void = { _ in }
    private let address: String, password: String, line: () -> MailLine, again: Double, patience: Double, pause: (Double) async throws -> Void
    private let lock = NSLock()
    private var talk: MailTalk?, task: Task<Void, Never>?, last: Task<Void, Never>?
    /// Which mail is the next new one. It stays over a lost line or a sleep, so what came meanwhile is told.
    private var validity = 0, next = 0
    /// Told whenever that changes, so it can be kept until the next start of the app.
    var marked: (Int, Int) -> Void = { _, _ in }
    /// From before. Only before it starts.
    func resume(from mark: [Int]?) { if let mark, mark.count == 2 { (validity, next) = (mark[0], mark[1]) } }

    /// - Parameters:
    ///   - again: After so many seconds the waiting is begun anew, as some servers and routers forget about it.
    ///   - patience: So long an answer may take.
    init(address: String, password: String, again: Double = 540, patience: Double = 30,
         pause: @escaping (Double) async throws -> Void = { try await Task.sleep(nanoseconds: UInt64($0 * 1e9)) }, line: @escaping () -> MailLine) {
        (self.address, self.password, self.again, self.patience, self.pause, self.line) = (address, password, again, patience, pause, line)
    }

    /// Both from the main thread.
    func start() {
        guard task == nil else { return }
        let before = last
        task = Task.detached { [self] in await before?.value; await watch() }
    }
    func stop() {
        guard let t = task else { return }
        t.cancel(); last = t; task = nil
        lock.withLock { talk }?.line.close()
    }

    /// Ends when stopped, or when the password is refused: trying again would only get the account locked.
    func watch() async {
        var wait = 2.0
        while !Task.isCancelled {
            let t = MailTalk(line())
            lock.withLock { talk = t }
            if Task.isCancelled { t.line.close(); return }
            let began = Date()
            now(.connecting)
            do { try await session(t) }
            catch MailWrong.refused { t.line.close(); if !Task.isCancelled { now(.refused) }; return }
            catch {}
            t.line.close()
            if Task.isCancelled { return }
            // One that drops right after the sign-in isn't tried every other second.
            if Date().timeIntervalSince(began) > 60 { wait = 2 }
            now(.trouble)
            try? await pause(wait)
            wait = min(wait * 2, 300)
        }
    }

    private func session(_ t: MailTalk) async throws {
        try await t.within(patience) { () async throws -> Void in
            try await t.line.open()
            let hello = try await t.answer().text.uppercased()
            guard hello.hasPrefix("* OK") else { throw MailWrong.odd }
        }
        guard let login = MailText.login(address, password) else { throw MailWrong.refused }
        let signed = try await t.command(login, patience: patience)
        if !signed.ok { throw signed.words.uppercased().hasPrefix("NO") && !MailText.passing(signed.words) ? MailWrong.refused : MailWrong.odd }
        var idles = false
        try await t.command("CAPABILITY", patience: patience) { a in if a.text.uppercased().hasPrefix("* CAPABILITY"), a.text.uppercased().split(separator: " ").contains("IDLE") { idles = true } }
        var valid = 0, upcoming = 0
        let opened = try await t.command("EXAMINE INBOX", patience: patience) { a in
            if let v = MailText.number(a.text, after: "[UIDVALIDITY ") { valid = v }
            if let v = MailText.number(a.text, after: "[UIDNEXT ") { upcoming = v }
        }
        guard opened.ok else { throw MailWrong.odd }
        if upcoming == 0 {
            upcoming = 1
            try await t.command("UID FETCH * (UID)", patience: patience) { a in if let u = MailText.number(a.text, after: "UID ") { upcoming = max(upcoming, u + 1) } }
        }
        // The first time, what is there already is no news.
        if valid != validity || next == 0 { (validity, next) = (valid, upcoming); marked(validity, next) }
        now(.on)
        while !Task.isCancelled {
            var fresh: [(uid: Int, from: String, subject: String)] = [], top = next - 1, more = false
            let got = try await t.command("UID FETCH \(next):* (UID FLAGS BODY.PEEK[HEADER.FIELDS (FROM SUBJECT)])", patience: max(patience, 120)) { a in
                if a.arrived { more = true }
                // "n:*" also gives the last one when nothing is new.
                guard let m = MailText.fetched(a), m.uid >= next else { return }
                top = max(top, m.uid)
                if !m.seen { fresh.append((m.uid, m.from, m.subject)) }
                if fresh.count > 50 { fresh = Array(fresh.sorted { $0.uid < $1.uid }.suffix(3)) }
            }
            guard got.ok else { throw MailWrong.odd }
            if Task.isCancelled { return }
            if next != top + 1 { next = top + 1; marked(validity, next) }
            for m in fresh.sorted(by: { $0.uid < $1.uid }).suffix(3) { came(m.from, m.subject) }
            if more { continue }
            if idles { try await t.idle(again, patience: patience) }
            else { try await pause(120); try await t.command("NOOP", patience: patience) }
        }
    }
}

// MARK: The accounts

/// The inboxes that were added. Their passwords are kept like the calendar's address, and go nowhere but to their server.
final class MailAccounts: ObservableObject {
    static let shared = MailAccounts()
    private struct Account: Codable { var address: String, password: String }
    struct Row: Identifiable, Equatable { var address: String, state: MailState; var id: String { address } }
    @Published private(set) var rows: [Row] = []
    /// Something is kept, but the key that opens it is gone.
    @Published private(set) var unreadable = false
    var came: (MailService, String, String) -> Void = { _, _, _ in }
    var refused: (MailService) -> Void = { _ in }
    private var accounts: [Account] = [], inboxes: [String: MailInbox] = [:], asleep = false, watching = false
    static var file: URL { Store.folder.appendingPathComponent("mail.dat") }
    /// Up to which mail each inbox has been told.
    private static var marks: [String: [Int]] {
        get { UserDefaults.standard.dictionary(forKey: "mailMarks") as? [String: [Int]] ?? [:] }
        set { UserDefaults.standard.set(newValue, forKey: "mailMarks") }
    }

    func start() {
        guard !watching else { return }
        watching = true
        if let d = try? Data(contentsOf: Self.file) {
            if let k = try? Vault.shared.unseal(d), let l = try? JSONDecoder().decode([Account].self, from: k) { accounts = l } else { unreadable = true }
        }
        let w = NSWorkspace.shared.notificationCenter
        w.addObserver(forName: NSWorkspace.willSleepNotification, object: nil, queue: .main) { [weak self] _ in
            guard let self else { return }
            self.asleep = true; self.inboxes.values.forEach { $0.stop() }
        }
        w.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: .main) { [weak self] _ in
            self?.asleep = false
            // The network takes a moment to be back.
            DispatchQueue.main.asyncAfter(deadline: .now() + 5) { self?.resume() }
        }
        rows = accounts.map { Row(address: $0.address, state: .connecting) }
        accounts.forEach(open)
    }
    private func resume() {
        guard !asleep else { return }
        // One whose password was refused stays as it is.
        for r in rows where r.state != .refused { inboxes[r.address]?.start() }
    }
    private func open(_ a: Account) {
        guard let service = MailService.of(a.address), let host = service.host else { return }
        let inbox = MailInbox(address: a.address, password: a.password) { MailSocket(host) }
        let address = a.address
        inbox.resume(from: Self.marks[address])
        inbox.marked = { v, n in DispatchQueue.main.async { if self.accounts.contains(where: { $0.address == address }) { Self.marks[address] = [v, n] } } }
        inbox.came = { [weak self, weak inbox] from, subject in
            DispatchQueue.main.async { guard let self, let inbox, self.inboxes[address] === inbox else { return }; self.came(service, from, subject) }
        }
        inbox.now = { [weak self, weak inbox] state in
            DispatchQueue.main.async {
                guard let self, let inbox, self.inboxes[address] === inbox, let i = self.rows.firstIndex(where: { $0.address == address }), self.rows[i].state != state else { return }
                // While it tries again, it goes on saying that the server can't be reached.
                if state == .connecting, self.rows[i].state == .trouble { return }
                self.rows[i].state = state
                if state == .refused { self.refused(service) }
            }
        }
        inboxes[address] = inbox
        if !asleep { inbox.start() }
    }

    /// What was typed, as it's sent. Google shows its app passwords in groups with spaces between.
    static func tidy(_ address: String, _ password: String) -> (address: String, password: String) {
        (address.trimmingCharacters(in: .whitespacesAndNewlines).lowercased(),
         password.trimmingCharacters(in: .whitespacesAndNewlines).replacingOccurrences(of: " ", with: "").replacingOccurrences(of: "\u{00A0}", with: ""))
    }
    /// Nil when it was added, or what's wrong.
    func add(_ typed: String, _ secret: String) -> String? {
        let t = Self.tidy(typed, secret)
        guard MailService.of(t.address) != nil else { return "Gmail, iCloud or Yahoo addresses only" }
        guard MailText.login(t.address, t.password) != nil else { return "Paste the app password as it was shown" }
        let l = accounts.filter { $0.address != t.address } + [Account(address: t.address, password: t.password)]
        guard keep(l) else { return "Couldn't save it" }
        inboxes.removeValue(forKey: t.address)?.stop()
        accounts = l; unreadable = false
        rows = rows.filter { $0.address != t.address } + [Row(address: t.address, state: .connecting)]
        open(Account(address: t.address, password: t.password))
        return nil
    }
    func remove(_ address: String) {
        inboxes.removeValue(forKey: address)?.stop()
        accounts.removeAll { $0.address == address }
        Self.marks[address] = nil
        rows.removeAll { $0.address == address }
        if accounts.isEmpty || !keep(accounts) { try? FileManager.default.removeItem(at: Self.file) }
        unreadable = false
    }
    /// Before the key that opens them is deleted.
    func forget() {
        inboxes.values.forEach { $0.stop() }
        inboxes = [:]; accounts = []; rows = []; unreadable = false
        Self.marks = [:]
        try? FileManager.default.removeItem(at: Self.file)
    }
    private func keep(_ l: [Account]) -> Bool {
        do {
            let v = Vault.shared
            if try v.seal(Data()) == nil { try v.setFaces(v.faces) }
            guard let d = try v.seal(JSONEncoder().encode(l)) else { return false }
            try d.write(to: Self.file, options: .atomic)
            return true
        } catch { return false }
    }
}

// MARK: In the settings

/// An address and its app password, with what that password can do.
struct MailAdd: View {
    var say: (String, Bool) -> Void
    @State private var address = ""
    @State private var password = ""
    var body: some View {
        let service = MailService.of(address)
        VStack(alignment: .leading, spacing: 10) {
            Text("Add account").font(.system(size: 14, weight: .medium))
            Text("Optional. It needs an app password, not your usual sign-in. An app password can open your whole mailbox. FaceNotch only reads who sent a mail and its subject, and you can revoke the password any time. Gmail needs 2-step verification, and work or school accounts may not allow it.")
                .font(.system(size: 12)).foregroundStyle(Color.dim).fixedSize(horizontal: false, vertical: true)
            field { TextField("", text: $address, prompt: Text("Gmail, iCloud or Yahoo address").foregroundColor(.white.opacity(0.35))) }
            field { SecureField("", text: $password, prompt: Text("App password").foregroundColor(.white.opacity(0.35))).onSubmit(add) }
            HStack(spacing: 8) {
                Text("Make an app password").font(.system(size: 12)).foregroundStyle(Color.dim)
                ForEach(service.map { [$0] } ?? [.gmail, .icloud, .yahoo], id: \.name) { s in
                    Chip(s.name, on: false) { if let u = s.passwords { NSWorkspace.shared.open(u) } }
                }
                Spacer(minLength: 0)
                Button(action: add) { Text("Add").font(.system(size: 13, weight: .semibold)).foregroundStyle(.black).padding(.horizontal, 18).frame(height: 30).background(Capsule().fill(.white)) }
                    .buttonStyle(Press()).disabled(address.isEmpty || password.isEmpty).opacity(address.isEmpty || password.isEmpty ? 0.45 : 1)
            }
        }
        .padding(18).frame(maxWidth: .infinity, alignment: .leading)
        .background(Surface.rgb(0x1E1E23)).clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
    }
    private func field<V: View>(@ViewBuilder _ inside: () -> V) -> some View {
        inside().textFieldStyle(.plain).font(.system(size: 13)).padding(.horizontal, 11).frame(height: 32).background(RoundedRectangle(cornerRadius: 10, style: .continuous).fill(.white.opacity(0.09)))
    }
    private func add() {
        guard !address.isEmpty, !password.isEmpty else { return }
        if let wrong = MailAccounts.shared.add(address, password) { say(wrong, true) } else { address = ""; password = ""; say("Account added", false) }
    }
}
