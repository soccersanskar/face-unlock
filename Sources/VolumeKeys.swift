import AppKit

/// The volume keys, taken before macOS sees them, so that only the notch shows the change and macOS' own overlay
/// stays away. This needs the permission under Accessibility. Every other key goes through as it came, and so do
/// these whenever the notch couldn't show the change. Quitting takes the tap away with the app.
final class VolumeKeys {
    /// The numbers macOS has for them (NX_KEYTYPE_SOUND_UP, SOUND_DOWN and MUTE).
    enum Key: Int { case up = 0, down = 1, mute = 7 }
    struct Press: Equatable { var key: Key, down: Bool, again: Bool }

    /// Whether this press is for us to take.
    var takes: (Key) -> Bool = { _ in false }
    /// What the volume and the mute are to be now.
    var turn: (Float, Bool) -> Void = { _, _ in }
    private var port: CFMachPort?, source: CFRunLoopSource?, held = Held()

    /// A media key from the first number of a system event of subtype 8: the key, whether it went down or up, and
    /// whether it repeats because it's held.
    static func read(_ data: Int) -> Press? {
        let state = (data >> 8) & 0xFF
        guard let key = Key(rawValue: (data >> 16) & 0xFFFF), state == 0xA || state == 0xB else { return nil }
        return Press(key: key, down: state == 0xA, again: data & 1 != 0)
    }
    /// Option by itself opens the Sound settings, which is for macOS to do. With Shift it means a quarter step.
    static func ours(option: Bool, shift: Bool) -> Bool { !option || shift }
    /// A step is a sixteenth, like macOS has it. Up also unmutes. The step is counted from the nearest one, because
    /// some speakers give back a volume that's a little off from what they were set to.
    static func after(_ key: Key, _ volume: Float, _ muted: Bool, quarter: Bool) -> (Float, Bool) {
        if key == .mute { return (volume, !muted) }
        let steps: Float = quarter ? 64 : 16, to = (volume * steps).rounded() + (key == .up ? 1 : -1)
        return (max(0, min(1, to / steps)), key == .up ? false : muted)
    }
    /// A key that was kept from macOS on its way down is kept from it on its way up too, and no other.
    struct Held {
        private var keys: Set<Key> = []
        mutating func swallows(_ p: Press, take: Bool) -> Bool {
            if !p.down { return keys.remove(p.key) != nil }
            if take { keys.insert(p.key) } else { keys.remove(p.key) }
            return take
        }
    }

    func follow(_ on: Bool) {
        if !on { return stop() }
        guard port == nil else { return }
        let call: CGEventTapCallBack = { _, type, event, me in
            if let me, Unmanaged<VolumeKeys>.fromOpaque(me).takeUnretainedValue().swallows(type, event) { return nil }
            return Unmanaged.passUnretained(event)
        }
        // 14 is the kind for system events, which CGEventType has no name for.
        guard let p = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .defaultTap, eventsOfInterest: CGEventMask(1) << 14, callback: call, userInfo: Unmanaged.passUnretained(self).toOpaque()) else { return }
        let s = CFMachPortCreateRunLoopSource(kCFAllocatorDefault, p, 0)
        CFRunLoopAddSource(CFRunLoopGetMain(), s, .commonModes)
        CGEvent.tapEnable(tap: p, enable: true)
        (port, source) = (p, s)
    }
    private func stop() {
        guard let p = port else { return }
        CGEvent.tapEnable(tap: p, enable: false)
        if let s = source { CFRunLoopRemoveSource(CFRunLoopGetMain(), s, .commonModes) }
        CFMachPortInvalidate(p)
        (port, source, held) = (nil, nil, Held())
    }
    /// Runs on the main thread, and every key waits for it, so the sound is only changed afterwards.
    private func swallows(_ type: CGEventType, _ event: CGEvent) -> Bool {
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            if let p = port, Typist.allowed { CGEvent.tapEnable(tap: p, enable: true) } else { DispatchQueue.main.async { [weak self] in self?.stop() } }
            return false
        }
        guard type.rawValue == 14, let e = NSEvent(cgEvent: event), e.subtype.rawValue == 8, let p = Self.read(e.data1) else { return false }
        let option = e.modifierFlags.contains(.option), shift = e.modifierFlags.contains(.shift)
        let take = p.down && Self.ours(option: option, shift: shift) && Controls.canSet(mute: p.key == .mute) && takes(p.key)
        // Mute that is held down stays as it is.
        if take, !(p.key == .mute && p.again) {
            DispatchQueue.main.async { [weak self] in
                guard let now = Controls.level else { return }
                let to = Self.after(p.key, now.0, now.1, quarter: option && shift)
                self?.turn(to.0, to.1)
            }
        }
        return held.swallows(p, take: take)
    }
}
