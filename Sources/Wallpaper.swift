import AppKit
import CryptoKit
import SwiftUI
import UniformTypeIdentifiers

/// One of the pictures to choose from. The app has a small one of each, the large one comes from the internet when it's chosen. Windows has the same.
struct Scenery: Decodable, Equatable {
    var id: String, section: String, name: String, file: String, bytes: Int, sha256: String
    private struct List: Decodable { var from: String, sections: [String], pictures: [Scenery] }
    private static let list: List = {
        guard let u = Bundle.main.url(forResource: "walls", withExtension: "json", subdirectory: "walls"), let d = try? Data(contentsOf: u), let l = try? JSONDecoder().decode(List.self, from: d) else { return List(from: "", sections: [], pictures: []) }
        return l
    }()
    static var all: [Scenery] { list.pictures }
    static var sections: [String] { list.sections }
    /// The first one of a section is its cover.
    static func of(_ s: String) -> [Scenery] { all.filter { $0.section == s } }

    /// Its name in our folder. The pictures up to 3.2 had only their name there.
    var kept: String { "w-" + id }
    /// Nothing but one fixed state of our own pictures.
    var web: URL? {
        guard Self.list.from.range(of: "^https://raw\\.githubusercontent\\.com/soccersanskar/face-unlock/[0-9a-f]{40}/$", options: .regularExpression) != nil, file.range(of: "^[A-Za-z0-9_-]+\\.webp$", options: .regularExpression) != nil else { return nil }
        return URL(string: Self.list.from + file)
    }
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
        let again: (Notification) -> Void = { [weak self] _ in DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) { self?.follow() } }
        watching = [NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.activeSpaceDidChangeNotification, object: nil, queue: .main, using: again),
                    NotificationCenter.default.addObserver(forName: NSApplication.didChangeScreenParametersNotification, object: nil, queue: .main, using: again)]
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
        func use() {
            guard turn == mine else { return }
            note()
            guard NSScreen.screens.map({ Self.set(u, $0) }).allSatisfy({ $0 }) else { return end("macOS didn't take it") }
            withAnimation(.small) { name = s.kept; own = nil }
            kept.name = s.kept; kept.own = nil; tidy(); end(nil)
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

    /// Lets the person look for a picture. It's copied, so it may be moved or deleted later.
    func pick(done: @escaping (Bool) -> Void) {
        let p = NSOpenPanel(); p.allowedContentTypes = [.image]; p.allowsMultipleSelection = false; p.canChooseDirectories = false; p.message = "Choose a picture for your desktop"; p.prompt = "Use it"
        NSApp.activate(ignoringOtherApps: true)
        p.begin { [weak self] r in
            guard let self, r == .OK, let u = p.url else { return }
            done(self.take(u))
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
        var same = true
        for s in NSScreen.screens { same = restore(s) && same }
        return same
    }
    private func restore(_ s: NSScreen) -> Bool {
        guard Self.ours(NSWorkspace.shared.desktopImageURL(for: s)) else { return true }
        let plain = "/System/Library/CoreServices/DefaultDesktop.heic", b = kept.before[Self.id(s)] ?? plain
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

/// What's on the desktop: the clock and the picture.
struct DesktopPage: View {
    @ObservedObject var state: NotchState
    @ObservedObject var keeper = DeskKeeper.shared
    @ObservedObject var paper = Wallpaper.shared
    @ObservedObject var worn = Looks.shared
    @Environment(\.style) private var style
    @Namespace private var grow
    var back: () -> Void
    static let parts = ["Widgets", "Clock", "Wallpaper", "Moving", "Looks"]
    static func height(_ part: Int, _ screens: Int) -> CGFloat { 72 + body(part, screens) }
    private static func body(_ part: Int, _ screens: Int) -> CGFloat {
        switch part {
        case 0: return WidgetStrip.height
        case 1: return screens > 1 ? 264 : 224
        case 2: return 282
        case 3: return MovingPicks.height(screens)
        // Three rows at the most, then it scrolls.
        default: return 92 * CGFloat(min(3, (Looks.ready.count + Looks.shared.own.count + 4) / 4)) + 34
        }
    }
    private var desk: Desk { keeper.desk }

    var body: some View {
        VStack(spacing: 10) {
            HStack(spacing: 10) {
                Parts(names: Self.parts, at: state.deskPart) { state.deskPart = $0 }
                if !style.desktop { Button(action: back) { Text("Done").font(Letters.face(12, .semibold)).foregroundStyle(Color.dim).padding(.horizontal, 6).frame(height: 26) }.buttonStyle(Press()) }
            }.frame(height: 32)
            Group {
                switch state.deskPart {
                case 0: WidgetStrip(state: state)
                case 1: clock
                case 2: pictures
                case 3: MovingPicks { state.did($0, bad: $1) }
                default: looks
                }
            }.frame(height: Self.body(state.deskPart, keeper.screens), alignment: .top).transition(Paging()).animation(Move.page, value: state.deskPart)
        }
    }

    // MARK: Looks

    private var looks: some View {
        VStack(spacing: 8) {
            ScrollView { LookPictures(looks: worn, style: style, behind: paper.picture(paper.name ?? Scenery.all.first?.kept), across: 4, high: 58) { state.did($0, bad: true) }.padding(4) }.scrollIndicators(.never).padding(-4)
            HStack {
                Text("A look changes the notch, the clock and the wallpaper").font(Letters.face(11.5)).foregroundStyle(Color.dim).lineLimit(1).minimumScaleFactor(0.85)
                Spacer(minLength: 8)
                if worn.before != nil { Button { worn.back { if let w = $0 { state.did(w, bad: true) } } } label: { Text("Undo").font(Letters.face(12, .semibold)).padding(.horizontal, 12).frame(height: 26).background(Capsule().fill(Color.tile)) }.buttonStyle(Press()).transition(.blurReplace) }
            }.frame(height: 26)
        }
    }

    // MARK: The clock

    private var clock: some View {
        VStack(spacing: 10) {
            HStack(spacing: 14) {
                preview
                VStack(alignment: .leading, spacing: 6) {
                    flag("On the desktop", desk.on, strong: true) { v in keeper.change { $0.on = v } }
                    flag("Weather and music", desk.extra) { v in keeper.change { $0.extra = v } }
                    if desk.on { Chip(keeper.moving ? "Done" : "Move it", keeper.moving ? "checkmark" : "arrow.up.and.down.and.arrow.left.and.right", on: keeper.moving) { keeper.move(!keeper.moving) }.transition(.blurReplace) }
                    Spacer(minLength: 0)
                    Text("Click a dot to put it there").font(Letters.face(11.5)).foregroundStyle(Color.dim)
                }.frame(maxWidth: .infinity, alignment: .leading)
            }.frame(height: 132)
            Parts(names: Desk.kinds, at: desk.kind) { v in keeper.change { $0.kind = v } }
            if keeper.screens > 1 {
                let n = keeper.screens
                Parts(names: Desk.places(n), at: desk.screen == 0 ? n : desk.shown(n).lowerBound) { v in keeper.change { $0.screen = v == n ? 0 : v + 1 } }.help("On which screen").frame(height: 30).transition(.blurReplace)
            }
            HStack(spacing: 14) {
                HStack(spacing: 1) {
                    ForEach(0...Desk.tints.count, id: \.self) { i in
                        let own = i == Desk.tints.count
                        Button { if own { Colours.shared.open(desk.own) { v in keeper.change { $0.tint = i; $0.own = v } } }; keeper.change { $0.tint = i } } label: {
                            Circle().fill(own ? AnyShapeStyle(AngularGradient(colors: [.red, .yellow, .green, .cyan, .blue, .purple, .red], center: .center)) : AnyShapeStyle(Desk.tints[i]))
                                .overlay { if own { Circle().fill(desk.ownColour).padding(4) } }
                                .overlay(Circle().strokeBorder(.white.opacity(0.35), lineWidth: 0.8)).frame(width: 17, height: 17)
                                .padding(3).overlay { if desk.tint == i { Circle().strokeBorder(.white, lineWidth: 1.5).transition(.scale(scale: 0.7).combined(with: .opacity)) } }.contentShape(Circle())
                        }.buttonStyle(Press()).help(own ? "Any other color" : "Color of the clock")
                    }
                }.fixedSize()
                Slide(value: Double(desk.size - 50) / 150) { v in keeper.change { $0.size = 50 + Int((v * 30).rounded()) * 5 } }.help("Size of the clock")
                Text("\(desk.size)%").font(Letters.face(12)).monospacedDigit().foregroundStyle(Color.dim).frame(width: 38, alignment: .trailing)
            }.frame(height: 40)
        }
    }
    private func flag(_ t: String, _ on: Bool, strong: Bool = false, _ go: @escaping (Bool) -> Void) -> some View {
        HStack(spacing: 6) {
            Text(t).font(Letters.face(12.5, strong ? .semibold : .regular)).foregroundStyle(.white.opacity(strong ? 1 : 0.8)).lineLimit(1).minimumScaleFactor(0.85)
            Spacer(minLength: 0)
            Toggle("", isOn: Binding(get: { on }, set: go)).toggleStyle(Switch()).labelsHidden()
        }.frame(height: 28)
    }
    /// A small desktop. A click on one of the nine spots puts the clock there.
    private var preview: some View {
        let z = CGSize(width: 210, height: 132)
        return ZStack {
            picture(paper.name).frame(width: z.width, height: z.height)
            ForEach(Desk.spots.indices, id: \.self) { i in
                Button { keeper.change { $0.x = Desk.spots[i].x; $0.y = Desk.spots[i].y } } label: { Circle().fill(.white.opacity(desk.spot == i ? 0 : 0.4)).frame(width: 5, height: 5).frame(width: 42, height: 34).contentShape(Rectangle()) }
                    .buttonStyle(Press()).position(x: z.width * Desk.spots[i].x, y: z.height * Desk.spots[i].y).help("Put the clock here")
            }
            DeskClock(desk: { var d = desk; d.size = 100; return d }(), now: keeper.now, hours: style.hours, extra: keeper.extra)
                .scaleEffect(0.142 * CGFloat(desk.size) / 100).frame(width: 1, height: 1).position(x: z.width * desk.x, y: z.height * desk.y).opacity(desk.on ? 1 : 0.45).allowsHitTesting(false)
        }
        .frame(width: z.width, height: z.height).clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous)).overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(.white.opacity(0.14), lineWidth: 1))
    }

    // MARK: The picture

    /// Without a name it's what's on the desktop, or the first of ours.
    @ViewBuilder private func picture(_ n: String?) -> some View {
        if n == nil, let o = paper.own { Image(nsImage: o).resizable().scaledToFill() }
        else if let i = paper.picture(n ?? Scenery.all.first?.kept) { Image(decorative: i, scale: 1).resizable().scaledToFill().transition(.opacity) }
        else { Color.white.opacity(0.06) }
    }
    /// The nine kinds, or one of them. A card grows into its pictures and back.
    private var pictures: some View {
        ZStack {
            if let o = state.gallery, Scenery.sections.contains(o) { section(o).transition(.opacity) } else { kinds.transition(.opacity) }
        }.animation(.small, value: paper.on)
    }
    private var kinds: some View {
        VStack(spacing: 8) {
            HStack(spacing: 10) {
                Button { paper.pick { state.did($0 ? "Your picture is on the desktop" : "Couldn't use that picture", bad: !$0) } } label: {
                    HStack(spacing: 10) {
                        ZStack {
                            Color.white.opacity(0.14)
                            if let o = paper.own { Image(nsImage: o).resizable().scaledToFill().transition(.opacity) } else { Image(systemName: "plus").font(.system(size: 12, weight: .semibold)) }
                        }.frame(width: 42, height: 26).clipShape(RoundedRectangle(cornerRadius: 7, style: .continuous)).overlay { ring(paper.own != nil, 7) }
                        Text("Your own picture").font(Letters.face(12.5, .semibold))
                        Spacer(minLength: 0)
                    }.padding(.horizontal, 7).frame(maxWidth: .infinity).frame(height: 38).background(RoundedRectangle(cornerRadius: 12, style: .continuous).fill(Color.tile)).contentShape(Rectangle())
                }.buttonStyle(Press()).help("Use any picture on this Mac")
                old
            }.frame(height: 38)
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: 3), spacing: 8) {
                ForEach(Scenery.sections, id: \.self) { k in
                    let l = Scenery.of(k)
                    Button { withAnimation(.open) { state.gallery = k } } label: {
                        Color.clear.overlay { picture(l.first?.kept ?? "") }.overlay { LinearGradient(colors: [.clear, .black.opacity(0.55)], startPoint: .center, endPoint: .bottom) }
                            .overlay(alignment: .bottomLeading) { Text(k).font(Letters.face(13, .semibold)).foregroundStyle(.white).padding(.horizontal, 10).padding(.vertical, 6) }
                            .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous)).overlay { ring(l.contains { $0.kept == paper.name }, 14) }
                            .matchedGeometryEffect(id: k, in: grow).frame(height: 73).contentShape(Rectangle())
                    }.buttonStyle(Press())
                }
            }
        }
    }
    @ViewBuilder private var old: some View {
        if paper.on { Chip("Put my old one back") { let same = paper.putBack(); state.did(same ? "Your old wallpaper is back" : "macOS' own wallpaper is back") }.transition(.blurReplace) }
    }
    private func section(_ k: String) -> some View {
        VStack(spacing: 8) {
            HStack(spacing: 10) { Button { withAnimation(.open) { state.gallery = nil } } label: {
                HStack(spacing: 7) { Image(systemName: "chevron.left").font(.system(size: 11, weight: .bold)).foregroundStyle(Color.dim); Text(k).font(Letters.face(13.5, .semibold)); Spacer(minLength: 0) }.frame(height: 26).contentShape(Rectangle())
            }.buttonStyle(Press()).help("Back"); old }.frame(height: 26)
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: 3), spacing: 8) { ForEach(Array(Scenery.of(k).enumerated()), id: \.element.id) { i, w in
                // The card's picture flies here and is the first one. The others come out from behind it.
                if i == 0 { WallTile(s: w, state: state, paper: paper).matchedGeometryEffect(id: k, in: grow).frame(height: 76).zIndex(1) }
                else { WallTile(s: w, state: state, paper: paper).frame(height: 76).modifier(FanOut(column: i % 3, row: i / 3)) }
            } }
        }
    }
    private func ring(_ on: Bool, _ corner: CGFloat) -> some View { RoundedRectangle(cornerRadius: corner, style: .continuous).strokeBorder(.white.opacity(on ? 1 : 0.13), lineWidth: on ? 2 : 1).animation(.small, value: on) }
}

/// Starts behind the first picture and goes to its own place.
private struct FanOut: ViewModifier {
    var column: Int, row: Int
    @Environment(\.accessibilityReduceMotion) private var calm
    @State private var out = false
    func body(content: Content) -> some View {
        content.offset(x: out || calm ? 0 : CGFloat(column) * -146, y: out || calm ? 0 : CGFloat(row) * -84).opacity(out ? 1 : 0)
            .onAppear { withAnimation(.spring(duration: 0.55, bounce: 0.12).delay(0.03 * Double(column + row))) { out = true } }
    }
}

/// One picture. Its name shows while the pointer is on it, and a small ring fills while it loads.
struct WallTile: View {
    var s: Scenery
    var state: NotchState
    @ObservedObject var paper: Wallpaper
    @State private var over = false
    var body: some View {
        let on = paper.name == s.kept, busy = paper.busy == s.kept
        Button { paper.choose(s) { state.did($0 ?? "\(s.name) is on the desktop", bad: $0 != nil) } } label: {
            Color.white.opacity(0.06).overlay { if let i = paper.picture(s.kept) { Image(decorative: i, scale: 1).resizable().scaledToFill().transition(.opacity) } }
                .overlay { if over { LinearGradient(colors: [.clear, .black.opacity(0.55)], startPoint: .center, endPoint: .bottom).transition(.opacity) } }
                .overlay(alignment: .bottomLeading) { if over { Text(s.name).font(Letters.face(11, .semibold)).foregroundStyle(.white).lineLimit(1).padding(.horizontal, 8).padding(.vertical, 5).transition(.opacity) } }
                .overlay {
                    if busy {
                        ZStack { Circle().fill(.black.opacity(0.45)); Circle().stroke(.white.opacity(0.25), lineWidth: 2.5).padding(5); Circle().trim(from: 0, to: max(0.04, paper.part)).stroke(.white, style: StrokeStyle(lineWidth: 2.5, lineCap: .round)).rotationEffect(.degrees(-90)).padding(5) }
                            .frame(width: 30, height: 30).transition(.scale(scale: 0.7).combined(with: .opacity))
                    }
                }
                .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                .overlay { RoundedRectangle(cornerRadius: 12, style: .continuous).strokeBorder(.white.opacity(on ? 1 : 0.13), lineWidth: on ? 2 : 1).animation(.small, value: on) }.contentShape(Rectangle())
        }.buttonStyle(Press()).onHover { h in withAnimation(.small) { over = h } }.accessibilityLabel(s.name)
    }
}

