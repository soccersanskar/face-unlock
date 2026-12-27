import AppKit
import CryptoKit
import SwiftUI
import UniformTypeIdentifiers

/// One of the pictures to choose from. The app has a small one of each, the large one comes from the internet when it's chosen. Windows has the same.
struct Scenery: Decodable, Equatable {
    var id: String, section: String, name: String, file: String, bytes: Int, sha256: String
    /// What moves over it, and its two main colors. Nothing that moves, and it's a still one.
    var moves: Moves?, colors: Colors?
    /// A video that loops, instead of things that move over the picture. The picture is its first frame.
    var video: Video?
    struct Video: Decodable, Equatable { var file: String, bytes: Int, sha256: String }
    /// Read loosely: one odd entry mustn't cost the whole list.
    struct Moves: Decodable, Equatable {
        var list: [Movement]
        init(from d: Decoder) throws {
            struct Try: Decodable { var move: Movement?; init(from d: Decoder) throws { move = try? Movement(from: d) } }
            list = ((try? d.singleValueContainer().decode([Try].self)) ?? []).compactMap(\.move)
        }
    }
    struct Colors: Decodable, Equatable {
        var tints: [Int]
        init(from d: Decoder) throws { tints = ((try? d.singleValueContainer().decode([String].self)) ?? []).compactMap(Scenery.tint) }
    }
    /// "#RRGGBB" as a number.
    static func tint(_ s: String) -> Int? { Int(s.drop { $0 == "#" }, radix: 16) }
    /// Says where its water is and which way things flow.
    func map() -> CGImage? { Bundle.main.url(forResource: id + ".move", withExtension: "webp", subdirectory: "walls").flatMap { Self.small($0) } }
    private struct List: Decodable { var from: String, videoFrom: String?, sections: [String], pictures: [Scenery] }
    private static let list: List = {
        guard let u = Bundle.main.url(forResource: "walls", withExtension: "json", subdirectory: "walls"), let d = try? Data(contentsOf: u), let l = try? JSONDecoder().decode(List.self, from: d) else { return List(from: "", videoFrom: nil, sections: [], pictures: []) }
        return l
    }()
    static var all: [Scenery] { list.pictures }
    static var sections: [String] { list.sections }
    /// The sections that are videos, and those of still pictures. Only the videos move.
    static var videoSections: [String] { sections.filter { s in of(s).contains { $0.video != nil } } }
    static var stillSections: [String] { sections.filter { !videoSections.contains($0) } }
    /// The first one of a section is its cover.
    static func of(_ s: String) -> [Scenery] { all.filter { $0.section == s } }

    /// Its name in our folder. The pictures up to 3.2 had only their name there.
    var kept: String { "w-" + id }
    /// Nothing but one fixed state of our own pictures. Those with a video, and their videos, are in a later one than the rest.
    var web: URL? { Self.fixed(video == nil ? Self.list.from : Self.list.videoFrom, file, "webp") }
    var videoWeb: URL? { video.flatMap { Self.fixed(Self.list.videoFrom, $0.file, "mp4") } }
    private static func fixed(_ from: String?, _ file: String, _ kind: String) -> URL? {
        guard let from, from.range(of: "^https://raw\\.githubusercontent\\.com/soccersanskar/face-unlock/[0-9a-f]{40}/$", options: .regularExpression) != nil, file.range(of: "^[A-Za-z0-9_-]+\\.\(kind)$", options: .regularExpression) != nil else { return nil }
        return URL(string: from + file)
    }
    /// The short small loop that comes with the app, for the pointer.
    var loop: URL? { video == nil ? nil : Bundle.main.url(forResource: id, withExtension: "mp4", subdirectory: "walls") }
    func right(_ d: Data) -> Bool { d.count == bytes && SHA256.hash(data: d).map { String(format: "%02x", $0) }.joined() == sha256.lowercased() }
    func small() -> CGImage? { Bundle.main.url(forResource: id, withExtension: "webp", subdirectory: "walls").flatMap { Self.small($0) } }
    /// Read without opening the whole picture.
    static func small(_ f: URL, _ side: Int = 480) -> CGImage? {
        guard let s = CGImageSourceCreateWithURL(f as CFURL, nil) else { return nil }
        return CGImageSourceCreateThumbnailAtIndex(s, 0, [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceThumbnailMaxPixelSize: side] as CFDictionary)
    }
}

/// Changes the picture on the desktop, and remembers the one that was there.
final class Wallpaper: ObservableObject {
    static let shared = Wallpaper()
    private struct Kept: Codable { var name: String?; var own: String?; var before: [String: String] = [:] }
    private var kept = UserDefaults.standard.data(forKey: "wallpaper").flatMap { try? JSONDecoder().decode(Kept.self, from: $0) } ?? Kept() { didSet { UserDefaults.standard.set(try? JSONEncoder().encode(kept), forKey: "wallpaper") } }
    @Published private(set) var name: String?
    /// A small one of the person's own picture.
    @Published private(set) var own: NSImage?
    @Published private(set) var busy: String?
    @Published private(set) var small: [String: CGImage] = [:]
    var on: Bool { name != nil || own != nil }
    private var watching: [NSObjectProtocol] = [], turn = 0
    private let queue = DispatchQueue(label: "wallpaper", qos: .userInitiated)
    static let folder: URL = { let u = Store.folder.appendingPathComponent("Wallpapers"); try? FileManager.default.createDirectory(at: u, withIntermediateDirectories: true); return u }()

    private init() { name = kept.name; own = kept.own.flatMap { NSImage(contentsOf: Self.folder.appendingPathComponent($0)) }.map(Self.shrunk) }

    /// macOS changes only the desktop that's in front, so the others get theirs when they come to the front.
    func start() {
        WallMatch.shared.start()
        let again: (Notification) -> Void = { [weak self] _ in DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) { self?.follow() } }
        watching = [NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.activeSpaceDidChangeNotification, object: nil, queue: .main, using: again),
                    NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main, using: again)]
        // Put back while this desktop wasn't in front, and the app was quit before it came there: it gets the old one now.
        DispatchQueue.main.async { [weak self] in if self?.on == false { self?.follow() } }
    }
    private var wanted: Set<String> = [], asked: Set<String> = []
    /// The small one, or nil while it's being read. Only those that somebody sees are read, all of them together would need 40 MB.
    func picture(_ k: String?) -> CGImage? {
        guard let k else { return nil }
        if let i = small[k] { return i }
        guard Thread.isMainThread, asked.insert(k).inserted else { return nil }
        if wanted.isEmpty { DispatchQueue.main.async { [weak self] in self?.fetch() } }
        wanted.insert(k)
        return nil
    }
    private func fetch() {
        let l = wanted; wanted = []
        queue.async { [weak self] in
            var new: [String: CGImage] = [:]
            for k in l { new[k] = Self.read(one: k) }
            DispatchQueue.main.async { guard let self, l.isSubset(of: self.asked) else { return }; withAnimation(.small) { self.small.merge(new) { $1 } } }
        }
    }
    /// One from before is only on the desktop any more.
    private static func read(one k: String) -> CGImage? { Scenery.all.first { $0.kept == k }?.small() ?? Scenery.small(folder.appendingPathComponent(k + ".jpg")) }
    func letGo() { wanted = []; asked = []; if !small.isEmpty { small = [:] } }
    /// All of them at once, for the pictures of the tests.
    func drawNow() { for k in Scenery.all.map(\.kept) + [name].compactMap({ $0 }) where small[k] == nil { small[k] = Self.read(one: k) } }

    static func number(_ s: NSScreen) -> CGDirectDisplayID? { (s.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value }
    private static func id(_ s: NSScreen) -> String { "\(number(s) ?? 0)" }
    /// The file that's on the desktop, if it's one of ours.
    var shown: URL? { (kept.own ?? kept.name.map { $0 + ".jpg" }).map { Self.folder.appendingPathComponent($0) } }
    static func ours(_ u: URL?) -> Bool { u?.standardizedFileURL.path.hasPrefix(folder.standardizedFileURL.path) == true }
    /// What was there before ours.
    private func note() {
        for s in NSScreen.screens { if let u = NSWorkspace.shared.desktopImageURL(for: s), !Self.ours(u) { kept.before[Self.id(s)] = u.path } }
    }

    /// How much of it has come, from 0 to 1.
    @Published private(set) var part = 0.0
    private var load: URLSessionDataTask?, following: NSKeyValueObservation?
    static var web: URLSession = { let c = URLSessionConfiguration.ephemeral; c.timeoutIntervalForRequest = 15; c.httpAdditionalHeaders = ["User-Agent": Updates.name]; return URLSession(configuration: c) }()

    /// - Parameter done: Says what went wrong, or nil. It isn't called when another one was chosen meanwhile.
    func choose(_ s: Scenery, done: @escaping (String?) -> Void) {
        guard busy != s.kept else { return }
        load?.cancel(); load = nil; following = nil; turn += 1
        let mine = turn, u = Self.folder.appendingPathComponent(s.kept + ".jpg")
        func end(_ wrong: String?) { guard turn == mine else { return }; withAnimation(.small) { busy = nil }; load = nil; following = nil; done(wrong) }
        func apply() {
            guard turn == mine else { return }
            note()
            guard NSScreen.screens.map({ Self.set(u, $0) }).allSatisfy({ $0 }) else { return end("macOS didn't take it") }
            withAnimation(.small) { name = s.kept; own = nil }
            kept.name = s.kept; kept.own = nil; tidy(); end(nil)
        }
        // The one that's up already doesn't spread again.
        func use() {
            guard turn == mine else { return }
            if name == s.kept { apply() } else { Reveal.play(u, then: apply) }
        }
        if FileManager.default.fileExists(atPath: u.path) { return use() }
        guard let web = s.web else { return end("Couldn't load it") }
        withAnimation(.small) { busy = s.kept; part = 0 }
        let t = Self.web.dataTask(with: web) { [weak self] d, a, _ in
            let whole = (a as? HTTPURLResponse)?.statusCode == 200 ? d : nil
            self?.queue.async {
                let ok = whole.map { s.right($0) && Self.jpeg($0, u) } ?? false
                DispatchQueue.main.async { if ok { use() } else { end(whole == nil ? "Check your internet" : "Couldn't load it") } }
            }
        }
        following = t.progress.observe(\.fractionCompleted) { [weak self] p, _ in
            let n = p.fractionCompleted
            DispatchQueue.main.async { if self?.turn == mine { withAnimation(.small) { self?.part = n } } }
        }
        load = t; t.resume()
    }
    /// The pictures travel small. macOS gets a kind that every version of it can show.
    private static func jpeg(_ from: Data, _ to: URL) -> Bool {
        let part = folder.appendingPathComponent("part")
        guard let s = CGImageSourceCreateWithData(from as CFData, nil), CGImageSourceGetCount(s) > 0, let d = CGImageDestinationCreateWithURL(part as CFURL, UTType.jpeg.identifier as CFString, 1, nil) else { return false }
        CGImageDestinationAddImageFromSource(d, s, 0, [kCGImageDestinationLossyCompressionQuality: 0.93] as CFDictionary)
        return CGImageDestinationFinalize(d) && (try? FileManager.default.moveItem(at: part, to: to)) != nil
    }
    private static func set(_ u: URL, _ s: NSScreen) -> Bool {
        (try? NSWorkspace.shared.setDesktopImageURL(u, for: s, options: [.imageScaling: NSImageScaling.scaleProportionallyUpOrDown.rawValue, .allowClipping: true])) != nil
    }

    /// One of ours that isn't listed any more, but is still here from before.
    func again(_ n: String) -> Bool {
        let u = Self.folder.appendingPathComponent(n + ".jpg")
        guard FileManager.default.fileExists(atPath: u.path) else { return false }
        note()
        guard NSScreen.screens.map({ Self.set(u, $0) }).allSatisfy({ $0 }) else { return false }
        load?.cancel(); load = nil; following = nil; turn += 1
        withAnimation(.small) { name = n; own = nil; busy = nil }
        kept.name = n; kept.own = nil; tidy(); return true
    }

    /// Lets the person look for a picture. It's copied, so it may be moved or deleted later.
    func pick(done: @escaping (Bool) -> Void) {
        let p = NSOpenPanel(); p.allowedContentTypes = [.image]; p.allowsMultipleSelection = false; p.canChooseDirectories = false; p.message = "Choose a picture for your desktop"; p.prompt = "Use it"
        NSApp.activate(ignoringOtherApps: true)
        p.begin { [weak self] r in
            guard let self, r == .OK, let u = p.url else { return }
            self.turn += 1; let mine = self.turn
            self.load?.cancel(); self.load = nil; self.following = nil; withAnimation(.small) { self.busy = nil }
            Reveal.play(u) { if self.turn == mine { done(self.take(u)) } }
        }
    }
    func take(_ u: URL) -> Bool {
        let kind = u.pathExtension.lowercased(), same = ["jpg", "jpeg", "png", "heic"].contains(kind), n = "Own-\(UUID().uuidString.prefix(8)).\(same ? kind : "jpg")", to = Self.folder.appendingPathComponent(n)
        note()
        guard let i = NSImage(contentsOf: u), same ? (try? FileManager.default.copyItem(at: u, to: to)) != nil : (try? Data(contentsOf: u)).map { Self.jpeg($0, to) } == true, NSScreen.screens.map({ Self.set(to, $0) }).allSatisfy({ $0 }) else { try? FileManager.default.removeItem(at: to); return false }
        // One that's still loading would come over it.
        load?.cancel(); load = nil; following = nil; turn += 1
        withAnimation(.small) { name = nil; own = Self.shrunk(i); busy = nil }
        kept.name = nil; kept.own = n; tidy(); return true
    }
    private static func shrunk(_ i: NSImage) -> NSImage {
        let k = min(1, 400 / max(i.size.width, i.size.height, 1)), z = NSSize(width: max(1, i.size.width * k), height: max(1, i.size.height * k))
        return NSImage(size: z, flipped: false) { i.draw(in: $0); return true }
    }

    /// Whether the old picture itself came back. A moving one of macOS can't be named by an app, so there it's macOS' own still one.
    @discardableResult func putBack() -> Bool {
        withAnimation(.small) { name = nil; own = nil }
        kept.name = nil; kept.own = nil; turn += 1
        // One that's still on its way doesn't come any more.
        load?.cancel(); load = nil; following = nil; busy = nil
        var same = true
        for s in NSScreen.screens { same = restore(s) && same }
        return same
    }
    private func restore(_ s: NSScreen) -> Bool {
        guard Self.ours(NSWorkspace.shared.desktopImageURL(for: s)) else { return true }
        // A screen can come back under another number. If all of them had the same picture, it's that one.
        let plain = "/System/Library/CoreServices/DefaultDesktop.heic", all = Set(kept.before.values)
        let b = kept.before[Self.id(s)] ?? (all.count == 1 ? all.first : nil) ?? plain
        if b != plain, FileManager.default.fileExists(atPath: b), Self.set(URL(fileURLWithPath: b), s) { return true }
        _ = Self.set(URL(fileURLWithPath: plain), s); return false
    }
    /// A desktop that has just come to the front. One that got another picture by hand is left alone.
    private func follow() {
        let w = NSWorkspace.shared
        for s in NSScreen.screens {
            guard let u = w.desktopImageURL(for: s) else { continue }
            if !on { if Self.ours(u) { _ = restore(s) }; continue }
            let was = kept.before[Self.id(s)]
            guard Self.ours(u) || was == nil || u.path == was else { continue }
            if was == nil, !Self.ours(u) { kept.before[Self.id(s)] = u.path }
            if let o = kept.own { let f = Self.folder.appendingPathComponent(o); if u.lastPathComponent != o { _ = Self.set(f, s) } }
            else if let n = kept.name, u.lastPathComponent != n + ".jpg" { let f = Self.folder.appendingPathComponent(n + ".jpg"); if FileManager.default.fileExists(atPath: f.path) { _ = Self.set(f, s) } }
        }
    }
    /// Older pictures of the person's own aren't needed any more. Other desktops may still show them until they come to the front, macOS keeps a copy.
    private func tidy() {
        for u in (try? FileManager.default.contentsOfDirectory(at: Self.folder, includingPropertiesForKeys: nil)) ?? [] where u.lastPathComponent.hasPrefix("Own-") && u.lastPathComponent != kept.own { try? FileManager.default.removeItem(at: u) }
    }
}

/// macOS' own window for colors, with every one there is.
final class Colours: NSObject {
    static let shared = Colours()
    private var told: ((Int) -> Void)?
    func open(_ now: Int, _ told: @escaping (Int) -> Void) {
        let p = NSColorPanel.shared
        self.told = nil
        p.showsAlpha = false; p.isContinuous = true; p.level = .floating; p.hidesOnDeactivate = false
        p.color = NSColor(srgbRed: CGFloat(now >> 16 & 255) / 255, green: CGFloat(now >> 8 & 255) / 255, blue: CGFloat(now & 255) / 255, alpha: 1)
        p.setTarget(self); p.setAction(#selector(changed(_:)))
        self.told = told
        NSApp.activate(ignoringOtherApps: true); p.makeKeyAndOrderFront(nil)
    }
    @objc private func changed(_ p: NSColorPanel) {
        guard let c = p.color.usingColorSpace(.sRGB) else { return }
        func n(_ v: CGFloat) -> Int { Int((max(0, min(1, v)) * 255).rounded()) }
        told?(n(c.redComponent) << 16 | n(c.greenComponent) << 8 | n(c.blueComponent))
    }
}

// MARK: The page

/// One picture. Its name shows while the pointer is on it, and a small ring fills while it loads.
/// Where it can move, it has a small sign, shows how while the pointer is on it, and moves as soon as it's clicked.
struct WallTile: View {
    var s: Scenery
    /// False in the sections of still pictures: there it's put up still, also one that could move.
    var live = true
    var state: NotchState
    @ObservedObject var paper: Wallpaper
    /// Where there's a large preview, the pointer shows it there and not in the tile.
    var hover: ((Scenery?) -> Void)? = nil
    @ObservedObject var moving = Moving.shared
    @ObservedObject var videos = VideoWalls.shared
    @State private var over = false
    @Environment(\.accessibilityReduceMotion) private var calm
    var body: some View {
        let fetching = videos.loading == s.id, busy = paper.busy == s.kept || fetching, scene = live ? MovingScene.all.first { $0.id == s.id } : nil
        let moves = moving.on && moving.film == nil && moving.scene?.id == s.id
        let on = paper.name == s.kept && moves == (scene != nil)
        let rest = on && moves ? moving.resting : nil
        Button {
            if let scene { moving.choose(scene) { state.did($0 ?? moving.resting?.words ?? "\(s.name) is moving", bad: $0 != nil) } }
            else { moving.still(s) { state.did($0 ?? "\(s.name) is on the desktop", bad: $0 != nil) } }
        } label: {
            Color.white.opacity(0.06).overlay { if let i = paper.picture(s.kept) { Image(decorative: i, scale: 1).resizable().scaledToFill().transition(.opacity) } }
                .overlay { if over, hover == nil, !calm || Glide.always, let scene, let i = paper.picture(s.kept) { MovingPreview(scene: scene, picture: i).transition(.opacity) } }
                .overlay { if over { LinearGradient(colors: [.clear, .black.opacity(0.55)], startPoint: .center, endPoint: .bottom).transition(.opacity) } }
                .overlay(alignment: .bottomLeading) { if over { Text(s.name).font(Letters.face(11, .semibold)).foregroundStyle(.white).lineLimit(1).padding(.horizontal, 8).padding(.vertical, 5).transition(.opacity) } }
                .overlay(alignment: .topTrailing) { if scene != nil { Image(systemName: rest == nil ? "play.fill" : "pause.fill").font(.system(size: 8, weight: .bold)).foregroundStyle(.white).frame(width: 18, height: 18).background(Circle().fill(.black.opacity(0.55))).padding(6).help(rest?.words ?? "This one moves") } }
                .overlay {
                    if busy {
                        ZStack { Circle().fill(.black.opacity(0.45)); Circle().stroke(.white.opacity(0.25), lineWidth: 2.5).padding(5); Circle().trim(from: 0, to: max(0.04, fetching ? videos.part : paper.part)).stroke(.white, style: StrokeStyle(lineWidth: 2.5, lineCap: .round)).rotationEffect(.degrees(-90)).padding(5) }
                            .frame(width: 30, height: 30).transition(.scale(scale: 0.7).combined(with: .opacity))
                    }
                }
                .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                .overlay { RoundedRectangle(cornerRadius: 12, style: .continuous).strokeBorder(.white.opacity(on ? 1 : 0.13), lineWidth: on ? 2 : 1).animation(.small, value: on) }.contentShape(Rectangle())
        }.buttonStyle(Press()).onHover { h in withAnimation(.small) { over = h }; hover?(h ? s : nil) }.accessibilityLabel(s.name).accessibilityValue(scene == nil ? "" : "Moves").accessibilityAddTraits(on ? .isSelected : [])
    }
}

