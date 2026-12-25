import AVFoundation
import ServiceManagement
import SwiftUI

enum Step: Equatable { case welcome, camera, face, test, password, typing, done, main, visitors, look, options(Part), tour }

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
    @Published var allowed = Typist.allowed
    @Published var asked = false
    var changed: () -> Void = {}, say: (String, Bool) -> Void = { _, _ in }

    let scene = Landscape()
    private let camera = Camera()
    private var turnNumber = 0, watch: Timer?, single = false
    /// Trying it from the settings, not during the setup.
    private(set) var trying = false

    init() { step = !Prefs.setUp ? .welcome : Prefs.toured ? .main : .tour; paint() }

    func go(_ s: Step) { problem = nil; wrong = false; withAnimation(.open) { step = s == .main && !Prefs.toured ? .tour : s }; paint() }

    /// What the landscape shows on each step. It's day while face unlock is on.
    func paint() {
        let on = !Edition.face || Unlocker.missing == nil, day = on ? 1.0 : 0
        (scene.open, scene.smile, scene.eyes, scene.follows) = (1, 0.5, .zero, step == .main)
        switch step {
        case .welcome: if Edition.face { scene.show(.demo, sun: 0) } else { scene.show(.plain, sun: 1, bright: true) }
        case .camera: scene.show(.small, sun: 0, bright: true)
        case .face, .test: scene.forget(); scene.show(.waiting, sun: 0)
        case .password: scene.eyes = CGVector(dx: 0, dy: 0.9); scene.show(.key, sun: 0)
        case .typing: scene.show(.key, sun: 0)
        case .done: scene.smile = 1; scene.show(.small, sun: 1, bright: true); scene.jump()
        case .main: scene.forget(); (scene.open, scene.smile) = on ? (1, 1) : (0, 0.25); scene.show(.small, sun: day)
        case .tour: scene.forget(); scene.show(.plain, sun: day, bright: true)
        case .visitors, .look, .options: scene.floor = 104; scene.show(.plain, sun: day)
        }
    }

    /// After the welcome, only what's still missing is asked for.
    func next() {
        if single { single = false; go(.main); changed(); return }
        if !Camera.allowed { go(.camera) }
        else if Vault.shared.faces.isEmpty { go(.face); learn() }
        else if !Vault.shared.hasPassword { go(.password) }
        else if !Typist.allowed { go(.typing); waitForPermission() }
        else { Prefs.finish(); go(.done); changed() }
    }

    func askCamera() {
        if Camera.refused {
            if let u = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Camera") { NSWorkspace.shared.open(u) }
            problem = "Switch on FaceNotch in the list, then come back"
            return
        }
        AVCaptureDevice.requestAccess(for: .video) { ok in DispatchQueue.main.async { if ok { self.next() } else { self.problem = "FaceNotch needs the camera to see you" } } }
    }

    // MARK: Learning a face

    func addFace() { single = true; if Camera.allowed { go(.face); learn() } else { single = false; go(.camera) } }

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
        if !Camera.allowed { return go(.camera) }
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
                let h = o.face == nil ? o.dark ? "It's too dark to see you" : "Move your face into view" : o.small ? "Move a little closer" : ""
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
    func leaveCamera() { turnNumber += 1; camera.stop(); single = false; go(Prefs.setUp ? .main : .welcome) }
    func closed() { turnNumber += 1; camera.stop(); scene.photo = nil; watch?.invalidate(); watch = nil }

    // MARK: Password and permission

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

    func askTyping() { asked = true; Typist.ask(); Typist.openSettings() }
    func waitForPermission() {
        watch?.invalidate()
        watch = Timer.scheduledTimer(withTimeInterval: 0.7, repeats: true) { [weak self] t in
            guard let self else { t.invalidate(); return }
            self.allowed = Typist.allowed
            if self.allowed, self.step == .typing { t.invalidate(); NSApp.activate(ignoringOtherApps: true); self.next() }
        }
    }

    func remove(_ f: Templates) { try? Vault.shared.setFaces(Vault.shared.faces.filter { $0.id != f.id }); faces = Vault.shared.faces; paint(); changed(); say("Face removed", false) }
    func rename(_ f: Templates, _ n: String) {
        var l = Vault.shared.faces
        if let i = l.firstIndex(where: { $0.id == f.id }) { l[i].name = n; try? Vault.shared.setFaces(l); faces = l; say("Name saved", false) }
    }
    func deleteAll() {
        if !Edition.face { Vault.shared.deleteAll(); AskState.shared.removeKey(); say("API key deleted", false); objectWillChange.send(); return }
        Vault.shared.deleteAll(); Visitors.shared.deleteAll(); AskState.shared.removeKey(); faces = []; Prefs.setUp = false; Prefs.fails = 0; scene.photo = nil; go(.welcome); changed()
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
            .opacity(on ? 1 : 0.45).scaleEffect(c.isPressed ? 0.965 : 1).animation(.small, value: c.isPressed).animation(.easeOut(duration: 0.14), value: over).onHover { over = $0 }
    }
}
struct Quiet: ButtonStyle {
    @State private var over = false
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(.system(size: 13.5, weight: .semibold)).foregroundStyle(.white.opacity(c.isPressed ? 0.4 : over ? 0.9 : 0.63)).frame(height: 30).contentShape(Rectangle()).onHover { over = $0 }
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
            LandscapeView(scene: s.scene, live: s.step == .face || s.step == .test)
            Group {
                switch s.step {
                case .main: MainPage(s: s)
                case .visitors: VisitorsPage(s: s)
                case .look: LookPage(s: s)
                case .options(let p): OptionsPage(s: s, part: p)
                case .tour: Tour(s: s)
                default: words
                }
            }
            .id(String(describing: s.step)).transition(.asymmetric(insertion: .identity, removal: .opacity.combined(with: .offset(y: -8)).animation(.easeOut(duration: 0.15))))
        }
        .frame(width: Landscape.size.width, height: Landscape.size.height).coordinateSpace(name: "window")
        .onPreferenceChange(Floor.self) { [scene = s.scene] y in if y != 0 { scene.floor = Double(y) } }
        // The eyes follow the pointer, and the landscape shifts a little with it.
        .onContinuousHover { p in
            if s.step == .password { return }
            if case .active(let at) = p { s.scene.eyes = CGVector(dx: min(1, max(-1, (at.x - 230) / 220)), dy: min(1, max(-1, (at.y - 237) / 300))) } else { s.scene.eyes = .zero }
        }
        .foregroundStyle(.white).environment(\.colorScheme, .dark).ignoresSafeArea()
    }

    private var live: Bool { s.step == .face || s.step == .test }

    private var said: (String, String) {
        switch s.step {
        case .welcome where !Edition.face: return ("Meet your notch", "Music, controls, copies, files and a timer, at the top of your screen. Point at the notch to open it.")
        case .welcome: return ("Your face opens this Mac", "It takes about a minute to set up. What your camera learns stays on this Mac.")
        case .camera: return ("Let it see you", "macOS asks once whether FaceNotch may use the camera.")
        case .password: return ("Your password, just once", s.checking ? "Checking with macOS" : "FaceNotch types it at the lock screen for you. It's stored encrypted, with a key that only this Mac has.")
        case .typing: return ("Let it unlock your Mac", s.asked ? permissionHelp : "To type your password at the lock screen, macOS has to allow FaceNotch to control this Mac. It uses this only for the lock screen.")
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
                    .frame(maxWidth: .infinity, minHeight: live ? 44 : 0, alignment: .topLeading).id(detail).transition(.blurReplace)
            }.arrives(0).floor()
            VStack(alignment: .leading, spacing: 10) { buttons }.frame(minHeight: live ? 30 : 0, alignment: .leading)
        }.padding(.horizontal, 36).padding(.bottom, 30).frame(maxWidth: .infinity, alignment: .leading)
    }
    static let red = Color(red: 1, green: 122 / 255, blue: 114 / 255)

    private var permissionHelp: String {
        Typist.newPage
            ? "Open System & App Protection Override and click +. Choose FaceNotch, then Override System Protections, not Choose Apps. Click OK on each item, then Allow."
            : "Switch on FaceNotch in the list. If it isn't there, click + and choose it in Applications."
    }

    @ViewBuilder private var buttons: some View {
        switch s.step {
        case .welcome where !Edition.face:
            Button("Start") { Prefs.finish(); s.go(.main); s.changed() }.buttonStyle(Big()).keyboardShortcut(.defaultAction).arrives(1)
        case .welcome:
            Button("Start") { s.next() }.buttonStyle(Big()).keyboardShortcut(.defaultAction).arrives(1)
            Button("Only use the notch") { Prefs.finish(); Prefs.face = false; s.go(.main); s.changed() }.buttonStyle(Quiet()).arrives(2)
        case .camera: Button("Continue") { s.askCamera() }.buttonStyle(Big()).keyboardShortcut(.defaultAction).arrives(1)
        case .face, .test:
            if s.problem != nil { Button("Try again") { if s.step == .face { s.learn() } else { s.test(home: s.trying) } }.buttonStyle(Big()).keyboardShortcut(.defaultAction) }
            HStack(spacing: 22) {
                if s.step == .test, s.stuck, !s.trying { Button("Learn my face again") { s.again() }.buttonStyle(Quiet()) }
                Button(s.step == .face ? "Cancel" : s.trying ? "Back" : "Skip") { if s.step == .face || s.trying { s.leaveCamera() } else { s.skipTest() } }.buttonStyle(Quiet())
            }.opacity(s.captured ? 0 : 1).disabled(s.captured).arrives(1)
        case .password:
            SecureField("", text: $password, prompt: Text("Mac password").foregroundColor(.white.opacity(0.4))).textFieldStyle(.plain).font(.system(size: 15.5)).padding(.horizontal, 16).frame(width: 388, height: 52).modifier(Sheet(lift: 0.13))
                .overlay(RoundedRectangle(cornerRadius: 13, style: .continuous).strokeBorder(.white, lineWidth: 1.5).opacity(typing ? 1 : 0)).focused($typing).onAppear { typing = true }.onSubmit(send)
                // It closes its eyes while the password is typed.
                .onChange(of: password) { _, p in s.scene.open = p.isEmpty ? 1 : 0 }.arrives(1)
            Button("Continue", action: send).buttonStyle(Big()).disabled(password.isEmpty || s.checking).arrives(2)
            Button(Prefs.setUp ? "Cancel" : "Not now") { password = ""; s.leaveCamera() }.buttonStyle(Quiet()).arrives(3)
        case .typing:
            Button(s.asked ? "Open the settings again" : "Open the settings") { s.askTyping() }.buttonStyle(Big()).keyboardShortcut(.defaultAction).arrives(1)
            HStack(spacing: 22) {
                if s.asked { Button("I've allowed it, start again") { App.restart() }.buttonStyle(Quiet()) }
                Button("Later") { Prefs.finish(); s.go(.main); s.changed() }.buttonStyle(Quiet())
            }.arrives(2)
        case .done:
            Button("Lock now and try it") { s.go(.main); Unlocker.lockNow() }.buttonStyle(Big()).keyboardShortcut(.defaultAction).arrives(1)
            Button("Done") { s.go(.main) }.buttonStyle(Quiet()).arrives(2)
        case .main, .visitors, .look, .options, .tour: EmptyView()
        }
    }
    private func send() { guard !password.isEmpty, !s.checking else { return }; let p = password; password = ""; s.save(p) }
}

struct MainPage: View, Rows {
    @ObservedObject var s: Setup
    @State private var face = Prefs.face
    @State private var careful = Prefs.careful
    @State private var tapeSound = Prefs.tapeSound
    @State private var visitors = Visitors.shared.new
    @ObservedObject private var modes = Modes.shared
    @State private var copies = Prefs.copies
    @State private var login = SMAppService.mainApp.status == .enabled
    @State private var sure = false
    @ObservedObject private var agents = Agents.shared
    @ObservedObject private var ask = AskState.shared
    @State private var answers = Prefs.claudeAnswers
    @State private var doneSound = Prefs.doneSound
    @State private var model = Prefs.model
    @State private var key = ""
    @State private var copied = false
    @State private var tone = Prefs.tone
    @State private var town = ""
    @State private var updates = Prefs.updates
    @State private var looking = false
    @ObservedObject private var newest = Updates.shared
    @ObservedObject private var weather = Weather.shared

    /// The words the small face sits on.
    private func head(_ t: String, _ d: String) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Text(t).font(.system(size: 30, weight: .semibold)).tracking(-0.6).id(t).transition(.blurReplace)
            Text(d).font(.system(size: 15)).foregroundStyle(.white.opacity(0.8)).fixedSize(horizontal: false, vertical: true).id(d).transition(.blurReplace)
        }.frame(maxWidth: .infinity, alignment: .leading).floor().arrives(0)
    }

    private var missing: String? { _ = s.allowed; return face ? Unlocker.missing : "Switched off" }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 0) {
                if Edition.face { faceUnlock } else { head("FaceNotch", "Point at the notch to open it.") }
                group {
                    HStack {
                        VStack(alignment: .leading, spacing: 2) { Text("Profile"); Text("Keeps the settings below").font(.system(size: 11.5)).foregroundStyle(Color.dim) }
                        Spacer()
                        Picker("", selection: Binding(get: { modes.active }, set: { modes.choose($0) })) { ForEach(Profile.all.indices, id: \.self) { Text(Profile.all[$0].1).tag($0) } }.labelsHidden().fixedSize()
                    }.frame(height: 54)
                    line
                    ForEach(Part.allCases, id: \.self) { p in row(p.title, "chevron.right") { s.go(.options(p)) }; line }
                    row("Colors, fonts and size", "chevron.right") { s.go(.look) }
                }
                forecast
                if !Edition.face {
                    group { toggle("Claude and Codex", agents.ai ? "Off disconnects both" : "See what they're doing, and ask Claude things", Binding(get: { agents.ai }, set: { agents.setAI($0) })) { _ in }.disabled(agents.busy) }
                }
                if Edition.ai { claude }
                group {
                    HStack { Text("Sounds of the notch"); Spacer(); Picker("", selection: $tone) { ForEach(Chime.tones.indices, id: \.self) { Text(Chime.tones[$0]).tag($0) } }.labelsHidden().fixedSize().onChange(of: tone) { _, n in Prefs.tone = n; Chime.play(.good) } }.frame(height: 46)
                    line
                    toggle("Sound in screen recordings", "What the Mac plays, never the microphone", $tapeSound) { Prefs.tapeSound = $0 }
                    line
                    toggle("Remember what I copy", "The last 40, until the app quits", $copies) { Prefs.copies = $0; s.changed() }
                    line
                    toggle("Open when I sign in", nil, $login) { on in
                        do { if on { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() } } catch { login = SMAppService.mainApp.status == .enabled; s.say("macOS didn't allow it", true) }
                    }
                    line
                    toggle("Tell me about new versions", "Asks GitHub at the start, sends nothing about you", $updates) { Prefs.updates = $0 }
                    line
                    HStack {
                        Text("Version \(Updates.mine)"); Spacer()
                        if looking || newest.part != nil { ProgressView().controlSize(.small) }
                        else if let n = newest.found { small("Update to \(n.version)") { newest.go(); s.say("Getting version \(n.version)", false) } }
                        else { small("Look now") { looking = true; newest.look { ok in looking = false; if newest.found == nil { s.say(ok ? "You have the newest" : "No connection right now", !ok) } } } }
                    }.frame(height: 46)
                }
                HStack(spacing: 18) {
                    Button(copied ? "Copied" : "Copy log") { let b = NSPasteboard.general; b.clearContents(); b.setString(Log.text, forType: .string); copied = true }.buttonStyle(Quiet())
                    Button("Credits") { if let u = Bundle.main.url(forResource: "Credits", withExtension: "txt") { NSWorkspace.shared.open(u) } }.buttonStyle(Quiet())
                    if Edition.face || AskState.kept { Button(Edition.face ? "Delete my data" : "Delete my API key") { sure = true }.buttonStyle(Quiet()) }
                    Button("Quit") { NSApp.terminate(nil) }.buttonStyle(Quiet())
                }.padding(.vertical, 16)
            }.frame(width: 388).padding(.top, 206).frame(maxWidth: .infinity)
        }
        .scrollIndicators(.never)
        .confirmationDialog(Edition.face ? "Delete your face and the stored password?" : "Delete your API key?", isPresented: $sure) { Button("Delete", role: .destructive) { s.deleteAll() } } message: { Text(!Edition.face ? "It's the only secret kept here. Your settings stay." : Edition.ai ? "The pictures of who tried to get in and your API key go too." : "The pictures of who tried to get in go too.") }
    }

    @ViewBuilder private var forecast: some View {
        group {
            HStack(spacing: 8) {
                TextField("", text: $town, prompt: Text(weather.spot?.name ?? "Your town, for the weather").foregroundColor(.white.opacity(weather.spot == nil ? 0.35 : 0.9))).textFieldStyle(.plain).onSubmit(setTown)
                if weather.busy { ProgressView().controlSize(.small) }
                else if !town.isEmpty { small("Set", setTown) }
                else if weather.spot != nil { small("Remove") { weather.put(nil); s.say("Weather is off", false) } }
                else { small("Find me") { weather.findMe(then: told) } }
            }.frame(height: 46)
            if weather.spot == nil { Text("Find me asks ipwho.is where your internet address is. The weather comes from open-meteo.com or met.no.").font(.system(size: 11.5)).foregroundStyle(Color.dim).frame(maxWidth: .infinity, alignment: .leading).fixedSize(horizontal: false, vertical: true).padding(.bottom, 12) } else {
                line
                HStack { Text("Degrees"); Spacer(); Picker("", selection: $weather.fahrenheit) { Text("Celsius").tag(false); Text("Fahrenheit").tag(true) }.labelsHidden().fixedSize() }.frame(height: 46)
                line
                toggle("Weather on the home page", nil, style(\.homeWeather))
                line
                toggle("Weather in the closed notch", "Only when nothing else goes on", style(\.closedWeather))
            }
        }
    }
    private func setTown() { weather.choose(town, then: told) }
    private func told(_ wrong: String?) { if let wrong { s.say(wrong, true) } else { town = ""; s.say("Weather for \(weather.spot?.name ?? "")", false) } }

    @ViewBuilder private var faceUnlock: some View {
        head(missing == nil ? "Face unlock is on" : face ? "Almost there" : "Face unlock is off",
             missing == nil ? visitors == 0 ? "Just look at the camera when your Mac is locked." : visitors == 1 ? "Someone else tried to get in." : "Someone else tried to get in \(visitors) times." : face ? missing! + "." : "The notch works without it.")
        Group {
            if face, missing != nil { Button("Finish the setup") { s.next() }.buttonStyle(Big()) }
            else if face { Button("Lock now and try it") { Unlocker.lockNow() }.buttonStyle(Big()) }
        }.padding(.top, 20).arrives(1)

        group {
            toggle("Unlock with my face", nil, $face) { Prefs.face = $0; s.paint(); if $0 { s.scene.jump() }; s.changed() }
            line
            toggle("Stricter photo check", "Harder to fool with a picture, but slower in poor light", $careful) { Prefs.careful = $0 }
        }
        if !s.faces.isEmpty || face {
            group {
                ForEach(s.faces) { f in FaceRow(s: s, f: f); line }
                if s.faces.count < 5 { row("Add a face", "plus") { s.addFace() }; line }
                if !s.faces.isEmpty { row("Try it here", "chevron.right") { s.test(home: true) }; line }
                row("Change password", "chevron.right") { s.changePassword() }
                line
                row("Who tried to get in", "chevron.right", visitors) { s.go(.visitors) }
            }
        }
    }

    @ViewBuilder private var claude: some View {
        group {
            toggle("Claude Code", agents.claude ? "Switch this off before you ever delete the app" : "See what it's doing. This changes its settings", Binding(get: { agents.claude }, set: { agents.connect($0) })) { _ in }.disabled(agents.busy)
            if agents.claude {
                line
                toggle("Answer its requests here", nil, $answers) { Prefs.claudeAnswers = $0 }
                line
                toggle("Claude's limits", "In its status line and in the notch", Binding(get: { agents.showsLimits }, set: { agents.setLimits($0) })) { _ in }.disabled(agents.busy)
            }
            line
            toggle("Codex", "Only reads the log it keeps on this Mac", Binding(get: { agents.codex }, set: { agents.setCodex($0) })) { _ in }
            line
            toggle("Sound when one is done", nil, $doneSound) { Prefs.doneSound = $0 }
        }
        group {
            HStack {
                VStack(alignment: .leading, spacing: 2) { Text("Ask Claude"); Text("Short questions, with Control Option A").font(.system(size: 11.5)).foregroundStyle(Color.dim) }
                Spacer()
                Picker("", selection: $model) { ForEach(Answers.models.indices, id: \.self) { Text(Answers.models[$0].1).tag($0) } }.labelsHidden().fixedSize().onChange(of: model) { _, n in Prefs.model = n }
            }.frame(height: 54)
            line
            if ask.hasKey {
                HStack { Text("API key"); Spacer(); Text("Saved, encrypted").font(.system(size: 12)).foregroundStyle(Color.dim); small("Remove") { ask.removeKey(); s.say("API key removed", false) } }.frame(height: 46)
            } else {
                HStack(spacing: 8) {
                    SecureField("", text: $key, prompt: Text("Paste your API key").foregroundColor(.white.opacity(0.35))).textFieldStyle(.plain).onSubmit(saveKey)
                    if key.isEmpty { small("Get one") { if let u = URL(string: "https://platform.claude.com/settings/keys") { NSWorkspace.shared.open(u) } } } else { small("Save", saveKey) }
                }.frame(height: 46)
                Text("Questions go to Anthropic and are paid from your API account, apart from a Claude plan.").font(.system(size: 11.5)).foregroundStyle(Color.dim).frame(maxWidth: .infinity, alignment: .leading).fixedSize(horizontal: false, vertical: true).padding(.bottom, 12)
            }
        }
    }
    private func saveKey() {
        let k = key
        if k.isEmpty { return }
        do { try ask.save(k); key = ""; s.say("API key saved", false) } catch { s.say(error.localizedDescription, true) }
    }
    private func row(_ t: String, _ symbol: String, _ count: Int = 0, _ go: @escaping () -> Void) -> some View {
        Button(action: go) { HStack { Text(t); Spacer(); if count > 0 { Text("\(count)").font(.system(size: 11.5, weight: .bold)).foregroundStyle(.black).padding(.horizontal, 7).frame(minWidth: 20).frame(height: 20).background(Capsule().fill(.white)) }; Image(systemName: symbol).font(.system(size: 12, weight: .semibold)).foregroundStyle(Color.dim) }.frame(height: 46).contentShape(Rectangle()) }.buttonStyle(Press())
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

/// White when it's on, like the rest of the app.
struct Switch: ToggleStyle {
    func makeBody(configuration c: Configuration) -> some View {
        Button { withAnimation(.small) { c.isOn.toggle() } } label: {
            Capsule().fill(c.isOn ? Color.white : .white.opacity(0.16)).frame(width: 42, height: 25)
                .overlay(alignment: c.isOn ? .trailing : .leading) { Circle().fill(c.isOn ? .black : Color(white: 0.85)).padding(3) }
        }.buttonStyle(.plain)
    }
}
