import AppKit
import CoreAudio
import ImageIO
import IOKit.ps
import IOKit.pwr_mgt
import SwiftUI

// MARK: What's playing

struct Track: Equatable {
    var title = "", artist = "", app = "", playing = false, length = 0.0, at = 0.0, stamp = Date(), rate = 1.0
    /// As macOS counts: shuffle is off at 1, repeat is off at 1, one song at 2 and all at 3. Nil when the player doesn't say.
    var shuffle: Int?, again: Int?
    /// How far it is right now, in seconds.
    func position(_ now: Date = Date()) -> Double {
        let p = playing ? at + now.timeIntervalSince(stamp) * rate : at
        return max(0, length > 0 ? min(length, p) : p)
    }
}

/// Decides which picture belongs to the song. Some players change the title first and the picture a moment later,
/// sometimes without a word about it, so the picture that comes with a new song may still be that of the last one.
struct Sleeve {
    private(set) var art = ""
    /// The song has a picture that isn't the last song's, so there's nothing left to look for.
    private(set) var sure = false
    private var song = "", app = "", last = ""

    /// Takes what a player says, and tells if this is another song.
    mutating func take(_ t: Track?, _ new: String) -> Bool {
        guard let t else { self = Sleeve(); return false }
        let name = t.title + "\n" + t.artist, other = name != song
        if other {
            // Another player's picture has nothing to do with this song.
            if !t.app.isEmpty, !app.isEmpty, t.app != app { art = "" }
            song = name; last = art; sure = false
        }
        if !t.app.isEmpty { app = t.app }
        // Once the right one is there, a late notice can't bring the old one back.
        if !new.isEmpty, new != art, !(sure && new == last) { art = new; sure = true }
        return other
    }
    /// The song had its time and came without a picture of its own.
    mutating func none() { if !sure { art = "" } }
}

/// Reads and controls whatever plays, in any app. macOS only tells its own programs about this, so a small helper
/// runs inside one of them (mediaremote-adapter by Jonas van den Berg, BSD 3-Clause).
final class Music: ObservableObject {
    @Published var track: Track? {
        didSet {
            guard process != nil, let o = oldValue, o.title != track?.title || o.artist != track?.artist, o.position() > 15 else { return }
            Played.shared.add(o, cover)
        }
    }
    @Published var cover: NSImage?
    @Published var tint = Color.white
    /// Two colors of the cover, for the ground of its row.
    @Published private var pair: (Color, Color)?
    var tints: (Color, Color) { cover == nil || tint == .white ? (.white.opacity(0.3), .white.opacity(0.2)) : pair ?? (tint, tint) }
    private var process: Process?, buffer = Data(), sleeve = Sleeve(), shown = "", looks = 0, starts = 0
    private let queue = DispatchQueue(label: "music")

    private var parts: (URL, URL)? {
        guard let r = Bundle.main.resourceURL else { return nil }
        let s = r.appendingPathComponent("mediaremote-adapter.pl"), f = Bundle.main.bundleURL.appendingPathComponent("Contents/Frameworks/MediaRemoteAdapter.framework")
        return FileManager.default.fileExists(atPath: s.path) && FileManager.default.fileExists(atPath: f.path) ? (s, f) : nil
    }

    func start() {
        guard let (script, framework) = parts, process == nil else { return }
        let p = Process(), pipe = Pipe()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/perl")
        p.arguments = [script.path, framework.path, "stream", "--no-diff", "--debounce=80"]
        p.standardOutput = pipe
        p.standardError = FileHandle.nullDevice
        pipe.fileHandleForReading.readabilityHandler = { [weak self] h in
            let d = h.availableData
            if d.isEmpty { h.readabilityHandler = nil; return }
            self?.queue.async { self?.take(d) }
        }
        p.terminationHandler = { [weak self] _ in
            DispatchQueue.main.async {
                guard let self else { return }
                self.process = nil; self.track = nil; self.cover = nil
                self.queue.async { self.buffer = Data(); self.sleeve = Sleeve(); self.shown = ""; self.looks += 1 }
                // It may be stopped by an update of macOS or a crash, but shouldn't be started for ever.
                self.starts += 1
                if self.starts < 6 { DispatchQueue.main.asyncAfter(deadline: .now() + Double(self.starts * 5)) { self.start() } }
            }
        }
        do { try p.run(); process = p } catch { Log.add("The music helper didn't start: \(error.localizedDescription)") }
    }
    func stop() { process?.terminationHandler = nil; process?.terminate(); process = nil }

    private func take(_ d: Data) {
        buffer.append(d)
        while let end = buffer.firstIndex(of: 10) {
            let line = buffer[buffer.startIndex..<end]
            buffer = Data(buffer[(end + 1)...])
            guard let j = try? JSONSerialization.jsonObject(with: line) as? [String: Any], let p = j["payload"] as? [String: Any] else { continue }
            let t = Self.track(from: p)
            let art = p["artworkData"] as? String ?? "", other = sleeve.take(t, art)
            DispatchQueue.main.async { self.track = t }
            show()
            if t == nil { looks += 1 } else if other { looks += 1; look(looks, t!, had: !art.isEmpty) }
        }
    }

    /// Brings the picture on the screen, if it's another one.
    private func show() {
        guard sleeve.art != shown else { return }
        shown = sleeve.art
        let image = Data(base64Encoded: shown, options: .ignoreUnknownCharacters).flatMap(Self.picture), colour = image.map { Self.average($0) } ?? .white, two = image.map { (Self.average($0, 0, deep: true), Self.average($0, 1, deep: true)) }
        DispatchQueue.main.async { self.cover = image; self.tint = colour; self.pair = two }
    }

    /// Some players send a very large one. Kept whole, it would be unpacked on the main thread when it's first drawn.
    private static func picture(_ d: Data) -> NSImage? {
        let how: [CFString: Any] = [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceCreateThumbnailWithTransform: true, kCGImageSourceShouldCacheImmediately: true, kCGImageSourceThumbnailMaxPixelSize: 1024]
        guard let s = CGImageSourceCreateWithData(d as CFData, nil), let t = CGImageSourceCreateThumbnailAtIndex(s, 0, how as CFDictionary) else { return NSImage(data: d) }
        return NSImage(cgImage: t, size: .zero)
    }

    /// Looks for the picture of a new song a few more times, until one comes that isn't the last song's.
    private func look(_ n: Int, _ t: Track, had: Bool) {
        for wait in [0.4, 1.2, 2.5, 4.5, 8] {
            queue.asyncAfter(deadline: .now() + wait) { [weak self] in
                guard let self, self.looks == n, !self.sleeve.sure else { return }
                self.ask { p in
                    guard self.looks == n, let p, let now = Self.track(from: p), now.title == t.title, now.artist == t.artist else { return }
                    let art = p["artworkData"] as? String ?? ""
                    _ = self.sleeve.take(now, art)
                    if art.isEmpty, wait > 2 { self.sleeve.none() }
                    self.show()
                }
            }
        }
        // Without any picture, the last song's only stays for a moment.
        if !had { queue.asyncAfter(deadline: .now() + 0.8) { [weak self] in
            guard let self, self.looks == n else { return }
            self.sleeve.none(); self.show()
        } }
    }

    /// What plays right now, asked for once.
    private func ask(_ done: @escaping ([String: Any]?) -> Void) {
        guard let (script, framework) = parts else { return }
        DispatchQueue.global(qos: .utility).async {
            let p = Process(), pipe = Pipe()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/perl")
            p.arguments = [script.path, framework.path, "get"]
            p.standardOutput = pipe; p.standardError = FileHandle.nullDevice
            guard (try? p.run()) != nil else { return }
            DispatchQueue.global().asyncAfter(deadline: .now() + 4) { if p.isRunning { p.terminate() } }
            let d = pipe.fileHandleForReading.readDataToEndOfFile()
            self.queue.async { done((try? JSONSerialization.jsonObject(with: d)) as? [String: Any]) }
        }
    }

    static func track(from p: [String: Any]) -> Track? {
        guard let title = p["title"] as? String, !title.isEmpty else { return nil }
        var t = Track(title: title, artist: p["artist"] as? String ?? "", app: (p["parentApplicationBundleIdentifier"] ?? p["bundleIdentifier"]) as? String ?? "")
        t.playing = p["playing"] as? Bool ?? false
        t.length = p["duration"] as? Double ?? 0
        t.at = p["elapsedTime"] as? Double ?? 0
        if let r = p["playbackRate"] as? Double, r > 0 { t.rate = r }
        t.shuffle = p["shuffleMode"] as? Int; t.again = p["repeatMode"] as? Int
        if let s = p["timestamp"] as? String {
            let f = ISO8601DateFormatter()
            if let d = f.date(from: s) { t.stamp = d } else { f.formatOptions.insert(.withFractionalSeconds); if let d = f.date(from: s) { t.stamp = d } }
        }
        return t
    }

    /// A colour that goes with the cover, bright enough to see on black.
    /// The color of a cover, or of its upper or lower half. A deep one lies under white words.
    private static func average(_ i: NSImage, _ half: Int? = nil, deep: Bool = false) -> Color {
        guard let c = i.cgImage(forProposedRect: nil, context: nil, hints: nil), let f = Frame(c) else { return .white }
        let s = f.part(x: 0, y: half == 1 ? f.height / 2 : 0, width: f.width, height: half == nil ? f.height : max(1, f.height / 2), to: (1, 1))
        let n = NSColor(srgbRed: CGFloat(s.bytes[2]) / 255, green: CGFloat(s.bytes[1]) / 255, blue: CGFloat(s.bytes[0]) / 255, alpha: 1)
        if deep { return Color(nsColor: NSColor(hue: n.hueComponent, saturation: min(0.8, n.saturationComponent * 1.5), brightness: min(0.95, max(0.5, n.brightnessComponent * 1.15)), alpha: 1)) }
        return Color(nsColor: NSColor(hue: n.hueComponent, saturation: min(0.65, n.saturationComponent * 1.4), brightness: max(0.85, n.brightnessComponent), alpha: 1))
    }

    private func send(_ a: [String]) {
        guard let (script, framework) = parts else { return }
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/perl")
        p.arguments = [script.path, framework.path] + a
        p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        try? p.run()
    }
    func toggle() {
        // Shown at once, and corrected by the player a moment later.
        if var t = track { t.at = t.position(); t.stamp = Date(); t.playing.toggle(); track = t }
        send(["send", "2"])
    }
    /// For the voice, which says which of the two it means.
    func play() { if var t = track, !t.playing { t.stamp = Date(); t.playing = true; track = t }; send(["send", "0"]) }
    func pause() { if var t = track, t.playing { t.at = t.position(); t.stamp = Date(); t.playing = false; track = t }; send(["send", "1"]) }
    func next() { send(["send", "4"]) }
    func previous() { send(["send", "5"]) }
    func seek(_ s: Double) {
        if var t = track { t.at = s; t.stamp = Date(); track = t }
        send(["seek", String(Int(s * 1_000_000))])
    }
    /// Some players change it without telling, so these two are also shown for the ones that are known to have it.
    var shuffles: Bool { track.map { $0.shuffle != nil || Self.known.contains($0.app) } ?? false }
    var repeats: Bool { track.map { $0.again != nil || Self.known.contains($0.app) } ?? false }
    private static let known: Set<String> = ["com.apple.Music", "com.spotify.client"]
    func mix() { let n = (track?.shuffle ?? 1) > 1 ? 1 : 3; track?.shuffle = n; send(["shuffle", String(n)]) }
    /// Off, all of them, this one.
    static func after(_ n: Int?) -> Int { n == 3 ? 2 : n == 2 ? 1 : 3 }
    func again() { let n = Self.after(track?.again); track?.again = n; send(["repeat", String(n)]) }
    func openPlayer() {
        if let a = track?.app, let u = NSWorkspace.shared.urlForApplication(withBundleIdentifier: a) { NSWorkspace.shared.open(u) }
    }
}

// MARK: Battery

struct Power: Equatable { var percent: Int; var charging: Bool; var plugged: Bool; var minutes: Int? }

final class Battery: ObservableObject {
    @Published var power: Power?
    var onPlug: ((Power) -> Void)?, onLow: ((Power) -> Void)?
    private var source: CFRunLoopSource?

    func start() {
        read()
        let me = Unmanaged.passUnretained(self).toOpaque()
        source = IOPSNotificationCreateRunLoopSource({ c in Unmanaged<Battery>.fromOpaque(c!).takeUnretainedValue().read() }, me)?.takeRetainedValue()
        if let source { CFRunLoopAddSource(CFRunLoopGetMain(), source, .commonModes) }
    }

    private func read() {
        guard let info = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(), let list = IOPSCopyPowerSourcesList(info)?.takeRetainedValue() as? [CFTypeRef] else { return }
        for s in list {
            guard let d = IOPSGetPowerSourceDescription(info, s)?.takeUnretainedValue() as? [String: Any], d[kIOPSTypeKey] as? String == kIOPSInternalBatteryType,
                  let now = d[kIOPSCurrentCapacityKey] as? Int, let full = d[kIOPSMaxCapacityKey] as? Int, full > 0 else { continue }
            let plugged = d[kIOPSPowerSourceStateKey] as? String == kIOPSACPowerValue
            let left = d[plugged ? kIOPSTimeToFullChargeKey : kIOPSTimeToEmptyKey] as? Int ?? -1
            let p = Power(percent: now * 100 / full, charging: d[kIOPSIsChargingKey] as? Bool ?? false, plugged: plugged, minutes: left > 0 ? left : nil), old = power
            power = p
            if let old {
                if p.plugged && !old.plugged { onPlug?(p) }
                for limit in [20, 10] where !p.plugged && p.percent <= limit && old.percent > limit { onLow?(p) }
            }
        }
    }
}

// MARK: Copies

struct Copy: Identifiable, Equatable {
    enum Kind: Equatable { case text(String), link(String), files([URL]), image(Data) }
    let id = UUID(); let kind: Kind; let at = Date()
    static func == (a: Copy, b: Copy) -> Bool { a.id == b.id }
    var words: String {
        switch kind {
        case .text(let s), .link(let s): return s.trimmingCharacters(in: .whitespacesAndNewlines)
        case .files(let f): return f.count == 1 ? f[0].lastPathComponent : "\(f.count) files"
        case .image: return "Picture"
        }
    }
    var symbol: String {
        switch kind { case .text: return "text.alignleft"; case .link: return "link"; case .files: return "doc"; case .image: return "photo" }
    }
}

/// Remembers the last things that were copied. They stay in memory only and are gone when the app quits.
final class Copies: ObservableObject {
    @Published var list: [Copy] = []
    @Published private(set) var justCopied: UUID?
    /// These stay in front, and stay when the rest is cleared.
    @Published private(set) var pinned: Set<UUID> = []
    static let most = 40
    private var timer: Timer?, seen = 0
    // Password managers mark what shouldn't be remembered with these.
    private static let secret = ["org.nspasteboard.ConcealedType", "org.nspasteboard.TransientType", "org.nspasteboard.AutoGeneratedType", "com.agilebits.onepassword"]

    func start() {
        stop()
        guard Prefs.copies else { return }
        seen = NSPasteboard.general.changeCount
        timer = Timer.scheduledTimer(withTimeInterval: 0.7, repeats: true) { [weak self] _ in self?.look() }
        timer?.tolerance = 0.3
    }
    func stop() { timer?.invalidate(); timer = nil }

    private func look() {
        let b = NSPasteboard.general
        guard b.changeCount != seen else { return }
        seen = b.changeCount
        // macOS can refuse this app the clipboard. Asking again and again would only bother.
        if #available(macOS 15.4, *), b.accessBehavior == .alwaysDeny { return }
        let types = Set((b.types ?? []).map(\.rawValue))
        if !types.isDisjoint(with: Self.secret) { return }
        if let kind = Self.read(b, types) { add(kind) }
    }

    static func read(_ b: NSPasteboard, _ types: Set<String>) -> Copy.Kind? {
        if types.contains(NSPasteboard.PasteboardType.fileURL.rawValue),
           let f = b.readObjects(forClasses: [NSURL.self], options: [.urlReadingFileURLsOnly: true]) as? [URL], !f.isEmpty { return .files(f) }
        if let s = b.string(forType: .string), !s.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
            if s.utf8.count > 200_000 { return nil }
            let t = s.trimmingCharacters(in: .whitespacesAndNewlines)
            // An API key isn't something to show around.
            if t.hasPrefix("sk-ant-") || t.contains("calendar.google.com/calendar/ical/") && t.contains("/private-") { return nil }
            if !t.contains(where: \.isWhitespace), let u = URL(string: t), ["http", "https"].contains(u.scheme?.lowercased() ?? "") { return .link(t) }
            return .text(s)
        }
        if let d = b.data(forType: .png) ?? b.data(forType: .tiff), d.count < 30_000_000 { return .image(d) }
        return nil
    }

    func add(_ kind: Copy.Kind) {
        // What's pinned already doesn't come a second time.
        if list.contains(where: { $0.kind == kind && pinned.contains($0.id) }) { return }
        list.removeAll { $0.kind == kind }
        list.insert(Copy(kind: kind), at: 0)
        sort()
        while list.count > Self.most, let i = list.lastIndex(where: { !pinned.contains($0.id) }) { list.remove(at: i) }
    }
    func pin(_ c: Copy) { if pinned.remove(c.id) == nil { pinned.insert(c.id) }; sort() }
    private func sort() { let p = list.filter { pinned.contains($0.id) }.sorted { $0.at > $1.at }; list = p + list.filter { !pinned.contains($0.id) }.sorted { $0.at > $1.at } }
    func use(_ c: Copy) {
        let b = NSPasteboard.general
        b.clearContents()
        switch c.kind {
        case .text(let s), .link(let s): b.setString(s, forType: .string)
        case .files(let f): b.writeObjects(f as [NSURL])
        case .image(let d): if let i = NSImage(data: d) { b.writeObjects([i]) }
        }
        seen = b.changeCount
        justCopied = c.id
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.2) { if self.justCopied == c.id { self.justCopied = nil } }
    }
    func remove(_ c: Copy) { take([c]) }
    func clear() { take(list.filter { !pinned.contains($0.id) }) }
    private func take(_ gone: [Copy]) {
        let ids = Set(gone.map(\.id)), kept = pinned.intersection(ids)
        guard list.contains(where: { ids.contains($0.id) }) else { return }
        list.removeAll { ids.contains($0.id) }; pinned.subtract(ids)
        Undo.shared.keep(.copies) { [weak self] in
            guard let self else { return }
            // What was copied again meanwhile is there already.
            let l = gone.filter { g in !self.list.contains { $0.kind == g.kind } }
            self.list += l; self.pinned.formUnion(kept.intersection(l.map(\.id))); self.sort()
        }
    }
}

// MARK: Shelf

/// Files that were dropped on the notch, to be dragged out again somewhere else. The files stay where they are.
final class Shelf: ObservableObject {
    @Published var files: [URL] = []
    init() { files = (UserDefaults.standard.stringArray(forKey: "shelf") ?? []).map { URL(fileURLWithPath: $0) }.filter { FileManager.default.fileExists(atPath: $0.path) } }
    func add(_ list: [URL]) { for u in list where !files.contains(u) { files.append(u) }; save() }
    /// Only out of the tray. The file itself stays where it is.
    func remove(_ u: URL) { take([u]) }
    func clear() { take(files) }
    private func take(_ l: [URL]) {
        let gone = files.enumerated().filter { l.contains($0.element) }.map { (at: $0.offset, one: $0.element) }
        guard !gone.isEmpty else { return }
        files.removeAll { l.contains($0) }; save()
        Undo.shared.keep(.shelf) { [weak self] in guard let self else { return }; self.files = Places.back(self.files, gone); self.save() }
    }
    func move(_ u: URL, to other: URL) { files = Places.move(files, u, to: other); save() }
    func share() { NSSharingService(named: .sendViaAirDrop)?.perform(withItems: files) }
    private func save() { UserDefaults.standard.set(files.map(\.path), forKey: "shelf") }
}

// MARK: Timer

final class Countdown: ObservableObject {
    @Published private(set) var ends: Date?
    /// What's left while it stands still.
    @Published private(set) var held: Double?
    @Published private(set) var total = 0.0
    var onDone: (() -> Void)?
    private var alarm: Timer?

    var active: Bool { ends != nil || held != nil }
    func left(_ now: Date = Date()) -> Double { max(0, held ?? ends?.timeIntervalSince(now) ?? 0) }
    func start(_ s: Double) { total = s; held = nil; run(s) }
    func add(_ s: Double) { let n = left() + s; total = max(total, n); if held != nil { held = n } else { run(n) } }
    func toggle() { if let h = held { held = nil; run(h) } else if ends != nil { held = left(); ends = nil; alarm?.invalidate() } }
    func stop() { ends = nil; held = nil; total = 0; alarm?.invalidate() }
    private func run(_ s: Double) {
        ends = Date().addingTimeInterval(s)
        alarm?.invalidate()
        let t = Timer(fire: ends!, interval: 0, repeats: false) { [weak self] _ in
            self?.stop()
            Chime.ring()
            self?.onDone?()
        }
        RunLoop.main.add(t, forMode: .common)
        alarm = t
    }
    static func text(_ s: Double) -> String {
        let n = Int(s.rounded(.up))
        return n >= 3600 ? String(format: "%d:%02d:%02d", n / 3600, n / 60 % 60, n % 60) : String(format: "%d:%02d", n / 60, n % 60)
    }
}

// MARK: Controls

final class Controls: ObservableObject {
    @Published var volume: Float = 0
    @Published var muted = false
    @Published var brightness: Float?
    @Published var dark = false
    @Published var micMuted: Bool?
    @Published var awake = false
    @Published private(set) var wifi: Bool?
    private var assertion: IOPMAssertionID = 0

    /// The Mac also changes between dark and light on its own, or in its settings.
    init() {
        DistributedNotificationCenter.default().addObserver(forName: Notification.Name("AppleInterfaceThemeChangedNotification"), object: nil, queue: .main) { [weak self] _ in self?.look() }
    }
    func look() { let d = Private.dark; if d != dark { dark = d } }

    private static let queue = DispatchQueue(label: "controls", qos: .userInitiated)
    /// Goes up with every change made here, so that an answer from before it is left alone.
    private var turn = 0
    /// Asks macOS beside the main thread: sound and Wi-Fi can take their time to answer, and the notch opens meanwhile.
    func refresh() {
        let mine = turn
        Self.queue.async { [weak self] in
            let o = Self.device(kAudioHardwarePropertyDefaultOutputDevice), i = Self.device(kAudioHardwarePropertyDefaultInputDevice)
            let v: Float = Self.get(o, Self.main, kAudioDevicePropertyScopeOutput) ?? 0
            let m = (Self.get(o, kAudioDevicePropertyMute, kAudioDevicePropertyScopeOutput) as UInt32? ?? 0) != 0
            let mic = (Self.get(i, kAudioDevicePropertyMute, kAudioDevicePropertyScopeInput) as UInt32?).map { $0 != 0 }, w = Radio.wifi
            DispatchQueue.main.async {
                guard let self, self.turn == mine else { return }
                // Only what's different, because every change draws the notch anew.
                let b = Private.brightness
                if self.volume != v { self.volume = v }
                if self.muted != m { self.muted = m }
                if self.brightness != b { self.brightness = b }
                if self.wifi != w { self.wifi = w }
                if self.micMuted != mic { self.micMuted = mic }
                self.look()
            }
        }
    }
    /// At once, for the keys that mute it.
    func askMic() { micMuted = (Self.get(input, kAudioDevicePropertyMute, kAudioDevicePropertyScopeInput) as UInt32?).map { $0 != 0 } }
    func setVolume(_ v: Float) {
        turn += 1
        volume = v
        Self.set(output, Self.main, kAudioDevicePropertyScopeOutput, v)
        if v > 0, muted { muted = false; Self.set(output, kAudioDevicePropertyMute, kAudioDevicePropertyScopeOutput, UInt32(0)) }
    }
    /// Both at once, for the volume keys. Only what changes is written.
    func apply(_ v: Float, muted m: Bool) {
        turn += 1
        let now = Self.level
        volume = v; muted = m
        if now?.0 != v { Self.set(output, Self.main, kAudioDevicePropertyScopeOutput, v) }
        if now?.1 != m { Self.set(output, kAudioDevicePropertyMute, kAudioDevicePropertyScopeOutput, UInt32(m ? 1 : 0)) }
    }
    /// Whether the speaker lets its volume, or its mute, be set. Many screens on HDMI don't.
    static func canSet(mute: Bool) -> Bool {
        let d = device(kAudioHardwarePropertyDefaultOutputDevice)
        var a = AudioObjectPropertyAddress(mSelector: mute ? kAudioDevicePropertyMute : main, mScope: kAudioDevicePropertyScopeOutput, mElement: kAudioObjectPropertyElementMain), can: DarwinBoolean = false
        return d != 0 && AudioObjectHasProperty(d, &a) && AudioObjectIsPropertySettable(d, &a, &can) == noErr && can.boolValue
    }
    func toggleMute() { turn += 1; muted.toggle(); Self.set(output, kAudioDevicePropertyMute, kAudioDevicePropertyScopeOutput, UInt32(muted ? 1 : 0)) }
    func setBrightness(_ v: Float) { turn += 1; brightness = v; Private.brightness = v }
    func toggleDark() { dark.toggle(); Private.dark = dark }
    func toggleMic() {
        guard let m = micMuted else { return }
        turn += 1; micMuted = !m
        Self.set(input, kAudioDevicePropertyMute, kAudioDevicePropertyScopeInput, UInt32(m ? 0 : 1))
    }
    func toggleAwake() {
        if awake { IOPMAssertionRelease(assertion); awake = false } else {
            awake = IOPMAssertionCreateWithName(kIOPMAssertionTypePreventUserIdleDisplaySleep as CFString, IOPMAssertionLevel(kIOPMAssertionLevelOn), "Stay awake" as CFString, &assertion) == kIOReturnSuccess
        }
    }
    /// The switch moves at once. macOS takes a moment, and if it refuses, the switch goes back.
    func toggleWifi(then: @escaping (Bool) -> Void) {
        guard let w = wifi else { return then(false) }
        turn += 1; wifi = !w
        // Behind the same queue as the questions, so none of them can answer with how it was before.
        Self.queue.async { [weak self] in
            let ok = Radio.setWifi(!w)
            DispatchQueue.main.async { if !ok, self?.wifi == !w { self?.wifi = w }; then(ok) }
        }
    }
    func pretend(wifi: Bool?) { self.wifi = wifi }
    /// The volume and whether it's muted, for telling that it changed.
    static var level: (Float, Bool)? {
        let d = device(kAudioHardwarePropertyDefaultOutputDevice)
        guard let v: Float = get(d, main, kAudioDevicePropertyScopeOutput) else { return nil }
        return (v, (get(d, kAudioDevicePropertyMute, kAudioDevicePropertyScopeOutput) as UInt32? ?? 0) != 0)
    }
    func screenshot() { NSWorkspace.shared.open(URL(fileURLWithPath: "/System/Applications/Utilities/Screenshot.app")) }

    // kAudioHardwareServiceDeviceProperty_VirtualMainVolume, which is the slider macOS itself shows.
    static let main = AudioObjectPropertySelector(0x766D7663)
    private var output: AudioObjectID { Self.device(kAudioHardwarePropertyDefaultOutputDevice) }
    private var input: AudioObjectID { Self.device(kAudioHardwarePropertyDefaultInputDevice) }
    private static func device(_ which: AudioObjectPropertySelector) -> AudioObjectID {
        var a = AudioObjectPropertyAddress(mSelector: which, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
        var id = AudioObjectID(0), size = UInt32(MemoryLayout<AudioObjectID>.size)
        AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &a, 0, nil, &size, &id)
        return id
    }
    private static func get<T: Numeric>(_ d: AudioObjectID, _ what: AudioObjectPropertySelector, _ scope: AudioObjectPropertyScope) -> T? {
        var a = AudioObjectPropertyAddress(mSelector: what, mScope: scope, mElement: kAudioObjectPropertyElementMain), v = T.zero, size = UInt32(MemoryLayout<T>.size)
        guard d != 0, AudioObjectHasProperty(d, &a), AudioObjectGetPropertyData(d, &a, 0, nil, &size, &v) == noErr else { return nil }
        return v
    }
    private static func set<T: Numeric>(_ d: AudioObjectID, _ what: AudioObjectPropertySelector, _ scope: AudioObjectPropertyScope, _ value: T) {
        var a = AudioObjectPropertyAddress(mSelector: what, mScope: scope, mElement: kAudioObjectPropertyElementMain), v = value
        if d != 0, AudioObjectHasProperty(d, &a) { AudioObjectSetPropertyData(d, &a, 0, nil, UInt32(MemoryLayout<T>.size), &v) }
    }
}
