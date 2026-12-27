import SwiftUI

/// What the weather is like, in the words and pictures of the notch.
struct Sky: Equatable {
    /// The weather code of the World Meteorological Organization.
    var code: Int, day = true
    var symbol: String {
        switch code {
        case 0, 1: return day ? "sun.max.fill" : "moon.stars.fill"
        case 2: return day ? "cloud.sun.fill" : "cloud.moon.fill"
        case 3: return "cloud.fill"
        case 45, 48: return "cloud.fog.fill"
        case 51...57: return "cloud.drizzle.fill"
        case 66, 67: return "cloud.sleet.fill"
        case 71...77, 85, 86: return "cloud.snow.fill"
        case 95...: return "cloud.bolt.rain.fill"
        default: return "cloud.rain.fill"
        }
    }
    var words: String {
        switch code {
        case 0, 1: return day ? "Sunny" : "Clear"
        case 2: return "Partly cloudy"
        case 3: return "Cloudy"
        case 45, 48: return "Fog"
        case 51...57: return "Drizzle"
        case 66, 67: return "Sleet"
        case 71...77, 85, 86: return "Snow"
        case 95...: return "Thunder"
        default: return "Rain"
        }
    }
}

/// All in Celsius and kilometres per hour. The views turn it into what the person is used to.
struct Forecast: Equatable {
    struct Hour: Equatable { var at: Date, degrees: Double, sky: Sky, rain: Int? }
    struct Day: Equatable { var at: Date, low: Double, high: Double, sky: Sky }
    var at = Date()
    var degrees: Double, sky: Sky, feels: Double?, humidity: Int?, wind: Double?
    var hours: [Hour] = [], days: [Day] = []

    /// When it will start to rain or snow, if that's within two hours and it's dry now.
    func rain(_ now: Date = Date(), within: Double = 7200) -> Date? {
        func wet(_ s: Sky) -> Bool { s.code >= 51 }
        if wet(sky) { return nil }
        return hours.first { $0.at > now && $0.at.timeIntervalSince(now) <= within && wet($0.sky) && ($0.rain ?? 100) >= 50 }?.at
    }

    /// Reads the answer of open-meteo.com.
    static func first(_ d: Data, now: Date = Date()) -> Forecast? {
        struct Now: Decodable { var temperature_2m: Double, apparent_temperature: Double?, relative_humidity_2m: Double?, weather_code: Int, is_day: Int, wind_speed_10m: Double? }
        struct Hours: Decodable { var time: [Double], temperature_2m: [Double?], weather_code: [Int?], is_day: [Int?], precipitation_probability: [Int?]? }
        struct Days: Decodable { var time: [Double], weather_code: [Int?], temperature_2m_max: [Double?], temperature_2m_min: [Double?] }
        struct All: Decodable { var current: Now, hourly: Hours, daily: Days }
        guard let a = try? JSONDecoder().decode(All.self, from: d) else { return nil }
        let c = a.current, h = a.hourly, y = a.daily
        var f = Forecast(at: now, degrees: c.temperature_2m, sky: Sky(code: c.weather_code, day: c.is_day != 0), feels: c.apparent_temperature, humidity: c.relative_humidity_2m.map { Int($0.rounded()) }, wind: c.wind_speed_10m)
        for i in 0..<min(h.time.count, h.temperature_2m.count, h.weather_code.count, h.is_day.count) {
            guard let t = h.temperature_2m[i], let k = h.weather_code[i] else { continue }
            let rain = h.precipitation_probability.flatMap { $0.indices.contains(i) ? $0[i] : nil }
            f.hours.append(Hour(at: Date(timeIntervalSince1970: h.time[i]), degrees: t, sky: Sky(code: k, day: h.is_day[i] != 0), rain: rain))
        }
        for i in 0..<min(y.time.count, y.weather_code.count, y.temperature_2m_max.count, y.temperature_2m_min.count) {
            guard let k = y.weather_code[i], let high = y.temperature_2m_max[i], let low = y.temperature_2m_min[i] else { continue }
            f.days.append(Day(at: Date(timeIntervalSince1970: y.time[i]), low: low, high: high, sky: Sky(code: k)))
        }
        return f
    }

    /// Reads the answer of the Norwegian weather service, which goes by the hour and knows nothing of days.
    static func second(_ d: Data, zone: TimeZone, now: Date = Date()) -> Forecast? {
        struct Details: Decodable { var air_temperature: Double?, relative_humidity: Double?, wind_speed: Double? }
        struct Summary: Decodable { var symbol_code: String }
        struct Next: Decodable { var summary: Summary }
        struct Instant: Decodable { var details: Details }
        struct Part: Decodable { var instant: Instant, next_1_hours: Next?, next_6_hours: Next? }
        struct Step: Decodable { var time: Date, data: Part }
        struct Steps: Decodable { var timeseries: [Step] }
        struct All: Decodable { var properties: Steps }
        let j = JSONDecoder(); j.dateDecodingStrategy = .iso8601
        guard let steps = try? j.decode(All.self, from: d).properties.timeseries, !steps.isEmpty else { return nil }
        func sky(_ p: Part) -> Sky? { (p.next_1_hours ?? p.next_6_hours).map { Sky(code: code($0.summary.symbol_code), day: !$0.summary.symbol_code.hasSuffix("_night")) } }
        let i = steps.lastIndex { $0.time <= now } ?? 0, x = steps[i].data.instant.details
        guard let t = x.air_temperature, let s = sky(steps[i].data) else { return nil }
        var f = Forecast(at: now, degrees: t, sky: s, feels: nil, humidity: x.relative_humidity.map { Int($0.rounded()) }, wind: x.wind_speed.map { $0 * 3.6 })
        for p in steps[i...] where p.data.next_1_hours != nil { if let t = p.data.instant.details.air_temperature, let s = sky(p.data) { f.hours.append(Hour(at: p.time, degrees: t, sky: s, rain: nil)) } }
        var c = Calendar(identifier: .gregorian); c.timeZone = zone
        for (day, list) in Dictionary(grouping: steps[i...], by: { c.startOfDay(for: $0.time) }).sorted(by: { $0.key < $1.key }) {
            let t = list.compactMap(\.data.instant.details.air_temperature)
            // What it's like around noon stands for the day.
            guard let low = t.min(), let high = t.max(), var s = list.filter({ sky($0.data) != nil }).min(by: { abs($0.time.timeIntervalSince(day) - 43_200) < abs($1.time.timeIntervalSince(day) - 43_200) }).flatMap({ sky($0.data) }) else { continue }
            s.day = true
            f.days.append(Day(at: day, low: low, high: high, sky: s))
        }
        return f
    }
    /// Its word for the weather, as the number that the first service uses.
    private static func code(_ symbol: String) -> Int {
        let s = symbol.split(separator: "_").first.map(String.init) ?? ""
        switch s {
        case "clearsky": return 0
        case "fair": return 1
        case "partlycloudy": return 2
        case "fog": return 45
        case _ where s.contains("thunder"): return 95
        case _ where s.contains("snow"): return 73
        case _ where s.contains("sleet"): return 66
        case _ where s.contains("rain"): return 63
        default: return 3
        }
    }
}

/// A place on Earth, rounded to about a kilometre.
struct Spot: Codable, Equatable {
    var lat: Double, lon: Double, name: String, zone: String?
    var time: TimeZone { zone.flatMap(TimeZone.init(identifier:)) ?? .current }

    /// The first town in the answer, or the first one in the state or country that was typed with it.
    static func town(_ d: Data, region: String = "") -> Spot? {
        struct Town: Decodable { var name: String, latitude: Double, longitude: Double, country: String?, country_code: String?, admin1: String?, timezone: String? }
        struct All: Decodable { var results: [Town]? }
        guard let l = try? JSONDecoder().decode(All.self, from: d).results, let first = l.first else { return nil }
        let r = region.lowercased()
        func fits(_ t: Town) -> Bool {
            if t.admin1?.lowercased().hasPrefix(r) == true || t.country?.lowercased().hasPrefix(r) == true || t.country_code?.lowercased() == r { return true }
            return t.country_code == "US" && states[r.uppercased()] == t.admin1
        }
        let t = r.isEmpty ? first : l.first(where: fits) ?? first, around = t.admin1 ?? t.country ?? ""
        return Spot(lat: t.latitude, lon: t.longitude, name: around.isEmpty || around == t.name ? t.name : t.name + ", " + around, zone: t.timezone)
    }
    /// Where an internet address roughly is. Two services say it in two ways, and one writes numbers as text.
    static func address(_ d: Data) -> Spot? {
        guard let j = try? JSONSerialization.jsonObject(with: d) as? [String: Any] else { return nil }
        func number(_ k: String) -> Double? { (j[k] as? Double) ?? (j[k] as? String).flatMap(Double.init) }
        guard let lat = number("latitude"), let lon = number("longitude"), abs(lat) <= 90, abs(lon) <= 180, lat != 0 || lon != 0 else { return nil }
        let name = ["city", "region", "country"].compactMap { j[$0] as? String }.first { !$0.isEmpty } ?? ""
        return Spot(lat: (lat * 10).rounded() / 10, lon: (lon * 10).rounded() / 10, name: name, zone: (j["timezone"] as? [String: Any])?["id"] as? String ?? j["timezone"] as? String)
    }
    /// The town as it was typed, then without its state or country. "Springfield IL" and "Springfield, Illinois" both have to work.
    static func ways(_ typed: String) -> [(String, String)] {
        let t = typed.split(whereSeparator: \.isWhitespace).joined(separator: " "), parts = t.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        guard let first = parts.first else { return [] }
        if parts.count > 1 { return [(first, parts[1])] }
        let w = first.split(separator: " ").map(String.init)
        return [(first, "")] + (1...2).filter { $0 < w.count }.map { (w.dropLast($0).joined(separator: " "), w.suffix($0).joined(separator: " ")) }
    }
    private static let states = Dictionary(uniqueKeysWithValues: "AL Alabama,AK Alaska,AZ Arizona,AR Arkansas,CA California,CO Colorado,CT Connecticut,DE Delaware,DC District of Columbia,FL Florida,GA Georgia,HI Hawaii,ID Idaho,IL Illinois,IN Indiana,IA Iowa,KS Kansas,KY Kentucky,LA Louisiana,ME Maine,MD Maryland,MA Massachusetts,MI Michigan,MN Minnesota,MS Mississippi,MO Missouri,MT Montana,NE Nebraska,NV Nevada,NH New Hampshire,NJ New Jersey,NM New Mexico,NY New York,NC North Carolina,ND North Dakota,OH Ohio,OK Oklahoma,OR Oregon,PA Pennsylvania,RI Rhode Island,SC South Carolina,SD South Dakota,TN Tennessee,TX Texas,UT Utah,VT Vermont,VA Virginia,WA Washington,WV West Virginia,WI Wisconsin,WY Wyoming".split(separator: ",").map { (String($0.prefix(2)), String($0.dropFirst(3))) })
}

/// The weather at one place. It only goes online once there is a place, and sends nothing but that.
final class Weather: ObservableObject {
    static let shared = Weather()
    @Published private(set) var spot: Spot?
    @Published private(set) var now: Forecast?
    @Published private(set) var busy = false
    @Published fileprivate(set) var trouble: String?
    @Published var fahrenheit: Bool { didSet { UserDefaults.standard.set(fahrenheit, forKey: "fahrenheit") } }
    private var timer: Timer?, tried = Date.distantPast, turn = 0
    private static let web: URLSession = {
        let c = URLSessionConfiguration.ephemeral
        c.timeoutIntervalForRequest = 10; c.httpAdditionalHeaders = ["User-Agent": Updates.name]
        return URLSession(configuration: c)
    }()

    private init() {
        let d = UserDefaults.standard
        spot = d.data(forKey: "spot").flatMap { try? JSONDecoder().decode(Spot.self, from: $0) }
        fahrenheit = d.object(forKey: "fahrenheit") as? Bool ?? (Locale.current.measurementSystem == .us)
    }

    func start() {
        refresh()
        timer = Timer.scheduledTimer(withTimeInterval: 300, repeats: true) { [weak self] _ in self?.refresh() }
        timer?.tolerance = 60
    }

    func degrees(_ c: Double) -> String { "\(Int((fahrenheit ? c * 9 / 5 + 32 : c).rounded()))°" }
    func speed(_ k: Double) -> String { fahrenheit ? "\(Int((k / 1.609).rounded())) mph" : "\(Int(k.rounded())) km/h" }

    /// Every 20 minutes is enough, and a few minutes after it didn't work.
    func refresh() {
        guard let spot else { return }
        if let n = now, Date().timeIntervalSince(n.at) < 1200 { return }
        if Date().timeIntervalSince(tried) < 120 { return }
        tried = Date(); turn += 1
        let mine = turn
        Task { @MainActor in
            let f = await Self.at(spot)
            guard mine == turn else { return }
            withAnimation(.small) {
                if let f { now = f; trouble = nil } else {
                    trouble = "The weather didn't come through"
                    // Old weather is worse than none.
                    if let n = now, Date().timeIntervalSince(n.at) > 7200 { now = nil }
                }
            }
        }
    }

    private static func get(_ u: String) async -> Data? {
        guard let url = URL(string: u), let (d, r) = try? await web.data(from: url), (r as? HTTPURLResponse)?.statusCode == 200 else { return nil }
        return d
    }
    private static func at(_ s: Spot) async -> Forecast? {
        let place = String(format: "%.2f", locale: Locale(identifier: "en_US_POSIX"), s.lat), other = String(format: "%.2f", locale: Locale(identifier: "en_US_POSIX"), s.lon)
        if let d = await get("https://api.open-meteo.com/v1/forecast?latitude=\(place)&longitude=\(other)&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,is_day,wind_speed_10m&hourly=temperature_2m,weather_code,is_day,precipitation_probability&daily=weather_code,temperature_2m_max,temperature_2m_min&forecast_days=6&timeformat=unixtime&timezone=auto"), let f = Forecast.first(d) { return f }
        // When the first service is down or has had enough questions, the second one tells.
        return await norway("https://api.met.no/weatherapi/locationforecast/2.0/compact?lat=\(place)&lon=\(other)").flatMap { Forecast.second($0, zone: s.time) }
    }
    /// They ask to keep an answer for as long as it's good, and then only to ask whether there's a newer one.
    @MainActor private static var last: (from: String, answer: Data, till: Date, dated: String?)?
    @MainActor private static func norway(_ u: String) async -> Data? {
        let old = last?.from == u ? last : nil
        if let old, old.till > Date() { return old.answer }
        var r = URLRequest(url: URL(string: u)!); r.cachePolicy = .reloadIgnoringLocalCacheData
        if let d = old?.dated { r.setValue(d, forHTTPHeaderField: "If-Modified-Since") }
        guard let (d, a) = try? await web.data(for: r), let h = a as? HTTPURLResponse, h.statusCode == 200 || h.statusCode == 304 && old != nil else { return nil }
        let f = DateFormatter(); f.locale = Locale(identifier: "en_US_POSIX"); f.dateFormat = "EEE, dd MMM yyyy HH:mm:ss zzz"
        let till = h.value(forHTTPHeaderField: "Expires").flatMap { f.date(from: $0) } ?? Date().addingTimeInterval(1800)
        last = (u, h.statusCode == 304 ? old!.answer : d, till, h.value(forHTTPHeaderField: "Last-Modified") ?? old?.dated)
        return last?.answer
    }

    /// Looks up a town that was typed. Calls back with what went wrong, or nil.
    func choose(_ town: String, then: @escaping (String?) -> Void) {
        let ways = Spot.ways(town)
        if ways.isEmpty { return }
        look(then, none: "No town with that name") {
            for (name, region) in ways {
                var c = URLComponents(string: "https://geocoding-api.open-meteo.com/v1/search")!
                c.queryItems = [URLQueryItem(name: "count", value: "10"), URLQueryItem(name: "format", value: "json"), URLQueryItem(name: "name", value: name)]
                guard let d = await Self.get(c.string ?? "") else { throw URLError(.notConnectedToInternet) }
                if let s = Spot.town(d, region: region) { return s }
            }
            return nil
        }
    }
    /// Roughly where this Mac is, by its internet address. Only when the person asks for it.
    func findMe(then: @escaping (String?) -> Void) {
        look(then, none: "Couldn't tell. Type your town instead") {
            for u in ["https://ipwho.is/", "https://get.geojs.io/v1/ip/geo.json"] { if let s = await Self.get(u).flatMap(Spot.address) { return s } }
            return nil
        }
    }
    private func look(_ then: @escaping (String?) -> Void, none: String, _ find: @escaping () async throws -> Spot?) {
        guard !busy else { return }
        busy = true
        Task { @MainActor in
            defer { busy = false }
            do {
                guard let s = try await find() else { then(none); return }
                put(s); then(nil)
            } catch { then("No connection right now") }
        }
    }
    func put(_ s: Spot?) {
        turn += 1; spot = s; now = nil; trouble = nil; tried = .distantPast
        if let s, let d = try? JSONEncoder().encode(s) { UserDefaults.standard.set(d, forKey: "spot") } else { UserDefaults.standard.removeObject(forKey: "spot") }
        refresh()
    }
    /// For the pictures of the build machine and the preview in the settings.
    func pretend(_ s: Spot?, _ f: Forecast?, trouble: String? = nil) { turn += 1; spot = s; now = f; tried = Date(); self.trouble = trouble }
}

struct SkyMark: View {
    var sky: Sky, size: CGFloat, tint: Color?
    init(sky: Sky, size: CGFloat, tint: Color? = nil) { (self.sky, self.size, self.tint) = (sky, size, tint) }
    var body: some View { Image(systemName: sky.symbol).symbolRenderingMode(tint == nil ? .multicolor : .monochrome).font(.system(size: size)).foregroundStyle(tint ?? .white) }
}

struct WeatherPage: View {
    @ObservedObject var weather = Weather.shared
    var openSettings: () -> Void

    var body: some View {
        Group { page }.animation(.open, value: weather.now == nil).animation(.open, value: weather.spot).animation(.small, value: weather.busy).animation(.small, value: weather.trouble)
    }
    @ViewBuilder private var page: some View {
        if let f = weather.now, let s = weather.spot { full(f, s).transition(.blurReplace) }
        else if weather.spot == nil {
            VStack(spacing: 10) {
                Empty(symbol: "cloud.sun", title: weather.busy ? "Looking" : weather.trouble ?? "Where are you?", detail: "Type your town, or let it guess from your internet address.").fixedSize(horizontal: false, vertical: true)
                HStack(spacing: 8) { pill("Type a town", true, openSettings); pill("Find me", false) { weather.findMe { if let t = $0 { weather.say(t) } } } }
            }.frame(maxWidth: .infinity, maxHeight: .infinity).transition(.blurReplace)
        } else {
            Empty(symbol: weather.trouble == nil ? "cloud.sun" : "wifi.slash", title: weather.trouble ?? "Getting the weather", detail: weather.spot?.name ?? "").transition(.blurReplace)
        }
    }

    private func pill(_ t: String, _ strong: Bool, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(Letters.face(12, .semibold)).foregroundStyle(.white).padding(.horizontal, 16).frame(height: 32).background(Capsule().fill(strong ? AnyShapeStyle(Fill.blue) : AnyShapeStyle(.white.opacity(0.14)))) }.buttonStyle(Press())
    }

    private func full(_ f: Forecast, _ s: Spot) -> some View {
        let now = Date(), hours = Array(f.hours.filter { $0.at > now }.prefix(24)), days = Array(f.days.filter { $0.at > now.addingTimeInterval(-86_400) }.prefix(5))
        let pale = Color.white.opacity(0.78)
        return VStack(spacing: 11) {
            HStack(alignment: .top) {
                VStack(alignment: .leading, spacing: 0) {
                    Text(s.name).font(Letters.face(13, .semibold)).frame(height: 17)
                    Text(weather.degrees(f.degrees)).font(Letters.face(44, .semibold)).monospacedDigit().tracking(-1.5).rolls(f.degrees).frame(height: 49)
                }
                Spacer(minLength: 8)
                VStack(alignment: .trailing, spacing: 1) {
                    PlainSky(sky: f.sky, size: 22).frame(height: 27)
                    Text(f.sky.words).font(Letters.face(13, .semibold)).frame(height: 17)
                    Text([days.first.map { "H " + weather.degrees($0.high) + "  L " + weather.degrees($0.low) }, f.feels.map { "Feels " + weather.degrees($0) }].compactMap { $0 }.joined(separator: "  ")).font(Letters.face(11.5)).foregroundStyle(pale).frame(height: 15)
                    if f.wind != nil || f.humidity != nil { Text([f.wind.map { "Wind " + weather.speed($0) }, f.humidity.map { "Humidity \($0)%" }].compactMap { $0 }.joined(separator: "  ")).font(Letters.face(11.5)).foregroundStyle(pale).frame(height: 15) }
                }
            }.lineLimit(1).frame(height: 76, alignment: .top)
            // Seven are in sight, the rest of a day comes along sideways.
            ScrollView(.horizontal) {
                HStack(spacing: 0) {
                    ForEach(hours.indices, id: \.self) { i in
                        VStack(spacing: 1) {
                            Text(Words.hour(hours[i].at, s.time)).font(Letters.face(11)).foregroundStyle(pale)
                            PlainSky(sky: hours[i].sky, size: 14).frame(height: 18)
                            Text(weather.degrees(hours[i].degrees)).font(Letters.face(12.5, .semibold))
                        }.lineLimit(1).minimumScaleFactor(0.8).containerRelativeFrame(.horizontal, count: 7, spacing: 0)
                    }
                }.scrollTargetLayout()
            }.scrollIndicators(.never).scrollTargetBehavior(.viewAligned).frame(height: 50).padding(.horizontal, -6)
            Rectangle().fill(.white.opacity(0.14)).frame(height: 0.5)
            row(days.count) { i in
                Text(i == 0 ? "Today" : Words.dayName(days[i].at, s.time)).font(Letters.face(11)).foregroundStyle(pale)
                PlainSky(sky: days[i].sky, size: 14).frame(height: 18)
                HStack(spacing: 5) { Text(weather.degrees(days[i].high)); Text(weather.degrees(days[i].low)).foregroundStyle(pale) }.font(Letters.face(12.5, .semibold))
            }
        }.padding(.horizontal, 16).padding(.vertical, 12).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top).modifier(Air(sky: f.sky))
    }
    private func row<C: View>(_ n: Int, @ViewBuilder _ cell: @escaping (Int) -> C) -> some View {
        HStack(spacing: 0) { ForEach(0..<n, id: \.self) { i in VStack(spacing: 1) { cell(i) }.lineLimit(1).minimumScaleFactor(0.8).frame(maxWidth: .infinity) } }.frame(height: 50).padding(.horizontal, -6)
    }
}
extension Weather { func say(_ t: String) { withAnimation(.small) { trouble = t } } }
