import AVFoundation
import AppKit
import CoreBluetooth
import EventKit
import SwiftUI

/// What macOS asks the person before the app may do it. Only what some part of the app really uses is here.
enum Permit: String, CaseIterable, Identifiable {
    case camera, accessibility, screen, sound, calendar, bluetooth
    enum State { case notYet, given, refused }
    var id: String { rawValue }

    /// Goes up when a new version can use one of the `new` ones for something it couldn't before.
    static let edition = 1
    static let new: [Permit] = Edition.notch ? [.accessibility, .screen] : []

    /// Without a notch there's only face unlock. The sound of other apps can be reached from macOS 14.4 on.
    static func needed(notch: Bool, sound: Bool) -> [Permit] { notch ? allCases.filter { $0 != .sound || sound } : [.camera, .accessibility] }
    static let here = needed(notch: Edition.notch, sound: Mixer.able && Permission.knows)

    var name: String {
        switch self {
        case .camera: return "Camera"
        case .accessibility: return "Accessibility"
        case .screen: return "Screen Recording"
        case .sound: return "System audio"
        case .calendar: return "Calendar"
        case .bluetooth: return "Bluetooth"
        }
    }
    /// What it's for, for somebody who uses face unlock, the notch, or both.
    func line(face: Bool, notch: Bool) -> String {
        switch self {
        case .camera: return !face ? "The mirror only. Never records video." : notch ? "Face unlock and mirror. Never records video." : "Face unlock only. Never records video."
        case .accessibility: return !face ? "Paste, notifications, dock. Never logs typing." : notch ? "Unlock, paste, notifications. Never logs typing." : "Types your password. Never logs your typing."
        case .screen: return "Recording, copying text, window previews."
        case .sound: return "App volume and music bars. Never kept."
        case .calendar: return "Shows your next event. Stays on this Mac."
        case .bluetooth: return "Connects headphones, when you click."
        }
    }
    /// What the screen that asks for it says, for the two that face unlock needs: an icon and a line for each thing to know.
    /// Only what the code really does is here.
    func facts(notch: Bool, newPage: Bool = Typist.newPage) -> [(symbol: String, words: String)] {
        let off = "Switch it off: System Settings > Privacy & Security"
        let later = "Not now: face unlock stays off until you allow it."
        switch self {
        case .camera: return [
            ("eye", notch ? "Used at the lock screen, in setup and for the mirror." : "Used only at the lock screen and in setup."),
            ("video.slash", "Never records video or sends pictures anywhere."),
            ("lock", "Stays on this Mac. Strangers' photos only if you turn that on."),
            ("clock", later),
            ("gearshape", off + " > Camera.")]
        case .accessibility: return [
            ("keyboard", notch ? "Also for pasting, notifications, the dock and call buttons." : "Used for nothing but typing that password."),
            ("eye.slash", "Never records what you type."),
            ("lock", "Your password is stored encrypted, only on this Mac."),
            ("clock", later),
            ("gearshape", off + (newPage ? "." : " > Accessibility."))]
        case .screen, .sound, .calendar, .bluetooth: return []
        }
    }
    var symbol: String {
        switch self {
        case .camera: return "camera"
        case .accessibility: return "person"
        case .screen: return "display"
        case .sound: return "speaker.wave.2"
        case .calendar: return "calendar"
        case .bluetooth: return "dot.radiowaves.left.and.right"
        }
    }
    var fill: LinearGradient {
        switch self {
        case .camera: return Fill.make(Surface.rgb(0x6DB3FF), Surface.rgb(0x2A6DF5))
        case .accessibility: return Fill.make(Surface.rgb(0xB197FF), Surface.rgb(0x6A48F0))
        case .screen: return Fill.make(Surface.rgb(0xFFB76B), Surface.rgb(0xF2702C))
        case .sound: return Fill.make(Surface.rgb(0x9AA8FF), Surface.rgb(0x4F5BE8))
        case .calendar: return Fill.make(Surface.rgb(0x6FDBCB), Surface.rgb(0x149C90))
        case .bluetooth: return Fill.make(Surface.rgb(0x5EC8FF), Surface.rgb(0x1A8CF0))
        }
    }

    /// What macOS says right now, without asking the person anything. For two of them it only says yes or not yes, so
    /// whoever was asked before has it switched off.
    var now: State {
        switch self {
        case .camera: return Camera.allowed ? .given : Camera.refused ? .refused : .notYet
        case .accessibility: return Typist.allowed ? .given : Prefs.askedTyping ? .refused : .notYet
        case .screen: return Permission.screen ? .given : Prefs.askedScreen ? .refused : .notYet
        case .sound:
            switch Permission.sound { case .yes: return .given; case .no: return .refused; case .unknown: return .notYet }
        case .calendar:
            switch EKEventStore.authorizationStatus(for: .event) { case .fullAccess: return .given; case .notDetermined: return .notYet; default: return .refused }
        case .bluetooth:
            switch CBCentralManager.authorization { case .allowedAlways: return .given; case .notDetermined: return .notYet; default: return .refused }
        }
    }
    /// These have no question that can be answered with yes. They're switched on in System Settings.
    var isSwitch: Bool { self == .accessibility || self == .screen }

    /// Its page in System Settings.
    func open() {
        let page: String
        switch self {
        case .accessibility: return Typist.openSettings()
        case .screen, .sound: return Permission.openSettings()
        case .camera: page = "Privacy_Camera"
        case .calendar: page = "Privacy_Calendars"
        case .bluetooth: page = "Privacy_Bluetooth"
        }
        if let u = URL(string: "x-apple.systempreferences:com.apple.preference.security?" + page) { NSWorkspace.shared.open(u) }
    }
    /// What to do on that page.
    func steps(face: Bool) -> String {
        switch self {
        case .accessibility:
            let how = Typist.newPage ? "Open System & App Protection Override and click +. Choose FaceNotch, then Override System Protections, not Choose Apps. Click OK on each item, then Allow."
                : "Switch on FaceNotch in the list. If it isn't there, drag this icon into it."
            return face ? how + " FaceNotch types your password at the lock screen with it, and nowhere else." : how
        case .screen: return "Switch on FaceNotch in the list. If it isn't there, drag this icon into it. FaceNotch then starts again by itself."
        case .calendar: return "Give FaceNotch full access. It only reads, and your events never leave this Mac."
        case .camera, .sound, .bluetooth: return "Switch on FaceNotch in the list."
        }
    }

    // MARK: A fresh look

    /// macOS tells a running app some answers only after it was started again. So a second copy of the app looks, says it
    /// with its exit code, and is gone before anything shows.
    static let flag = "--permits"
    var bit: Int32 { 1 << Int32(Self.allCases.firstIndex(of: self)!) }
    static func pack(_ l: [Permit]) -> Int32 { l.reduce(0) { $0 | $1.bit } }
    static func unpack(_ n: Int32) -> [Permit] { allCases.filter { n & $0.bit != 0 } }
    static func report() -> Int32 { pack(allCases.filter { $0.now == .given }) }
    /// Answers on the main queue.
    static func fresh(_ then: @escaping ([Permit]) -> Void) {
        guard let me = Bundle.main.executableURL else { return then([]) }
        let p = Process(); p.executableURL = me; p.arguments = [flag]
        p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        p.terminationHandler = { p in
            let l = p.terminationReason == .exit ? unpack(p.terminationStatus) : []
            DispatchQueue.main.async { then(l) }
        }
        do { try p.run() } catch { then([]) }
    }
}

/// Knows what's allowed, asks for one after the other when somebody clicks, and notices by itself when an answer came.
final class Permits: NSObject, ObservableObject, CBCentralManagerDelegate {
    static let shared = Permits()
    /// Where the page was, so that the app comes back to it when macOS wants it started again.
    enum Place: String { case setup, once, main, settings }

    @Published private(set) var states: [Permit: Permit.State] = [:]
    /// The one macOS is asking about right now.
    @Published private(set) var asking: Permit?
    let list: [Permit]
    /// Some answer is different now.
    var changed: () -> Void = {}
    /// Opens the settings at this page, after a new start. Without it, the page comes in the window of the setup.
    var showSettings: (() -> Void)?

    private let still: Bool
    private var timer: Timer?, askedAt = Date.distantPast
    /// It's answered in System Settings, not in a question.
    private var far = false, leaving = false, probing = false, gone = false, sure = 0
    private weak var home: NSWindow?
    private var radio: CBCentralManager?, store: EKEventStore?
    private let eyes = NSHashTable<NSView>.weakObjects()
    private lazy var coach = Coach()

    private override init() {
        (list, still) = (Permit.here, false)
        super.init()
        NotificationCenter.default.addObserver(forName: NSApplication.didBecomeActiveNotification, object: nil, queue: .main) { [weak self] _ in self?.returned() }
        // macOS says this when Accessibility changes for any app, a moment before it's true.
        DistributedNotificationCenter.default().addObserver(forName: .init("com.apple.accessibility.api"), object: nil, queue: .main) { [weak self] _ in
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) { self?.look() }
        }
    }
    /// For the pictures and tests.
    init(pretend l: [Permit], _ s: [Permit: Permit.State], asking: Permit? = nil) { (list, still) = (l, true); super.init(); states = s; self.asking = asking }

    func state(_ p: Permit) -> Permit.State { states[p] ?? (still ? .notYet : p.now) }
    var given: Int { list.filter { state($0) == .given }.count }
    /// The one with the white button.
    var next: Permit? { list.first { state($0) == .notYet } }
    var allGiven: Bool { given == list.count }
    /// What a new version can use and nobody was asked about yet.
    var unanswered: [Permit] { Permit.new.filter { list.contains($0) && state($0) == .notYet } }

    // MARK: Looking

    func look() {
        // On the way out nothing changes any more, so that the next start finds what this one left.
        if still || gone { return }
        var now: [Permit: Permit.State] = [:]
        for p in list { now[p] = p.now }
        if now[.accessibility] == .given, !Prefs.askedTyping { Prefs.askedTyping = true }
        if now[.screen] == .given, !Prefs.askedScreen { Prefs.askedScreen = true }
        let was = states
        if now != was { withAnimation(.open) { states = now } }
        if let a = asking, now[a] == .given || !far && now[a] == .refused { finish() }
        if !was.isEmpty, now != was { changed() }
        run()
    }
    /// A page or a hint came on the screen, or left it.
    func seen(by v: NSView) { eyes.add(v); look() }
    private var visible: Bool { eyes.allObjects.contains { $0.window?.occlusionState.contains(.visible) == true } }

    /// Looks once a second while somebody is waiting for a tick, and not at all otherwise.
    private func run() {
        if asking != nil || visible && !allGiven {
            if timer == nil { timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in self?.tick() }; timer?.tolerance = 0.3 }
        } else { timer?.invalidate(); timer = nil }
    }
    private func tick() {
        look()
        guard asking != nil, far else { return }
        coach.follow()
        let open = !NSRunningApplication.runningApplications(withBundleIdentifier: Coach.settings).isEmpty, since = Date().timeIntervalSince(askedAt)
        if since > 6 && !open || since > 300 { probe(last: true) }
        else if NSWorkspace.shared.frontmostApplication?.bundleIdentifier == Coach.settings { probe() }
    }
    /// Whoever comes back is done with System Settings, whatever they did there.
    private func returned() {
        // Before anything of this was on the screen, there's nobody to tell.
        if states.isEmpty { return }
        look()
        if asking != nil, far, Date().timeIntervalSince(askedAt) > 3 { probe(last: true) }
    }
    private func probe(last: Bool = false) {
        guard let p = asking, far else { return }
        if last { leaving = true }
        if probing { return }
        probing = true
        Permit.fresh { [weak self] l in
            guard let self else { return }
            self.probing = false
            guard self.asking == p else { return }
            self.look()
            guard self.asking == p else { return }
            self.sure = l.contains(p) ? self.sure + 1 : 0
            // It's switched on, but this copy of the app won't hear of it. Twice, because sometimes it only takes a moment.
            if self.sure > 1 || self.sure == 1 && self.leaving { self.restart() } else if self.leaving { self.finish() }
        }
    }

    // MARK: Asking

    /// Only ever after a click. The question itself is macOS' own, and so is the switch.
    func ask(_ p: Permit, from place: Place? = nil) {
        guard asking == nil, !still else { return }
        look()
        let was = state(p)
        if was == .given { return }
        far = was == .refused || p.isSwitch
        (askedAt, leaving, sure) = (Date(), false, 0)
        home = NSApp.keyWindow.flatMap { $0 is NSPanel ? nil : $0 }
        withAnimation(.open) { asking = p }
        if far {
            (Prefs.permitPlace, Prefs.permitAt) = (place?.rawValue, Date())
            // This also puts the app into the list there.
            if p == .accessibility, was == .notYet { Prefs.askedTyping = true; Typist.ask() }
            if p == .screen { Prefs.askedScreen = true; _ = CGRequestScreenCaptureAccess() }
            p.open()
            coach.show(p, back: { [weak self] in self?.back() }, again: { [weak self] in self?.restart() })
        } else {
            let answered: () -> Void = { [weak self] in DispatchQueue.main.async { self?.look(); if self?.asking == p { self?.finish() } } }
            switch p {
            case .camera: AVCaptureDevice.requestAccess(for: .video) { _ in answered() }
            case .sound: Permission.askForSound { _ in answered() }
            case .calendar: let s = EKEventStore(); store = s; s.requestFullAccessToEvents { _, _ in answered() }
            case .bluetooth: radio = CBCentralManager(delegate: self, queue: .main, options: [CBCentralManagerOptionShowPowerAlertKey: false])
            case .accessibility, .screen: break
            }
        }
        run()
    }
    func centralManagerDidUpdateState(_ c: CBCentralManager) {
        if asking == .bluetooth, CBCentralManager.authorization != .notDetermined { look(); if asking == .bluetooth { finish() } }
    }

    private func back() {
        let h = home
        finish()
        if let h { NSApp.activate(ignoringOtherApps: true); h.makeKeyAndOrderFront(nil) }
    }
    private func finish() {
        guard let a = asking else { return }
        let yes = state(a) == .given, h = home, was = far
        withAnimation(.open) { asking = nil }
        (far, leaving, sure, home, radio, store) = (false, false, 0, nil, nil, nil)
        Prefs.permitPlace = nil
        coach.hide()
        // The calendar reads with its own key to macOS, which doesn't ask again.
        if yes, a == .calendar { Agenda.shared.useMac(true) { _ in } }
        if yes, was, let h { NSApp.activate(ignoringOtherApps: true); h.makeKeyAndOrderFront(nil) }
        run()
    }

    // MARK: Starting again

    private func restart() {
        guard let a = asking else { return }
        if a == .calendar { Prefs.macCalendar = true }
        Log.add("Starting again for the permission \(a.name)")
        timer?.invalidate(); timer = nil; coach.hide(); gone = true; Prefs.permitAt = Date()
        App.restart(with: "--quiet", failed: { [weak self] _ in self?.gone = false; self?.finish() })
    }
    /// Where the page was before a new start, by the app itself or by the button in macOS' own question.
    static func back(_ place: String?, _ at: Date, _ now: Date = Date()) -> Place? {
        now.timeIntervalSince(at) < 900 ? place.flatMap { Place(rawValue: $0) } : nil
    }
    /// Asked once at the start. It's kept for a minute more, in case macOS starts the app a second time.
    func comeBack() -> Place? {
        let p = Self.back(Prefs.permitPlace, Prefs.permitAt)
        if Prefs.permitPlace != nil { DispatchQueue.main.asyncAfter(deadline: .now() + 60) { [weak self] in if self?.asking == nil { Prefs.permitPlace = nil } } }
        return p
    }
}

// MARK: Beside System Settings

/// The small window that stays beside System Settings and says what to do there.
final class Coach {
    static let settings = "com.apple.systempreferences"
    private final class Host: NSHostingView<CoachView> { override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true } }
    private var panel: NSPanel?

    func show(_ p: Permit, back: @escaping () -> Void, again: @escaping () -> Void) {
        hide()
        let v = Host(rootView: CoachView(permit: p, back: back, again: again)), size = v.fittingSize
        let w = NSPanel(contentRect: NSRect(origin: .zero, size: size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        w.level = .floating; w.hidesOnDeactivate = false; w.isReleasedWhenClosed = false; w.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        w.isOpaque = false; w.backgroundColor = .clear; w.hasShadow = true; w.appearance = NSAppearance(named: .darkAqua)
        w.contentView = v; w.setContentSize(size); w.alphaValue = 0
        panel = w
        w.setFrameOrigin(spot()); w.orderFrontRegardless()
        NSAnimationContext.runAnimationGroup { $0.duration = 0.25; w.animator().alphaValue = 1 }
        // System Settings takes a moment to open.
        for s in [0.6, 1.2] { DispatchQueue.main.asyncAfter(deadline: .now() + s) { [weak self, weak w] in if let w, self?.panel === w { self?.follow() } } }
    }
    func hide() { panel?.orderOut(nil); panel = nil }

    /// Goes where System Settings goes.
    func follow() {
        guard let w = panel else { return }
        let to = spot()
        if abs(to.x - w.frame.minX) < 1, abs(to.y - w.frame.minY) < 1 { return }
        if NSWorkspace.shared.accessibilityDisplayShouldReduceMotion { w.setFrameOrigin(to); return }
        NSAnimationContext.runAnimationGroup { $0.duration = 0.3; $0.timingFunction = CAMediaTimingFunction(name: .easeOut); w.animator().setFrame(NSRect(origin: to, size: w.frame.size), display: true) }
    }
    private func spot() -> CGPoint {
        let size = panel?.frame.size ?? .zero, w = Self.window(), all = NSScreen.screens
        let screen = w.flatMap { r in all.first { $0.frame.contains(CGPoint(x: r.midX, y: r.midY)) } } ?? NSScreen.main ?? all.first
        return Self.spot(size, beside: w, in: screen?.visibleFrame ?? .zero)
    }
    /// The largest window of System Settings. Where windows are can be seen without any permission.
    private static func window() -> CGRect? {
        let ids = Set(NSRunningApplication.runningApplications(withBundleIdentifier: settings).map { Int($0.processIdentifier) })
        guard !ids.isEmpty, let top = NSScreen.screens.first?.frame.maxY, let l = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else { return nil }
        var best: CGRect?
        for i in l {
            guard let p = i[kCGWindowOwnerPID as String] as? Int, ids.contains(p), i[kCGWindowLayer as String] as? Int == 0,
                  let d = i[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: d as CFDictionary) else { continue }
            if r.width * r.height > (best.map { $0.width * $0.height } ?? 0) { best = CGRect(x: r.minX, y: top - r.maxY, width: r.width, height: r.height) }
        }
        return best
    }
    /// At its right, at its left, or below it, wherever there's room. Else in its lower corner, where it covers the least.
    static func spot(_ size: CGSize, beside w: CGRect?, in s: CGRect) -> CGPoint {
        guard let w else { return CGPoint(x: s.midX - size.width / 2, y: s.minY + 40) }
        let gap: CGFloat = 14
        func high(_ y: CGFloat) -> CGFloat { max(s.minY + 8, min(s.maxY - size.height - 8, y)) }
        func wide(_ x: CGFloat) -> CGFloat { max(s.minX + 8, min(s.maxX - size.width - 8, x)) }
        if w.maxX + gap + size.width <= s.maxX - 8 { return CGPoint(x: w.maxX + gap, y: high(w.maxY - size.height)) }
        if w.minX - gap - size.width >= s.minX + 8 { return CGPoint(x: w.minX - gap - size.width, y: high(w.maxY - size.height)) }
        if w.minY - gap - size.height >= s.minY + 8 { return CGPoint(x: wide(w.midX - size.width / 2), y: w.minY - gap - size.height) }
        return CGPoint(x: wide(w.maxX - size.width - 16), y: high(w.minY + 16))
    }
}

struct CoachView: View {
    var permit: Permit, back: () -> Void, again: () -> Void
    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 12) {
                Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 44, height: 44)
                    .onDrag { NSItemProvider(object: Bundle.main.bundleURL as NSURL) }
                VStack(alignment: .leading, spacing: 1) {
                    Text(permit.name).font(.system(size: 14, weight: .semibold))
                    Text("for FaceNotch").font(.system(size: 12)).foregroundStyle(Color.dim)
                }
            }
            Text(permit.steps(face: Edition.face && Prefs.face)).font(.system(size: 12.5)).lineSpacing(3).foregroundStyle(.white.opacity(0.8)).fixedSize(horizontal: false, vertical: true).padding(.top, 12)
            HStack(spacing: 8) {
                button("Go back", back)
                button("It's on, start again", again)
            }.padding(.top, 14)
        }
        .padding(18).frame(width: 292, alignment: .leading).foregroundStyle(.white)
        .background { RoundedRectangle(cornerRadius: 22, style: .continuous).fill(Surface.rgb(0x141418)).overlay(RoundedRectangle(cornerRadius: 22, style: .continuous).strokeBorder(.white.opacity(0.16), lineWidth: 0.75)) }
        .environment(\.colorScheme, .dark)
    }
    private func button(_ t: String, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { Text(t).font(.system(size: 12, weight: .semibold)).padding(.horizontal, 13).frame(height: 28).background(Capsule().fill(.white.opacity(0.13))) }.buttonStyle(Press())
    }
}

// MARK: The page

/// Tells when the window it's in can be seen, so that nothing is looked up for nobody.
private struct Sight: NSViewRepresentable {
    var permits: Permits
    final class Eye: NSView {
        var permits: Permits?
        private var watch: NSObjectProtocol?
        override func viewDidMoveToWindow() {
            super.viewDidMoveToWindow()
            if let watch { NotificationCenter.default.removeObserver(watch) }
            watch = window.map { w in NotificationCenter.default.addObserver(forName: NSWindow.didChangeOcclusionStateNotification, object: w, queue: .main) { [weak self] _ in self?.tell() } }
            tell()
        }
        private func tell() { DispatchQueue.main.async { [weak self] in if let self { self.permits?.seen(by: self) } } }
    }
    func makeNSView(context: Context) -> Eye { let v = Eye(); v.permits = permits; return v }
    func updateNSView(_ v: Eye, context: Context) {}
}
private extension View {
    /// The pictures are drawn without a window, where nothing arrives.
    @ViewBuilder func lands(_ n: Int) -> some View { if Alive.flat { self } else { arrives(n) } }
    @ViewBuilder func watched(_ p: Permits) -> some View { if Alive.flat { self } else { background { Sight(permits: p) } } }
}

/// All permissions on one page: in the first setup, once after an update, and in the settings.
struct PermitsView: View {
    /// The settings have a heading and a way out of their own.
    let inSettings: Bool, place: Permits.Place
    /// What is missing for face unlock, instead of the usual words.
    let why: String?
    let high: CGFloat, leave: () -> Void
    @ObservedObject var permits: Permits
    @ObservedObject private var agenda = Agenda.shared
    @State private var trouble: String?
    init(inSettings: Bool = false, place: Permits.Place = .settings, why: String? = nil, high: CGFloat = 66, permits: Permits = .shared, leave: @escaping () -> Void = {}) {
        self.inSettings = inSettings; self.place = place; self.why = why; self.high = high; self.leave = leave
        self.permits = permits
    }

    static let amber = Surface.rgb(0xFFB76B), green = Surface.rgb(0x5FE58C)
    /// Google's row is only there if the app was built with Google's client.
    static var google: Bool { Edition.notch && Agenda.shared.google != nil }
    static func high(rows: Int, room: CGFloat) -> CGFloat { max(48, min(66, ((room - 235) / CGFloat(max(1, rows))).rounded(.down))) }
    static func size(rows: Int, room: CGFloat) -> CGSize { CGSize(width: 560, height: 235 + CGFloat(rows) * high(rows: rows, room: room)) }
    static var rows: Int { Permit.here.count + (google ? 1 : 0) }
    /// How much of the screen a window can have.
    static var room: CGFloat { (NSScreen.main?.visibleFrame.height ?? 800) - 16 }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            if inSettings { words.padding(.bottom, 16) } else { heading }
            card.lands(1)
            if !inSettings { foot.lands(2) }
        }
        .watched(permits).foregroundStyle(.white)
    }

    private var words: some View {
        Text(why ?? (Edition.notch || inSettings ? "Each is only for the thing beside it. Skip one and only that stays off. Switch any off in System Settings > Privacy & Security." : "Both are for face unlock, which stays off without them. Switch them off in System Settings > Privacy & Security."))
            .font(.system(size: inSettings ? 13 : 14)).lineSpacing(3).foregroundStyle(.white.opacity(0.69)).lineLimit(2).minimumScaleFactor(0.85).fixedSize(horizontal: false, vertical: inSettings)
            .frame(maxWidth: .infinity, alignment: .leading)
    }
    private var heading: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Allow what you want to use").font(.system(size: 26, weight: .bold)).tracking(-0.52).frame(height: 31)
            words.frame(height: 40, alignment: .topLeading)
        }.floor().padding(.top, 46).padding(.bottom, 20).lands(0)
    }

    private var card: some View {
        VStack(spacing: 0) {
            ForEach(permits.list) { p in
                VStack(spacing: 0) { row(p); if p != permits.list.last || Self.google { line } }
            }
            if Self.google { googleRow }
        }
        .padding(.horizontal, 18).background(RoundedRectangle(cornerRadius: 20, style: .continuous).fill(.white.opacity(0.06)))
    }
    private var line: some View { Rectangle().fill(.white.opacity(0.09)).frame(height: 0.5) }

    private func row(_ p: Permit) -> some View {
        let s = permits.state(p), busy = permits.asking == p, off = s == .refused && !busy
        let detail = off ? "Switched off in System Settings" : p.line(face: Edition.face && Prefs.face, notch: Edition.notch)
        return PermitRow(symbol: p.symbol, fill: p.fill, name: p.name, detail: detail, warns: off, high: high) {
            if s == .given { Allowed(word: "Allowed").transition(.blurReplace) }
            else if busy { Ring().frame(width: 64, height: 30).transition(.blurReplace) }
            else {
                AllowButton(title: off ? "Open" : "Allow", strong: permits.next == p) { permits.ask(p, from: place) }.disabled(permits.asking != nil)
                    .accessibilityLabel(off ? "Open System Settings for \(p.name)" : "Allow \(p.name)").transition(.blurReplace)
            }
        }
    }

    /// It isn't a permission of macOS, so it doesn't count.
    private var googleRow: some View {
        let on = agenda.link == .on
        return PermitRow(symbol: "globe", fill: Fill.make(Surface.rgb(0x6FE39A), Surface.rgb(0x1FA957)), name: "Google Calendar", detail: trouble ?? (agenda.link == .again ? "Google signed you out" : "Optional: 1. Sign in  2. Allow in browser"), warns: trouble != nil || agenda.link == .again, high: high) {
            if on { Allowed(word: "Signed in").transition(.blurReplace) }
            else if agenda.link == .waiting { Button { agenda.cancelSignIn() } label: { Ring().frame(width: 64, height: 30).contentShape(Rectangle()) }.buttonStyle(Press()).help("Cancel").accessibilityLabel("Cancel signing in").transition(.blurReplace) }
            else { AllowButton(title: "Sign in", strong: false, go: signIn).disabled(permits.asking != nil).transition(.blurReplace) }
        }.animation(.open, value: agenda.link)
    }
    private func signIn() {
        let home = NSApp.keyWindow
        withAnimation(.small) { trouble = nil }
        agenda.signIn { wrong in
            withAnimation(.small) { trouble = wrong }
            if wrong == nil, let home, home.isVisible { NSApp.activate(ignoringOtherApps: true); home.makeKeyAndOrderFront(nil) }
        }
    }

    private var foot: some View {
        ZStack {
            Text("\(permits.given) of \(permits.list.count)").font(.system(size: 12.5)).foregroundStyle(Color.dim).monospacedDigit().rolls(permits.given)
            HStack {
                Button("Skip", action: leave).buttonStyle(Quiet()).opacity(permits.allGiven ? 0 : 1).disabled(permits.allGiven)
                Spacer()
                Button(action: leave) { Text("Continue").font(.system(size: 14, weight: .semibold)).padding(.horizontal, 24).frame(height: 40).background(Capsule().fill(Fill.blue)) }.buttonStyle(Press()).keyboardShortcut(.defaultAction)
            }
        }.frame(height: 40).padding(.top, 24).padding(.bottom, 26)
    }
}

/// An icon, a name, one line, and what can be done about it.
private struct PermitRow<C: View>: View {
    var symbol: String, fill: LinearGradient, name: String, detail: String, warns: Bool, high: CGFloat
    @ViewBuilder var end: C
    var body: some View {
        HStack(spacing: 14) {
            Image(systemName: symbol).font(.system(size: 17, weight: .medium)).frame(width: 38, height: 38).background(RoundedRectangle(cornerRadius: 10, style: .continuous).fill(fill)).accessibilityHidden(true)
            VStack(alignment: .leading, spacing: 1) {
                Text(name).font(.system(size: 14, weight: .semibold))
                Text(detail).font(.system(size: 12.5)).foregroundStyle(warns ? PermitsView.amber : Color.dim).lineLimit(1).minimumScaleFactor(0.85).turns(detail)
            }
            Spacer(minLength: 8)
            ZStack(alignment: .trailing) { end }
        }.frame(height: high - 0.5)
    }
}

private struct AllowButton: View {
    var title: String, strong: Bool, go: () -> Void
    @Environment(\.isEnabled) private var on
    var body: some View {
        Button(action: go) {
            Text(title).font(.system(size: 13, weight: .semibold)).foregroundStyle(strong ? Color.black : .white).padding(.horizontal, 16).frame(height: 30)
                .background(Capsule().fill(.white.opacity(strong ? 1 : 0.12)))
        }.buttonStyle(Press()).opacity(on ? 1 : 0.45).animation(.small, value: on).animation(.small, value: strong)
    }
}

private struct Allowed: View {
    var word: String
    var body: some View {
        HStack(spacing: 4) {
            Checked()
            Text(word).font(.system(size: 13, weight: .semibold))
        }.foregroundStyle(PermitsView.green).frame(height: 30)
    }
}

/// Turns while macOS asks.
private struct Ring: View {
    @State private var turn = false
    @Environment(\.accessibilityReduceMotion) private var still
    var body: some View {
        ZStack {
            Circle().stroke(.white.opacity(0.18), lineWidth: 2)
            Circle().trim(from: 0, to: 0.3).stroke(.white, style: StrokeStyle(lineWidth: 2, lineCap: .round)).rotationEffect(.degrees(turn ? 360 : 0))
        }.frame(width: 18, height: 18).accessibilityLabel("Waiting for macOS")
            .onAppear { if !still { withAnimation(.linear(duration: 0.9).repeatForever(autoreverses: false)) { turn = true } } }
    }
}

/// The buttons of the setup's screen with one permission. It goes on by itself once that is given.
struct AllowStep: View {
    @ObservedObject var s: Setup
    @ObservedObject private var permits = Permits.shared
    var body: some View {
        let state = permits.state(s.needs)
        SetupRow(back: { s.notNow() }, word: "Not now") {
            Button(state == .refused || s.needs.isSwitch ? "Open System Settings" : "Allow camera") { permits.ask(s.needs, from: s.here) }
                .buttonStyle(Primary()).keyboardShortcut(.defaultAction).disabled(permits.asking != nil)
        }
        .watched(permits).onAppear { permits.look(); if permits.state(s.needs) == .given { s.granted() } }
        .onChange(of: state) { _, now in if now == .given { s.granted() } }
    }
}

/// One line in the place of something that waits for its permission. It's gone once that is given, and `then` goes on with it.
struct PermitHint: View {
    let permit: Permit, words: String?, then: () -> Void
    @ObservedObject var permits: Permits
    init(_ permit: Permit, words: String? = nil, permits: Permits = .shared, then: @escaping () -> Void = {}) {
        self.permit = permit; self.words = words; self.then = then
        self.permits = permits
    }

    var body: some View {
        let s = permits.state(permit), busy = permits.asking == permit
        ZStack {
            if s != .given {
                HStack(spacing: 10) {
                    Text(words ?? (s == .refused ? "\(permit.name) is switched off in System Settings" : "This needs \(permit.name)")).font(Letters.face(12)).foregroundStyle(s == .refused ? PermitsView.amber : Color.dim).lineLimit(1).minimumScaleFactor(0.85)
                    if busy { Ring().frame(width: 52, height: 26) }
                    else {
                        Button { permits.ask(permit) } label: { Text(s == .refused ? "Open" : "Allow").font(Letters.face(12, .semibold)).foregroundStyle(.white).padding(.horizontal, 13).frame(height: 26).background(Capsule().fill(.white.opacity(0.14))) }
                            .buttonStyle(Press()).disabled(permits.asking != nil)
                    }
                }.frame(height: 28).transition(.blurReplace)
            }
        }
        .watched(permits).onChange(of: s) { _, now in if now == .given { then() } }
    }
}
