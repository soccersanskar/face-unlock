import Foundation
import SwiftUI

/// One line of a song, and when it's sung.
struct Sung: Equatable { var at: Double, words: String }

/// The words of the song that plays, from lrclib.net, a free collection that anyone can add to. Only when switched on.
final class Lyrics: ObservableObject {
    static let shared = Lyrics()
    /// Nil while they are being looked for, empty if there are none.
    @Published private(set) var lines: [Sung]?
    /// A widget on the desktop shows them, whatever the notch does.
    var wanted = false
    private var song = "", kept: [String: [Sung]] = [:], work: Task<Void, Never>?

    func follow(_ t: Track?) {
        guard Prefs.lyrics || wanted, let t else { work?.cancel(); song = ""; if lines != nil { lines = nil }; return }
        let key = "\(t.title)\n\(t.artist)\n\(Int(t.length.rounded()))"
        if key == song { return }
        song = key; work?.cancel()
        lines = kept[key]
        if lines != nil { return }
        work = Task { [weak self] in
            // Skipping through songs shouldn't ask for every one of them. The length often comes a moment later too.
            try? await Task.sleep(nanoseconds: 900_000_000)
            if Task.isCancelled { return }
            let found = await Self.look(t.title, t.artist, t.length)
            if Task.isCancelled { return }
            await MainActor.run {
                guard let self, self.song == key else { return }
                if self.kept.count > 30 { self.kept = [:] }
                if let found { self.kept[key] = found }
                withAnimation(.open) { self.lines = found ?? [] }
            }
        }
    }
    func pretend(_ l: [Sung]?) { lines = l }

    static func now(_ l: [Sung], _ at: Double) -> Int { max(0, (l.lastIndex { $0.at <= at + 0.2 }) ?? 0) } // the eye is a little slower than the ear

    /// Nil when it can't get through.
    static func look(_ title: String, _ artist: String, _ seconds: Double) async -> [Sung]? {
        let (t, a) = clean(title, artist)
        if t.isEmpty || a.isEmpty { return [] }
        func get(_ path: String, _ more: [URLQueryItem]) async -> (Int, Data)? {
            var c = URLComponents(string: "https://lrclib.net/api/" + path)!
            c.queryItems = [URLQueryItem(name: "track_name", value: t), URLQueryItem(name: "artist_name", value: a)] + more
            // A plus would be read as a space there.
            c.percentEncodedQuery = c.percentEncodedQuery?.replacingOccurrences(of: "+", with: "%2B")
            var r = URLRequest(url: c.url!); r.timeoutInterval = 15; r.setValue(Updates.name, forHTTPHeaderField: "User-Agent")
            guard let (d, h) = try? await URLSession.shared.data(for: r) else { return nil }
            return ((h as? HTTPURLResponse)?.statusCode ?? 0, d)
        }
        if seconds >= 1, seconds <= 3600 {
            guard let (code, d) = await get("get", [URLQueryItem(name: "duration", value: "\(Int(seconds.rounded()))")]) else { return nil }
            if code == 200, let o = try? JSONSerialization.jsonObject(with: d) as? [String: Any], let s = o["syncedLyrics"] as? String { let l = parse(s); if !l.isEmpty { return l } }
            else if code != 200, code != 404 { return nil }
        }
        guard let (code, d) = await get("search", []), code == 200 else { return nil }
        return pick(d, seconds)
    }

    /// The version whose length is closest. Another recording would run ahead or behind.
    static func pick(_ d: Data, _ seconds: Double) -> [Sung] {
        let all = (try? JSONSerialization.jsonObject(with: d)) as? [[String: Any]] ?? []
        return all.compactMap { o -> (Double, [Sung])? in
            let l = (o["syncedLyrics"] as? String).map(parse) ?? [], off = seconds > 0 ? abs((o["duration"] as? Double ?? seconds) - seconds) : 0
            return l.isEmpty || off > 4 ? nil : (off, l)
        }.min { $0.0 < $1.0 }?.1 ?? []
    }

    static func parse(_ lrc: String) -> [Sung] {
        guard let time = try? NSRegularExpression(pattern: "\\[(\\d{1,3}):(\\d{1,2}(?:[.:]\\d{1,3})?)\\]") else { return [] }
        var all: [Sung] = []
        for raw in lrc.components(separatedBy: .newlines) {
            let s = raw as NSString, m = time.matches(in: raw, range: NSRange(location: 0, length: s.length))
            guard let last = m.last else { continue }
            let words = s.substring(from: last.range.location + last.range.length).replacingOccurrences(of: "<\\d{1,3}:\\d{1,2}(?:\\.\\d{1,3})?>", with: "", options: .regularExpression).trimmingCharacters(in: .whitespaces)
            for x in m { all.append(Sung(at: (Double(s.substring(with: x.range(at: 1))) ?? 0) * 60 + (Double(s.substring(with: x.range(at: 2)).replacingOccurrences(of: ":", with: ".")) ?? 0), words: words)) }
        }
        return all.sorted { $0.at < $1.at }
    }

    /// Video sites add words to a title that no song has, and often put the artist in it.
    static func clean(_ title: String, _ artist: String) -> (String, String) {
        let loose: String.CompareOptions = [.regularExpression, .caseInsensitive]
        var a = artist.replacingOccurrences(of: "\\s*-\\s*Topic$|VEVO$|\\s+Official$", with: "", options: loose).trimmingCharacters(in: .whitespaces)
        var t = title.replacingOccurrences(of: "\\s*[\\(\\[][^\\)\\]]*\\b(official|video|audio|lyrics?|visuali[sz]er|remaster(ed)?|hd|hq|4k|mv)\\b[^\\)\\]]*[\\)\\]]", with: "", options: loose).trimmingCharacters(in: .whitespaces)
        if let dash = t.range(of: " - "), dash.lowerBound > t.startIndex, t[dash.upperBound...].range(of: "^(\\d{4}\\s+)?(remaster(ed)?|live|radio edit|single version|mono|stereo)\\b", options: loose) == nil {
            // "Artist - Title". The channel that put it online is seldom the artist.
            a = t[..<dash.lowerBound].trimmingCharacters(in: .whitespaces); t = t[dash.upperBound...].trimmingCharacters(in: .whitespaces)
        }
        return (t.trimmingCharacters(in: CharacterSet(charactersIn: " \"\u{201c}\u{201d}")), a)
    }
}

/// The line that is sung now in the middle, with the ones around it quieter.
struct Singing: View {
    @ObservedObject var lyrics = Lyrics.shared
    var track: Track
    @Environment(\.style) private var style
    var body: some View {
        Group {
            if let l = lyrics.lines, !l.isEmpty {
                TimelineView(.periodic(from: .now, by: 0.2)) { t in
                    let at = track.position(t.date), i = Lyrics.now(l, at), begun = at + 0.2 >= l[0].at
                    VStack(spacing: 5) {
                        ForEach(i - 1...i + 1, id: \.self) { n in
                            let on = n == i && begun
                            Text(l.indices.contains(n) ? l[n].words.isEmpty ? "♪" : l[n].words : " ").font(Letters.face(15.5, .semibold)).lineLimit(1).minimumScaleFactor(0.7)
                                .foregroundStyle(on ? style.tint : .white.opacity(0.34)).scaleEffect(on ? 1 : 0.93).frame(height: 21)
                                .transition(.asymmetric(insertion: .move(edge: .bottom), removal: .move(edge: .top)).combined(with: .opacity))
                        }
                    }.animation(.open, value: i).frame(maxWidth: .infinity).clipped()
                }
            } else { Text(lyrics.lines == nil ? "Looking for the lyrics" : "No synced lyrics for this one").font(Letters.face(13)).foregroundStyle(Color.dim).frame(maxWidth: .infinity, maxHeight: .infinity) }
        }.frame(height: 73)
    }
}
