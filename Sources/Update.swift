import AppKit
import CryptoKit
import Security
import SwiftUI

/// A newer version of the app, as published on its page at GitHub.
struct Release: Equatable {
    var version: String, notes: [String], file: URL, size: Int
    /// What GitHub says the file adds up to.
    var sum: String?

    static let page = "https://github.com/soccersanskar/face-unlock/releases"
    static func newer(_ a: String, than b: String) -> Bool { a.compare(b, options: .numeric) == .orderedDescending }

    /// The newest one for the Mac that has a file for this edition. Windows has its versions on the same page.
    static func newest(_ d: Data, file: String, than now: String, orSame: Bool = false) -> Release? {
        struct File: Decodable { var name: String, browser_download_url: String, size: Int, digest: String? }
        struct One: Decodable { var tag_name: String, draft: Bool, prerelease: Bool, body: String?, assets: [File] }
        guard let all = try? JSONDecoder().decode([One].self, from: d) else { return nil }
        return all.compactMap { r -> Release? in
            guard !r.draft, !r.prerelease, r.tag_name.hasPrefix("mac-v"), let f = r.assets.first(where: { $0.name == file }), f.browser_download_url.hasPrefix(page + "/download/"), let u = URL(string: f.browser_download_url) else { return nil }
            let v = String(r.tag_name.dropFirst(5))
            guard newer(v, than: now) || orSame && v == now else { return nil }
            let lines = (r.body ?? "").split(whereSeparator: \.isNewline).map { $0.trimmingCharacters(in: .whitespaces) }.filter { $0.hasPrefix("- ") || $0.hasPrefix("* ") }
            let notes = lines.prefix(3).map { $0.dropFirst(2).replacingOccurrences(of: "**", with: "").replacingOccurrences(of: "`", with: "") }
            return Release(version: v, notes: Array(notes), file: u, size: f.size, sum: f.digest.flatMap { $0.hasPrefix("sha256:") ? String($0.dropFirst(7)) : nil })
        }.max { newer($1.version, than: $0.version) }
    }
}

/// Looks for a newer version, and puts it in place of this one when the person wants it.
final class Updates: NSObject, ObservableObject, URLSessionDownloadDelegate {
    static let shared = Updates()
    @Published private(set) var found: Release?
    /// How much of it is here, from 0 to 1. At 1 it's being checked and put in place.
    @Published private(set) var part: Double?
    @Published private(set) var trouble: String?
    /// Called once for every new version while the app runs, so also after every start.
    var offer: () -> Void = {}
    var failed: (String) -> Void = { _ in }
    private var told = "", timer: Timer?, busy = false
    private static let folder = FileManager.default.temporaryDirectory.appendingPathComponent("FaceNotch update")

    /// The version as people see it. The number alone is what updates compare.
    static var named: String { mine + " Beta" }
    static var mine: String { Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0" }
    /// How the app introduces itself to the services it asks.
    static let name = "FaceNotch/\(mine) (+https://soccersanskar.github.io/face-unlock/)"
    #if NOTCHONLY && NOAI
    static let edition = "bare", file = "FaceNotch-Mac-NotchOnly-NoAI.dmg"
    #elseif NOTCHONLY
    static let edition = "only", file = "FaceNotch-Mac-NotchOnly.dmg"
    #elseif FACEONLY
    static let edition = "face", file = "FaceNotch-Mac-FaceOnly.dmg"
    #elseif NOAI
    static let edition = "noai", file = "FaceNotch-Mac-NoAI.dmg"
    #else
    static let edition = "ai", file = "FaceNotch-Mac.dmg"
    #endif

    func start() {
        next = Date().addingTimeInterval(5)
        DispatchQueue.main.asyncAfter(deadline: .now() + 5) { [weak self] in self?.tick() }
        // By the clock on the wall, so the hours a Mac slept count too.
        timer = Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { [weak self] _ in self?.tick() }
        timer?.tolerance = 30
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: .main) { [weak self] _ in DispatchQueue.main.asyncAfter(deadline: .now() + 15) { self?.tick() } }
        // After every unlock too, by face or by password. Later than the unlock itself, so that never waits for it.
        DistributedNotificationCenter.default().addObserver(forName: .init("com.apple.screenIsUnlocked"), object: nil, queue: .main) { [weak self] _ in
            DispatchQueue.main.asyncAfter(deadline: .now() + 20) {
                guard let self, Self.due(since: self.reached, now: Date()) else { return }
                self.next = min(self.next, Date()); self.tick()
            }
        }
    }
    private var next = Date.distantFuture, missed = 0
    /// When GitHub last answered.
    private var reached = Date.distantPast
    /// After an unlock it only looks when the last answer is at least a quarter of an hour old.
    static func due(since last: Date, now: Date) -> Bool { let s = now.timeIntervalSince(last); return s >= 900 || s < 0 }
    private func tick() {
        guard Prefs.updates, Date() >= next else { return }
        next = Date().addingTimeInterval(60)
        look { [weak self] ok in
            guard let self else { return }
            self.missed = ok ? 0 : self.missed + 1
            let wait = Self.wait(self.missed)
            self.next = Date().addingTimeInterval(wait)
            if wait < 60 { DispatchQueue.main.asyncAfter(deadline: .now() + wait + 0.5) { [weak self] in self?.tick() } }
        }
    }
    /// Every three hours. When GitHub can't be reached, a few times shortly after, then every half hour.
    static func wait(_ missed: Int) -> Double { missed == 0 ? 3 * 3600 : missed <= 5 ? 20 : 1800 }

    /// Asks GitHub. Calls back with whether that worked.
    func look(then: @escaping (Bool) -> Void = { _ in }) {
        guard part == nil, !busy, let u = URL(string: "https://api.github.com/repos/soccersanskar/face-unlock/releases?per_page=40") else { then(true); return }
        busy = true
        var q = URLRequest(url: u, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 15)
        q.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept"); q.setValue("FaceNotch", forHTTPHeaderField: "User-Agent")
        URLSession.shared.dataTask(with: q) { [weak self] d, r, _ in
            let ok = (r as? HTTPURLResponse)?.statusCode == 200
            let new = ok ? d.flatMap { Release.newest($0, file: Self.file, than: Self.mine) } : nil
            DispatchQueue.main.async {
                guard let self else { return }
                self.busy = false
                if ok { self.reached = Date() }
                // Not while one is coming down, or the file would be checked against another release.
                if ok, self.part == nil, new != self.found { withAnimation(.small) { self.found = new; self.trouble = nil } }
                then(ok)
                if let new, new.version != self.told { self.told = new.version; self.offer() }
            }
        }.resume()
    }

    func go() {
        guard let f = found, part == nil else { return }
        withAnimation(.small) { trouble = nil; part = 0 }
        try? FileManager.default.removeItem(at: Self.folder)
        let s = URLSession(configuration: .ephemeral, delegate: self, delegateQueue: .main)
        s.downloadTask(with: f.file).resume(); s.finishTasksAndInvalidate()
    }
    func urlSession(_ s: URLSession, downloadTask t: URLSessionDownloadTask, didWriteData n: Int64, totalBytesWritten done: Int64, totalBytesExpectedToWrite all: Int64) {
        let all = all > 0 ? Double(all) : Double(max(1, found?.size ?? 1))
        part = min(0.99, Double(done) / all)
    }
    func urlSession(_ s: URLSession, downloadTask t: URLSessionDownloadTask, didFinishDownloadingTo here: URL) {
        guard let f = found else { return }
        // The file is gone as soon as this returns.
        let image = Self.folder.appendingPathComponent(Self.file)
        do {
            guard (t.response as? HTTPURLResponse)?.statusCode == 200 else { throw Wrong.download }
            try FileManager.default.createDirectory(at: Self.folder, withIntermediateDirectories: true)
            try FileManager.default.moveItem(at: here, to: image)
        } catch { stop("The download didn't work"); return }
        part = 1
        DispatchQueue.global(qos: .userInitiated).async {
            do {
                if let sum = f.sum, try Self.sum(image) != sum.lowercased() { throw Wrong.download }
                try Self.install(image, over: Bundle.main.bundleURL, newerThan: Self.mine)
                DispatchQueue.main.async { try? FileManager.default.removeItem(at: Self.folder); App.restart(with: "--updated", failed: { _ in self.stop("Quit and open FaceNotch again") }) }
            } catch {
                Log.add("Update to \(f.version): \(error)")
                DispatchQueue.main.async {
                    switch error as? Wrong {
                    case .download?: self.stop("The download was damaged")
                    case .strange?: self.stop("That file isn't from us, so it wasn't installed")
                    default: self.stop("Drag it into Applications yourself"); NSWorkspace.shared.open(image)
                    }
                }
            }
        }
    }
    func urlSession(_ s: URLSession, task: URLSessionTask, didCompleteWithError e: Error?) { if e != nil { stop("The download didn't work") } }
    private func stop(_ why: String) { withAnimation(.small) { part = nil; trouble = why }; failed(why) }

    // MARK: Putting it in place

    enum Wrong: Error { case download, strange }

    static func sum(_ f: URL) throws -> String { SHA256.hash(data: try Data(contentsOf: f, options: .mappedIfSafe)).map { String(format: "%02x", $0) }.joined() }

    private static func run(_ tool: String, _ a: [String]) throws {
        let p = Process(); p.executableURL = URL(fileURLWithPath: tool); p.arguments = a
        p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        try p.run(); p.waitUntilExit()
        if p.terminationStatus != 0 { throw CocoaError(.executableLoad) }
    }

    /// Takes the app out of the disk image, makes sure that it's ours, and swaps the two. The old one comes back if that fails.
    static func install(_ image: URL, over app: URL, newerThan now: String?, as wanted: String = edition) throws {
        let files = FileManager.default, disk = files.temporaryDirectory.appendingPathComponent("FaceNotch " + UUID().uuidString)
        // On the same disk as the app, so the swap is only a change of names.
        let work = try files.url(for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: app, create: true)
        // Never while the old app lies in there and nothing is in its place.
        defer { if files.fileExists(atPath: app.path) || !files.fileExists(atPath: work.appendingPathComponent("Old.app").path) { try? files.removeItem(at: work) } }
        let new = work.appendingPathComponent("New.app"), old = work.appendingPathComponent("Old.app")
        try run("/usr/bin/hdiutil", ["attach", image.path, "-nobrowse", "-readonly", "-noautoopen", "-mountpoint", disk.path])
        do { defer { try? run("/usr/bin/hdiutil", ["detach", disk.path, "-force"]) }; try files.copyItem(at: disk.appendingPathComponent("FaceNotch.app"), to: new) }
        guard ours(new), let i = NSDictionary(contentsOf: new.appendingPathComponent("Contents/Info.plist")), i["CFBundleIdentifier"] as? String == Bundle.main.bundleIdentifier,
              i["FaceNotchEdition"] as? String == wanted, let v = i["CFBundleShortVersionString"] as? String, now.map({ Release.newer(v, than: $0) }) ?? true else { throw Wrong.strange }
        try files.moveItem(at: app, to: old)
        do { try files.moveItem(at: new, to: app) } catch { try? files.moveItem(at: old, to: app); throw error }
    }

    /// Signed with the same key as this copy, and nothing in it was changed since.
    static func ours(_ app: URL) -> Bool {
        var me: SecCode?, mine: SecStaticCode?, rule: SecRequirement?, other: SecStaticCode?
        guard SecCodeCopySelf([], &me) == errSecSuccess, let me, SecCodeCopyStaticCode(me, [], &mine) == errSecSuccess, let mine,
              SecCodeCopyDesignatedRequirement(mine, [], &rule) == errSecSuccess, let rule, SecStaticCodeCreateWithPath(app as CFURL, [], &other) == errSecSuccess, let other else { return false }
        return SecStaticCodeCheckValidity(other, SecCSFlags(rawValue: kSecCSCheckAllArchitectures | kSecCSCheckNestedCode | kSecCSStrictValidate), rule) == errSecSuccess
    }

    /// For the pictures of the build machine.
    func pretend(_ r: Release?, part: Double? = nil, trouble: String? = nil) { (found, self.part, self.trouble) = (r, part, trouble) }
}

/// The page that offers it.
struct UpdatePage: View {
    @ObservedObject var u: Updates
    var later: () -> Void
    @Environment(\.style) private var style

    var body: some View {
        HStack(alignment: .top, spacing: 16) {
            Badge()
            VStack(alignment: .leading, spacing: 4) {
                Text(u.found.map { "FaceNotch \($0.version) is out" } ?? "You have the newest version").font(.system(size: 17, weight: .semibold))
                if let n = u.found?.notes, !n.isEmpty { ForEach(n, id: \.self) { Text($0).font(.system(size: 12)).foregroundStyle(Color.dim).lineLimit(1) } }
                else { Text("You have \(Updates.named).").font(.system(size: 12)).foregroundStyle(Color.dim) }
                Spacer(minLength: 0)
                HStack(spacing: 8) {
                    if let p = u.part {
                        Capsule().fill(.white.opacity(0.16)).frame(height: 5).overlay(alignment: .leading) { GeometryReader { g in Capsule().fill(style.tint).frame(width: max(5, g.size.width * p)) } }
                        Text(p < 1 ? "\(Int(p * 100))%" : "Installing").font(.system(size: 12, weight: .semibold)).monospacedDigit().frame(width: 62, alignment: .trailing)
                    } else if u.found != nil {
                        Text(u.trouble ?? "It restarts by itself.").font(.system(size: 11.5)).foregroundStyle(u.trouble == nil ? Color.dim : .orange).lineLimit(1)
                        Spacer(minLength: 0)
                        pill("Later", false, later); pill(u.trouble == nil ? "Update" : "Try again", true) { u.go() }
                    }
                }.frame(height: 30)
            }
        }
    }
    private func pill(_ t: String, _ strong: Bool, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 12, weight: .semibold)).foregroundStyle(strong ? Color.black : .white).padding(.horizontal, 16).frame(height: 30).background(Capsule().fill(strong ? Color.white : .white.opacity(0.14))) }.buttonStyle(Press())
    }
    static func height(_ u: Updates) -> CGFloat { 104 + CGFloat(max(1, u.found?.notes.count ?? 1)) * 19 }
}
