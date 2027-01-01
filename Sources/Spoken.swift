import AVFoundation
import AppKit
import Carbon.HIToolbox
import Combine
import Speech
import SwiftUI

/// Escape, taken from every app only while something of ours is there to close. It needs no permission.
final class EscapeKey {
    private var ref: EventHotKeyRef?
    private let id: UInt32
    init(_ id: UInt32) { self.id = id }
    func on() {
        guard ref == nil else { return }
        RegisterEventHotKey(UInt32(kVK_Escape), 0, EventHotKeyID(signature: 0x46554E4C, id: id), GetApplicationEventTarget(), 0, &ref)
    }
    func off() { if let ref { UnregisterEventHotKey(ref) }; ref = nil }
}

/// Voice commands: asks for what macOS wants at the first time, listens, and does what was said.
final class Spoken: ObservableObject {
    static let shared = Spoken()
    /// What's shown after a command.
    struct Reply: Equatable { var words: String, lines: [String] = [], bad = false, fix: Fix? = nil }
    /// A button under an answer.
    enum Fix: Equatable { case speech, microphone, dictation, unmute, shortcuts, commands }
    enum Phase: Equatable { case idle, asking, listening, said(Reply) }

    @Published private(set) var phase = Phase.idle
    @Published private(set) var heard = ""
    @Published private(set) var level = 0.0
    /// The microphone is closed again and the words are being made out.
    @Published private(set) var thinking = false
    /// Something that changes how large the notch is. The level doesn't.
    let resized = ObservableObjectPublisher()
    weak var notch: NotchController?

    private let ear = SpokenEar(), escapeKey = EscapeKey(90)
    private var turn = 0, fresh = false, ears: AnyCancellable?

    // MARK: Settings

    private static let store = UserDefaults.standard
    static var enabled: Bool { Edition.notch && (store.object(forKey: "voiceCommands") as? Bool ?? true) }
    static func enable(_ on: Bool) { store.set(on, forKey: "voiceCommands") }
    /// Which keys start it: 0 is Control, Option and /, 1 is Control, Option, Shift and V, and 2 none.
    static var keys: Int { get { store.integer(forKey: "voiceKey") } set { store.set(newValue, forKey: "voiceKey") } }
    static var keyCode: Int? { !enabled || keys == 2 ? nil : keys == 1 ? kVK_ANSI_V : kVK_ANSI_Slash }
    static var keyName: String? { keyCode == nil ? nil : keys == 1 ? "\u{2303}\u{2325}\u{21E7} V" : "\u{2303}\u{2325} /" }
    /// Names of people on Discord, so they're heard and spelled right.
    static var people: [String] { get { store.stringArray(forKey: "voicePeople") ?? [] } set { store.set(newValue, forKey: "voicePeople") } }

    var listening: Bool { phase == .listening }
    /// The notch stays open for this.
    var holds: Bool { phase == .asking || phase == .listening || fresh }

    // MARK: Starting and stopping

    /// The button, the menu and the shortcut. A second press ends the listening and does what was heard.
    func toggle() {
        guard Self.enabled, let notch, !notch.state.locked, !Typist.isLocked else { return }
        switch phase {
        case .listening: ear.finish()
        case .asking: set(.idle)
        default: start()
        }
    }

    private func start() {
        guard let notch else { return }
        if ears == nil { ears = notch.state.$page.sink { [weak self] p in if p != .listen { self?.drop() } } }
        turn += 1; fresh = false; heard = ""; level = 0; thinking = false
        notch.listenPage()
        // macOS ends an app that asks for these without saying why, which is so for a copy that isn't built into an app.
        let why = Bundle.main.object(forInfoDictionaryKey:)
        guard why("NSSpeechRecognitionUsageDescription") != nil, why("NSMicrophoneUsageDescription") != nil else { return say("Voice commands need the built app", bad: true) }
        if VoiceNotes.shared.recording { return say("Stop the voice note first", bad: true) }
        // The first use fetches the model for the better recognizer. Until it's here, macOS' own does the hearing.
        if !SpokenEar.better { SpokenModel.shared.get() }
        if !SpokenEar.better {
            if SpokenEar.missing != nil, SpokenModel.shared.getting != nil { return say("Getting the voice model", ["\(SpokenModel.size), only this once. Try again in a minute."]) }
            switch SFSpeechRecognizer.authorizationStatus() {
            case .authorized: break
            case .notDetermined:
                set(.asking)
                SFSpeechRecognizer.requestAuthorization { [weak self] _ in DispatchQueue.main.async { self?.asked() } }
                return
            default: return say("Allow FaceNotch under Speech Recognition", bad: true, fix: .speech)
            }
        }
        switch AVCaptureDevice.authorizationStatus(for: .audio) {
        case .authorized: break
        case .notDetermined:
            set(.asking)
            AVCaptureDevice.requestAccess(for: .audio) { [weak self] _ in DispatchQueue.main.async { self?.asked() } }
            return
        default: return say("Allow FaceNotch under Microphone", bad: true, fix: .microphone)
        }
        notch.state.controls.askMic()
        if notch.state.controls.micMuted == true { return say("Your microphone is muted", bad: true, fix: .unmute) }
        listen()
    }
    /// macOS' question was answered. The click on it may have closed the notch, which is why it starts over.
    private func asked() { guard phase == .asking else { return }; set(.idle); start() }

    private func listen() {
        ear.words = { [weak self] t in withAnimation(.small) { self?.heard = t }; self?.resized.send() }
        ear.level = { [weak self] l in self?.level = l }
        ear.whole = { SpokenMatch.whole($0) }
        ear.thought = { [weak self] in self?.thinking = true }
        ear.ended = { [weak self] e in self?.over(e) }
        set(.listening)
        escapeKey.on()
        if Prefs.haptics { NSHapticFeedbackManager.defaultPerformer.perform(.alignment, performanceTime: .now) }
        ear.start(Self.people + ["FaceNotch", "Discord", "Wi-Fi", "Bluetooth", "notch", "deafen"], people: Self.people)
    }

    private func over(_ e: SpokenEar.End) {
        escapeKey.off(); level = 0
        guard phase == .listening else { return }
        switch e {
        case .failed(let why): say(why, bad: true, fix: why.contains("Dictation") ? .dictation : nil)
        case .heard(let t, let sure):
            if t.isEmpty { return say("I didn't hear anything", ["Try \u{201C}pause the music\u{201D} or \u{201C}open settings\u{201D}"], bad: true) }
            heard = t
            guard let c = SpokenMatch.match(t) else { return say("\u{201C}\(t)\u{201D}", ["I don't know that one.", "Try \u{201C}pause the music\u{201D} or \u{201C}set a timer for 5 minutes\u{201D}"], bad: true, fix: .commands) }
            guard c.sure(sure, people: Self.people) else { return say("Not sure I heard that right", ["\u{201C}\(t)\u{201D}", "Say it once more, a little slower."], bad: true) }
            run(c)
        }
    }

    /// Escape: stops without doing anything.
    func escape() {
        guard phase == .listening else { return }
        drop(); notch?.close()
    }
    /// Closes the microphone without doing anything.
    private func drop() {
        guard phase == .listening else { return }
        ear.cancel(); escapeKey.off(); level = 0; set(.idle)
    }
    /// The notch was closed. A question of macOS goes on.
    func closed() {
        if phase == .asking { return }
        turn += 1; fresh = false
        drop()
        if phase != .idle { set(.idle) }
    }

    // MARK: Pictures

    /// Each way the page can look, for --shots. The microphone stays closed.
    func pictures(_ s: NotchState, _ shot: (String, () -> Void) -> Void) {
        func show(_ name: String, _ p: Phase, _ words: String = "") { shot("98v-voice-\(name)") { s.page = .listen; s.isOpen = true; heard = words; level = p == .listening ? 0.6 : 0; set(p) } }
        show("listening", .listening)
        show("words", .listening, "set a timer for 5 minutes")
        show("done", .said(Reply(words: "Timer set for 5 minutes")), "set a timer for 5 minutes")
        show("lines", .said(Reply(words: "Today", lines: ["09:00  Stand-up", "12:30  Lunch with Anna", "16:00  Dentist"])), "what\u{2019}s on my calendar today")
        show("unknown", .said(Reply(words: "\u{201C}make me a sandwich\u{201D}", lines: ["I don't know that one.", "Try \u{201C}pause the music\u{201D} or \u{201C}set a timer for 5 minutes\u{201D}"], bad: true, fix: .commands)), "make me a sandwich")
        show("permission", .said(Reply(words: "FaceNotch may not use the microphone", bad: true, fix: .microphone)))
        heard = ""; set(.idle); s.page = .home
        for (name, row) in [("rows", "Voice commands"), ("list", "Things you can say")] {
            shot("98v-settings-voice-\(name)") { s.isOpen = false; SettingsWindow.shared.open(.notch); SettingsWindow.shared.model.go(.notch, to: row) }
        }
        SettingsWindow.shared.close(); s.isOpen = true
    }

    // MARK: Answering

    private func set(_ p: Phase) { resized.send(); withAnimation(.open) { phase = p } }

    private func say(_ words: String, _ lines: [String] = [], bad: Bool = false, fix: Fix? = nil) {
        turn += 1
        let mine = turn
        fresh = true
        escapeKey.off()
        set(.said(Reply(words: words, lines: lines, bad: bad, fix: fix)))
        DispatchQueue.main.asyncAfter(deadline: .now() + (fix != nil ? 9 : lines.isEmpty && !bad ? 2.6 : 7)) { [weak self] in
            guard let self, turn == mine else { return }
            fresh = false
            if let notch, notch.state.isOpen, notch.state.page == .listen, !notch.pointerInside, !notch.state.pinned { notch.close() }
        }
    }
    /// The notch gets out of the way first, and what happens then is told in the closed one.
    private func leave(_ go: @escaping (NotchState) -> Void) {
        guard let notch else { return }
        set(.idle); notch.close()
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.45) { [weak notch] in if let s = notch?.state, !Typist.isLocked { go(s) } }
    }
    /// Another page of the notch, which then stays until the pointer has been there, or a click elsewhere.
    private func show(_ p: Page) {
        guard let notch else { return }
        let s = notch.state
        guard p == .home || s.has(p) else { return say("\(p.name) is switched off in the settings", bad: true) }
        set(.idle); notch.hold(); s.go(p)
    }

    func press(_ fix: Fix) {
        func open(_ s: String) { if let u = URL(string: s) { NSWorkspace.shared.open(u) }; notch?.close() }
        switch fix {
        case .speech: open("x-apple.systempreferences:com.apple.preference.security?Privacy_SpeechRecognition")
        case .microphone: open("x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone")
        case .dictation: open("x-apple.systempreferences:com.apple.Keyboard-Settings.extension")
        case .shortcuts:
            if let u = NSWorkspace.shared.urlForApplication(withBundleIdentifier: "com.apple.shortcuts") { NSWorkspace.shared.openApplication(at: u, configuration: NSWorkspace.OpenConfiguration()) }
            notch?.close()
        case .commands: notch?.state.settings(.notch); SettingsWindow.shared.model.go(.notch, to: "Things you can say")
        case .unmute:
            guard let s = notch?.state else { return }
            s.controls.askMic()
            if s.controls.micMuted == true { s.controls.toggleMic() }
            start()
        }
    }

    // MARK: Doing it

    private func run(_ c: SpokenCommand) {
        guard let notch, !notch.state.locked else { return }
        let s = notch.state
        switch c {
        case .play: s.music.play(); say(s.music.track.map { "Playing \($0.title)" } ?? "Asked your Mac to play", s.music.track == nil ? ["If nothing starts, say \u{201C}open Spotify\u{201D} or \u{201C}open Music app\u{201D} first"] : [])
        case .pause: guard s.music.track != nil else { return say("Nothing is playing", bad: true) }; s.music.pause(); say("Paused")
        case .next: guard s.music.track != nil else { return say("Nothing is playing", bad: true) }; s.music.next(); say("Next song")
        case .previous: guard s.music.track != nil else { return say("Nothing is playing", bad: true) }; s.music.previous(); say("Previous song")
        case .nowPlaying:
            guard let t = s.music.track else { return say("Nothing is playing", bad: true) }
            say(t.title, t.artist.isEmpty ? [] : ["by \(t.artist)"])
        case .shuffle: guard s.music.track != nil, s.music.shuffles else { return say("Shuffle can't be changed here", bad: true) }; s.music.mix(); say("Shuffle changed")

        case .volumeUp, .volumeDown, .volume:
            guard let now = Controls.level else { return say("This speaker's volume can't be set", bad: true) }
            let v: Float
            if case .volume(let n) = c { v = Float(n) / 100 } else { v = max(0, min(1, now.0 + (c == .volumeUp ? 0.1 : -0.1))) }
            s.controls.muted = now.1; s.controls.setVolume(v)
            say("Volume \(Int((v * 100).rounded()))%")
        case .mute, .unmute:
            guard let now = Controls.level else { return say("This speaker can't be muted", bad: true) }
            s.controls.muted = now.1
            if now.1 != (c == .mute) { s.controls.toggleMute() }
            say(c == .mute ? "Sound is off" : "Sound is on")
        case .brightnessUp, .brightnessDown, .brightness:
            guard let now = Private.brightness else { return say("This screen's brightness can't be set", bad: true) }
            let v: Float
            if case .brightness(let n) = c { v = Float(n) / 100 } else { v = max(0, min(1, now + (c == .brightnessUp ? 0.125 : -0.125))) }
            s.controls.setBrightness(v)
            say("Brightness \(Int((v * 100).rounded()))%")

        case .openNotch: show(.home)
        case .closeNotch: set(.idle); notch.close()
        case .hideNotch: set(.idle); notch.hide(true)
        case .showNotch: show(.home)
        case .settings(let w):
            let part: Part?
            switch w {
            case .main: part = nil
            case .widgets: part = .widgets
            case .wallpapers: part = .wallpaper
            case .voice: part = .notch
            case .look: part = .look
            case .dock: part = .dock
            case .general: part = .general
            case .notifications: part = .pops
            }
            set(.idle); s.settings(part)
            if w == .voice { SettingsWindow.shared.model.go(.notch, to: "Voice commands") }
        case .page(let p):
            switch p {
            case .home: show(.home)
            case .music: show(.music)
            case .calendar: show(.calendar)
            case .weather: show(.weather)
            case .timer: show(.timer)
            case .controls: show(.controls)
            case .clipboard: show(.copies)
            case .files: show(.shelf)
            case .note: show(.note)
            case .search: show(.search)
            case .mirror: show(.mirror)
            }

        case .calendarToday: meetings(s, tomorrow: false)
        case .calendarTomorrow: meetings(s, tomorrow: true)
        case .calendarNext:
            guard Agenda.shared.connected else { return say("Connect a calendar first", ["Say \u{201C}open calendar\u{201D}"], bad: true) }
            guard let m = Agenda.shared.list.first(where: { $0.end > Date() }) else { return say("Nothing coming up this week") }
            say(m.title, [m.when(Date()) == "now" ? "Now, since \(Words.time(m.start, s.style))" : m.when(Date())])
        case .weather(let tomorrow): weather(tomorrow)

        case .copy(let n): copy(s, n)

        case .timer(let n): s.timer.start(Double(n)); say("Timer for \(Self.long(n))")
        case .timerAdd(let n):
            guard s.timer.active else { s.timer.start(Double(n)); return say("Timer for \(Self.long(n))") }
            s.timer.add(Double(n)); say("Added \(Self.long(n))")
        case .timerStop: guard s.timer.active else { return say("No timer is running", bad: true) }; s.timer.stop(); say("Timer stopped")
        case .timerPause, .timerResume:
            guard s.timer.active else { return say("No timer is running", bad: true) }
            if (s.timer.held == nil) == (c == .timerPause) { s.timer.toggle() }
            say(c == .timerPause ? "Timer paused" : "Timer goes on")

        case .wifi(let on):
            let ok = setWifi(s, on)
            say(ok ? "Wi-Fi is \(on ? "on" : "off")" : "macOS didn't let me switch Wi-Fi", bad: !ok)
        case .bluetooth(let on): say("Switching Bluetooth \(on ? "on" : "off")"); s.monitor.toggleBluetooth(to: on)
        case .airplane(let on):
            let ok = setWifi(s, !on)
            s.monitor.toggleBluetooth(to: !on)
            if ok { say("A Mac has no airplane mode", ["So I switched Wi-Fi and Bluetooth \(on ? "off" : "back on")."]) }
            else { say("Couldn't switch Wi-Fi", ["A Mac has no airplane mode. I asked for Bluetooth \(on ? "off" : "on")."], bad: true) }
        case .dark(let on):
            if Private.dark != on { s.controls.dark = on; Private.dark = on }
            say(on ? "Dark mode" : "Light mode")
        case .focus(let on): focus(on)
        case .awake(let on):
            if s.controls.awake != on { s.controls.toggleAwake() }
            say(s.controls.awake == on ? on ? "Your Mac stays awake" : "Your Mac may sleep again" : "That didn't work", bad: s.controls.awake != on)
        case .nightLight(let on): if Self.night(on) { say("Night Shift is \(on ? "on" : "off")") } else { say("This Mac won't let me switch Night Shift", bad: true) }
        case .mic(let on):
            s.controls.askMic()
            guard let muted = s.controls.micMuted else { return say("This microphone can't be muted", bad: true) }
            if muted == on { s.controls.toggleMic() }
            say(on ? "Mic is on" : "Mic is off", on ? [] : ["Voice commands can't hear you now. Unmute with the Mic button under Controls, or press the mic here."])

        case .screenshot: leave { $0.controls.screenshot() }
        case .record(let on):
            guard on != s.taping else { return say(on ? "Already recording" : "Nothing is being recorded", bad: !on) }
            set(.idle); s.tool(.record)
            if !on { notch.close() }
        case .copyText: set(.idle); s.tool(.text)
        case .pickColor: set(.idle); s.tool(.color)
        case .lock: leave { _ in Unlocker.lockNow() }
        case .sleep: leave { _ in _ = Self.launch("/usr/bin/pmset", ["sleepnow"]) }
        case .showDesktop:
            leave { s in
                let me = NSRunningApplication.current
                for a in NSWorkspace.shared.runningApplications where a.activationPolicy == .regular && !a.isHidden && a != me { a.hide() }
                s.did("Windows are hidden")
            }
        case .open(let name): open(name)
        case .time: say(Words.time(Date(), s.style))
        case .date: say(Words.weekday(Date()) + ", " + Words.day(Date()))
        case .battery:
            guard let p = s.battery.power else { return say("This Mac has no battery", bad: true) }
            var lines: [String] = []
            if p.charging { lines.append("Charging") } else if p.plugged { lines.append("Plugged in") }
            if let m = p.minutes { lines.append("\(Self.long(m * 60)) \(p.plugged ? "until full" : "left")") }
            say("Battery \(p.percent)%", lines)

        case .call(let n): chat(n, call: true)
        case .message(let n): chat(n, call: false)
        case .discordMute(let on): discord(deafen: false, on)
        case .discordDeafen(let on): discord(deafen: true, on)

        case .help: say("You can say things like", ["\u{201C}Pause the music\u{201D}, \u{201C}volume 40\u{201D}", "\u{201C}What\u{2019}s on my calendar today\u{201D}", "\u{201C}Set a timer for 5 minutes\u{201D}", "\u{201C}Copy what I copied 2 copies ago\u{201D}"], fix: .commands)
        case .cancel: set(.idle); notch.close()
        }
    }

    static func long(_ s: Int) -> String {
        let h = s / 3600, m = s / 60 % 60, r = s % 60
        func one(_ n: Int, _ w: String) -> String? { n == 0 ? nil : "\(n) \(w)\(n == 1 ? "" : "s")" }
        return [one(h, "hour"), one(m, "minute"), one(r, "second")].compactMap { $0 }.joined(separator: " ")
    }

    private func meetings(_ s: NotchState, tomorrow: Bool) {
        guard Agenda.shared.connected else { return say("Connect a calendar first", ["Say \u{201C}open calendar\u{201D}"], bad: true) }
        let c = Calendar.current, now = Date(), day = tomorrow ? c.date(byAdding: .day, value: 1, to: now) ?? now : now
        let start = c.startOfDay(for: day), end = c.date(byAdding: .day, value: 1, to: start) ?? start
        let l = Agenda.shared.list.filter { $0.start < end && $0.end > max(start, now) }
        let when = tomorrow ? "tomorrow" : "today"
        if l.isEmpty { return say(tomorrow ? "Nothing on your calendar tomorrow" : "Nothing else on your calendar today") }
        var lines = l.prefix(4).map { "\(Words.time($0.start, s.style))  \($0.title)" }
        if l.count > 4 { lines.append("and \(l.count - 4) more") }
        say("\(l.count) \(l.count == 1 ? "event" : "events") \(when)", lines)
    }

    private func weather(_ tomorrow: Bool) {
        let w = Weather.shared
        guard let spot = w.spot else { return say("Choose your town first", ["Say \u{201C}open weather\u{201D}"], bad: true) }
        w.refresh()
        guard let f = w.now else { return say("The weather isn't here yet", ["Try again in a moment"], bad: true) }
        let town = spot.name.components(separatedBy: ",").first ?? spot.name
        if !tomorrow {
            let day = f.days.first
            return say("\(w.degrees(f.degrees)), \(f.sky.words) in \(town)", day.map { ["High \(w.degrees($0.high)), low \(w.degrees($0.low))"] } ?? [])
        }
        var c = Calendar(identifier: .gregorian); c.timeZone = spot.time
        guard let d = f.days.first(where: { c.isDateInTomorrow($0.at) }) else { return say("I don't have tomorrow's weather", bad: true) }
        say("Tomorrow: \(d.sky.words) in \(town)", ["High \(w.degrees(d.high)), low \(w.degrees(d.low))"])
    }

    /// 1 is the newest. Pinned ones stand first in the list, so they're put back in the order they were copied.
    private func copy(_ s: NotchState, _ n: Int) {
        guard Prefs.copies else { return say("Remembering what you copy is switched off", ["Switch on \u{201C}Remember what I copy\u{201D} in the settings"], bad: true) }
        let l = s.copies.list.sorted { $0.at > $1.at }
        guard l.indices.contains(n - 1) else { return say(l.isEmpty ? "Nothing was copied yet" : "I only have \(l.count) \(l.count == 1 ? "copy" : "copies")", bad: true) }
        let c = l[n - 1]
        s.copies.use(c)
        say("On your clipboard again", [String(c.words.split(whereSeparator: \.isNewline).joined(separator: " ").prefix(60))])
    }

    private func setWifi(_ s: NotchState, _ on: Bool) -> Bool {
        guard let now = Radio.wifi else { return false }
        if now != on, !Radio.setWifi(on) { return false }
        s.controls.refresh()
        return true
    }

    /// Night Shift has no public switch. Like brightness, it's looked up and simply fails where it's gone.
    private static let blue: NSObject? = {
        guard dlopen("/System/Library/PrivateFrameworks/CoreBrightness.framework/CoreBrightness", RTLD_LAZY) != nil, let c = NSClassFromString("CBBlueLightClient") as? NSObject.Type else { return nil }
        return c.init()
    }()
    private static func night(_ on: Bool) -> Bool {
        let set = NSSelectorFromString("setEnabled:")
        guard let o = blue, let m = class_getInstanceMethod(type(of: o), set) else { return false }
        return unsafeBitCast(method_getImplementation(m), to: (@convention(c) (AnyObject, Selector, Bool) -> Bool).self)(o, set, on)
    }

    private static func launch(_ tool: String, _ with: [String]) -> Bool {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: tool); p.arguments = with
        p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        return (try? p.run()) != nil
    }

    /// Runs one of macOS' tools and waits for it, never on the main thread. Nil when it didn't end well.
    private static func output(_ tool: String, _ with: [String]) -> String? {
        let p = Process(), pipe = Pipe()
        p.executableURL = URL(fileURLWithPath: tool); p.arguments = with
        p.standardOutput = pipe; p.standardError = FileHandle.nullDevice
        guard (try? p.run()) != nil else { return nil }
        DispatchQueue.global().asyncAfter(deadline: .now() + 30) { if p.isRunning { p.terminate() } }
        let d = pipe.fileHandleForReading.readDataToEndOfFile(); p.waitUntilExit()
        return p.terminationStatus == 0 ? String(decoding: d, as: UTF8.self) : nil
    }

    /// macOS lets no app switch Focus. The person's own shortcuts can, so two with these names are run.
    static let focusOn = "FaceNotch Focus On", focusOff = "FaceNotch Focus Off"
    private func focus(_ on: Bool) {
        let want = on ? Self.focusOn : Self.focusOff
        say("Looking for your shortcut")
        let mine = turn
        DispatchQueue.global(qos: .userInitiated).async {
            let name = Self.output("/usr/bin/shortcuts", ["list"])?.split(separator: "\n").map(String.init).first { $0.caseInsensitiveCompare(want) == .orderedSame }
            let ran = name.map { Self.output("/usr/bin/shortcuts", ["run", $0]) != nil }
            DispatchQueue.main.async {
                // The notch may be elsewhere by now. Then it's told where the notch is.
                let words = ran == true ? "Focus is \(on ? "on" : "off")" : ran == false ? "Your shortcut didn't work" : "macOS lets no app switch Focus"
                guard self.turn == mine, self.notch?.state.page == .listen else { self.notch?.state.did(words, bad: ran != true); return }
                if ran == true { self.say(words) }
                else if ran == false { self.say(words, ["Open \u{201C}\(want)\u{201D} in Shortcuts and try it there"], bad: true, fix: .shortcuts) }
                else { self.say(words, ["In Shortcuts, make one named \u{201C}\(want)\u{201D}", "with the action Set Focus, then say it again."], bad: true, fix: .shortcuts) }
            }
        }
    }

    private func open(_ name: String) {
        say("Looking for \(name)")
        let mine = turn
        DispatchQueue.global(qos: .userInitiated).async {
            let apps = Finder.apps()
            let found = SpokenMatch.app(name, apps.map(\.name)).flatMap { n in apps.first { $0.name == n } }
            DispatchQueue.main.async {
                guard self.turn == mine, self.notch?.state.page == .listen else { return }
                guard let found else { return self.say("No app called \u{201C}\(name)\u{201D}", bad: true) }
                self.leave { s in
                    NSWorkspace.shared.openApplication(at: URL(fileURLWithPath: found.open), configuration: NSWorkspace.OpenConfiguration()) { _, e in
                        DispatchQueue.main.async { s.did(e == nil ? "Opening \(found.name)" : "\(found.name) didn't open", bad: e != nil) }
                    }
                }
            }
        }
    }

    // MARK: Discord

    private static let discords = ["com.hnc.Discord", "com.hnc.DiscordPTB", "com.hnc.DiscordCanary"]
    private static var inFront: Bool { !Typist.isLocked && discords.contains(NSWorkspace.shared.frontmostApplication?.bundleIdentifier ?? "") }

    private func discord(deafen: Bool, _ on: Bool) {
        let call = DiscordCall.shared, what = deafen ? "Deafen" : "Mute"
        guard call.here else { return say("Discord isn't running", bad: true) }
        if let now = call.now, (deafen ? now.deaf : now.muted) == on { return say("Discord is already \(deafen ? on ? "deafened" : "undeafened" : on ? "muted" : "unmuted")") }
        guard Typist.allowed || call.now != nil else { Permits.shared.ask(.accessibility); return say("Allow FaceNotch under Accessibility", bad: true) }
        if call.now != nil { say("\(deafen ? on ? "Deafening" : "Undeafening" : on ? "Muting" : "Unmuting") in Discord") }
        else { say("Pressed Discord's \(what.lowercased()) shortcut", ["It switches on and off. Connect Discord and I can tell which."]) }
        call.press(deafen: deafen)
    }

    /// Opens Discord and the chat with somebody through its quick switcher. Keys are only pressed while Discord is in
    /// front. An app can't press Discord's Call button, so that stays for the person.
    private func chat(_ heard: String, call: Bool) {
        let name = SpokenMatch.pick(heard, Self.people) ?? heard.capitalized
        guard let app = Self.discords.lazy.compactMap({ NSWorkspace.shared.urlForApplication(withBundleIdentifier: $0) }).first else { return say("Discord isn't on this Mac", bad: true) }
        guard Typist.allowed else { Permits.shared.ask(.accessibility); return say("Allow FaceNotch under Accessibility", ["It types the name in Discord with it."], bad: true) }
        let running = NSWorkspace.shared.runningApplications.contains { Self.discords.contains($0.bundleIdentifier ?? "") }
        leave { [weak self] s in
            s.did("Opening Discord", says: true)
            NSWorkspace.shared.openApplication(at: app, configuration: NSWorkspace.OpenConfiguration()) { _, e in
                DispatchQueue.main.async {
                    if e != nil { s.did("Discord didn't open", bad: true); return }
                    self?.arrive(name, call: call, settle: running ? 0.6 : 6, till: Date().addingTimeInterval(20), s)
                }
            }
        }
    }
    private func arrive(_ name: String, call: Bool, settle: Double, till: Date, _ s: NotchState) {
        guard Self.inFront else {
            guard Date() < till else { return s.did("Discord didn't come to the front", bad: true) }
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.25) { [weak self] in self?.arrive(name, call: call, settle: settle, till: till, s) }
            return
        }
        // Command-K opens the quick switcher. An @ in front looks for people only.
        let text = Array(("@" + name).utf16)
        let steps: [(Double, () -> Void)] = [(settle, { Self.key(40, .maskCommand) }), (0.5, { Self.typeOut(text) }), (1.2, { Self.key(36, []) }), (0.6, {
            s.show(Pop(symbol: "headphones", left: "Chat with \(name) is open", right: call ? "Press the call button" : "Check it's the right person", kind: .card, pressing: true), for: 8)
        })]
        func step(_ i: Int) {
            guard steps.indices.contains(i) else { return }
            DispatchQueue.main.asyncAfter(deadline: .now() + steps[i].0) {
                // Never a key into anything else.
                guard Self.inFront else { return s.did("Stopped: Discord isn't in front any more", bad: true) }
                steps[i].1(); step(i + 1)
            }
        }
        step(0)
    }
    private static func key(_ k: CGKeyCode, _ flags: CGEventFlags, text: [UInt16]? = nil) {
        let source = CGEventSource(stateID: .hidSystemState)
        for down in [true, false] {
            guard let e = CGEvent(keyboardEventSource: source, virtualKey: k, keyDown: down) else { return }
            e.flags = flags
            if let text { e.keyboardSetUnicodeString(stringLength: text.count, unicodeString: text) }
            e.post(tap: .cghidEventTap)
        }
    }
    /// An event carries about twenty letters at most.
    private static func typeOut(_ text: [UInt16]) {
        var rest = text[...]
        while !rest.isEmpty { key(0, [], text: Array(rest.prefix(20))); rest = rest.dropFirst(20) }
    }
}
