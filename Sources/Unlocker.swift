import AppKit

/// Watches the camera while the Mac is locked and its screen is on, and unlocks by itself.
final class Unlocker {
    enum Look: Equatable { case off, resting, looking, checking, yes, no(String), paused(String) }
    static let maxFails = 5
    /// Leaves a moment to get up after locking. Someone who is still looking after that is let in again.
    static let pauseAfterLock = 1.5
    /// Without a face the camera switches off after this time, until something happens at the Mac.
    static let restAfter = 25.0
    /// The camera is never on longer than this in one go, whatever it sees.
    static let mostAtOnce = 30.0

    var onLook: ((Look) -> Void)?
    private(set) var look = Look.off { didSet { if look != oldValue { onLook?(look) } } }
    /// When it last saw that it's you. The panel closes 0.8 s after that.
    private var yesAt = Date.distantPast
    private let camera = Camera()
    private var locked = false, watching = false, typing = false, tries = 0, cancel = 0, restarts = 0
    private var ticker: Timer?, lastIdle = 0.0, wokeAt = -1000.0

    func start() {
        let c = DistributedNotificationCenter.default()
        c.addObserver(forName: .init("com.apple.screenIsLocked"), object: nil, queue: .main) { [weak self] _ in self?.didLock() }
        c.addObserver(forName: .init("com.apple.screenIsUnlocked"), object: nil, queue: .main) { [weak self] _ in self?.didUnlock() }
        let w = NSWorkspace.shared.notificationCenter
        w.addObserver(forName: NSWorkspace.willSleepNotification, object: nil, queue: .main) { [weak self] _ in self?.stopWatching(.resting) }
        w.addObserver(forName: NSWorkspace.screensDidSleepNotification, object: nil, queue: .main) { [weak self] _ in self?.stopWatching(.resting); self?.pace(0.25) }
        for n in [NSWorkspace.didWakeNotification, NSWorkspace.screensDidWakeNotification] {
            w.addObserver(forName: n, object: nil, queue: .main) { [weak self] _ in
                guard let self else { return }
                if Camera.now - self.wokeAt > 3 { self.wokeAt = Camera.now }
                self.didWake()
                // Straight after waking macOS may still say that it isn't locked, or that the screen is off.
                for wait in [0.03, 0.06, 0.1, 0.15, 0.2, 0.3, 0.4, 0.7, 1.2] { DispatchQueue.main.asyncAfter(deadline: .now() + wait) { self.didWake() } }
            }
        }
        // Another account has the screen: the camera is theirs, and nothing of this one gets typed.
        w.addObserver(forName: NSWorkspace.sessionDidResignActiveNotification, object: nil, queue: .main) { [weak self] _ in self?.stopWatching(.resting) }
        w.addObserver(forName: NSWorkspace.sessionDidBecomeActiveNotification, object: nil, queue: .main) { [weak self] _ in
            self?.tries = 0
            for wait in [0.1, 0.6, 1.5] { DispatchQueue.main.asyncAfter(deadline: .now() + wait) { self?.didWake() } }
        }
        // The first look is the slow one, so the models are ready before it's needed.
        DispatchQueue.global(qos: .utility).async { _ = Camera.sharedEngine() }
        if Typist.isLocked { didLock() }
    }

    /// Why it can't unlock, or nil when it's ready.
    static var missing: String? {
        if !Prefs.face { return "Switched off" }
        if Vault.shared.faces.isEmpty { return "No face yet" }
        if !Vault.shared.hasPassword { return "No password yet" }
        if !Camera.allowed { return "The camera isn't allowed" }
        if !Typist.allowed { return "macOS doesn't allow it to type yet" }
        return nil
    }

    private func didLock() {
        if locked { return }
        locked = true; tries = 0; restarts = 0; cancel += 1
        Log.add("Locked")
        if let m = Self.missing { Log.add("Not looking: \(m)"); look = .off; return }
        look = .resting
        camera.prepare()
        // Whoever has just woken the Mac isn't about to get up.
        let turn = cancel, wait = Camera.now - wokeAt < 3 ? 0 : Self.pauseAfterLock
        DispatchQueue.main.asyncAfter(deadline: .now() + wait) { [weak self] in if self?.cancel == turn { self?.watch() } }
        lastIdle = Self.idle
        pace(CGDisplayIsAsleep(CGMainDisplayID()) == 0 ? 0.1 : 0.25)
    }
    /// Looks more often whether somebody is there while the screen is on.
    private func pace(_ seconds: Double) {
        guard locked, look != .off, ticker?.timeInterval != seconds else { return }
        ticker?.invalidate()
        ticker = Timer.scheduledTimer(withTimeInterval: seconds, repeats: true) { [weak self] _ in self?.tick() }
    }

    private func didUnlock() {
        cancel += 1
        guard locked else { return }
        locked = false; typing = false
        ticker?.invalidate(); ticker = nil
        Log.add("Unlocked")
        Prefs.fails = 0
        camera.stop(); watching = false
        if look != .yes { look = .off } else {
            let turn = cancel
            DispatchQueue.main.asyncAfter(deadline: .now() + max(0, 0.8 + yesAt.timeIntervalSinceNow)) { [weak self] in if self?.cancel == turn { self?.look = .off } }
        }
    }

    private func didWake() {
        guard Typist.isLocked else { return }
        if locked, CGDisplayIsAsleep(CGMainDisplayID()) == 0 { pace(0.1) }
        if !locked { didLock() } else if !watching && !typing { watch() }
    }

    /// Seconds since a key, the mouse or the trackpad was last used.
    private static var idle: Double { CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: CGEventType(rawValue: ~0)!) }

    private func tick() {
        // In case the message about unlocking got lost.
        if !Typist.isLocked { didUnlock(); return }
        let idle = Self.idle
        if idle < lastIdle, !watching, !typing, look == .resting { restarts = 0; watch() }
        lastIdle = idle
        if watching, camera.stuck {
            Log.add("The camera stopped sending pictures, starting it again")
            stopWatching(.resting); camera.renew()
            // A camera that gives nothing, as with the lid closed, isn't switched on again and again.
            restarts += 1
            if restarts <= 2 { watch() }
        }
    }

    private func stopWatching(_ next: Look) {
        guard watching else { if locked, look != .off { if case .paused = look {} else { look = next } }; return }
        watching = false; cancel += 1
        camera.stop()
        look = next
    }

    private func watch() {
        guard locked, !watching, !typing, CGDisplayIsAsleep(CGMainDisplayID()) == 0, Typist.isLocked, Typist.isOnScreen, Self.missing == nil else { return }
        if Prefs.fails >= Self.maxFails { look = .paused("Too many tries. Use your password"); return }
        if tries >= 2 { look = .paused("Use your password"); return }
        watching = true; cancel += 1
        look = .looking
        let turn = cancel, faces = Vault.shared.faces, careful = Prefs.careful, opened = Camera.now, woke = opened - wokeAt < 3 ? wokeAt : opened
        var scan: Scanner?, lastNear = Camera.now, quietUntil = 0.0, shown = false, told = false, first = true, kept = false, fakeAt = -1000.0
        // By the clock, so it also goes off when no pictures arrive.
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.mostAtOnce) { [weak self] in
            guard let self, self.watching, self.cancel == turn else { return }
            Log.add("The camera has looked long enough, resting"); self.stopWatching(.resting)
        }
        // On the camera's queue from here on.
        camera.start(failed: { [weak self] m in
            guard let self, self.cancel == turn else { return }
            Log.add(m); self.watching = false; self.camera.stop(); self.look = .resting
        }) { [weak self] o in
            var o = o
            if first { first = false; Log.add(String(format: "First picture after %.2f s", o.time - woke)) }
            if o.far { o.face = nil }
            if o.face != nil { lastNear = o.time }
            if o.time - lastNear > Self.restAfter {
                DispatchQueue.main.async { if self?.cancel == turn { Log.add("Nobody there, resting"); self?.stopWatching(.resting) } }
                return
            }
            if o.time < quietUntil { return }
            if scan == nil { scan = Scanner(faces: faces, start: o.time, careful: careful, fakeAt: fakeAt) }
            let s = scan!
            defer { fakeAt = s.fakeAt }
            // The clock of one scan only runs while somebody is there.
            if o.face == nil && !s.checking { scan = nil }
            else { s.feed(o) }
            if (o.face != nil) != shown {
                shown = o.face != nil
                let now: Look = shown ? .checking : .looking
                DispatchQueue.main.async { if self?.cancel == turn, self?.watching == true { self?.look = now } }
            }
            // Said once for each visit, and it isn't a failed try.
            if s.tooNear, !told {
                told = true
                DispatchQueue.main.async {
                    guard let self, self.cancel == turn, self.watching else { return }
                    self.look = .no("Move back a little")
                    DispatchQueue.main.asyncAfter(deadline: .now() + 2) { if self.cancel == turn, case .no = self.look { self.look = .checking } }
                }
            }
            switch s.state {
            case .running: break
            case .noFace: scan = nil
            case .passed:
                quietUntil = .infinity
                // Only what looked real beyond doubt is worth learning from.
                let who = s.person, seen = s.lastLive >= 4 ? s.look : []
                Log.add(String(format: "Recognised, match %.2f, real %.1f, after %.2f s", s.lastScore, s.lastLive, o.time - woke))
                DispatchQueue.main.async { if self?.cancel == turn { self?.open(who, seen) } }
            case .rejected:
                Log.add(String(format: "%@, match %.2f, real %.1f", s.stranger ? "Someone else" : "Not sure it's real", s.lastScore, s.lastLive))
                // One picture for each visit is enough.
                if s.stranger, !kept, Prefs.visitors, let jpg = self?.camera.photo() { kept = true; DispatchQueue.global(qos: .utility).async { Visitors.shared.save(jpg) } }
                scan = nil; quietUntil = o.time + 2.5; shown = false
                DispatchQueue.main.async {
                    guard let self, self.cancel == turn else { return }
                    Prefs.fails += 1
                    if Prefs.fails >= Self.maxFails { self.stopWatching(.paused("Too many tries. Use your password")); return }
                    self.look = .no(s.stranger ? "Face not recognised" : "Couldn't see you clearly")
                    DispatchQueue.main.asyncAfter(deadline: .now() + 2) { if self.cancel == turn, case .no = self.look { self.look = .looking } }
                }
            }
        }
    }

    private func open(_ who: Templates?, _ seen: [[Float]]) {
        guard Typist.isLocked, Typist.isOnScreen, !typing else { stopWatching(.resting); return }
        watching = false; typing = true; tries += 1; cancel += 1
        let turn = cancel
        camera.stop()
        look = .yes; yesAt = Date()
        DispatchQueue.global(qos: .userInteractive).async { [weak self] in
            let r = (try? Vault.shared.withPassword { Typist.type($0) }) ?? nil
            DispatchQueue.main.async {
                guard let self else { return }
                Log.add("Typed the password: \(r.map { "\($0)" } ?? "it couldn't be read")")
                if let who, r == .typed { self.learn(who, seen) }
                // Still locked after a while means the lock screen didn't take it.
                DispatchQueue.main.asyncAfter(deadline: .now() + 3) {
                    guard self.locked, Typist.isLocked else { return }
                    self.typing = false
                    guard self.cancel == turn, Typist.isOnScreen else { return }
                    Log.add("Still locked after typing")
                    if self.tries < 2 { self.look = .resting; self.watch() } else { self.look = .paused("Password didn't work. Type it yourself") }
                }
            }
        }
    }

    private func learn(_ who: Templates, _ seen: [[Float]]) {
        var list = Vault.shared.faces
        guard let i = list.firstIndex(where: { $0.id == who.id }), list[i].learn(seen) else { return }
        DispatchQueue.global(qos: .utility).async { try? Vault.shared.setFaces(list) }
    }

    /// Locks the Mac, to try it.
    static func lockNow() {
        if !Private.lockScreen() {
            let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/pmset"); p.arguments = ["displaysleepnow"]
            try? p.run()
        }
    }
}
