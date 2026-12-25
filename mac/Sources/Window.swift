import AVFoundation
import ServiceManagement
import SwiftUI

enum Step: Equatable { case welcome, camera, face, password, typing, done, main, visitors, look, options(Part), tour }

/// What the window shows and does. The views only draw it.
final class Setup: ObservableObject {
    @Published var step: Step
    @Published var picture: CGImage?
    @Published var title = "Look at the camera"
    @Published var hint = ""
    @Published var left = 0.0
    @Published var right = 0.0
    @Published var centre = 0.0
    @Published var turn = 0.0
    @Published var captured = false
    @Published var problem: String?
    @Published var faces = Vault.shared.faces
    @Published var checking = false
    @Published var allowed = Typist.allowed
    @Published var asked = false
    var changed: () -> Void = {}, say: (String, Bool) -> Void = { _, _ in }

    private let camera = Camera()
    private var turnNumber = 0, watch: Timer?, single = false

    init() { step = !Prefs.setUp ? .welcome : Prefs.toured ? .main : .tour }

    func go(_ s: Step) { problem = nil; withAnimation(.open) { step = s == .main && !Prefs.toured ? .tour : s } }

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

    func learn() {
        turnNumber += 1
        let me = turnNumber, e = Enroller()
        (left, right, centre, turn, captured, picture) = (0, 0, 0, 0, false, nil)
        (title, hint) = ("Look at the camera", "")
        camera.start(picture: { [weak self] p in if self?.turnNumber == me { self?.picture = p } },
                     failed: { [weak self] m in if self?.turnNumber == me { self?.problem = m } }) { [weak self] o in
            if e.step == .done { return }
            e.feed(o)
            let (t, h, l, r, c, u, done) = (e.title, e.hint, e.left, e.right, e.centre, e.turn, e.result)
            DispatchQueue.main.async {
                guard let self, self.turnNumber == me, !self.captured else { return }
                if self.title != t { withAnimation(.small) { self.title = t } }
                if self.hint != h { withAnimation(.small) { self.hint = h } }
                withAnimation(.spring(response: 0.35, dampingFraction: 1)) { self.left = l; self.right = r; self.centre = c; self.turn = u }
                if let done { self.keep(done) }
            }
        }
    }

    private func keep(_ t: Templates) {
        withAnimation(.open) { captured = true }
        camera.stop()
        var t = t, list = Vault.shared.faces
        t.name = list.isEmpty ? NSFullUserName().split(separator: " ").first.map(String.init) ?? "Me" : "Face \(list.count + 1)"
        list.append(t)
        do { try Vault.shared.setFaces(list); faces = list } catch { problem = error.localizedDescription; return }
        NSHapticFeedbackManager.defaultPerformer.perform(.levelChange, performanceTime: .now)
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) { self.next() }
    }

    func leaveCamera() { turnNumber += 1; camera.stop(); single = false; go(Prefs.setUp ? .main : .welcome) }
    func closed() { turnNumber += 1; camera.stop(); watch?.invalidate(); watch = nil }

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

    func remove(_ f: Templates) { try? Vault.shared.setFaces(Vault.shared.faces.filter { $0.id != f.id }); faces = Vault.shared.faces; changed(); say("Face removed", false) }
    func rename(_ f: Templates, _ n: String) {
        var l = Vault.shared.faces
        if let i = l.firstIndex(where: { $0.id == f.id }) { l[i].name = n; try? Vault.shared.setFaces(l); faces = l; say("Name saved", false) }
    }
    func deleteAll() {
        if !Edition.face { Vault.shared.deleteAll(); AskState.shared.removeKey(); say("API key deleted", false); objectWillChange.send(); return }
        Vault.shared.deleteAll(); Visitors.shared.deleteAll(); AskState.shared.removeKey(); faces = []; Prefs.setUp = false; Prefs.fails = 0; go(.welcome); changed()
    }
}

// MARK: Pieces

struct Big: ButtonStyle {
    @Environment(\.isEnabled) private var on
    func makeBody(configuration c: Configuration) -> some View {
        c.label.font(.system(size: 15, weight: .semibold)).foregroundStyle(.black).frame(width: 330, height: 48)
            .background(Capsule().fill(LinearGradient(colors: [.white, Color(white: 0.8)], startPoint: .top, endPoint: .bottom)))
            .opacity(on ? 1 : 0.35).scaleEffect(c.isPressed ? 0.97 : 1).animation(.small, value: c.isPressed)
    }
}
struct Quiet: ButtonStyle {
    func makeBody(configuration c: Configuration) -> some View { c.label.font(.system(size: 13, weight: .semibold)).foregroundStyle(.white.opacity(c.isPressed ? 0.35 : 0.6)).padding(8).contentShape(Rectangle()) }
}

/// Black glass with a silver edge, lit from above.
struct Glass: ViewModifier {
    var corner: CGFloat
    func body(content: Content) -> some View {
        content.background {
            RoundedRectangle(cornerRadius: corner, style: .continuous).fill(LinearGradient(colors: [Color(white: 0.17), Color(white: 0.07), .black], startPoint: .top, endPoint: .bottom))
                .overlay(RoundedRectangle(cornerRadius: corner, style: .continuous).strokeBorder(LinearGradient(colors: [.white.opacity(0.55), .white.opacity(0.1)], startPoint: .top, endPoint: .bottom), lineWidth: 1))
        }
    }
}

/// The card at the top of every step: a sleeping or smiling face, your lit portrait, or a tick.
struct Card: View {
    @ObservedObject var s: Setup
    var body: some View {
        let live = s.step == .face, done = live && s.captured || s.step == .done, small = s.step == .main
        let w: CGFloat = done ? 132 : small ? 84 : live ? 236 : 150, h: CGFloat = done ? 132 : small ? 84 : live ? 300 : 186, corner: CGFloat = done ? 66 : small ? 26 : live ? 60 : 44
        let shape = RoundedRectangle(cornerRadius: corner, style: .continuous)
        ZStack {
            if live, !done {
                if let p = s.picture {
                    let side = Image(decorative: p, scale: 1).resizable().aspectRatio(contentMode: .fill).frame(width: w, height: h).saturation(0)
                    side.brightness(-0.12).opacity(0.38)
                    // The light grows from the middle to each side as the head turns.
                    side.contrast(1.08).mask {
                        HStack(spacing: 0) {
                            LinearGradient(stops: Self.light(max(s.left, 0.16 * s.centre)), startPoint: .trailing, endPoint: .leading)
                            LinearGradient(stops: Self.light(max(s.right, 0.16 * s.centre)), startPoint: .leading, endPoint: .trailing)
                        }
                    }
                } else { LivingEyes(open: 0, smile: 0.2, colour: .white.opacity(0.7)).frame(width: 110, height: 110) }
            } else if !done {
                LivingEyes(open: s.step == .password ? 0 : 1, smile: s.problem != nil ? -0.6 : s.step == .password ? 0.3 : 1, colour: .white.opacity(0.92)).frame(width: small ? 62 : 104, height: small ? 62 : 104)
            }
        }
        .frame(width: w, height: h).clipShape(shape).modifier(Glass(corner: corner))
        // It fills from the edge inwards while it folds up, and then gets its tick.
        .overlay { shape.strokeBorder(.white, lineWidth: done ? 68 : 0).opacity(done ? 1 : 0) }
        .overlay { Tick(part: done ? 1 : 0).stroke(.black, style: StrokeStyle(lineWidth: 10, lineCap: .round, lineJoin: .round)).animation(.easeOut(duration: 0.26).delay(done ? 0.3 : 0), value: done).opacity(done ? 1 : 0) }
        // Turning the head fills the ring, down both sides from the top. Nothing else does, so it's never ahead of the person.
        .overlay {
            if live {
                ZStack {
                    Rim(corner: corner + 11).stroke(.white.opacity(0.18), lineWidth: 2)
                    Rim(corner: corner + 11, back: true).stroke(.white.opacity(0.18), lineWidth: 2)
                    Rim(corner: corner + 11, back: true).trim(from: 0, to: s.left).stroke(.white, style: StrokeStyle(lineWidth: 3, lineCap: .round)).opacity(s.left > 0.01 ? 1 : 0)
                    Rim(corner: corner + 11).trim(from: 0, to: s.right).stroke(.white, style: StrokeStyle(lineWidth: 3, lineCap: .round)).opacity(s.right > 0.01 ? 1 : 0)
                }
                .padding(done ? 0 : -11).opacity(done ? 0 : 1)
            }
        }
        .rotation3DEffect(.degrees(live ? s.turn * -13 : 0), axis: (0, 1, 0), perspective: 0.5)
        .shadow(color: .white.opacity(done ? 0.35 : 0.08), radius: done ? 34 : 50)
        .animation(.open, value: done).animation(.open, value: s.step)
    }
    private static func light(_ v: Double) -> [Gradient.Stop] {
        let a = max(0.001, min(1, v * 1.15))
        return [.init(color: .white, location: 0), .init(color: .white, location: max(0, a - 0.18)), .init(color: v >= 1 ? .white : .clear, location: a), .init(color: v >= 1 ? .white : .clear, location: 1)]
    }
}

/// Half the way round a rounded card, from the top in the middle to the bottom in the middle, clockwise or back.
struct Rim: Shape {
    var corner: CGFloat, back = false
    var animatableData: CGFloat { get { corner } set { corner = newValue } }
    func path(in r: CGRect) -> Path {
        let c = min(corner, min(r.width, r.height) / 2), s: CGFloat = back ? -1 : 1, edge = r.midX + s * r.width / 2
        var p = Path()
        p.move(to: CGPoint(x: r.midX, y: r.minY))
        p.addArc(tangent1End: CGPoint(x: edge, y: r.minY), tangent2End: CGPoint(x: edge, y: r.midY), radius: c)
        p.addArc(tangent1End: CGPoint(x: edge, y: r.maxY), tangent2End: CGPoint(x: r.midX, y: r.maxY), radius: c)
        p.addLine(to: CGPoint(x: r.midX, y: r.maxY))
        return p
    }
}

struct MainWindow: View {
    @ObservedObject var s: Setup
    @State private var password = ""
    @FocusState private var typing: Bool

    var body: some View {
        ZStack {
            LinearGradient(colors: [Color(white: 0.09), .black], startPoint: .top, endPoint: .bottom)
            RadialGradient(colors: [.white.opacity(0.07), .clear], center: UnitPoint(x: 0.5, y: 0.25), startRadius: 0, endRadius: 300)
            if s.step == .main { MainPage(s: s).transition(.opacity) } else if s.step == .visitors { VisitorsPage(s: s).transition(.opacity) } else if s.step == .look { LookPage(s: s).transition(.opacity) } else if case .options(let p) = s.step { OptionsPage(s: s, part: p).transition(.opacity) } else if s.step == .tour { Tour(s: s).transition(.opacity) } else { steps.transition(.opacity) }
        }
        .frame(width: 460, height: 680).foregroundStyle(.white).environment(\.colorScheme, .dark).ignoresSafeArea()
    }

    private func words(_ t: String, _ d: String) -> some View {
        VStack(spacing: 9) {
            Text(t).font(.system(size: 26, weight: .semibold)).tracking(-0.4)
            Text(d).font(.system(size: 14.5)).foregroundStyle(Color.dim).multilineTextAlignment(.center).lineSpacing(2.5).frame(width: 360).fixedSize(horizontal: false, vertical: true)
        }.id(t).transition(.opacity)
    }

    private var steps: some View {
        VStack(spacing: 0) {
            Spacer(minLength: 0)
            Card(s: s).frame(height: 310)
            Spacer().frame(height: 26)
            switch s.step {
            case .welcome where !Edition.face: words("Meet your notch", "Music, controls, copies, files and a timer, at the top of your screen. Point at the notch to open it.")
            case .welcome: words("Unlock with a glance", "Your camera learns your face in a few seconds. It's kept as numbers on this Mac and never leaves it.")
            case .camera: words("Let it see you", "macOS asks once whether FaceNotch may use the camera.")
            case .face: words(s.title, s.hint.isEmpty ? " " : s.hint)
            case .password: words("Your password, just once", "FaceNotch types it at the lock screen for you. It's stored encrypted with a key that only this Mac has.")
            case .typing: words("Let it unlock your Mac", s.asked ? permissionHelp : "To type your password at the lock screen, macOS has to allow FaceNotch to control this Mac. It uses this only for the lock screen.")
            case .done: words("You're all set", "Lock your Mac and look at the camera. A good photo or a video of you could still fool it, so think of it as a convenience.")
            case .main, .visitors, .look, .options, .tour: EmptyView()
            }
            if let p = s.problem { Text(p).font(.system(size: 13, weight: .medium)).foregroundStyle(Color(red: 1, green: 0.42, blue: 0.38)).multilineTextAlignment(.center).frame(width: 340).padding(.top, 12) }
            Spacer(minLength: 0)
            buttons.frame(height: 150, alignment: .bottom)
        }.padding(.bottom, 26).padding(.top, 34)
    }

    private var permissionHelp: String {
        Typist.newPage
            ? "Open System & App Protection Override and click +. Choose FaceNotch, then Override System Protections, not Choose Apps. Click OK on each item, then Allow."
            : "Switch on FaceNotch in the list. If it isn't there, click + and choose it in Applications."
    }

    @ViewBuilder private var buttons: some View {
        VStack(spacing: 6) {
            switch s.step {
            case .welcome where !Edition.face:
                Button("Start") { Prefs.finish(); s.go(.main); s.changed() }.buttonStyle(Big()).keyboardShortcut(.defaultAction)
            case .welcome:
                Button("Set up my face") { s.next() }.buttonStyle(Big()).keyboardShortcut(.defaultAction)
                Button("Only use the notch") { Prefs.finish(); Prefs.face = false; s.go(.main); s.changed() }.buttonStyle(Quiet())
            case .camera: Button("Continue") { s.askCamera() }.buttonStyle(Big()).keyboardShortcut(.defaultAction)
            case .face: if !s.captured { Button("Cancel") { s.leaveCamera() }.buttonStyle(Quiet()) }
            case .password:
                SecureField("", text: $password, prompt: Text("Mac password").foregroundColor(.white.opacity(0.35))).textFieldStyle(.plain).font(.system(size: 15)).padding(.horizontal, 20)
                    .frame(width: 330, height: 48).modifier(Glass(corner: 24)).focused($typing).onAppear { typing = true }.onSubmit(send)
                Button(s.checking ? "Checking" : "Continue", action: send).buttonStyle(Big()).disabled(password.isEmpty || s.checking).padding(.top, 6)
                Button(Prefs.setUp ? "Cancel" : "Not now") { password = ""; s.leaveCamera() }.buttonStyle(Quiet())
            case .typing:
                Button(s.asked ? "Open the settings again" : "Open the settings") { s.askTyping() }.buttonStyle(Big())
                if s.asked { Button("I've allowed it, start again") { App.restart() }.buttonStyle(Quiet()) }
                Button("Later") { Prefs.finish(); s.go(.main); s.changed() }.buttonStyle(Quiet())
            case .done:
                Button("Lock now and try it") { s.go(.main); Unlocker.lockNow() }.buttonStyle(Big()).keyboardShortcut(.defaultAction)
                Button("Done") { s.go(.main) }.buttonStyle(Quiet())
            case .main, .visitors, .look, .options, .tour: EmptyView()
            }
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

    private var missing: String? { _ = s.allowed; return face ? Unlocker.missing : "Switched off" }

    var body: some View {
        ScrollView {
            VStack(spacing: 0) {
                Card(s: s).padding(.top, 44)
                if Edition.face { faceUnlock } else {
                    Text("FaceNotch").font(.system(size: 24, weight: .semibold)).tracking(-0.4).padding(.top, 14)
                    Text("Point at the notch to open it.").font(.system(size: 13.5)).foregroundStyle(Color.dim).padding(.top, 4)
                }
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
                HStack(spacing: 14) {
                    Button(copied ? "Copied" : "Copy log") { let b = NSPasteboard.general; b.clearContents(); b.setString(Log.text, forType: .string); copied = true }.buttonStyle(Quiet())
                    Button("Credits") { if let u = Bundle.main.url(forResource: "Credits", withExtension: "txt") { NSWorkspace.shared.open(u) } }.buttonStyle(Quiet())
                    if Edition.face || AskState.kept { Button(Edition.face ? "Delete my data" : "Delete my API key") { sure = true }.buttonStyle(Quiet()) }
                    Button("Quit") { NSApp.terminate(nil) }.buttonStyle(Quiet())
                }.padding(.vertical, 14)
            }.frame(maxWidth: .infinity)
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
        Text(missing == nil ? "Face unlock is on" : face ? "Almost there" : "Face unlock is off").font(.system(size: 24, weight: .semibold)).tracking(-0.4).padding(.top, 14)
        Text(missing == nil ? visitors == 0 ? "Just look at the camera when your Mac is locked." : visitors == 1 ? "Someone else tried to get in." : "Someone else tried to get in \(visitors) times." : face ? missing! : "The notch works without it.").font(.system(size: 13.5)).foregroundStyle(Color.dim).padding(.top, 4)
        Group {
            if face, missing != nil { Button("Finish the setup") { s.next() }.buttonStyle(Big()) }
            else if face { Button("Lock now and try it") { Unlocker.lockNow() }.buttonStyle(Big()) }
        }.padding(.top, 18)

        group {
            toggle("Unlock with my face", nil, $face) { Prefs.face = $0; s.changed() }
            line
            toggle("Stricter photo check", "Harder to fool with a picture, but slower in poor light", $careful) { Prefs.careful = $0 }
        }
        if !s.faces.isEmpty || face {
            group {
                ForEach(s.faces) { f in FaceRow(s: s, f: f); line }
                if s.faces.count < 5 { row("Add a face", "plus") { s.addFace() }; line }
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
