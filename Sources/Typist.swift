import AppKit
import ApplicationServices
import SystemConfiguration

/// Types the password into the lock screen. macOS has no way for an app to approve an unlock, so this is how every
/// app of this kind does it. Sending the keys to the lock screen's own process, asking before every key whether the
/// screen is still locked, and clearing the field first are ideas from Glance by Jonathan Zhou (MIT, see Credits).
enum Typist {
    enum Result { case typed, notAllowed, notLocked, noLockScreen, failed }

    static var allowed: Bool { AXIsProcessTrusted() }

    /// Asks macOS to offer the app in its settings. From macOS 27.3 on this shows no question, it only puts the app
    /// under "Recently Requested".
    static func ask() {
        _ = AXIsProcessTrustedWithOptions([kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary)
        _ = CGRequestPostEventAccess()
    }

    /// macOS 27.3 moved this permission to another page with more steps.
    static var newPage: Bool { ProcessInfo.processInfo.isOperatingSystemAtLeast(OperatingSystemVersion(majorVersion: 27, minorVersion: 3, patchVersion: 0)) }

    static func openSettings() {
        for s in ["x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?" + (newPage ? "Privacy" : "Privacy_Accessibility"),
                  "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility"] {
            if let u = URL(string: s), NSWorkspace.shared.open(u) { return }
        }
    }

    static var isLocked: Bool {
        guard let d = CGSessionCopyCurrentDictionary() as? [String: Any] else { return false }
        return d["CGSSessionScreenIsLocked"] as? Bool ?? false
    }
    /// False while another account, or the login window where one is picked, has the screen. A password must never
    /// reach somebody else's field, so anything that isn't clearly this account counts as no.
    static var isOnScreen: Bool {
        guard let d = CGSessionCopyCurrentDictionary() as? [String: Any], d["kCGSSessionOnConsoleKey"] as? Bool ?? true else { return false }
        var uid: uid_t = 0
        guard SCDynamicStoreCopyConsoleUser(nil, &uid, nil) != nil else { return false }
        return uid == getuid()
    }

    /// Blocks for about a tenth of a second.
    static func type(_ password: Data) -> Result {
        #if NOTCHONLY
        return .notAllowed
        #else
        guard allowed else { return .notAllowed }
        guard isLocked, isOnScreen else { return .notLocked }
        guard let window = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.loginwindow").first?.processIdentifier else { return .noLockScreen }
        guard let text = String(data: password, encoding: .utf8) else { return .failed }
        let source = CGEventSource(stateID: .hidSystemState)

        func press(_ key: CGKeyCode, flags: CGEventFlags = [], text: [UInt16]? = nil) -> Result? {
            guard let down = CGEvent(keyboardEventSource: source, virtualKey: key, keyDown: true),
                  let up = CGEvent(keyboardEventSource: source, virtualKey: key, keyDown: false) else { return .failed }
            down.flags = flags; up.flags = flags
            if let text {
                down.keyboardSetUnicodeString(stringLength: text.count, unicodeString: text)
                up.keyboardSetUnicodeString(stringLength: text.count, unicodeString: text)
            }
            guard isLocked, isOnScreen else { return .notLocked }
            down.postToPid(window)
            usleep(8000)
            up.postToPid(window)
            usleep(8000)
            return nil
        }
        // Clears what may already be in the field: to its end, then delete to its start.
        if let r = press(0x7C, flags: .maskCommand) ?? press(0x33, flags: .maskCommand) { return r }
        // An event carries about twenty letters at most, and a pair that makes one character must stay together.
        var rest = Array(text.utf16)[...]
        while !rest.isEmpty {
            var n = min(20, rest.count)
            if n < rest.count, (0xD800...0xDBFF).contains(rest[rest.startIndex + n - 1]) { n -= 1 }
            if let r = press(0, text: Array(rest.prefix(n))) { return r }
            rest = rest.dropFirst(n)
        }
        return press(0x24) ?? .typed
        #endif
    }
}

/// Things macOS can do but has no public way for. Each is looked up when it's needed and simply does nothing on a
/// macOS that no longer has it.
enum Private {
    private static func find<T>(_ library: String, _ name: String, as: T.Type) -> T? {
        guard let h = dlopen(library, RTLD_LAZY), let s = dlsym(h, name) else { return nil }
        return unsafeBitCast(s, to: T.self)
    }
    static func lockScreen() -> Bool {
        guard let f = find("/System/Library/PrivateFrameworks/login.framework/Versions/Current/login", "SACLockScreenImmediate", as: (@convention(c) () -> Int32).self) else { return false }
        return f() == 0
    }
    private static let display = "/System/Library/PrivateFrameworks/DisplayServices.framework/DisplayServices"
    static var brightness: Float? {
        get {
            var v: Float = 0
            guard let f = find(display, "DisplayServicesGetBrightness", as: (@convention(c) (UInt32, UnsafeMutablePointer<Float>) -> Int32).self), f(CGMainDisplayID(), &v) == 0 else { return nil }
            return v
        }
        set {
            guard let newValue else { return }
            _ = find(display, "DisplayServicesSetBrightness", as: (@convention(c) (UInt32, Float) -> Int32).self)?(CGMainDisplayID(), newValue)
        }
    }
    private static let sky = "/System/Library/PrivateFrameworks/SkyLight.framework/SkyLight"
    static var dark: Bool {
        get { find(sky, "SLSGetAppearanceThemeLegacy", as: (@convention(c) () -> Bool).self)?() ?? (UserDefaults.standard.persistentDomain(forName: UserDefaults.globalDomain)?["AppleInterfaceStyle"] as? String == "Dark") }
        set { find(sky, "SLSSetAppearanceThemeLegacy", as: (@convention(c) (Bool) -> Void).self)?(newValue) }
    }

    /// A layer of windows that macOS keeps above the lock screen. The way to do this is from SkyLightWindow by Lakr233 (MIT).
    final class LockLayer {
        static let shared = LockLayer()
        private let me: Int32, space: Int32
        private let add: @convention(c) (Int32, Int32, CFArray, Int32) -> Int32, remove: @convention(c) (Int32, CFArray, CFArray) -> Int32
        private init?() {
            guard let main = Private.find(Private.sky, "SLSMainConnectionID", as: (@convention(c) () -> Int32).self),
                  let create = Private.find(Private.sky, "SLSSpaceCreate", as: (@convention(c) (Int32, Int32, Int32) -> Int32).self),
                  let level = Private.find(Private.sky, "SLSSpaceSetAbsoluteLevel", as: (@convention(c) (Int32, Int32, Int32) -> Int32).self),
                  let show = Private.find(Private.sky, "SLSShowSpaces", as: (@convention(c) (Int32, CFArray) -> Int32).self),
                  let add = Private.find(Private.sky, "SLSSpaceAddWindowsAndRemoveFromSpaces", as: (@convention(c) (Int32, Int32, CFArray, Int32) -> Int32).self),
                  let remove = Private.find(Private.sky, "SLSRemoveWindowsFromSpaces", as: (@convention(c) (Int32, CFArray, CFArray) -> Int32).self) else { return nil }
            (self.add, self.remove) = (add, remove)
            me = main()
            space = create(me, 1, 0)
            _ = level(me, space, 400)
            _ = show(me, [space] as CFArray)
        }
        func raise(_ w: NSWindow) { _ = add(me, space, [w.windowNumber] as CFArray, 7) }
        func lower(_ w: NSWindow) { _ = remove(me, [w.windowNumber] as CFArray, [space] as CFArray) }
    }
}
