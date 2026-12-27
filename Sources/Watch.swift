import AppKit
import ApplicationServices
import CoreAudio
import CoreMediaIO
import CoreWLAN
import IOKit
import SwiftUI

/// Notices what happens on the Mac, for the pop-ups and the small signs of the closed notch. Nothing here asks for a
/// permission, except reading other apps' notifications.
final class Watch: ObservableObject {
    /// Whether some app uses them right now.
    @Published private(set) var mic = false
    @Published private(set) var camera = false
    /// How far the downloads are that are coming in, or nil if there are none. Below 0 when the browser doesn't tell.
    @Published private(set) var loading: Double?

    var onVolume: ((Float, Bool) -> Void)?, onCaps: ((Bool) -> Void)?, onFile: ((URL) -> Void)?, onDevices: (() -> Void)?, onNotice: ((Notice) -> Bool)?
    /// Every two seconds, for what has to notice that a permission came or went.
    var onLook: (() -> Void)?
    private var timer: Timer?, caps = false, heard: (Float, Bool)?, speaker = AudioObjectID(0), ports: IONotificationPortRef?, devices: DispatchWorkItem?
    private var subscriber: Any?, coming: [ObjectIdentifier: Progress] = [:], alerts: Notices?
    private var volumeListener: AudioObjectPropertyListenerBlock?
    /// Sound and camera can take their time to answer, so they're asked beside the main thread.
    private let queue = DispatchQueue(label: "watch", qos: .utility)
    private var asking = false

    func start() {
        caps = Self.capsLock
        let t = Timer(timeInterval: 0.4, repeats: true) { [weak self] _ in self?.look() }
        t.tolerance = 0.15
        RunLoop.main.add(t, forMode: .common); timer = t
        followSpeaker()
        for what in [kAudioHardwarePropertyDefaultOutputDevice, kAudioHardwarePropertyDevices] {
            var a = Sound.address(what)
            AudioObjectAddPropertyListenerBlock(Sound.system, &a, .main) { [weak self] _, _ in self?.followSpeaker(); self?.stir() }
        }
        // Browsers say this so that the Dock can show it.
        DistributedNotificationCenter.default().addObserver(forName: .init("com.apple.DownloadFileFinished"), object: nil, queue: .main) { [weak self] n in
            if let p = n.object as? String, p.hasPrefix("/") { self?.onFile?(URL(fileURLWithPath: p)) }
        }
        if let folder = FileManager.default.urls(for: .downloadsDirectory, in: .userDomainMask).first {
            subscriber = Progress.addSubscriber(forFileURL: folder) { [weak self] p in
                let id = ObjectIdentifier(p)
                DispatchQueue.main.async { self?.coming[id] = p; self?.count() }
                return { DispatchQueue.main.async { self?.coming[id] = nil; self?.count() } }
            }
        }
        followPlugs()
    }

    static var capsLock: Bool { CGEventSource.flagsState(.combinedSessionState).contains(.maskAlphaShift) }

    private var turn = 0
    private func look() {
        let c = Self.capsLock
        if c != caps { caps = c; onCaps?(c) }
        turn += 1
        if turn % 5 == 0 { onLook?() }
        // One question at a time, so a slow answer doesn't pile up more of them.
        if turn % 4 == 0, !asking {
            asking = true
            queue.async { [weak self] in
                let m = Self.listening, k = Self.watching
                DispatchQueue.main.async {
                    guard let self else { return }
                    self.asking = false
                    // The pictures of the build machine say themselves what's in use.
                    guard self.timer?.isValid == true else { return }
                    if m != self.mic { withAnimation(.small) { self.mic = m } }
                    if k != self.camera { withAnimation(.small) { self.camera = k } }
                }
            }
        }
        if !coming.isEmpty { count() }
    }
    private func count() {
        let l = coming.values.filter { !$0.isFinished && !$0.isCancelled }, known = l.filter { !$0.isIndeterminate }
        let v: Double? = l.isEmpty ? nil : known.isEmpty ? -1 : known.map(\.fractionCompleted).reduce(0, +) / Double(known.count)
        if v != loading { withAnimation(.small) { loading = v } }
    }

    // MARK: Sound

    private func followSpeaker() {
        let d: AudioObjectID = Sound.get(Sound.system, kAudioHardwarePropertyDefaultOutputDevice, 0) ?? 0
        if d == speaker { return }
        let parts: [AudioObjectPropertySelector] = [Controls.main, kAudioDevicePropertyMute]
        func each(_ go: (inout AudioObjectPropertyAddress) -> Void) { for p in parts { var a = AudioObjectPropertyAddress(mSelector: p, mScope: kAudioDevicePropertyScopeOutput, mElement: kAudioObjectPropertyElementMain); go(&a) } }
        if let l = volumeListener, speaker != 0 { each { AudioObjectRemovePropertyListenerBlock(speaker, &$0, .main, l) } }
        speaker = d
        if d == 0 { return }
        heard = Controls.level
        let l: AudioObjectPropertyListenerBlock = { [weak self] _, _ in
            guard let self, let now = Controls.level else { return }
            if let h = self.heard, abs(h.0 - now.0) < 0.004, h.1 == now.1 { return }
            self.heard = now
            self.onVolume?(now.0, now.1)
        }
        volumeListener = l
        each { if AudioObjectHasProperty(d, &$0) { AudioObjectAddPropertyListenerBlock(d, &$0, .main, l) } }
    }

    /// The volume was just changed from here and has been shown, so the change that macOS tells of next isn't news.
    func heardVolume() { heard = Controls.level }

    private static var listening: Bool {
        func streams(_ d: AudioObjectID, _ scope: AudioObjectPropertyScope) -> Bool {
            var a = Sound.address(kAudioDevicePropertyStreams), size = UInt32(0)
            a.mScope = scope
            return AudioObjectGetPropertyDataSize(d, &a, 0, nil, &size) == noErr && size > 0
        }
        var both = false
        for d in Sound.list(Sound.system, kAudioHardwarePropertyDevices) {
            guard (Sound.get(d, kAudioDevicePropertyDeviceIsRunningSomewhere, UInt32(0)) ?? 0) != 0, streams(d, kAudioObjectPropertyScopeInput),
                  // The bars that follow the sound listen to a made-up device like this, not to a microphone.
                  Sound.get(d, kAudioDevicePropertyTransportType, UInt32(0)) != kAudioDeviceTransportTypeAggregate else { continue }
            if !streams(d, kAudioObjectPropertyScopeOutput) { return true }
            both = true
        }
        // A headset that is one device for both also runs while it only plays, so the apps have to tell.
        guard both, #available(macOS 14.4, *) else { return false }
        return Sound.list(Sound.system, kAudioHardwarePropertyProcessObjectList).contains {
            (Sound.get($0, kAudioProcessPropertyIsRunningInput, UInt32(0)) ?? 0) != 0 && Sound.get($0, kAudioProcessPropertyPID, pid_t(-1)) != getpid()
        }
    }
    /// The names of the apps that record from a microphone right now. Asked only when someone points at the dot.
    /// Empty before macOS 14.4, which doesn't tell. No app can learn who uses the camera.
    static func micUsers() -> [String] {
        guard #available(macOS 14.4, *) else { return [] }
        var names: [String] = []
        for o in Sound.list(Sound.system, kAudioHardwarePropertyProcessObjectList) {
            guard (Sound.get(o, kAudioProcessPropertyIsRunningInput, UInt32(0)) ?? 0) != 0, let pid = Sound.get(o, kAudioProcessPropertyPID, pid_t(-1)), pid != getpid(),
                  let name = Mixer.owner(of: pid)?.localizedName, !names.contains(name) else { continue }
            names.append(name)
        }
        return names
    }
    private static var watching: Bool {
        var a = CMIOObjectPropertyAddress(mSelector: CMIOObjectPropertySelector(kCMIOHardwarePropertyDevices), mScope: CMIOObjectPropertyScope(kCMIOObjectPropertyScopeGlobal), mElement: CMIOObjectPropertyElement(kCMIOObjectPropertyElementMain))
        var size = UInt32(0), used = UInt32(0)
        guard CMIOObjectGetPropertyDataSize(CMIOObjectID(kCMIOObjectSystemObject), &a, 0, nil, &size) == 0, size > 0 else { return false }
        var ids = [CMIOObjectID](repeating: 0, count: Int(size) / MemoryLayout<CMIOObjectID>.size)
        guard CMIOObjectGetPropertyData(CMIOObjectID(kCMIOObjectSystemObject), &a, 0, nil, size, &used, &ids) == 0 else { return false }
        a.mSelector = CMIOObjectPropertySelector(kCMIODevicePropertyDeviceIsRunningSomewhere)
        return ids.contains { id in
            var on = UInt32(0), n = UInt32(0)
            return CMIOObjectGetPropertyData(id, &a, 0, nil, UInt32(MemoryLayout<UInt32>.size), &n, &on) == 0 && on != 0
        }
    }

    // MARK: Things that come and go

    /// Keyboards, mice and controllers show up in macOS' list of parts. Headphones are heard of above.
    private func followPlugs() {
        guard let port = IONotificationPortCreate(kIOMainPortDefault) else { return }
        ports = port
        IONotificationPortSetDispatchQueue(port, .main)
        let me = Unmanaged.passUnretained(self).toOpaque()
        for when in [kIOFirstMatchNotification, kIOTerminatedNotification] {
            var list: io_iterator_t = 0
            let call: IOServiceMatchingCallback = { me, list in
                while case let s = IOIteratorNext(list), s != 0 { IOObjectRelease(s) }
                if let me { Unmanaged<Watch>.fromOpaque(me).takeUnretainedValue().stir() }
            }
            if IOServiceAddMatchingNotification(port, when, IOServiceMatching("IOHIDDevice"), call, me, &list) == KERN_SUCCESS {
                // It only tells more once these have been taken.
                while case let s = IOIteratorNext(list), s != 0 { IOObjectRelease(s) }
            }
        }
    }
    /// One device makes several of these at once, and takes a moment to say how full its battery is.
    private func stir() {
        devices?.cancel()
        let w = DispatchWorkItem { [weak self] in self?.onDevices?() }
        devices = w
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.6, execute: w)
    }

    // MARK: Notifications

    /// Only with the permission under Accessibility, because macOS has no other way.
    func readNotices(_ on: Bool) {
        if on, alerts == nil, Typist.allowed { alerts = Notices { [weak self] n in self?.onNotice?(n) ?? false } } else if !on { alerts = nil }
    }
    /// Whether the banner itself stays out of sight while the notch shows it.
    func hideBanners(_ on: Bool) { alerts?.hides = on }
    /// The same as a click on the banner of this notification, so its app hears of it and goes to what it was about.
    /// False when the banner is gone already.
    func pressNotice(_ n: Notice?) -> Bool { n.flatMap { alerts?.press($0) } ?? false }
    /// Puts everything back where macOS had it.
    func leaveBanners() { alerts?.back() }
    func pretend(mic: Bool, camera: Bool, loading: Double?) { timer?.invalidate(); (self.mic, self.camera, self.loading) = (mic, camera, loading) }
}

/// Something another app wanted to say.
struct Notice: Equatable {
    var app: String, title: String, text: String
    /// What came after the title, each line by itself. A mail's subject is the first, and the rest is left out.
    var more: [String] = []
    static func == (a: Notice, b: Notice) -> Bool { a.app == b.app && a.title == b.title && a.text == b.text }

    /// macOS describes a banner as "Mail, Anna, Lunch?, See you at noon", and has the words of it one by one as well.
    static func read(_ description: String, _ words: [String]) -> Notice? {
        let w = words.map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty }
        guard let title = w.first else {
            let parts = description.components(separatedBy: ", ").filter { !$0.isEmpty }
            return parts.count < 2 ? nil : Notice(app: parts[0], title: parts[1], text: parts.dropFirst(2).joined(separator: ", "), more: Array(parts.dropFirst(2)))
        }
        var app = ""
        if let r = description.range(of: ", " + title) { app = String(description[..<r.lowerBound]) } else if let first = description.components(separatedBy: ", ").first, first != title { app = first }
        return Notice(app: app, title: title, text: w.dropFirst().joined(separator: " "), more: Array(w.dropFirst()))
    }
}

/// Reads the banners that macOS shows, at the moment they appear.
final class Notices {
    private var observer: AXObserver?, center: AXUIElement?, came: (Notice) -> Bool, last: (Notice, Date)?, started: NSObjectProtocol?
    /// macOS has no switch for showing banners somewhere else, but their window can be moved. So it goes beside the screens
    /// for as long as the banner lasts, and macOS still puts it into its list afterwards. One with buttons to answer stays where it is.
    var hides = false { didSet { if !hides { back() } } }
    private var away: (window: AXUIElement, from: CGPoint)?, minder: Timer?, kept: [(notice: Notice, banner: AXUIElement)] = [], taken = false, there: [Notice] = []

    /// - Parameter came: Says whether the notch shows it.
    init(_ came: @escaping (Notice) -> Bool) {
        self.came = came
        attach()
        // It can be started anew by macOS.
        started = NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didLaunchApplicationNotification, object: nil, queue: .main) { [weak self] n in
            if (n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication)?.bundleIdentifier == Self.id { self?.attach() }
        }
    }
    deinit {
        back()
        if let started { NSWorkspace.shared.notificationCenter.removeObserver(started) }
        if let observer { CFRunLoopRemoveSource(CFRunLoopGetMain(), AXObserverGetRunLoopSource(observer), .commonModes) }
    }
    private static let id = "com.apple.notificationcenterui"

    private func attach() {
        guard let p = NSRunningApplication.runningApplications(withBundleIdentifier: Self.id).first?.processIdentifier else { return }
        var o: AXObserver?
        let me = Unmanaged.passUnretained(self).toOpaque()
        guard AXObserverCreate(p, { _, _, _, me in if let me { Unmanaged<Notices>.fromOpaque(me).takeUnretainedValue().stirred() } }, &o) == .success, let o else { return }
        let c = AXUIElementCreateApplication(p)
        AXUIElementSetMessagingTimeout(c, 0.4)
        for n in [kAXWindowCreatedNotification, kAXCreatedNotification, "AXLayoutChanged"] { AXObserverAddNotification(o, c, n as CFString, me) }
        CFRunLoopAddSource(CFRunLoopGetMain(), AXObserverGetRunLoopSource(o), .commonModes)
        (observer, center) = (o, c); look(news: false)
    }

    private static func get(_ e: AXUIElement, _ what: String) -> CFTypeRef? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, what as CFString, &v) == .success ? v : nil }
    private static func inside(_ e: AXUIElement) -> [AXUIElement] { get(e, kAXChildrenAttribute) as? [AXUIElement] ?? [] }

    /// The banners and alerts that are there now, each with its window and whether it waits for an answer.
    private func shown() -> [(AXUIElement, AXUIElement, Bool)] {
        guard let center else { return [] }
        var found: [(AXUIElement, AXUIElement, Bool)] = [], left = 150
        func walk(_ e: AXUIElement, _ deep: Int, _ w: AXUIElement) {
            left -= 1
            if left < 0 || deep > 9 { return }
            if let s = Self.get(e, kAXSubroleAttribute) as? String, s.hasPrefix("AXNotificationCenter"), s.contains("Banner") || s.contains("Alert") { found.append((e, w, s.contains("Alert"))); return }
            for c in Self.inside(e) { walk(c, deep + 1, w) }
        }
        for w in Self.get(center, kAXWindowsAttribute) as? [AXUIElement] ?? [] { walk(w, 0, w) }
        return found
    }
    private static func read(_ one: AXUIElement) -> Notice? {
        var words: [String] = []
        func collect(_ e: AXUIElement, _ deep: Int) {
            if deep > 5 || words.count > 5 { return }
            if get(e, kAXRoleAttribute) as? String == kAXStaticTextRole { if let t = get(e, kAXValueAttribute) as? String { words.append(t) } }
            for c in inside(e) { collect(c, deep + 1) }
        }
        collect(one, 0)
        return Notice.read(get(one, kAXDescriptionAttribute) as? String ?? "", words)
    }

    private var looked = Date.distantPast, waiting = false
    /// While a banner slides, macOS tells of a change many times in a row, and each look asks it many questions on the main thread.
    /// The first one is looked at right away, and the rest of a burst together a moment later.
    private func stirred() {
        if waiting { return }
        let wait = 0.03 + looked.timeIntervalSinceNow
        if wait <= 0 { look(); looked = Date(); return }
        waiting = true
        DispatchQueue.main.asyncAfter(deadline: .now() + wait) { [weak self] in
            guard let self else { return }
            self.waiting = false; self.look(); self.looked = Date()
        }
    }

    /// - Parameter news: Without it, what's there already just counts as seen.
    private func look(news: Bool = true) {
        guard center != nil else { return }
        // With the whole list open there are many, and none of them is news.
        let found = shown()
        guard let window = found.first?.1, found.count < 4 else { if found.isEmpty { there = [] }; back(); return }
        let all = found.compactMap { f in Self.read(f.0).map { ($0, f.0) } }, asks = found.contains(where: \.2)
        // One that stays until it's answered can sit above the new one.
        let new = all.first { n in !there.contains(n.0) && !(last.map { $0.0 == n.0 && Date().timeIntervalSince($0.1) < 12 } ?? false) }
        there = all.map(\.0)
        guard news else { return }
        if let new { last = (new.0, Date()); kept = Array(kept.suffix(19)) + [(notice: new.0, banner: new.1)]; taken = came(new.0) }
        if taken, !asks, !all.isEmpty { move(window) } else { back() }
    }

    /// Presses the banner this was read from, also while it's beside the screens. macOS may have drawn it anew, or it's in
    /// the open list, so otherwise the one that says the same. A pile of several only unfolds when pressed, so that doesn't count.
    func press(_ n: Notice) -> Bool {
        let own = kept.last { $0.notice == n && Self.read($0.banner) == n }?.banner
        guard let e = own ?? shown().first(where: { Self.read($0.0) == n })?.0,
              (Self.get(e, kAXSubroleAttribute) as? String)?.contains("Stack") != true else { return false }
        return AXUIElementPerformAction(e, kAXPressAction as CFString) == .success
    }

    private static func put(_ w: AXUIElement, _ p: CGPoint) -> Bool {
        var p = p
        guard let v = AXValueCreate(.cgPoint, &p) else { return false }
        return AXUIElementSetAttributeValue(w, kAXPositionAttribute as CFString, v) == .success
    }
    private static func place(_ w: AXUIElement) -> CGPoint? {
        guard let v = get(w, kAXPositionAttribute), CFGetTypeID(v) == AXValueGetTypeID() else { return nil }
        var p = CGPoint.zero
        return AXValueGetValue(v as! AXValue, .cgPoint, &p) ? p : nil
    }
    private func move(_ w: AXUIElement) {
        let right = NSScreen.screens.map(\.frame.maxX).max() ?? 0
        guard hides, let p = Self.place(w), p.x < right else { return }
        if away == nil { away = (w, p) }
        guard Self.put(w, CGPoint(x: right + 40, y: p.y)) else { away = nil; return }
        minder?.invalidate()
        // Back as soon as it's over, or when somebody opens the whole list.
        minder = Timer.scheduledTimer(withTimeInterval: 0.25, repeats: true) { [weak self] _ in self?.mind() }
    }
    private func mind() {
        guard let a = away else { minder?.invalidate(); minder = nil; return }
        var banners = 0, list = false, left = 150
        func walk(_ e: AXUIElement, _ deep: Int) {
            left -= 1
            if left < 0 || deep > 9 { return }
            // The place for the widgets is always there, and empty while the list is closed.
            if let id = Self.get(e, kAXIdentifierAttribute) as? String, id.hasPrefix("widget"), id != "widgets-overlay-view" || !Self.inside(e).isEmpty { list = true; return }
            if let s = Self.get(e, kAXSubroleAttribute) as? String, s.hasPrefix("AXNotificationCenter"), s.contains("Banner") || s.contains("Alert") { banners += 1; if s.contains("Stack") { list = true }; return }
            for c in Self.inside(e) { walk(c, deep + 1) }
        }
        walk(a.window, 0)
        if banners == 0 || banners > 3 || list { back() }
    }
    func back() {
        minder?.invalidate(); minder = nil
        if let a = away { _ = Self.put(a.window, a.from) }
        away = nil
    }
}

/// The switches for Wi-Fi and Bluetooth.
enum Radio {
    /// Nil where there is none.
    static var wifi: Bool? { CWWiFiClient.shared().interface()?.powerOn() }
    static func setWifi(_ on: Bool) -> Bool { do { try CWWiFiClient.shared().interface()?.setPower(on); return true } catch { Log.add("Wi-Fi: \(error.localizedDescription)"); return false } }

    private static func find<T>(_ name: String, as: T.Type) -> T? {
        guard let h = dlopen("/System/Library/Frameworks/IOBluetooth.framework/IOBluetooth", RTLD_LAZY), let s = dlsym(h, name) else { return nil }
        return unsafeBitCast(s, to: T.self)
    }
    // macOS has no public way for this one.
    static var bluetooth: Bool? { find("IOBluetoothPreferenceGetControllerPowerState", as: (@convention(c) () -> Int32).self).map { $0() != 0 } }
    static func setBluetooth(_ on: Bool) { find("IOBluetoothPreferenceSetControllerPowerState", as: (@convention(c) (Int32) -> Void).self)?(on ? 1 : 0) }
}

/// Listens to what the Mac plays, so that the bars in the notch move with it. Only with macOS' permission, and nothing
/// is kept: from every moment only four numbers stay.
final class Beat {
    static let shared = Beat()
    /// Deep, low, middle and high.
    private let levels = UnsafeMutablePointer<Float>.allocate(capacity: 4)
    private var tap = AudioObjectID(kAudioObjectUnknown), box = AudioObjectID(kAudioObjectUnknown), proc: AudioDeviceIOProcID?
    private(set) var on = false
    private let queue = DispatchQueue(label: "beat")
    init() { levels.initialize(repeating: 0, count: 4) }

    subscript(_ i: Int) -> Double { Double(levels[i]) }

    func follow(_ wanted: Bool) {
        guard #available(macOS 14.4, *) else { return }
        let want = wanted && Permission.sound == .yes
        if want == on { return }
        on = want
        queue.async { if want { self.begin() } else { self.end() } }
    }

    @available(macOS 14.4, *) private func begin() {
        end()
        let d = CATapDescription(stereoGlobalTapButExcludeProcesses: [])
        d.uuid = UUID(); d.isPrivate = true; d.name = "FaceNotch bars"
        guard AudioHardwareCreateProcessTap(d, &tap) == noErr, let speaker: AudioObjectID = Sound.get(Sound.system, kAudioHardwarePropertyDefaultOutputDevice, 0), let uid = Sound.text(speaker, kAudioDevicePropertyDeviceUID) else { fail(); return }
        let parts: [String: Any] = [
            kAudioAggregateDeviceNameKey: "FaceNotch bars", kAudioAggregateDeviceUIDKey: UUID().uuidString, kAudioAggregateDeviceMainSubDeviceKey: uid,
            kAudioAggregateDeviceIsPrivateKey: true, kAudioAggregateDeviceIsStackedKey: false, kAudioAggregateDeviceTapAutoStartKey: true,
            kAudioAggregateDeviceSubDeviceListKey: [[kAudioSubDeviceUIDKey: uid]],
            kAudioAggregateDeviceTapListKey: [[kAudioSubTapUIDKey: d.uuid.uuidString, kAudioSubTapDriftCompensationKey: true]]]
        guard AudioHardwareCreateAggregateDevice(parts as CFDictionary, &box) == noErr else { fail(); return }
        for _ in 0..<50 where (Sound.get(box, kAudioDevicePropertyDeviceIsAlive, UInt32(0)) ?? 0) == 0 { usleep(10_000) }
        let l = levels, state = UnsafeMutablePointer<Float>.allocate(capacity: 3)
        state.initialize(repeating: 0, count: 3)
        let ok = AudioDeviceCreateIOProcIDWithBlock(&proc, box, nil) { _, input, _, output, _ in
            let outs = UnsafeMutableAudioBufferListPointer(output)
            for i in 0..<outs.count { if let p = outs[i].mData { memset(p, 0, Int(outs[i].mDataByteSize)) } }
            let ins = UnsafeMutableAudioBufferListPointer(UnsafeMutablePointer(mutating: input))
            guard ins.count > 0, let from = ins[ins.count - 1].mData?.assumingMemoryBound(to: Float.self) else { return }
            let ch = max(1, Int(ins[ins.count - 1].mNumberChannels))
            Beat.hear(from, Int(ins[ins.count - 1].mDataByteSize) / 4 / ch, ch, state, l)
        }
        guard ok == noErr, AudioDeviceStart(box, proc) == noErr else { fail(); return }
    }
    /// Splits the sound with three simple filters. Runs on the sound thread.
    static func hear(_ from: UnsafePointer<Float>, _ n: Int, _ ch: Int, _ s: UnsafeMutablePointer<Float>, _ l: UnsafeMutablePointer<Float>) {
        guard n > 0 else { return }
        var sum: (Float, Float, Float, Float) = (0, 0, 0, 0)
        for i in 0..<n {
            let x = from[i * ch]
            s[0] += (x - s[0]) * 0.02; s[1] += (x - s[1]) * 0.09; s[2] += (x - s[2]) * 0.35 // about 150, 700 and 3000 Hz
            let a = s[0], b = s[1] - s[0], c = s[2] - s[1], d = x - s[2]
            sum.0 += a * a; sum.1 += b * b; sum.2 += c * c; sum.3 += d * d
        }
        func put(_ i: Int, _ v: Float, _ loud: Float) {
            let now = min(1, sqrtf(sqrtf(v / Float(n))) * loud)
            l[i] = max(now, l[i] * 0.86) // up at once, down slowly
        }
        put(0, sum.0, 1.5); put(1, sum.1, 1.6); put(2, sum.2, 1.9); put(3, sum.3, 2.3)
    }
    private func fail() {
        Log.add("Couldn't listen for the bars"); end()
        // Or the bars would stand flat from now on, and it would never be tried again.
        DispatchQueue.main.async { self.on = false }
    }
    private func end() {
        if #available(macOS 14.4, *) {
            if let proc { AudioDeviceStop(box, proc); AudioDeviceDestroyIOProcID(box, proc) }
            if box != kAudioObjectUnknown { AudioHardwareDestroyAggregateDevice(box) }
            if tap != kAudioObjectUnknown { AudioHardwareDestroyProcessTap(tap) }
        }
        (proc, box, tap) = (nil, AudioObjectID(kAudioObjectUnknown), AudioObjectID(kAudioObjectUnknown))
        for i in 0..<4 { levels[i] = 0 }
    }
}
