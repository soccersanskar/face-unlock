import AppKit
import AudioToolbox
import CoreAudio
import SwiftUI

/// One app that makes sound, with the volume it has here.
struct AppVolume: Identifiable, Equatable {
    var id: String, name: String, path: String
    var level = 1.0, muted = false, playing = false
    var gain: Float { muted ? 0 : Float(level * level) }
}

/// The volume of each app. macOS has no such setting, but since 14.4 it lets an app take over the sound of another
/// one: it's silenced where it was, and played again from here, at the volume that was chosen. Only apps that aren't
/// at 100% are taken over, so everything else sounds exactly as it did.
final class Mixer: ObservableObject {
    @Published var apps: [AppVolume] = []
    @Published private(set) var refused = false
    static var able: Bool { if #available(macOS 14.4, *) { return true }; return false }

    // Everything below belongs to the queue, because macOS takes a moment for some of it.
    private let queue = DispatchQueue(label: "mixer", qos: .userInitiated)
    private var wanted: [String: AppVolume] = [:], objects: [String: [AudioObjectID]] = [:], taps: [String: AnyObject] = [:]
    private var allowed = false, listening = false
    private var timer: Timer?, touched: [String: Date] = [:]

    /// Brings back what was set the last time, but never asks for anything by itself.
    func start() {
        let saved = UserDefaults.standard.dictionary(forKey: "appVolumes") as? [String: Double] ?? [:]
        guard Self.able, !saved.isEmpty, Permission.sound == .yes else { return }
        queue.async { [self] in
            allowed = true
            for (id, v) in saved { wanted[id] = AppVolume(id: id, name: "", path: "", level: v) }
            listen(); scan()
        }
    }

    /// Keeps the list fresh while its page is open.
    func follow(_ on: Bool) {
        timer?.invalidate(); timer = nil
        guard on, Self.able else { return }
        refused = Permission.sound == .no
        queue.async { self.listen(); self.scan() }
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in self?.queue.async { self?.scan() } }
    }

    func set(_ id: String, level: Double) { change(id) { $0.level = level; $0.muted = false } }
    func mute(_ id: String) { change(id) { $0.muted.toggle() } }

    private func change(_ id: String, _ edit: (inout AppVolume) -> Void) {
        guard let i = apps.firstIndex(where: { $0.id == id }) else { return }
        edit(&apps[i])
        let a = apps[i]
        touched[id] = Date()
        // Without the permission macOS hands over silence, and the app would just go quiet.
        Permission.askForSound { [weak self] ok in
            guard let self else { return }
            self.refused = !ok
            if !ok { if let i = self.apps.firstIndex(where: { $0.id == id }) { self.apps[i].level = 1; self.apps[i].muted = false }; return }
            self.queue.async { self.allowed = true; self.wanted[id] = a; self.apply(); self.save() }
        }
    }

    private func save() { UserDefaults.standard.set(wanted.filter { $0.value.level < 0.995 }.mapValues(\.level), forKey: "appVolumes") }

    private func listen() {
        if listening { return }
        listening = true
        for what in [kAudioHardwarePropertyProcessObjectList, kAudioHardwarePropertyDefaultOutputDevice] {
            var a = Sound.address(what)
            AudioObjectAddPropertyListenerBlock(Sound.system, &a, queue) { [weak self] _, _ in self?.scan() }
        }
    }

    private func scan() {
        guard #available(macOS 14.4, *) else { return }
        var found: [String: AppVolume] = [:], parts: [String: [AudioObjectID]] = [:]
        for o in Sound.list(Sound.system, kAudioHardwarePropertyProcessObjectList) {
            guard let pid: pid_t = Sound.get(o, kAudioProcessPropertyPID, -1), pid > 0, pid != getpid(),
                  let app = Self.owner(of: pid), let u = app.bundleURL, u.pathExtension == "app", app.processIdentifier != getpid() else { continue }
            let id = app.bundleIdentifier ?? u.path
            parts[id, default: []].append(o)
            let playing = (Sound.get(o, kAudioProcessPropertyIsRunningOutput, UInt32(0)) ?? 0) != 0
            var a = found[id] ?? wanted[id] ?? AppVolume(id: id, name: "", path: "")
            a.name = app.localizedName ?? u.deletingPathExtension().lastPathComponent; a.path = u.path
            a.playing = playing || found[id]?.playing == true
            found[id] = a
        }
        objects = parts.mapValues { $0.sorted() }
        apply()
        DispatchQueue.main.async { self.show(found) }
    }

    /// An app stays where it is in the list for as long as it runs, so nothing moves under the pointer.
    private func show(_ found: [String: AppVolume]) {
        var list = apps.compactMap { old -> AppVolume? in
            guard var a = found[old.id] else { return nil }
            if let t = touched[old.id], Date().timeIntervalSince(t) < 1.5 { a.level = old.level; a.muted = old.muted }
            return a
        }
        list += found.values.filter { a in !list.contains { $0.id == a.id } && (a.playing || a.level < 0.995 || a.muted) }.sorted { $0.name < $1.name }
        if list != apps { apps = list }
    }

    private func apply() {
        guard #available(macOS 14.4, *), allowed else { return }
        let speaker: AudioObjectID = Sound.get(Sound.system, kAudioHardwarePropertyDefaultOutputDevice, 0) ?? 0
        for id in Set(taps.keys).union(wanted.keys) {
            let a = wanted[id], o = objects[id] ?? [], old = taps[id] as? Tap
            guard let a, !o.isEmpty, speaker != 0, a.level < 0.995 || a.muted else { taps[id] = nil; continue }
            if let old, old.objects == o, old.speaker == speaker { old.gain = a.gain; continue }
            taps[id] = nil
            taps[id] = Tap(o, speaker: speaker, gain: a.gain)
        }
    }

    /// A browser plays through helpers. This finds the app that the person knows.
    private static func owner(of pid: pid_t) -> NSRunningApplication? {
        typealias F = @convention(c) (pid_t) -> pid_t
        if let s = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "responsibility_get_pid_responsible_for_pid") {
            let p = unsafeBitCast(s, to: F.self)(pid)
            if p > 0, let a = NSRunningApplication(processIdentifier: p) { return a }
        }
        return NSRunningApplication(processIdentifier: pid)
    }
}

/// Takes over the sound of some processes and plays it at another volume. Gone as soon as nothing holds it.
@available(macOS 14.4, *)
final class Tap {
    let objects: [AudioObjectID], speaker: AudioObjectID
    private var tap = AudioObjectID(kAudioObjectUnknown), box = AudioObjectID(kAudioObjectUnknown), proc: AudioDeviceIOProcID?
    /// The volume to go to, the one it has come to, and the loudest thing heard. Shared with the sound thread, which may never wait for anything.
    private let levels = UnsafeMutablePointer<Float>.allocate(capacity: 3)
    var gain: Float { get { levels[0] } set { levels[0] = newValue } }
    var reached: Float { levels[1] }
    var loudest: Float { levels[2] }

    init?(_ objects: [AudioObjectID], speaker: AudioObjectID, gain: Float) {
        (self.objects, self.speaker) = (objects, speaker)
        levels[0] = gain; levels[1] = 1; levels[2] = 0
        let d = CATapDescription(stereoMixdownOfProcesses: objects)
        d.uuid = UUID(); d.muteBehavior = .mutedWhenTapped; d.isPrivate = true; d.name = "FaceNotch volume"
        var s = AudioHardwareCreateProcessTap(d, &tap)
        guard s == noErr, let uid = Sound.text(speaker, kAudioDevicePropertyDeviceUID) else { Log.add("The sound couldn't be taken over: \(s)"); return nil }
        let parts: [String: Any] = [
            kAudioAggregateDeviceNameKey: "FaceNotch volume", kAudioAggregateDeviceUIDKey: UUID().uuidString,
            kAudioAggregateDeviceMainSubDeviceKey: uid, kAudioAggregateDeviceIsPrivateKey: true, kAudioAggregateDeviceIsStackedKey: false,
            kAudioAggregateDeviceTapAutoStartKey: true,
            kAudioAggregateDeviceSubDeviceListKey: [[kAudioSubDeviceUIDKey: uid]],
            kAudioAggregateDeviceTapListKey: [[kAudioSubTapUIDKey: d.uuid.uuidString, kAudioSubTapDriftCompensationKey: true]]]
        s = AudioHardwareCreateAggregateDevice(parts as CFDictionary, &box)
        guard s == noErr else { Log.add("The volume device couldn't be made: \(s)"); return nil }
        // It isn't always ready at once.
        for _ in 0..<50 where (Sound.get(box, kAudioDevicePropertyDeviceIsAlive, UInt32(0)) ?? 0) == 0 { usleep(10_000) }
        let l = levels
        s = AudioDeviceCreateIOProcIDWithBlock(&proc, box, nil) { _, input, _, output, _ in
            Tap.mix(UnsafeMutableAudioBufferListPointer(UnsafeMutablePointer(mutating: input)), UnsafeMutableAudioBufferListPointer(output), l)
        }
        if s == noErr { s = AudioDeviceStart(box, proc) }
        guard s == noErr else { Log.add("The volume device didn't start: \(s)"); return nil }
    }

    deinit {
        if let proc { AudioDeviceStop(box, proc); AudioDeviceDestroyIOProcID(box, proc) }
        if box != kAudioObjectUnknown { AudioHardwareDestroyAggregateDevice(box) }
        if tap != kAudioObjectUnknown { AudioHardwareDestroyProcessTap(tap) }
        levels.deallocate()
    }

    /// Runs on the sound thread. The taken sound is the last input, because a headset's microphone comes before it.
    static func mix(_ ins: UnsafeMutableAudioBufferListPointer, _ outs: UnsafeMutableAudioBufferListPointer, _ levels: UnsafeMutablePointer<Float>) {
        for i in 0..<outs.count { if let d = outs[i].mData { memset(d, 0, Int(outs[i].mDataByteSize)) } }
        guard ins.count > 0, outs.count > 0 else { return }
        let i = ins[ins.count - 1], o = outs[0], ic = Int(i.mNumberChannels), oc = Int(o.mNumberChannels)
        guard ic > 0, oc > 0, let from = i.mData?.assumingMemoryBound(to: Float.self), let to = o.mData?.assumingMemoryBound(to: Float.self) else { return }
        let second = oc == 1 && outs.count > 1 ? outs[1].mData?.assumingMemoryBound(to: Float.self) : nil
        let n = min(Int(i.mDataByteSize) / 4 / ic, Int(o.mDataByteSize) / 4 / oc), goal = levels[0]
        var now = levels[1], loud = levels[2]
        for f in 0..<n {
            now += (goal - now) * 0.002 // about 10 ms, so a change doesn't click
            loud = max(loud, abs(from[f * ic]))
            let l = from[f * ic] * now, r = ic > 1 ? from[f * ic + 1] * now : l
            if oc > 1 { to[f * oc] = l; to[f * oc + 1] = r }
            else if let second { to[f] = l; second[f] = r }
            else { to[f] = (l + r) / 2 }
        }
        levels[1] = now; levels[2] = loud
    }
}

/// Asking macOS about sound devices and the processes that use them.
enum Sound {
    static let system = AudioObjectID(kAudioObjectSystemObject)
    static func address(_ what: AudioObjectPropertySelector) -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(mSelector: what, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
    }
    static func get<T: Numeric>(_ o: AudioObjectID, _ what: AudioObjectPropertySelector, _ empty: T) -> T? {
        var a = address(what), v = empty, size = UInt32(MemoryLayout<T>.size)
        return AudioObjectGetPropertyData(o, &a, 0, nil, &size, &v) == noErr ? v : nil
    }
    static func list(_ o: AudioObjectID, _ what: AudioObjectPropertySelector) -> [AudioObjectID] {
        var a = address(what), size = UInt32(0)
        guard AudioObjectGetPropertyDataSize(o, &a, 0, nil, &size) == noErr, size > 0 else { return [] }
        var v = [AudioObjectID](repeating: 0, count: Int(size) / MemoryLayout<AudioObjectID>.size)
        guard AudioObjectGetPropertyData(o, &a, 0, nil, &size, &v) == noErr else { return [] }
        return Array(v.prefix(Int(size) / MemoryLayout<AudioObjectID>.size))
    }
    static func text(_ o: AudioObjectID, _ what: AudioObjectPropertySelector) -> String? {
        var a = address(what), v: Unmanaged<CFString>?, size = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
        guard AudioObjectGetPropertyData(o, &a, 0, nil, &size, &v) == noErr else { return nil }
        return v?.takeRetainedValue() as String?
    }
}

/// The permissions for the tools. Each is asked for when it's first needed, never before.
enum Permission {
    enum Answer { case yes, no, unknown }
    private static let library = dlopen("/System/Library/PrivateFrameworks/TCC.framework/Versions/A/TCC", RTLD_NOW)
    private static let service = "kTCCServiceAudioCapture" as CFString

    /// macOS has no public way to ask this, and silently hands over silence when it's not allowed.
    static var sound: Answer {
        guard let library, let s = dlsym(library, "TCCAccessPreflight") else { return .unknown }
        switch unsafeBitCast(s, to: (@convention(c) (CFString, CFDictionary?) -> Int32).self)(service, nil) { case 0: return .yes; case 1: return .no; default: return .unknown }
    }
    /// Answers on the main queue.
    static func askForSound(_ then: @escaping (Bool) -> Void) {
        switch sound {
        case .yes: then(true)
        case .no: then(false)
        case .unknown:
            guard let library, let s = dlsym(library, "TCCAccessRequest") else { then(false); return }
            unsafeBitCast(s, to: (@convention(c) (CFString, CFDictionary?, @escaping @convention(block) (Bool) -> Void) -> Void).self)(service, nil) { ok in DispatchQueue.main.async { then(ok) } }
        }
    }

    static var screen: Bool { CGPreflightScreenCaptureAccess() }
    /// Asks for looking at the screen. macOS shows its question only once, so after that the settings open.
    static func askForScreen() {
        if UserDefaults.standard.bool(forKey: "askedScreen") { openSettings() } else { UserDefaults.standard.set(true, forKey: "askedScreen"); CGRequestScreenCaptureAccess() }
    }
    static func openSettings() {
        if let u = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture") { NSWorkspace.shared.open(u) }
    }
}
