import Combine
import ServiceManagement
import SwiftUI
import AVFoundation

enum Step: Equatable { case choose, welcome, permits, allow, camera, face, name, test, password, look, inside, done, main, visitors, tour }

/// What the window shows and does. The views only draw it.
final class Setup: ObservableObject {
    @Published var step: Step
    @Published var title = "Look at the camera"
    @Published var hint = ""
    @Published var captured = false
    /// The last try didn't work, so the title is red for a moment.
    @Published var wrong = false
    /// It didn't know the face a few times in a row.
    @Published var stuck = false
    @Published var problem: String? { didSet { if problem != nil { scene.shake() } } }
    @Published var faces = Vault.shared.faces
    @Published var checking = false
    /// The settings of the notch are in the notch.
    var settings: () -> Void = {}
    var changed: () -> Void = {}
    /// The page of permissions is wider than the others.
    var resize: (CGSize) -> Void = { _ in }, close: () -> Void = {}
    /// Where the page of permissions was opened from.
    private(set) var place = Permits.Place.main
    let chooser = Chooser.shared
    /// The build machine takes its pictures of one screen and stays on it, whatever is already allowed there.
    var holds = false
    /// The screens that led here, for Back.
    private var trail: [Step] = []
    private var rewinding = false
    /// The face that was just learned, so that it can be named, or learned again after Back.
    private(set) var added: UUID?
    /// The camera was chosen, or there was nothing to choose.
    private var choseCamera = false
    /// What got "Not now".
    private var skipped: Set<Permit> = []
    /// The one permission the setup is at.
    @Published var needs = Permit.camera
    var say: (String, Bool) -> Void = { _, _ in }

    let scene = Landscape()
    private let camera = Camera()
    private var turnNumber = 0, single = false
    private var ears: Set<AnyCancellable> = []
    /// Trying it from the settings, not during the setup.
    private(set) var trying = false

    /// In the settings it's a part of their page, and only the first setup has a window of its own.
    private let inside: Bool
    /// Where to come back to when macOS wants the app started again for a permission.
    var here: Permits.Place { inside ? .settings : .setup }
    init(inside: Bool = false) { self.inside = inside; step = inside ? .main : Variant.asks ? .choose : !Prefs.setUp ? .welcome : Self.toured ? .main : .tour; paint(); hear() }
    /// A Mac that is locked or asleep doesn't look through the camera for the setup.
    private func hear() {
        let w = NSWorkspace.shared.notificationCenter
        let gone = [w.publisher(for: NSWorkspace.willSleepNotification), w.publisher(for: NSWorkspace.screensDidSleepNotification), w.publisher(for: NSWorkspace.sessionDidResignActiveNotification),
                    DistributedNotificationCenter.default().publisher(for: Notification.Name("com.apple.screenIsLocked"))]
        for p in gone { p.sink { [weak self] _ in DispatchQueue.main.async { self?.rest() } }.store(in: &ears) }
    }
    /// The camera goes off while a face is being learned or tried, and "Try again" brings it back.
    private func rest() {
        guard step == .face || step == .test, !captured, problem == nil else { return }
        turnNumber += 1; camera.stop(); scene.photo = nil; scene.checking = false; checking = false
        (title, hint, wrong) = ("The camera is off", "", false)
        scene.show(.small, sun: 0, bright: true); problem = "It switches off by itself after a while."
    }
    /// With a notch, that shows everything itself.
    private static var toured: Bool { Prefs.toured || Edition.notch }
    var walk: () -> Void = {}
    /// What the walkthrough in this window goes through, and whether an update has just brought something new.
    private(set) var lessons = Lesson.all([])
    @Published var updated = false
    func tour(_ l: [Lesson]) { guard !l.isEmpty else { return }; lessons = l; withAnimation(.open) { updated = false }; go(.tour) }
    /// What the notch would say, where there is none.
    @Published var note: Mark?
    func tell(note t: String, _ bad: Bool) {
        let m = Mark(words: t, bad: bad)
        withAnimation(.open) { note = m }
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.6) { [weak self] in if self?.note == m { withAnimation(.close) { self?.note = nil } } }
    }

    func go(_ s: Step) {
        problem = nil; wrong = false
        let to = s == .main && !Self.toured ? .tour : s
        // Going to where one has been is the same as going back there.
        if s == .main { trail = [] } else if !rewinding, to != step { if let i = trail.lastIndex(of: to) { trail.removeSubrange(i...) } else { trail.append(step) } }
        // Only these two screens look through the camera.
        if to != .face, to != .test { camera.stop() }
        withAnimation(.open) { step = to }; paint(); resize(Self.size(step)); if s == .main, Edition.notch, !inside { if !Prefs.toured { walk() } else if Prefs.setUp { close() } }
    }
    /// Every screen of the setup is as wide as the others, 496 with the ears, and as high as what it shows.
    static let wide: CGFloat = 468
    static func size(_ s: Step) -> CGSize {
        if s == .permits { return PermitsView.size(rows: PermitsView.rows, room: PermitsView.room) }
        let high: CGFloat
        switch s {
        case .choose: high = 440
        case .welcome, .done, .name: high = s == .name ? 250 : 300
        case .allow: high = 312
        case .camera: high = max(290, 202 + 50 * CGFloat(Camera.all().count))
        case .password: high = 282
        case .face, .test: high = 420
        case .look: high = 300
        case .inside: high = 322
        case .permits, .main, .visitors, .tour: return CGSize(width: Landscape.size.width, height: min(Landscape.size.height, PermitsView.room))
        }
        return CGSize(width: wide, height: min(high, PermitsView.room))
    }

    var canBack: Bool { single || trail.contains { $0 != .allow } }
    /// One screen back. What was allowed stays allowed, so those screens are passed over.
    func back() {
        turnNumber += 1; camera.stop(); checking = false
        if single { return leaveCamera() }
        rewinding = true; defer { rewinding = false }
        while let p = trail.popLast() {
            switch p {
            case .allow, .done: continue
            case .face:
                // It's learned anew, in place of the one from a moment ago.
                if let a = added { try? Vault.shared.setFaces(Vault.shared.faces.filter { $0.id != a }); faces = Vault.shared.faces; added = nil }
                go(.face); return learn()
            case .name: if added == nil { continue }; return go(.name)
            case .test: return test(home: false)
            default: return go(p)
            }
        }
        go(.welcome)
    }

    /// What the landscape shows on each step. It's day while face unlock is on.
    func paint() {
        let on = !Edition.face || Unlocker.missing == nil, day = on ? 1.0 : 0
        (scene.awake, scene.eyes, scene.follows) = (true, .zero, step == .main)
        switch step {
        case .choose: scene.show(.plain, sun: 0)
        case .welcome: if Edition.face { scene.show(.demo, sun: 0) } else { scene.show(.plain, sun: 1, bright: true) }
        case .permits: scene.show(.plain, sun: Edition.face ? 0 : 1, bright: true)
        case .allow: if needs == .camera { scene.forget(); scene.show(.waiting, sun: 0) } else { scene.eyes = .zero; scene.show(.key, sun: 0) }
        case .face, .test: scene.forget(); scene.show(.waiting, sun: 0)
        case .camera, .name, .look, .inside: scene.show(.plain, sun: 0)
        case .password: scene.eyes = CGVector(dx: 0, dy: 0.9); scene.show(.key, sun: 0)
        case .done: scene.show(.small, sun: 1, bright: true); scene.jump()
        case .main: scene.forget(); scene.awake = on; scene.show(.small, sun: day)
        case .tour: scene.forget(); scene.show(.small, sun: 1, bright: true)
        case .visitors: scene.floor = 104; scene.show(.plain, sun: day)
        }
    }

    /// The first thing that face unlock still needs, or nil when it can begin. One thing at a time, in this order.
    private var ahead: Step? {
        if skipped.contains(.camera) { return nil }
        if !Camera.allowed { return .allow }
        if Vault.shared.faces.isEmpty { return !choseCamera && Camera.all().count > 1 ? .camera : .face }
        if skipped.contains(.accessibility) { return nil }
        if !Vault.shared.hasPassword { return .password }
        return Typist.allowed ? nil : .allow
    }
    private var wants: Bool { Edition.face && Prefs.face }
    /// With a notch, the first setup goes on to its two pages.
    private var notchToo: Bool { Edition.notch && !inside && !Prefs.toured }
    /// After the first screen it goes straight on. Everything that isn't needed for face unlock is asked for when it's first used.
    func begin() { skipped = []; next() }
    /// Then only what's still missing.
    func next() {
        if single { single = false; go(.main); changed(); return }
        if wants, let a = ahead {
            switch a {
            case .allow: allow(Camera.allowed ? .accessibility : .camera)
            case .face: owner { [self] in go(.face); learn() }
            default: go(a)
            }
            return
        }
        if notchToo { return go(.look) }
        let shows = wants || Edition.notch && !inside
        Prefs.finish(); go(shows ? .done : .main); changed()
    }
    /// The camera is the right one.
    func cameraChosen() { choseCamera = true; next() }
    /// "Finish" on the second page about the notch, and the panel is gone.
    func chosen() { Prefs.toured = true; Prefs.finish(); changed(); go(.main) }
    /// "Not now" for the password: face unlock waits, the rest of the setup goes on.
    func skipPassword() {
        if single || Prefs.setUp || inside { return leaveCamera() }
        skipped.insert(.accessibility); next()
    }

    // MARK: Permissions

    /// A screen with one permission on it. macOS asks its question after the button there.
    func allow(_ p: Permit) { needs = p; go(.allow) }
    /// It's been given.
    func granted() {
        guard step == .allow, !holds else { return }
        if single, needs == .camera { go(.face); learn() } else { next() }
    }
    /// "Not now": what's there is kept, and the rest can be done later in the settings.
    func notNow() {
        if single || Prefs.setUp || inside { single = false; go(.main); changed() } else { skipped.insert(needs); next() }
    }

    /// The page with all of them, which is in the settings.
    func permits(_ p: Permits.Place) {
        if p == .setup || p == .once { return next() }
        if inside {
            // They have a page of their own there.
            single = false; if step != .main { go(.main) }
            say("Allow what's missing first", true); return SettingsWindow.shared.model.go(.general, to: "Permissions")
        }
        place = p
        go(.permits)
    }
    func leavePermits() {
        Prefs.permits = Permit.edition; Prefs.permitPlace = nil
        go(.main); changed()
    }

    // MARK: Learning a face

    func addFace() { owner { [self] in single = true; added = nil; if Camera.allowed { go(.face); learn() } else { allow(.camera) } } }
    /// While an app is locked, the faces and the data only change for whoever shows that it's theirs.
    private func owner(_ then: @escaping () -> Void) {
        #if NOTCHONLY
        then()
        #else
        // Not any more when the page has been left while it asked.
        let me = turnNumber
        AppLock.shared.owner { [weak self] in if self?.turnNumber == me { then() } }
        #endif
    }
    var needsCheck: Bool {
        #if NOTCHONLY
        return false
        #else
        return AppLock.shared.needsCheck
        #endif
    }

    /// Shows the camera in the mirror, and how the face sits in it.
    private func begin(_ me: Int, _ frame: @escaping (Observation) -> Void) {
        // It doesn't stay on behind a window that nobody looks at.
        DispatchQueue.main.asyncAfter(deadline: .now() + (step == .test ? 30 : 90)) { [weak self] in
            if let self, self.turnNumber == me { self.rest() }
        }
        camera.start(picture: { [weak self] p in
            guard let self, self.turnNumber == me, self.scene.mode != .done else { return }
            self.scene.photo = p
            if self.scene.mode == .waiting { self.scene.show(.camera, sun: 0) }
        }, failed: { [weak self] m in
            guard let self, self.turnNumber == me else { return }
            (self.title, self.hint) = ("The camera didn't start", "")
            self.scene.show(.small, sun: 0, bright: true); self.problem = m
        }) { [weak self] o in
            let place = o.place
            if let place { DispatchQueue.main.async { if let self, self.turnNumber == me { self.scene.seen = place } } }
            frame(o)
        }
    }

    func learn() {
        turnNumber += 1
        let me = turnNumber, e = Enroller()
        (captured, wrong, stuck, title, hint, problem) = (false, false, false, "Look at the camera", "", nil)
        paint()
        begin(me) { [weak self] o in
            if e.step == .done { return }
            e.feed(o)
            let (t, h, l, r, c, u, done) = (e.title, e.hint, e.left, e.right, e.centre, e.turn, e.result)
            DispatchQueue.main.async {
                guard let self, self.turnNumber == me, !self.captured else { return }
                self.tell(t, h)
                // The mirror shows the other way round than the person turns.
                (self.scene.left, self.scene.right, self.scene.centre, self.scene.turn) = (l, r, c, -u)
                if let done { self.keep(done) }
            }
        }
    }
    private func tell(_ t: String, _ h: String) {
        if title != t { withAnimation(.small) { title = t } }
        if hint != h { withAnimation(.small) { hint = h } }
    }

    /// Looks for a face it knows, with the same rules as at the lock screen.
    func test(home: Bool) {
        let faces = Vault.shared.faces
        if faces.isEmpty { return next() }
        if !Camera.allowed { return allow(.camera) }
        trying = home; turnNumber += 1
        let me = turnNumber, careful = Prefs.careful
        (captured, wrong, stuck, title, hint) = (false, false, false, "Now let's try it", "Just look at the camera.")
        go(.test)
        var scan: Scanner?, from = -1.0, fails = 0, over = false
        begin(me) { [weak self] o in
            if from < 0 { from = o.time + 1.2 }
            if over || o.time < from { return }
            let s = scan ?? Scanner(faces: faces, start: o.time, careful: careful)
            scan = s
            s.feed(o)
            if s.state == .running {
                let h = o.face == nil ? o.dark ? "It's too dark to see you" : "Move your face into view" : o.small ? "Move a little closer" : o.close ? "Move back a little" : ""
                DispatchQueue.main.async {
                    guard let self, self.turnNumber == me else { return }
                    self.wrong = false; self.scene.checking = true; self.tell("Look at the camera", h)
                }
                return
            }
            if s.state == .passed {
                over = true
                let name = s.person?.name ?? ""
                DispatchQueue.main.async { if let self, self.turnNumber == me { self.passed(name) } }
                return
            }
            let why = s.state == .noFace ? "No face in view" : s.stranger ? "Face not recognised" : "That took too long"
            scan = nil; fails += 1; from = o.time + 1.6
            let n = fails
            DispatchQueue.main.async {
                guard let self, self.turnNumber == me else { return }
                self.scene.checking = false; self.scene.shake()
                withAnimation(.small) { self.wrong = true; self.stuck = n >= 3 }
                self.tell(why, "Let's try that again.")
            }
        }
    }
    private func passed(_ name: String) {
        let me = turnNumber
        withAnimation(.open) { captured = true; wrong = false }
        tell(trying && !name.isEmpty ? "Hi, \(name)" : "That's you", "")
        scene.show(.done, sun: 1)
        camera.stop()
        NSHapticFeedbackManager.defaultPerformer.perform(.levelChange, performanceTime: .now)
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.1) { if self.turnNumber == me { if self.trying { self.go(.main) } else { self.next() } } }
    }

    private func keep(_ t: Templates) {
        let me = turnNumber
        withAnimation(.open) { captured = true }
        tell("Got it", "")
        (scene.left, scene.right) = (1, 1); scene.show(.done, sun: 0)
        camera.stop()
        var t = t, list = Vault.shared.faces
        added = t.id
        t.name = list.isEmpty ? NSFullUserName().split(separator: " ").first.map(String.init) ?? "Me" : "Face \(list.count + 1)"
        list.append(t)
        do { try Vault.shared.setFaces(list); faces = list } catch { problem = error.localizedDescription; return }
        NSHapticFeedbackManager.defaultPerformer.perform(.levelChange, performanceTime: .now)
        // The ring closes, the check draws, and it holds for 0.6 s.
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.1) { if self.turnNumber == me { self.go(.name) } }
    }
    /// The name of the face that was just learned, and then on.
    func named(_ name: String) {
        let n = name.trimmingCharacters(in: .whitespacesAndNewlines)
        var l = Vault.shared.faces
        if !n.isEmpty, let i = l.firstIndex(where: { $0.id == added }) { l[i].name = n; try? Vault.shared.setFaces(l); faces = l }
        next()
    }

    /// Forgets what the first setup learned, and learns it anew.
    func again() {
        owner { [self] in turnNumber += 1; camera.stop(); try? Vault.shared.setFaces([]); faces = []; go(.face); learn() }
    }
    func skipTest() { turnNumber += 1; camera.stop(); next() }
    var leaves: Bool { Prefs.setUp || inside }
    func leaveCamera() { turnNumber += 1; camera.stop(); single = false; go(Prefs.setUp || inside ? .main : .welcome) }
    func closed() { turnNumber += 1; camera.stop(); scene.photo = nil }

    // MARK: Password

    func changePassword() { single = true; go(.password) }

    func save(_ p: String) {
        checking = true; problem = nil
        DispatchQueue.global(qos: .userInitiated).async {
            let right = Vault.isRight(p)
            var trouble: String?
            if right == false { trouble = "That isn't the password of this Mac" } else {
                do { try Vault.shared.setPassword(p) } catch { trouble = error.localizedDescription }
            }
            DispatchQueue.main.async { self.checking = false; if let trouble { self.problem = trouble } else { if Prefs.setUp { self.say("Password saved", false) }; self.next() } }
        }
    }

    func remove(_ f: Templates) { owner { [self] in try? Vault.shared.setFaces(Vault.shared.faces.filter { $0.id != f.id }); faces = Vault.shared.faces; paint(); changed(); say("Face removed", false) } }
    func rename(_ f: Templates, _ n: String) {
        owner { [self] in
            var l = Vault.shared.faces
            if let i = l.firstIndex(where: { $0.id == f.id }) { l[i].name = n; try? Vault.shared.setFaces(l); faces = l; say("Name saved", false) }
        }
    }
    /// Everything goes, the list of locked apps too, which is kept with the password.
    func deleteAll(done: @escaping () -> Void = {}) { owner { [self] in wipe(); done() } }
    private func wipe() {
        // A face that is being learned must not be saved after everything was deleted.
        turnNumber += 1; camera.stop()
        if Edition.notch { WallMatch.shared.set(false); Sender.shared.stop(); Moving.shared.forget(); Wallpaper.shared.putBack() }
        // The calendar is kept with the same key, so it has to go too.
        Agenda.shared.forget(); DiscordCall.shared.forget(); MailAccounts.shared.forget(); Stocks.shared.removeKey()
        if !Edition.face { Vault.shared.deleteAll(); AskState.shared.removeKey(); say("API key deleted", false); objectWillChange.send(); return }
        Vault.shared.deleteAll(); Visitors.shared.deleteAll(); AskState.shared.removeKey(); faces = []; Prefs.fails = 0
        // With a notch it stays set up, or the settings would only open the first setup from now on.
        if !Edition.notch { Prefs.setUp = false }
        scene.photo = nil; go(inside ? .main : .welcome); changed()
    }
}

// MARK: Pieces

/// The one thing to do on a screen: white, as wide as the words.
struct Big: ButtonStyle {
    @Environment(\.isEnabled) private var on
    @State private var over = false
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(.system(size: 15.5, weight: .semibold)).foregroundStyle(.black).frame(width: 388, height: 52)
            .background(RoundedRectangle(cornerRadius: 13, style: .continuous).fill(over && on ? Color(red: 226 / 255, green: 227 / 255, blue: 230 / 255) : .white))
            .opacity(on ? 1 : 0.45).scaleEffect(c.isPressed ? 0.965 : over && on ? 1.012 : 1).animation(.small, value: c.isPressed).animation(.easeOut(duration: 0.14), value: over).onHover { over = $0 }
    }
}
struct Quiet: ButtonStyle {
    var size: CGFloat = 13.5
    @State private var over = false
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(.system(size: size, weight: .semibold)).foregroundStyle(.white.opacity(c.isPressed ? 0.4 : over ? 0.9 : 0.63)).frame(height: 30).contentShape(Rectangle())
            .scaleEffect(c.isPressed ? 0.95 : 1).animation(.small, value: c.isPressed).animation(.easeOut(duration: 0.14), value: over).onHover { over = $0 }
    }
}

/// White with black words, so that it stands out.
struct Plainly: ButtonStyle {
    var wide = true
    @State private var over = false
    init(wide: Bool = true) { self.wide = wide }
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(.system(size: 12.5, weight: .semibold)).foregroundStyle(.black).padding(.horizontal, 14).frame(maxWidth: wide ? .infinity : nil).frame(height: 30)
            .background(Capsule().fill(.white.opacity(c.isPressed ? 0.75 : over ? 0.92 : 1))).contentShape(Capsule()).onHover { over = $0 }
    }
}

/// The main button of the settings.
struct Broad: ButtonStyle {
    @State private var over = false
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(.system(size: 15, weight: .semibold)).foregroundStyle(.black).frame(width: 330, height: 48)
            .background(Capsule().fill(LinearGradient(colors: [.white, Color(white: 0.8)], startPoint: .top, endPoint: .bottom)))
            .brightness(over && !c.isPressed ? 0.06 : 0).scaleEffect(c.isPressed ? 0.97 : over ? 1.012 : 1).animation(.small, value: c.isPressed).animation(.easeOut(duration: 0.14), value: over).onHover { over = $0 }
    }
}
/// Black glass with a silver edge, lit from above.
struct Slab: ViewModifier {
    var corner = 18.0
    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: corner, style: .continuous)
        content.background(Surface.rgb(0x1E1E23), in: shape)
    }
}
/// What the settings lie on.
struct Plain: View {
    var body: some View {
        ZStack {
            LinearGradient(colors: [Color(white: 0.09), .black], startPoint: .top, endPoint: .bottom)
            RadialGradient(colors: [.white.opacity(0.07), .clear], center: UnitPoint(x: 0.5, y: 0.25), startRadius: 0, endRadius: 300)
        }
    }
}

/// A flat sheet on the landscape, without edges or shine of its own.
struct Sheet: ViewModifier {
    var lift = 0.1
    func body(content: Content) -> some View { content.background(RoundedRectangle(cornerRadius: 13, style: .continuous).fill(.white.opacity(lift))) }
}

/// A button of the setup: the main one is white, the other one barely there.
struct Primary: ButtonStyle {
    var main = true
    @Environment(\.isEnabled) private var on
    @State private var over = false
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(.system(size: 13.5, weight: .semibold)).foregroundStyle(main ? Color.black : .white).frame(maxWidth: .infinity).frame(height: 40)
            .background(Capsule().fill(main ? Color.white.opacity(over && on ? 0.89 : 1) : Color.white.opacity(over ? 0.16 : 0.11))).contentShape(Capsule())
            .opacity(on ? 1 : 0.45).scaleEffect(c.isPressed ? 0.96 : 1).animation(.small, value: c.isPressed).animation(.easeOut(duration: 0.14), value: over).onHover { over = $0 }
    }
}

/// Two equal buttons at the bottom, or one.
struct SetupRow<P: View>: View {
    var back: (() -> Void)?
    var word = "Back"
    @ViewBuilder var primary: P
    var body: some View {
        HStack(spacing: 10) {
            if let back { Button(word, action: back).buttonStyle(Primary(main: false)).keyboardShortcut(.cancelAction) }
            primary
        }
    }
}

/// A row to choose from: 44 high, the chosen one has a line round it and a check.
struct SetupChoice: View {
    var title: String
    var line: String?
    var on: Bool, go: () -> Void
    var body: some View {
        Button { withAnimation(.small) { go() } } label: {
            HStack(spacing: 10) {
                VStack(alignment: .leading, spacing: 0) {
                    Text(title).font(.system(size: 13, weight: .semibold))
                    if let line { Text(line).font(.system(size: 11.5)).foregroundStyle(.white.opacity(0.62)) }
                }.lineLimit(1)
                Spacer(minLength: 0)
                if on { Image(systemName: "checkmark").font(.system(size: 13, weight: .medium)) }
            }.padding(.horizontal, 14).frame(height: 44).modifier(SetupTile()).overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(.white.opacity(0.82), lineWidth: 1.5).opacity(on ? 1 : 0))
                .contentShape(Rectangle())
        }.buttonStyle(Press(grow: 1.01)).accessibilityAddTraits(on ? .isSelected : [])
    }
}
/// White 9% with a light line at the top edge.
struct SetupTile: ViewModifier {
    func body(content: Content) -> some View {
        let shape = RoundedRectangle(cornerRadius: 14, style: .continuous)
        content.background(shape.fill(.white.opacity(0.09)))
            .overlay(shape.strokeBorder(LinearGradient(colors: [.white.opacity(0.14), .clear], startPoint: .top, endPoint: .center), lineWidth: 0.5))
    }
}

/// The old screen moves up and blurs out, then the new one rises out of the blur.
private struct Swap: ViewModifier {
    var y: CGFloat, blur: CGFloat, shows: Double
    func body(content: Content) -> some View { content.offset(y: y).blur(radius: blur).opacity(shows) }
    static var move: AnyTransition {
        if Move.still { return .opacity }
        let there = Swap(y: 0, blur: 0, shows: 1)
        return .asymmetric(insertion: AnyTransition.modifier(active: Swap(y: 8, blur: 6, shows: 0), identity: there).animation(.easeOut(duration: 0.18).delay(0.1)),
                           removal: AnyTransition.modifier(active: Swap(y: -8, blur: 6, shows: 0), identity: there).animation(.easeIn(duration: 0.12)))
    }
}

struct MainWindow: View {
    @ObservedObject var s: Setup
    @ObservedObject private var permits = Permits.shared
    @State private var password = ""
    @State private var name = ""
    @State private var camera = Camera.choose()?.uniqueID
    @FocusState private var typing: Bool

    var body: some View {
        ZStack(alignment: .top) {
            if s.step == .main || s.step == .visitors { Plain() } else { Color.black }
            Group {
                switch s.step {
                case .choose: ChoosePage(c: s.chooser) { Prefs.face = true; s.begin() }
                case .main: MainPage(s: s)
                case .visitors: VisitorsPage(s: s)
                case .tour: Tour(s: s)
                case .permits: PermitsView(place: s.place, high: PermitsView.high(rows: PermitsView.rows, room: PermitsView.room), leave: s.leavePermits).padding(.horizontal, 34)
                default: screen
                }
            }
            .id(String(describing: s.step) + (s.step == .allow ? s.needs.rawValue : "")).transition(Swap.move)
        }
        .frame(idealWidth: Setup.size(s.step).width, maxWidth: .infinity, idealHeight: Setup.size(s.step).height, maxHeight: .infinity).clipped().coordinateSpace(name: "window")
        .overlay(alignment: .top) {
            if let n = s.note { HStack(spacing: 9) { SignMark(bad: n.bad); Text(n.words).font(.system(size: 13, weight: .semibold)) }.padding(.horizontal, 16).frame(height: 38).background(Capsule().fill(.black).overlay(Capsule().strokeBorder(.white.opacity(0.18), lineWidth: 0.8))).padding(.top, 12).id(n.id).transition(.move(edge: .top).combined(with: .opacity)) }
        }
        .foregroundStyle(.white).environment(\.colorScheme, .dark).ignoresSafeArea()
    }

    /// One title and one line for each screen.
    private var said: (String, String) {
        switch s.step {
        case .welcome where !Edition.face: return ("Meet your notch", "Music, files and more, at the top of your screen.")
        case .welcome: return ("Your face opens this Mac", "It takes a minute. Everything stays on this Mac.")
        case .allow where s.needs == .camera: return ("Allow the camera", "So your face can unlock this Mac.")
        case .allow: return ("Allow Accessibility", "So FaceNotch can type your password at the lock screen.")
        case .camera: return ("Choose your camera", "Use the one you usually sit in front of.")
        case .name: return ("Name this face", "You can add more faces later.")
        case .password: return ("Your password, just once", s.checking ? "Checking with macOS" : "FaceNotch types it at the lock screen for you. It is stored encrypted on this Mac.")
        case .look: return ("Pick a look", "There is much more in Settings.")
        case .inside: return ("Pick what you want inside", "Click to switch on or off.")
        case .done:
            if Edition.face, Prefs.face { return Unlocker.missing == nil ? ("You're all set", "Lock your Mac and look at the camera. A good photo could still fool it.") : ("Almost there", "Finish face unlock any time in Settings.") }
            return ("You're all set", "Point at the notch to open it.")
        default: return (s.title, s.hint)
        }
    }

    @ViewBuilder private var screen: some View {
        if s.step == .face || s.step == .test { scan } else {
            VStack(alignment: .leading, spacing: 0) {
                Text(said.0).font(.system(size: 22, weight: .semibold)).tracking(-0.44).lineLimit(1).minimumScaleFactor(0.8).id(said.0).transition(.blurReplace)
                let detail = s.problem ?? said.1
                Text(detail).font(.system(size: 13)).lineSpacing(2).foregroundStyle(s.problem == nil ? Color.white.opacity(0.62) : Self.red).fixedSize(horizontal: false, vertical: true).padding(.top, 5).id(detail).transition(.blurReplace)
                content.padding(.top, 18)
                Spacer(minLength: 12)
                buttons
            }.frame(maxWidth: .infinity, alignment: .leading).padding(.horizontal, 24).padding(.vertical, 22)
        }
    }
    static let red = Color(red: 1, green: 122 / 255, blue: 114 / 255)

    /// The round picture, two lines, and a quiet word below. It moves on by itself.
    private var scan: some View {
        VStack(spacing: 0) {
            ScanRing(scene: s.scene, done: s.captured, failed: s.wrong).frame(width: 250, height: 250)
            let title = s.step == .face && s.captured ? "Got it" : s.title
            Text(title).font(.system(size: 18, weight: .semibold)).foregroundStyle(s.wrong ? Self.red : .white).id(title).transition(.blurReplace).padding(.top, 16)
            let line = s.problem ?? (s.step != .face ? s.hint : s.captured ? "Your face stays on this Mac." : !s.hint.isEmpty ? s.hint : s.title == "Look at the camera" ? "" : "Turn toward the empty marks.")
            Text(line.isEmpty ? " " : line).font(.system(size: 13)).foregroundStyle(s.problem == nil ? Color.white.opacity(0.62) : Self.red).multilineTextAlignment(.center).lineLimit(2).padding(.top, 4)
            HStack(spacing: 22) {
                if s.problem != nil { Button("Try again") { if s.step == .face { s.learn() } else { s.test(home: s.trying) } }.keyboardShortcut(.defaultAction) }
                if s.step == .face { Button("Cancel") { s.back() }.keyboardShortcut(.cancelAction) }
                else {
                    Button(s.trying ? "Back" : "Skip") { if s.trying { s.leaveCamera() } else { s.skipTest() } }.keyboardShortcut(.cancelAction)
                    if s.stuck, !s.trying { Button("Learn my face again") { s.again() } }
                }
            }.buttonStyle(Quiet(size: 11.5)).padding(.top, 12).opacity(s.captured ? 0 : 1).disabled(s.captured)
            Spacer(minLength: 0)
        }.frame(maxWidth: .infinity).padding(.horizontal, 24).padding(.top, 20)
    }

    @ViewBuilder private var content: some View {
        switch s.step {
        case .welcome: Badge(size: 72).frame(maxWidth: .infinity)
        case .allow:
            VStack(alignment: .leading, spacing: 11) {
                ForEach(s.needs.facts(notch: Edition.notch), id: \.words) { f in
                    HStack(alignment: .firstTextBaseline, spacing: 10) {
                        Image(systemName: f.symbol).font(.system(size: 13, weight: .medium)).foregroundStyle(Surface.rgb(0x6DB3FF)).frame(width: 20).accessibilityHidden(true)
                        Text(f.words).font(.system(size: 12.5)).foregroundStyle(.white.opacity(0.85)).fixedSize(horizontal: false, vertical: true)
                    }
                }
            }.frame(maxWidth: .infinity, alignment: .leading)
        case .camera:
            VStack(spacing: 6) {
                ForEach(Camera.all(), id: \.uniqueID) { c in SetupChoice(title: c.localizedName, on: c.uniqueID == camera) { camera = c.uniqueID; Prefs.camera = c.uniqueID } }
            }
        case .name:
            field(TextField("", text: $name, prompt: Text("Name").foregroundColor(.white.opacity(0.44))).onSubmit { s.named(name) })
                .onAppear { name = s.faces.first { $0.id == s.added }?.name ?? ""; typing = true }
        case .password:
            field(SecureField("", text: $password, prompt: Text("Password").foregroundColor(.white.opacity(0.44))).onSubmit(send)).onAppear { typing = true }
        case .look: LookPick()
        case .inside: InsidePick()
        default: EmptyView()
        }
    }
    private func field<F: View>(_ f: F) -> some View {
        f.textFieldStyle(.plain).font(.system(size: 14)).padding(.horizontal, 14).frame(height: 44).modifier(SetupTile())
            .overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(Surface.rgb(0x5AA8FF), lineWidth: 1.5).opacity(typing ? 1 : 0)).focused($typing)
    }

    private var back: (() -> Void)? { s.canBack ? { password = ""; s.back() } : nil }

    @ViewBuilder private var buttons: some View {
        switch s.step {
        case .welcome: SetupRow(back: back) { Button("Continue") { if Edition.face { Prefs.face = true }; s.begin() }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
        case .allow: AllowStep(s: s)
        case .camera: SetupRow(back: back) { Button("Continue") { s.cameraChosen() }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
        case .name: SetupRow(back: back) { Button("Continue") { s.named(name) }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
        case .password:
            SetupRow(back: { password = ""; s.skipPassword() }, word: "Not now") { Button("Continue", action: send).buttonStyle(Primary()).disabled(password.isEmpty || s.checking) }
        case .look: SetupRow(back: back) { Button("Continue") { s.go(.inside) }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
        case .inside: SetupRow(back: back) { Button("Finish") { s.chosen() }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
        case .done:
            if Edition.face, Prefs.face, Unlocker.missing == nil {
                SetupRow(back: { s.go(.main) }, word: "Done") { Button("Lock now and try it") { s.go(.main); Unlocker.lockNow() }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
            } else { Button("Done") { s.go(.main) }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
        case .choose, .face, .test, .main, .visitors, .tour, .permits: EmptyView()
        }
    }
    private func send() { guard !password.isEmpty, !s.checking else { return }; let p = password; password = ""; s.save(p) }
}

/// The first of the two pages about the notch: how it looks. Only the notch changes, never the wallpaper.
struct LookPick: View {
    @ObservedObject private var modes = Modes.shared
    private static let wall = Scenery.all.first { $0.id == "calm-fuji" }?.small()
    var body: some View {
        HStack(alignment: .top, spacing: 10) {
            tile("Black", AnyShapeStyle(Color.black), on: modes.style.surface == .black) { modes.style.surface = .black }
            tile("Glass", AnyShapeStyle(LinearGradient(colors: [Surface.rgb(0x6A7699).opacity(0.67), Surface.rgb(0x2A3048).opacity(0.67)], startPoint: .top, endPoint: .bottom)), on: modes.style.surface.isGlass) { modes.style.surface = .liquid }
            tile("Gradient", AnyShapeStyle(LinearGradient(colors: [Surface.rgb(0x5B3DF5), Surface.rgb(0x0A0914), Surface.rgb(0xFF5FA2)], startPoint: .bottomLeading, endPoint: .bottomTrailing)), on: modes.style.surface == .gradient) { modes.style.surface = .gradient; modes.style.gradient = 0 }
        }
    }
    private func tile(_ name: String, _ fill: AnyShapeStyle, on: Bool, _ pick: @escaping () -> Void) -> some View {
        Button { withAnimation(.open) { pick() } } label: {
            VStack(spacing: 6) {
                Color.clear.frame(height: 86).frame(maxWidth: .infinity)
                    .background { if let w = Self.wall { Image(decorative: w, scale: 1).resizable().scaledToFill() } else { Surface.rgb(0x39465A) } }
                    .overlay(alignment: .top) { UnevenRoundedRectangle(bottomLeadingRadius: 12, bottomTrailingRadius: 12, style: .continuous).fill(fill).frame(width: 62, height: 30) }
                    .clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
                    .overlay(RoundedRectangle(cornerRadius: 16, style: .continuous).strokeBorder(.white, lineWidth: 2).opacity(on ? 1 : 0))
                Text(name).font(.system(size: 12, weight: .semibold))
            }.contentShape(Rectangle())
        }.buttonStyle(Press()).accessibilityAddTraits(on ? .isSelected : [])
    }
}

/// The second one: what's in it.
struct InsidePick: View {
    @ObservedObject private var modes = Modes.shared
    @State private var lyrics = Prefs.lyrics
    var body: some View {
        Wrap(gap: 8) {
            chip("Music", \.musicPage); chip("Calendar", \.calendar); chip("Weather", \.weather); chip("File tray", \.shelf); chip("Copy bar", \.copies)
            chip("Controls", \.controls); chip("Timer", \.timer); chip("Search", \.search); chip("Note", \.note)
            pill("Lyrics", on: lyrics) { lyrics.toggle(); Prefs.lyrics = lyrics }
            if Edition.ai { chip("Claude Code", \.claude) }
        }
    }
    private func chip(_ name: String, _ k: WritableKeyPath<Style, Bool>) -> some View { pill(name, on: modes.style[keyPath: k]) { modes.style[keyPath: k].toggle() } }
    private func pill(_ name: String, on: Bool, _ flip: @escaping () -> Void) -> some View {
        Button { withAnimation(.small) { flip() } } label: {
            Text(name).font(.system(size: 12.5, weight: .semibold)).fixedSize().foregroundStyle(on ? Color.black : .white).padding(.horizontal, 14).frame(height: 32)
                .background(Capsule().fill(.white.opacity(on ? 1 : 0.1))).contentShape(Capsule())
        }.buttonStyle(Press()).accessibilityAddTraits(on ? .isSelected : [])
    }
}

/// One after the other, on a new line when there's no room.
private struct Wrap: Layout {
    var gap: CGFloat
    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let w = proposal.width ?? 420
        return CGSize(width: w, height: spots(w, subviews).high)
    }
    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        for (v, at) in zip(subviews, spots(bounds.width, subviews).at) { v.place(at: CGPoint(x: bounds.minX + at.x, y: bounds.minY + at.y), proposal: .unspecified) }
    }
    private func spots(_ width: CGFloat, _ subviews: Subviews) -> (at: [CGPoint], high: CGFloat) {
        var at: [CGPoint] = [], x: CGFloat = 0, y: CGFloat = 0, row: CGFloat = 0
        for v in subviews {
            let z = v.sizeThatFits(.unspecified)
            if x > 0, x + z.width > width { x = 0; y += row + gap; row = 0 }
            at.append(CGPoint(x: x, y: y)); x += z.width + gap; row = max(row, z.height)
        }
        return (at, y + row)
    }
}

/// Which camera face unlock looks through. There's only something to choose with more than one.
struct CameraChips: View {
    var changed: () -> Void = {}
    @State private var list = Camera.all()
    @State private var on = Camera.choose()?.uniqueID
    var body: some View {
        Group {
            if list.count > 1 {
                ViewThatFits(in: .horizontal) {
                    HStack(spacing: 8) { chips }
                    VStack(alignment: .leading, spacing: 6) { chips }
                }
            }
        }
        .onReceive(NotificationCenter.default.publisher(for: AVCaptureDevice.wasConnectedNotification).receive(on: DispatchQueue.main)) { _ in look() }
        .onReceive(NotificationCenter.default.publisher(for: AVCaptureDevice.wasDisconnectedNotification).receive(on: DispatchQueue.main)) { _ in look() }
    }
    private var chips: some View {
        ForEach(list, id: \.uniqueID) { c in
            Chip(c.localizedName, "web.camera", on: c.uniqueID == on) {
                if c.uniqueID == on { return }
                Prefs.camera = c.uniqueID; on = c.uniqueID; changed()
            }
        }
    }
    private func look() { list = Camera.all(); on = Camera.choose()?.uniqueID }
}

struct MainPage: View, Rows {
    @ObservedObject var s: Setup
    @State private var face = Prefs.face
    @State private var careful = Prefs.careful
    @State private var visitors = Visitors.shared.new
    @State private var login = SMAppService.mainApp.status == .enabled
    @State private var sure = false
    @State private var copied = false
    @State private var looking = false
    @State private var later = false
    @State private var removing = false
    @ObservedObject private var newest = Updates.shared
    @ObservedObject private var permits = Permits.shared

    private var missing: String? { _ = permits.states; return face ? Unlocker.missing : "Switched off" }

    /// The face, and what there is to know in one line.
    private func head(_ t: String, _ d: String, awake: Bool) -> some View {
        VStack(spacing: 0) {
            Badge(size: 96).saturation(awake ? 1 : 0.4).opacity(awake ? 1 : 0.6).animation(.small, value: awake).padding(.top, 44)
            Text(t).font(.system(size: 24, weight: .semibold)).tracking(-0.4).turns(t).padding(.top, 16)
            Text(d).font(.system(size: 13.5)).foregroundStyle(Color.dim).multilineTextAlignment(.center).turns(d).padding(.top, 5)
        }.frame(width: 388)
    }

    var body: some View {
        ScrollView {
            VStack(spacing: 0) {
                // With a notch, it's offered there.
                if !Edition.notch, newest.found != nil, !later {
                    UpdatePage(u: newest) { withAnimation(.close) { later = true } }.frame(height: UpdatePage.height(newest) - 24).padding(16).frame(width: 388).modifier(Slab()).padding(.top, 44).padding(.bottom, -20).transition(.opacity.combined(with: .move(edge: .top)))
                }
                if s.updated {
                    NewsPage(lessons: Lesson.fresh([], after: Prefs.since), show: { s.tour(Lesson.fresh([], after: Prefs.since)) }, later: { withAnimation(.close) { s.updated = false } }).frame(height: NewsPage.height - 30).padding(16).frame(width: 388).modifier(Slab()).padding(.top, 44).padding(.bottom, -20).transition(.opacity.combined(with: .move(edge: .top)))
                }
                if Edition.face { faceUnlock } else { head("FaceNotch", "Point at the notch to open it.", awake: true) }
                #if !NOTCHONLY
                if Edition.face { LockedAppsCard() }
                #endif
                group {
                    if Edition.notch { row("Settings of the notch", "chevron.right") { s.settings() }; line }
                    toggle("Open when I sign in", nil, $login) { on in
                        do { if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } } catch { login = SMAppService.mainApp.status == .enabled; s.say("macOS didn't allow it", true) }
                    }
                    line
                    row("Permissions", "chevron.right") { s.permits(.main) }
                    line
                    HStack {
                        Text("Version \(Updates.mine)"); BetaTag(); Spacer()
                        if looking || newest.part != nil { ProgressView().controlSize(.small) }
                        else if let n = newest.found { small("Update to \(n.version)") { newest.go(); s.say("Getting version \(n.version)", false) } }
                        else { small("Look now") { looking = true; newest.look { ok in looking = false; if newest.found == nil { s.say(ok ? "You have the newest" : "No connection right now", !ok) } } } }
                    }.frame(height: 46)
                }
                if !Edition.notch {
                    group {
                        row("Walkthrough", "chevron.right") { s.tour(Lesson.all([])) }
                        if !Lesson.fresh([], after: Prefs.since).isEmpty { line; row("What's new", "chevron.right") { s.tour(Lesson.fresh([], after: Prefs.since)) } }
                    }
                }
                HStack(spacing: 18) {
                    Button(copied ? "Copied" : "Copy log") { let b = NSPasteboard.general; b.clearContents(); b.setString(Log.text, forType: .string); copied = true }.buttonStyle(Quiet())
                    Button("Credits") { if let u = Bundle.main.url(forResource: "Credits", withExtension: "txt") { NSWorkspace.shared.open(u) } }.buttonStyle(Quiet())
                    if Edition.face || AskState.kept { Button(Edition.face ? "Delete my data" : "Delete my API key") { sure = true }.buttonStyle(Quiet()) }
                    if !Edition.notch { Button("Uninstall") { removing = true }.buttonStyle(Plainly(wide: false)) }
                    Button("Quit") { NSApp.terminate(nil) }.buttonStyle(Quiet())
                }.padding(.vertical, 16).animation(.small, value: copied)
            }.frame(maxWidth: .infinity)
            .animation(.open, value: missing).animation(.open, value: s.faces.map(\.id)).animation(.open, value: newest.found == nil).animation(.small, value: looking).animation(.small, value: newest.part == nil)
        }
        .scrollIndicators(.never).onAppear { permits.look() }
        .overlay { if removing { UninstallCard { removing = false } } }
        .confirmationDialog(Edition.face ? "Delete your face and the stored password?" : "Delete your API key?", isPresented: $sure) { Button("Delete", role: .destructive) { s.deleteAll() } } message: { Text(!Edition.face ? "It's the only secret kept here. Your settings stay." : Edition.ai ? "The pictures of who tried to get in and your API key go too." : "The pictures of who tried to get in go too.") }
    }

    @ViewBuilder private var faceUnlock: some View {
        head(missing == nil ? "Face unlock is on" : face ? "Almost there" : "Face unlock is off",
             missing == nil ? visitors == 0 ? "Just look at the camera when your Mac is locked." : visitors == 1 ? "Someone else tried to get in." : "Someone else tried to get in \(visitors) times." : face ? missing! + "." : Edition.notch ? "The notch works without it." : "Switch it on below.", awake: face)
        Group {
            if face, missing != nil { Button("Finish the setup") { s.next() }.buttonStyle(Broad()) }
            else if face { Button("Lock now and try it") { Unlocker.lockNow() }.buttonStyle(Broad()) }
        }.padding(.top, 20).padding(.bottom, 4)

        group {
            toggle("Unlock with my face", nil, $face) { Prefs.face = $0; s.changed() }
            line
            toggle("Stricter photo check", "Harder to fool with a picture, but slower in poor light", $careful) { Prefs.careful = $0 }
        }
        if !s.faces.isEmpty || face {
            group {
                ForEach(s.faces) { f in VStack(spacing: 0) { FaceRow(s: s, f: f); line }.transition(.opacity) }
                if s.faces.count < 5 { row("Add a face", "plus") { s.addFace() }; line }
                row("Change password", "chevron.right") { s.changePassword() }
                line
                row("Who tried to get in", "chevron.right", visitors) { s.go(.visitors) }
            }
        }
    }
}

struct FaceRow: View {
    @ObservedObject var s: Setup
    let f: Templates
    @State private var name = ""
    var body: some View {
        HStack(spacing: 10) {
            Image(systemName: "lock.fill").font(.system(size: 14))
            TextField("Name", text: $name).textFieldStyle(.plain).onAppear { name = f.name }.onChange(of: f.name) { _, n in name = n }
                // Until it's allowed, the field shows the name that's kept.
                .onSubmit { let waits = s.needsCheck; s.rename(f, name); if waits { name = f.name } }
            Spacer()
            Button { s.remove(f) } label: { Image(systemName: "trash").font(.system(size: 12)).foregroundStyle(Color.dim).frame(width: 26, height: 26) }.buttonStyle(Press()).help("Remove this face")
        }.frame(height: 46)
    }
}

/// Green when it's on, like in the settings of macOS.
struct Switch: ToggleStyle {
    func makeBody(configuration c: Configuration) -> some View {
        Button { withAnimation(.small) { c.isOn.toggle() } } label: {
            Capsule().fill(c.isOn ? Surface.rgb(0x34C759) : .white.opacity(0.18)).frame(width: 42, height: 25)
                .overlay(alignment: c.isOn ? .trailing : .leading) { Circle().fill(.white).shadow(color: .black.opacity(0.3), radius: 1.5, y: 1).padding(2) }
        }.buttonStyle(Press())
    }
}
