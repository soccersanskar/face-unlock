import AppKit
import ImageIO

/// What was chosen on the page Cursor. Without a style and a picture, nothing of the pointer is touched.
struct PointerChoice: Equatable {
    var style = 0, rgb = 0x4696FF, size = 1
    /// The file of a picture of one's own, and the point of it that clicks, in parts of its width and height.
    var picture: String?
    var tip = CGPoint.zero
    var clicks = 0
    /// Whether any pointer is replaced.
    var changes: Bool { style != PointerArt.system || picture != nil }
    static let factors: [CGFloat] = [0.85, 1, 1.4, 2]
    static let sizes = ["Small", "Normal", "Large", "Huge"]
    /// The app's usual colors.
    static let presets = [0xFFFFFF, 0xFF453A, 0xFF9528, 0xFFD63C, 0x3CD66E, 0x4696FF, 0xAA78FF, 0xFF6EAF]
    var factor: CGFloat { Self.factors[max(0, min(3, size))] }

    static func read(_ d: UserDefaults = .standard) -> PointerChoice {
        var p = PointerChoice()
        p.style = max(0, min(PointerArt.styles.count - 1, d.integer(forKey: "Cursor")))
        p.rgb = d.object(forKey: "CursorColor") as? Int ?? p.rgb
        p.size = max(0, min(3, d.object(forKey: "CursorSize") as? Int ?? 1))
        p.picture = d.string(forKey: "CursorPicture").flatMap { $0.isEmpty ? nil : $0 }
        let t = (d.string(forKey: "CursorTip") ?? "").split(separator: ",").compactMap { Double($0) }
        if t.count == 2 { p.tip = CGPoint(x: max(0, min(1, t[0])), y: max(0, min(1, t[1]))) }
        p.clicks = max(0, min(2, d.integer(forKey: "CursorClicks")))
        return p
    }
    func write(_ d: UserDefaults = .standard) {
        d.set(style, forKey: "Cursor"); d.set(rgb, forKey: "CursorColor"); d.set(size, forKey: "CursorSize")
        if let picture { d.set(picture, forKey: "CursorPicture") } else { d.removeObject(forKey: "CursorPicture") }
        d.set("\(tip.x),\(tip.y)", forKey: "CursorTip"); d.set(clicks, forKey: "CursorClicks")
    }

    /// Where pictures of one's own are kept.
    static var folder: URL { Store.folder.appendingPathComponent("cursor") }
    var pictureImage: CGImage? {
        guard let picture else { return nil }
        return Self.open(Self.folder.appendingPathComponent((picture as NSString).lastPathComponent))
    }
    static func open(_ u: URL) -> CGImage? {
        guard let s = CGImageSourceCreateWithURL(u as CFURL, nil), CGImageSourceGetType(s) as String? == "public.png" else { return nil }
        // Never larger than a pointer could need, so a huge file costs nothing later.
        return CGImageSourceCreateThumbnailAtIndex(s, 0, [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceThumbnailMaxPixelSize: 256, kCGImageSourceCreateThumbnailWithTransform: true] as CFDictionary)
    }
    /// Copies a chosen PNG into the app's folder. Nil if it isn't one.
    static func keep(_ u: URL) -> String? {
        guard let i = open(u), let data = NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:]) else { return nil }
        let name = "pointer-\(UUID().uuidString).png"
        do {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            try data.write(to: folder.appendingPathComponent(name), options: .atomic)
        } catch { return nil }
        return name
    }
}

/// One pointer, ready for the window server.
struct PointerImages {
    var size: CGSize, hot: CGPoint, frames: Int, time: CGFloat, images: [CGImage]
}

/// macOS' own switches for the pointers, which have no public names. They're looked up when needed, so a macOS
/// without them only loses this page. What's registered lasts until the person signs out, never longer.
/// Which names to use follows what the open-source Mousecape and its forks found out; the code here is our own.
struct PointerServer {
    typealias Connection = @convention(c) () -> Int32
    typealias Register = @convention(c) (Int32, UnsafeMutablePointer<CChar>, Bool, Bool, CGSize, CGPoint, Int, CGFloat, CFArray, UnsafeMutablePointer<Int32>) -> Int32
    typealias Copy = @convention(c) (Int32, UnsafeMutablePointer<CChar>, UnsafeMutablePointer<CGSize>, UnsafeMutablePointer<CGPoint>, UnsafeMutablePointer<Int>, UnsafeMutablePointer<CGFloat>, UnsafeMutablePointer<UnsafeRawPointer?>) -> Int32
    typealias DataSize = @convention(c) (Int32, UnsafeMutablePointer<CChar>, UnsafeMutablePointer<Int>) -> Int32
    typealias Remove = @convention(c) (Int32, UnsafeMutablePointer<CChar>, Bool) -> Int32
    typealias Reset = @convention(c) (Int32) -> Int32
    typealias Set = @convention(c) (Int32, Int32) -> Int32

    typealias GetScale = @convention(c) (Int32, UnsafeMutablePointer<Float>) -> Int32
    typealias SetScale = @convention(c) (Int32, Float) -> Int32

    var connection: Connection, register: Register, copyImages: Copy, dataSize: DataSize, remove: Remove, unregisterCore: Reset, setCore: Set
    var getScale: GetScale?, setScale: SetScale?

    static let shared: PointerServer? = load()
    static func load() -> PointerServer? {
        let h = dlopen("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices", RTLD_LAZY)
        func find<T>(_ name: String, _: T.Type) -> T? {
            guard let s = dlsym(h, name) ?? dlsym(UnsafeMutableRawPointer(bitPattern: -2), name) else { return nil }
            return unsafeBitCast(s, to: T.self)
        }
        guard let a = find("CGSMainConnectionID", Connection.self), let b = find("CGSRegisterCursorWithImages", Register.self),
              let c = find("CGSCopyRegisteredCursorImages", Copy.self), let d = find("CGSGetRegisteredCursorDataSize", DataSize.self),
              let e = find("CGSRemoveRegisteredCursor", Remove.self), let f = find("CoreCursorUnregisterAll", Reset.self),
              let g = find("CoreCursorSet", Set.self) else { return nil }
        return PointerServer(connection: a, register: b, copyImages: c, dataSize: d, remove: e, unregisterCore: f, setCore: g,
                             getScale: find("CGSGetCursorScale", GetScale.self), setScale: find("CGSSetCursorScale", SetScale.self))
    }

    private func named<T>(_ name: String, _ work: (UnsafeMutablePointer<CChar>) -> T) -> T {
        let c = strdup(name)!
        defer { free(c) }
        return work(c)
    }
    func registered(_ name: String) -> Bool {
        var n = 0
        return named(name) { dataSize(connection(), $0, &n) } == 0 && n > 0
    }
    @discardableResult func put(_ name: String, _ p: PointerImages) -> Bool {
        var seed: Int32 = 0
        return named(name) { register(connection(), $0, true, true, p.size, p.hot, p.frames, p.time, p.images as CFArray, &seed) } == 0
    }
    func read(_ name: String) -> PointerImages? {
        var size = CGSize.zero, hot = CGPoint.zero, frames = 0, time: CGFloat = 0
        var list: UnsafeRawPointer?
        guard registered(name), named(name, { copyImages(connection(), $0, &size, &hot, &frames, &time, &list) }) == 0, let list else { return nil }
        let images = Unmanaged<CFArray>.fromOpaque(list).takeRetainedValue() as [AnyObject]
        let l = images.compactMap { CFGetTypeID($0) == CGImage.typeID ? ($0 as! CGImage) : nil }
        return l.isEmpty ? nil : PointerImages(size: size, hot: hot, frames: max(1, frames), time: time, images: l)
    }
    func forget(_ name: String) { _ = named(name) { remove(connection(), $0, true) } }
    /// What's on the screen right now is only drawn anew when the pointer changes. A change of its size that's
    /// too small to see, and back right away, does that. The size chosen in Accessibility stays as it is.
    func redraw() {
        guard let getScale, let setScale else { return }
        let c = connection()
        var s: Float = 0
        guard getScale(c, &s) == 0, s >= 1 else { return }
        _ = setScale(c, s + 0.01); _ = setScale(c, s)
    }
}

/// Which pointer goes under which name.
enum PointerNames {
    /// Those that macOS keeps under names of its own. Their art is saved before it's replaced, to put it back.
    /// Since macOS 26 the arrow and the text beam are drawn from the names with an S, and the old ones do nothing.
    static let own: [(PointerArt.Kind, [String])] = [
        (.arrow, ["com.apple.coregraphics.Arrow", "com.apple.coregraphics.ArrowS"]),
        (.text, ["com.apple.coregraphics.IBeam", "com.apple.coregraphics.IBeamS", "com.apple.coregraphics.IBeamXOR"]),
        (.move, ["com.apple.coregraphics.Move"]),
        (.wait, ["com.apple.coregraphics.Wait"]),
    ]
    /// Those with numbers, which macOS makes anew when asked.
    static let core: [(PointerArt.Kind, [Int])] = [
        (.hand, [13]), (.textSide, [26]), (.busy, [4]),
        (.resizeWE, [17, 18, 19, 27, 28, 38]), (.resizeNS, [21, 22, 23, 31, 32, 36]), (.resizeNESW, [29, 30, 37]), (.resizeNWSE, [33, 34, 35]),
        (.move, [39]), (.notAllowed, [3]), (.crosshair, [7, 8, 20]), (.help, [40]),
    ]
    static func core(_ n: Int) -> String { "com.apple.cursor.\(n)" }
    static func backup(_ name: String) -> String { "app.faceunlock.mac.was." + name }
}

/// Puts our pointers in place and takes them away again.
struct PointerSwap {
    var server: PointerServer

    /// The pictures for one kind: at one and two pixels for each point.
    static func images(_ k: PointerArt.Kind, _ p: PointerChoice, picture: CGImage?) -> PointerImages? {
        if k == .arrow, let picture {
            let long = 28 * p.factor, f = long / CGFloat(max(picture.width, picture.height))
            let w = max(4, (CGFloat(picture.width) * f).rounded()), h = max(4, (CGFloat(picture.height) * f).rounded())
            let l = [1, 2, 4].compactMap { PointerArt.scaled(picture, Int(w) * $0, Int(h) * $0) }
            guard l.count == 3 else { return nil }
            return PointerImages(size: CGSize(width: w, height: h), hot: CGPoint(x: min(w - 1, (p.tip.x * w).rounded(.down)), y: min(h - 1, (p.tip.y * h).rounded(.down))), frames: 1, time: 0, images: l)
        }
        guard p.style != PointerArt.system else { return nil }
        let side = (PointerArt.side * p.factor).rounded(), tip = PointerArt.tip(k, p.style), s = side / PointerArt.side
        let l = [1, 2].compactMap { PointerArt.strip(k, style: p.style, rgb: p.rgb, pixels: Int(side) * $0) }
        guard l.count == 2 else { return nil }
        return PointerImages(size: CGSize(width: side, height: side), hot: CGPoint(x: (tip.x * s).rounded(), y: (tip.y * s).rounded()), frames: k.frames, time: k.frames > 1 ? PointerArt.frameTime : 0, images: l)
    }

    /// A long animation of the system's, thinned to what the window server takes back.
    static func thinned(_ p: PointerImages) -> PointerImages {
        guard p.frames > 24 else { return p }
        // Spread evenly, each shown a little longer, so a turn takes as long as before.
        let kept = 24
        let l = p.images.compactMap { strip -> CGImage? in
            let w = strip.width, h = strip.height / p.frames
            guard let space = CGColorSpace(name: CGColorSpace.sRGB), let c = CGContext(data: nil, width: w, height: h * kept, bitsPerComponent: 8, bytesPerRow: 0, space: space, bitmapInfo: CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue) else { return nil }
            for i in 0..<kept { if let f = strip.cropping(to: CGRect(x: 0, y: i * p.frames / kept * h, width: w, height: h)) { c.draw(f, in: CGRect(x: 0, y: (kept - 1 - i) * h, width: w, height: h)) } }
            return c.makeImage()
        }
        return PointerImages(size: p.size, hot: p.hot, frames: kept, time: p.time * CGFloat(p.frames) / CGFloat(kept), images: l)
    }

    /// Saves the system's art under a name of our own, once. Without that copy a name is left alone,
    /// because it could never be put back.
    private func save(_ name: String) -> Bool {
        let b = PointerNames.backup(name)
        if server.registered(b) { return true }
        guard let was = server.read(name) else { return false }
        return server.put(b, Self.thinned(was)) && server.registered(b)
    }

    /// The names it changed. Nil if even the arrow couldn't be replaced.
    func apply(_ p: PointerChoice) -> [String]? {
        let picture = p.pictureImage
        var done: [String] = [], arrow = false
        func art(_ k: PointerArt.Kind) -> PointerImages? { Self.images(k, p, picture: picture) }
        for (k, names) in PointerNames.own {
            autoreleasepool {
                guard let a = art(k) else { return }
                for n in names where save(n) { if server.put(n, a) { done.append(n); if k == .arrow { arrow = true } } }
            }
        }
        for (k, numbers) in PointerNames.core {
            autoreleasepool {
                guard let a = art(k) else { return }
                for n in numbers where server.put(PointerNames.core(n), a) { done.append(PointerNames.core(n)) }
            }
        }
        server.redraw()
        let wanted = p.style != PointerArt.system || picture != nil
        return wanted && !arrow ? nil : done
    }

    /// Puts the system's pointers back. Works from any process of this sign-in, because the copies are kept by the window server.
    func restore() {
        for (_, names) in PointerNames.own {
            for n in names {
                let b = PointerNames.backup(n)
                if let was = server.read(b), server.put(n, was) { server.forget(b) }
            }
        }
        let c = server.connection()
        if server.unregisterCore(c) == 0 {
            for i in 0..<45 { _ = server.setCore(c, Int32(i)) }
            // Otherwise this process would show the last one until the mouse moves.
            _ = server.setCore(c, 0)
        }
        server.redraw()
    }
}

/// Keeps the chosen pointers on for as long as the app runs, and puts the system's back: on "System", on quit,
/// and, by a small watcher of its own, when the app is gone without a word.
final class PointerKeeper: ObservableObject {
    static let shared = PointerKeeper()
    static let flag = "--cursor-watch"
    /// Whether this macOS lets the pointers be changed at all.
    @Published private(set) var works = true
    private var watcher: Process?, wanted = false, starts = 0, ears: [(NotificationCenter, NSObjectProtocol)] = [], turn = 0

    var available: Bool { works && PointerServer.shared != nil }

    /// The names that are changed now, and the copy of the app that did it.
    private static var names: [String] { get { UserDefaults.standard.stringArray(forKey: "cursorNames") ?? [] } set { UserDefaults.standard.set(newValue, forKey: "cursorNames") } }
    private static var owner: Int32 { get { Int32(UserDefaults.standard.integer(forKey: "cursorOwner")) } set { UserDefaults.standard.set(Int(newValue), forKey: "cursorOwner") } }

    /// Two copies, or a copy and a watcher, never do this at the same time.
    private static func alone(_ work: () -> Void) {
        let f = Darwin.open(NSTemporaryDirectory() + "facenotch-cursor.lock", O_CREAT | O_RDWR | O_CLOEXEC, 0o600)
        if f >= 0 { _ = flock(f, LOCK_EX) }
        CFPreferencesAppSynchronize(kCFPreferencesCurrentApplication)
        work()
        CFPreferencesAppSynchronize(kCFPreferencesCurrentApplication)
        if f >= 0 { Darwin.close(f) }
    }

    /// When the app starts. Off, it does nothing but clean up after a copy that couldn't.
    func start() {
        let p = PointerChoice.read()
        if !p.changes, !Self.names.isEmpty { give(from: nil) }
        update()
    }

    /// Makes the pointer and the click effect what's chosen.
    func update() {
        let p = PointerChoice.read()
        PointerClicks.shared.set(p.clicks, rgb: p.rgb)
        if p.changes { listen(); put() }
        else { stopListening(); wanted = false; if !Self.names.isEmpty { give(from: nil) }; endWatcher() }
    }
    /// The same a moment later, so that a color that's dragged isn't drawn a hundred times.
    func soon(_ after: Double = 0.12) {
        turn += 1
        let mine = turn
        DispatchQueue.main.asyncAfter(deadline: .now() + after) { [weak self] in if self?.turn == mine { self?.update() } }
    }

    /// When the app quits.
    func stop() {
        turn += 1
        PointerClicks.shared.set(0, rgb: 0)
        stopListening(); wanted = false
        if Self.owner == getpid() { give(from: getpid()) }
        endWatcher()
    }

    private func put() {
        guard let server = PointerServer.shared else { works = false; return }
        let p = PointerChoice.read(), swap = PointerSwap(server: server)
        wanted = true
        // First the one who puts it back, then the change.
        Self.alone { Self.owner = getpid() }
        post()
        var failed = false
        Self.alone {
            // What was changed and won't be now goes back first: from a style to only a picture.
            if p.style == PointerArt.system, Self.names.contains(where: { $0.hasPrefix("com.apple.cursor.") }) { swap.restore(); Self.names = [] }
            // Written down before, so that a crash half way is put right as well.
            if Self.names.isEmpty { Self.names = ["?"] }
            if let done = swap.apply(p) { Self.names = done.isEmpty ? [] : done } else { swap.restore(); Self.names = []; failed = true }
        }
        if failed {
            Log.add("The pointer can't be changed on this macOS")
            works = false; wanted = false; endWatcher(); stopListening()
        } else if !works { works = true }
    }

    /// Puts the system's back. With a number, only if that copy of the app changed them.
    private func give(from: Int32?) {
        guard let server = PointerServer.shared else { return }
        Self.alone {
            if let from, Self.owner != from { return }
            guard !Self.names.isEmpty else { return }
            PointerSwap(server: server).restore()
            Self.names = []
        }
    }

    /// macOS goes back to its own pointers at some of these, so ours are put on again.
    private func listen() {
        guard ears.isEmpty else { return }
        func hear(_ c: NotificationCenter, _ n: Notification.Name) {
            ears.append((c, c.addObserver(forName: n, object: nil, queue: .main) { [weak self] _ in self?.soon(1) }))
        }
        hear(.default, NSApplication.didChangeScreenParametersNotification)
        let w = NSWorkspace.shared.notificationCenter
        for n in [NSWorkspace.didWakeNotification, NSWorkspace.screensDidWakeNotification, NSWorkspace.sessionDidBecomeActiveNotification] { hear(w, n) }
        let d = DistributedNotificationCenter.default()
        hear(d, .init("com.apple.screenIsUnlocked")); hear(d, .init("AppleInterfaceThemeChangedNotification"))
    }
    private func stopListening() { for (c, o) in ears { c.removeObserver(o) }; ears = [] }

    private func post() {
        guard watcher == nil, let me = Bundle.main.executableURL else { return }
        let p = Process()
        p.executableURL = me; p.arguments = [Self.flag, String(getpid())]
        p.standardInput = FileHandle.nullDevice; p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        p.terminationHandler = { [weak self] gone in
            DispatchQueue.main.async {
                guard let self, self.wanted, self.watcher === gone else { return }
                self.watcher = nil; self.starts += 1
                if self.starts < 5 { self.post() }
            }
        }
        do { try p.run(); watcher = p } catch { Log.add("The watcher for the pointer didn't start: \(error.localizedDescription)") }
    }
    private func endWatcher() { watcher?.terminate(); watcher = nil; starts = 0 }

    /// The same program once more, but it only sleeps until the app is gone. macOS wakes it up, so it costs nothing.
    static func watch() -> Never {
        guard let pid = CommandLine.arguments.last.flatMap({ Int32($0) }), pid > 1 else { exit(1) }
        // It mustn't end together with the app. When it's told to end, it only does so if there's nothing left to put back.
        _ = setsid()
        for s in [SIGTERM, SIGHUP, SIGINT] { signal(s, SIG_IGN) }
        let q = kqueue()
        var end = kevent(ident: UInt(pid), filter: Int16(EVFILT_PROC), flags: UInt16(EV_ADD), fflags: UInt32(NOTE_EXIT), data: 0, udata: nil)
        var told = kevent(ident: UInt(SIGTERM), filter: Int16(EVFILT_SIGNAL), flags: UInt16(EV_ADD), fflags: 0, data: 0, udata: nil)
        _ = kevent(q, &told, 1, nil, 0, nil)
        // It fails if the app is gone already.
        if kevent(q, &end, 1, nil, 0, nil) == 0 {
            while true {
                var e = kevent()
                let n = kevent(q, nil, 0, &e, 1, nil)
                if n == 1, e.filter == Int16(EVFILT_PROC) { break }
                if n == 1 { CFPreferencesAppSynchronize(kCFPreferencesCurrentApplication); if names.isEmpty || owner != pid { exit(0) }; continue }
                if errno != EINTR { if kill(pid, 0) != 0 { break }; sleep(1) }
            }
        }
        shared.give(from: pid)
        exit(0)
    }
}
