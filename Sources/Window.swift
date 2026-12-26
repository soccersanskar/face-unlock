import ServiceManagement
import SwiftUI
import AVFoundation

enum Step: Equatable { case choose, welcome, permits, allow, face, name, test, password, look, inside, done, main, visitors, tour }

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
    /// Which way the screens slide.
    private(set) var forward = true
    /// The face that was just learned, so that it can be named, or learned again after Back.
    private(set) var added: UUID?
    /// The permission screen is for something chosen for the notch, not for face unlock.
    private(set) var extra = false
    /// What got "Not now".
    private var skipped: Set<Permit> = []
    private static let picked = "setupPicked"
    /// The one permission the setup is at.
    @Published var needs = Permit.camera
    var say: (String, Bool) -> Void = { _, _ in }

    let scene = Landscape()
    private let camera = Camera()
    private var turnNumber = 0, single = false
    /// Trying it from the settings, not during the setup.
    private(set) var trying = false

    /// In the settings it's a part of their page, and only the first setup has a window of its own.
    private let inside: Bool
    /// Where to come back to when macOS wants the app started again for a permission.
    var here: Permits.Place { inside ? .settings : .setup }
    init(inside: Bool = false) { self.inside = inside; step = inside ? .main : Variant.asks ? .choose : !Prefs.setUp ? .welcome : Self.toured ? .main : .tour; paint() }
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
        forward = !rewinding
        withAnimation(.open) { step = to }; paint(); resize(Self.size(step)); if s == .main, Edition.notch, !inside { if !Prefs.toured { walk() } else if Prefs.setUp { close() } }
    }
    /// Every screen of the setup is as wide as the others, and as high as what it shows.
    static func size(_ s: Step) -> CGSize {
        if s == .permits { return PermitsView.size(rows: PermitsView.rows, room: PermitsView.room) }
        let high: CGFloat
        switch s {
        case .choose: high = 570
        case .welcome, .done: high = 420
        case .allow, .password: high = 400
        case .name: high = 440
        case .face, .test: high = 560
        case .look: high = 440
        case .inside: high = 540
        case .permits, .main, .visitors, .tour: high = Landscape.size.height
        }
        return CGSize(width: Landscape.size.width, height: min(high, PermitsView.room))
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
        case .name, .look, .inside: scene.show(.plain, sun: 0)
        case .password: scene.eyes = CGVector(dx: 0, dy: 0.9); scene.show(.key, sun: 0)
        case .done: scene.show(.small, sun: 1, bright: true); scene.jump()
        case .main: scene.forget(); scene.awake = on; scene.show(.small, sun: day)
        case .tour: scene.forget(); scene.show(.small, sun: 1, bright: true)
        case .visitors: scene.floor = 104; scene.show(.plain, sun: day)
        }
    }

    /// The first thing that face unlock still needs, or nil when it can begin. One thing at a time, in this order.
    private var ahead: Step? {
        if !Camera.allowed { return .allow }
        if Vault.shared.faces.isEmpty { return .face }
        if !Vault.shared.hasPassword { return .password }
        return Typist.allowed || skipped.contains(.accessibility) ? nil : .allow
    }
    /// With a notch, the first setup goes on to its two pages.
    private var notchToo: Bool { Edition.notch && !inside && !Prefs.toured }
    /// What was chosen for the notch and needs a yes from macOS.
    static func wanted(_ s: Style) -> [Permit] { (s.knobs.contains("mirror") ? [.camera] : []) + (s.alerts ? [.accessibility] : []) }
    private var wants: Bool { Edition.face && Prefs.face }

    /// After the welcome it goes straight on. Everything that isn't needed for face unlock is asked for when it's first used.
    func begin() { next() }
    /// Then only what's still missing.
    func next() {
        extra = false
        if single { single = false; go(.main); changed(); return }
        if wants, let a = ahead {
            switch a {
            case .allow: allow(Camera.allowed ? .accessibility : .camera)
            case .face: go(.face); learn()
            default: go(.password)
            }
            return
        }
        if notchToo {
            if !UserDefaults.standard.bool(forKey: Self.picked) { return go(.look) }
            if let p = Self.wanted(Modes.shared.style).first(where: { $0.now != .given && !skipped.contains($0) }) { extra = true; return allow(p) }
            Prefs.toured = true
        }
        let shows = wants || Edition.notch && !inside
        Prefs.finish(); go(shows ? .done : .main); changed()
    }
    /// The notch's two pages are through.
    func chosen() { UserDefaults.standard.set(true, forKey: Self.picked); changed(); next() }

    // MARK: Permissions

    /// A screen with one permission on it. The camera's question comes right away, after the click that led here.
    func allow(_ p: Permit) {
        needs = p; go(.allow)
        if p == .camera, !Camera.allowed, !Camera.refused { Permits.shared.ask(.camera, from: here) }
    }
    /// It's been given.
    func granted() {
        guard step == .allow, !holds else { return }
        if single, needs == .camera { go(.face); learn() } else { next() }
    }
    /// "Not now": what's there is kept, and the rest can be done later in the settings.
    func notNow() {
        if extra { skipped.insert(needs); return next() }
        single = false
        if needs == .accessibility, !Vault.shared.faces.isEmpty { skipped.insert(.accessibility); next() } else { go(Prefs.setUp || inside ? .main : .welcome) }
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

    func addFace() { single = true; added = nil; if Camera.allowed { go(.face); learn() } else { allow(.camera) } }

    /// Shows the camera in the mirror, and how the face sits in it.
    private func begin(_ me: Int, _ frame: @escaping (Observation) -> Void) {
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
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.9) { if self.turnNumber == me { if self.trying { self.go(.main) } else { self.next() } } }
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
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { if self.turnNumber == me { self.go(.name) } }
    }
    /// The name of the face that was just learned, and then on.
    func named(_ name: String) {
        let n = name.trimmingCharacters(in: .whitespacesAndNewlines)
        var l = Vault.shared.faces
        if !n.isEmpty, let i = l.firstIndex(where: { $0.id == added }) { l[i].name = n; try? Vault.shared.setFaces(l); faces = l }
        if single { next() } else { test(home: false) }
    }

    /// Forgets what the first setup learned, and learns it anew.
    func again() {
        turnNumber += 1; camera.stop(); try? Vault.shared.setFaces([]); faces = []; go(.face); learn()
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

    func remove(_ f: Templates) { try? Vault.shared.setFaces(Vault.shared.faces.filter { $0.id != f.id }); faces = Vault.shared.faces; paint(); changed(); say("Face removed", false) }
    func rename(_ f: Templates, _ n: String) {
        var l = Vault.shared.faces
        if let i = l.firstIndex(where: { $0.id == f.id }) { l[i].name = n; try? Vault.shared.setFaces(l); faces = l; say("Name saved", false) }
    }
    func deleteAll() {
        if Edition.notch { Sender.shared.stop(); Moving.shared.forget(); Wallpaper.shared.putBack() }
        // The calendar is kept with the same key, so it has to go too.
        Agenda.shared.forget(); DiscordCall.shared.forget()
        if !Edition.face { Vault.shared.deleteAll(); AskState.shared.removeKey(); say("API key deleted", false); objectWillChange.send(); return }
        Vault.shared.deleteAll(); Visitors.shared.deleteAll(); AskState.shared.removeKey(); faces = []; Prefs.setUp = false; Prefs.fails = 0; scene.photo = nil; go(inside ? .main : .welcome); changed()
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
    @State private var over = false
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(.system(size: 13.5, weight: .semibold)).foregroundStyle(.white.opacity(c.isPressed ? 0.4 : over ? 0.9 : 0.63)).frame(height: 30).contentShape(Rectangle())
            .scaleEffect(c.isPressed ? 0.95 : 1).animation(.small, value: c.isPressed).animation(.easeOut(duration: 0.14), value: over).onHover { over = $0 }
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

/// The one thing to do on a screen, as wide as the room beside Back.
struct Primary: ButtonStyle {
    @Environment(\.isEnabled) private var on
    @State private var over = false
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(.system(size: 15, weight: .semibold)).foregroundStyle(.black).frame(maxWidth: .infinity).frame(height: 48)
            .background(Capsule().fill(over && on ? Color(white: 0.89) : .white))
            .opacity(on ? 1 : 0.45).scaleEffect(c.isPressed ? 0.965 : 1).animation(.small, value: c.isPressed).animation(.easeOut(duration: 0.14), value: over).onHover { over = $0 }
    }
}

/// Back, and the one button beside it.
struct SetupRow<P: View>: View {
    var back: (() -> Void)?
    @ViewBuilder var primary: P
    var body: some View {
        HStack(spacing: 10) {
            if let back {
                Button(action: back) {
                    Text("Back").font(.system(size: 14, weight: .semibold)).padding(.horizontal, 24).frame(height: 48).background(Capsule().fill(.white.opacity(0.12)))
                }.buttonStyle(Press()).keyboardShortcut(.cancelAction)
            }
            primary
        }
    }
}

/// A short blur and slide from one screen to the next.
private struct Swap: ViewModifier {
    var x: CGFloat, blur: CGFloat, shows: Double
    func body(content: Content) -> some View { content.offset(x: x).blur(radius: blur).opacity(shows) }
    static func move(_ forward: Bool) -> AnyTransition {
        if Move.still { return .opacity }
        let way: CGFloat = forward ? 1 : -1, there = Swap(x: 0, blur: 0, shows: 1)
        return .asymmetric(insertion: .modifier(active: Swap(x: 34 * way, blur: 8, shows: 0), identity: there),
                           removal: .modifier(active: Swap(x: -34 * way, blur: 8, shows: 0), identity: there))
    }
}

struct MainWindow: View {
    @ObservedObject var s: Setup
    @ObservedObject private var modes = Modes.shared
    @ObservedObject private var permits = Permits.shared
    @State private var password = ""
    @State private var name = ""
    @FocusState private var typing: Bool

    var body: some View {
        ZStack(alignment: .bottomLeading) {
            if s.step == .main || s.step == .visitors { Plain() } else { Color.black }
            Group {
                switch s.step {
                case .choose: ChoosePage(c: s.chooser) { s.go(.welcome) }
                case .main: MainPage(s: s)
                case .visitors: VisitorsPage(s: s)
                case .tour: Tour(s: s)
                case .permits: PermitsView(place: s.place, high: PermitsView.high(rows: PermitsView.rows, room: PermitsView.room), leave: s.leavePermits).padding(.horizontal, 34)
                default: screen
                }
            }
            .id(String(describing: s.step) + (s.step == .allow ? s.needs.rawValue : "")).transition(Swap.move(s.forward))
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
        case .allow where s.needs == .camera: return ("Allow the camera", s.extra ? "For the mirror in your notch." : "So FaceNotch can see you. Pictures never leave this Mac.")
        case .allow: return ("Allow Accessibility", s.extra ? "To show notifications in your notch." : "FaceNotch types your password at the lock screen with it.")
        case .name: return ("Name this face", "So you can tell your faces apart.")
        case .password: return ("Your password, just once", s.checking ? "Checking with macOS" : "Stored encrypted, and typed only at the lock screen.")
        case .look: return ("Pick a look", "You can change it any time in Settings.")
        case .inside: return ("Pick what goes inside", "Click to add or take away.")
        case .done:
            if Edition.face, Prefs.face { return Unlocker.missing == nil ? ("You're all set", "Lock your Mac and look at the camera. A good photo could still fool it.") : ("Almost there", "Finish face unlock any time in Settings.") }
            return ("You're all set", "Point at the notch to open it.")
        default: return (s.title, s.hint)
        }
    }

    private var screen: some View {
        VStack(spacing: 0) {
            art.frame(maxWidth: .infinity, maxHeight: .infinity)
            Text(said.0).font(.system(size: 26, weight: .semibold)).tracking(-0.5).multilineTextAlignment(.center).foregroundStyle(s.wrong ? Self.red : .white).id(said.0).transition(.blurReplace).arrives(0)
            let detail = s.problem ?? said.1
            Text(detail.isEmpty ? " " : detail).font(.system(size: 13.5)).lineSpacing(3).multilineTextAlignment(.center).foregroundStyle(s.problem == nil ? Color.dim : Self.red)
                .lineLimit(2).minimumScaleFactor(0.85).frame(maxWidth: .infinity, minHeight: 36, alignment: .top).id(detail).transition(.blurReplace).padding(.top, 8).arrives(0)
            fields.padding(.top, 10).arrives(1)
            buttons.padding(.top, 16).arrives(2)
        }.padding(.horizontal, 36).padding(.top, 28).padding(.bottom, 26)
            // While a window asks for the least room, a very narrow text would be very high, and the window with it.
            .frame(maxWidth: .infinity, minHeight: 0)
    }
    static let red = Color(red: 1, green: 122 / 255, blue: 114 / 255)

    private func tile(_ symbol: String) -> some View {
        Image(systemName: symbol).font(.system(size: 38, weight: .medium)).frame(width: 88, height: 88).background(RoundedRectangle(cornerRadius: 24, style: .continuous).fill(.white.opacity(0.1))).accessibilityHidden(true)
    }

    @ViewBuilder private var art: some View {
        switch s.step {
        case .welcome: Badge(size: 112)
        case .allow: tile(s.needs.symbol)
        case .face, .test: ScanRing(scene: s.scene, done: s.captured, failed: s.wrong).aspectRatio(1, contentMode: .fit).frame(maxWidth: 270, maxHeight: 270)
        case .name: ScanRing(scene: s.scene, done: true, failed: false).frame(width: 120, height: 120)
        case .password: tile("lock.fill")
        case .look: LookPick()
        case .inside: InsidePick()
        case .done: SignMark(size: 88)
        case .choose, .main, .visitors, .tour, .permits: EmptyView()
        }
    }

    @ViewBuilder private var fields: some View {
        switch s.step {
        case .face: CameraChips { s.learn() }.opacity(s.captured ? 0 : 1).disabled(s.captured)
        case .name:
            field(TextField("", text: $name, prompt: Text("Name").foregroundColor(.white.opacity(0.4))).onSubmit { s.named(name) })
                .onAppear { name = s.faces.first { $0.id == s.added }?.name ?? ""; typing = true }
        case .password:
            field(SecureField("", text: $password, prompt: Text("Mac password").foregroundColor(.white.opacity(0.4))).onSubmit(send)).onAppear { typing = true }
        default: EmptyView()
        }
    }
    private func field<F: View>(_ f: F) -> some View {
        f.textFieldStyle(.plain).font(.system(size: 15.5)).padding(.horizontal, 18).frame(height: 48).modifier(Sheet(lift: 0.13))
            .overlay(RoundedRectangle(cornerRadius: 13, style: .continuous).strokeBorder(.white, lineWidth: 1.5).opacity(typing ? 1 : 0)).focused($typing)
    }

    private var back: (() -> Void)? { s.canBack ? { password = ""; s.back() } : nil }

    @ViewBuilder private var buttons: some View {
        VStack(spacing: 8) {
            switch s.step {
            case .welcome:
                SetupRow(back: back) { Button("Start") { if Edition.face { Prefs.face = true }; s.begin() }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
                if Edition.face, Edition.notch { Button("Only use the notch") { Prefs.face = false; s.begin() }.buttonStyle(Quiet()) }
            case .face, .test:
                SetupRow(back: s.captured ? nil : back) {
                    if s.problem != nil { Button("Try again") { if s.step == .face { s.learn() } else { s.test(home: s.trying) } }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
                    else if s.step == .test, !s.trying, !s.captured { Button("Skip") { s.skipTest() }.buttonStyle(Primary()) }
                    else { Spacer().frame(height: 48) }
                }
                if s.step == .test, s.stuck, !s.trying { Button("Learn my face again") { s.again() }.buttonStyle(Quiet()) }
            case .allow: AllowStep(s: s, back: back)
            case .name: SetupRow(back: back) { Button("Continue") { s.named(name) }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
            case .password:
                SetupRow(back: back) { Button("Continue", action: send).buttonStyle(Primary()).disabled(password.isEmpty || s.checking) }
                if !s.leaves { Button("Not now") { password = ""; s.leaveCamera() }.buttonStyle(Quiet()) }
            case .look: SetupRow(back: back) { Button("Continue") { s.go(.inside) }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
            case .inside: SetupRow(back: back) { Button("Continue") { s.chosen() }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
            case .done:
                if Edition.face, Prefs.face, Unlocker.missing == nil {
                    Button("Lock now and try it") { s.go(.main); Unlocker.lockNow() }.buttonStyle(Primary()).keyboardShortcut(.defaultAction)
                    Button("Done") { s.go(.main) }.buttonStyle(Quiet())
                } else { Button("Done") { s.go(.main) }.buttonStyle(Primary()).keyboardShortcut(.defaultAction) }
            case .choose, .main, .visitors, .tour, .permits: EmptyView()
            }
        }
    }
    private func send() { guard !password.isEmpty, !s.checking else { return }; let p = password; password = ""; s.save(p) }
}

/// The first of the two pages about the notch: how it looks. Only the notch changes, never the wallpaper.
struct LookPick: View {
    @ObservedObject private var modes = Modes.shared
    var body: some View {
        LazyVGrid(columns: Array(repeating: GridItem(.fixed(116), spacing: 10), count: 3), spacing: 10) {
            ForEach(Looks.ready) { o in
                let on = modes.style.surface == o.surface && modes.style.accent == o.accent
                Button { withAnimation(.open) { modes.style = o.on(modes.style) } } label: {
                    VStack(spacing: 8) {
                        UnevenRoundedRectangle(bottomLeadingRadius: 14, bottomTrailingRadius: 14, style: .continuous).fill(fill(o)).frame(width: 84, height: 38)
                            .overlay { Circle().fill(Style.colours[o.accent ?? 0]).frame(width: 9, height: 9).offset(y: 6) }
                        Text(o.name).font(.system(size: 12, weight: .semibold))
                        Spacer(minLength: 0)
                    }.frame(width: 116, height: 78).background(RoundedRectangle(cornerRadius: 16, style: .continuous).fill(Color(white: on ? 0.24 : 0.12)))
                        .overlay(RoundedRectangle(cornerRadius: 16, style: .continuous).strokeBorder(.white, lineWidth: 1.5).opacity(on ? 1 : 0))
                }.buttonStyle(Press()).accessibilityAddTraits(on ? .isSelected : [])
            }
        }
    }
    private func fill(_ o: Looks.One) -> LinearGradient {
        let two: [Color]
        switch o.surface {
        case .black, .music: two = [.black, .black]
        case .graphite: two = [Surface.rgb(0x17181B), Surface.rgb(0x2E3036)]
        case .frosted: two = [Surface.rgb(0x30333C), Surface.rgb(0x5A5E6A)]
        case .liquid: two = [Surface.rgb(0x1A1A2C), Surface.rgb(0x5B6B8C)]
        case .gradient: two = [Surface.rgb(o.gradientOne ?? 0x5B3DF5), Surface.rgb(o.gradientTwo ?? 0xFF5FA2)]
        }
        return LinearGradient(colors: two, startPoint: .topLeading, endPoint: .bottomTrailing)
    }
}

/// The second one: what's in it.
struct InsidePick: View {
    @ObservedObject private var modes = Modes.shared
    private struct One { var name: String, symbol: String, on: WritableKeyPath<Style, Bool>, needs: String? }
    private static let all: [One] = [
        One(name: "Music", symbol: "music.note", on: \.musicPage), One(name: "Weather", symbol: "cloud.sun", on: \.weather),
        One(name: "Calendar", symbol: "calendar", on: \.calendar), One(name: "Timer", symbol: "timer", on: \.timer),
        One(name: "Clipboard", symbol: "doc.on.clipboard", on: \.copies), One(name: "Files", symbol: "tray", on: \.shelf),
        One(name: "Notes", symbol: "square.and.pencil", on: \.note), One(name: "Notifications", symbol: "bell", on: \.alerts, needs: "Accessibility"),
    ]
    var body: some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 8), count: 2), spacing: 8) {
            ForEach(Self.all, id: \.name) { o in chip(o.name, o.symbol, o.needs, on: modes.style[keyPath: o.on]) { modes.style[keyPath: o.on].toggle() } }
            chip("Mirror", "person.crop.square", "Camera", on: modes.style.knobs.contains("mirror")) {
                if modes.style.knobs.contains("mirror") { modes.style.knobs.removeAll { $0 == "mirror" } } else { modes.style.knobs.append("mirror") }
            }
        }
    }
    private func chip(_ name: String, _ symbol: String, _ needs: String?, on: Bool, _ flip: @escaping () -> Void) -> some View {
        Button { withAnimation(.small) { flip() } } label: {
            HStack(spacing: 10) {
                Image(systemName: symbol).font(.system(size: 15, weight: .medium)).frame(width: 20)
                VStack(alignment: .leading, spacing: 0) {
                    Text(name).font(.system(size: 13, weight: .semibold))
                    if let needs { Text("Needs \(needs)").font(.system(size: 10.5)).foregroundStyle(on ? Color.black.opacity(0.55) : Color.dim) }
                }.lineLimit(1).minimumScaleFactor(0.85)
                Spacer(minLength: 0)
            }.padding(.horizontal, 12).frame(height: 44).foregroundStyle(on ? Color.black : .white)
                .background(RoundedRectangle(cornerRadius: 13, style: .continuous).fill(.white.opacity(on ? 1 : 0.1))).contentShape(Rectangle())
        }.buttonStyle(Press()).accessibilityAddTraits(on ? .isSelected : [])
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
                    if !Edition.notch { Button("Uninstall") { removing = true }.buttonStyle(Quiet()) }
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
            TextField("Name", text: $name).textFieldStyle(.plain).onAppear { name = f.name }.onSubmit { s.rename(f, name) }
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
