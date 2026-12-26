import AppKit

/// How Apple's Dock was before ours came. It's written down before anything changes, and stays until it's put back.
struct DockWas: Codable, Equatable {
    /// Whether it hid itself.
    var hide: Bool
    /// How long the pointer had to wait at the edge. Nil when nobody ever set that.
    var delay: Double?
    /// Whether that was changed too.
    var firm = false
    /// The copy of the app that hides it now. Only that one puts it back.
    var owner: Int32
}

/// Hides Apple's Dock while ours is on, and puts it back exactly to what it was: when ours is switched off, when the app
/// quits, and, by a small watcher of its own, when the app is gone without a word.
/// macOS' own switch for it, which has no public name, acts at once and needs no permission. Without that one it's the
/// setting in com.apple.dock and a restart of the Dock.
final class AppleDock {
    static let shared = AppleDock(AppleDock.real)

    /// Everything that reaches outside, so that the rules can be tried without a Dock.
    struct Hand {
        var hidden: () -> Bool, hide: (Bool) -> Void
        var delay: () -> Double?, setDelay: (Double?) -> Void, restart: () -> Void
        var load: () -> DockWas?, save: (DockWas?) -> Void
        /// Whether that copy of the app still runs.
        var lives: (Int32) -> Bool
        /// Two copies, or a copy and a watcher, never do this at the same time.
        var alone: (() -> Void) -> Void
    }
    private let hand: Hand
    init(_ h: Hand) { hand = h }
    /// So long that nobody waits for it.
    static let never = 86_400.0

    /// What an earlier copy wrote down stays: after an update or a crash the Dock is hidden already, and that isn't how it was.
    func take(_ me: Int32, firm: Bool) {
        hand.alone {
            var was = hand.load() ?? DockWas(hide: hand.hidden(), owner: me)
            let waits = firm && !was.firm, back = !firm && was.firm
            was.owner = me
            if waits { was.delay = hand.delay(); was.firm = true }
            hand.save(was)
            if !hand.hidden() { hand.hide(true) }
            if waits { hand.setDelay(Self.never); hand.restart() }
            if back { hand.setDelay(was.delay); was.delay = nil; was.firm = false; hand.save(was); hand.restart() }
        }
    }
    /// Puts it back, if this copy is the one that hides it.
    @discardableResult func give(_ me: Int32) -> Bool {
        var did = false
        hand.alone { if let w = hand.load(), w.owner == me { put(w); did = true } }
        return did
    }
    /// A copy that's gone couldn't put it back, and its watcher neither.
    @discardableResult func tidy() -> Bool {
        var did = false
        hand.alone { if let w = hand.load(), !hand.lives(w.owner) { put(w); did = true } }
        return did
    }
    private func put(_ w: DockWas) {
        if w.firm { hand.setDelay(w.delay) }
        hand.hide(w.hide)
        if w.firm { hand.restart() }
        hand.save(nil)
    }
}

// MARK: The real one

extension AppleDock {
    private static let dock = "com.apple.dock" as CFString, key = "dockWas" as CFString
    /// For the tests on the build machine.
    static var hidden: Bool { real.hidden() }
    static var delay: Double? { real.delay() }
    static var kept: DockWas? { real.load() }

    private static func find<T>(_ name: String, as: T.Type) -> T? {
        guard let h = dlopen("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices", RTLD_LAZY), let s = dlsym(h, name) else { return nil }
        return unsafeBitCast(s, to: T.self)
    }
    private static let getter = find("CoreDockGetAutoHideEnabled", as: (@convention(c) () -> UInt8).self)
    private static let setter = find("CoreDockSetAutoHideEnabled", as: (@convention(c) (UInt8) -> Void).self)
    private static let there = find("CoreDockIsDockRunning", as: (@convention(c) () -> UInt8).self)
    /// Whether macOS still has its own switch for it.
    static var direct: Bool { getter != nil && setter != nil }

    private static func read(_ k: String) -> Any? { CFPreferencesAppSynchronize(dock); return CFPreferencesCopyAppValue(k as CFString, dock) }
    private static func write(_ k: String, _ v: Any?) { CFPreferencesSetAppValue(k as CFString, v.map { $0 as CFPropertyList }, dock); CFPreferencesAppSynchronize(dock) }
    private static var setting: Bool { (read("autohide") as? NSNumber)?.boolValue ?? false }

    fileprivate static let real = Hand(
        hidden: { if let g = getter, there?() ?? 1 != 0 { return g() != 0 }; return setting },
        hide: { on in
            if let g = getter, let s = setter, there?() ?? 1 != 0 {
                if (g() != 0) != on { s(on ? 1 : 0) }
                for _ in 0..<50 { if (g() != 0) == on { break }; usleep(20_000) }
                if (g() != 0) == on {
                    // The Dock writes that down itself. If it hasn't yet, or is about to end with the session, this does.
                    if setting != on { write("autohide", on) }
                    return
                }
            }
            write("autohide", on); again()
        },
        delay: { (read("autohide-delay") as? NSNumber)?.doubleValue },
        setDelay: { write("autohide-delay", $0) },
        restart: { usleep(200_000); again() },
        load: { CFPreferencesAppSynchronize(kCFPreferencesCurrentApplication); return (CFPreferencesCopyAppValue(key, kCFPreferencesCurrentApplication) as? Data).flatMap { try? JSONDecoder().decode(DockWas.self, from: $0) } },
        save: { w in
            let d: Data? = w.flatMap { try? JSONEncoder().encode($0) }
            CFPreferencesSetAppValue(key, d.map { $0 as CFPropertyList }, kCFPreferencesCurrentApplication); CFPreferencesAppSynchronize(kCFPreferencesCurrentApplication)
        },
        lives: { pid in pid == getpid() || NSRunningApplication(processIdentifier: pid)?.bundleIdentifier == Bundle.main.bundleIdentifier },
        alone: { work in
            let f = Darwin.open(NSTemporaryDirectory() + "facenotch-dock.lock", O_CREAT | O_RDWR | O_CLOEXEC, 0o600)
            if f >= 0 { _ = flock(f, LOCK_EX) }
            work()
            if f >= 0 { Darwin.close(f) }
        })

    /// macOS starts the Dock again by itself.
    private static func again() {
        let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/killall"); p.arguments = ["Dock"]
        p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        do { try p.run(); p.waitUntilExit() } catch { Log.add("Apple's Dock didn't restart: \(error.localizedDescription)") }
    }

    // MARK: The watcher

    static let flag = "--dock-watch"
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
                if n == 1 { if kept?.owner != pid { exit(0) }; continue }
                if errno != EINTR { if kill(pid, 0) != 0 { break }; sleep(1) }
            }
        }
        shared.give(pid)
        exit(0)
    }
}

/// Keeps a watcher alive for as long as Apple's Dock is hidden. Everything happens beside the main thread, one after the other.
final class DockGuard {
    private let queue = DispatchQueue(label: "apple dock", qos: .userInitiated)
    private var watcher: Process?, wanted = false, starts = 0

    func hide(firm: Bool) {
        queue.async { [self] in
            // First the one who puts it back, then the change.
            wanted = true; post()
            AppleDock.shared.take(getpid(), firm: firm)
        }
    }
    /// Returns when it's done, because the app may be about to end.
    func show() {
        queue.sync {
            wanted = false
            AppleDock.shared.give(getpid())
            watcher?.terminate(); watcher = nil; starts = 0
        }
    }
    /// After a crash, when ours isn't on any more.
    func tidy() { queue.async { if AppleDock.shared.tidy() { Log.add("Apple's Dock is back to what it was") } } }

    private func post() {
        guard watcher == nil, let me = Bundle.main.executableURL else { return }
        let p = Process()
        p.executableURL = me; p.arguments = [AppleDock.flag, String(getpid())]
        p.standardInput = FileHandle.nullDevice; p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        p.terminationHandler = { [weak self] gone in
            guard let self else { return }
            self.queue.async {
                guard self.wanted, self.watcher === gone else { return }
                self.watcher = nil; self.starts += 1
                if self.starts < 5 { self.post() }
            }
        }
        do { try p.run(); watcher = p } catch { Log.add("The watcher for Apple's Dock didn't start: \(error.localizedDescription)") }
    }
}
