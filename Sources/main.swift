import AppKit
import Combine
import ServiceManagement
import SwiftUI

final class App: NSObject, NSApplicationDelegate, NSWindowDelegate, NSMenuDelegate {
    static private(set) var shared: App!
    let notch = NotchController()
    private lazy var unlocker = Unlocker()
    private var item: NSStatusItem?, window: NSWindow?, setup: Setup?
    /// Waits until what's new was read.

    /// The question whether to move to Applications, while it's open.
    private var moving: NSAlert?

    func applicationDidFinishLaunching(_ n: Notification) {
        Launch.mark("app")
        App.shared = self
        if moveToApplications() { return }
        leaveOldPlace()
        // Two at once would type the password twice.
        let mine = NSRunningApplication.runningApplications(withBundleIdentifier: Bundle.main.bundleIdentifier ?? "").filter { $0 != .current }
        let updated = CommandLine.arguments.contains("--updated")
        if !updated, !CommandLine.arguments.contains("--again"), !CommandLine.arguments.contains("--quiet"), let other = mine.first {
            if other.isFinishedLaunching, other.bundleURL?.path == Bundle.main.bundlePath { other.activate(); NSApp.terminate(nil); return }
            // One that never got past its first question, or a copy that lies somewhere else, makes way. Up to version 1.4
            // that question could be hidden, and then no other copy started until the Mac was restarted.
            Self.end(mine)
        }
        Launch.mark("checks")
        notch.state.openSettings = { [weak self] in self?.notch.close(); if let s = self { if Prefs.setUp, Edition.notch, s.window == nil { SettingsWindow.shared.open(Edition.face ? .face : .about) } else { s.openWindow() } } }
        notch.state.changed = { [weak self] in self?.changed() }
        let w = SettingsWindow.shared
        w.state = notch.state; w.closed = { [weak self] in self?.rest() }
        w.show = { [weak self] p in self?.notch.toggle(p) }; w.walk = { [weak self] l in self?.notch.walk(l) }; w.update = { [weak self] in self?.update() }
        notch.appear()
        Launch.mark("notch made")
        // The notch is there first. What the keychain and the Secure Enclave have to do for the rest comes after.
        // It has the main thread to itself until it has come down.
        DispatchQueue.main.asyncAfter(deadline: .now() + (Edition.notch && !Typist.isLocked ? 0.45 : 0)) { [self] in follow(updated) }
    }
    private func follow(_ updated: Bool) {
        makeMenu()
        Launch.mark("menu")
        Vault.shared.load(explain: Self.explain)
        Launch.mark("keychain")
        if !Edition.face, Leftovers.remove() { Log.add("Took away what face unlock had kept"); DispatchQueue.global(qos: .utility).async { Leftovers.returnPermissions(); Prefs.askedTyping = false } }
        notch.start()
        Launch.mark("rest of notch")
        Memory.sweep(after: 15)
        notch.state.faceReady = Edition.face && Unlocker.missing == nil
        unlocker.onLook = { [weak self] l in self?.notch.show(l) }
        // Also when face unlock is off, the notch has to know that the screen is locked.
        let c = DistributedNotificationCenter.default()
        c.addObserver(forName: .init("com.apple.screenIsLocked"), object: nil, queue: .main) { [weak self] _ in if let s = self { s.notch.show(s.unlocker.look) } }
        c.addObserver(forName: .init("com.apple.screenIsUnlocked"), object: nil, queue: .main) { [weak self] _ in
            DispatchQueue.main.asyncAfter(deadline: .now() + 1) { if let s = self { s.notch.show(s.unlocker.look) } }
        }
        if Edition.face { unlocker.start() }
        Updates.shared.offer = { [weak self] in if Edition.notch { self?.notch.offer() } else { self?.offerWindow() } }
        Updates.shared.failed = { [weak self] w in if Edition.notch { self?.notch.failed(w) } }
        Updates.shared.start()
        if Variant.had(setUp: Prefs.setUp, toured: Prefs.toured, known: Prefs.known, updated: updated, now: Updates.mine) { Prefs.picked = true }
        let before = Lesson.before(Updates.mine, known: Prefs.known, used: Prefs.setUp && (Prefs.toured || !Edition.notch))
        Prefs.known = Updates.mine
        if let before { Prefs.since = before; Prefs.toured = true }
        if before != nil, !notch.state.news.isEmpty { DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { [weak self] in self?.tellNews() } }
        else if updated { DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { [weak self] in self?.notch.state.did("Now version \(Updates.mine)") } }
        // Only in the edition where the AI parts can be switched on and off.
        notch.state.agents.switched = { [weak self] in
            guard let self else { return }
            let s = self.notch.state
            if !Edition.ai, s.page.tab == .claude { s.page = .home }
            withAnimation(.open) { s.objectWillChange.send() }
            self.notch.tools.letters(); self.fillMenu()
        }
        if Edition.notch { notch.tools.shortcuts(); notch.state.mixer.start(); DeskKeeper.shared.start(notch.state.music); Wallpaper.shared.start(); Backdrop.shared.start(); widgets(); Moving.shared.start() }
        DockKeeper.shared.start(notch.state)
        if Edition.notch { offers() }
        Visitors.shared.tidy()
        Launch.mark("everything")
        if CommandLine.arguments.contains("--memory") { Memory.walk(notch) }
        DispatchQueue.main.asyncAfter(deadline: .now() + 1) { Launch.done() }
        Permits.shared.changed = { [weak self] in self?.changed() }
        if let back = Permits.shared.comeBack() { permits(back) }
        else if !Prefs.setUp || CommandLine.arguments.contains("--again") { openWindow() } else if Edition.notch, !Prefs.toured { showAround() }
    }

    private var dock: AnyCancellable?
    /// The widgets, which get out of the way of our dock.
    private func widgets() {
        let k = WidgetKeeper.shared
        k.connect(notch.state)
        k.open = { [weak self] p, part in
            if let part { self?.notch.state.timerPart = part }
            self?.notch.toggle(p)
        }
        dock = DockKeeper.shared.$book.sink { b in
            let deep = b.on && !b.hides ? 92 * CGFloat(b.size) / 100 : 0
            k.margins = NSEdgeInsets(top: 0, left: b.edge == 1 ? deep : 0, bottom: b.edge == 0 ? deep : 0, right: b.edge == 2 ? deep : 0)
        }
        k.start()
    }
    /// What the settings show that lives in other files, and what belongs to a look.
    private func offers() {
        SettingsWindow.offer(notch.state)
        Permits.shared.showSettings = { SettingsWindow.shared.open(.general) }
    }

    func applicationShouldHandleReopen(_ a: NSApplication, hasVisibleWindows: Bool) -> Bool {
        if moving != nil { askToMove() } else if Updates.shared.part == nil, Self.replaced { App.restart(with: "--updated") } else { open() }
        return true
    }
    /// A newer version was put where this one lies while this one still runs, so opening it only reaches the old one.
    private static var replaced: Bool {
        let v = NSDictionary(contentsOf: Bundle.main.bundleURL.appendingPathComponent("Contents/Info.plist"))?["CFBundleShortVersionString"] as? String
        return v.map { Release.newer($0, than: Updates.mine) } ?? false
    }
    func applicationWillTerminate(_ n: Notification) { DockKeeper.shared.stop(); VoiceNotes.shared.stop(); notch.state.watch.leaveBanners(); notch.state.note.save(); notch.state.music.stop(); Log.finish() }
    /// A recording isn't lost by quitting.
    func applicationShouldTerminate(_ a: NSApplication) -> NSApplication.TerminateReply {
        let r = notch.state.recorder
        guard r.state != .no else { return .terminateNow }
        MainActor.assumeIsolated { r.stop() }
        var left = 60
        let wait = Timer(timeInterval: 0.1, repeats: true) { t in left -= 1; if r.state == .no || left == 0 { t.invalidate(); a.reply(toApplicationShouldTerminate: true) } }
        RunLoop.main.add(wait, forMode: .common); RunLoop.main.add(wait, forMode: .modalPanel)
        return .terminateLater
    }

    private func makeMenu() {
        // Without a menu, Command-V and Command-Q wouldn't work in the window.
        let main = NSMenu(), a = NSMenuItem(), e = NSMenuItem(), app = NSMenu(), edit = NSMenu(title: "Edit")
        if Edition.notch { app.addItem(withTitle: "Settings\u{2026}", action: #selector(settings), keyEquivalent: ",").target = self }
        app.addItem(withTitle: "Close", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
        app.addItem(withTitle: "Quit FaceNotch", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        edit.addItem(withTitle: "Cut", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
        edit.addItem(withTitle: "Copy", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
        edit.addItem(withTitle: "Paste", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: "Select All", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        a.submenu = app; e.submenu = edit; main.addItem(a); main.addItem(e)
        NSApp.mainMenu = main

        // A new icon goes to the left end of the bar, which on a full bar is behind the camera. This one starts at the right end, beside the clock.
        let place = "NSStatusItem Preferred Position FaceNotch"
        if UserDefaults.standard.object(forKey: place) == nil { UserDefaults.standard.set(1, forKey: place) }
        let i = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        i.autosaveName = "FaceNotch"
        i.button?.image = Self.mark(); i.button?.toolTip = "FaceNotch"
        i.menu = NSMenu(); i.menu?.delegate = self
        item = i
        showIcon(); fillMenu()
    }

    /// Before macOS asks for the password because this copy of the app is new.
    private static func explain() -> Bool {
        // Nothing here is worth a password in the edition with only the notch.
        if !Edition.face { return false }
        let a = NSAlert()
        a.messageText = "macOS will ask for your password"
        a.informativeText = "This copy of FaceNotch is new on your Mac, so macOS checks that it may open your saved face and password. Type your Mac password in the next window and click Allow. This happens once after every update."
        a.addButton(withTitle: "Continue"); a.addButton(withTitle: "Set up again instead")
        NSApp.activate(ignoringOtherApps: true)
        if a.runModal() == .alertFirstButtonReturn { return true }
        // What was encrypted with the old key is of no use any more.
        Visitors.shared.deleteAll(); AskState.shared.removeKey(); Prefs.setUp = false
        return false
    }

    /// The notch with its dot, in the menu bar's own color.
    static func mark(_ side: CGFloat = 18) -> NSImage {
        let i = NSImage(size: NSSize(width: side, height: side), flipped: true) { _ in
            let u = side / 18
            NSColor.black.setFill()
            let p = NSBezierPath()
            func at(_ x: CGFloat, _ y: CGFloat) -> NSPoint { NSPoint(x: (x + 0.5) * u, y: (y + 3.5) * u) }
            p.move(to: at(0, 0))
            p.curve(to: at(2.2, 2.2), controlPoint1: at(1.2, 0), controlPoint2: at(2.2, 1))
            p.line(to: at(2.2, 6))
            p.curve(to: at(7, 10.8), controlPoint1: at(2.2, 9), controlPoint2: at(4, 10.8))
            p.line(to: at(10, 10.8))
            p.curve(to: at(14.8, 6), controlPoint1: at(13, 10.8), controlPoint2: at(14.8, 9))
            p.line(to: at(14.8, 2.2))
            p.curve(to: at(17, 0), controlPoint1: at(14.8, 1), controlPoint2: at(15.8, 0))
            p.close()
            p.fill()
            // The dot is a hole in it.
            NSGraphicsContext.current?.compositingOperation = .destinationOut
            NSBezierPath(ovalIn: NSRect(x: 7.4 * u, y: 6.6 * u, width: 3.2 * u, height: 3.2 * u)).fill()
            return true
        }
        i.isTemplate = true; i.accessibilityDescription = "FaceNotch"
        return i
    }

    /// What's ticked and what's possible changes, so it's made anew each time it opens.
    func menuNeedsUpdate(_ m: NSMenu) { if m === item?.menu { fillMenu() } }
    /// The same as by the clock on Windows, in the same order.
    private func fillMenu() {
        guard let m = item?.menu else { return }
        m.removeAllItems(); m.autoenablesItems = false
        func add(_ t: String, _ s: Selector, _ key: String = "", to: NSMenu? = nil, tag: Int = 0, on: Bool = false, off: Bool = false) {
            let x = NSMenuItem(title: t, action: s, keyEquivalent: key)
            x.keyEquivalentModifierMask = [.control, .option]; x.target = self; x.tag = tag; x.state = on ? .on : .off; x.isEnabled = !off
            (to ?? m).addItem(x)
        }
        func more(_ t: String, _ names: [String], _ now: Int, _ s: Selector) {
            let x = NSMenuItem(title: t, action: nil, keyEquivalent: ""), sub = NSMenu(title: t)
            sub.autoenablesItems = false
            for (i, n) in names.enumerated() { add(n, s, to: sub, tag: i, on: i == now) }
            x.submenu = sub; m.addItem(x)
        }
        add("FaceNotch \(Updates.named)", #selector(open), off: true); m.addItem(.separator())
        if Edition.notch {
            let s = notch.state
            add("Open the notch", #selector(openNotch), Prefs.openKeys ? "n" : "")
            if s.tabs.contains(.search) { add(Edition.ai && Prefs.quickAsk ? "Search or ask Claude" : "Search", #selector(search), Prefs.openKeys ? "k" : "") }
            if s.has(.copies) { add("What I copied", #selector(copies), Prefs.copyKeys ? "v" : "") }
            if Spoken.enabled { add("Say a command", #selector(speak), Spoken.keyCode == nil ? "" : Spoken.keys == 1 ? "s" : "/"); m.items.last?.keyEquivalentModifierMask = Spoken.keys == 1 ? [.control, .option, .shift] : [.control] }
            add(s.hidden ? "Bring the notch back" : "Tuck the notch away", #selector(hideNotch), Prefs.openKeys ? "h" : ""); m.addItem(.separator())
            add("Copy text from the screen", #selector(grab), Prefs.wordKeys ? "t" : ""); add("Pick a color", #selector(pick), Prefs.colorKeys ? "c" : "")
            add(s.taping ? "Stop recording" : "Record the screen", #selector(record), Prefs.tapeKeys ? "r" : "")
            add("Widgets", #selector(desktop)); m.addItem(.separator())
            add("Settings", #selector(settings))
        }
        if Edition.face { add("Face unlock\u{2026}", #selector(open)); add("Lock Mac", #selector(lock)) } else { add("Open FaceNotch\u{2026}", #selector(open)) }
        if Prefs.setUp { add("Walkthrough", #selector(walkthrough)) }
        if Edition.notch {
            more("Screen", ["Main screen", "Second screen", "All screens", "The one with the pointer"], Prefs.screen, #selector(screen(_:)))
            more("Place", ["Middle", "Left", "Right"], Modes.shared.style.spot, #selector(place(_:)))
        }
        add("Open when I sign in", #selector(signIn), on: SMAppService.mainApp.status == .enabled)
        add(Updates.shared.found.map { "Update to \($0.version)" } ?? "Look for updates", #selector(update), off: Updates.shared.part != nil); m.addItem(.separator())
        add("Restart", #selector(again)); add("Quit", #selector(quit))
    }
    @objc private func desktop() { SettingsWindow.shared.open(.widgets) }
    @objc private func screen(_ i: NSMenuItem) { Prefs.screen = i.tag; changed(); SettingsWindow.shared.model.touch() }
    @objc private func place(_ i: NSMenuItem) { Modes.shared.style.spot = i.tag; changed() }
    @objc private func again() { App.restart(with: "--quiet") }
    @objc private func walkthrough() {
        if Edition.notch { notch.walk(Lesson.all(notch.state.tabs)) } else { open(); setup?.tour(Lesson.all([])) }
    }
    @objc private func signIn() {
        let s = SMAppService.mainApp
        do { if s.status == .enabled { try s.unregister() } else { try s.register() } } catch { SMAppService.openSystemSettingsLoginItems() }
        SettingsWindow.shared.model.touch()
    }
    /// Without a notch, the window shows it: at most once a day, and never over a full-screen app or the lock screen.
    private func offerWindow() {
        guard Updates.shared.found != nil, Date().timeIntervalSince(Prefs.offered) > 86_400 else { return }
        if Typist.isLocked || NSApp.currentSystemPresentationOptions.contains(.fullScreen) { DispatchQueue.main.asyncAfter(deadline: .now() + 60) { [weak self] in self?.offerWindow() }; return }
        Prefs.offered = Date(); open()
    }
    @objc private func update() {
        let u = Updates.shared
        if u.found != nil { if Edition.notch { notch.offer(asked: true) } else { open() }; u.go(); return }
        u.look { [weak self] ok in
            guard let self, !ok || u.found == nil else { return }
            let t = ok ? "You have the newest version" : "Can't reach GitHub"
            if Edition.notch { self.notch.state.did(t, bad: !ok) } else { self.open(); self.setup?.tell(note: t, !ok) }
        }
    }

    /// Up to version 1.1 the app was called Face Unlock. A copy under that name makes way for this one, which finds everything it kept.
    private func leaveOldPlace() {
        let files = FileManager.default, me = Bundle.main.bundleIdentifier
        for folder in ["/Applications", NSHomeDirectory() + "/Applications"] {
            let old = URL(fileURLWithPath: folder + "/Face Unlock.app")
            guard files.fileExists(atPath: old.path), me != nil, Bundle(url: old)?.bundleIdentifier == me, old.path != Bundle.main.bundlePath else { continue }
            let running = NSRunningApplication.runningApplications(withBundleIdentifier: me!).filter { $0 != .current && $0.bundleURL?.path == old.path }
            running.forEach { $0.terminate() }
            let end = Date().addingTimeInterval(8)
            while Date() < end, running.contains(where: { !$0.isTerminated }) { RunLoop.main.run(until: Date().addingTimeInterval(0.1)) }
            let login = Prefs.setUp && SMAppService.mainApp.status != .notRegistered
            do { try files.trashItem(at: old, resultingItemURL: nil) } catch { Log.add("Couldn't remove the app's old copy") }
            // What opens at sign-in has to be the new copy.
            if login { try? SMAppService.mainApp.register() }
        }
    }

    /// macOS runs a downloaded app from a hidden copy that changes its place every time, and a permission given to that
    /// is lost. So the first time it's opened, it puts itself where apps belong and goes on from there.
    /// The question stays open beside everything else: while an app waits for an answer inside its start, macOS counts it
    /// as not started, and whoever opens it again is told that it isn't running.
    private func moveToApplications() -> Bool {
        let here = Bundle.main.bundleURL
        if here.path.hasPrefix("/Applications/") || here.path.hasPrefix(NSHomeDirectory() + "/Applications/") { return false }
        let a = NSAlert()
        a.messageText = "Move FaceNotch to Applications?"; a.informativeText = Edition.face ? "It needs a fixed place to be able to unlock your Mac." : "It needs a fixed place, so macOS remembers what you allow."
        a.addButton(withTitle: "Move and open").action = #selector(moveNow); a.addButton(withTitle: "Quit").action = #selector(quit)
        for b in a.buttons { b.target = self }
        a.layout()
        // System Settings is still in front after Open Anyway, and would hide the question.
        a.window.level = .floating; a.window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        a.window.center(); moving = a
        askToMove()
        return true
    }
    /// Quits other copies. One that hangs in a question doesn't hear that, and has nothing to lose.
    private static func end(_ all: [NSRunningApplication]) {
        all.forEach { $0.terminate() }
        let end = Date().addingTimeInterval(all.contains(where: \.isFinishedLaunching) ? 8 : 2)
        while Date() < end, all.contains(where: { !$0.isTerminated }) { RunLoop.main.run(until: Date().addingTimeInterval(0.1)) }
        all.filter { !$0.isTerminated }.forEach { $0.forceTerminate() }
    }
    private func askToMove() {
        NSApp.setActivationPolicy(.regular); NSApp.activate(ignoringOtherApps: true)
        moving?.window.orderFrontRegardless(); moving?.window.makeKey()
    }
    @objc private func moveNow() {
        moving?.window.orderOut(nil)
        let here = Bundle.main.bundleURL, files = FileManager.default, there = URL(fileURLWithPath: "/Applications/FaceNotch.app")
        do {
            Self.end(NSRunningApplication.runningApplications(withBundleIdentifier: Bundle.main.bundleIdentifier ?? "").filter { $0 != .current })
            // The copy is made first, so the one that's there stays when copying fails half way.
            let work = try files.url(for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: there.deletingLastPathComponent(), create: true)
            defer { try? files.removeItem(at: work) }
            let new = work.appendingPathComponent("FaceNotch.app")
            try files.copyItem(at: here, to: new)
            var old: NSURL?
            if files.fileExists(atPath: there.path) { try files.trashItem(at: there, resultingItemURL: &old) }
            do { try files.moveItem(at: new, to: there) } catch { if let old { try? files.moveItem(at: old as URL, to: there) }; throw error }
            // The person has already allowed it to open. With the mark of a download it would be hidden away again.
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/xattr"); p.arguments = ["-cr", there.path]
            try p.run(); p.waitUntilExit()
            App.restart(there, failed: Self.stuck)
        } catch {
            let b = NSAlert()
            b.messageText = "That didn't work"; b.informativeText = "Drag FaceNotch into Applications yourself and open it there.\n\n\(error.localizedDescription)"
            b.window.level = .floating; b.runModal(); NSApp.terminate(nil)
        }
    }
    /// The copy in Applications didn't start. Without a word it would look as if nothing happened.
    private static func stuck(_ e: Error) {
        let b = NSAlert()
        b.messageText = "FaceNotch is in Applications now"
        b.informativeText = "macOS didn't open it by itself. Open it there. If macOS stops it, go to System Settings > Privacy & Security and click Open Anyway once more.\n\n\(e.localizedDescription)"
        b.addButton(withTitle: "Show it")
        NSApp.activate(ignoringOtherApps: true); b.window.level = .floating; b.runModal()
        NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: "/Applications/FaceNotch.app")])
        NSApp.terminate(nil)
    }

    @objc func lock() { Unlocker.lockNow() }
    @objc func record() { MainActor.assumeIsolated { notch.tools.record() } }
    @objc func grab() { MainActor.assumeIsolated { notch.tools.grab() } }
    @objc func pick() { MainActor.assumeIsolated { notch.tools.pick() } }
    @objc func ask() { notch.askClaude() }
    @objc func openNotch() { notch.toggle(nil) }
    @objc func search() { notch.toggle(.search) }
    @objc func copies() { notch.toggle(.copies) }
    @objc func speak() { Spoken.shared.toggle() }
    @objc func hideNotch() { notch.hide() }
    /// Everything this edition can do, once after the setup.
    private func showAround() {
        Prefs.toured = true
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.7) { [weak self] in
            guard let s = self else { return }
            s.window?.close(); s.notch.walk(Lesson.all(s.notch.state.tabs))
        }
    }
    private func tellNews() { if Edition.notch { notch.news() } else { open(); withAnimation(.open) { setup?.updated = true } } }
    /// The page of permissions, where it was before the app had to start again.
    private func permits(_ p: Permits.Place) {
        if p == .settings, let show = Permits.shared.showSettings { return show() }
        openWindow(); setup?.permits(p)
    }
    /// Some setting is different now.
    private func changed() {
        withAnimation(.open) { notch.state.faceReady = Edition.face && Unlocker.missing == nil }
        showIcon(); fillMenu(); notch.put()
        if Edition.notch { notch.state.copies.start(); notch.readers(); notch.tools.letters() }
    }
    @objc func settings() { notch.state.settings() }
    /// The icon in the menu bar can go. Opening the app again brings its window.
    func showIcon() { item?.isVisible = Prefs.menuIcon || !Edition.notch }
    @objc func quit() { NSApp.terminate(nil) }

    /// Once it's set up, everything is in the settings. The window of the setup is for the first time, and for the edition without a notch.
    @objc func open() { if Prefs.setUp, Edition.notch, window == nil { SettingsWindow.shared.open() } else { openWindow() } }
    private func openWindow() {
        if window == nil {
            let s = Setup()
            s.changed = { [weak self] in self?.changed() }
            s.settings = { [weak self] in self?.settings() }
            s.walk = { [weak self] in self?.showAround() }
            s.say = { [weak self, weak s] t, bad in if Edition.notch { self?.notch.state.did(t, bad: bad) } else { s?.tell(note: t, bad) } }
            // The first setup is a panel out of the notch, afterwards it's an ordinary window.
            let w: NSWindow = Prefs.setUp ? plainWindow(s) : SetupPanel(s)
            w.delegate = self
            s.resize = { [weak self] z in self?.fit(z) }; s.close = { [weak w] in w?.close() }
            (window, setup) = (w, s)
        }
        // With a window it's an ordinary app in the Dock, without one it only lives in the notch.
        NSApp.setActivationPolicy(.regular)
        NSApp.activate(ignoringOtherApps: true)
        // After Open Anyway macOS keeps System Settings in front, and the window has to be seen.
        window?.makeKeyAndOrderFront(nil); window?.orderFrontRegardless()
    }

    private func plainWindow(_ s: Setup) -> NSWindow {
        let w = NSWindow(contentRect: NSRect(origin: .zero, size: Setup.size(s.step)), styleMask: [.titled, .closable, .miniaturizable, .fullSizeContentView], backing: .buffered, defer: false)
        w.titlebarAppearsTransparent = true; w.titleVisibility = .hidden; w.title = "FaceNotch"; w.isMovableByWindowBackground = true
        w.backgroundColor = .black; w.appearance = NSAppearance(named: .darkAqua); w.isReleasedWhenClosed = false
        let v = NSHostingView(rootView: MainWindow(s: s)); v.sizingOptions = []
        w.contentView = v; w.center()
        return w
    }
    /// The window grows and shrinks around its middle, and stays on its screen.
    private func fit(_ z: CGSize) {
        if let p = window as? SetupPanel {
            // Without a notch the window stays open after the setup, and has to be an ordinary one then: one that can be closed and moved.
            guard !Edition.notch, let s = setup, [.main, .tour, .visitors].contains(s.step) else { return p.fit(z) }
            let w = plainWindow(s); w.delegate = self; s.close = { [weak w] in w?.close() }
            p.delegate = nil; window = w
            w.makeKeyAndOrderFront(nil)
            DispatchQueue.main.async { p.close() }
            return
        }
        guard let w = window, abs(w.frame.width - z.width) > 0.5 || abs(w.frame.height - z.height) > 0.5 else { return }
        let f = w.frame, s = w.screen?.visibleFrame ?? f
        let x = max(s.minX, min(s.maxX - z.width, f.midX - z.width / 2)), y = max(s.minY, min(s.maxY - z.height, f.midY - z.height / 2))
        let to = NSRect(x: x, y: y, width: z.width, height: z.height)
        if !w.isVisible || NSWorkspace.shared.accessibilityDisplayShouldReduceMotion { w.setFrame(to, display: true); return }
        NSAnimationContext.runAnimationGroup { $0.duration = 0.34; $0.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut); w.animator().setFrame(to, display: true) }
    }

    func windowWillClose(_ n: Notification) {
        setup?.closed(); window = nil; setup = nil
        rest()
    }
    /// Without any window it's not in the Dock.
    private func rest() { if window == nil, !SettingsWindow.shared.isOpen { NSApp.setActivationPolicy(.accessory) } }

    static func restart(_ app: URL = Bundle.main.bundleURL, with why: String = "--again", failed: ((Error) -> Void)? = nil) {
        let c = NSWorkspace.OpenConfiguration()
        c.createsNewApplicationInstance = true; c.arguments = [why]
        NSWorkspace.shared.openApplication(at: app, configuration: c) { _, e in
            DispatchQueue.main.async {
                guard let e else { NSApp.terminate(nil); return }
                // This one stays, rather than being gone without a word.
                if let failed { failed(e) } else { Log.add("Didn't start again: \(e.localizedDescription)") }
            }
        }
    }
}

Launch.mark("main")
// Started by Claude Code, for a moment and without anything to see.
if CommandLine.arguments.dropFirst().first == Claude.flag { Claude.hook(); exit(0) }
if CommandLine.arguments.dropFirst().first == Claude.statusFlag { Claude.status(); exit(0) }
// Started by the app itself while our dock is on: puts Apple's Dock back when the app is gone.
if CommandLine.arguments.dropFirst().first == AppleDock.flag { AppleDock.watch() }
// Started by the app itself, to hear what macOS allows it now.
if CommandLine.arguments.dropFirst().first == Permit.flag { exit(Permit.report()) }
Prefs.start()
if let n = DockChecks.asked() { exit(n) }
if CommandLine.arguments.contains("--test") { exit(SelfTest.run()) }
let app = NSApplication.shared
if CommandLine.arguments.contains("--icon") { MainActor.assumeIsolated { Icon.write() } }
if CommandLine.arguments.contains("--cover") { MainActor.assumeIsolated { Icon.cover() } }
if CommandLine.arguments.contains("--speed") { Speed.start() }
if CommandLine.arguments.contains("--shots") { Shots.start() } else {
    let delegate = App()
    Launch.mark("parts")
    app.delegate = delegate
    app.setActivationPolicy(.accessory)
    withExtendedLifetime(delegate) { app.run() }
}
