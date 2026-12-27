import AppKit
import Security
import ServiceManagement
import SwiftUI

/// Ideas and bugs. They go into a form that needs no account, or onto our page at GitHub. Nothing about the person is added, only which version it is.
enum Feedback {
    /// The form, and the names its three lines have there.
    static let form = "https://docs.google.com/forms/d/e/1FAIpQLSeKVoia6uUM2bEgO2hOqOLSoLnMDiznwZ-Z5Dh0yzxiy1QVrg", kindLine = "entry.2128530576", textLine = "entry.1922047751", versionLine = "entry.1911354060"
    static let kinds = ["Suggestion", "Bug"]
    static var version: String {
        let v = ProcessInfo.processInfo.operatingSystemVersion
        return "FaceNotch \(Updates.mine) for Mac, macOS \(v.majorVersion).\(v.minorVersion)"
    }
    private static let plain = CharacterSet(charactersIn: "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~")
    static func coded(_ s: String) -> String { s.addingPercentEncoding(withAllowedCharacters: plain) ?? "" }

    static func gitHub(_ kind: Int, _ text: String) -> URL? {
        let t = text.trimmingCharacters(in: .whitespacesAndNewlines), first = t.split(separator: "\n").first.map(String.init) ?? ""
        let title = kinds[kind] + ": " + (first.count > 70 ? first.prefix(68) + "\u{2026}" : first)
        return URL(string: "https://github.com/soccersanskar/face-unlock/issues/new?title=\(coded(title))&body=\(coded(String(t.prefix(5000)) + "\n\n" + version))")
    }
    static func body(_ kind: Int, _ text: String) -> Data {
        Data([(kindLine, kinds[kind]), (textLine, String(text.trimmingCharacters(in: .whitespacesAndNewlines).prefix(5000))), (versionLine, version)].map { $0.0 + "=" + coded($0.1) }.joined(separator: "&").utf8)
    }
    static func send(_ kind: Int, _ text: String) async -> Bool {
        guard let u = URL(string: form + "/formResponse") else { return false }
        var r = URLRequest(url: u); r.httpMethod = "POST"; r.httpBody = body(kind, text); r.timeoutInterval = 20
        r.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type"); r.setValue(Updates.name, forHTTPHeaderField: "User-Agent")
        guard let (_, a) = try? await URLSession(configuration: .ephemeral).data(for: r) else { return false }
        return (a as? HTTPURLResponse)?.statusCode == 200
    }
}

struct FeedbackView: View {
    /// Tells the person what happened, and whether that's bad.
    var say: (String, Bool) -> Void
    @State private var kind = 0
    @State private var text = ""
    @State private var busy = false
    @State private var sent = false
    @FocusState private var here: Bool
    private var empty: Bool { text.trimmingCharacters(in: .whitespacesAndNewlines).count < 3 }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Segments(list: Feedback.kinds, value: $kind)
            ZStack(alignment: .topLeading) {
                TextEditor(text: $text).font(.system(size: 14)).scrollContentBackground(.hidden).scrollIndicators(.never).focused($here).padding(.horizontal, 11).padding(.vertical, 14)
                if text.isEmpty { Text(kind == 0 ? "What would make it better?" : "What went wrong, and what did you do just before?").font(.system(size: 14)).foregroundStyle(.white.opacity(0.4)).padding(.horizontal, 16).padding(.vertical, 14).allowsHitTesting(false) }
            }.frame(height: 200).background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Surface.rgb(0x1E1E23)))
                .overlay { RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(.white.opacity(here ? 0.3 : 0.08), lineWidth: 1).animation(.small, value: here) }
            HStack(spacing: 10) {
                if !Feedback.form.isEmpty { button(busy ? "Sending" : sent ? "Sent" : "Send", strong: true, go: send) }
                button("Post on GitHub", strong: Feedback.form.isEmpty) { if let u = Feedback.gitHub(kind, text) { NSWorkspace.shared.open(u) } }
                Spacer(minLength: 0)
            }.disabled(empty || busy).opacity(empty ? 0.45 : 1).animation(.small, value: empty)
            Text((Feedback.form.isEmpty ? "" : "Send needs no account, and only we can read it. ") + "GitHub needs an account, and everyone can read it there. Only \u{201C}\(Feedback.version)\u{201D} is added.")
                .font(.system(size: 12)).foregroundStyle(Color.dim).fixedSize(horizontal: false, vertical: true)
        }.frame(maxWidth: .infinity, alignment: .leading)
            // "Sent" is about the last one, not about what's being written now.
            .onChange(of: text) { _, t in if !t.isEmpty { sent = false } }
    }
    private func send() {
        busy = true
        Task { @MainActor in
            let ok = await Feedback.send(kind, text)
            withAnimation(.small) { busy = false; sent = ok; if ok { text = "" } }
            say(ok ? "Thank you, it's on its way" : "Couldn't send it. Check your internet", !ok)
        }
    }
    private func button(_ t: String, strong: Bool, go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 13, weight: .semibold)).contentTransition(.interpolate).foregroundStyle(strong ? .black : .white).padding(.horizontal, 18).frame(height: 34).background(Capsule().fill(strong ? Color.white : .white.opacity(0.12))) }.buttonStyle(Press())
    }
}

/// Takes the app off this Mac, with everything it keeps, and puts back what it changed.
enum Uninstall {
    /// All names under which one of the editions keeps something in the keychain.
    static let items = ["Face Unlock", "FaceNotch"]
    static var goes: [String] { ["The app itself, into the Trash", "The installer you downloaded, into the Trash", Edition.face ? "Your saved face and password, for good" : "Everything it saved, for good", "Its settings, notes, widgets and permissions"] }
    static var comes: [String] { (DockKeeper.shared.book.on ? ["Apple's Dock"] : []) + (Wallpaper.shared.on ? ["Your old wallpaper"] : []) }

    /// Our own installer, under any of its five names, also as a second copy that the browser numbered.
    static func isInstaller(_ name: String) -> Bool { name.hasPrefix("FaceNotch-Mac") && name.lowercased().hasSuffix(".dmg") }
    /// Puts away an installer that's still open, and moves the downloaded files into the Trash. Where macOS doesn't allow
    /// a look into a folder, what's in it stays.
    private static func clearInstallers() {
        let files = FileManager.default
        for v in files.mountedVolumeURLs(includingResourceValuesForKeys: nil) ?? [] where v.lastPathComponent.hasPrefix("FaceNotch") && files.fileExists(atPath: v.appendingPathComponent("FaceNotch.app").path) {
            try? NSWorkspace.shared.unmountAndEjectDevice(at: v)
        }
        for d in [FileManager.SearchPathDirectory.downloadsDirectory, .desktopDirectory] {
            guard let folder = files.urls(for: d, in: .userDomainMask).first else { continue }
            for f in (try? files.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil)) ?? [] where isInstaller(f.lastPathComponent) { try? files.trashItem(at: f, resultingItemURL: nil) }
        }
    }

    /// Calls back only if the app couldn't be moved. Otherwise it's gone.
    static func go(_ failed: @escaping (String) -> Void) {
        let agents = Agents.shared, files = FileManager.default, app = Bundle.main.bundleURL
        func end() {
            // The app goes first, so that nothing is taken apart when macOS doesn't let it go. The running copy stays alive.
            do { try files.trashItem(at: app, resultingItemURL: nil) } catch {
                Log.add("Uninstall: \(error.localizedDescription)")
                return failed("macOS didn't let it go. Quit it and drag FaceNotch from Applications to the Trash.")
            }
            // Also when none is noted as chosen: this desktop may still show one of ours.
            Moving.shared.stop(); Wallpaper.shared.putBack()
            // Stops the helpers and puts Apple's Dock and the notifications back.
            NSApp.delegate?.applicationWillTerminate?(Notification(name: NSApplication.willTerminateNotification))
            try? SMAppService.mainApp.unregister()
            clearInstallers()
            for s in items { SecItemDelete([kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: s] as CFDictionary) }
            try? files.removeItem(at: Store.folder)
            if let id = Bundle.main.bundleIdentifier {
                UserDefaults.standard.removePersistentDomain(forName: id); UserDefaults.standard.synchronize()
                let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/tccutil"); p.arguments = ["reset", "All", id]
                p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
                if (try? p.run()) != nil { p.waitUntilExit() }
            }
            // Not the usual way out, which would save everything once more.
            exit(0)
        }
        if agents.claude, !agents.busy { agents.connect(false) { _ in end() } } else { end() }
    }
}

/// Asks once, and says what happens.
struct UninstallCard: View {
    var close: () -> Void
    @State private var busy = false
    @State private var wrong: String?
    var body: some View {
        ZStack {
            Color.black.opacity(0.55).contentShape(Rectangle()).onTapGesture { if !busy { close() } }
            VStack(alignment: .leading, spacing: 0) {
                Text("Uninstall FaceNotch?").font(.system(size: 19, weight: .bold)).tracking(-0.3)
                part("What goes", Uninstall.goes, "minus").padding(.top, 18)
                if !Uninstall.comes.isEmpty { part("What comes back", Uninstall.comes, "arrow.uturn.backward").padding(.top, 16) }
                if let wrong { Text(wrong).font(.system(size: 12.5, weight: .medium)).fixedSize(horizontal: false, vertical: true).padding(.top, 16) }
                HStack(spacing: 10) {
                    button("Keep it", .white.opacity(0.13), .white, close).keyboardShortcut(.cancelAction)
                    button(busy ? "One moment" : "Uninstall", Surface.rgb(0xE5484D), .white) { withAnimation(.small) { busy = true; wrong = nil }; Uninstall.go { w in withAnimation(.small) { busy = false; wrong = w } } }
                }.disabled(busy).padding(.top, 24)
            }.padding(26).frame(width: 380).background(RoundedRectangle(cornerRadius: 26, style: .continuous).fill(Surface.rgb(0x232329)).shadow(color: .black.opacity(0.5), radius: 40, y: 16))
        }.foregroundStyle(.white)
    }
    private func part(_ t: String, _ l: [String], _ symbol: String) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(t).font(.system(size: 12, weight: .semibold)).foregroundStyle(Color.dim)
            ForEach(l, id: \.self) { w in HStack(spacing: 10) { Image(systemName: symbol).font(.system(size: 10.5, weight: .bold)).foregroundStyle(Color.dim).frame(width: 14); Text(w).font(.system(size: 13.5, weight: .medium)) } }
        }
    }
    private func button(_ t: String, _ ground: Color, _ words: Color, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 13.5, weight: .semibold)).foregroundStyle(words).frame(maxWidth: .infinity).frame(height: 38).background(Capsule().fill(ground)) }.buttonStyle(Press())
    }
}
