import CryptoKit
import SwiftUI

/// The large videos of the section Animated. One is downloaded when it's chosen, checked, and kept from then on.
final class VideoWalls: ObservableObject {
    static let shared = VideoWalls()
    static let folder: URL = { let u = Store.folder.appendingPathComponent("Videos"); try? FileManager.default.createDirectory(at: u, withIntermediateDirectories: true); return u }()
    /// The one that's on its way, and how much of it has come, from 0 to 1.
    @Published private(set) var loading: String?
    @Published private(set) var part = 0.0
    private var task: URLSessionDownloadTask?, following: NSKeyValueObservation?, turn = 0

    /// Another video in a newer list gets another name, so it's downloaded again.
    private static func place(_ s: Scenery) -> URL? { s.video.map { folder.appendingPathComponent("\(s.id)-\($0.sha256.prefix(8)).mp4") } }
    /// Nil until it's here.
    static func file(_ s: Scenery) -> URL? { place(s).flatMap { FileManager.default.fileExists(atPath: $0.path) ? $0 : nil } }
    static func right(_ f: URL, _ v: Scenery.Video) -> Bool {
        guard let d = try? Data(contentsOf: f, options: .mappedIfSafe), d.count == v.bytes else { return false }
        return SHA256.hash(data: d).map { String(format: "%02x", $0) }.joined() == v.sha256.lowercased()
    }

    /// - Parameter done: Says what went wrong, or nil. It isn't called when another one was asked for meanwhile.
    func fetch(_ s: Scenery, done: @escaping (String?) -> Void) {
        task?.cancel(); task = nil; following = nil; turn += 1
        let mine = turn
        guard let video = s.video, let web = s.videoWeb, let to = Self.place(s) else { withAnimation(.small) { loading = nil }; return done("Couldn't load it") }
        withAnimation(.small) { loading = s.id; part = 0 }
        let t = Wallpaper.web.downloadTask(with: web) { [weak self] f, a, _ in
            // The file is gone as soon as this returns.
            let came = f != nil && (a as? HTTPURLResponse)?.statusCode == 200
            var ok = false
            if came, let f, Self.right(f, video) { try? FileManager.default.removeItem(at: to); ok = (try? FileManager.default.moveItem(at: f, to: to)) != nil }
            if ok { Self.dropOlder(than: to, of: s.id) }
            DispatchQueue.main.async {
                guard let self, self.turn == mine else { return }
                self.task = nil; self.following = nil
                withAnimation(.small) { self.loading = nil }
                done(ok ? nil : came ? "Couldn't load it" : "Check your internet")
            }
        }
        following = t.progress.observe(\.fractionCompleted) { [weak self] p, _ in
            let n = p.fractionCompleted
            DispatchQueue.main.async { if self?.turn == mine { withAnimation(.small) { self?.part = n } } }
        }
        task = t; t.resume()
    }
    /// An earlier video of the same picture isn't played any more, so it doesn't stay on the disk.
    private static func dropOlder(than new: URL, of id: String) {
        let name = new.lastPathComponent
        for u in (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil)) ?? [] {
            let n = u.lastPathComponent
            if n != name, n.count == name.count, n.hasPrefix(id + "-") { try? FileManager.default.removeItem(at: u) }
        }
    }
    /// The one that's on its way doesn't come any more.
    func cancel() { task?.cancel(); task = nil; following = nil; turn += 1; loading = nil }
    /// When the person has everything deleted.
    func forget() {
        cancel()
        for u in (try? FileManager.default.contentsOfDirectory(at: Self.folder, includingPropertiesForKeys: nil)) ?? [] { try? FileManager.default.removeItem(at: u) }
    }
}
