import Combine
import Foundation

/// One stock that was picked for a widget.
struct StockPick: Codable, Equatable, Identifiable {
    var symbol: String, name: String, exchange: String
    /// Listed outside the United States, so the exchange has to be said with it.
    var far: Bool?
    /// How Twelve Data is asked for it.
    var id: String { far == true && !exchange.isEmpty && !symbol.contains("/") ? symbol + ":" + exchange : symbol }
    /// Something from another Mac may say anything.
    var sound: StockPick? {
        guard symbol.range(of: "^[A-Za-z0-9./-]{1,20}$", options: .regularExpression) != nil, exchange.range(of: "^[A-Za-z0-9 ._-]{0,40}$", options: .regularExpression) != nil else { return nil }
        var p = self; p.name = String(name.prefix(60)); return p
    }
}

/// Prices from api.twelvedata.com, with the person's own free key. A request carries the key and the symbol, or the
/// words that were searched for. It's only asked for stocks of a widget that's on the desktop. The free plan allows
/// 8 requests a minute and 800 a day, so what comes is kept, and the requests are spread out and counted.
final class Stocks: ObservableObject {
    static let shared = Stocks()
    static let most = 6
    /// A little below what's allowed, so there's room for the person's other uses of the key.
    static let perMinute = 7, perDay = 750

    /// What one widget wants to know about one stock.
    struct Want: Hashable { var asked: String, name: String, month: Bool, tell: Bool
        var key: String { asked + (month ? "|month" : "|day") }
    }
    /// The closing prices for the chart, oldest first, and what the change is counted from.
    struct Line: Codable, Equatable { var points: [Double], price: Double, before: Double?, day: String, zone: String, at: Date }
    /// The close of the day before `day`, as /quote says it.
    struct Before: Codable, Equatable { var day: String, value: Double }
    enum Fault: Equatable { case key, minute, day, offline, server, symbol }

    @Published private(set) var lines: [String: Line] = [:]
    @Published private(set) var befores: [String: Before] = [:]
    /// Those that the plan of this key doesn't have, or that don't exist.
    @Published private(set) var missing: Set<String> = []
    /// What's wrong with all of them.
    @Published private(set) var trouble: Fault?
    @Published private(set) var hasKey = false
    /// Shows a heads-up about a large move. False if nobody could see it now.
    var moved: ((_ title: String, _ words: String, _ up: Bool) -> Bool)?

    private var wants: [Want] = [], timer: Timer?, busy = false, waitUntil = Date.distantPast, key: String?
    private var tried: [String: Date] = [:], stamps: [Date] = [], turn = 0
    private struct Kept: Codable { var lines: [String: Line], befores: [String: Before] }
    private lazy var web: URLSession = {
        let c = URLSessionConfiguration.ephemeral; c.timeoutIntervalForRequest = 15; c.httpAdditionalHeaders = ["User-Agent": "FaceNotch"]
        return URLSession(configuration: c)
    }()

    private init() {
        if let d = UserDefaults.standard.data(forKey: "stocks"), let k = try? JSONDecoder().decode(Kept.self, from: d) { (lines, befores) = (k.lines, k.befores) }
        hasKey = FileManager.default.fileExists(atPath: Self.file.path)
    }

    // MARK: The key

    /// Encrypted with the key that's in the keychain, like the other private things. Never in the settings or a look.
    static var file: URL { Store.folder.appendingPathComponent("stocks-key.dat") }
    struct Problem: LocalizedError { var errorDescription: String? }

    func save(_ typed: String) throws {
        let k = typed.trimmingCharacters(in: .whitespacesAndNewlines), v = Vault.shared
        guard k.range(of: "^[A-Za-z0-9]{16,64}$", options: .regularExpression) != nil else { throw Problem(errorDescription: "That doesn't look like a key from Twelve Data") }
        // Saving the faces, even none, makes the key that everything private is kept with. Not over data that didn't open.
        if try v.seal(Data()) == nil {
            guard v.trouble == nil else { throw Vault.Problem.damaged }
            try v.setFaces(v.faces)
        }
        guard let d = try v.seal(Data(k.utf8)) else { throw Vault.Problem.damaged }
        try d.write(to: Self.file, options: .atomic)
        key = k; hasKey = true; trouble = nil; missing = []; tried = [:]; waitUntil = .distantPast; turn += 1; busy = false
        step()
    }
    func removeKey() {
        try? FileManager.default.removeItem(at: Self.file)
        key = nil; hasKey = false; trouble = nil; missing = []; tried = [:]; turn += 1; busy = false
    }
    private func readKey() -> String? {
        if let key { return key }
        guard let d = try? Data(contentsOf: Self.file), let k = try? Vault.shared.unseal(d) else { return nil }
        key = String(decoding: k, as: UTF8.self)
        return key
    }

    // MARK: When to ask

    /// What the widgets on the desktop show. With nothing there, nothing is asked.
    static func wants(_ widgets: [DeskWidget]) -> [Want] {
        var l: [Want] = []
        for w in widgets where w.kind == .stocks && w.off != true {
            let all = w.stocks ?? [], month = w.month == true, tell = w.tell == true
            // The small one shows the first. The others are only needed to tell about them.
            for p in (w.size == .small && !tell ? Array(all.prefix(1)) : all) {
                if let i = l.firstIndex(where: { $0.asked == p.id && $0.month == month }) { l[i].tell = l[i].tell || tell }
                else { l.append(Want(asked: p.id, name: p.symbol, month: month, tell: tell)) }
            }
        }
        return l
    }
    func follow(_ w: [Want]) {
        guard w != wants else { return }
        wants = w
        if w.isEmpty { timer?.invalidate(); timer = nil; return }
        if timer == nil {
            // At most one request at a time, and not quicker than this, stays below the limit of a minute.
            let t = Timer(timeInterval: 9, repeats: true) { [weak self] _ in self?.step() }
            t.tolerance = 1; RunLoop.main.add(t, forMode: .common); timer = t
        }
        DispatchQueue.main.async { [weak self] in self?.step() }
    }
    /// Seconds between two looks at the same stock: a quarter of an hour, and longer when there are so many that a day's credits wouldn't do.
    static func every(_ count: Int) -> TimeInterval { max(900, Double(count) * 150) }

    private struct Job { var want: Want, quote: Bool, due: Date
        var id: String { quote ? want.asked + "|quote" : want.key }
    }
    private func next(_ now: Date) -> Job? {
        let every = Self.every(wants.count)
        var best: Job?
        func offer(_ j: Job) { if best == nil || j.due < best!.due { best = j } }
        for w in wants {
            // One that isn't there is asked for again much later.
            if missing.contains(w.asked), now.timeIntervalSince(tried[w.key] ?? .distantPast) < 6 * 3600 { continue }
            if now.timeIntervalSince(tried[w.key] ?? .distantPast) >= 300 {
                if let l = lines[w.key] { if now.timeIntervalSince(l.at) >= every { offer(Job(want: w, quote: false, due: l.at.addingTimeInterval(every))) } }
                else { offer(Job(want: w, quote: false, due: .distantPast)) }
            }
            // The exact close of the day before is asked once for each day.
            if !w.month, let l = lines[w.key], befores[w.asked]?.day != l.day {
                let j = Job(want: w, quote: true, due: l.at)
                if now.timeIntervalSince(tried[j.id] ?? .distantPast) >= 3600 { offer(j) }
            }
        }
        return best
    }
    /// One more request, if the minute and the day still have room for it.
    private func spend(_ now: Date) -> Bool {
        stamps = stamps.filter { now.timeIntervalSince($0) < 61 }
        guard stamps.count < Self.perMinute else { return false }
        let d = UserDefaults.standard, today = Self.date(now, "UTC")
        let used = d.string(forKey: "stocksDay") == today ? d.integer(forKey: "stocksSpent") : 0
        guard used < Self.perDay else { trouble = .day; waitUntil = Self.midnight(now); return false }
        d.set(today, forKey: "stocksDay"); d.set(used + 1, forKey: "stocksSpent")
        stamps.append(now)
        return true
    }
    private func step() {
        guard !wants.isEmpty else { return }
        let now = Date()
        tell(now)
        guard hasKey, !busy, trouble != .key, now >= waitUntil, let job = next(now) else { return }
        guard let k = readKey() else { trouble = .key; return }
        guard spend(now) else { return }
        busy = true; tried[job.id] = now
        let me = turn
        var items = [URLQueryItem(name: "symbol", value: job.want.asked)]
        if !job.quote { items += [URLQueryItem(name: "interval", value: job.want.month ? "1day" : "15min"), URLQueryItem(name: "outputsize", value: job.want.month ? "23" : "100")] }
        ask(job.quote ? "quote" : "time_series", items, key: k) { [weak self] data, fault in
            guard let self, self.turn == me else { return }
            self.busy = false
            var fault = fault
            if fault == nil, let data {
                if job.quote {
                    if let b = Self.readQuote(data) { self.befores[job.want.asked] = b } else { fault = .server }
                } else if let l = Self.readSeries(data, month: job.want.month, at: Date()) {
                    self.lines[job.want.key] = l; self.missing.remove(job.want.asked)
                } else { fault = .server }
            }
            switch fault {
            case nil: self.trouble = nil; self.keep()
            case .symbol?: self.trouble = nil; if !job.quote { self.missing.insert(job.want.asked) }
            case let f?:
                // It's not this stock's doing, so it's tried again once that has passed.
                if f != .server { self.tried[job.id] = nil }
                self.hold(f)
            }
            self.tell(Date())
        }
    }
    private func hold(_ f: Fault) {
        let now = Date()
        trouble = f
        waitUntil = f == .day ? Self.midnight(now) : now.addingTimeInterval(f == .minute ? 90 : f == .offline ? 120 : 60)
    }
    private func keep() {
        // Only what's still wanted by someone, so it doesn't grow.
        if lines.count > 40 { let there = Set(wants.map(\.key)); lines = lines.filter { there.contains($0.key) } }
        if befores.count > 40 { let there = Set(wants.map(\.asked)); befores = befores.filter { there.contains($0.key) } }
        UserDefaults.standard.set(try? JSONEncoder().encode(Kept(lines: lines, befores: befores)), forKey: "stocks")
    }
    private func ask(_ path: String, _ items: [URLQueryItem], key: String, _ done: @escaping (Data?, Fault?) -> Void) {
        var c = URLComponents(string: "https://api.twelvedata.com/" + path)!
        c.queryItems = items
        guard let u = c.url else { return done(nil, .symbol) }
        var r = URLRequest(url: u)
        // In a header, so the key is in no address.
        r.setValue("apikey " + key, forHTTPHeaderField: "Authorization")
        web.dataTask(with: r) { d, resp, _ in
            var fault: Fault? = .offline
            if let status = (resp as? HTTPURLResponse)?.statusCode { fault = Stocks.fault(d ?? Data(), status: status) }
            DispatchQueue.main.async { done(d, fault) }
        }.resume()
    }

    // MARK: Searching

    /// By name or symbol. It costs one request, so it's asked when Return is pressed and not for every letter.
    func search(_ typed: String, _ done: @escaping ([StockPick], String?) -> Void) {
        let q = String(typed.trimmingCharacters(in: .whitespacesAndNewlines).prefix(40))
        guard !q.isEmpty else { return done([], nil) }
        guard hasKey, let k = readKey() else { return done([], "Add your key first") }
        guard spend(Date()) else { return done([], trouble == .day ? Self.words(.day) : "Too many at once. Try again in a minute") }
        ask("symbol_search", [URLQueryItem(name: "symbol", value: q), URLQueryItem(name: "outputsize", value: "30")], key: k) { [weak self] data, fault in
            if let fault { if fault == .key { self?.trouble = .key }; return done([], fault == .symbol ? "Nothing found" : Self.words(fault)) }
            if self?.trouble == .key || self?.trouble == .offline { self?.trouble = nil }
            let l = data.map(Self.readSearch) ?? []
            done(l, l.isEmpty ? "Nothing found" : nil)
        }
    }

    // MARK: Telling

    /// Once for each stock on each day, when it has moved by 5% or more.
    private func tell(_ now: Date) {
        guard let moved else { return }
        for w in wants where w.tell {
            guard let l = lines[w.key], now.timeIntervalSince(l.at) < 3600, l.day == Self.date(now, l.zone), let p = percent(w.asked, month: w.month), abs(p) >= 5 else { continue }
            let id = w.asked + "|" + l.day, told = UserDefaults.standard.stringArray(forKey: "stocksTold") ?? []
            guard !told.contains(id) else { continue }
            if moved(w.name + (p > 0 ? " is up " : " is down ") + String(format: "%.1f%%", abs(p)), "Now at " + Self.money(l.price), p > 0) {
                UserDefaults.standard.set(Array((told + [id]).suffix(60)), forKey: "stocksTold")
            }
            return
        }
    }

    // MARK: What's known

    func line(_ p: StockPick, month: Bool) -> Line? { lines[p.id + (month ? "|month" : "|day")] }
    /// What the change of the day is counted from.
    func before(_ asked: String, month: Bool) -> Double? {
        guard let l = lines[asked + (month ? "|month" : "|day")] else { return nil }
        if !month, let b = befores[asked], b.day == l.day { return b.value }
        return l.before
    }
    /// The change of the day in percent, also in the chart of a month.
    func percent(_ asked: String, month: Bool) -> Double? {
        guard let l = lines[asked + (month ? "|month" : "|day")], let b = before(asked, month: month), b > 0 else { return nil }
        return (l.price - b) / b * 100
    }
    /// For the pictures.
    func pretend(_ l: [String: Line], key: Bool, _ wrong: Fault? = nil) { (lines, befores, hasKey, trouble) = (l, [:], key, wrong) }

    // MARK: Words and reading

    static func words(_ f: Fault) -> String {
        switch f {
        case .key: return "That key didn't work"
        case .minute: return "Too many at once"
        case .day: return "Daily limit reached"
        case .offline: return "Offline"
        case .server: return "No answer"
        case .symbol: return "Not in your plan"
        }
    }
    static func money(_ v: Double) -> String { String(format: v >= 10_000 ? "%.0f" : v >= 1 ? "%.2f" : "%.4f", v) }
    static func change(_ p: Double) -> String { (p >= 0.005 ? "+" : p <= -0.005 ? "\u{2212}" : "") + String(format: "%.2f%%", abs(p)) }
    /// Its page in the browser.
    static func page(_ p: StockPick) -> URL? {
        if p.far != true, !p.symbol.contains("/") {
            return URL(string: "https://finance.yahoo.com/quote/")?.appendingPathComponent(p.symbol.replacingOccurrences(of: ".", with: "-"))
        }
        var c = URLComponents(string: "https://www.google.com/search")
        c?.queryItems = [URLQueryItem(name: "q", value: [p.symbol, p.exchange, "quote"].filter { !$0.isEmpty }.joined(separator: " "))]
        return c?.url
    }
    private static func date(_ d: Date, _ zone: String) -> String {
        var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: zone) ?? .current
        let p = c.dateComponents([.year, .month, .day], from: d)
        return String(format: "%04d-%02d-%02d", p.year ?? 0, p.month ?? 0, p.day ?? 0)
    }
    /// The day's credits start again at midnight UTC.
    private static func midnight(_ now: Date) -> Date { Date(timeIntervalSince1970: (now.timeIntervalSince1970 / 86_400).rounded(.down) * 86_400 + 86_460) }

    private static func object(_ d: Data) -> [String: Any]? { (try? JSONSerialization.jsonObject(with: d)) as? [String: Any] }
    /// Numbers come as words.
    private static func number(_ v: Any?) -> Double? {
        let n = (v as? String).flatMap(Double.init) ?? (v as? NSNumber)?.doubleValue
        return n.flatMap { $0.isFinite && $0 > 0 ? $0 : nil }
    }
    /// An error is `{"code": 401, "message": "…", "status": "error"}`, and the code may say more than the status of the answer.
    static func fault(_ d: Data, status: Int) -> Fault? {
        let o = object(d)
        guard status >= 400 || o?["status"] as? String == "error" else { return nil }
        let code = (o?["code"] as? NSNumber)?.intValue ?? status
        switch code {
        case 401: return .key
        case 429:
            let m = (o?["message"] as? String ?? "").lowercased()
            return m.contains("for the day") || m.contains("daily") ? .day : .minute
        case 400, 403, 404, 414: return .symbol
        default: return .server
        }
    }
    static func readSeries(_ d: Data, month: Bool, at: Date) -> Line? {
        guard let o = object(d), let values = o["values"] as? [[String: Any]] else { return nil }
        // Newest first.
        let l = values.compactMap { v -> (time: String, close: Double)? in
            guard let t = v["datetime"] as? String, t.count >= 10, let c = number(v["close"]) else { return nil }
            return (t, c)
        }.sorted { $0.time > $1.time }
        guard let first = l.first else { return nil }
        let day = String(first.time.prefix(10)), zone = (o["meta"] as? [String: Any])?["exchange_timezone"] as? String ?? ""
        let shown = month ? l : l.filter { $0.time.hasPrefix(day) }
        let before = month ? (l.count > 1 ? l[1].close : nil) : l.first { !$0.time.hasPrefix(day) }?.close
        return Line(points: shown.reversed().map(\.close), price: first.close, before: before, day: day, zone: zone, at: at)
    }
    static func readQuote(_ d: Data) -> Before? {
        guard let o = object(d), let t = o["datetime"] as? String, t.count >= 10, let v = number(o["previous_close"]) else { return nil }
        return Before(day: String(t.prefix(10)), value: v)
    }
    /// Those in the United States first, because the free plan has them.
    static func readSearch(_ d: Data) -> [StockPick] {
        guard let l = object(d)?["data"] as? [[String: Any]] else { return [] }
        var seen: Set<String> = []
        let all = l.compactMap { o -> StockPick? in
            guard let s = o["symbol"] as? String else { return nil }
            let p = StockPick(symbol: s, name: o["instrument_name"] as? String ?? "", exchange: o["exchange"] as? String ?? "", far: o["country"] as? String == "United States" ? nil : true).sound
            return p.flatMap { seen.insert($0.id).inserted ? $0 : nil }
        }
        return Array((all.filter { $0.far != true } + all.filter { $0.far == true }).prefix(8))
    }
}
