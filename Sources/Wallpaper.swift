import AppKit
import SwiftUI
import UniformTypeIdentifiers

/// One of our own pictures: a sky, a few soft lights, stars and hills. Windows draws the same from the same file.
struct Scenery {
    typealias RGB = (CGFloat, CGFloat, CGFloat)
    struct Glow { var x, y, r: CGFloat, colour: RGB, a: CGFloat }
    /// How far down it begins, how high its waves are, how many there are, where they start, and its color at the top and at the bottom.
    struct Hill { var base, high, waves, from: CGFloat, top, end: RGB }
    var name: String, sky: [(CGFloat, RGB)], glows: [Glow], stars: Int, hills: [Hill]

    static let all: [Scenery] = Bundle.main.url(forResource: "wallpapers", withExtension: "json").flatMap { try? Data(contentsOf: $0) }.map(read) ?? []
    static func read(_ d: Data) -> [Scenery] {
        func rgb(_ v: Any?) -> RGB? { (v as? String).flatMap { UInt32($0, radix: 16) }.map { (CGFloat($0 >> 16 & 255) / 255, CGFloat($0 >> 8 & 255) / 255, CGFloat($0 & 255) / 255) } }
        func num(_ v: Any) -> CGFloat? { (v as? NSNumber).map { CGFloat(truncating: $0) } }
        return ((try? JSONSerialization.jsonObject(with: d)) as? [[String: Any]] ?? []).compactMap { o in
            guard let name = o["name"] as? String, let sky = o["sky"] as? [[Any]] else { return nil }
            func rows(_ k: String) -> [[Any]] { o[k] as? [[Any]] ?? [] }
            let s = Scenery(name: name,
                sky: sky.compactMap { l in guard l.count == 2, let p = num(l[0]), let c = rgb(l[1]) else { return nil }; return (p, c) },
                glows: rows("glows").compactMap { l in let n = l.compactMap(num); guard l.count == 5, n.count == 4, let c = rgb(l[3]) else { return nil }; return Glow(x: n[0], y: n[1], r: n[2], colour: c, a: n[3]) },
                stars: o["stars"] as? Int ?? 0,
                hills: rows("hills").compactMap { l in let n = l.compactMap(num); guard l.count == 6, n.count == 4, let a = rgb(l[4]), let b = rgb(l[5]) else { return nil }; return Hill(base: n[0], high: n[1], waves: n[2], from: n[3], top: a, end: b) })
            return s.sky.count > 1 ? s : nil
        }
    }

    /// Draws it. Large ones get a little grain, or the soft lights would show steps.
    func draw(_ w: Int, _ h: Int, grain: Bool = true) -> CGImage? {
        let space = CGColorSpace(name: CGColorSpace.sRGB)!
        guard let g = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4, space: space, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        let W = CGFloat(w), H = CGFloat(h)
        func colour(_ c: RGB, _ a: CGFloat = 1) -> CGColor { CGColor(colorSpace: space, components: [c.0, c.1, c.2, a])! }
        func fade(_ l: [(CGFloat, CGColor)]) -> CGGradient { CGGradient(colorsSpace: space, colors: l.map(\.1) as CFArray, locations: l.map(\.0))! }
        // From the top down, like on Windows.
        g.translateBy(x: 0, y: H); g.scaleBy(x: 1, y: -1)
        let ends: CGGradientDrawingOptions = [.drawsBeforeStartLocation, .drawsAfterEndLocation]
        g.drawLinearGradient(fade(sky.map { ($0.0, colour($0.1)) }), start: .zero, end: CGPoint(x: 0, y: H), options: ends)
        var seed = 7
        func next() -> CGFloat { seed = seed * 16807 % 2147483647; return CGFloat(seed) / 2147483647 }
        for _ in 0..<stars {
            let x = next() * W, y = next() * H * 0.55, a = 0.2 + 0.6 * next(), r = (0.5 + 0.9 * next()) * H / 1200
            g.setFillColor(colour((1, 1, 1), a)); g.fillEllipse(in: CGRect(x: x - r, y: y - r, width: 2 * r, height: 2 * r))
        }
        for l in glows {
            let c = CGPoint(x: l.x * W, y: l.y * H)
            g.drawRadialGradient(fade((0...8).map { let t = CGFloat($0) / 8; return (t, colour(l.colour, l.a * (1 - t) * (1 - t) * (1 + 2 * t))) }), startCenter: c, startRadius: 0, endCenter: c, endRadius: l.r * H, options: [])
        }
        for l in hills {
            let p = CGMutablePath(); p.move(to: CGPoint(x: 0, y: H))
            for i in 0...240 { let x = CGFloat(i) / 240 * W, v = x / H; p.addLine(to: CGPoint(x: x, y: H * (l.base - l.high * (0.65 * sin(l.waves * v + l.from) + 0.35 * sin(2.3 * l.waves * v + 1.7 * l.from))))) }
            p.addLine(to: CGPoint(x: W, y: H)); p.closeSubpath()
            g.saveGState(); g.addPath(p); g.clip()
            g.drawLinearGradient(fade([(0, colour(l.top)), (1, colour(l.end))]), start: CGPoint(x: 0, y: H * (l.base - l.high)), end: CGPoint(x: 0, y: H), options: ends)
            g.restoreGState()
        }
        if grain, let d = g.data {
            let b = d.bindMemory(to: UInt8.self, capacity: w * h * 4); var s: UInt32 = 2463534242
            for i in 0..<w * h {
                s ^= s << 13; s ^= s >> 17; s ^= s << 5
                let n = Int(s & 7) - 3
                for k in 0..<3 { b[i * 4 + k] = UInt8(max(0, min(255, Int(b[i * 4 + k]) + n / 2))) }
            }
        }
        return g.makeImage()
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
    /// Small ones for the page, drawn once when it opens.
    func draw() {
        guard small.isEmpty else { return }
        queue.async { [weak self] in
            var l: [String: CGImage] = [:]
            for s in Scenery.all { l[s.name] = s.draw(320, 200, grain: false) }
            DispatchQueue.main.async { withAnimation(.small) { self?.small = l } }
        }
    }
    func drawNow() { for s in Scenery.all { small[s.name] = s.draw(320, 200, grain: false) } }

    private static func id(_ s: NSScreen) -> String { "\((s.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.intValue ?? 0)" }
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
    /// One for each size of screen.
    private func put(_ s: Scenery, only: [NSScreen]? = nil, done: @escaping (Bool) -> Void) {
        let l = (only ?? NSScreen.screens).map { s in (s, Int(s.frame.width * s.backingScaleFactor), Int(s.frame.height * s.backingScaleFactor)) }
        queue.async {
            var files: [(NSScreen, URL)] = []
            for (screen, w, h) in l {
                let u = Self.folder.appendingPathComponent("\(s.name)-\(w)x\(h).png")
                if !FileManager.default.fileExists(atPath: u.path) {
                    guard let i = s.draw(w, h), let d = CGImageDestinationCreateWithURL(u as CFURL, UTType.png.identifier as CFString, 1, nil) else { continue }
                    CGImageDestinationAddImage(d, i, nil)
                    guard CGImageDestinationFinalize(d) else { continue }
                }
                files.append((screen, u))
            }
            DispatchQueue.main.async { done(!files.isEmpty && files.allSatisfy { Self.set($0.1, $0.0) }) }
        }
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
        let n = "Own-\(UUID().uuidString.prefix(8)).\(u.pathExtension.lowercased())", to = Self.folder.appendingPathComponent(n)
        note()
        guard let i = NSImage(contentsOf: u), (try? FileManager.default.copyItem(at: u, to: to)) != nil, NSScreen.screens.map({ Self.set(to, $0) }).allSatisfy({ $0 }) else { try? FileManager.default.removeItem(at: to); return false }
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
            else if let n = kept.name, !u.lastPathComponent.hasPrefix(n + "-"), let v = Scenery.all.first(where: { $0.name == n }) { put(v, only: [s]) { _ in } }
        }
    }
    /// Older pictures of the person's own aren't needed any more. Other desktops may still show them until they come to the front, macOS keeps a copy.
    private func tidy() {
        for u in (try? FileManager.default.contentsOfDirectory(at: Self.folder, includingPropertiesForKeys: nil)) ?? [] where u.lastPathComponent.hasPrefix("Own-") && u.lastPathComponent != kept.own { try? FileManager.default.removeItem(at: u) }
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
    static let height: CGFloat = 214
    private var desk: Desk { keeper.desk }

    var body: some View {
        VStack(spacing: 10) {
            HStack(spacing: 0) {
                Parts(names: ["Clock", "Wallpaper"], at: state.deskPart) { state.deskPart = $0 }
                Spacer(minLength: 0)
                Button(action: back) { Text("Done").font(Letters.face(12, .semibold)).foregroundStyle(Color.dim).padding(.horizontal, 6).frame(height: 26) }.buttonStyle(Press())
            }.frame(height: 26)
            Group { if state.deskPart == 0 { clock } else { pictures } }.frame(height: 144).transition(.blurReplace)
        }.onAppear { paper.draw() }
    }

    // MARK: The clock

    private var clock: some View {
        HStack(spacing: 16) {
            preview
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 8) {
                    Toggle("", isOn: Binding(get: { desk.on }, set: { v in keeper.change { $0.on = v } })).toggleStyle(Switch()).labelsHidden()
                    Text("On the desktop").font(Letters.face(12.5, .semibold)).lineLimit(1)
                    Spacer(minLength: 0)
                    if desk.on { Chip(keeper.moving ? "Done" : "Move it", keeper.moving ? "checkmark" : "arrow.up.and.down.and.arrow.left.and.right", on: keeper.moving) { keeper.move(!keeper.moving) }.transition(.blurReplace) }
                }.frame(height: 30)
                Parts(names: Desk.kinds, at: desk.kind) { v in keeper.change { $0.kind = v } }.padding(.leading, -11).frame(height: 30)
                HStack(spacing: 9) {
                    ForEach(Desk.tints.indices, id: \.self) { i in
                        Button { keeper.change { $0.tint = i } } label: {
                            Circle().fill(i == 0 ? Color.white : i == 1 ? .black : style.tint).overlay(Circle().strokeBorder(.white.opacity(0.35), lineWidth: 1)).frame(width: 18, height: 18)
                                .padding(3).overlay { if desk.tint == i { Circle().strokeBorder(.white, lineWidth: 1.5).transition(.scale(scale: 0.7).combined(with: .opacity)) } }
                        }.buttonStyle(Press()).help(Desk.tints[i])
                    }
                    Spacer(minLength: 0)
                    Chip("Weather and music", on: desk.extra) { keeper.change { $0.extra.toggle() } }
                }.frame(height: 30)
                HStack(spacing: 10) {
                    Text("Size").font(Letters.face(12)).foregroundStyle(Color.dim)
                    Slide(value: Double(desk.size - 50) / 150) { v in keeper.change { $0.size = 50 + Int((v * 30).rounded()) * 5 } }
                    Text("\(desk.size)%").font(Letters.face(12)).monospacedDigit().foregroundStyle(Color.dim).frame(width: 38, alignment: .trailing)
                }.frame(height: 30)
            }.frame(maxWidth: .infinity)
        }
    }
    /// A small desktop. A click on one of the nine spots puts the clock there.
    private var preview: some View {
        let z = CGSize(width: 214, height: 144)
        return ZStack {
            picture(paper.name ?? "Dunes").frame(width: z.width, height: z.height)
            ForEach(Desk.spots.indices, id: \.self) { i in
                Button { keeper.change { $0.x = Desk.spots[i].x; $0.y = Desk.spots[i].y } } label: { Circle().fill(.white.opacity(desk.spot == i ? 0 : 0.4)).frame(width: 5, height: 5).frame(width: 46, height: 38).contentShape(Rectangle()) }
                    .buttonStyle(Press()).position(x: z.width * Desk.spots[i].x, y: z.height * Desk.spots[i].y).help("Put the clock here")
            }
            DeskClock(desk: { var d = desk; d.size = 100; return d }(), now: keeper.now, hours: style.hours, own: style.tint, extra: keeper.extra)
                .scaleEffect(0.145 * CGFloat(desk.size) / 100).frame(width: 1, height: 1).position(x: z.width * desk.x, y: z.height * desk.y).opacity(desk.on ? 1 : 0.45).allowsHitTesting(false)
        }
        .frame(width: z.width, height: z.height).clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous)).overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(.white.opacity(0.14), lineWidth: 1))
    }

    // MARK: The picture

    @ViewBuilder private func picture(_ n: String) -> some View {
        if let o = paper.own, paper.name == nil, n == "Dunes" , state.deskPart == 0 { Image(nsImage: o).resizable().scaledToFill() }
        else if let i = paper.small[n] { Image(decorative: i, scale: 1).resizable().scaledToFill().transition(.opacity) }
        else { Color.white.opacity(0.06) }
    }
    private var pictures: some View {
        HStack(spacing: 12) {
            VStack(spacing: 8) { ForEach(0..<2, id: \.self) { r in HStack(spacing: 8) { ForEach(Scenery.all.indices.filter { $0 / 3 == r }, id: \.self) { tile(Scenery.all[$0]) } } } }
            VStack(spacing: 8) {
                Button { paper.pick { state.did($0 ? "Your picture is on the desktop" : "Couldn't use that picture", bad: !$0) } } label: {
                    ZStack {
                        if let o = paper.own { Image(nsImage: o).resizable().scaledToFill().frame(width: 104, height: 100).overlay(.black.opacity(0.25)) }
                        VStack(spacing: 6) { Image(systemName: "photo").font(.system(size: 17, weight: .medium)); Text("Your picture").font(Letters.face(11.5, .semibold)) }
                    }.frame(width: 104, height: 100).background(Color.tile).clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous)).overlay { ring(paper.own != nil) }
                }.buttonStyle(Press())
                Button { let same = paper.putBack(); state.did(same ? "Your old wallpaper is back" : "macOS' own wallpaper is back") } label: { Text("Put back").font(Letters.face(11.5, .semibold)).frame(width: 104, height: 36).background(Capsule().fill(Color.tile)) }
                    .buttonStyle(Press()).disabled(!paper.on).opacity(paper.on ? 1 : 0.4).help("Bring back the wallpaper from before")
            }
        }.animation(.small, value: paper.on)
    }
    private func ring(_ on: Bool) -> some View { RoundedRectangle(cornerRadius: 12, style: .continuous).strokeBorder(.white.opacity(on ? 1 : 0.12), lineWidth: on ? 2 : 1).animation(.small, value: on) }
    private func tile(_ s: Scenery) -> some View {
        Button { paper.choose(s) { state.did($0 ? "\(s.name) is on the desktop" : "macOS didn't take it", bad: !$0) } } label: {
            Color.clear.overlay { picture(s.name) }.overlay(alignment: .bottomLeading) { Text(s.name).font(Letters.face(10.5, .semibold)).foregroundStyle(["Paper", "Morning"].contains(s.name) ? .black.opacity(0.7) : .white.opacity(0.9)).padding(7) }
                .overlay { if paper.busy == s.name { ProgressView().controlSize(.small) } }
                .frame(maxWidth: .infinity).frame(height: 68).clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous)).overlay { ring(paper.name == s.name) }.contentShape(Rectangle())
        }.buttonStyle(Press())
    }
}
