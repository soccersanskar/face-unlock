import Foundation
import SwiftUI

/// How fast the internet is, measured against speed.cloudflare.com. It needs no key, and gets nothing but empty bytes.
/// Only runs when the button is pressed.
final class SpeedTest: ObservableObject {
    static let shared = SpeedTest()
    /// In megabits a second.
    @Published private(set) var down: Double?
    @Published private(set) var up: Double?
    /// In milliseconds.
    @Published private(set) var ping: Double?
    @Published private(set) var running = false
    @Published private(set) var failed = false

    static func rate(bytes: Int, seconds: Double) -> Double { seconds > 0 ? Double(bytes) * 8 / seconds / 1e6 : 0 }

    func start() {
        guard !running else { return }
        running = true; failed = false; down = nil; up = nil; ping = nil
        Task { @MainActor in
            // No cookies and no cache, so nothing is remembered.
            let how = URLSessionConfiguration.ephemeral
            how.timeoutIntervalForRequest = 15; how.timeoutIntervalForResource = 30; how.httpShouldSetCookies = false
            let web = URLSession(configuration: how)
            defer { web.invalidateAndCancel(); running = false }
            do {
                func get(_ n: Int) async throws -> (Int, Double) {
                    guard let u = URL(string: "https://speed.cloudflare.com/__down?bytes=\(n)") else { throw URLError(.badURL) }
                    let from = Date(), (data, answer) = try await web.data(from: u)
                    guard (answer as? HTTPURLResponse)?.statusCode == 200 else { throw URLError(.badServerResponse) }
                    return (data.count, Date().timeIntervalSince(from))
                }
                _ = try await get(0) // the first one also has to connect
                ping = try await get(0).1 * 1000
                let d = try await get(25_000_000)
                down = Self.rate(bytes: d.0, seconds: d.1)
                guard let u = URL(string: "https://speed.cloudflare.com/__up") else { return }
                var r = URLRequest(url: u); r.httpMethod = "POST"
                let size = 8_000_000, from = Date(), (_, answer) = try await web.upload(for: r, from: Data(count: size))
                guard (answer as? HTTPURLResponse)?.statusCode == 200 else { throw URLError(.badServerResponse) }
                up = Self.rate(bytes: size, seconds: Date().timeIntervalSince(from))
            } catch { failed = true }
        }
    }
}

struct SpeedPage: View {
    @ObservedObject private var test = SpeedTest.shared
    var body: some View {
        VStack(spacing: 10) {
            HStack(spacing: 10) {
                number("arrow.down", "Download", test.down, "Mbit/s")
                number("arrow.up", "Upload", test.up, "Mbit/s")
                number("timer", "Delay", test.ping, "ms")
            }
            Button { test.start() } label: {
                Text(test.running ? "Measuring\u{2026}" : "Start").font(Letters.face(13, .semibold)).frame(maxWidth: .infinity).frame(height: 40).modifier(Plate(on: !test.running))
            }.buttonStyle(Press(tile: true)).disabled(test.running)
            Text(test.failed ? "Couldn't reach the test server" : "Measured with speed.cloudflare.com. Uses about 33 MB.").font(Letters.face(11.5)).foregroundStyle(test.failed ? Color.alarm : Color.dim)
        }
    }
    private func number(_ s: String, _ t: String, _ v: Double?, _ unit: String) -> some View {
        VStack(spacing: 3) {
            HStack(spacing: 5) { Image(systemName: s).font(.system(size: 10, weight: .semibold)); Text(t).font(Letters.face(11, .semibold)) }.foregroundStyle(Color.dim)
            Text(v.map { $0 < 10 ? String(format: "%.1f", $0) : "\(Int($0.rounded()))" } ?? "\u{2013}").font(Letters.face(22, .semibold)).monospacedDigit().lineLimit(1).minimumScaleFactor(0.6)
            Text(unit).font(Letters.face(10.5)).foregroundStyle(Color.dim)
        }.frame(maxWidth: .infinity).frame(height: 70).modifier(Plate())
    }
}
