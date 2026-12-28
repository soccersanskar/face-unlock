import AppKit
import Combine
import CoreAudio
import SwiftUI

/// Discord as the notch sees it: whether it's running, its own shortcuts for everyone, and the voice call for who connected it.
final class DiscordCall: ObservableObject {
    static let shared = DiscordCall()
    /// How far connecting it is.
    enum Step { case none, steps, asking }

    /// It's running, and the settings want it here.
    @Published private(set) var here = false
    /// It's on this Mac, running or not.
    @Published private(set) var found = false
    /// It was opened from here and isn't there yet.
    @Published private(set) var opening = false
    /// Whether it has a row of its own in the controls.
    var row: Bool { here || found }
    /// It uses the microphone, so there is a call. Known without connecting anything.
    @Published private(set) var talks = false
    /// A call is on. Its buttons are on the home page then, and there's a bubble beside the closed notch.
    var inCall: Bool { here && (linked && now != nil ? now?.room != nil : talks) }
    /// The person has connected their own app, so there is more than the two buttons.
    @Published private(set) var linked = false
    @Published private(set) var step = Step.none
    @Published private(set) var trouble: String?
    /// The voice call, for as long as Discord tells about it.
    @Published private(set) var now: VoiceNow?
    /// Who of them is shown.
    @Published private(set) var people: [Talker] = []
    /// Pictures of people, by the address they came from.
    @Published private(set) var faces: [String: NSImage] = [:]
    /// Something that changes how large the notch is. Someone talking doesn't.
    let resized = ObservableObjectPublisher()

    var did: (String, Bool) -> Void = { _, _ in }, close: () -> Void = {}, show: (Pop) -> Void = { _ in }, gone: () -> Void = {}
    /// A call has begun or ended.
    var turned: () -> Void = {}
    /// Gives the notch the keyboard, or gives it back. Says whether that worked.
    var keyboard: (Bool) -> Bool = { _ in false }

    private static let names = ["com.hnc.Discord", "com.hnc.DiscordPTB", "com.hnc.DiscordCanary"]
    private static var file: URL { Store.folder.appendingPathComponent("discord.dat") }
    private var link: Discord?, seats = Seats(), missed = 0, again: DispatchWorkItem?, lookout: Timer?, pressed = 0, ears: [NSObjectProtocol] = [], looked = false, wanted: Set<String> = []

    func start() {
        guard ears.isEmpty else { return }
        let c = NSWorkspace.shared.notificationCenter
        for n in [NSWorkspace.didLaunchApplicationNotification, NSWorkspace.didTerminateApplicationNotification] {
            ears.append(c.addObserver(forName: n, object: nil, queue: .main) { [weak self] n in
                guard let a = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication, Self.names.contains(a.bundleIdentifier ?? "") else { return }
                self?.look()
            })
        }
        look()
    }
    /// After something changed: Discord itself, or the switch in the settings.
    /// For the pictures there is no Discord to look for.
    private var acting = false
    func look() {
        guard !acting else { return }
        let runs = Prefs.discord && NSWorkspace.shared.runningApplications.contains { Self.names.contains($0.bundleIdentifier ?? "") && !$0.isTerminated }
        let kept = FileManager.default.fileExists(atPath: Self.file.path)
        if runs != here { missed = 0; again?.cancel() }
        let there = Prefs.discord && (runs || Self.place != nil)
        if runs != here || kept != linked || there != found { change { here = runs; linked = kept; found = there; if runs { opening = false } } }
        if !Prefs.discord { cancel() }
        // The page has nothing to offer without it. While it's being connected it stays, because Discord may start again.
        if !there, step == .none { gone() }
        hear(runs)
        if runs, kept { if link == nil { connect() } } else if step != .asking { drop() }
    }
    private static var place: URL? { names.lazy.compactMap { NSWorkspace.shared.urlForApplication(withBundleIdentifier: $0) }.first }

    func open() {
        guard let u = Self.place else { return look() }
        change { opening = true }
        NSWorkspace.shared.openApplication(at: u, configuration: NSWorkspace.OpenConfiguration()) { [weak self] _, wrong in
            DispatchQueue.main.async {
                guard let self else { return }
                if wrong != nil { self.change { self.opening = false }; self.did("Discord didn't open", true) } else { self.look() }
            }
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 30) { [weak self] in if let self, self.opening { self.change { self.opening = false } } }
    }
    private func change(_ what: () -> Void) {
        let was = inCall
        resized.send(); withAnimation(.open, what)
        if inCall != was { turned() }
    }

    // MARK: Whether a call is on

    private var ear: Timer?, sense = CallSense(), listening = false
    private static let aside = DispatchQueue(label: "discord.call", qos: .utility)
    /// Looks every second while Discord runs. Which app uses the microphone is known since macOS 14.4.
    private func hear(_ on: Bool) {
        guard #available(macOS 14.4, *), on else { ear?.invalidate(); ear = nil; sense = CallSense(); if talks { change { talks = false } }; return }
        guard ear == nil else { return }
        let t = Timer(timeInterval: 1, repeats: true) { [weak self] _ in
            guard let self, !listening else { return }
            listening = true
            Self.aside.async {
                var records = false, plays = false
                for o in Sound.list(Sound.system, kAudioHardwarePropertyProcessObjectList) where Sound.text(o, kAudioProcessPropertyBundleID)?.hasPrefix("com.hnc.Discord") == true {
                    records = records || Sound.get(o, kAudioProcessPropertyIsRunningInput, UInt32(0)) ?? 0 != 0
                    plays = plays || Sound.get(o, kAudioProcessPropertyIsRunningOutput, UInt32(0)) ?? 0 != 0
                }
                DispatchQueue.main.async { [weak self] in
                    guard let self else { return }
                    listening = false
                    // It may have quit in the meantime.
                    guard ear != nil else { return }
                    let now = sense.look(records: records, plays: plays)
                    if now != talks { change { self.talks = now } }
                }
            }
        }
        t.tolerance = 0.3
        RunLoop.main.add(t, forMode: .common); ear = t
    }

    // MARK: The connection

    private var pass: DiscordPass? {
        get { (try? Data(contentsOf: Self.file)).flatMap { try? Vault.shared.unseal($0) }.flatMap { try? JSONDecoder().decode(DiscordPass.self, from: $0) } }
        set {
            guard let newValue else { try? FileManager.default.removeItem(at: Self.file); return }
            // Kept like the API key. Saving the faces, even none, makes the key for it.
            let v = Vault.shared
            if (try? v.seal(Data())) ?? nil == nil { try? v.setFaces(v.faces) }
            if let d = try? JSONEncoder().encode(newValue), let s = try? v.seal(d) { try? s.write(to: Self.file, options: .atomic) }
        }
    }
    /// With an app's number Discord asks the person first. Without one it's what was kept.
    private func connect(first app: String? = nil) {
        drop()
        let p = app == nil ? pass : nil
        guard let id = app ?? p?.app else {
            // After starting over, nothing can open it any more.
            pass = nil; return change { linked = false }
        }
        let l = Discord()
        link = l
        l.told = { [weak self] n in self?.heard(n) }
        // Stopped, it says nothing any more. So an answer that was still on its way can't bring back what was disconnected.
        l.keep = { [weak self] p in self?.pass = p }
        l.ready = { [weak self] in
            guard let self else { return }
            missed = 0
            change { self.linked = true; self.step = .none; self.trouble = nil }
            if app != nil { stopWaiting(); did("Discord is connected", false) }
        }
        l.ended = { [weak self] w in self?.ended(w, first: app != nil) }
        l.start(id, p)
    }
    private func drop() { link?.stop(); link = nil; again?.cancel(); if now != nil { change { now = nil; people = [] } }; seats = Seats() }

    private func ended(_ w: Discord.Wrong, first: Bool) {
        drop()
        if first, step == .asking {
            change { step = .steps; trouble = w == .lost ? "Discord closed. Copy the ID again" : w.words }
            waitForID(); did(w == .lost ? "Discord closed. Copy the ID again" : w.words, true)
        } else if w.final {
            // Trying the same again wouldn't help. The page says why, and offers to connect again.
            pass = nil; change { linked = false; trouble = w.words }
        } else {
            let t = DispatchWorkItem { [weak self] in self?.look() }
            again = t; DispatchQueue.main.asyncAfter(deadline: .now() + min(120, 3 * pow(2, Double(min(6, missed)))), execute: t); missed += 1
        }
    }
    private func heard(_ n: VoiceNow) {
        let same = (n.room == nil) == (now?.room == nil) && now != nil
        let was = inCall
        if !same { resized.send() }
        withAnimation(same ? .small : .open) { now = n; people = seats.take(n.room?.people ?? []) }
        findFaces()
        if inCall != was { turned() }
    }

    // MARK: Connecting it the first time

    func begin() { change { step = .steps; trouble = nil }; waitForID() }
    func site() {
        NSWorkspace.shared.open(Discord.appsPage); close(); waitForID()
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.9) { [weak self] in self?.show(Pop(symbol: "headphones", left: "Copy the Client ID when you're done", right: "Open the notch to see the steps", kind: .card, page: .discord, pressing: true)) }
    }
    func cancel() { guard step != .none else { return }; stopWaiting(); drop(); change { step = .none; trouble = nil } }
    func forget() { stopWaiting(); drop(); pass = nil; change { step = .none; trouble = nil; linked = false } }

    /// Takes the ID as soon as it's copied.
    private func waitForID() {
        stopWaiting()
        let b = NSPasteboard.general, end = Date().addingTimeInterval(900)
        var seen = b.changeCount
        lookout = Timer.scheduledTimer(withTimeInterval: 0.6, repeats: true) { [weak self] t in
            guard let self, step == .steps, Date() < end else { t.invalidate(); return }
            guard b.changeCount != seen else { return }
            seen = b.changeCount
            guard let id = b.string(forType: .string).flatMap(Discord.app) else { return }
            t.invalidate()
            change { self.step = .asking; self.trouble = nil }
            connect(first: id)
            show(Pop(symbol: "headphones", left: "Now say yes in Discord", right: "It asks in its own window", kind: .card, page: .discord, pressing: true))
        }
        lookout?.tolerance = 0.2
    }
    private func stopWaiting() { lookout?.invalidate(); lookout = nil }

    // MARK: Mute, deafen and leave

    func leave() { link?.leave() }

    /// Presses Discord's own shortcut. When it's connected, Discord tells whether that worked, and if not it's asked directly.
    /// That comes second because Discord takes it back when the notch quits, and then the microphone would be on again.
    func press(deafen: Bool) {
        let want = now.map { deafen ? !$0.deaf : !$0.muted }
        func directly() { if let want, let link { if deafen { link.deafen(want) } else { link.mute(want) } } }
        guard !Typist.isLocked else { return }
        guard Typist.allowed else {
            if want != nil { return directly() }
            Permits.shared.ask(.accessibility); return did("Allow FaceNotch under Accessibility", true)
        }
        pressed += 1
        let me = pressed
        // The app in front would hear it too, and there it may mean something else. So the notch takes the keyboard for that moment.
        guard keyboard(true) else { _ = keyboard(false); if want != nil { directly() } else { did("That didn't work, try it again", true) }; return }
        let source = CGEventSource(stateID: .hidSystemState), letter: CGKeyCode = deafen ? 2 : 46, command: CGKeyCode = 55, shift: CGKeyCode = 56
        func key(_ k: CGKeyCode, _ down: Bool, _ f: CGEventFlags) { let e = CGEvent(keyboardEventSource: source, virtualKey: k, keyDown: down); e?.flags = f; e?.post(tap: .cghidEventTap) }
        func after(_ s: Double, _ go: @escaping () -> Void) { DispatchQueue.main.asyncAfter(deadline: .now() + s, execute: go) }
        after(0.05) {
            key(command, true, .maskCommand); key(shift, true, [.maskCommand, .maskShift]); key(letter, true, [.maskCommand, .maskShift])
            // Held for a moment, because Discord may look at the keys instead of waiting for them.
            after(0.07) {
                key(letter, false, [.maskCommand, .maskShift]); key(shift, false, .maskCommand); key(command, false, [])
                after(0.04) { [weak self] in _ = self?.keyboard(false) }
            }
        }
        after(0.75) { [weak self] in
            guard let self, me == pressed, let want, let now, (deafen ? now.deaf : now.muted) != want else { return }
            directly()
        }
    }

    // MARK: A call that's coming in

    /// Who is calling, if this notification says that someone is. Discord has no way for another app to ask, and doesn't
    /// write down what its banner says, so only a line that is nothing but one of these counts. A message that merely
    /// talks of calling doesn't. In another language than English it isn't recognized and shows like any notification.
    static func caller(_ n: Notice) -> String? {
        guard ["Discord", "Discord PTB", "Discord Canary"].contains(n.app) else { return nil }
        func plain(_ s: String) -> String { s.lowercased().trimmingCharacters(in: CharacterSet(charactersIn: " .!\u{2026}")) }
        let title = n.title.trimmingCharacters(in: .whitespacesAndNewlines), text = plain(n.text), who = plain(title)
        guard !who.isEmpty, !text.isEmpty else { return nil }
        let rings = ["incoming call", "incoming voice call", "incoming video call"]
        if rings.contains(who) { return n.text }
        let says = ["is calling", "is calling you", "started a call", "started a video call"]
        return rings.contains(text) || says.contains { text == $0 || text == who + " " + $0 } ? title : nil
    }

    // MARK: Pictures of people

    /// They're only fetched while someone looks at the page.
    func follow(_ on: Bool) { looked = on; if on { look(); findFaces() } }
    private func findFaces() {
        guard looked else { return }
        if faces.count > 200 { faces = [:]; wanted = [] }
        for p in people where !p.picture.isEmpty && wanted.insert(p.picture).inserted {
            guard let u = URL(string: p.picture) else { continue }
            URLSession.shared.dataTask(with: u) { [weak self] d, _, _ in
                let i = d.flatMap { $0.count < 2_000_000 ? NSImage(data: $0) : nil }
                DispatchQueue.main.async { if let i { withAnimation(.small) { self?.faces[p.picture] = i } } else { self?.wanted.remove(p.picture) } }
            }.resume()
        }
    }

    /// Only for the pictures from the build machine.
    func pretend(here h: Bool, found f: Bool = false, talks k: Bool = false, linked l: Bool = false, step s: Step = .none, trouble t: String? = nil, _ n: VoiceNow? = nil) { acting = h || f; found = f; opening = false; if h { ear?.invalidate(); ear = nil }; resized.send(); (here, talks, linked, step, trouble, now) = (h, k, l, s, t, n); seats = Seats(); people = seats.take(n?.room?.people ?? []) }
}
