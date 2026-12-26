import AppKit
import SwiftUI

/// The five kinds of FaceNotch. There's one download, and its setup begins by asking which one is wanted.
enum Variant: String, CaseIterable {
    case ai, noai, only, bare, face

    var name: String {
        switch self {
        case .ai: return "Full"
        case .noai: return "Full, no AI features"
        case .only: return "Only notch"
        case .bare: return "Only notch, no AI features"
        case .face: return "Only face unlock"
        }
    }
    var line: String {
        switch self {
        case .ai: return "Face unlock, the notch and the AI help."
        case .noai: return "Face unlock and the notch, without anything AI."
        case .only: return "The notch without face unlock. AI stays off until you switch it on."
        case .bare: return "Just the notch. No face unlock, no AI."
        case .face: return "Unlocks your Mac with your face. No notch."
        }
    }
    /// The name of its file on the page of releases, the same as the updates use.
    var file: String {
        switch self {
        case .ai: return "FaceNotch-Mac.dmg"
        case .noai: return "FaceNotch-Mac-NoAI.dmg"
        case .only: return "FaceNotch-Mac-NotchOnly.dmg"
        case .bare: return "FaceNotch-Mac-NotchOnly-NoAI.dmg"
        case .face: return "FaceNotch-Mac-FaceOnly.dmg"
        }
    }
    /// Whoever had FaceNotch before keeps the kind they have, after an update or when the download is put over it.
    static func had(setUp: Bool, toured: Bool, known: String?, updated: Bool, now: String) -> Bool { setUp || toured || updated || known != nil && known != now }
    /// Only the one that people download asks, and only before anything was set up.
    static var asks: Bool { Updates.edition == Variant.ai.rawValue && !Prefs.setUp && !Prefs.picked }
}

/// Gets the chosen kind and puts it where this copy is. The app fetched it itself, so macOS doesn't ask about it again.
final class Chooser: ObservableObject {
    /// One for the app, so a window that was closed and opened again shows the same download.
    static let shared = Chooser()
    @Published var picked = Variant.ai
    /// How much of it is here, from 0 to 1, while it's on its way.
    @Published private(set) var part: Double?
    @Published private(set) var trouble: String?
    private var watch: NSKeyValueObservation?

    /// `done` is called when this copy is the right one. For any other, the app starts again as that one.
    func go(done: @escaping () -> Void) {
        guard part == nil else { return }
        let v = picked
        if v.rawValue == Updates.edition { Prefs.picked = true; return done() }
        guard let u = URL(string: "https://api.github.com/repos/soccersanskar/face-unlock/releases?per_page=40") else { return }
        withAnimation(.small) { trouble = nil; part = 0 }
        var q = URLRequest(url: u, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 15)
        q.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept"); q.setValue("FaceNotch", forHTTPHeaderField: "User-Agent")
        URLSession.shared.dataTask(with: q) { [weak self] d, r, _ in
            let found = (r as? HTTPURLResponse)?.statusCode == 200 ? d.flatMap { Release.newest($0, file: v.file, than: Updates.mine, orSame: true) } : nil
            DispatchQueue.main.async {
                guard let self else { return }
                guard let found else { return self.stop("That one couldn't be found") }
                self.get(found, v)
            }
        }.resume()
    }

    private func get(_ f: Release, _ v: Variant) {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("FaceNotch choice"), image = folder.appendingPathComponent(v.file)
        let task = URLSession.shared.downloadTask(with: f.file) { [weak self] here, r, _ in
            // The file is gone as soon as this returns.
            var here_ = false
            if let here, (r as? HTTPURLResponse)?.statusCode == 200 {
                try? FileManager.default.removeItem(at: folder)
                here_ = (try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)) != nil && (try? FileManager.default.moveItem(at: here, to: image)) != nil
            }
            guard here_ else { DispatchQueue.main.async { self?.stop("The download didn't work") }; return }
            do {
                if let sum = f.sum, try Updates.sum(image) != sum.lowercased() { throw Updates.Wrong.download }
                try Updates.install(image, over: Bundle.main.bundleURL, newerThan: nil, as: v.rawValue)
                try? FileManager.default.removeItem(at: folder)
                DispatchQueue.main.async { Prefs.picked = true; App.restart(with: "--again") }
            } catch {
                Log.add("Getting \(v.name): \(error)")
                DispatchQueue.main.async { self?.stop("It couldn't be installed") }
            }
        }
        watch = task.progress.observe(\.fractionCompleted) { [weak self] p, _ in
            let done = min(0.99, p.fractionCompleted)
            DispatchQueue.main.async { if self?.part != nil { self?.part = done } }
        }
        task.resume()
    }
    private func stop(_ why: String) { watch = nil; withAnimation(.small) { part = nil; trouble = why + ". Check the internet connection and try again, or keep the Full one." } }
}

/// The first screen of the setup.
struct ChoosePage: View {
    @ObservedObject var c: Chooser
    var done: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Text("Which FaceNotch do you want?").font(.system(size: 26, weight: .bold)).tracking(-0.52)
            Text("You can change your mind later by installing another one.").font(.system(size: 13.5)).foregroundStyle(Color.dim).padding(.top, 6)
            VStack(spacing: 8) { ForEach(Variant.allCases, id: \.self) { row($0) } }.padding(.top, 20).disabled(c.part != nil)
            Spacer(minLength: 12)
            if let t = c.trouble { Text(t).font(.system(size: 12.5)).foregroundStyle(MainWindow.red).fixedSize(horizontal: false, vertical: true).padding(.bottom, 10) }
            if let p = c.part {
                HStack(spacing: 12) {
                    ProgressView(value: p).progressViewStyle(.linear).tint(.white)
                    Text(p < 0.99 ? "\(Int(p * 100))%" : "Installing").font(.system(size: 12.5, weight: .semibold)).monospacedDigit().frame(width: 70, alignment: .trailing)
                }.frame(height: 52)
            } else {
                Button("Continue") { c.go(done: done) }.buttonStyle(Big()).keyboardShortcut(.defaultAction).frame(maxWidth: .infinity)
            }
        }.padding(.horizontal, 34).padding(.top, 46).padding(.bottom, 26).foregroundStyle(.white)
    }

    private func row(_ v: Variant) -> some View {
        let on = c.picked == v
        return Button { withAnimation(.small) { c.picked = v } } label: {
            HStack(spacing: 12) {
                VStack(alignment: .leading, spacing: 2) {
                    Text(v.name).font(.system(size: 14.5, weight: .semibold))
                    Text(v.line).font(.system(size: 12.5)).foregroundStyle(Color.dim).lineLimit(1).minimumScaleFactor(0.85)
                }
                Spacer(minLength: 8)
                Image(systemName: on ? "checkmark.circle.fill" : "circle").font(.system(size: 19)).foregroundStyle(on ? .white : .white.opacity(0.3))
            }.padding(.horizontal, 16).frame(height: 58)
                .background(RoundedRectangle(cornerRadius: 15, style: .continuous).fill(.white.opacity(on ? 0.13 : 0.06)))
                .contentShape(Rectangle())
        }.buttonStyle(Press()).accessibilityAddTraits(on ? .isSelected : [])
    }
}
