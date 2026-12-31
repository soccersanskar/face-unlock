import Foundation

/// A pretend mail server: it answers the few commands the way IMAP says, without a network.
private final class PretendPost {
    struct Letter { var uid: Int, from: String, subject: String, seen = false }
    private let lock = NSLock()
    private var letters: [Letter] = [Letter(uid: 7, from: "Old <old@example.com>", subject: "Was there before")]
    private var said: [String] = [], open: PretendLine?

    var heard: [String] { lock.withLock { said } }
    func times(_ start: String) -> Int { heard.filter { $0.hasPrefix(start) }.count }
    /// What arrives, all at once.
    func deliver(_ new: [(String, String)], seen: Bool = false) {
        let (line, n): (PretendLine?, Int) = lock.withLock { () -> (PretendLine?, Int) in
            for (from, subject) in new { letters.append(Letter(uid: (letters.last?.uid ?? 0) + 1, from: from, subject: subject, seen: seen)) }
            return (open, letters.count)
        }
        line?.put("* \(n) EXISTS\r\n")
    }
    func drop() { lock.withLock { open }?.close() }
    func line() -> PretendLine { let l = PretendLine(self); lock.withLock { open = l }; return l }

    fileprivate func hear(_ text: String, _ line: PretendLine) {
        if text == "DONE" { lock.withLock { said.append("DONE") }; line.put("\(line.waiting) OK IDLE done\r\n"); return }
        guard let space = text.firstIndex(of: " ") else { return }
        let tag = String(text[..<space]), what = String(text[text.index(after: space)...])
        let all = lock.withLock { () -> [Letter] in said.append(what); return letters }
        let done = "\(tag) OK done\r\n"
        if what.hasPrefix("LOGIN ") { line.put(what == #"LOGIN "me@gmail.com" "right""# ? done : "\(tag) NO [AUTHENTICATIONFAILED] Invalid credentials\r\n") }
        else if what == "CAPABILITY" { line.put("* CAPABILITY IMAP4rev1 IDLE\r\n" + done) }
        else if what == "EXAMINE INBOX" { line.put("* \(all.count) EXISTS\r\n* OK [UIDVALIDITY 3] ok\r\n* OK [UIDNEXT \((all.last?.uid ?? 0) + 1)] ok\r\n\(tag) OK [READ-ONLY] done\r\n") }
        else if what == "IDLE" { line.waiting = tag; line.put("+ idling\r\n") }
        else if what.hasPrefix("UID FETCH ") {
            let from = MailText.number(what, after: "UID FETCH ") ?? 1
            var found = all.filter { $0.uid >= from }
            // As a real one does, "n:*" gives the last mail when nothing is that new.
            if found.isEmpty, let l = all.last { found = [l] }
            for l in found {
                let head = "From: \(l.from)\r\nSubject: \(l.subject)\r\n\r\n"
                line.put("* \(l.uid) FETCH (FLAGS (\(l.seen ? "\\Seen" : "")) BODY[HEADER.FIELDS (FROM SUBJECT)] {\(head.utf8.count)}\r\n" + head + " UID \(l.uid))\r\n")
            }
            line.put(done)
        } else { line.put(done) }
    }
}

private final class PretendLine: MailLine {
    private let post: PretendPost, lock = NSLock()
    private var out: [Data] = [], waiter: CheckedContinuation<Data, Error>?, closed = false
    var waiting = ""
    init(_ post: PretendPost) { self.post = post }

    func put(_ s: String) {
        lock.withLock { () -> Void in
            // In pieces, as it can come.
            let d = Array(s.utf8)
            for i in stride(from: 0, to: d.count, by: 11) { out.append(Data(d[i..<min(d.count, i + 11)])) }
            if let w = waiter, !out.isEmpty { waiter = nil; w.resume(returning: out.removeFirst()) }
        }
    }
    func open() async throws { put("* OK ready\r\n") }
    func send(_ d: Data) async throws {
        if lock.withLock({ closed }) { throw MailWrong.closed }
        post.hear(String(decoding: d, as: UTF8.self).trimmingCharacters(in: .newlines), self)
    }
    func receive() async throws -> Data {
        try await withCheckedThrowingContinuation { (k: CheckedContinuation<Data, Error>) in
            lock.withLock { () -> Void in
                if closed { k.resume(throwing: MailWrong.closed) } else if !out.isEmpty { k.resume(returning: out.removeFirst()) } else { waiter = k }
            }
        }
    }
    func close() { lock.withLock { () -> Void in closed = true; waiter?.resume(throwing: MailWrong.closed); waiter = nil } }
}

/// What the watcher told, gathered from beside the main thread.
private final class Told {
    private let lock = NSLock()
    private var mails: [String] = [], states: [MailState] = []
    var list: [String] { lock.withLock { mails } }
    var last: MailState? { lock.withLock { states.last } }
    func mail(_ s: String) { lock.withLock { mails.append(s) } }
    func state(_ s: MailState) { lock.withLock { states.append(s) } }
}

enum MailChecks {
    static func run(_ check: (Bool, String) -> Void) {
        words(check); banners(check); twice(check); watching(check)
    }
    private static func until(_ met: () -> Bool) -> Bool {
        for _ in 0..<500 { if met() { return true }; usleep(10_000) }
        return met()
    }

    private static func words(_ check: (Bool, String) -> Void) {
        check(MailText.quote(#"a"b\c"#) == #""a\"b\\c""#, "quotes and backslashes can't end a sign-in word")
        check(MailText.login("me@gmail.com", "x\r\na2 DELETE INBOX") == nil && MailText.login("me@gmail.com\n", "x") == nil && MailText.quote("") == nil && MailText.quote("pässword") == nil, "no line break of one's own reaches the server")
        let t = MailAccounts.tidy(" Me@Gmail.com ", " abcd efgh ijkl mnop\n")
        check(t.address == "me@gmail.com" && t.password == "abcdefghijklmnop", "an app password is taken as it's shown")
        check(MailText.decode("=?utf-8?B?SG9sYSDwn5GL?=") == "Hola 👋" && MailText.decode("=?ISO-8859-1?Q?Andr=E9?= Pirard") == "André Pirard", "reads coded headers")
        check(MailText.decode("=?UTF-8?Q?Fri=C3?= =?UTF-8?Q?=A9_at_4?= pm") == "Fri\u{E9} at 4 pm" && MailText.decode("a =?broken") == "a =?broken", "joins split ones, and leaves what isn't coded")
        check(MailText.sender(#""Chen, Maya" <maya@example.com>"#) == "Chen, Maya" && MailText.sender("x@example.com") == "x@example.com" && MailText.sender("<x@example.com>") == "x@example.com" && MailText.sender("x@example.com (Sam)") == "Sam" && MailText.sender("") == "Unknown", "a sender is the name, or the address")
        let a = MailAnswer(text: "* 4 FETCH (UID 12 FLAGS (\\Seen) BODY[HEADER.FIELDS (FROM SUBJECT)] )", literals: [Data("Subject: A long\r\n one\r\nFrom: Sam <s@example.com>\r\n\r\n".utf8)])
        let m = MailText.fetched(a)
        check(m?.uid == 12 && m?.seen == true && m?.from == "Sam" && m?.subject == "A long one", "reads the headers of a mail")
        check(MailText.fetched(MailAnswer(text: "* 4 FETCH (FLAGS (\\Seen))")) == nil, "a changed flag is no mail")
        check(MailService.of("a@GMail.com") == .gmail && MailService.of("a@me.com") == .icloud && MailService.of("a@yahoo.com") == .yahoo && MailService.of("a@outlook.com") == nil && MailService.of("gmail.com") == nil, "only services that take an app password can be added")
        check(MailText.passing("NO [UNAVAILABLE] Try later") && !MailText.passing("NO [AUTHENTICATIONFAILED] Invalid credentials"), "tells a busy server from a wrong password")
    }

    private static func banners(_ check: (Bool, String) -> Void) {
        func read(_ app: String, _ words: [String]) -> Notice { Notice.read(([app] + words).joined(separator: ", "), words)! }
        let web = Mail.of(read("Google Chrome", ["Maya Chen", "mail.google.com", "Friday's shoot moved\nSECRET BODY"]), bundle: "com.google.Chrome")
        check(web?.service == .gmail && web?.from == "Maya Chen" && web?.subject == "Friday's shoot moved" && web?.link != nil, "Gmail in a browser is mail")
        let own = Mail.of(read("Mail", ["Sam", "Invoice", "SECRET BODY"]), bundle: "com.apple.mail")
        check(own?.service == .mail && own?.subject == "Invoice" && own?.link == nil, "a banner of Mail gives sender and subject, never the text")
        check(Mail.of(read("Microsoft Outlook", ["Sam", "Lunch"]), bundle: nil)?.service == .outlook && Mail.of(read("Thunderbird", ["Sam", "Lunch"]), bundle: "org.mozilla.thunderbird")?.service == .thunderbird, "Outlook and Thunderbird too")
        check(Mail.of(read("Google Chrome", ["Anna", "web.whatsapp.com", "Hi"]), bundle: "com.google.Chrome") == nil && Mail.of(read("Messages", ["Anna", "Hi"]), bundle: "com.apple.MobileSMS") == nil, "other banners stay as they are")
        let shown = Mail.card(.gmail, from: "Maya", subject: "", told: true), hidden = Mail.card(.gmail, from: "Maya", subject: "Secret plan", told: false)
        check(shown.left == "Maya" && shown.right == "(no subject)" && shown.from == "Gmail" && shown.mail && Pile.takes(shown), "a mail is a card that can be piled up")
        check(![hidden.left, hidden.right, hidden.from].joined().contains("Maya") && !hidden.right.contains("Secret") && hidden.left == "Gmail", "with the words hidden only the service shows")
        check(CardView.space(shown) < CardView.room, "the words make room for the button")
    }

    private static func twice(_ check: (Bool, String) -> Void) {
        var seen = MailSeen()
        let at = Date(timeIntervalSince1970: 1_800_000_000)
        check(seen.twin("Sam", "Lunch", inbox: false, at) == nil, "a mail seen once is new")
        seen.add("Sam", "Lunch", inbox: false, key: "k", at)
        check(seen.twin("Sam", "Lunch", inbox: false, at) == nil, "the same place can say it again")
        check(seen.twin("sam ", "Lunch", inbox: true, at.addingTimeInterval(60)) == "k" && seen.twin("Sam", "Lunch", inbox: true, at.addingTimeInterval(61)) == nil, "the other place doesn't, once")
        seen.add("Sam", "Lunch", inbox: true, key: "k", at)
        check(seen.twin("Sam", "Lunch", inbox: false, at.addingTimeInterval(121)) == nil, "after two minutes it's another mail")
        let s = NotchState(); s.style.alertText = true
        let first = s.mail(.gmail, from: "Sam", subject: "Lunch", inbox: true, now: at), again = s.mail(.mail, from: "Sam", subject: "Lunch", inbox: false, now: at)
        check(first && again && s.pop?.from == "Gmail" && s.pile.isEmpty, "both ways give one card")
    }

    private static func watching(_ check: (Bool, String) -> Void) {
        let post = PretendPost(), told = Told()
        let inbox = MailInbox(address: "me@gmail.com", password: "right", again: 0.3, patience: 3, pause: { _ in try await Task.sleep(nanoseconds: 20_000_000) }) { post.line() }
        inbox.came = { told.mail("\($0): \($1)") }; inbox.now = { told.state($0) }
        inbox.start()
        check(until { post.times("IDLE") >= 1 } && told.last == .on, "signs in and waits")
        check(told.list.isEmpty, "what was there already is no news")
        check(until { post.times("IDLE") >= 3 && post.times("DONE") >= 2 }, "begins the waiting anew")
        post.deliver([("Maya Chen <maya@example.com>", "=?utf-8?B?SG9sYSDwn5GL?=")])
        check(until { told.list == ["Maya Chen: Hola 👋"] }, "a new mail is told")
        post.deliver([("Read <r@example.com>", "Already read elsewhere")], seen: true)
        post.deliver((1...5).map { ("n\($0)@example.com", "Number \($0)") })
        check(until { told.list.count >= 4 } && Array(told.list.dropFirst()) == [3, 4, 5].map { "n\($0)@example.com: Number \($0)" }, "only unread ones, the newest three: \(told.list)")
        post.drop()
        post.deliver([("Late <l@example.com>", "While the line was down")])
        check(until { told.list.last == "Late: While the line was down" } && post.times("LOGIN") >= 2, "reconnects, and tells what came meanwhile")
        inbox.stop()
        // A start later: the mark that was kept tells what came while the app was closed.
        var mark: [Int] = []
        let keeper = MailInbox(address: "me@gmail.com", password: "right", again: 0.3, patience: 3, pause: { _ in }) { post.line() }, was = Told()
        keeper.marked = { mark = [$0, $1] }; keeper.now = { was.state($0) }
        keeper.start()
        check(until { was.last == .on && !mark.isEmpty }, "keeps how far it read")
        keeper.stop()
        post.deliver([("Away <a@example.com>", "While it was closed")])
        let after = MailInbox(address: "me@gmail.com", password: "right", again: 0.3, patience: 3, pause: { _ in }) { post.line() }, then = Told()
        after.resume(from: mark); after.came = { then.mail("\($0): \($1)") }
        after.start()
        check(until { then.list == ["Away: While it was closed"] }, "tells after a restart what came meanwhile: \(then.list)")
        after.stop()
        let asked = post.heard
        check(asked.contains("EXAMINE INBOX") && !asked.contains { $0.hasPrefix("SELECT") || $0.contains("STORE") }, "opens the inbox for reading only")
        check(asked.filter { $0.contains("BODY") }.allSatisfy { $0.hasSuffix("(UID FLAGS BODY.PEEK[HEADER.FIELDS (FROM SUBJECT)])") }, "asks for sender and subject and nothing else")

        let shut = PretendPost(), no = Told()
        let wrong = MailInbox(address: "me@gmail.com", password: "wrong", patience: 3, pause: { _ in }) { shut.line() }
        wrong.now = { no.state($0) }
        wrong.start()
        check(until { no.last == .refused }, "says that the password was refused")
        usleep(200_000)
        check(shut.times("LOGIN") == 1, "and doesn't try it again")
        wrong.stop()
    }
}
