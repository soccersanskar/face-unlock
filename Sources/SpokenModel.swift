import CryptoKit
import SwiftUI

/// The file the better recognizer needs. It is not in the app: it is fetched once, the first time the microphone is used,
/// from the whisper.cpp project's own page, and only kept if it is exactly the file expected. The same as on Windows.
final class SpokenModel: ObservableObject {
    static let shared = SpokenModel()
    static let name = "ggml-base.en-q5_1.bin"
    static let web = URL(string: "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-base.en-q5_1.bin")!
    static let sum = "4baf70dd0d7c4247ba2b81fafd9c01005ac77c2f9ef064e00dcf195d0e2fdd2f"
    static let bytes = 59_721_011
    /// As it is said to people.
    static let size = "60 MB"

    /// Inside what the app keeps, so uninstalling takes it along. The tests put it elsewhere.
    static var folder = Store.folder.appendingPathComponent("Voice model")
    static var file: URL { folder.appendingPathComponent(name) }
    static var there: Bool { (try? FileManager.default.attributesOfItem(atPath: file.path))?[.size] as? Int == bytes }

    /// How far the download is, from 0 to 100, or nil while there is none.
    @Published private(set) var getting: Int?
    /// The last try to fetch it didn't work.
    @Published private(set) var failed = false
    private var task: URLSessionDownloadTask?, following: NSKeyValueObservation?

    static func right(_ f: URL) -> Bool {
        guard let d = try? Data(contentsOf: f, options: .mappedIfSafe), d.count == bytes else { return false }
        return SHA256.hash(data: d).map { String(format: "%02x", $0) }.joined() == sum
    }

    /// Fetches it, if it isn't there and isn't being fetched. Call on the main thread.
    func get() {
        guard !Self.there, task == nil else { return }
        failed = false; getting = 0
        let c = URLSessionConfiguration.ephemeral
        c.timeoutIntervalForRequest = 30 // of nothing coming
        let session = URLSession(configuration: c)
        let t = session.downloadTask(with: Self.web) { f, a, _ in
            // The file is gone as soon as this returns.
            var ok = false
            if let f, (a as? HTTPURLResponse)?.statusCode == 200, Self.right(f) {
                let files = FileManager.default
                try? files.createDirectory(at: Self.folder, withIntermediateDirectories: true)
                try? files.removeItem(at: Self.file)
                ok = (try? files.moveItem(at: f, to: Self.file)) != nil
            }
            session.finishTasksAndInvalidate()
            DispatchQueue.main.async {
                self.task = nil; self.following = nil; self.getting = nil; self.failed = !ok
                if !ok { Log.add("The voice model didn't download") }
            }
        }
        following = t.progress.observe(\.fractionCompleted) { [weak self] p, _ in
            let n = Int(p.fractionCompleted * 100)
            DispatchQueue.main.async { if let self, self.task != nil, self.getting != n { self.getting = n } }
        }
        task = t; t.resume()
    }
}
