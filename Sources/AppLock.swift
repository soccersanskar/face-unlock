#if !NOTCHONLY
import AppKit
import Combine
import SwiftUI
import UniformTypeIdentifiers

/// Locked apps: a chosen app is covered when it comes to the front, until the camera or the password of the Mac says that
/// it's you. It's a privacy lock for someone who sits down at an unlocked Mac, not encryption: whoever knows how can end
/// FaceNotch in Activity Monitor. It has its own camera and scanner, apart from the unlocking of the Mac.
final class AppLock: ObservableObject {
    static let shared = AppLock()
    static let maxFails = 5

    enum Again: Int, Codable, CaseIterable, Identifiable {
        case every, minute, fiveMinutes, closed
        var id: Int { rawValue }
        var name: String {
            switch self {
            case .every: return "Every time"
            case .minute: return "After 1 minute away"
            case .fiveMinutes: return "After 5 minutes away"
            case .closed: return "Only once it was closed"
            }
        }
        /// How long one may be away. Nil is until the app is quit.
        var seconds: Double? {
            switch self {
            case .every: return 0
            case .minute: return 60
            case .fiveMinutes: return 300
            case .closed: return nil
            }
        }
    }
    /// An app by its bundle identifier.
    struct Item: Codable, Identifiable, Equatable { var id: String; var name: String }
    /// What's kept, in the keychain beside the password.
    private struct Book: Codable { var apps: [Item] = []; var again = Again.minute; var fails = 0 }

    @Published private(set) var apps: [Item] = []
    @Published private(set) var again = Again.minute
    @Published var trouble: String?
    /// Failed looks since the last one that was right.
    private(set) var fails = 0

    private let camera = Camera()
    /// The running apps that are open for now, and since when those that aren't in front have been away.
    private var unlocked: Set<pid_t> = [], leftAt: [pid_t: Double] = [:]
    /// The locked app that is being covered.
    private var current: NSRunningApplication?
    private var face: LockLook?, main: LockPanel?, plates: [CGWindowID: LockPanel] = [:], order: [CGWindowID] = []
    /// The question before the list changes.
    private var auth: LockLook?, authPanel: LockPanel?
    private var ticker: Timer?, asleep = false, passing = false, started = false
    /// The owner has shown who they are since the window of FaceNotch was opened.
    private var verified = false

    /// What's needed before the first app can be locked.
    static var ready: Bool { !Vault.shared.faces.isEmpty && Vault.shared.hasPassword && Camera.allowed }
    fileprivate var canLook: Bool { !asleep && !Typist.isLocked && Typist.isOnScreen }

    // MARK: Listening

    func start() {
        guard Edition.face, !started else { return }
        started = true
        reload()
        let w = NSWorkspace.shared.notificationCenter
        func on(_ n: Notification.Name, _ c: NotificationCenter, _ f: @escaping (AppLock, Notification) -> Void) {
            c.addObserver(forName: n, object: nil, queue: .main) { [weak self] note in if let self { f(self, note) } }
        }
        on(NSWorkspace.didActivateApplicationNotification, w) { s, n in
            if let a = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication { s.front(a) }
        }
        on(NSWorkspace.didTerminateApplicationNotification, w) { s, n in
            guard let a = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication else { return }
            s.unlocked.remove(a.processIdentifier); s.leftAt[a.processIdentifier] = nil
            if s.current?.processIdentifier == a.processIdentifier { s.release() }
        }
        for n in [NSWorkspace.willSleepNotification, NSWorkspace.screensDidSleepNotification] { on(n, w) { s, _ in s.asleep = true; s.relock() } }
        on(NSWorkspace.sessionDidResignActiveNotification, w) { s, _ in s.relock() }
        for n in [NSWorkspace.didWakeNotification, NSWorkspace.screensDidWakeNotification, NSWorkspace.sessionDidBecomeActiveNotification] { on(n, w) { s, _ in s.resume() } }
        let d = DistributedNotificationCenter.default()
        on(Notification.Name("com.apple.screenIsLocked"), d) { s, _ in s.relock() }
        on(Notification.Name("com.apple.screenIsUnlocked"), d) { s, _ in s.resume() }
        check()
    }

    /// Reads the list again, also after all data was deleted.
    func reload() {
        let b = Vault.shared.locks.flatMap { try? JSONDecoder().decode(Book.self, from: $0) } ?? Book()
        fails = b.fails
        if apps != b.apps { apps = b.apps }
        if again != b.again { again = b.again }
        if let c = current, !isLocked(c) { release() }
    }

    private func isLocked(_ a: NSRunningApplication) -> Bool {
        guard let id = a.bundleIdentifier, a.processIdentifier != getpid() else { return false }
        return apps.contains { $0.id == id }
    }

    /// An app came to the front.
    private func front(_ app: NSRunningApplication) {
        let pid = app.processIdentifier, locked = isLocked(app)
        // Little helpers and questions of macOS in between don't count as going away.
        guard locked || app.activationPolicy == .regular else { return }
        for p in unlocked where p != pid && leftAt[p] == nil {
            if again == .every { unlocked.remove(p) } else { leftAt[p] = Camera.now }
        }
        if let c = current, c.processIdentifier != pid {
            // Left without being opened: it's hidden, so nothing of it stays in sight behind other windows.
            let hide = !passing && !unlocked.contains(c.processIdentifier)
            release()
            if hide { c.hide() }
        }
        guard locked else { return }
        cancelAuth()
        if unlocked.contains(pid) {
            if let since = leftAt[pid], let limit = again.seconds, Camera.now - since >= limit { unlocked.remove(pid) }
            else { leftAt[pid] = nil; return }
        }
        leftAt[pid] = nil
        cover(app)
    }

    private func check() {
        if !Typist.isLocked, let f = NSWorkspace.shared.frontmostApplication { front(f) }
    }

    /// The Mac was locked or went to sleep: every app asks again. A cover that's up stays up.
    private func relock() {
        unlocked = []; leftAt = [:]; passing = false
        forgetCheck()
        if let f = face { f.again() } else { check() }
    }
    private func resume() {
        asleep = false
        // Straight after waking or unlocking macOS may still name the lock screen as the app in front.
        for wait in [0, 0.3, 1.0] { DispatchQueue.main.asyncAfter(deadline: .now() + wait) { [weak self] in self?.check() } }
    }

    // MARK: The cover

    private func cover(_ app: NSRunningApplication) {
        if current?.processIdentifier == app.processIdentifier { return }
        release()
        current = app; passing = false
        let name = app.localizedName ?? apps.first { $0.id == app.bundleIdentifier }?.name ?? "This app"
        let f = LockLook(lock: self, camera: camera, name: name, leave: "Close")
        f.passed = { [weak self, weak f] in if let self, let f, self.face === f { self.opened() } }
        // The cover leaves once the windows do, so it stays on an app that can't be hidden.
        f.left = { [weak self, weak f] in f?.halt(); self?.current?.hide() }
        face = f
        main = LockPanel(level: LockPanel.over, LockCover(a: f, icon: app.icon))
        f.want()
        run()
        follow()
    }

    private func opened() {
        guard let app = current else { return }
        let pid = app.processIdentifier, f = face
        passing = true; unlocked.insert(pid); leftAt[pid] = nil
        // The shackle springs open, then the cover leaves.
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.75) { [weak self] in
            guard let self, self.passing, self.face === f, self.current?.processIdentifier == pid else { return }
            self.release(fade: true)
            if NSWorkspace.shared.frontmostApplication?.processIdentifier == pid { app.activate() }
        }
    }

    private func release(fade: Bool = false) {
        face?.end(); face = nil
        let all = Array(plates.values) + [main].compactMap { $0 }
        main = nil; plates = [:]; order = []; current = nil; passing = false
        for p in all { p.leave(fade: fade) }
        rest()
    }

    /// Keeps the covers where the windows of the app are.
    private func follow() {
        guard let app = current, let main = self.main, let face = self.face else { return }
        if app.isTerminated { release(); return }
        let windows = app.isHidden ? [] : Self.windows(app.processIdentifier)
        guard let big = windows.max(by: { $0.rect.width * $0.rect.height < $1.rect.width * $1.rect.height }) else {
            // Nothing of it in sight, so there's nothing to cover, and nobody to look at.
            main.orderOut(nil); plates.values.forEach { $0.orderOut(nil) }; order = []
            face.pause(); return
        }
        var keep: [CGWindowID: LockPanel] = [:]
        for w in windows where w.id != big.id {
            let p = plates[w.id] ?? LockPanel(level: LockPanel.over, LockPlate())
            p.put(w.rect); keep[w.id] = p
        }
        for (id, p) in plates where keep[id] == nil { p.orderOut(nil) }
        plates = keep
        main.put(Self.room(big.rect))
        let now = windows.map { $0.id }.filter { $0 != big.id } + [big.id]
        if now != order || !main.isVisible {
            order = now
            for id in now { plates[id]?.orderFrontRegardless() }
            main.orderFrontRegardless(); main.makeKey()
        }
        // The keys must not reach the app behind the cover.
        if !main.isKeyWindow, NSWorkspace.shared.frontmostApplication?.processIdentifier == app.processIdentifier { main.makeKey() }
        face.go()
    }

    /// The app's windows on screen, front first. Their places need no permission.
    private static func windows(_ pid: pid_t) -> [(id: CGWindowID, rect: NSRect)] {
        guard let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]],
              let top = NSScreen.screens.first?.frame.maxY else { return [] }
        return all.compactMap { w in
            guard (w[kCGWindowOwnerPID as String] as? pid_t) == pid, let id = w[kCGWindowNumber as String] as? CGWindowID,
                  let layer = w[kCGWindowLayer as String] as? Int, layer >= 0, layer < LockPanel.over.rawValue,
                  (w[kCGWindowAlpha as String] as? Double ?? 1) > 0.01, let d = w[kCGWindowBounds as String] as? NSDictionary,
                  let r = CGRect(dictionaryRepresentation: d as CFDictionary), r.width > 60, r.height > 40 else { return nil }
            // Core Graphics counts from the top of the first screen, AppKit from its bottom.
            return (id, NSRect(x: r.minX, y: top - r.maxY, width: r.width, height: r.height))
        }
    }

    /// A small window gets a larger cover, so that the sign and the buttons fit.
    private static func room(_ r: NSRect) -> NSRect {
        let w = max(r.width, 340), h = max(r.height, 390)
        var out = NSRect(x: r.midX - w / 2, y: r.midY - h / 2, width: w, height: h)
        if out != r, let s = NSScreen.screens.first(where: { $0.frame.contains(NSPoint(x: r.midX, y: r.midY)) })?.visibleFrame {
            // Only where it grew is it moved back onto the screen.
            if w > r.width { out.origin.x = max(s.minX, min(s.maxX - w, out.minX)) }
            if h > r.height { out.origin.y = max(s.minY, min(s.maxY - h, out.minY)) }
        }
        return out
    }

    private func run() {
        guard ticker == nil else { return }
        let t = Timer(timeInterval: 0.05, repeats: true) { [weak self] _ in self?.follow(); self?.auth?.go() }
        RunLoop.main.add(t, forMode: .common)
        ticker = t
    }
    private func rest() { if current == nil, auth == nil { ticker?.invalidate(); ticker = nil } }

    // MARK: Looking

    fileprivate func failed() { fails += 1; save(apps, again) }
    fileprivate func right() { if fails != 0 { fails = 0; save(apps, again) } }

    // MARK: Changing

    /// Before faces are changed or all data goes, while an app is locked. Once is enough until the window closes.
    var needsCheck: Bool { !verified && !apps.isEmpty }
    func owner(_ then: @escaping () -> Void) {
        if !needsCheck { then(); return }
        ask("FaceNotch") { [weak self] in self?.verified = true; then() }
    }
    /// The window is closed, or the Mac was locked.
    func forgetCheck() { verified = false; cancelAuth() }

    /// Asks for the face or the password first, when something is locked already.
    private func ask(_ title: String = "Locked apps", _ then: @escaping () -> Void) {
        trouble = nil
        cancelAuth()
        if apps.isEmpty { then(); return }
        let f = LockLook(lock: self, camera: camera, name: title, leave: "Cancel")
        f.passed = { [weak self, weak f] in
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.75) {
                guard let self, let f, self.auth === f else { return }
                self.cancelAuth(); then()
            }
        }
        f.left = { [weak self] in self?.cancelAuth() }
        auth = f
        let p = LockPanel(level: NSWindow.Level(rawValue: NSWindow.Level.statusBar.rawValue + 1), LockCover(a: f, icon: nil))
        let s = (NSApp.keyWindow?.screen ?? NSScreen.main)?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1440, height: 900)
        p.put(NSRect(x: s.midX - 180, y: s.midY - 205, width: 360, height: 410))
        authPanel = p
        p.orderFrontRegardless(); p.makeKey()
        f.want()
        run()
    }
    private func cancelAuth() {
        guard auth != nil || authPanel != nil else { return }
        auth?.end(); auth = nil
        authPanel?.leave(fade: true); authPanel = nil
        rest()
    }

    @discardableResult private func save(_ apps: [Item], _ again: Again) -> Bool {
        do { try Vault.shared.setLocks(JSONEncoder().encode(Book(apps: apps, again: again, fails: fails))) }
        catch { trouble = error.localizedDescription; Log.add("The locked apps couldn't be saved: \(error.localizedDescription)"); return false }
        self.apps = apps; self.again = again
        return true
    }

    func add(_ item: Item) {
        guard item.id != Bundle.main.bundleIdentifier, item.id != "com.apple.loginwindow" else { trouble = "That app can't be locked"; return }
        guard Self.ready, !apps.contains(where: { $0.id == item.id }) else { return }
        ask { [weak self] in
            guard let self, !self.apps.contains(where: { $0.id == item.id }) else { return }
            for a in NSRunningApplication.runningApplications(withBundleIdentifier: item.id) { self.unlocked.remove(a.processIdentifier) }
            self.save(self.apps + [item], self.again)
        }
    }
    func remove(_ item: Item) {
        ask { [weak self] in
            guard let self, self.save(self.apps.filter { $0.id != item.id }, self.again) else { return }
            if let c = self.current, !self.isLocked(c) { self.release() }
        }
    }
    func set(_ a: Again) {
        guard a != again else { return }
        ask { [weak self] in if let self { self.save(self.apps, a) } }
    }

    /// Any app on this Mac.
    func pick() {
        let p = NSOpenPanel()
        p.allowedContentTypes = [.application]; p.directoryURL = URL(fileURLWithPath: "/Applications")
        p.canChooseDirectories = false; p.allowsMultipleSelection = false; p.prompt = "Lock"
        p.begin { [weak self] r in
            guard r == .OK, let u = p.url else { return }
            guard let id = Bundle(url: u)?.bundleIdentifier else { self?.trouble = "That app can't be locked"; return }
            let name = FileManager.default.displayName(atPath: u.path)
            self?.add(Item(id: id, name: name.hasSuffix(".app") ? String(name.dropLast(4)) : name))
        }
    }
}

// MARK: One question

/// One time of asking for the face or the password, on a cover or before a change.
final class LockLook: ObservableObject {
    @Published private(set) var look = Unlocker.Look.resting
    @Published private(set) var line = "Look at the camera"
    /// The field for the password is there.
    @Published private(set) var typing = false
    @Published private(set) var checking = false
    @Published private(set) var retry = false
    let name: String, leave: String
    var passed: () -> Void = {}, left: () -> Void = {}
    private unowned let lock: AppLock
    private let camera: Camera
    private var turn = 0, wanted = false, looking = false, done = false
    /// A picture that gave itself away is remembered for the next try.
    private var fakeAt = -1000.0

    init(lock: AppLock, camera: Camera, name: String, leave: String) { (self.lock, self.camera, self.name, self.leave) = (lock, camera, name, leave) }

    var onlyPassword: Bool { lock.fails >= AppLock.maxFails }

    func want() {
        if done { return }
        retry = false
        if onlyPassword { paused() } else { (typing, wanted, look, line) = (false, true, .resting, "Look at the camera") }
    }
    private func paused() { (typing, wanted, retry, look, line) = (true, false, false, .paused(""), "Too many tries. Use your password") }

    /// Begins to look, when that's wanted and somebody could be there.
    func go() {
        guard wanted, !done, lock.canLook else { return }
        wanted = false
        let faces = Vault.shared.faces, careful = Prefs.careful
        guard !faces.isEmpty, Camera.allowed else { (typing, line) = (true, "Use your password"); return }
        turn += 1; looking = true; look = .looking
        let me = turn
        var scan: Scanner?, over = false, fake = fakeAt
        // By the clock, so it also goes off when no pictures arrive.
        DispatchQueue.main.asyncAfter(deadline: .now() + Unlocker.mostAtOnce) { [weak self] in
            if let self, self.turn == me, self.looking { self.no("No face in view", counts: false, fake: self.fakeAt) }
        }
        camera.start(failed: { [weak self] m in
            guard let self, self.turn == me else { return }
            Log.add(m); self.no("The camera didn't start", counts: false, fake: self.fakeAt)
        }) { [weak self] o in
            var o = o
            if over { return }
            if o.far { o.face = nil }
            let s = scan ?? Scanner(faces: faces, start: o.time, careful: careful, fakeAt: fake)
            scan = s
            s.feed(o)
            fake = s.fakeAt
            switch s.state {
            case .running:
                let seen = o.face != nil, hint = !seen ? "Look at the camera" : o.small ? "Move a little closer" : o.close ? "Move back a little" : "Look at the camera"
                DispatchQueue.main.async {
                    guard let self, self.turn == me, self.looking else { return }
                    let now: Unlocker.Look = seen ? .checking : .looking
                    if self.look != now { self.look = now }
                    if self.line != hint { self.line = hint }
                }
            case .passed:
                over = true
                DispatchQueue.main.async { if let self, self.turn == me, self.looking { self.yes() } }
            case .noFace, .rejected:
                over = true
                let counts = s.state == .rejected, why = !counts ? "No face in view" : s.stranger ? "Face not recognised" : "Couldn't see you clearly", f = fake
                DispatchQueue.main.async { if let self, self.turn == me, self.looking { self.no(why, counts: counts, fake: f) } }
            }
        }
    }

    private func off() { turn += 1; if looking { camera.stop() }; looking = false }

    private func no(_ why: String, counts: Bool, fake: Double) {
        off(); fakeAt = fake
        if counts { lock.failed() }
        look = .no(why)
        if onlyPassword { (typing, retry, line) = (true, false, "Too many tries. Use your password") } else { (retry, line) = (true, why) }
    }
    private func yes() {
        off(); done = true; wanted = false
        lock.right()
        (typing, retry, look, line) = (false, false, .yes, "")
        NSHapticFeedbackManager.defaultPerformer.perform(.levelChange, performanceTime: .now)
        passed()
    }

    /// The windows went out of sight: the camera rests, and looks again when they're back.
    func pause() { if looking { off(); wanted = true; look = .resting } }
    /// The Mac was locked: it starts from the beginning.
    func again() { off(); done = false; checking = false; want() }
    func end() { off(); done = true; wanted = false }
    /// "Close": the camera rests until it's asked again.
    func halt() { off(); wanted = false; if !done { (retry, look) = (!onlyPassword, .resting) } }

    func usePassword() {
        off(); wanted = false
        (typing, retry, look, line) = (true, !onlyPassword, .resting, "Type the password of this Mac")
    }

    func send(_ p: String) {
        guard !p.isEmpty, !checking, !done else { return }
        off(); wanted = false; checking = true
        let me = turn
        DispatchQueue.global(qos: .userInitiated).async {
            let right = Vault.isRight(p)
            DispatchQueue.main.async { [weak self] in
                guard let self else { return }
                self.checking = false
                // Locked or closed meanwhile.
                guard self.turn == me, !self.done else { return }
                if right == true { self.yes(); return }
                // Each time another one, so the lock shakes again.
                self.look = .no(UUID().uuidString)
                self.line = right == false ? "That isn't the password of this Mac" : "macOS couldn't check the password. Try again"
            }
        }
    }
}

// MARK: What's seen

/// A panel that takes the keys and clicks without bringing FaceNotch to the front.
private final class LockPanel: NSPanel {
    /// Above the windows of apps, their floating ones too, and below the menu bar's own level.
    static let over = NSWindow.Level(rawValue: NSWindow.Level.statusBar.rawValue - 1)
    override var canBecomeKey: Bool { true }
    override func constrainFrameRect(_ r: NSRect, to screen: NSScreen?) -> NSRect { r }

    convenience init<V: View>(level: NSWindow.Level, _ view: V) {
        self.init(contentRect: NSRect(x: 0, y: 0, width: 10, height: 10), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        isOpaque = false; backgroundColor = .clear; hasShadow = false; isReleasedWhenClosed = false; hidesOnDeactivate = false
        animationBehavior = .none; appearance = NSAppearance(named: .darkAqua)
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        self.level = level
        contentView = HostView(rootView: view)
    }
    func put(_ r: NSRect) { if frame != r { setFrame(r, display: true) } }
    /// It comes at once, and goes softly.
    func leave(fade: Bool) {
        if !fade || !isVisible || !Animation.flows { orderOut(nil); return }
        ignoresMouseEvents = true
        NSAnimationContext.runAnimationGroup({ $0.duration = 0.22; self.animator().alphaValue = 0 }, completionHandler: { self.orderOut(nil) })
    }
}

private let dark = Color(white: 0.07)

/// Over the other windows of the app.
private struct LockPlate: View {
    var body: some View {
        RoundedRectangle(cornerRadius: 10, style: .continuous).fill(dark).ignoresSafeArea()
    }
}

/// The sign, the app's name, one line, and the two ways on.
private struct LockCover: View {
    @ObservedObject var a: LockLook
    var icon: NSImage?
    @State private var password = ""
    @FocusState private var focused: Bool

    var body: some View {
        ZStack {
            RoundedRectangle(cornerRadius: 10, style: .continuous).fill(dark)
            VStack(spacing: 0) {
                FaceMark(look: a.look)
                HStack(spacing: 8) {
                    if let icon { Image(nsImage: icon).resizable().frame(width: 22, height: 22).accessibilityHidden(true) }
                    Text(a.name).font(.system(size: 20, weight: .semibold)).tracking(-0.3).lineLimit(1)
                }.padding(.top, 8)
                Text(a.line.isEmpty ? " " : a.line).font(.system(size: 13)).foregroundStyle(.white.opacity(0.62)).multilineTextAlignment(.center).lineLimit(2).padding(.top, 6)
                if a.typing {
                    SecureField("", text: $password, prompt: Text("Password").foregroundColor(.white.opacity(0.44))).textFieldStyle(.plain).font(.system(size: 14))
                        .padding(.horizontal, 14).frame(height: 40).modifier(SetupTile()).focused($focused).onSubmit(send).onAppear { focused = true }.padding(.top, 14)
                }
                VStack(spacing: 8) {
                    if a.retry { Button("Try again") { password = ""; a.want() }.buttonStyle(Primary()) }
                    HStack(spacing: 10) {
                        if a.typing { Button("Unlock", action: send).buttonStyle(Primary(main: !a.retry)).disabled(password.isEmpty || a.checking) }
                        else { Button("Use password") { a.usePassword() }.buttonStyle(Primary(main: false)) }
                        Button(a.leave) { password = ""; a.left() }.buttonStyle(Primary(main: false)).keyboardShortcut(.cancelAction)
                    }
                }.padding(.top, 18).opacity(a.look == .yes ? 0 : 1).disabled(a.look == .yes)
            }.frame(width: 290)
        }
        .foregroundStyle(.white).environment(\.colorScheme, .dark).ignoresSafeArea()
        .animation(.small, value: a.typing).animation(.small, value: a.retry)
    }
    private func send() { let p = password; password = ""; a.send(p) }
}

// MARK: In the settings

/// The locked apps, and how one more is added.
struct LockedList: View {
    /// With a ground of its own, where it doesn't lie on one.
    var framed = false
    @ObservedObject private var lock = AppLock.shared
    @State private var running: [NSRunningApplication] = []

    var body: some View {
        let inside = VStack(alignment: .leading, spacing: 9) {
            ForEach(lock.apps) { a in
                HStack(spacing: 10) {
                    if let u = NSWorkspace.shared.urlForApplication(withBundleIdentifier: a.id) { Image(nsImage: NSWorkspace.shared.icon(forFile: u.path)).resizable().frame(width: 22, height: 22).accessibilityHidden(true) }
                    Text(a.name).font(.system(size: 13.5, weight: .medium)).lineLimit(1)
                    Spacer(minLength: 0)
                    Button("Remove") { lock.remove(a) }.buttonStyle(.bordered).controlSize(.small).accessibilityLabel("Remove " + a.name)
                }
            }
            HStack(spacing: 10) {
                Menu("Add app") {
                    Section("Open now") {
                        ForEach(open, id: \.processIdentifier) { r in
                            Button(r.localizedName ?? r.bundleIdentifier ?? "") { if let id = r.bundleIdentifier { lock.add(AppLock.Item(id: id, name: r.localizedName ?? id)) } }
                        }
                    }
                }.fixedSize().disabled(!AppLock.ready)
                if !AppLock.ready { Text("Set up face unlock first").font(.system(size: 12)).foregroundStyle(Color.dim) }
            }
            Button("Choose another app") { lock.pick() }.buttonStyle(.bordered).controlSize(.small).disabled(!AppLock.ready)
            Menu("Ask again: \(lock.again.name)") {
                Picker("Ask again", selection: Binding(get: { lock.again }, set: { lock.set($0) })) {
                    ForEach(AppLock.Again.allCases) { Text($0.name).tag($0) }
                }.labelsHidden().pickerStyle(.inline)
            }.fixedSize()
            if let t = lock.trouble { Text(t).font(.system(size: 12)).foregroundStyle(MainWindow.red) }
            Text("These only open for your face or your password. It stops someone at your unlocked Mac, but it doesn't encrypt anything.")
                .font(.system(size: 11.5)).foregroundStyle(Color.dim).fixedSize(horizontal: false, vertical: true)
        }.frame(maxWidth: .infinity, alignment: .leading)
        Group {
            if framed { inside.padding(16).background(Surface.rgb(0x1E1E23), in: RoundedRectangle(cornerRadius: 18, style: .continuous)) }
            else { inside.padding(.vertical, 10) }
        }
        .animation(.small, value: lock.apps)
        .onAppear { lock.reload(); look() }
        .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didLaunchApplicationNotification).receive(on: DispatchQueue.main)) { _ in look() }
        .onReceive(NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didTerminateApplicationNotification).receive(on: DispatchQueue.main)) { _ in look() }
    }
    /// The apps that are open and aren't locked yet.
    private var open: [NSRunningApplication] {
        var seen = Set(lock.apps.map(\.id))
        seen.insert(Bundle.main.bundleIdentifier ?? "")
        return running.filter { r in r.bundleIdentifier.map { seen.insert($0).inserted } ?? false }
    }
    private func look() {
        running = NSWorkspace.shared.runningApplications.filter { $0.activationPolicy == .regular }
            .sorted { ($0.localizedName ?? "").localizedCaseInsensitiveCompare($1.localizedName ?? "") == .orderedAscending }
    }
}

/// In the window of the edition without a notch.
struct LockedAppsCard: View, Rows {
    var body: some View {
        group {
            HStack { Text("Locked apps"); Spacer() }.frame(height: 40)
            LockedList()
        }
    }
}

extension SettingsView {
    /// Under the page Face unlock.
    var lockGroups: [SettingGroup] {
        [SettingGroup("Locked apps", bare: true) {
            Setting("Locked apps", words: "app lock privacy protect cover ask again choose another app every time minutes closed") { LockedList(framed: true) }
        }]
    }
}
#endif
