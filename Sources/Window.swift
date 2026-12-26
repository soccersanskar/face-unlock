import ServiceManagement
import SwiftUI
import AVFoundation

enum Step: Equatable { case choose, welcome, permits, allow, face, test, password, done, main, visitors, tour
    /// The setup has its landscape. The window's own pages are plain, so that nothing distracts from them.
    var isPlain: Bool { self == .main || self == .visitors || self == .choose }
}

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

    func go(_ s: Step) { problem = nil; wrong = false; withAnimation(.open) { step = s == .main && !Self.toured ? .tour : s }; paint(); resize(Self.size(step)); if s == .main, Edition.notch, !inside { if !Prefs.toured { walk() } else if Prefs.setUp { close() } } }
    static func size(_ s: Step) -> CGSize { s == .choose ? CGSize(width: 520, height: 570) : s == .permits ? PermitsView.size(rows: PermitsView.rows, room: PermitsView.room) : s == .main ? CGSize(width: Landscape.size.width, height: min(Landscape.size.height, PermitsView.room)) : Landscape.size }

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
        return Typist.allowed ? nil : .allow
    }
    private var wants: Bool { Edition.face && Prefs.face }

    /// After the welcome it goes straight on. Everything that isn't needed for face unlock is asked for when it's first used.
    func begin() { next() }
    /// Then only what's still missing.
    func next() {
        if single { single = false; go(.main); changed(); return }
        guard wants else { Prefs.finish(); go(.main); changed(); return }
        switch ahead {
        case .allow?: allow(Camera.allowed ? .accessibility : .camera)
        case .face?: go(.face); learn()
        case .password?: go(.password)
        default: Prefs.finish(); go(.done); changed()
        }
    }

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
        single = false
        if needs == .accessibility, !Vault.shared.faces.isEmpty { Prefs.finish(); go(.main); changed() } else { go(Prefs.setUp || inside ? .main : .welcome) }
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

    func addFace() { single = true; if Camera.allowed { go(.face); learn() } else { allow(.camera) } }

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
        t.name = list.isEmpty ? NSFullUserName().split(separator: " ").first.map(String.init) ?? "Me" : "Face \(list.count + 1)"
        list.append(t)
        do { try Vault.shared.setFaces(list); faces = list } catch { problem = error.localizedDescription; return }
        NSHapticFeedbackManager.defaultPerformer.perform(.levelChange, performanceTime: .now)
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.9) { if self.turnNumber == me { if self.single { self.next() } else { self.test(home: false) } } }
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

struct MainWindow: View {
    @ObservedObject var s: Setup
    @State private var password = ""
    @FocusState private var typing: Bool

    var body: some View {
        ZStack(alignment: .bottomLeading) {
            if s.step.isPlain { Plain() } else { LandscapeView(scene: s.scene, live: s.step == .face || s.step == .test) }
            // The list of permissions lies on a dark sheet, through which the landscape can just be seen.
            Surface.rgb(0x141418).opacity(s.step == .permits ? 0.76 : 0).allowsHitTesting(false)
            Group {
                switch s.step {
                case .choose: ChoosePage(c: s.chooser) { s.go(.welcome) }
                case .main: MainPage(s: s)
                case .visitors: VisitorsPage(s: s)
                case .tour: Tour(s: s)
                case .permits: PermitsView(place: s.place, high: PermitsView.high(rows: PermitsView.rows, room: PermitsView.room), leave: s.leavePermits).padding(.horizontal, 34)
                default: words
                }
            }
            .id(String(describing: s.step)).transition(.asymmetric(insertion: s.step.isPlain ? .opacity : .identity, removal: .opacity.combined(with: .offset(y: -8)).animation(.easeOut(duration: 0.15))))
        }
        .frame(idealWidth: Setup.size(s.step).width, maxWidth: .infinity, idealHeight: Setup.size(s.step).height, maxHeight: .infinity).coordinateSpace(name: "window")
        .onPreferenceChange(Floor.self) { [scene = s.scene] y in if y != 0 { scene.floor = Double(y) } }
        // The eyes follow the pointer, and the landscape shifts a little with it.
        .onContinuousHover { p in
            if s.step == .password { return }
            if case .active(let at) = p { s.scene.eyes = CGVector(dx: min(1, max(-1, (at.x - 230) / 220)), dy: min(1, max(-1, (at.y - 237) / 300))) } else { s.scene.eyes = .zero }
        }
        .overlay(alignment: .top) {
            if let n = s.note { HStack(spacing: 9) { SignMark(bad: n.bad); Text(n.words).font(.system(size: 13, weight: .semibold)) }.padding(.horizontal, 16).frame(height: 38).background(Capsule().fill(.black).overlay(Capsule().strokeBorder(.white.opacity(0.18), lineWidth: 0.8))).padding(.top, 12).id(n.id).transition(.move(edge: .top).combined(with: .opacity)) }
        }
        .foregroundStyle(.white).environment(\.colorScheme, .dark).ignoresSafeArea()
    }

    private var live: Bool { s.step == .face || s.step == .test }

    private var said: (String, String) {
        switch s.step {
        case .welcome where !Edition.face: return ("Meet your notch", "Music, controls, copies, files and a timer, at the top of your screen. Point at the notch to open it.")
        case .allow where s.needs == .camera: return ("Allow the camera", "So FaceNotch can see you. Pictures never leave this Mac.")
        case .allow: return ("One last switch", "Switch FaceNotch on under Accessibility. It types your password at the lock screen with that.")
        case .welcome: return ("Your face opens this Mac", "It takes about a minute to set up. What your camera learns stays on this Mac.")
        case .password: return ("Your password, just once", s.checking ? "Checking with macOS" : "FaceNotch types it at the lock screen for you. It's stored encrypted, with a key that only this Mac has.")
        case .done: return ("You're all set", "Lock your Mac and look at the camera. It's a convenience: a good photo or video of you could still fool it.")
        default: return (s.title, s.hint)
        }
    }

    private var words: some View {
        VStack(alignment: .leading, spacing: 22) {
            VStack(alignment: .leading, spacing: 8) {
                Text(said.0).font(.system(size: 30, weight: .semibold)).tracking(-0.6).foregroundStyle(s.wrong ? Self.red : .white).id(said.0).transition(.blurReplace)
                let detail = s.problem ?? said.1
                Text(detail.isEmpty ? " " : detail).font(.system(size: 15)).lineSpacing(4).foregroundStyle(s.problem == nil ? Color.white.opacity(0.8) : Self.red).fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: .infinity, minHeight: live ? 44 : nil, alignment: .topLeading).id(detail).transition(.blurReplace)
            }.arrives(0).floor()
            VStack(alignment: .leading, spacing: 10) { buttons }.frame(minHeight: live ? 30 : nil, alignment: .leading)
        }.padding(.horizontal, 36).padding(.bottom, 30)
            // While a window asks for the least room, a very narrow text would be very high, and the window with it.
            .frame(maxWidth: .infinity, minHeight: 0, alignment: .bottomLeading)
    }
    static let red = Color(red: 1, green: 122 / 255, blue: 114 / 255)

    @ViewBuilder private var buttons: some View {
        switch s.step {
        case .welcome where !Edition.face:
            Button("Start") { s.begin() }.buttonStyle(Big()).keyboardShortcut(.defaultAction).arrives(1)
        case .welcome:
            Button("Start") { Prefs.face = true; s.begin() }.buttonStyle(Big()).keyboardShortcut(.defaultAction).arrives(1)
            if Edition.notch { Button("Only use the notch") { Prefs.face = false; s.begin() }.buttonStyle(Quiet()).arrives(2) }
        case .face, .test:
            if s.problem != nil { Button("Try again") { if s.step == .face { s.learn() } else { s.test(home: s.trying) } }.buttonStyle(Big()).keyboardShortcut(.defaultAction) }
            HStack(spacing: 22) {
                if s.step == .test, s.stuck, !s.trying { Button("Learn my face again") { s.again() }.buttonStyle(Quiet()) }
                Button(s.step == .face ? "Cancel" : s.trying ? "Back" : "Skip") { if s.step == .face || s.trying { s.leaveCamera() } else { s.skipTest() } }.buttonStyle(Quiet())
            }.opacity(s.captured ? 0 : 1).disabled(s.captured).arrives(1)
            if s.step == .face { CameraChips { s.learn() }.opacity(s.captured ? 0 : 1).disabled(s.captured) }
        case .allow: AllowStep(s: s)
        case .password:
            SecureField("", text: $password, prompt: Text("Mac password").foregroundColor(.white.opacity(0.4))).textFieldStyle(.plain).font(.system(size: 15.5)).padding(.horizontal, 16).frame(width: 388, height: 52).modifier(Sheet(lift: 0.13))
                .overlay(RoundedRectangle(cornerRadius: 13, style: .continuous).strokeBorder(.white, lineWidth: 1.5).opacity(typing ? 1 : 0)).focused($typing).onAppear { typing = true }.onSubmit(send)
                // It closes its eyes while the password is typed.
                .onChange(of: password) { _, p in s.scene.awake = p.isEmpty }.arrives(1)
            Button("Continue", action: send).buttonStyle(Big()).disabled(password.isEmpty || s.checking).arrives(2)
            Button(s.leaves ? "Cancel" : "Not now") { password = ""; s.leaveCamera() }.buttonStyle(Quiet()).arrives(3)
        case .done:
            Button("Lock now and try it") { s.go(.main); Unlocker.lockNow() }.buttonStyle(Big()).keyboardShortcut(.defaultAction).arrives(1)
            Button("Done") { s.go(.main) }.buttonStyle(Quiet()).arrives(2)
        case .choose, .main, .visitors, .tour, .permits: EmptyView()
        }
    }
    private func send() { guard !password.isEmpty, !s.checking else { return }; let p = password; password = ""; s.save(p) }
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
            Image(systemName: "face.smiling").font(.system(size: 16))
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
