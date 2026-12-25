import AppKit
import Security
import SwiftUI

struct Visitor: Identifiable, Equatable { var id: String; var when: Date }

/// "Who tried to get in": one small picture for each stranger that the lock screen turned down. They are encrypted
/// with the same key as the learned faces and never leave this Mac. Old ones go by themselves.
final class Visitors {
    static let shared = Visitors(folder: Store.folder.appendingPathComponent("visitors"), vault: .shared)
    static let most = 24, days = 30.0
    private let folder: URL, vault: Vault
    private static let stamp: DateFormatter = { let f = DateFormatter(); f.locale = Locale(identifier: "en_US_POSIX"); f.dateFormat = "yyyyMMdd-HHmmss-SSS"; return f }()
    init(folder: URL, vault: Vault) { (self.folder, self.vault) = (folder, vault) }

    private func file(_ id: String) -> URL { folder.appendingPathComponent(id + ".dat") }

    /// Never gets in the way of unlocking, whatever goes wrong.
    func save(_ jpg: Data, at d: Date = Date()) {
        do {
            guard let sealed = try vault.seal(jpg) else { return }
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
            try sealed.write(to: file(Self.stamp.string(from: d)), options: .atomic)
            tidy()
            Log.add("Kept a picture of a stranger")
        } catch { Log.add("Couldn't keep the picture: \(error.localizedDescription)") }
    }

    /// Newest first.
    var all: [Visitor] {
        ((try? FileManager.default.contentsOfDirectory(atPath: folder.path)) ?? []).filter { $0.hasSuffix(".dat") }.map { String($0.dropLast(4)) }
            .compactMap { id in Self.stamp.date(from: id).map { Visitor(id: id, when: $0) } }.sorted { $0.when > $1.when }
    }
    func tidy(_ now: Date = Date()) {
        for (i, v) in all.enumerated() where i >= Self.most || now.timeIntervalSince(v.when) > Self.days * 86_400 { delete(v) }
    }
    func picture(_ v: Visitor) -> Data? { (try? Data(contentsOf: file(v.id))).flatMap { try? vault.unseal($0) } }
    func delete(_ v: Visitor) { try? FileManager.default.removeItem(at: file(v.id)) }
    func deleteAll() { try? FileManager.default.removeItem(at: folder) }

    /// How many came since the owner last looked at the list.
    var new: Int { let s = UserDefaults.standard.double(forKey: "visitorsSeen"); return all.filter { $0.when.timeIntervalSinceReferenceDate > s }.count }
    func seen() { UserDefaults.standard.set(Date().timeIntervalSinceReferenceDate, forKey: "visitorsSeen") }

    static func when(_ d: Date) -> String {
        let f = DateFormatter(); f.timeStyle = .short; f.dateStyle = .medium; f.doesRelativeDateFormatting = true
        return f.string(from: d)
    }
}

/// What face unlock kept, for the edition that doesn't have it. It's deleted without ever being opened.
enum Leftovers {
    /// Says whether there was anything. An API key from another edition goes too, because it was encrypted with the same key.
    @discardableResult static func remove(service: String = "Face Unlock", folder: URL = Store.folder, own: Vault = .shared) -> Bool {
        let files = FileManager.default
        SecKeychainSetUserInteractionAllowed(false)
        let item = SecItemDelete([kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: service] as CFDictionary)
        SecKeychainSetUserInteractionAllowed(true)
        if item != errSecSuccess, item != errSecItemNotFound { Log.add("The keychain kept the password of face unlock: \(item)") }
        var had = item == errSecSuccess
        for f in ["faces.dat", "visitors"].map({ folder.appendingPathComponent($0) }) where files.fileExists(atPath: f.path) { had = true; try? files.removeItem(at: f) }
        let key = folder.appendingPathComponent("claude-key.dat")
        if let d = try? Data(contentsOf: key), ((try? own.unseal(d)) ?? nil) == nil { try? files.removeItem(at: key) }
        return had
    }
    /// Only face unlock needed these, so macOS takes them back.
    static func returnPermissions() {
        guard let me = Bundle.main.bundleIdentifier else { return }
        // The first time, macOS says yes and keeps Accessibility. The second time it goes.
        for s in ["Accessibility", "PostEvent", "Camera", "Accessibility"] {
            let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/tccutil"); p.arguments = ["reset", s, me]
            p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
            do { try p.run(); p.waitUntilExit(); if p.terminationStatus != 0 { Log.add("macOS kept the permission \(s)") } } catch { Log.add("macOS kept the permission \(s)") }
        }
    }
}

/// The page in the window that shows them.
struct VisitorsPage: View {
    @ObservedObject var s: Setup
    var list = Visitors.shared
    @State private var all: [Visitor] = []
    @State private var pictures: [String: NSImage] = [:]
    @State private var big: Visitor?
    @State private var keep = Prefs.visitors
    @State private var sure = false

    var body: some View {
        VStack(spacing: 0) {
            Text("Who tried to get in").font(.system(size: 24, weight: .semibold)).tracking(-0.4).padding(.top, 52)
            Text(all.isEmpty ? "Nobody so far." : "They stay on this Mac, encrypted, for up to 30 days.").font(.system(size: 13.5)).foregroundStyle(Color.dim).padding(.top, 5)
            ScrollView {
                LazyVGrid(columns: Array(repeating: GridItem(.fixed(118), spacing: 9), count: 3), spacing: 12) {
                    ForEach(all) { v in
                        Button { withAnimation(.open) { big = v } } label: {
                            VStack(spacing: 5) {
                                photo(v, 118, 90, 14)
                                Text(Visitors.when(v.when)).font(.system(size: 10.5)).foregroundStyle(Color.dim).lineLimit(1).minimumScaleFactor(0.8)
                            }
                        }.buttonStyle(Press())
                    }
                }.padding(.vertical, 4)
            }.scrollIndicators(.never).frame(width: 372).padding(.top, 20)
            HStack {
                VStack(alignment: .leading, spacing: 2) { Text("Keep a picture"); Text("When your Mac turns a stranger down").font(.system(size: 11.5)).foregroundStyle(Color.dim) }
                Spacer()
                Toggle("", isOn: $keep).labelsHidden().toggleStyle(Switch())
            }.font(.system(size: 13.5, weight: .medium)).padding(.horizontal, 16).frame(width: 372, height: 58).modifier(Glass(corner: 18)).onChange(of: keep) { _, v in Prefs.visitors = v }
            Text("It shows anyone who sat there, also family or friends, so tell the people you share this Mac with.").font(.system(size: 11.5)).foregroundStyle(Color.dim).multilineTextAlignment(.center).frame(width: 340).padding(.top, 10)
            HStack(spacing: 14) {
                if !all.isEmpty { Button("Delete all") { sure = true }.buttonStyle(Quiet()) }
                Button("Back") { s.go(.main) }.buttonStyle(Quiet()).keyboardShortcut(.cancelAction)
            }.padding(.vertical, 14)
        }
        .overlay {
            if let v = big {
                ZStack {
                    Color.black.opacity(0.88).onTapGesture { withAnimation(.close) { big = nil } }
                    VStack(spacing: 14) {
                        photo(v, 400, 300, 24)
                        Text(Visitors.when(v.when)).font(.system(size: 15, weight: .semibold))
                        HStack(spacing: 14) {
                            Button("Delete") { list.delete(v); withAnimation(.close) { big = nil; read() } }.buttonStyle(Quiet())
                            Button("Close") { withAnimation(.close) { big = nil } }.buttonStyle(Quiet())
                        }
                    }
                }.transition(.opacity)
            }
        }
        .onAppear { read(); list.seen() }
        .confirmationDialog("Delete all of these pictures?", isPresented: $sure) { Button("Delete", role: .destructive) { list.deleteAll(); read() } }
    }

    private func read() {
        all = list.all
        for v in all where pictures[v.id] == nil { pictures[v.id] = list.picture(v).flatMap(NSImage.init(data:)) }
    }
    private func photo(_ v: Visitor, _ w: CGFloat, _ h: CGFloat, _ corner: CGFloat) -> some View {
        ZStack {
            Color.white.opacity(0.09)
            if let i = pictures[v.id] { Image(nsImage: i).resizable().aspectRatio(contentMode: .fill) } else { Image(systemName: "person.slash").font(.system(size: 20)).foregroundStyle(Color.dim) }
        }.frame(width: w, height: h).clipShape(RoundedRectangle(cornerRadius: corner, style: .continuous))
    }
}
