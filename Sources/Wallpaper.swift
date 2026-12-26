import AppKit
import SwiftUI
import UniformTypeIdentifiers

/// One of the pictures that come with the app. Windows has the same.
struct Scenery: Equatable {
    var name: String
    static let all = ["Summits", "Aurora", "Dunes", "Canyon", "Mirror", "Storm", "Willow", "Galaxy", "Peak", "Glacier", "Sky"].map { Scenery(name: $0) }
    var file: URL? { Bundle.main.url(forResource: name, withExtension: "webp", subdirectory: "walls") }
    /// A small one, read without opening the whole picture.
    func small(_ side: Int = 440) -> CGImage? {
        guard let f = file, let s = CGImageSourceCreateWithURL(f as CFURL, nil) else { return nil }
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
    /// Small ones for the page, read once when it opens.
    func draw() {
        guard small.isEmpty else { return }
        queue.async { [weak self] in
            var l: [String: CGImage] = [:]
            for s in Scenery.all { l[s.name] = s.small() }
            DispatchQueue.main.async { withAnimation(.small) { self?.small = l } }
        }
    }
    func drawNow() { for s in Scenery.all { small[s.name] = s.small() } }

    static func number(_ s: NSScreen) -> CGDirectDisplayID? { (s.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value }
    private static func id(_ s: NSScreen) -> String { "\(number(s) ?? 0)" }
    private static func ours(_ u: URL?) -> Bool { u?.standardizedFileURL.path.hasPrefix(folder.standardizedFileURL.path) == true }
    /// What was there before ours.
    private func note() {
        for s in NSScreen.screens { if let u = NSWorkspace.shared.desktopImageURL(for: s), !Self.ours(u) { kept.before[Self.id(s)] = u.path } }
    }

    func choose(_ s: Scenery, done: @escaping (Bool) -> Void) {
        guard busy == nil else { return }
        busy = s.name; note()
        put(s) { [weak self] ok in
            guard let self else { return }
            withAnimation(.small) { self.busy = nil; if ok { self.name = s.name; self.own = nil } }
            if ok { self.kept.name = s.name; self.kept.own = nil; self.tidy() }
            done(ok)
        }
    }
    /// It lies outside the app, so it stays when the app is moved or renewed.
    private func put(_ s: Scenery, only: [NSScreen]? = nil, done: @escaping (Bool) -> Void) {
        let l = only ?? NSScreen.screens
        queue.async {
            let u = Self.folder.appendingPathComponent(s.name + ".jpg"), f = FileManager.default
            if !f.fileExists(atPath: u.path), let from = s.file { Self.jpeg(from, u) }
            let there = f.fileExists(atPath: u.path)
            DispatchQueue.main.async { done(there && l.map { Self.set(u, $0) }.allSatisfy { $0 }) }
        }
    }
    /// The app keeps its pictures small. macOS gets a kind that every version of it can show.
    @discardableResult private static func jpeg(_ from: URL, _ to: URL) -> Bool {
        let part = folder.appendingPathComponent("part")
        guard let s = CGImageSourceCreateWithURL(from as CFURL, nil), CGImageSourceGetCount(s) > 0, let d = CGImageDestinationCreateWithURL(part as CFURL, UTType.jpeg.identifier as CFString, 1, nil) else { return false }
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
        guard let i = NSImage(contentsOf: u), same ? (try? FileManager.default.copyItem(at: u, to: to)) != nil : Self.jpeg(u, to), NSScreen.screens.map({ Self.set(to, $0) }).allSatisfy({ $0 }) else { try? FileManager.default.removeItem(at: to); return false }
        withAnimation(.small) { name = nil; own = Self.shrunk(i) }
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
            else if let n = kept.name, u.lastPathComponent != n + ".jpg", let v = Scenery.all.first(where: { $0.name == n }) { put(v, only: [s]) { _ in } }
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
    @Environment(\.style) private var style
    var back: () -> Void
    static func height(_ part: Int, _ screens: Int) -> CGFloat { part == 0 ? 252 + (screens > 1 ? 38 : 0) : 284 }
    private var desk: Desk { keeper.desk }

    var body: some View {
        VStack(spacing: 10) {
            HStack(spacing: 0) {
                Parts(names: ["Clock", "Wallpaper"], at: state.deskPart) { state.deskPart = $0 }
                Spacer(minLength: 0)
                if !style.desktop { Button(action: back) { Text("Done").font(Letters.face(12, .semibold)).foregroundStyle(Color.dim).padding(.horizontal, 6).frame(height: 26) }.buttonStyle(Press()) }
            }.frame(height: 26)
            Group { if state.deskPart == 0 { clock } else { pictures } }.frame(height: state.deskPart == 0 ? (keeper.screens > 1 ? 220 : 182) : 214).transition(.blurReplace)
        }.onAppear { paper.draw() }
    }

    // MARK: The clock

    private var clock: some View {
        HStack(spacing: 16) {
            VStack(spacing: 0) {
                preview
                Text("Click a dot to put it there").font(Letters.face(11.5)).foregroundStyle(Color.dim).frame(height: 30, alignment: .bottom)
            }
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 8) {
                    Toggle("", isOn: Binding(get: { desk.on }, set: { v in keeper.change { $0.on = v } })).toggleStyle(Switch()).labelsHidden()
                    Text("On the desktop").font(Letters.face(12.5, .semibold)).lineLimit(1)
                    Spacer(minLength: 0)
                    if desk.on { Chip(keeper.moving ? "Done" : "Move it", keeper.moving ? "checkmark" : "arrow.up.and.down.and.arrow.left.and.right", on: keeper.moving) { keeper.move(!keeper.moving) }.transition(.blurReplace) }
                }.frame(height: 30)
                if keeper.screens > 1 {
                    let n = keeper.screens
                    HStack(spacing: 8) {
                        Text("Screen").font(Letters.face(12)).foregroundStyle(Color.dim).lineLimit(1)
                        Spacer(minLength: 0)
                        Segments(list: Desk.places(n), value: Binding(get: { desk.screen == 0 ? n : desk.shown(n).lowerBound }, set: { v in keeper.change { $0.screen = v == n ? 0 : v + 1 } }))
                    }.frame(height: 30).transition(.blurReplace)
                }
                Parts(names: Desk.kinds, at: desk.kind) { v in keeper.change { $0.kind = v } }.padding(.leading, -11).frame(height: 30)
                HStack(spacing: 0) {
                    ForEach(0...Desk.tints.count, id: \.self) { i in
                        let own = i == Desk.tints.count
                        Button { if own { Colours.shared.open(desk.own) { v in keeper.change { $0.tint = i; $0.own = v } } }; keeper.change { $0.tint = i } } label: {
                            Circle().fill(own ? AnyShapeStyle(AngularGradient(colors: [.red, .yellow, .green, .cyan, .blue, .purple, .red], center: .center)) : AnyShapeStyle(Desk.tints[i]))
                                .overlay { if own { Circle().fill(desk.ownColour).padding(4) } }
                                .overlay(Circle().strokeBorder(.white.opacity(0.35), lineWidth: 0.8)).frame(width: 16, height: 16)
                                .padding(3).overlay { if desk.tint == i { Circle().strokeBorder(.white, lineWidth: 1.5).transition(.scale(scale: 0.7).combined(with: .opacity)) } }.contentShape(Circle())
                        }.buttonStyle(Press()).help(own ? "Any other color" : "Color of the clock")
                        if !own { Spacer(minLength: 0) }
                    }
                }.frame(height: 30)
                HStack(spacing: 10) {
                    Text("Size").font(Letters.face(12)).foregroundStyle(Color.dim)
                    Slide(value: Double(desk.size - 50) / 150) { v in keeper.change { $0.size = 50 + Int((v * 30).rounded()) * 5 } }
                    Text("\(desk.size)%").font(Letters.face(12)).monospacedDigit().foregroundStyle(Color.dim).frame(width: 38, alignment: .trailing)
                }.frame(height: 30)
                HStack(spacing: 8) {
                    Text("Weather and music").font(Letters.face(12)).foregroundStyle(Color.dim).lineLimit(1)
                    Spacer(minLength: 0)
                    Toggle("", isOn: Binding(get: { desk.extra }, set: { v in keeper.change { $0.extra = v } })).toggleStyle(Switch()).labelsHidden()
                }.frame(height: 30)
            }.frame(maxWidth: .infinity)
        }
    }
    /// A small desktop. A click on one of the nine spots puts the clock there.
    private var preview: some View {
        let z = CGSize(width: 236, height: 152)
        return ZStack {
            picture(paper.name ?? "Summits").frame(width: z.width, height: z.height)
            ForEach(Desk.spots.indices, id: \.self) { i in
                Button { keeper.change { $0.x = Desk.spots[i].x; $0.y = Desk.spots[i].y } } label: { Circle().fill(.white.opacity(desk.spot == i ? 0 : 0.4)).frame(width: 5, height: 5).frame(width: 46, height: 38).contentShape(Rectangle()) }
                    .buttonStyle(Press()).position(x: z.width * Desk.spots[i].x, y: z.height * Desk.spots[i].y).help("Put the clock here")
            }
            DeskClock(desk: { var d = desk; d.size = 100; return d }(), now: keeper.now, hours: style.hours, extra: keeper.extra)
                .scaleEffect(0.16 * CGFloat(desk.size) / 100).frame(width: 1, height: 1).position(x: z.width * desk.x, y: z.height * desk.y).opacity(desk.on ? 1 : 0.45).allowsHitTesting(false)
        }
        .frame(width: z.width, height: z.height).clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous)).overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(.white.opacity(0.14), lineWidth: 1))
    }

    // MARK: The picture

    @ViewBuilder private func picture(_ n: String) -> some View {
        if let o = paper.own, paper.name == nil, n == "Summits", state.deskPart == 0 { Image(nsImage: o).resizable().scaledToFill() }
        else if let i = paper.small[n] { Image(decorative: i, scale: 1).resizable().scaledToFill().transition(.opacity) }
        else { Color.white.opacity(0.06) }
    }
    /// The person's own comes first, then ours.
    private var pictures: some View {
        VStack(spacing: 8) {
            LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: 4), spacing: 8) {
                mine
                ForEach(Scenery.all, id: \.name) { tile($0) }
            }
            HStack(spacing: 8) {
                Text("Click the plus for any picture on this Mac.").font(Letters.face(11.5)).foregroundStyle(Color.dim).lineLimit(1)
                Spacer(minLength: 0)
                if paper.on {
                    Chip("Put my old one back") { let same = paper.putBack(); state.did(same ? "Your old wallpaper is back" : "macOS' own wallpaper is back") }.transition(.blurReplace)
                }
            }.frame(height: 26)
        }.animation(.small, value: paper.on)
    }
    private var mine: some View {
        Button { paper.pick { state.did($0 ? "Your picture is on the desktop" : "Couldn't use that picture", bad: !$0) } } label: {
            Color.white.opacity(0.14).overlay { if let o = paper.own { Image(nsImage: o).resizable().scaledToFill().transition(.opacity) } }
                .overlay { LinearGradient(colors: [.clear, .black.opacity(paper.own == nil ? 0 : 0.5)], startPoint: .center, endPoint: .bottom) }
                .overlay { Image(systemName: "plus").font(.system(size: 15, weight: .semibold)).foregroundStyle(paper.own == nil ? .white : .black).frame(width: 28, height: 28).background(Circle().fill(paper.own == nil ? .white.opacity(0.16) : .white.opacity(0.9))).offset(y: -5) }
                .overlay(alignment: .bottomLeading) { label("Your own") }
                .frame(height: 54).clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous)).overlay { ring(paper.own != nil) }.contentShape(Rectangle())
        }.buttonStyle(Press()).help("Use any picture on this Mac")
    }
    private func label(_ t: String) -> some View { Text(t).font(Letters.face(10.5, .semibold)).foregroundStyle(.white.opacity(0.95)).padding(.horizontal, 8).padding(.vertical, 5) }
    private func ring(_ on: Bool) -> some View { RoundedRectangle(cornerRadius: 12, style: .continuous).strokeBorder(.white.opacity(on ? 1 : 0.12), lineWidth: on ? 2 : 1).animation(.small, value: on) }
    private func tile(_ s: Scenery) -> some View {
        Button { paper.choose(s) { state.did($0 ? "\(s.name) is on the desktop" : "macOS didn't take it", bad: !$0) } } label: {
            Color.clear.overlay { picture(s.name) }.overlay { LinearGradient(colors: [.clear, .black.opacity(0.5)], startPoint: .center, endPoint: .bottom) }.overlay(alignment: .bottomLeading) { label(s.name) }
                .overlay { if paper.busy == s.name { ProgressView().controlSize(.small) } }
                .frame(maxWidth: .infinity).frame(height: 54).clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous)).overlay { ring(paper.name == s.name) }.contentShape(Rectangle())
        }.buttonStyle(Press())
    }
}
