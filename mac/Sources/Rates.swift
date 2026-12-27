import Foundation

/// What the currencies are worth, as the European Central Bank says once a day, passed on by frankfurter.dev, which
/// needs no key and no account. It's asked only while the widget is on the desktop. The request is the same for
/// everyone: the whole table counted from the euro, so it tells nothing about which currency anyone looks at.
final class Rates: ObservableObject {
    static let shared = Rates()
    static let address = URL(string: "https://api.frankfurter.dev/v1/latest?base=EUR")!
    static let codes = ["AUD", "BRL", "CAD", "CHF", "CNY", "CZK", "DKK", "EUR", "GBP", "HKD", "HUF", "IDR", "ILS", "INR", "ISK", "JPY", "KRW", "MXN", "MYR", "NOK", "NZD", "PHP", "PLN", "RON", "SEK", "SGD", "THB", "TRY", "USD", "ZAR"]

    struct Table: Codable, Equatable {
        /// How much of each one euro buys, and the day it's from, as written.
        var rates: [String: Double] = [:], day = ""
        /// What one of `base` buys of `other`.
        func rate(_ base: String, _ other: String) -> Double? {
            guard let a = base == "EUR" ? 1 : rates[base], let b = other == "EUR" ? 1 : rates[other], a > 0 else { return nil }
            return b / a
        }
    }
    @Published private(set) var table: Table?
    /// The last try didn't work.
    @Published private(set) var failed = false
    private var timer: Timer?, asked = Date.distantPast, asking = false, got = Date.distantPast
    private lazy var web: URLSession = {
        let c = URLSessionConfiguration.ephemeral; c.timeoutIntervalForRequest = 15; c.httpAdditionalHeaders = ["User-Agent": "FaceNotch"]
        return URLSession(configuration: c)
    }()

    private init() {
        table = UserDefaults.standard.data(forKey: "rates").flatMap { try? JSONDecoder().decode(Table.self, from: $0) }
        got = UserDefaults.standard.object(forKey: "ratesAt") as? Date ?? .distantPast
    }

    /// The currency of this Mac's region, where the bank knows it.
    static var home: String { Locale.current.currency.map(\.identifier).flatMap { codes.contains($0) ? $0 : nil } ?? "USD" }
    /// The ones shown beside it.
    static func others(_ base: String) -> [String] { Array(["USD", "EUR", "GBP", "JPY", "CHF"].filter { $0 != base }.prefix(3)) }
    static func read(_ d: Data) -> Table? {
        struct Answer: Decodable { var date: String, rates: [String: Double] }
        guard let a = try? JSONDecoder().decode(Answer.self, from: d), !a.rates.isEmpty else { return nil }
        return Table(rates: a.rates.filter { $0.value.isFinite && $0.value > 0 }, day: String(a.date.prefix(10)))
    }
    static func words(_ v: Double) -> String { String(format: v >= 1000 ? "%.0f" : v >= 100 ? "%.1f" : v >= 1 ? "%.3f" : "%.4f", v) }

    /// While on, it looks once an hour whether what it has is older than six hours.
    func follow(_ on: Bool) {
        guard on != (timer != nil) else { return }
        timer?.invalidate(); timer = nil
        guard on else { return }
        let t = Timer(timeInterval: 3600, repeats: true) { [weak self] _ in self?.look() }
        t.tolerance = 300; RunLoop.main.add(t, forMode: .common); timer = t
        look()
    }
    private func look() {
        let now = Date()
        // A failed try waits a few minutes, however often the widget comes into sight.
        guard !asking, now.timeIntervalSince(got) > 6 * 3600, now.timeIntervalSince(asked) > 300 else { return }
        asked = now; asking = true
        web.dataTask(with: Self.address) { [weak self] d, r, _ in
            let t = (r as? HTTPURLResponse)?.statusCode == 200 ? d.flatMap(Rates.read) : nil
            DispatchQueue.main.async {
                guard let self else { return }
                self.asking = false
                guard let t else { self.failed = true; return }
                self.failed = false; self.table = t; self.got = Date()
                UserDefaults.standard.set(try? JSONEncoder().encode(t), forKey: "rates"); UserDefaults.standard.set(self.got, forKey: "ratesAt")
            }
        }.resume()
    }
    /// For the pictures.
    func pretend(_ t: Table?) { table = t }
}
