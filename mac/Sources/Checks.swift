import CryptoKit
import AVFoundation
import AppKit
import CoreAudio
import SwiftUI

/// Run by the build, with --test and a folder that holds what the models should answer.
enum SelfTest {
    private static var bad = 0
    private static func check(_ ok: Bool, _ what: String) { print(ok ? "ok    " : "FAILED", what); if !ok { bad += 1 } }
    private static func floats(_ u: URL) -> [Float] { (try? Data(contentsOf: u)).map { d in d.withUnsafeBytes { Array($0.bindMemory(to: Float.self)) } } ?? [] }

    static func run() -> Int32 {
        setvbuf(stdout, nil, _IOLBF, 0)
        let a = CommandLine.arguments, folder = URL(fileURLWithPath: a[a.firstIndex(of: "--test")! + 1])
        Alive.flat = true
        if a.contains("--lock") { return lock() }
        if a.contains("--tools") { return tools() }
        if a.contains("--plant") { return plant() }
        if a.contains("--update") { return update(URL(fileURLWithPath: a.last!)) }
        if a.contains("--left") { return left() }
        if a.contains("--cutouts") { cutouts(); return bad == 0 ? 0 : 1 }
        if Edition.face {
            do { try faces(folder) } catch { check(false, "faces: \(error)") }
            scanning(); enrolling()
        }
        do { try leaving() } catch { check(false, "leaving: \(error)") }
        do { try vault() } catch { check(false, "vault: \(error)") }
        do { try visitors() } catch { check(false, "visitors: \(error)") }
        looksKept(); if Edition.notch { do { try desktop() } catch { check(false, "desktop: \(error)") } }
        volume(); volumeKeys(); reading(); gliding(); weather(); daily(); looks(); cutouts(); health(); releases(); if Edition.notch { DiscordChecks.run(check); SettingsChecks.run(check); WidgetChecks.run(check); MovingChecks.run(check); DockChecks.run(check); ListsChecks.run(check); MotionChecks.run(check); AheadChecks.run(check); MailChecks.run(check) }
        PermitsChecks.run(check)
        SpokenChecks.run(check)
        do { try agents() } catch { check(false, "agents: \(error)") }
        check((Bundle.main.url(forResource: "mediaremote-adapter", withExtension: "pl") != nil) == Edition.notch, "music helper is there if there's a notch")
        let t = Music.track(from: ["title": "A", "artist": "B", "playing": true, "duration": 200.0, "elapsedTime": 10.0, "timestamp": "2026-12-24T04:00:00Z", "bundleIdentifier": "x"])
        check(t?.position(ISO8601DateFormatter().date(from: "2026-12-24T04:00:30Z")!) == 40, "position in a song")
        check(Countdown.text(61.2) == "1:02" && Countdown.text(3600) == "1:00:00", "timer text")
        check(Vault.isRight("surely not the password") == false, "macOS turns down a wrong password")
        print(bad == 0 ? "All good" : "\(bad) failed")
        return bad == 0 ? 0 : 1
    }

    /// What the page at GitHub says, with Windows and Mac next to each other.
    private static func releases() {
        func one(_ tag: String, _ files: [String], _ more: String = "\"draft\":false,\"prerelease\":false", from: String = Release.page + "/download/x/") -> String {
            let all = files.map { "{\"name\":\"\($0)\",\"size\":5,\"digest\":\"sha256:AB\",\"browser_download_url\":\"\(from)\($0)\"}" }.joined(separator: ",")
            return "{\"tag_name\":\"\(tag)\",\(more),\"body\":\"Hello\\n- **One**\\n- Two\\n* Three\\n- Four\",\"assets\":[\(all)]}"
        }
        func find(_ all: [String], _ file: String = "FaceNotch-Mac.dmg", _ now: String = "1.3") -> Release? { Release.newest(Data("[\(all.joined(separator: ","))]".utf8), file: file, than: now) }
        let both = ["FaceNotch-Mac.dmg", "FaceNotch-Mac-NoAI.dmg"], r = find([one("v2.0.0", ["FaceNotchSetup.exe"]), one("mac-v1.9", both), one("mac-v1.10", both), one("mac-v1.2", both)])
        check(r?.version == "1.10" && r?.notes == ["One", "Two", "Three"] && r?.sum == "AB" && r?.file.lastPathComponent == "FaceNotch-Mac.dmg", "finds the newest version for the Mac, 1.10 after 1.9")
        check(find([one("mac-v1.4", both)], "FaceNotch-Mac-NoAI.dmg")?.file.lastPathComponent == "FaceNotch-Mac-NoAI.dmg" && find([one("mac-v1.4", both)], "FaceNotch-Mac-NotchOnly.dmg") == nil, "every edition only takes its own file")
        check(find([one("mac-v1.3", both), one("mac-v1.2.1", both)]) == nil && find([one("mac-v1.3.1", both)])?.version == "1.3.1", "nothing older or the same")
        check(find([one("mac-v2", both, "\"draft\":true,\"prerelease\":false"), one("mac-v3", both, "\"draft\":false,\"prerelease\":true"), one("mac-v4", both, from: "https://example.com/")]) == nil, "no drafts, no tries, no files from elsewhere")
        check(Release.newest(Data("no".utf8), file: "x", than: "1") == nil, "nonsense is no update")
        check(Bundle.main.infoDictionary?["FaceNotchEdition"] as? String == Updates.edition, "the app knows its edition: \(Updates.edition)")
        check(Updates.ours(Bundle.main.bundleURL), "this copy is signed by us")
    }

    /// Takes the version in a disk image, in place of the copy that runs this.
    private static func update(_ image: URL) -> Int32 {
        do { try Updates.install(image, over: Bundle.main.bundleURL, newerThan: Updates.mine); print("took it"); return 0 } catch { print("left it: \(error)"); return 3 }
    }

    private static func faces(_ folder: URL) throws {
        let e = try FaceEngine.bundled()
        e.warmUp()
        struct Want: Decodable { var box: [Double]; var points: [[Double]]; var embed: [Float]; var live: Double }
        for name in ["photo", "photo2", "dim"] {
            let want = try JSONDecoder().decode(Want.self, from: Data(contentsOf: folder.appendingPathComponent(name + ".json")))
            let image = NSImage(contentsOf: folder.appendingPathComponent(name + ".png"))!.cgImage(forProposedRect: nil, context: nil, hints: nil)!
            let f = Frame(image)!
            guard let face = try e.detect(f).first else { check(false, "\(name): no face"); continue }
            let off = zip(face.points, want.points).map { hypot($0.x - $1[0], $0.y - $1[1]) }.max()! / face.box.width
            check(off < 0.03, String(format: "%@: points within %.1f%% of the Windows app", name, off * 100))
            let v = try e.embed(f, face), same = Templates.dot(v, want.embed), live = try e.live(f, face)
            check(same > 0.99, String(format: "%@: same numbers for the face, %.4f", name, same))
            check(abs(live - want.live) < 1.5, String(format: "%@: photo check %.2f, Windows %.2f", name, live, want.live))
        }
        let image = NSImage(contentsOf: folder.appendingPathComponent("photo.png"))!.cgImage(forProposedRect: nil, context: nil, hints: nil)!
        let f = Frame(image)!, start = Date()
        for _ in 0..<10 { let o = Camera.see(e, f, 0); _ = o.embed(); _ = o.live() }
        print(String(format: "       one look takes %.0f ms", Date().timeIntervalSince(start) * 100))
    }

    private static func face(_ yaw: Double, x: Double = 100) -> Face {
        Face(box: CGRect(x: x, y: 100, width: 100, height: 120), points: [CGPoint(x: x + 30, y: 140), CGPoint(x: x + 70, y: 140), CGPoint(x: x + 50 + 40 * yaw, y: 165), CGPoint(x: x + 35, y: 190), CGPoint(x: x + 65, y: 190)], score: 1)
    }
    private static func unit(_ i: Int) -> [Float] { (0..<128).map { $0 == i ? 1 : 0 } }
    private static func see(_ t: Double, _ f: Face?, _ v: [Float], live: Double = 7, close: Bool = false) -> Observation { Observation(time: t, face: f, embed: { v }, live: { live }, close: close) }

    private static func scanning() {
        var me = Templates(); me.front = [unit(0), unit(0), unit(0)]
        func scan(_ who: Int, live: Double, for s: Double = 16, careful: Bool = false) -> (Scanner, Double) {
            let x = Scanner(faces: [me], start: 0, careful: careful); var t = 0.0
            while t < s, x.state == .running { x.feed(see(t, face(0), unit(who), live: live)); t += 1 / 30 }
            return (x, t)
        }
        let quick = scan(0, live: 7)
        check(quick.0.state == .passed && quick.1 < 0.2, String(format: "lets me in after %.2f s", quick.1))
        check(scan(1, live: 7).0.stranger, "turns a stranger down")
        let caught = Scanner(faces: [me], start: 0, careful: false); var at = 0.0
        for i in 0..<14 { caught.feed(see(at, face(0), unit(0), live: i < 3 ? -6 : 4)); at += 1 / 30 }
        check(caught.state == .running, "a picture that gave itself away isn't believed right after")
        while at < 4, caught.state == .running { caught.feed(see(at, face(0), unit(0), live: 7)); at += 1 / 30 }
        check(caught.state == .passed, "a face that stays real is")
        func noisy(_ i: Int) -> [Float] { (0..<128).map { $0 == 0 ? 0.45 : $0 == 1 + i ? 0.893 : 0 } }
        let dim = Scanner(faces: [me], start: 0, careful: false)
        for i in 0..<12 { dim.feed(see(Double(i) / 30, face(0), noisy(i))) }
        check(dim.state == .passed, "several poor pictures together are enough")
        check(scan(0, live: -4).0.doubt, "turns a picture down")
        check(scan(0, live: 3.5, for: 0.5).0.state == .passed && scan(0, live: 3.5, for: 0.5, careful: true).0.state != .passed, "the stricter check is stricter")
        let near = Scanner(faces: [me], start: 0, careful: false); at = 0
        while at < 2 { near.feed(see(at, face(0), unit(0), close: true)); at += 1 / 30 }
        check(near.state == .running && near.tooNear, "a face held too close doesn't count")
        for _ in 0..<2 { near.feed(see(at, face(0), unit(0))); at += 1 / 30 }
        check(near.state == .running, "and has to be clear for as long as any other")
        near.feed(see(at, face(0), unit(0))); check(near.state == .passed, "then it opens")
        let only = Scanner(faces: [me], start: 0, careful: false); at = 0
        while at < 16, only.state == .running { only.feed(see(at, face(0), unit(0), close: true)); at += 1 / 30 }
        check(only.state == .noFace && !only.doubt, "only too close isn't a failed try")
        let x = Scanner(faces: [me], start: 0, careful: false)
        x.feed(see(0, face(0), unit(0))); x.feed(see(0.03, face(0), unit(0))); x.feed(see(0.06, face(0, x: 400), unit(0)))
        check(x.state == .running, "starts over when another face jumps in")
    }

    private static func enrolling() {
        let e = Enroller(); var t = 0.0
        while t < 20, e.step != .done {
            let yaw = t < 1.5 ? 0.02 : t < 3 ? min(0.3, (t - 1.5) * 0.4) : max(-0.3, 0.3 - (t - 3) * 0.4)
            e.feed(see(t, face(yaw), unit(0))); t += 1 / 30
        }
        check(e.step == .done && e.left == 1 && e.right == 1, String(format: "learns a face in %.1f s", t))
        let o = Enroller(); t = 0
        while t < 1.5 { o.feed(see(t, face(0), unit(1))); t += 1 / 30 }
        let began = o.step == .turn; while t < 3 { o.feed(see(t, face(0), unit(0))); t += 1 / 30 }
        check(began && o.left == 0 && o.step != .done, "starts over when it began with someone else")
    }

    private static func vault() throws {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let name = "FaceNotch test \(UUID().uuidString)", v = Vault(service: name, folder: folder)
        v.load()
        check(!v.hasPassword, "starts without a password")
        try v.setPassword("pässword 🙂")
        var f = Templates(); f.name = "Me"; f.front = [unit(3)]
        try v.setFaces([f])
        let again = Vault(service: name, folder: folder)
        again.load()
        check(try again.withPassword { String(data: $0, encoding: .utf8) } == "pässword 🙂", "password comes back after a restart")
        check(again.faces.first?.front == [unit(3)], "faces come back after a restart")
        let raw = try Data(contentsOf: folder.appendingPathComponent("faces.dat"))
        check(raw.range(of: Data("front".utf8)) == nil, "faces are encrypted on the disk")
        again.deleteAll()
        let gone = Vault(service: name, folder: folder); gone.load()
        check(!gone.hasPassword && gone.faces.isEmpty, "everything can be deleted")
    }

    /// From an edition with face unlock to the one without.
    private static func leaving() throws {
        let files = FileManager.default
        let folder = files.temporaryDirectory.appendingPathComponent(UUID().uuidString), key = folder.appendingPathComponent("claude-key.dat"), name = "FaceNotch test \(UUID().uuidString)"
        let v = Vault(service: name, folder: folder), mine = Vault(service: name + " 2", folder: folder.appendingPathComponent("notch")), list = Visitors(folder: folder.appendingPathComponent("visitors"), vault: v)
        try v.setPassword("secret"); var f = Templates(); f.front = [unit(3)]; try v.setFaces([f]); list.save(Data("someone".utf8)); try v.seal(Data("api".utf8))!.write(to: key)
        check(Leftovers.remove(service: name, folder: folder, own: mine), "notices what face unlock kept")
        let then = Vault(service: name, folder: folder); then.load()
        check(!then.hasPassword && then.faces.isEmpty && list.all.isEmpty && then.trouble == nil && !files.fileExists(atPath: key.path), "and leaves nothing of it")
        try mine.setFaces([]); try mine.seal(Data("api".utf8))!.write(to: key)
        check(!Leftovers.remove(service: name, folder: folder, own: mine) && files.fileExists(atPath: key.path), "its own API key stays"); mine.deleteAll()
        check(!Prefs.startsWithAI(nil, connected: false, away: false) && Prefs.startsWithAI(nil, connected: true, away: false) && !Prefs.startsWithAI(nil, connected: true, away: true) && !Prefs.startsWithAI(false, connected: false, away: false) && Prefs.startsWithAI(true, connected: false, away: false), "AI is off until someone uses it")
        if !Edition.face {
            check(!Camera.allowed && Bundle.main.url(forResource: "Models", withExtension: nil) == nil, "has nothing to know a face with")
            check(Typist.type(Data("x".utf8)) == .notAllowed, "can't type a password")
            let s = NotchState()
            guard Edition.chooses else { Prefs.ai = true; check(!s.tabs.contains(.claude) && !Part.shown.contains(.ai), "nothing of Claude, whatever another edition had on"); Prefs.ai = false; return }
            Prefs.ai = false; check(!s.tabs.contains(.claude), "no Claude without the switch")
            Prefs.ai = true; check(s.tabs.contains(.claude), "and Claude with it"); Prefs.ai = false
        }
    }

    /// Only for the build machine: puts a password, a face, a stranger and an API key where the app keeps them.
    private static func plant() -> Int32 {
        do {
            let v = Vault.shared; try v.setPassword("planted"); var f = Templates(); f.front = [unit(3)]; try v.setFaces([f])
            Visitors.shared.save(Data("someone".utf8)); try AskState.shared.save("sk-ant-planted-key-for-a-test")
        } catch { check(false, "plant: \(error)") }
        Vault.shared.load { check(false, "asks for its own"); return false }
        check(Vault.shared.hasPassword && !Vault.shared.faces.isEmpty, "finds its own password and face without a question")
        return bad == 0 ? 0 : 1
    }
    /// Another edition finds it, and notices that macOS would ask, without a window that nobody can answer here.
    private static func left() -> Int32 {
        var asks = false
        // Leaves before anything is started over.
        Vault.shared.load { asks = true; check(asks, "knows that macOS would ask first"); exit(0) }
        check(asks, "knows that macOS would ask first")
        return 1
    }

    private static func visitors() throws {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        let v = Vault(service: "FaceNotch test \(UUID().uuidString)", folder: folder), list = Visitors(folder: folder.appendingPathComponent("visitors"), vault: v)
        defer { v.deleteAll() }
        list.save(Data("nobody".utf8))
        check(list.all.isEmpty, "keeps no picture before there is a key")
        try v.setFaces([])
        let now = Date(), jpg = Data("a picture of someone".utf8)
        list.save(jpg, at: now)
        check(list.all.count == 1 && list.picture(list.all[0]) == jpg, "a stranger's picture comes back")
        let file = folder.appendingPathComponent("visitors/\(list.all[0].id).dat")
        check(try Data(contentsOf: file).range(of: Data("someone".utf8)) == nil, "and is encrypted on the disk")
        for i in 1...30 { list.save(jpg, at: now.addingTimeInterval(Double(-i * 60))) }
        check(list.all.count == Visitors.most && abs(list.all[0].when.timeIntervalSince(now)) < 0.01, "only the newest \(Visitors.most) stay")
        list.tidy(now.addingTimeInterval(31 * 86_400))
        check(list.all.isEmpty, "all are gone after 30 days")
    }

    /// The look of older versions is kept, and the chosen profile's when there were profiles.
    private static func looksKept() {
        let name = "face-unlock-test", d = UserDefaults(suiteName: name)!
        d.removePersistentDomain(forName: name); d.set(1, forKey: "closed")
        check(Modes(d).style.closed == 1, "keeps the look from version 1.0")
        d.removePersistentDomain(forName: name)
        d.set(Data(#"{"list":[{"style":{"closed":0},"apps":[]},{"style":{"closed":2,"breaks":true},"apps":[]}],"chosen":1}"#.utf8), forKey: "profiles")
        let m = Modes(d); check(m.style.closed == 2, "keeps the look of the chosen profile"); m.style.closed = 1
        check(Modes(d).style.closed == 1, "and what's changed later")
        d.removePersistentDomain(forName: name)
    }

    /// The clock on the desktop, the pictures, the tray and the way to the phone.
    private static func desktop() throws {
        func wait(_ s: Double) { RunLoop.main.run(until: Date().addingTimeInterval(s)) }
        check(Strokes.all.count == 26 && Strokes.wide("WEDNESDAY") != nil && Strokes.wide("DÍA") == nil, "all our letters are there")
        check(Scenery.sections.count == 7 && Scenery.sections.allSatisfy { Scenery.of($0).count == ($0 == "Anime" ? 18 : $0 == "Animated" ? 7 : $0 == "Gaming" ? 5 : 9) } && Set(Scenery.all.map(\.id)).count == 66 && Scenery.all.allSatisfy { $0.small() != nil && ($0.video != nil || $0.web != nil) && $0.sha256.count == 64 }, "a small one of all our wallpapers is there")
        check(Scenery.videoSections == ["Animated", "Gaming"] && Scenery.videoSections.flatMap(Scenery.of).allSatisfy { $0.loop != nil && $0.video?.sha256.count == 64 && $0.videoWeb != nil && $0.web != nil }, "each video has its small loop, and a place to come from")
        check(Scenery.all.first?.right(Data("no".utf8)) == false, "takes no other file for a wallpaper")
        let d = try JSONDecoder().decode(Desk.self, from: Data(#"{"on":true,"kind":2}"#.utf8))
        check(d.on && d.kind == 2 && d.size == 100 && d.screen == 0, "an older clock opens, and stays on every screen")
        func shown(_ s: Int, _ n: Int) -> [Int] { var d = Desk(); d.screen = s; return Array(d.shown(n)) }
        check(shown(0, 3) == [0, 1, 2] && shown(1, 2) == [0] && shown(2, 2) == [1] && shown(3, 3) == [2], "the clock is on the screens that were chosen")
        check(shown(2, 1) == [0] && shown(3, 2) == [0] && shown(0, 0) == [] && shown(2, 0) == [], "and on the main one while the other is gone")
        check(Desk.places(2) == ["Main", "Second", "All"] && Desk.places(4) == ["Main", "2", "3", "4", "All"], "every screen has a button")
        let f = CGRect(x: -100, y: 0, width: 1000, height: 600), p = DeskPanel.place(CGSize(width: 400, height: 200), f, x: 0.2, y: 0.2)
        check(f.contains(p) && p.minX == -100 && p.maxY == 580, "the clock never leaves its screen")
        if let m = NSScreen.main {
            let w = DeskPanel(m, DeskKeeper.shared), was = w.frame.size
            w.orderFrontRegardless(); w.fit(); wait(0.3)
            check(was.width > 300 && was.height > 100 && w.frame.size == was && m.frame.contains(w.frame), "the clock's window is as large as the clock: \(Int(was.width)) by \(Int(was.height))"); w.orderOut(nil)
        }
        let s = NotchState(); s.page = .shelf; s.page = .home; s.page = .tray
        check(s.page == .shelf, "the tray opens its last part")
        let h = "192.168.1.5:5000", k = "abc"
        func ask(_ l: String, _ host: String? = nil) -> Sender.Answer { Sender.answer(l + " HTTP/1.1\r\nHost: " + (host ?? h), host: h, secret: k, count: 2) }
        check(ask("GET /abc/") == .page && ask("GET /abc/1") == .file(1), "the phone gets the page and the files")
        check([ask("GET /"), ask("GET /abd/"), ask("GET /abc/2"), ask("GET /abc/../etc"), ask("GET /abc/-1"), ask("POST /abc/"), ask("GET /abc/", "evil.example")].allSatisfy { $0 == .none }, "and nothing else")
        check(Sender.answer("GET // HTTP/1.1\r\nHost: " + h, host: h, secret: "", count: 2) == .none, "without a secret there's nothing")
        check(!Sender.page([URL(fileURLWithPath: "/tmp/<b>x.txt")], secret: k).contains("<b><b>x"), "names can't change the page")
        if Sender.address() != nil {
            let file = FileManager.default.temporaryDirectory.appendingPathComponent("send-test.bin"), data = Data((0..<700_000).map { UInt8(truncatingIfNeeded: $0 &* 31) })
            try data.write(to: file); defer { try? FileManager.default.removeItem(at: file) }
            Sender.shared.start([file]); wait(1)
            var got: Data?
            if let u = Sender.shared.link {
                // Another program asks, like the phone would.
                let to = FileManager.default.temporaryDirectory.appendingPathComponent("send-got.bin"), p = Process()
                p.executableURL = URL(fileURLWithPath: "/usr/bin/curl"); p.arguments = ["-s", "-m", "8", "-o", to.path, u + "0"]
                try p.run(); while p.isRunning { wait(0.05) }
                got = try? Data(contentsOf: to); try? FileManager.default.removeItem(at: to)
            }
            check(got == data, "a file arrives whole"); Sender.shared.stop(); check(!Sender.shared.on && Sender.shared.link == nil, "and it ends")
        }
    }

    private static func agents() throws {
        // What an older version saved still opens.
        let old = #"{"closed":1,"copies":false,"shelf":true,"timer":true,"songPop":false,"powerPop":true}"#, s = try JSONDecoder().decode(Style.self, from: Data(old.utf8))
        check(s.closed == 1 && !s.copies && !s.songPop && s.claude, "a look from version 1.1 opens")
        // Until 3.4 it was off. It comes on once, and whoever switches it off again keeps it that way.
        var kept = try JSONDecoder().decode(Style.self, from: Data(#"{"alerts":false,"onlyHere":false}"#.utf8))
        check(kept.alerts && kept.onlyHere, "notifications come to the notch with 4.0")
        kept.onlyHere = false; kept.alerts = false
        let again = try JSONDecoder().decode(Style.self, from: JSONEncoder().encode(kept))
        check(!again.alerts && !again.onlyHere, "and stay off once they're switched off")
        func block(_ c: NSColor) -> Color { IconTint.strongest(NSImage(size: NSSize(width: 64, height: 64), flipped: false) { r in c.setFill(); r.fill(); return true }) }
        let blue = NSColor(block(NSColor(srgbRed: 0.1, green: 0.2, blue: 0.9, alpha: 1))).usingColorSpace(.sRGB)!
        check(blue.blueComponent > 0.85 && blue.blueComponent > blue.redComponent + 0.2, "finds the color of an icon: \(blue)")
        check(block(.darkGray) == .white, "a grey icon gives white")
        let files = FileManager.default, folder = files.temporaryDirectory.appendingPathComponent(UUID().uuidString), file = folder.appendingPathComponent("settings.json")
        check((try? Claude.connect(true, exe: "/x/FaceNotch", file: file)) == nil, "says so when Claude Code isn't there")
        try files.createDirectory(at: folder, withIntermediateDirectories: true)
        let theirs = """
        {
          "z": 1.50,
          "a": "caf\\u00e9 / 🙂",
          "statusLine": {
            "type": "command",
            "command": "echo mine",
            "padding": 0
          },
          "hooks": {
            "Stop": [
              {
                "hooks": [
                  {
                    "type": "command",
                    "command": "say done"
                  }
                ]
              }
            ]
          },
          "empty": {},
          "list": []
        }

        """
        // The real file is somewhere else, with a link to it.
        let real = folder.appendingPathComponent("mine.json")
        try Data(theirs.utf8).write(to: real); try files.createSymbolicLink(at: file, withDestinationURL: real)
        try files.setAttributes([.posixPermissions: 0o600], ofItemAtPath: real.path)
        for _ in 0..<2 { try Claude.connect(true, exe: "/x/FaceNotch", file: file); try Claude.statusLine(true, exe: "/x/FaceNotch", file: file) }
        let on = try JSONSerialization.jsonObject(with: Data(contentsOf: file)) as? [String: Any], hooks = on?["hooks"] as? [String: Any], line = on?["statusLine"] as? [String: Any]
        let ask = ((hooks?["PermissionRequest"] as? [[String: Any]])?.first?["hooks"] as? [[String: Any]])?.first
        check(hooks?.count == 8 && (hooks?["Stop"] as? [Any])?.count == 2 && (hooks?["PreToolUse"] as? [Any])?.count == 1, "connects once, next to other hooks")
        check(ask?["command"] as? String == "/x/FaceNotch" && ask?["args"] as? [String] == ["--claude"] && ask?["timeout"] as? Int == 75 && ask?["async"] == nil, "a request may wait")
        check(line?["command"] as? String == "'/x/FaceNotch' --claude-status" && line?["padding"] as? Int == 0, "is in the status line")
        try Claude.statusLine(false, file: file); try Claude.connect(false, file: file)
        check(try String(contentsOf: real, encoding: .utf8) == theirs, "disconnecting leaves the settings exactly as they were")
        let rights = try files.attributesOfItem(atPath: real.path)[.posixPermissions] as? Int
        check((try? files.destinationOfSymbolicLink(atPath: file.path)) != nil && rights == 0o600, "links and rights stay")
        try Data("{ broken".utf8).write(to: real)
        check((try? Claude.connect(true, file: file)) == nil && (try? String(contentsOf: real, encoding: .utf8)) == "{ broken", "leaves settings alone that it can't read")
        check(Claude.newEnough("2.1.78 (Claude Code)") && !Claude.newEnough("2.1.9 (Claude Code)") && Claude.newEnough("?"), "knows versions apart")

        // The whole way: Claude Code starts the app, which asks the notch.
        let path = "/tmp/fu-\(getpid()).sock", l = ClaudeListener(); var heard: [AgentEvent] = [], reply = "allow", overs = 0
        func wait(_ s: Double, until ok: () -> Bool = { false }) { let end = Date().addingTimeInterval(s); while Date() < end, !ok() { RunLoop.main.run(until: Date().addingTimeInterval(0.02)) } }
        l.heard = { heard.append($0) }; l.ask = { _, w in if !reply.isEmpty { w.end(reply) } }; l.over = { _ in overs += 1 }
        check(l.start(path), "listens")
        func run(_ flag: String, _ input: String) -> (Process, Pipe) {
            let p = Process(), i = Pipe(), o = Pipe()
            p.executableURL = Bundle.main.executableURL; p.arguments = [flag]
            p.environment = ["FACE_UNLOCK_SOCKET": path, "HOME": NSHomeDirectory(), "CLAUDE_CONFIG_DIR": folder.path]
            p.standardInput = i; p.standardOutput = o
            try? p.run(); i.fileHandleForWriting.write(Data(input.utf8)); try? i.fileHandleForWriting.close()
            return (p, o)
        }
        func all(_ r: (Process, Pipe)) -> String { wait(10) { !r.0.isRunning }; return String(decoding: r.1.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self) }
        let request = #"{"hook_event_name":"PermissionRequest","session_id":"s","cwd":"/Users/me/shop","tool_name":"Bash","tool_input":{"command":"npm test","description":"d"}}"#
        let start = Date(), yes = all(run("--claude", request))
        check(yes == Claude.decision("allow") && heard.last?.detail == "npm test" && heard.last?.project == "shop", String(format: "a request is allowed, in %.2f s", Date().timeIntervalSince(start)))
        reply = "deny"; check(all(run("--claude", request)).contains(#""behavior":"deny""#), "or denied")
        reply = ""; let left = run("--claude", request), n = overs; wait(1.5) { heard.count == 3 }; left.0.terminate(); wait(3) { overs > n }
        check(overs == n + 1, "a request goes away when it was answered elsewhere")
        check(all(run("--claude", #"{"hook_event_name":"Stop","session_id":"s","cwd":"/a/b","last_assistant_message":"All done here"}"#)).isEmpty, "other events say nothing"); wait(2) { heard.count == 4 }
        check(heard.last?.event == "Stop" && heard.last?.detail == "All done here", "and are heard")
        let used = #"{"rate_limits":{"five_hour":{"used_percentage":23.5,"resets_at":1893456000},"seven_day":{"used_percentage":41.2,"resets_at":1893800000}}}"#
        check(all(run("--claude-status", used)) == "5 h 24%  week 41%", "limits in the status line"); wait(2) { heard.count == 5 }
        check(heard.last?.limits?.week == 41.2 && heard.last?.limits?.hoursReset == Date(timeIntervalSince1970: 1_893_456_000), "and in the notch")
        try Data(#"{"type":"command","command":"cat >/dev/null; echo mine"}"#.utf8).write(to: folder.appendingPathComponent("statusline.before-notch.json"))
        check(all(run("--claude-status", used)) == "mine\n", "someone's own status line stays")
        l.stop(); wait(0.2)
        check(all(run("--claude", request)).isEmpty, "without the notch, Claude Code carries on by itself")
        unlink(path)

        let mcp = Claude.event(["hook_event_name": "PermissionRequest", "tool_name": "mcp__x__y", "tool_input": ["url": "https://a", "delete": true]])
        check(mcp?.detail.contains("delete") == true, "shows all of what an unknown tool gets")
        let long = Claude.event(["hook_event_name": "PermissionRequest", "tool_name": "Bash", "tool_input": ["command": String(repeating: "x", count: 5000)]])!
        check(!AgentsPage.detail(AgentAsk(session: "", project: "", what: "", detail: long.detail), 552).1 && AgentsPage.detail(AgentAsk(session: "", project: "", what: "", detail: "ls"), 552).1, "can't allow what isn't all visible")
        let two = AgentsPage.detail(AgentAsk(session: "", project: "", what: "", detail: "one\ntwo"), 552), fits = ceil(NSHostingView(rootView: Text("one\ntwo").font(Font(Measure.code)).fixedSize()).fittingSize.height)
        check(two.1 && two.2 >= fits, "every line of a request has room (\(two.2) of \(fits))")
        check(visible("a\u{202E}b\u{0007}") == "a⟨202E⟩b⟨7⟩", "hidden characters are written out")

        var x = Sessions(); let t = Date()
        func feed(_ e: String, _ tool: String = "", _ d: String = "", _ kind: String = "", _ at: Double) -> AgentSession? { x.feed(AgentEvent(session: "1", project: "p", event: e, tool: tool, detail: d, kind: kind, at: t.addingTimeInterval(at))) }
        _ = feed("UserPromptSubmit", "", "", "", 0); _ = feed("PreToolUse", "Edit", "/a/b/shop.ts", "", 1)
        check(x.list(t)[0].line == "Editing shop.ts" && x.list(t)[0].doing == .working, "says what it's doing")
        _ = feed("PreToolUse", "Read", "/x", "", 0.5); check(x.list(t)[0].line == "Editing shop.ts", "a late event changes nothing")
        check(feed("Stop", "", "It works", "", 2)?.line == "It works", "tells when it's done")
        _ = feed("Notification", "", "", "idle_prompt", 60); check(x.list(t)[0].doing == .done, "and stays done")
        check(feed("StopFailure", "", "rate_limit", "", 61)?.line == "Reached the limit of the plan", "tells why it failed")
        check(x.list(t.addingTimeInterval(11_000)).isEmpty, "old ones go")

        let day = folder.appendingPathComponent("sessions/2026/12/24"), log = day.appendingPathComponent("rollout-1.jsonl")
        try files.createDirectory(at: day, withIntermediateDirectories: true)
        let lines: [String] = [
            #"{"timestamp":"2026-12-24T10:00:00.123Z","type":"session_meta","payload":{"id":"c1","cwd":"/a/site"}}"#,
            #"{"timestamp":"2026-12-24T10:00:01.000Z","type":"event_msg","payload":{"type":"task_started"}}"#,
            #"{"timestamp":"2026-12-24T10:00:02.000Z","type":"response_item","payload":{"type":"function_call","name":"shell","arguments":"{\"command\":[\"ls\",\"-l\"]}"}}"#,
            #"{"timestamp":"2026-12-24T10:00:03.000Z","type":"event_msg","pay"#]
        try Data(lines.joined(separator: "\n").utf8).write(to: log)
        let c = Codex(folder.appendingPathComponent("sessions")), first = c.read().0
        check(first.map(\.event) == ["UserPromptSubmit", "PreToolUse"] && first.last?.detail == "ls -l" && first.last?.project == "site", "follows Codex")
        let h = try FileHandle(forWritingTo: log); try h.seekToEnd()
        try h.write(contentsOf: Data((#"load":{"type":"task_complete","last_agent_message":"Fertig"}}"# + "\n" + #"{"type":"event_msg","payload":{"type":"token_count","rate_limits":{"primary":{"used_percent":12,"window_minutes":300,"resets_at":1893456000},"secondary":{"used_percent":50,"window_minutes":10080}}}}"# + "\n").utf8)); try h.close()
        let more = c.read(); check(more.0.first?.detail == "Fertig" && more.1?.hours == 12 && more.1?.week == 50, "also from a line that came in two pieces")

        // Ask Claude, with a stand-in for the real one that checks what it's sent.
        let py = Process(), told = Pipe()
        py.executableURL = URL(fileURLWithPath: "/usr/bin/env"); py.standardOutput = told
        py.arguments = ["python3", "-uc", """
        import json, http.server as h, socketserver as ss
        class S(h.BaseHTTPRequestHandler):
            def log_message(s, *a): pass
            def do_POST(s):
                b = json.loads(s.rfile.read(int(s.headers['content-length']))); m = b['messages']
                good = b['stream'] and s.headers['anthropic-version'] == '2026-10-21' and b['output_config'] == {'effort': 'low'} and (b.get('fallbacks') == 'default') == ('haiku' not in b['model'])
                if len(m) == 3: good = good and m[1] == {'role': 'assistant', 'content': [{'type': 'thinking', 'thinking': '', 'signature': 'sig/1'}, {'type': 'text', 'text': 'Hello there'}]}
                if s.headers['x-api-key'] == 'bad' or not good:
                    s.send_response(401 if good else 418); s.end_headers(); s.wfile.write(b'{"error":{"type":"x","message":"no"}}'); return
                s.send_response(200); s.send_header('content-type', 'text/event-stream'); s.end_headers()
                def say(**o): s.wfile.write(('event: ' + o['type'] + chr(10) + 'data: ' + json.dumps(o) + chr(10) * 2).encode())
                say(type='message_start', message={}); say(type='content_block_start', index=0, content_block={'type': 'thinking', 'thinking': '', 'signature': ''})
                say(type='content_block_delta', index=0, delta={'type': 'signature_delta', 'signature': 'sig/1'}); say(type='content_block_stop', index=0)
                say(type='content_block_start', index=1, content_block={'type': 'text', 'text': ''})
                for w in ('Hello', ' there'): say(type='content_block_delta', index=1, delta={'type': 'text_delta', 'text': w})
                say(type='content_block_stop', index=1); say(type='message_delta', delta={'stop_reason': 'refusal' if m[-1]['content'] == 'bad thing' else 'end_turn'}); say(type='message_stop')
        x = ss.TCPServer(('127.0.0.1', 0), S); print(x.server_address[1]); x.serve_forever()
        """]
        try py.run(); defer { py.terminate() }
        let port = String(decoding: told.fileHandleForReading.availableData, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
        let q = Answers(address: URL(string: "http://localhost:\(port)/")!); var sofar = ""
        func put(_ w: String, _ key: String = "k", model: Int = 0) -> String? {
            var out: String??
            Task { let r = await q.ask(w, key: key, model: model) { sofar = $0 }; out = .some(r) }
            wait(15) { out != nil }
            return out ?? "nothing came"
        }
        var r = put("Hi"); check(r == nil && sofar == "Hello there", "Claude answers \(r ?? "")")
        r = put("bad thing"); check(r == "Claude can't help with that one", "a refusal in words: \(r ?? "")")
        r = put("And?", "bad"); check(r?.hasPrefix("The API key isn't right") == true, "a wrong key in words: \(r ?? "")")
        r = put("And?", model: 2); check(r == nil, "the next question brings the answer along as it came \(r ?? "")")
        var a = Answers.Answer()
        for (i, b) in [["type": "thinking", "thinking": "x"], ["type": "text", "text": "He"], ["type": "fallback"], ["type": "thinking", "thinking": "y"], ["type": "text", "text": "llo"]].enumerated() { a.take(["type": "content_block_start", "index": i, "content_block": b]) }
        check(a.text == "Hello" && a.back.compactMap { $0["type"] as? String } == ["text", "fallback", "thinking", "text"], "when another model takes over")
    }

    private static func volume() {
        let n = 24_000
        func run(_ ic: Int, _ oc: Int, _ outs: Int, microphone: Bool = false) -> [[Float]] {
            var from = [Float](repeating: 0.5, count: n * ic), mic = [Float](repeating: 0.9, count: n), to = [[Float]](repeating: [Float](repeating: 9, count: n * oc), count: outs)
            let ins = AudioBufferList.allocate(maximumBuffers: microphone ? 2 : 1), out = AudioBufferList.allocate(maximumBuffers: outs), levels = UnsafeMutablePointer<Float>.allocate(capacity: 3)
            defer { free(ins.unsafeMutablePointer); free(out.unsafeMutablePointer); levels.deallocate() }
            levels[0] = 0.25; levels[1] = 1; levels[2] = 0
            from.withUnsafeMutableBytes { f in mic.withUnsafeMutableBytes { m in
                if microphone { ins[0] = AudioBuffer(mNumberChannels: 1, mDataByteSize: UInt32(m.count), mData: m.baseAddress) }
                ins[ins.count - 1] = AudioBuffer(mNumberChannels: UInt32(ic), mDataByteSize: UInt32(f.count), mData: f.baseAddress)
                let bytes = n * oc * 4, room = (0..<outs).map { _ in UnsafeMutableRawPointer.allocate(byteCount: bytes, alignment: 16) }
                for i in 0..<outs { out[i] = AudioBuffer(mNumberChannels: UInt32(oc), mDataByteSize: UInt32(bytes), mData: room[i]) }
                if #available(macOS 14.4, *) { Tap.mix(ins, out, levels) }
                for i in 0..<outs { memcpy(&to[i], room[i], bytes); room[i].deallocate() }
            } }
            return to
        }
        func near(_ a: Float, _ b: Float) -> Bool { abs(a - b) < 0.001 }
        let two = run(2, 2, 1)[0]
        check(near(two[0], 0.4993) && near(two[n * 2 - 1], 0.125), "turns the sound down without a click")
        let six = run(2, 6, 1)[0]
        check(near(six[n * 6 - 6], 0.125) && six[n * 6 - 4] == 0, "leaves other speakers quiet")
        let apart = run(2, 1, 2); check(near(apart[0][n - 1], 0.125) && near(apart[1][n - 1], 0.125), "speakers with separate sides")
        check(near(run(2, 2, 1, microphone: true)[0][n * 2 - 1], 0.125), "never plays the microphone")
    }

    private static func volumeKeys() {
        let down = VolumeKeys.read(0x00000A00), up = VolumeKeys.read(0x00010B00), held = VolumeKeys.read(0x00070A01)
        check(down == VolumeKeys.Press(key: .up, down: true, again: false) && up == VolumeKeys.Press(key: .down, down: false, again: false) && held == VolumeKeys.Press(key: .mute, down: true, again: true), "reads the volume keys")
        check(VolumeKeys.read(0x00100A00) == nil && VolumeKeys.read(0x00000C00) == nil, "leaves other keys alone")
        check(VolumeKeys.ours(option: false, shift: false) && VolumeKeys.ours(option: false, shift: true) && VolumeKeys.ours(option: true, shift: true) && !VolumeKeys.ours(option: true, shift: false), "Option alone stays with macOS")
        func to(_ k: VolumeKeys.Key, _ v: Float, _ m: Bool = false, _ quarter: Bool = false) -> (Float, Bool) { VolumeKeys.after(k, v, m, quarter: quarter) }
        check(to(.up, 0.5) == (0.5625, false) && to(.down, 0.5) == (0.4375, false) && to(.up, 0.5, false, true) == (0.515625, false), "a step is a sixteenth, or a quarter of that")
        check(to(.up, 0.49).0 == 0.5625 && to(.up, 1).0 == 1 && to(.down, 0).0 == 0, "stays on the steps and within them")
        check(to(.up, 0.5, true) == (0.5625, false) && to(.down, 0.5, true) == (0.4375, true) && to(.mute, 0.5) == (0.5, true) && to(.mute, 0.5, true) == (0.5, false), "up unmutes, and mute goes both ways")
        var h = VolumeKeys.Held()
        let press = VolumeKeys.Press(key: .up, down: true, again: false), release = VolumeKeys.Press(key: .up, down: false, again: false)
        let kept = h.swallows(press, take: true) && h.swallows(release, take: false), passed = !h.swallows(press, take: false) && !h.swallows(release, take: false)
        check(kept && passed, "keeps back the release of just the keys it took")
    }

    private static func reading() {
        let i = NSImage(size: NSSize(width: 900, height: 300), flipped: false) { r in
            NSColor.white.setFill(); r.fill()
            ("Meeting at noon" as NSString).draw(at: NSPoint(x: 40, y: 180), withAttributes: [.font: NSFont.systemFont(ofSize: 54), .foregroundColor: NSColor.black])
            ("Bring 24 apples" as NSString).draw(at: NSPoint(x: 40, y: 60), withAttributes: [.font: NSFont.systemFont(ofSize: 54), .foregroundColor: NSColor.black]); return true }
        let t = i.cgImage(forProposedRect: nil, context: nil, hints: nil).flatMap { try? Reader.read($0) }
        check(t == "Meeting at noon\nBring 24 apples", "reads words from a picture: \(t?.debugDescription ?? "nothing")")
        let b = { (x: Double, y: Double) in CGRect(x: x, y: y, width: 0.2, height: 0.05) }
        check(Reader.lines([(b(0.5, 0.8), "b"), (b(0.1, 0.5), "c"), (b(0.1, 0.81), "a")]) == "a b\nc", "keeps lines together")
        check(Tools.hex(NSColor(srgbRed: 1, green: 159 / 255, blue: 10 / 255, alpha: 1)) == "#FF9F0A", "writes a color")
        check(Recorder.size(6016, 3384) == (4096, 2304) && Recorder.size(2940, 1911) == (2940, 1910), "film sizes that every player takes")
    }

    private static func weather() {
        let zone = TimeZone(identifier: "Europe/Berlin")!, now = Date(timeIntervalSince1970: 1_798_153_200)
        let one = #"{"utc_offset_seconds":3600,"current":{"time":1798153200,"interval":900,"temperature_2m":7.3,"apparent_temperature":4.1,"relative_humidity_2m":85,"weather_code":3,"is_day":0,"wind_speed_10m":14.4},"hourly":{"time":[1798153200,1798156800],"temperature_2m":[7.3,null],"weather_code":[3,61],"is_day":[0,0],"precipitation_probability":[10,80]},"daily":{"time":[1798066800,1798153200],"weather_code":[61,0],"temperature_2m_max":[9.5,6],"temperature_2m_min":[2,-1.4]}}"#
        let a = Forecast.first(Data(one.utf8), now: now)
        check(a?.degrees == 7.3 && a?.sky == Sky(code: 3, day: false) && a?.feels == 4.1 && a?.hours.count == 1 && a?.hours.first?.rain == 10 && a?.days.count == 2 && a?.days.last?.low == -1.4, "reads the weather")
        func step(_ t: String, _ c: Double, _ s: String) -> String { #"{"time":"\#(t)","data":{"instant":{"details":{"air_temperature":\#(c),"relative_humidity":85.1,"wind_speed":4.0}},"next_1_hours":{"summary":{"symbol_code":"\#(s)"},"details":{"precipitation_amount":0.0}}}}"# }
        let at = ISO8601DateFormatter().date(from: "2026-12-24T22:30:00Z")!
        let two = #"{"type":"Feature","properties":{"meta":{},"timeseries":["# + [step("2026-12-24T22:00:00Z", 7.3, "clearsky_night"), step("2026-12-24T23:00:00Z", 6, "cloudy"), step("2026-12-25T11:00:00Z", 9, "rainshowers_day"), step("2026-12-25T20:00:00Z", 1, "snow")].joined(separator: ",") + "]}}"
        let b = Forecast.second(Data(two.utf8), zone: zone, now: at)
        check(b?.sky == Sky(code: 0, day: false) && b?.wind == 14.4 && b?.hours.count == 4, "reads the second service")
        check(b?.days.count == 2 && b?.days.last?.low == 1 && b?.days.last?.high == 9 && b?.days.last?.sky.words == "Rain", "and makes days of its hours, where the place is")
        let towns = Data(#"{"results":[{"name":"Springfield","latitude":37.2,"longitude":-93.3,"country_code":"US","country":"United States","admin1":"Missouri","timezone":"America/Chicago"},{"name":"Springfield","latitude":39.8,"longitude":-89.6,"country_code":"US","country":"United States","admin1":"Illinois","timezone":"America/Chicago"}]}"#.utf8)
        check(Spot.town(towns, region: "il")?.name == "Springfield, Illinois" && Spot.town(towns)?.lat == 37.2 && Spot.town(Data("{}".utf8)) == nil, "finds the right town")
        check(Spot.ways("  Springfield   IL ").map(\.0) == ["Springfield IL", "Springfield"] && Spot.ways("Paris, Texas").first?.1 == "Texas" && Spot.ways(" , ").isEmpty, "in every way it's typed")
        check(Spot.address(Data(#"{"latitude":"52.52","longitude":"13.41","city":"Berlin","timezone":"Europe/Berlin"}"#.utf8)) == Spot(lat: 52.5, lon: 13.4, name: "Berlin", zone: "Europe/Berlin") && Spot.address(Data(#"{"success":false}"#.utf8)) == nil, "or roughly by the internet address")
    }

    /// Everything of a normal day: sums, reminders, the calendar, lyrics, notifications and files.
    private static func daily() {
        let us = Locale(identifier: "en_US")
        check(Finder.sum("12*(3+4.5)", us) == "90" && Finder.sum("2^3^2", us) == "512" && Finder.sum("200+10%", us) == "200.1" && Finder.sum("1,000/8=", us) == "125", "does sums")
        check(Finder.sum("12", us) == nil && Finder.sum("1/0", us) == nil && Finder.sum("2024-", us) == nil && Finder.sum("a+b", us) == nil, "and leaves what isn't one")
        check(Finder.fit("Safari", "saf") > Finder.fit("Disk Safe", "saf") && Finder.fit("Notes", "xyz") == 0, "the best name first")
        let apps = Finder.apps(); check(apps.contains { $0.name == "Calculator" } && apps.contains { $0.name == "Safari" }, "finds \(apps.count) apps")

        var c = Calendar(identifier: .gregorian); c.timeZone = TimeZone(identifier: "Europe/Berlin")!
        let now = c.date(from: DateComponents(year: 2026, month: 12, day: 24, hour: 15, minute: 5))!
        func at(_ s: String) -> String { let r = Reminder.read(s, now, c); guard let d = r.at else { return r.text }; let p = c.dateComponents([.day, .hour, .minute], from: d); return "\(r.text)|\(p.day!) \(p.hour!):\(p.minute!)" }
        check(at("pizza in 20 minutes") == "Pizza|24 15:25" && at("remind me to call home at 5") == "Call home|24 17:0" && at("just this").lowercased() == "just this", "reads the time in a reminder: \(at("pizza in 20 minutes")), \(at("remind me to call home at 5"))")

        let day = ISO8601DateFormatter().date(from: "2026-12-24T09:00:00Z")!
        let cal = "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:1\r\nDTSTART;TZID=Europe/Berlin:20261217T140000\r\nDTEND;TZID=Europe/Berlin:20261217T143000\r\nRRULE:FREQ=WEEKLY\r\nSUMMARY:Team\\, weekly\r\nDESCRIPTION:Join https://meet.google.com/abc-defg-h\r\n ij\r\nEND:VEVENT\r\nBEGIN:VEVENT\r\nUID:2\r\nDTSTART;VALUE=DATE:20261225\r\nSUMMARY:Birthday\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n"
        let m = Ical.read(cal, day)
        check(m?.count == 1 && m?.first?.title == "Team, weekly" && m?.first?.start == ISO8601DateFormatter().date(from: "2026-12-24T13:00:00Z") && m?.first?.link?.absoluteString == "https://meet.google.com/abc-defg-hij", "reads a calendar: \(m ?? [])")
        do {
            let z = TimeZone(identifier: "America/New_York")!, at = { (h: Int, m: Int) in var c = Calendar(identifier: .gregorian); c.timeZone = z; return c.date(from: DateComponents(year: 2026, month: 12, day: 26, hour: h, minute: m))! }
            let sun = Sun.times(40.71, -74.01, at(9, 0), zone: z)
            check(sun.map(\.turn) == [.dawn, .sunrise, .sunset, .dusk] && abs(sun[1].at.timeIntervalSince(at(7, 18))) < 90 && abs(sun[2].at.timeIntervalSince(at(16, 34))) < 90, "knows when the sun rises and sets")
            check(Sun.times(69.65, 18.96, at(9, 0), zone: TimeZone(identifier: "Europe/Oslo")!).map(\.turn) == [.dawn, .dusk], "and where it doesn't")
            let start = at(12, 0), m = Meeting(title: "A", start: start, end: at(13, 0), link: nil, alarms: [7200, 600]), set = [(turn: Sun.Turn.sunset, at: start)]
            func ids(_ before: Double, _ told: Set<String> = []) -> [String] { Ahead.due([m], [], start.addingTimeInterval(-before), told: told).flatMap(\.ids) }
            check(ids(7210).isEmpty && ids(7190).count == 1 && ids(6500).isEmpty && ids(1805).isEmpty && ids(1790).count == 1 && ids(1250).count == 1 && ids(590, Set(ids(1790))).count == 1 && ids(0).count == 1 && ids(-119).count == 1 && ids(-130).isEmpty && ids(1700, Set(ids(1790))).isEmpty, "an event says so 30 minutes before, at its own reminders and at the start, once each")
            check(Ahead.due([], set, start.addingTimeInterval(-1700), told: []).count == 1 && Ahead.due([], set, start.addingTimeInterval(-30), told: []).isEmpty && Ahead.left(start, start.addingTimeInterval(-1700)) == "in 29 min" && Ahead.left(start, start.addingTimeInterval(-7800)) == "in 2 h 10 min", "the sun too, with the real minutes")
            let f = DateFormatter(); f.locale = Locale(identifier: "en_US_POSIX"); f.timeZone = TimeZone(identifier: "UTC"); f.dateFormat = "yyyyMMdd'T'HHmmss'Z'"
            func alarm(_ t: String, _ how: String = "DISPLAY") -> String { "BEGIN:VALARM\nACTION:\(how)\n\(t)\nEND:VALARM\n" }
            let one = Ical.read("BEGIN:VCALENDAR\nBEGIN:VEVENT\nUID:1\nDTSTART:\(f.string(from: start))\nDTEND:\(f.string(from: at(13, 0)))\nSUMMARY:A\n" + alarm("TRIGGER:-PT45M") + alarm("TRIGGER:-P1D", "EMAIL") + alarm("TRIGGER;RELATED=END:-PT2H") + alarm("TRIGGER:PT5M") + "END:VEVENT\nEND:VCALENDAR\n", at(9, 0))
            check(one?.first?.alarms == [2700, 3600] && one?.first?.title == "A", "reads the reminders of a calendar")
            let g = Google.read(Data(#"{"defaultReminders":[{"method":"popup","minutes":10},{"method":"email","minutes":60}],"items":[{"summary":"A","start":{"dateTime":"2026-12-26T12:00:00-05:00"},"end":{"dateTime":"2026-12-26T13:00:00-05:00"},"reminders":{"useDefault":true}},{"summary":"B","start":{"dateTime":"2026-12-26T12:00:00-05:00"},"end":{"dateTime":"2026-12-26T13:00:00-05:00"},"reminders":{"useDefault":false,"overrides":[{"method":"popup","minutes":120}]}}]}"#.utf8), at(9, 0))
            check(g?.map(\.alarms) == [[600], [7200]], "and Google's")
        }
        check(Ical.read("<html>", day) == nil && Ical.address("webcal://a.com/x.ics")?.scheme == "https" && Ical.address("http://a.com/x.ics") == nil && Meeting.room(["https://evil.com/?https://zoom.us.evil.com/j/1"]) == nil, "and nothing else")

        google()

        check(Updates.wait(0) == 10800 && Updates.wait(1) == 20 && Updates.wait(5) == 20 && Updates.wait(6) == 1800, "looks for a new version every three hours")
        let noon = Date(timeIntervalSince1970: 1_800_000_000)
        check(Updates.due(since: .distantPast, now: noon) && Updates.due(since: noon.addingTimeInterval(-900), now: noon) && !Updates.due(since: noon.addingTimeInterval(-899), now: noon), "looks after an unlock, at most every quarter of an hour")
        let sung = Lyrics.parse("[00:12.50]One\n[00:15.00][01:15.00]Two\nno time")
        check(sung.map(\.at) == [12.5, 15, 75] && sung.map(\.words) == ["One", "Two", "Two"] && Lyrics.now(sung, 16) == 1, "reads lyrics")
        check(Lyrics.clean("Band - Song (Official Video)", "BandVEVO") == ("Song", "Band"), "cleans titles from video sites")
        let n = Notice.read("Mail, Anna, Lunch?, At noon", ["Anna", "Lunch?", "At noon"])
        check(n == Notice(app: "Mail", title: "Anna", text: "Lunch? At noon") && Notice.read("", []) == nil, "reads a notification")

        var state = [Float](repeating: 0, count: 4), levels = [Float](repeating: 0, count: 4)
        func tone(_ hz: Float) -> [Float] { state = [0, 0, 0, 0]; levels = [0, 0, 0, 0]; let w = (0..<4800).map { 0.5 * sinf(2 * .pi * hz * Float($0) / 48_000) }; w.withUnsafeBufferPointer { Beat.hear($0.baseAddress!, 4800, 1, &state, &levels) }; return levels }
        let low = tone(60), high = tone(9000)
        check(low[0] > low[3] && high[3] > high[0], "the bars tell deep from high: \(low), \(high)")

        do {
            let files = FileManager.default, f = files.temporaryDirectory.appendingPathComponent(UUID().uuidString)
            try files.createDirectory(at: f, withIntermediateDirectories: true); defer { try? files.removeItem(at: f) }
            let png = f.appendingPathComponent("big.png"), r = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: 3000, pixelsHigh: 1500, bitsPerSample: 8, samplesPerPixel: 3, hasAlpha: false, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
            // Grain, as in a photo, which a PNG can't make small.
            var grain: UInt32 = 1; for i in 0..<r.bytesPerRow * 1500 { grain = grain &* 1_664_525 &+ 1_013_904_223; r.bitmapData![i] = UInt8(100 + (grain >> 24) % 60) }
            try r.representation(using: .png, properties: [:])!.write(to: png)
            check(Converter.choices([png], tools: true).map(\.name) == ["Keep here", "Zip", "Shrink", "To JPG"] && Converter.choices([png], tools: false).count == 1, "offers what fits the files")
            let small = try Converter.run(.shrink, [png], spare: f), jpg = try Converter.run(.convert, [png], spare: f), zip = try Converter.run(.zip, [png, jpg.made[0]], spare: f)
            check(small.made.first.flatMap { NSImageRep(contentsOf: $0)?.pixelsWide } == 2048 && jpg.made[0].lastPathComponent == "big.jpg" && zip.made[0].lastPathComponent == "Files.zip" && files.fileExists(atPath: png.path), "shrinks, converts and zips: \(small.words)")
        } catch { check(false, "files: \(error)") }

        // The picture follows the song, also when it comes later than the title.
        func song(_ t: String, _ app: String = "a") -> Track { Track(title: t, artist: "x", app: app, playing: true) }
        var v = Sleeve()
        check(v.take(song("1"), "A") && v.art == "A" && v.sure, "the first song shows its picture")
        check(v.take(song("2"), "A") && v.art == "A" && !v.sure, "a new song with the old picture keeps looking")
        check(!v.take(song("2"), "B") && v.art == "B" && v.sure, "and takes the new picture when it comes")
        _ = v.take(song("2"), "A"); check(v.art == "B", "a late notice doesn't bring the old one back")
        _ = v.take(song("3"), "B"); check(v.art == "B", "two songs of one album share it")
        _ = v.take(song("4"), ""); check(v.art == "B", "a song without a picture waits a moment"); v.none(); check(v.art.isEmpty, "and then shows none")
        _ = v.take(song("4"), "B"); check(v.art == "B", "it can still come later")
        _ = v.take(song("5", "b"), ""); check(v.art.isEmpty, "another player never shows the last one's")
        _ = v.take(nil, ""); check(v.art.isEmpty && v.take(song("5"), "C") && v.art == "C", "and it starts fresh after a stop")
        // Music comes first. The time, the date and the battery make room for it.
        let s = NotchState(), was = s.style; s.style = Style(); s.place = Place(width: 187, height: 32, real: true); s.battery.power = Power(percent: 80, charging: false, plugged: false, minutes: 100)
        check(s.shows(1) && s.shows(2) && s.shows(3), "all three places without music")
        s.music.track = Track(title: "Paper Boats", artist: "x", app: "", playing: true, length: 100, at: 1)
        check(s.sign == .song && ![1, 2, 3, 4, 7].contains(where: s.shows), "music hides all of them")
        s.style.keepTime = true; check(s.shows(1) && !s.shows(3), "but the time can stay"); s.style.keepTime = false
        s.lapse.toggle(); check(s.second == .watch, "a stopwatch gets the bubble"); s.timer.start(600); check(s.second == .timer, "a timer goes before it"); s.recorder.state = .on; check(s.second == .tape, "and a recording before that")
        s.recorder.state = .no; s.timer.stop(); s.lapse.reset(); s.music.track = nil; check(s.second == nil && s.sign == nil, "and then it's calm again")
        // What stands where in the closed notch.
        s.style = Style(); s.style.sensors = true; s.watch.pretend(mic: false, camera: false, loading: nil); s.battery.power = Power(percent: 80, charging: false, plugged: false, minutes: 100)
        func set(_ l: Int, _ m: Int, _ r: Int) { (s.style.left, s.style.middle, s.style.right) = (l, m, r) }
        for real in [false, true] {
            s.place = Place(width: real ? 187 : 60, height: 28, real: real); s.watch.pretend(mic: false, camera: false, loading: nil)
            set(2, 3, 3); check(s.pieces == [[.slot(2)], [.slot(3)]], "the same thing twice shows once, and nothing goes missing")
            set(1, 2, 2); check(s.pieces == [[.slot(1)], [.slot(2)]], "also the date"); set(8, 2, 3); check(s.pieces == [[.slot(8)], [.slot(3)]], "also next to the date and the time together")
            set(2, 1, 3); check(s.pieces == (real ? [[.slot(2)], [.slot(1), .slot(3)]] : [[.slot(2)], [.slot(1)], [.slot(3)]]), "three things")
            set(0, 1, 0); check(s.pieces == (real ? [[], [.slot(1)]] : [[.slot(1)]]), "one thing")
            s.watch.pretend(mic: true, camera: false, loading: nil); check(s.pieces == (real ? [[.dot], [.slot(1)]] : [[.dot, .slot(1)]]), "the dot belongs to it")
            set(0, 0, 0); check(s.pieces == (real ? [[], [.dot]] : [[.dot]]) && s.size.height >= 28, "by itself it's in the middle: \(s.size)")
            s.style.closed = 2; check(s.pieces == (real ? [[], [.dot]] : [[.dot]]) && s.size.height >= 28, "also when nothing else may show"); s.watch.pretend(mic: false, camera: false, loading: nil); check(s.pieces.isEmpty, "and then it's gone"); s.style.closed = 0
            // An app that starts while a song plays.
            let fresh = NotchState(); fresh.style = s.style; fresh.place = s.place; let long = Track(title: "A made-up song with quite a long title", artist: "x", app: "", playing: true, length: 100, at: 1)
            fresh.music.track = long; s.music.track = long; check(fresh.size == s.size && fresh.pieces == [[.sign, .title], [.bars]], "music from the start looks the same: \(fresh.size), \(s.size)")
            if !real { check(s.size.width >= 13 + 27 + 180 + 12 + 18 + 13, "and a long title gets the room: \(s.size.width)") }
            s.music.track = nil
        }
        // A click that leads to a smaller page doesn't close the notch.
        var k = Stay(); let tall = NSRect(x: 0, y: 0, width: 400, height: 300), short = NSRect(x: 0, y: 120, width: 400, height: 180), p = NSPoint(x: 200, y: 60), t0 = Date()
        _ = k.counts(true, was: true, open: true, tall, p, t0)
        check(k.counts(false, was: true, open: true, short, p, t0) && k.counts(false, was: true, open: true, short, p, t0 + 60), "a smaller page stays open under a pointer that rests")
        check(k.counts(false, was: true, open: true, short, NSPoint(x: 200, y: 110), t0 + 1) && k.counts(true, was: true, open: true, short, NSPoint(x: 200, y: 150), t0 + 2) && !k.counts(false, was: true, open: true, short, NSPoint(x: 200, y: 100), t0 + 3), "it can be reached, and closes when it's left")
        k = Stay(); _ = k.counts(true, was: true, open: true, tall, p, t0); _ = k.counts(false, was: true, open: true, short, p, t0)
        check(!k.counts(false, was: true, open: true, short, NSPoint(x: 100, y: 60), t0 + 4) && !k.counts(false, was: false, open: true, short, p, t0 + 4), "also when the pointer goes on elsewhere")
        k = Stay(); check(k.opened(true, short, NSPoint(x: -20, y: 200), t0) && k.counts(false, was: true, open: true, short, NSPoint(x: -20, y: 200), t0 + 9) && !k.counts(false, was: true, open: true, short, NSPoint(x: -80, y: 200), t0 + 9), "and a bubble beside it opens it for good")
        var y = Style(); (y.left, y.middle, y.right) = (2, 1, 3); y.put(3, \.middle); check((y.left, y.middle, y.right) == (2, 3, 1), "two places change over")
        y.put(8, \.middle); check((y.left, y.middle, y.right) == (3, 8, 0), "the date and the time take both: \(y.left) \(y.middle) \(y.right)")
        s.style = was
    }

    private static func looks() {
        let s = try? JSONDecoder().decode(Style.self, from: Data(#"{"closed":1,"claude":false}"#.utf8))
        check(s?.closed == 1 && s?.claude == false && s?.size == 100 && s?.weather == true, "a look from version 1.2 opens")
        var t = Style(); t.accent = 8; t.own = 0.3; t.font = 2; t.closed = 2; t.hours = 2
        check((try? JSONDecoder().decode(Style.self, from: JSONEncoder().encode(t))) == t, "a new look comes back")
        check(t.plainLook.closed == 2 && t.plainLook.accent == 0 && t.plainLook.font == 0, "starting over leaves the rest")
        let d = Calendar.current.date(from: DateComponents(year: 2026, month: 12, day: 24, hour: 15, minute: 5, second: 9))!
        var h = Style(); h.hours = 1; check(Words.time(d, h) == "3:05" && Words.time(d, h, seconds: true) == "3:05:09", "12 hours"); h.hours = 2; check(Words.time(d, h) == "15:05", "24 hours")
        let wide = Letters.names.indices.map { Letters.wide("Thursday", 12.5, .semibold, $0) }
        check(wide[4] < wide[0] && wide[5] > wide[0] && Set([wide[0], wide[2], wide[3]]).count == 3, "the fonts are there: \(wide)")
        let n = NotchState(), was = n.style; n.place = Place(width: 187, height: 32, real: true); n.isOpen = true
        for k in [80, 100, 125] { n.style.size = k; check(abs(n.inner.width * n.scale - 187) < 0.01 && n.size.width <= NotchPanel.area.width - 60 && n.size.width > 187 + 180, "fits around the notch at \(k)%: \(Int(n.size.width))") }
        n.style = was; n.isOpen = false
        func claude(_ d: AgentSession.Doing) -> [AgentSession] { [AgentSession(id: "a", project: "a", doing: d, line: "", at: Date())] }
        n.agents.pretend(claude(.working), []); let alone = n.sign; n.music.track = Track(title: "a", artist: "b", app: "", playing: true, length: 9, at: 1); let playing = n.sign
        n.agents.pretend(claude(.asking), []); let asked = n.bubbles; n.timer.start(600); let both = n.bubbles; n.timer.stop(); n.agents.pretend([], [])
        check(playing == .song && (!Edition.ai || alone == nil && asked.right == [.claude] && asked.left.isEmpty && both.left == [.timer] && both.right == [.claude]), "music keeps its place, Claude always has its own bubble")
        let talk = DiscordCall.shared; n.music.track = nil; let quiet = n.bubbles.left; talk.pretend(here: true, talks: true); let rings = n.bubbles.left; n.page = .timer; let first = n.landing; n.timer.start(600); n.agents.pretend(claude(.working), []); let calm = n.bubbles.left; n.music.track = Track(title: "a", artist: "b", app: "", playing: true, length: 9, at: 1); let all = n.bubbles; n.music.track = nil
        n.isOpen = true; let open = n.bubbles.left; n.page = .home; let tall = n.size.height; talk.pretend(here: true, talks: true, linked: true, VoiceNow()); let known = talk.inCall, low = n.size.height
        n.isOpen = false; n.timer.stop(); n.agents.pretend([], []); talk.pretend(here: false)
        check(quiet.isEmpty && rings == [.call] && first == .home && open.isEmpty && tall > low && !known && calm == [.call] && (!Edition.ai || all.left == [.timer, .call] && all.right == [.claude]), "a call has a bubble at the left, and its buttons on the home page")
        for (i, name) in Chime.tones.enumerated() where i != Chime.macs && i != Chime.none { for k in [Chime.Kind.good, .bad] { let l = Chime.sample(i, k); check((l.sound?.duration ?? 0) > 0.2 && l.loudest > 0.1 && l.loudest < 0.9, String(format: "the sound %@ is %.1f s, %.2f loud", name, l.sound?.duration ?? 0, l.loudest)) } }
    }

    /// Every Mac with a camera in the display, in every size of the macOS display settings. The cutout is 370 x 64 dots of the
    /// MacBook Pro's display, 37 x 6.4 mm, and as large in the Air. The hole of the one with the touchscreen is 59 x 40 points.
    static let macs: [(name: String, dots: CGFloat, cut: CGSize, wide: [CGFloat])] = [
        ("MacBook Air 13", 2560, CGSize(width: 326, height: 56), [1024, 1280, 1470, 1710]),
        ("MacBook Air 15", 2880, CGSize(width: 326, height: 56), [1280, 1440, 1710, 1920]),
        ("MacBook Pro 14", 3024, CGSize(width: 370, height: 64), [1024, 1147, 1352, 1512, 1800]),
        ("MacBook Pro 16", 3456, CGSize(width: 370, height: 64), [1168, 1312, 1496, 1728, 2056]),
        ("MacBook Pro 14 with the hole", 3024, CGSize(width: 118, height: 80), [1024, 1147, 1352, 1512, 1800]),
        ("MacBook Pro 16 with the hole", 3472, CGSize(width: 118, height: 80), [1168, 1312, 1496, 1736, 2056]),
    ]
    static func place(_ m: Int, _ wide: CGFloat) -> Place { let k = wide / macs[m].dots; return Place(cutout: (macs[m].cut.width * k).rounded(), height: (macs[m].cut.height * k).rounded(.up)) }

    /// Draws the notch on all of them, and looks whether anything but black is where the camera is.
    private static func cutouts() {
        MainActor.assumeIsolated {
            check(place(3, 1728).width == 187 && place(3, 2056).width == 222 && place(2, 1512).height == 32, "the cutouts are as large as measured ones")
            check(place(4, 1512).pill && place(4, 1024).pill && !place(3, 1168).pill && !place(0, 1024).pill, "tells a hole from a notch in every size")
            let s = NotchState(), was = s.style, old = Updates.shared.found, new = Release(version: "9.9", notes: [], file: URL(string: "https://example.com")!, size: 1, sum: "")
            let song = Track(title: "A very long title that never ends", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 91)
            let busy = [AgentSession(id: "a", project: "a", doing: .working, line: "", at: Date())]
            s.battery.power = Power(percent: 100, charging: false, plugged: false, minutes: 100)
            func still() { s.isOpen = false; s.page = .home; s.pop = nil; s.named = nil; s.mark = nil; s.locked = false; s.look = .off; s.music.track = nil; s.timer.stop(); s.recorder.state = .no; s.agents.pretend([], []); s.watch.pretend(mic: false, camera: false, loading: nil); Updates.shared.pretend(nil) }
            var states: [(String, () -> Void)] = [
                ("closed", {}), ("the microphone in use", { s.watch.pretend(mic: true, camera: false, loading: nil) }), ("music", { s.music.track = song }), ("music and the camera in use", { s.music.track = song; s.watch.pretend(mic: false, camera: true, loading: nil) }), ("music, a timer and Claude", { s.music.track = song; s.timer.start(600); s.agents.pretend(busy, []) }),
                ("a recording", { s.recorder.since = Date(); s.recorder.state = .on }), ("volume", { s.pop = Pop(symbol: "speaker.wave.3.fill", left: "Volume", kind: .level(1)) }),
                ("a device", { s.pop = Pop(symbol: "headphones", left: "Somebody's long headphones", right: "Connected") }), ("a new song", { s.pop = Pop(left: song.title, right: song.artist, kind: .song) }),
                ("something done", { s.pop = Pop(right: "Copied the color to the clipboard", kind: .done) }), ("a card", { s.pop = Pop(symbol: "bell.fill", left: song.title, right: song.title, tint: .orange, kind: .card) }),
                ("the lock screen", { s.locked = true; s.look = .checking }), ("another face", { s.locked = true; s.look = .no("Face not recognised") }),
                ("a long message", { s.did("Weather for San Francisco, California, United States") }), ("a long mark", { s.isOpen = true; s.mark = Mark(words: "Weather for San Francisco, California, United States", bad: false, says: true) }),
                ("a mark", { s.isOpen = true; s.mark = Mark(words: "That didn't work, try it again", bad: true) }), ("an update", { s.isOpen = true; Updates.shared.pretend(new) }),
                ("taping", { s.isOpen = true; s.recorder.since = Date(); s.recorder.state = .on }),
            ]
            for p in s.tabs { states.append(("the tab \(p.name)", { s.isOpen = true; s.named = p }))
                states.append(("the tab \(p.name) while taping", { s.isOpen = true; s.named = p; s.recorder.since = Date(); s.recorder.state = .on }))
                states.append(("the tab \(p.name) with an update", { s.isOpen = true; s.named = p; Updates.shared.pretend(new) })) }
            var drawn = 0
            for (m, mac) in macs.enumerated() {
                var bad: [String] = []
                for w in mac.wide { for (font, size) in [(0, 100), (5, 75), (5, 125)] where font == 0 || w == mac.wide.first || w == mac.wide.last { for spot in 0...2 where spot == 0 || (w == mac.wide.first || w == mac.wide.last) && size != 75 {
                    s.place = place(m, w); s.style = Style(); s.style.font = font; s.style.size = size; s.style.spot = spot; s.fit(CGSize(width: w, height: (w * 0.65).rounded()))
                    for (name, set) in states {
                        still(); set()
                        // As wide as the screen, so that the camera is in the middle of the picture.
                        let r = ImageRenderer(content: NotchView(state: s, music: s.music, battery: s.battery, timer: s.timer, recorder: s.recorder, monitor: s.monitor).frame(width: w, height: 90, alignment: .top).background(spot == 0 ? Color.white : .black))
                        guard let i = r.cgImage else { bad.append("\(name) can't be drawn"); continue }
                        drawn += 1
                        let what = "\(name) at \(Int(w)), font \(font), \(size)%, place \(spot)"
                        if s.size.width / 2 + 14 + abs(s.lean) > w / 2 { bad.append("\(what): outside of the screen") }
                        // At a side, it's away from the camera.
                        if spot != 0, !s.locked, abs(s.lean) - s.size.width / 2 < s.cam.width / 2 { bad.append("\(what): touches the camera") }
                        // At a side the notch ends with the camera, whose own round corner is there. Only what shines counts then.
                        // Around the hole nothing is black while there's nothing to show.
                        if s.size.height < 1 { continue }
                        let seen = light(i, CGRect(x: (w - s.cam.width) / 2 + 1, y: 0, width: s.cam.width - 2, height: s.cam.height - 1))
                        if seen > 12 {
                            if bad.isEmpty, let o = ProcessInfo.processInfo.environment["TEST_OUT"] { try? NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(o)/cutout-\(m).png")) }
                            bad.append("\(what), light \(seen), \(i.width) x \(i.height), lean \(Int(s.lean))")
                        }
                    }
                } } }
                check(bad.isEmpty, "\(mac.name): nothing is behind the camera\(bad.isEmpty ? "" : ", but \(bad.count): \(bad.prefix(6))")")
            }
            print("       \(drawn) pictures of the notch looked at")
            still(); Updates.shared.pretend(old); s.style = was; s.most = 1.5
            check(Chime.volume(100) == 1 && Chime.volume(0) == 0 && Chime.volume(50) == 0.25, "the slider for the sounds goes from silent to full")
        }
    }
    /// The lightest dot in a part of a picture, 0 to 255.
    private static func light(_ i: CGImage, _ part: CGRect) -> Int {
        guard let c = i.cropping(to: part) else { return 255 }
        var b = [UInt8](repeating: 0, count: c.width * c.height)
        let done = b.withUnsafeMutableBytes { p in
            guard let g = CGContext(data: p.baseAddress, width: c.width, height: c.height, bitsPerComponent: 8, bytesPerRow: c.width, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return false }
            g.draw(c, in: CGRect(x: 0, y: 0, width: c.width, height: c.height)); return true
        }
        return done ? Int(b.max() ?? 255) : 255
    }

    private static func health() {
        let a = Health.ticks(); var x = 0.0; for i in 0..<30_000_000 { x += Double(i).squareRoot() }
        let b = Health.ticks(), cpu = a.flatMap { a in b.flatMap { Health.share(busy: $0.busy - a.busy, all: $0.all - a.all) } }
        check(x > 0 && (cpu ?? -1) > 0 && (cpu ?? 101) <= 100, "processor \(cpu ?? -1)%")
        let m = Health.memoryUsed() ?? -1, d = Health.drive(); check(m > 5 && m <= 100, "memory \(m)%"); check(d.map { $0.used > 5 && $0.used <= 100 && $0.free > 0 } == true, "drive \(d?.used ?? -1)%")
        print("       graphics:", Health.graphics().map { "\($0)%" } ?? "not told by this machine")
        let j = #"{"SPBluetoothDataType":[{"controller_properties":{},"device_connected":[{"AirPods Pro":{"device_address":"AA:BB:CC:DD:EE:FF","device_batteryLevelLeft":"80%","device_batteryLevelRight":"75%","device_batteryLevelCase":"10%","device_minorType":"Headphones"}},{"MX Keys":{"device_address":"11:22:33:44:55:66","device_batteryLevelMain":"55%","device_minorType":"Keyboard"}}],"device_not_connected":[{"Old Mouse":{"device_address":"1"}}]}]}"#
        let g = Gadget.read(Data(j.utf8))
        check(g.map(\.name) == ["AirPods Pro", "MX Keys"] && g.map(\.battery) == [75, 55] && g.map(\.symbol) == ["airpodspro", "keyboard"], "finds what's connected by Bluetooth")
        check(!Edition.notch || Bundle.main.object(forInfoDictionaryKey: "NSBluetoothAlwaysUsageDescription") != nil, "can say why it needs Bluetooth")
    }

    private static func gliding() {
        let way = 300.0, all = Glide.takes(way); var last = 0.0, fine = true
        for i in 0...1000 { let x = Glide.gone(all * Double(i) / 1000, way); if x < last - 1e-9 || x > way + 1e-9 || x - last > 1 { fine = false }; last = x }
        check(fine && Glide.gone(-1, way) == 0 && Glide.gone(all, way) == way, "long titles glide evenly")
    }

    /// Only on the build machine, with the permissions given: records its screen, and turns down a sound.
    /// The whole way of signing in with Google, with a pretend Google and a pretend browser. Only the way back to the app is real.
    private static func google() {
        final class Pretend: URLProtocol {
            static var asked: [String] = [], unticked = false
            override class func canInit(with r: URLRequest) -> Bool { true }
            override class func canonicalRequest(for r: URLRequest) -> URLRequest { r }
            override func stopLoading() {}
            override func startLoading() {
                var body = request.httpBody ?? Data()
                if let s = request.httpBodyStream { s.open(); var b = [UInt8](repeating: 0, count: 4096); while case let n = s.read(&b, maxLength: 4096), n > 0 { body.append(contentsOf: b[..<n]) }; s.close() }
                let to = request.url!.absoluteString, words = String(decoding: body, as: UTF8.self); Pretend.asked.append(to + " " + words)
                var code = 200, back = "{}"
                if to == Google.tokens {
                    if words.contains("refresh_token=gone") { code = 400; back = #"{"error":"invalid_grant"}"# }
                    else { back = #"{"access_token":"pass","expires_in":3599,"refresh_token":"keep","scope":"\#(Pretend.unticked ? "openid" : "openid " + Google.scope)"}"# }
                } else if to.hasPrefix(Google.events) {
                    if request.value(forHTTPHeaderField: "Authorization") != "Bearer pass" { code = 401 }
                    back = """
                    {"items":[{"status":"confirmed","summary":"Plan","start":{"dateTime":"2026-12-24T14:00:00+01:00"},"end":{"dateTime":"2026-12-24T15:00:00+01:00"},"hangoutLink":"https://meet.google.com/abc-defg-hij"},
                    {"summary":"Whole day","start":{"date":"2026-12-24"},"end":{"date":"2026-12-25"}},{"status":"cancelled","summary":"Off","start":{"dateTime":"2026-12-24T14:00:00Z"},"end":{"dateTime":"2026-12-24T15:00:00Z"}},
                    {"summary":"No","start":{"dateTime":"2026-12-24T14:00:00Z"},"end":{"dateTime":"2026-12-24T15:00:00Z"},"attendees":[{"self":true,"responseStatus":"declined"}]}]}
                    """
                }
                client?.urlProtocol(self, didReceive: HTTPURLResponse(url: request.url!, statusCode: code, httpVersion: nil, headerFields: nil)!, cacheStoragePolicy: .notAllowed)
                client?.urlProtocol(self, didLoad: Data(back.utf8)); client?.urlProtocolDidFinishLoading(self)
            }
        }
        let conf = URLSessionConfiguration.ephemeral; conf.protocolClasses = [Pretend.self]
        let who = Google.Client.read(Data(#"{"installed":{"client_id":"1-a.apps.googleusercontent.com"}}"#.utf8))
        check(who == Google.Client(id: "1-a.apps.googleusercontent.com", secret: nil) && Google.Client.read(Data(#"{"web":{}}"#.utf8)) == nil, "reads Google's client")
        var page: URLComponents?, pages: [String] = []
        func item(_ n: String) -> String { page?.queryItems?.first { $0.name == n }?.value ?? "" }
        func get(_ q: String) { let u = URL(string: item("redirect_uri") + "/" + q)!; URLSession.shared.dataTask(with: u) { d, _, _ in DispatchQueue.main.async { pages.append(String(decoding: d ?? Data(), as: UTF8.self)) } }.resume() }
        func until(_ done: () -> Bool) { let end = Date().addingTimeInterval(8); while !done(), Date() < end { RunLoop.main.run(until: Date().addingTimeInterval(0.05)) } }
        let g = Google(who!, web: URLSession(configuration: conf)) { page = URLComponents(url: $0, resolvingAgainstBaseURL: false) }
        func sign(_ q: @escaping () -> [String]) -> Result<String, Google.Wrong>? {
            page = nil; pages = []; var r: Result<String, Google.Wrong>?
            g.signIn { r = $0 }
            until { page != nil }; let l = q(); for (i, x) in l.enumerated() { get(x); until { pages.count > i } }
            until { r != nil }; return r
        }
        let yes = sign { ["favicon.ico", "?code=evil&state=wrong", "?state=\(item("state"))&code=4%2Fabc"] }
        check(yes == .success("keep") && pages.count == 3 && pages[0].contains("Nothing here") && pages[1].contains("Nothing here") && pages[2].contains("Connected"), "signs in with Google, and only when the browser comes from its page")
        check(item("redirect_uri").hasPrefix("http://127.0.0.1:") && item("scope") == Google.scope && item("code_challenge_method") == "S256", "asks for nothing but to read the calendar")
        let sent = Pretend.asked.first ?? "", proof = sent.components(separatedBy: "code_verifier=").last?.components(separatedBy: "&").first ?? ""
        check(Pretend.asked.count == 1 && sent.contains("code=4%2Fabc") && Data(SHA256.hash(data: Data(proof.utf8))).urlSafe == item("code_challenge") && !sent.contains("client_secret"), "proves that it's the same app")
        check(sign { ["?error=access_denied&state=\(item("state"))"] } == .failure(.says("Google Calendar wasn't connected")), "takes no for an answer")
        Pretend.unticked = true
        check(sign { ["?code=a&state=\(item("state"))"] } == .failure(.says("Tick the calendar on Google's page")), "says when the calendar was left out"); Pretend.unticked = false
        func meets(_ k: String) -> Result<[Meeting], Google.Wrong>? {
            var r: Result<[Meeting], Google.Wrong>?
            let fresh = Google(who!, web: URLSession(configuration: conf)) { _ in }
            Task { @MainActor in do { r = .success(try await fresh.meetings(k, ISO8601DateFormatter().date(from: "2026-12-24T09:00:00Z")!)) } catch { r = .failure(error as? Google.Wrong ?? .says("\(error)")) } }
            until { r != nil }; return r
        }
        let m = try? meets("keep")?.get()
        check(m?.map(\.title) == ["Plan"] && m?.first?.start == ISO8601DateFormatter().date(from: "2026-12-24T13:00:00Z") && m?.first?.link?.host == "meet.google.com", "reads the meetings from Google")
        check(meets("gone") == .failure(.signedOut), "notices when Google signed out")
    }
    private static func tools() -> Int32 {
        guard let out = ProcessInfo.processInfo.environment["TEST_OUT"] else { return 2 }
        func wait(_ s: Double) { RunLoop.main.run(until: Date().addingTimeInterval(s)) }
        _ = NSApplication.shared; NSApp.setActivationPolicy(.accessory); NSApp.finishLaunching()
        check(Permission.screen, "may look at the screen"); print("       sound:", Permission.sound)
        let r = Recorder(), film = URL(fileURLWithPath: out + "/film.mp4"); var ended: (URL?, String?)?
        try? FileManager.default.removeItem(at: film)
        r.onEnd = { ended = ($0, $1) }
        // Something red that must not be in the film, because it belongs to this app, and a clock that moves.
        let w = NSWindow(contentRect: NSRect(x: 300, y: 300, width: 300, height: 200), styleMask: .borderless, backing: .buffered, defer: false)
        w.backgroundColor = .red; w.level = .floating; w.orderFrontRegardless()
        MainActor.assumeIsolated { r.start(display: nil, sound: true, to: film) }
        for _ in 0..<60 where r.state != .on && ended == nil { wait(0.25) }
        check(r.state == .on, "the recording runs")
        wait(4)
        Shots.capture(out + "/while-recording.png")
        MainActor.assumeIsolated { r.stop() }
        for _ in 0..<60 where ended == nil { wait(0.25) }
        check(ended?.0 != nil, "the film is saved \(ended?.1 ?? "")")
        let a = AVURLAsset(url: film), g = AVAssetImageGenerator(asset: a); var done = false
        Task {
            let s = (try? await a.load(.duration).seconds) ?? 0, v = (try? await a.loadTracks(withMediaType: .video).first?.load(.timeRange).duration.seconds) ?? 0, k = (try? await a.loadTracks(withMediaType: .audio).count) ?? 0
            check(s > 3.5 && s < 9 && v > 3.5 && k == 1, String(format: "it's %.1f s long, %.1f s of picture, %d sound", s, v, k))
            if let i = try? await g.image(at: CMTime(value: 1, timescale: 1)).image {
                try? NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: out + "/film.png"))
                let c = NSBitmapImageRep(cgImage: i).colorAt(x: Int(450 * Double(i.width) / Double(NSScreen.screens[0].frame.width)), y: i.height - Int(400 * Double(i.height) / Double(NSScreen.screens[0].frame.height)))
                check(c.map { !($0.redComponent > 0.8 && $0.greenComponent < 0.2) } ?? false, "this app isn't in the film")
            } else { check(false, "the film has a picture") }
            done = true
        }
        for _ in 0..<80 where !done { wait(0.25) }
        w.orderOut(nil)

        guard #available(macOS 14.4, *) else { return bad == 0 ? 0 : 1 }
        let speaker: AudioObjectID = Sound.get(Sound.system, kAudioHardwarePropertyDefaultOutputDevice, 0) ?? 0
        guard speaker != 0 else { print("       this machine has no sound"); return bad == 0 ? 0 : 1 }
        print("       speaker:", Sound.text(speaker, kAudioObjectPropertyName) ?? "?")
        let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/bin/afplay"); p.arguments = [out + "/tone.wav"]
        try? p.run(); wait(1)
        let o = Sound.list(Sound.system, kAudioHardwarePropertyProcessObjectList).filter { Sound.get($0, kAudioProcessPropertyPID, pid_t(-1)) == p.processIdentifier }
        check(!o.isEmpty, "finds the process that plays")
        let t = Tap(o, speaker: speaker, gain: 0.25)
        wait(2)
        check(t != nil && abs((t?.reached ?? 1) - 0.25) < 0.01, "takes its sound over, now at \(t?.reached ?? -1)")
        check((t?.loudest ?? 0) > 0.1, "and hears it: \(t?.loudest ?? -1)")
        p.terminate()
        return bad == 0 ? 0 : 1
    }

    /// Locks the build machine and types a wrong password. Its own password is unknown and can't be changed, so that
    /// the right one opens it can only be tried on a Mac of your own.
    private static func lock() -> Int32 {
        guard let out = ProcessInfo.processInfo.environment["TEST_OUT"] else { return 2 }
        func wait(_ s: Double) { RunLoop.main.run(until: Date().addingTimeInterval(s)) }
        _ = NSApplication.shared; NSApp.setActivationPolicy(.accessory); NSApp.finishLaunching()
        check(Typist.allowed, "may type")
        let n = NotchController()
        n.start(); n.state.place = Place(width: 187, height: 32, real: true)
        wait(1)
        check(Private.lockScreen(), "locks")
        for _ in 0..<20 where !Typist.isLocked { wait(0.25) }
        check(Typist.isLocked, "macOS says it's locked")
        wait(2)
        for (i, l) in [Unlocker.Look.looking, .checking, .no("Face not recognised"), .yes].enumerated() { n.show(l); wait(0.8); Shots.capture("\(out)/lock-\(i).png") }
        check(Typist.type(Data("x wrong".utf8)) == .typed, "types a wrong password"); wait(3)
        check(Typist.isLocked, "stays locked with a wrong password")
        Shots.capture("\(out)/lock-wrong.png")
        n.show(.off); wait(1)
        Shots.capture("\(out)/lock-after.png")
        return bad == 0 ? 0 : 1
    }
}

/// Puts every screen up in turn and takes a picture of it, with --shots and a folder.
enum Shots {
    /// The notch on Macs of different sizes, with the camera drawn over it where it really is.
    private static func cameras(_ out: String, _ s: NotchState) {
        MainActor.assumeIsolated {
            let was = (s.place, s.isOpen, s.style)
            Alive.flat = true; defer { Alive.flat = false }
            s.style = Style(); s.pop = nil; s.mark = nil
            for (m, w) in [(0, 1470), (0, 1024), (1, 1710), (2, 1512), (3, 1728), (4, 1512)] as [(Int, CGFloat)] {
                let mac = SelfTest.macs[m], k = w / mac.dots, cut = CGSize(width: mac.cut.width * k, height: mac.cut.height * k)
                s.place = SelfTest.place(m, w)
                @MainActor func save(_ name: String) {
                    let r = ImageRenderer(content: ZStack(alignment: .top) {
                        LinearGradient(colors: [.teal, .indigo], startPoint: .top, endPoint: .bottom)
                        NotchView(state: s, music: s.music, battery: s.battery, timer: s.timer, recorder: s.recorder, monitor: s.monitor)
                        if s.place.pill { Capsule().fill(Color(white: 0.32)).frame(width: cut.width, height: cut.height - 12).padding(.top, 6) }
                        else { UnevenRoundedRectangle(bottomLeadingRadius: 8, bottomTrailingRadius: 8).fill(Color(white: 0.32)).frame(width: cut.width, height: cut.height) }
                    }.frame(width: 860, height: 250))
                    r.scale = 2
                    if let i = r.cgImage { try? NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(out)/camera-\(m)-\(Int(w))-\(name).png")) }
                }
                s.isOpen = false; s.music.track = nil; save("closed")
                s.music.track = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 91); s.timer.start(600); save("music")
                s.music.track = nil; s.timer.stop(); s.isOpen = true; s.page = .home; s.named = .controls; save("open")
                s.named = .calendar; s.recorder.since = Date().addingTimeInterval(-72); s.recorder.state = .on; save("taping"); s.recorder.state = .no; s.named = nil
            }
            (s.place, s.isOpen, s.style) = was
        }
    }
    static func capture(_ path: String) {
        let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture"); p.arguments = ["-x", path]
        try? p.run(); p.waitUntilExit()
    }

    private static func claude(_ s: NotchState, _ cover: NSImage, _ shot: (String, () -> Void) -> Void) {
        let g = s.agents, now = Date(), hour = 3600.0
        func one(_ d: AgentSession.Doing, _ p: String, _ l: String, _ ago: Double = 5, _ who: String = "Claude") -> AgentSession { AgentSession(id: p, project: p, doing: d, line: l, at: now.addingTimeInterval(-ago), agent: who) }
        let limits = [Limits(hours: 34, hoursReset: now.addingTimeInterval(2 * hour), week: 61, weekReset: now.addingTimeInterval(70 * hour)), Limits(agent: "Codex", hours: 12, hoursReset: now.addingTimeInterval(4 * hour), week: 95, weekReset: now.addingTimeInterval(90 * hour))]
        let busy = one(.working, "shop", "Running npm test")
        shot("40-light-working") { g.pretend([busy], []) }
        shot("41-light-music") { s.music.track = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 91); s.music.cover = cover }
        shot("41-light-music-asking") { g.pretend([one(.asking, "shop", "Has a question for you")], []) }
        shot("41-light-music-timer") { s.timer.start(600) }
        s.timer.stop()
        s.music.track = nil
        shot("42-light-done") { g.pretend([one(.done, "shop", "Done")], []) }
        shot("43-light-asking") { g.pretend([one(.asking, "shop", "Has a question for you")], []) }
        shot("44-light-failed") { g.pretend([one(.failed, "shop", "Reached the limit of the plan")], []); s.style.closed = 1 }
        s.style.closed = 0
        shot("45-pop-done") { g.pretend([one(.done, "my-long-project-name", "Done")], []); g.news(one(.done, "my-long-project-name", "")) }
        shot("46-pop-asking") { s.pop = nil; s.told = nil; g.pretend([one(.asking, "shop", "Has a question for you")], []); g.news(one(.asking, "shop", "")) }
        s.pop = nil; s.told = nil
        shot("47-offer") { g.pretend([], [], claude: false); s.page = .claude; s.isOpen = true }
        shot("48-quiet") { g.pretend([], []) }
        let done = one(.done, "face-unlock", "The tests pass now. The timer was started twice, once by the page and once by the menu, so it ran out too early. I removed the second one and added a test that would have found it.", 400)
        shot("49-list") { g.pretend([busy, one(.asking, "website", "Has a question for you", 90), done, one(.done, "x", "", 900, "Codex")], limits) }
        shot("50-reading") { g.reading = done }
        g.reading = nil
        shot("51-request") { g.pretend([busy], [], AgentAsk(session: "1", project: "shop", what: "wants to run a command", detail: "npm install --save-dev typescript\ngit commit -am \"Add types\"")) }
        shot("52-request-long") { g.pretend([busy], [], AgentAsk(session: "1", project: "shop", what: "wants to run a command", detail: (1...14).map { "echo step \($0) of a long script that goes on and on" }.joined(separator: "\n"))) }
        shot("53-ask-no-key") { g.pretend([], []); s.page = .ask; s.ask.pretend(key: false) }
        shot("54-ask") { s.ask.pretend(key: true) }
        shot("55-ask-busy") { s.ask.pretend(key: true, "Why is the sky blue?", busy: true) }
        shot("56-ask-answer") { s.ask.pretend(key: true, "Why is the sky blue?", "Sunlight is a mix of all colors. Air molecules scatter short wavelengths, such as blue, far more than long ones, such as red. So blue light reaches your eyes from every part of the sky.\n\nAt sunset the light travels through much more air. Most of the blue is scattered away on the way, and the reds and oranges are left.") }
        shot("57-ask-trouble") { s.ask.pretend(key: true, "Why is the sky blue?", "", "The API key isn't right. Paste it again in the settings") }
        shot("58-no-notch-light") { s.isOpen = false; s.page = .home; s.place = Place(width: 60, height: 24, real: false); g.pretend([busy], []) }
        g.pretend([], [], claude: false); s.ask.pretend(key: false)
    }

    /// What came with version 1.4.
    private static func new14(_ s: NotchState, _ cover: NSImage, _ real: Place, _ shot: (String, () -> Void) -> Void) {
        let now = Date(), plain = s.style, bar = Place(width: 60, height: 24, real: false), song = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 91)
        let meets = [Meeting(title: "Design review", start: now.addingTimeInterval(720), end: now.addingTimeInterval(2520), link: URL(string: "https://meet.google.com/x")), Meeting(title: "Lunch with Sam", start: now.addingTimeInterval(9000), end: now.addingTimeInterval(12_600), link: nil), Meeting(title: "Dentist", start: now.addingTimeInterval(90_000), end: now.addingTimeInterval(93_600), link: nil)]
        func app(_ n: String, _ p: String) -> Found { Found(kind: .app, name: n, more: "App", open: p) }
        Agenda.shared.pretend([]); s.monitor.pretend(Health(cpu: 23, gpu: 8, memory: 61, disk: 47, free: 212_000_000_000), [])
        s.page = .home; s.isOpen = true
        shot("80-home-cards") { s.controls.pretend(wifi: true) }
        shot("80b-home-cards-busy") { Agenda.shared.pretend(meets); s.reminders.pretend([Reminder(text: "Call home", at: now.addingTimeInterval(3000))]) }
        shot("81-controls") { s.page = .controls }
        shot("81b-dark") { s.controls.dark = true }
        shot("81c-light") { s.controls.dark = false }
        shot("82-mirror") { s.mirror.pretend(.refused); s.page = .mirror }
        shot("83-search-empty") { s.search.pretend("", []); s.page = .search }
        shot("84-search") { s.search.pretend("no", [app("Notes", "/System/Applications/Notes.app"), app("Notification Test", "/System/Applications/Utilities/Terminal.app"), Finder.file("/etc/hosts"), Found(kind: .ask, name: "no", more: "Ask Claude", open: "ask")]) }
        shot("85-search-sum") { s.search.pretend("12*(3+4.5)", [Found(kind: .sum, name: "90", more: "Copy", open: "90")]) }
        s.search.pretend("", [])
        shot("86-calendar") { s.page = .calendar }
        print(NSApp.keyWindow == nil ? "ok     leaving the search gives the keyboard back" : "FAIL   the notch keeps the keyboard")
        shot("86b-search-closing") { s.page = .search; RunLoop.main.run(until: Date().addingTimeInterval(0.8)); s.isOpen = false }
        s.page = .calendar; s.isOpen = true; RunLoop.main.run(until: Date().addingTimeInterval(0.5))
        shot("87-calendar-empty") { Agenda.shared.pretend([]) }
        shot("87b-calendar-google") { s.errand = .calendar }
        s.errand = nil
        let pretend = Google(Google.Client(id: "x.apps.googleusercontent.com", secret: nil))
        shot("87c-google-offer") { Agenda.shared.pretend(pretend, .off, address: false) }
        shot("87d-google-waiting") { Agenda.shared.pretend(pretend, .waiting, address: false) }
        shot("87e-google-on") { Agenda.shared.pretend(pretend, .on, address: false) }
        shot("87f-google-again") { Agenda.shared.pretend(pretend, .again, address: false) }
        Agenda.shared.pretend(nil, .off, address: true)
        s.note.load()
        shot("88-note") { s.page = .note; s.note.text = "Things for Thursday\n- Bread\n- Call the bank" }
        s.note.text = ""
        shot("89-timer") { s.page = .timer; s.timerPart = 0 }
        shot("90-stopwatch") { s.timerPart = 1; s.lapse.toggle(now.addingTimeInterval(-83)); s.lapse.round(now.addingTimeInterval(-40)); s.lapse.round(now.addingTimeInterval(-12)) }
        shot("91-reminders") { s.timerPart = 2 }
        shot("92-reminders-empty") { s.reminders.pretend([]) }
        s.lapse.reset(); s.timerPart = 0
        s.page = .home; s.music.track = song; s.music.cover = cover; s.music.tint = .orange; RunLoop.main.run(until: Date().addingTimeInterval(0.3))
        shot("93-lyrics") { Prefs.lyrics = true; Lyrics.shared.pretend([Sung(at: 80, words: "First made-up line of this song"), Sung(at: 90, words: "This is the line that is sung now"), Sung(at: 190, words: "And then comes the next one")]) }
        Prefs.lyrics = false; Lyrics.shared.pretend(nil)
        let four = [URL(fileURLWithPath: "/a.png")]
        shot("94-drop") { s.page = .shelf; s.choices = Converter.choices(four, tools: true); s.over = 2; s.dropping = true }
        s.dropping = false
        // Closed
        s.page = .home; s.isOpen = false
        shot("95-music-first") {}
        shot("95b-keep-time") { s.style.keepTime = true }
        s.style.keepTime = false
        shot("95c-bubble-timer") { s.timer.start(1500) }
        shot("95d-no-notch") { s.place = bar }
        shot("95e-island") { s.style.shape = 1 }
        shot("95f-island-left") { s.style.spot = 1 }
        s.style = plain; s.place = real; s.timer.stop()
        shot("95g-mic") { s.watch.pretend(mic: true, camera: false, loading: nil) }
        s.music.track = nil
        shot("96-mic") {}
        // The places, without a camera and with one.
        for (n, p) in [("plain", bar), ("camera", real)] {
            shot("97-\(n)-dot") { s.place = p; s.watch.pretend(mic: true, camera: false, loading: nil); (s.style.left, s.style.middle, s.style.right) = (0, 0, 0) }
            shot("97-\(n)-dot-battery") { s.style.right = 3 }
            shot("97-\(n)-dot-date") { (s.style.left, s.style.middle, s.style.right) = (1, 2, 2) }
            shot("97-\(n)-same") { s.watch.pretend(mic: false, camera: false, loading: nil); (s.style.left, s.style.middle, s.style.right) = (2, 3, 3) }
            shot("97-\(n)-three") { (s.style.left, s.style.middle, s.style.right) = (2, 1, 3) }
            shot("97-\(n)-one") { (s.style.left, s.style.middle, s.style.right) = (0, 1, 0) }
            shot("97-\(n)-song-new") { s.music.track = song }
            shot("97-\(n)-song") { s.pop = nil }
            shot("97-\(n)-song-long-new") { s.music.track = Track(title: "With The Engine Running All Night Long", artist: "Nora Lind", app: "", playing: true, length: 243, at: 91) }
            shot("97-\(n)-song-long") { s.pop = nil }
            shot("97-\(n)-song-mic") { s.watch.pretend(mic: true, camera: false, loading: nil) }
            s.watch.pretend(mic: false, camera: false, loading: nil); s.music.track = nil
        }
        Weather.shared.pretend(Spot(lat: 52.5, lon: 13.4, name: "Berlin", zone: nil), Forecast(degrees: 12, sky: Sky(code: 2), feels: 10, humidity: 70, wind: 14, hours: [], days: []))
        shot("97-plain-colour") { s.place = bar; s.style.clockColour = true; s.style.accent = 5; (s.style.left, s.style.middle, s.style.right) = (8, 3, 4) }
        shot("97-camera-colour") { s.place = real }
        Weather.shared.pretend(nil, nil); s.style = plain; s.place = real
        shot("96b-loading") { s.watch.pretend(mic: false, camera: false, loading: 0.42) }
        s.watch.pretend(mic: false, camera: false, loading: nil)
        shot("96c-stopwatch") { s.lapse.toggle(now.addingTimeInterval(-83)) }
        s.lapse.reset()
        shot("96d-meeting") { Agenda.shared.pretend(meets); s.style.right = 7; s.style.left = 4 }
        shot("96e-headphones") { s.style = plain; s.monitor.pretend(Health(), [Gadget(id: "1", name: "AirPods Pro", kind: "Headphones", battery: 75)]) }
        s.monitor.pretend(Health(cpu: 23, gpu: 8, memory: 61, disk: 47, free: 212_000_000_000), []); Agenda.shared.pretend([])
        shot("97-volume") { s.pop = Pop(symbol: "speaker.wave.2.fill", left: "Volume", kind: .level(0.6)) }
        shot("97b-caps") { s.pop = Pop(symbol: "capslock.fill", left: "Caps Lock", right: "On") }
        shot("97c-notice") { s.pop = Pop(symbol: "bell.fill", left: "Anna", right: "Lunch at noon?", kind: .card, picture: NSWorkspace.shared.icon(forFile: "/System/Applications/Mail.app"), from: "Mail", light: IconTint.of(NSWorkspace.shared.icon(forFile: "/System/Applications/Mail.app"), key: "x")) }
        shot("97c-notice-long") { s.pop = Pop(symbol: "bell.fill", left: "Anna and four others", right: "The train leaves at 9:40, so let's meet at the station at half past", kind: .card, picture: NSWorkspace.shared.icon(forFile: "/System/Applications/Messages.app"), from: "Messages", light: IconTint.of(NSWorkspace.shared.icon(forFile: "/System/Applications/Messages.app"), key: "m")) }
        shot("97c-mail") { s.pop = Mail.card(.gmail, from: "Maya Chen", subject: "Friday's shoot moved to 4 PM", told: true) }
        shot("97c-mail-hidden") { s.pop = Mail.card(.gmail, from: "Maya Chen", subject: "Friday's shoot moved to 4 PM", told: false) }
        shot("97d-rain") { s.pop = Pop(symbol: "cloud.rain.fill", left: "Rain is on its way", right: "Around 16:00 in Berlin", kind: .card, page: .weather) }
        shot("97d-meeting") { s.pop = Pop(symbol: "calendar", left: "Design review", right: "Starts in 5 min. Point here to join", kind: .card, page: .calendar) }
        shot("97e-card-no-notch") { s.place = bar }
        s.pop = nil; s.place = real
        shot("97f-saved") { s.did("Paste with Command V", says: true) }
        s.pop = nil; s.mark = nil
        shot("98-font-pixel") { s.style.font = Letters.names.count - 1; s.isOpen = true; s.page = .home }
        shot("98b-font-digital") { s.style.font = Letters.names.count - 2 }
        shot("98c-large") { s.style = plain; s.style.size = 150; s.page = .controls }
        s.style = plain
        // For the page at GitHub
        shot("gh-home") { s.page = .home; s.music.track = song; s.music.cover = cover }
        shot("gh-controls") { s.page = .controls; s.monitor.pretend(Health(cpu: 23, gpu: 8, memory: 61, disk: 47, free: 212_000_000_000), [Gadget(id: "1", name: "AirPods Pro", kind: "Headphones", battery: 75), Gadget(id: "2", name: "MX Keys", kind: "Keyboard", battery: 55)]) }
        s.music.track = nil; s.monitor.pretend(Health(cpu: 23, gpu: nil, memory: 61, disk: 45), [])
    }

    static func start() {
        let a = CommandLine.arguments, out = a[a.firstIndex(of: "--shots")! + 1], photo = a.count > a.firstIndex(of: "--shots")! + 2 ? a[a.firstIndex(of: "--shots")! + 2] : ""
        func wait(_ s: Double) { RunLoop.main.run(until: Date().addingTimeInterval(s)) }
        NSApp.setActivationPolicy(.accessory); NSApp.finishLaunching()
        // Something to see the black shapes against.
        let screen = NSScreen.screens[0], back = NSWindow(contentRect: screen.frame, styleMask: .borderless, backing: .buffered, defer: false)
        back.contentView = NSHostingView(rootView: LinearGradient(colors: [.teal, .indigo], startPoint: .top, endPoint: .bottom).ignoresSafeArea())
        back.setFrame(screen.frame, display: true); back.orderFrontRegardless()
        let n = NotchController(), s = n.state
        n.start(); wait(0.5)
        s.music.stop(); s.music.track = nil
        let real = Place(width: 187, height: 32, real: true)
        s.battery.power = Power(percent: 82, charging: false, plugged: false, minutes: 312)
        s.controls.volume = 0.6; s.controls.brightness = 0.7; s.controls.micMuted = false
        let start = Calendar.current.startOfDay(for: Date()), codes = [3, 61, 61, 2, 0, 0, 1, 45, 71]
        var hours: [Forecast.Hour] = [], days: [Forecast.Day] = []
        for i in 1...9 { hours.append(Forecast.Hour(at: Date().addingTimeInterval(Double(i) * 3600), degrees: Double(12 - i), sky: Sky(code: codes[i - 1], day: (7..<18).contains(Calendar.current.component(.hour, from: Date().addingTimeInterval(Double(i) * 3600)))), rain: 20)) }
        for i in 0..<5 { days.append(Forecast.Day(at: start.addingTimeInterval(Double(i) * 86_400 + 3600), low: Double(3 - i), high: Double(13 - i), sky: Sky(code: codes[i]))) }
        let sample = Forecast(degrees: 12, sky: Sky(code: 2), feels: 10, humidity: 70, wind: 14, hours: hours, days: days)
        let berlin = Spot(lat: 52.5, lon: 13.4, name: "Berlin", zone: nil), weather = Weather.shared
        weather.fahrenheit = false; weather.pretend(nil, nil)
        s.monitor.pretend(Health(cpu: 23, gpu: 8, memory: 61, disk: 47, free: 212_000_000_000), [])
        func shot(_ name: String, _ change: () -> Void) {
            let end = Date().addingTimeInterval(1); var last = Date(), took = 0.0
            withAnimation(.open) { change() }
            while last < end || took > 0.25 && last < end.addingTimeInterval(took) { RunLoop.main.run(mode: .default, before: Date().addingTimeInterval(0.01)); took = max(took, Date().timeIntervalSince(last)); last = Date() }
            if took > 0.25 { print(String(format: "slow   %@ took %.2f s to draw", name, took)) }
            capture("\(out)/\(name).png")
        }
        shot("01-closed-plain") {}
        shot("02-closed") { s.place = real }
        shot("03-charging") { s.pop = Pop(symbol: "bolt.fill", left: "Charging", right: "82%", tint: .green) }
        shot("04-home") { s.pop = nil; s.isOpen = true }
        let few = a.contains("--few")
        if few { shot("few-controls") { s.page = .controls } }
        if few { shot("few-weather") { s.page = .weather; weather.pretend(berlin, sample) }; weather.pretend(nil, nil) }
        if !few {
        let cover = NSImage(size: NSSize(width: 200, height: 200), flipped: false) { r in
            NSGradient(starting: .systemOrange, ending: .systemPurple)!.draw(in: r, angle: -60); NSColor.white.withAlphaComponent(0.8).setFill(); NSBezierPath(ovalIn: NSRect(x: 90, y: 90, width: 76, height: 76)).fill(); return true }
        shot("05-music") { s.music.track = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 91); s.music.cover = cover; s.music.tint = .orange }
        shot("06-controls") { s.page = .controls; s.controls.volume = 0.6; s.controls.brightness = 0.7; s.controls.awake = true }
        shot("06b-mark") { s.did("Dark mode is on") }
        shot("06d-mark-long") { s.did("Weather for San Francisco, California", says: true) }
        shot("06e-mark-longer") { s.did("Weather for Llanfairpwllgwyngyll, Isle of Anglesey, Wales, United Kingdom", says: true) }
        shot("06f-long-closed") { s.mark = nil; s.isOpen = false; s.did("Weather for San Francisco, California", says: true) }
        shot("06g-long-card") { s.show(Pop(symbol: "calendar", left: "Copy the \u{201C}Secret address in iCal format\u{201D}", right: "Click your calendar at the left, then scroll to the bottom. FaceNotch adds it by itself.", kind: .card, pressing: true)) }
        shot("06h-middle") { s.pop = nil; s.did("Bluetooth is off") }
        shot("06i-plain-long") { s.pop = nil; s.place = Place(width: 60, height: 26, real: false); s.did("Weather for San Francisco, California", says: true) }
        shot("06j-plain-middle") { s.pop = nil; s.did("Mic is off") }
        shot("06k-plain-mark") { s.pop = nil; s.isOpen = true; s.did("Weather for San Francisco, California", says: true) }
        shot("06l-plain-closed") { s.mark = nil; s.isOpen = false }
        shot("06m-plain-face") { s.locked = true; s.look = .looking }
        shot("06n-plain-yes") { s.look = .yes }
        shot("06o-plain-no") { s.look = .no("Face not recognised") }
        shot("06p-back") { s.locked = false; s.look = .off; s.place = real; s.isOpen = true; s.page = .controls }
        shot("06c-mark-wrong") { s.did("Couldn't read that", bad: true) }
        s.mark = nil
        shot("60-gadgets") { s.monitor.pretend(Health(cpu: 23, gpu: 8, memory: 61, disk: 47, free: 212_000_000_000), [Gadget(id: "1", name: "AirPods Pro", kind: "Headphones", battery: 75), Gadget(id: "2", name: "MX Keys", kind: "Keyboard", battery: nil, leaving: true)]) }
        shot("61-tab-name") { s.named = .weather }
        shot("62-tab-name-first") { s.named = .home }
        shot("63-tab-name-last") { s.named = .timer }
        s.named = nil
        shot("64-weather-nowhere") { s.page = .weather }
        shot("64b-weather-nowhere") {}
        shot("65-weather") { weather.pretend(berlin, sample) }
        shot("65b-controls") { s.page = .controls }
        shot("65c-weather-again") { s.page = .weather }
        shot("66-weather-trouble") { weather.pretend(berlin, nil, trouble: "The weather didn't come through") }
        let new = Release(version: "1.4", notes: ["Weather for the whole week", "Unlocks faster in the dark", "Calmer closed notch"], file: URL(string: Release.page)!, size: 1)
        shot("70-update") { Updates.shared.pretend(new); s.page = .update }
        shot("71-update-loading") { Updates.shared.pretend(new, part: 0.42) }
        shot("72-update-installing") { Updates.shared.pretend(new, part: 1) }
        shot("73-update-trouble") { Updates.shared.pretend(new, trouble: "The download didn't work") }
        shot("74-update-later") { Updates.shared.pretend(new); weather.pretend(berlin, sample); s.page = .home }
        shot("75-update-later-controls") { s.page = .controls }
        Updates.shared.pretend(nil)
        shot("67-home-weather-music") { weather.pretend(berlin, sample); s.page = .home }
        shot("68-home-weather") { s.music.track = nil }
        let plain = s.style
        shot("69-look-serif") { s.style.font = 2; s.style.accent = 3; s.style.clockColour = true; s.style.ground = 2; s.style.seconds = 1 }
        shot("70-look-controls") { s.page = .controls }
        shot("71-look-mono-large") { s.style = plain; s.style.font = 3; s.style.size = 125; s.style.accent = 5; s.style.corners = 40; s.style.through = 40 }
        shot("72-look-small") { s.style = plain; s.style.font = 1; s.style.size = 80; s.style.accent = 7; s.page = .home }
        shot("73-look-wide") { s.style = plain; s.style.font = 5 }
        shot("74-closed-weather") { s.style = plain; s.style.closedWeather = true; s.isOpen = false }
        shot("75-closed-wide") { s.style.font = 5; s.style.dateAs = 1; s.style.clockColour = true; s.style.accent = 4 }
        shot("76-closed-no-notch") { s.place = Place(width: 60, height: 24, real: false) }
        shot("77-closed-plays") { s.place = real; s.music.track = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 91) }
        let busy = AgentSession(id: "shop", project: "shop", doing: .working, line: "Running npm test", at: Date())
        shot("78-closed-all") { s.style = plain; s.style.closedWeather = true; s.timer.start(1500); Agents.shared.pretend([busy], []) }
        shot("79-closed-all-no-notch") { s.place = Place(width: 60, height: 24, real: false) }
        s.place = real; s.timer.stop(); Agents.shared.pretend([], [])
        weather.pretend(nil, nil); s.style = plain; s.pop = nil; s.isOpen = true; s.page = .controls
        s.monitor.pretend(Health(cpu: 23, gpu: nil, memory: 61, disk: 45), [])
        shot("06d-recording") { s.recorder.since = Date().addingTimeInterval(-72); s.recorder.state = .on }
        s.recorder.state = .no
        shot("06e-apps-empty") { s.page = .mixer }
        s.mixer.follow(false)
        shot("06f-apps") { s.mixer.apps = [AppVolume(id: "a", name: "Music", path: "/System/Applications/Music.app", level: 0.8, playing: true), AppVolume(id: "b", name: "Safari", path: "/Applications/Safari.app", level: 0.35, playing: true), AppVolume(id: "c", name: "FaceTime", path: "/System/Applications/FaceTime.app", muted: true), AppVolume(id: "d", name: "TV", path: "/System/Applications/TV.app")] }
        let friends = [Talker(id: "1", name: "Sam", talking: true), Talker(id: "2", name: "Kim", muted: true), Talker(id: "3", name: "Lee", muted: true, deaf: true), Talker(id: "4", name: "Ana")], call = DiscordCall.shared
        shot("07i-discord-closed") { s.page = .discord; call.pretend(here: false, found: true) }
        shot("07j-discord-row-closed") { s.page = .controls }
        shot("07l-discord") { s.page = .discord; call.pretend(here: true) }
        shot("07m-discord-steps") { call.pretend(here: true, step: .steps) }
        shot("07n-discord-trouble") { call.pretend(here: true, step: .steps, trouble: "That isn't your own app. Make one first") }
        shot("07o-discord-no-call") { call.pretend(here: true, linked: true, VoiceNow()) }
        shot("07p-discord-call") { call.pretend(here: true, linked: true, VoiceNow(muted: true, room: VoiceRoom(id: "1", name: "Study room", people: friends))) }
        shot("07q-discord-full") { call.pretend(here: true, linked: true, VoiceNow(room: VoiceRoom(id: "1", name: "Study room", people: friends + (5...12).map { Talker(id: "\($0)", name: "Friend \($0)") }))) }
        shot("07r-discord-controls") { s.page = .controls }
        shot("07s-call-home-connected") { s.page = .home; call.pretend(here: true, linked: true, VoiceNow(muted: true, room: VoiceRoom(id: "1", name: "Study room", people: friends))) }
        shot("07t-call-home") { call.pretend(here: true, talks: true) }
        shot("07u-call-bubble") { s.isOpen = false }
        s.isOpen = true
        call.pretend(here: false)
        SettingsWindow.offer(s)
        shot("06f-controls-again") { s.page = .controls }
        shot("06g-controls-edit") { s.editing = true }
        shot("06h-this-mac") { s.editing = false; s.page = .health }
        shot("06h-more") { s.page = .more }
        shot("06h-timer") { s.page = .timer }
        shot("06h-controls-music") { s.music.track = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 91); s.music.cover = cover; s.music.tint = .orange; s.page = .controls }
        shot("06h-home-music") { s.style.player = false; s.page = .home }
        shot("06h-home-player") { s.style.player = true }
        shot("06h-home-paused") { s.music.track?.playing = false }
        s.style.player = false; s.music.track = nil; Wallpaper.shared.drawNow()
        s.music.track = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "com.apple.Music", playing: true, length: 243, at: 91, shuffle: 3, again: 1)
        Played.shared.pretend(["Slow Rivers", "Glass Houses", "Night Bus", "Small Hours"].map { Heard(title: $0, artist: "The Made-Up Band", app: "") }, cover)
        shot("06m-music") { s.page = .music }
        shot("06m-music-lyrics") { Prefs.lyrics = true; Lyrics.shared.pretend([Sung(at: 80, words: "First made-up line of this song"), Sung(at: 90, words: "And here is the second one"), Sung(at: 99, words: "Then comes the third")]) }
        shot("06m-music-paused") { Prefs.lyrics = false; Lyrics.shared.pretend(nil); s.music.track?.playing = false }
        shot("06m-music-nothing") { s.music.track = nil }
        Played.shared.pretend([], nil); s.page = .home
        // Really on this desktop, and back again.
        let old = NSScreen.main.flatMap { NSWorkspace.shared.desktopImageURL(for: $0) }
        var took: Bool?
        shot("06m-real-desktop") { DeskKeeper.shared.change { $0.on = true; $0.size = 70; $0.y = 0.6 }; Wallpaper.shared.choose(Scenery.all[1]) { took = $0 == nil; print("chosen: \($0 ?? "ok")") }; wait(4) }
        let now = NSScreen.main.flatMap { NSWorkspace.shared.desktopImageURL(for: $0) }
        print("wallpaper took: \(took ?? false), is: \(now?.lastPathComponent ?? "-"), was: \(old?.path ?? "-")")
        shot("06n-real-moving") { DeskKeeper.shared.move(true) }
        // Nothing answers there, as without internet.
        let online = Wallpaper.web, dead = URLSessionConfiguration.ephemeral, before = Wallpaper.shared.name
        dead.connectionProxyDictionary = ["HTTPSEnable": 1, "HTTPSProxy": "127.0.0.1", "HTTPSPort": 9]
        shot("06n-real-offline") { Wallpaper.web = URLSession(configuration: dead); Wallpaper.shared.choose(Scenery.all[20]) { s.did($0 ?? "", bad: $0 != nil); print("offline: \($0 ?? "loaded"), kept: \(Wallpaper.shared.name == before)") }; wait(2) }
        Wallpaper.web = online
        shot("06o-real-back") { DeskKeeper.shared.change { $0 = Desk() }; print("the same came back: \(Wallpaper.shared.putBack())"); wait(3) }
        print("wallpaper is: \(NSScreen.main.flatMap { NSWorkspace.shared.desktopImageURL(for: $0) }?.path ?? "-")")
        DeskKeeper.shared.weather = "72° Clear"; DeskKeeper.shared.song = "Paper Boats"
        for (i, k) in Desk.kinds.enumerated() {
            var d = Desk(); d.kind = i
            let v = ZStack { if let c = Scenery.all[i * 9].small() { Image(decorative: c, scale: 1) }; DeskClock(desk: d, now: Date(timeIntervalSince1970: 1_766_693_400), hours: 1, above: i == 1 || i == 3 ? ["72\u{B0} Clear"] : [], below: i == 1 ? [] : i == 3 ? ["Paper Boats"] : ["72\u{B0} Clear", "Paper Boats"]) }.frame(width: 1440, height: 900)
            if let c = MainActor.assumeIsolated({ ImageRenderer(content: v).cgImage }) { try? NSBitmapImageRep(cgImage: c).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(out)/06l-clock-\(k.lowercased()).png")) }
        }
        Glide.always = true
        shot("06h-long-title") { s.page = .home; s.music.track = Track(title: "A Very Long Song Title That Never Fits In One Line (Extended Night Version)", artist: "Someone", app: "", playing: true, length: 243, at: 91) }
        wait(3.5); capture("\(out)/06i-gliding.png")
        s.music.track = nil
        new14(s, cover, real, shot)
        s.page = .home
        shot("07-copies-empty") { s.page = .copies }
        s.copies.add(.image(cover.tiffRepresentation!)); s.copies.add(.link("https://www.apple.com/mac")); s.copies.add(.text("Groceries: milk, bread, and something nice for Thursday evening"))
        shot("08-copies") {}
        shot("09-shelf-empty") { s.page = .shelf; s.shelf.files = [] }
        shot("10-shelf") { s.shelf.files = [URL(fileURLWithPath: "/System/Applications/Notes.app"), URL(fileURLWithPath: "/etc/hosts"), URL(fileURLWithPath: "/Applications")] }
        let some = FileManager.default.temporaryDirectory.appendingPathComponent("Trip.txt"); try? Data("Hello".utf8).write(to: some)
        shot("10b-phone") { s.shelf.files = [some, URL(fileURLWithPath: "/etc/hosts")]; Sender.shared.start(s.shelf.files); wait(0.5) }
        Sender.shared.stop()
        shot("11-timer") { s.page = .timer; s.shelf.files = [] }
        shot("12-timer-on") { s.timer.start(1500) }
        shot("13-closed-timer") { s.isOpen = false; s.page = .home; s.music.track = nil }
        shot("14-closed-music") { s.timer.stop(); s.music.track = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 91) }
        shot("14a-song") { s.show(Pop(left: "Paper Boats and a Long Rest of It", right: "The Made-Up Band", kind: .song), for: 9) }
        shot("14b-taping") { s.pop = nil; s.recorder.since = Date().addingTimeInterval(-72); s.recorder.state = .on }
        s.recorder.state = .no; s.music.track = nil
        shot("14c-done") { s.did("Text copied") }
        shot("14d-wrong") { s.pop = nil; s.did("No words there", bad: true) }
        shot("14e-color") { s.pop = nil; s.did("#FF9F0A copied", swatch: Color(red: 1, green: 0.62, blue: 0.04)) }
        shot("14f-no-notch") { s.pop = nil; s.place = Place(width: 60, height: 24, real: false) }
        shot("14g-no-notch-taping") { s.recorder.since = Date().addingTimeInterval(-72); s.recorder.state = .on }
        s.recorder.state = .no; s.place = real
        shot("15-looking") { s.music.track = nil; s.locked = true; s.look = .looking }
        for i in 0..<3 { wait(0.13); capture("\(out)/15\("abc".map { String($0) }[i])-looking.png") }
        withAnimation(.small) { s.look = .checking }
        for i in 1...4 { wait(0.12); capture("\(out)/16-checking-\(i).png") }
        withAnimation(.small) { s.look = .yes }
        for i in 1...9 { wait(0.02); capture("\(out)/18-yes-\(i).png") }
        withAnimation(.small) { s.look = .looking }; wait(0.6)
        withAnimation(.small) { s.look = .no("Face not recognised") }
        for i in 1...4 { wait(0.03); capture("\(out)/17-no-\(i).png") }
        shot("16-checking") { s.look = .checking }
        shot("17-no") { s.look = .no("Face not recognised") }
        shot("18-yes") { s.look = .yes }
        shot("19-paused") { s.look = .paused("Too many tries. Use your password") }
        withAnimation(.close) { s.locked = false; s.look = .off }; wait(0.6)
        claude(s, cover, shot)
        }
        withAnimation(.close) { s.locked = false; s.look = .off }

        let m = Setup(), plainStyle = Modes.shared.style
        let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 460, height: 712), styleMask: [.titled, .closable, .fullSizeContentView], backing: .buffered, defer: false)
        w.titlebarAppearsTransparent = true; w.titleVisibility = .hidden; w.backgroundColor = .black; w.appearance = NSAppearance(named: .darkAqua)
        /// The window keeps the size it's given. By itself NSHostingView would make it as high as the least the text in it asks for.
        func host() -> NSView { let v = NSHostingView(rootView: MainWindow(s: m)); v.sizingOptions = []; return v }
        w.contentView = host(); w.center()
        // Above the Dock, which would hide the lowest buttons on this small screen.
        w.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.dockWindow)) + 1)
        NSApp.activate(ignoringOtherApps: true); w.makeKeyAndOrderFront(nil)
        func step(_ name: String, _ st: Step, _ change: () -> Void = {}) { m.go(st); shot(name, change) }
        func low(_ name: String, _ by: CGFloat) {
            w.contentView = NSHostingView(rootView: MainPage(s: m).frame(width: 460, height: 2400).offset(y: -by).frame(width: 460, height: 712, alignment: .top).clipped().background { Plain() }.foregroundStyle(.white).environment(\.colorScheme, .dark).ignoresSafeArea())
            shot(name) {}
        }
        if !few { cameras(out, s) }
        if few { shot("few-closed") { s.isOpen = false } }
        if !Edition.face {
            step("few-welcome", .welcome); shot("few-welcome") {}
            step("few-main", .main)
            Prefs.ai = true; n.state.agents.pretend([], [], claude: false)
            w.orderOut(nil)
            shot("few-settings-ai") { SettingsWindow.shared.state = s; s.settings(Edition.chooses ? .ai : .notch) }
            shot("few-home-ai") { SettingsWindow.shared.close(); s.objectWillChange.send(); s.page = .home; s.isOpen = true }
            Prefs.ai = false; n.state.music.stop(); exit(0)
        }
        if few, !Edition.notch {
            let new = Release(version: "9.9", notes: ["Settings are now a page inside the notch", "Every button moves"], file: URL(string: "https://example.com")!, size: 1, sum: "")
            step("few-tour", .tour); Prefs.toured = true; step("few-news", .main) { m.updated = true }; m.updated = false
            step("few-main", .main); Updates.shared.pretend(new); step("few-update", .main); Updates.shared.pretend(nil)
            m.tell(note: "Password saved", false); wait(0.8); capture("\(out)/few-note.png"); exit(0)
        }
        if few { step("few-main", .main); w.orderOut(nil); shot("few-settings") { SettingsWindow.shared.state = s; s.settings(.pops) }; n.state.music.stop(); exit(0) }
        // Every screen at its own height, as in the app.
        m.resize = { w.setContentSize($0); w.center() }
        step("19-choose", .choose); step("20-welcome", .welcome); shot("20b-welcome-sees") { m.scene.skip(0.7) }; shot("20c-welcome-open") { m.scene.skip(1.4) }
        m.holds = true; m.needs = .camera; step("21-allow-camera", .allow); m.needs = .accessibility; step("21b-allow-accessibility", .allow)
        /// Somebody who doesn't exist, drawn by a computer, for the pictures on the website.
        func person(_ n: String) -> CGImage? { NSImage(contentsOfFile: "tools/person/\(n).png")?.cgImage(forProposedRect: nil, context: nil, hints: nil) }
        let me = person("front")
        let box = me.flatMap(Frame.init).flatMap { f in (try? Camera.sharedEngine()?.detect(f))?.first.map { CGRect(x: $0.box.minX / CGFloat(f.width), y: $0.box.minY / CGFloat(f.height), width: $0.box.width / CGFloat(f.width), height: $0.box.height / CGFloat(f.height)) } } ?? CGRect(x: 0.395, y: 0.33, width: 0.21, height: 0.35)
        /// As if the camera saw this face.
        func mirror() { m.scene.photo = me; m.scene.seen = box; m.scene.show(.camera, sun: 0) }
        step("22-face", .face) { mirror(); m.scene.photo = person("left"); m.scene.centre = 1; m.title = "Slowly turn your head"; m.scene.left = 0.6; m.scene.right = 0.15; m.scene.turn = -0.5 }
        shot("22b-other") { m.scene.photo = person("right"); m.title = "Now the other way"; m.hint = "Got that side"; m.scene.left = 1; m.scene.right = 0.55; m.scene.turn = 0.6 }
        shot("23-captured") { m.scene.photo = me; m.captured = true; m.title = "Got it"; m.hint = ""; m.scene.left = 1; m.scene.right = 1; m.scene.show(.done, sun: 0) }
        shot("site-captured") {}
        step("23b-test", .test) { m.captured = false; mirror(); m.scene.checking = true; m.title = "Look at the camera" }
        shot("23c-no") { m.title = "Face not recognised"; m.hint = "Let's try that again."; m.wrong = true; m.scene.checking = false; m.scene.shake() }
        shot("23d-you") { m.captured = true; m.wrong = false; m.title = "That's you"; m.hint = ""; m.scene.show(.done, sun: 1) }
        step("23e-name", .name); step("23f-look", .look); step("23g-inside", .inside)
        step("24-password", .password); shot("24b-wrong") { m.problem = "That isn't the password of this Mac" }
        m.holds = true; step("27-done", .done); shot("site-done") {}
        // The first setup as somebody sees it who wants to use their face, for the guide on the website.
        do {
            let was = (Prefs.face, Prefs.setUp); Prefs.face = true; Prefs.setUp = false; m.problem = nil
            step("site-welcome", .welcome); m.needs = .camera; step("site-camera", .allow); m.needs = .accessibility; step("site-accessibility", .allow); step("site-password", .password)
            (Prefs.face, Prefs.setUp) = was
        }
        // Away, or it would stand in front of the panel.
        w.orderOut(nil)
        panel(m, mirror: mirror, me: me, shot: shot)
        w.makeKeyAndOrderFront(nil); m.resize = { w.setContentSize($0); w.center() }
        var f = Templates(); f.name = "Face 1"
        Prefs.toured = true; step("28-main", .main) { m.faces = [f] }
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString), vault = Vault(service: "FaceNotch shots", folder: folder)
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true); try? vault.setFaces([])
        let list = Visitors(folder: folder.appendingPathComponent("visitors"), vault: vault)
        if let jpg = NSImage(contentsOfFile: photo)?.tiffRepresentation.flatMap({ NSBitmapImageRep(data: $0)?.representation(using: .jpeg, properties: [:]) }) { for h in [0.2, 5, 30, 100] { list.save(jpg, at: Date().addingTimeInterval(-h * 3600)) } }
        w.contentView = NSHostingView(rootView: VisitorsPage(s: m, list: list).frame(width: 460, height: 712).background { Plain() }.foregroundStyle(.white).environment(\.colorScheme, .dark).ignoresSafeArea())
        shot("29-visitors") {}
        vault.deleteAll()
        // The lower half of the settings, which doesn't fit on this small screen.
        AskState.shared.pretend(key: false); Agents.shared.pretend([], [])
        weather.pretend(berlin, sample)
        low("30-settings-low", 330)
        w.contentView = host()
        w.orderOut(nil)
        s.place = real; s.style = plainStyle; s.page = .home; s.isOpen = true
        shot("76b-strip") { s.isOpen = false; s.slim = true }
        shot("76c-strip-left") { s.style.spot = 1 }
        shot("76d-left") { s.slim = false }
        s.style.spot = 0; s.isOpen = false
        SettingsChecks.draw(s, shot)
        s.style = plainStyle; s.isOpen = true
        tabs(s, shot)
        wallpapers(s, shot)
        shot("36-news") { s.page = .news }
        if Edition.notch { Spoken.shared.pictures(s, shot) }
        let icon = NSImage(size: NSSize(width: 144, height: 144), flipped: false) { NSColor.white.setFill(); $0.fill(); return true }
        icon.lockFocus(); App.mark(144).draw(in: NSRect(x: 0, y: 0, width: 144, height: 144)); icon.unlockFocus()
        if let t = icon.tiffRepresentation, let b = NSBitmapImageRep(data: t) { try? b.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(out)/menu-icon.png")) }
        for (i, l) in Lesson.all(s.tabs).enumerated() where l.since >= "4.0" || i % 8 == 0 || i == 1 { shot("37-guide-\(i + 1)") { s.guide = Guide(lessons: Lesson.all(s.tabs), at: i, step: 1); s.page = l.page } }
        s.guide = nil; s.page = .home
        // Every place, beside a camera and without one.
        for (k, place) in [real, Place(width: 60, height: 24, real: false)].enumerated() {
            let tag = k == 0 ? "camera" : "plain"
            s.place = place
            for (i, side) in ["middle", "left", "right"].enumerated() {
                shot("38-\(tag)-\(side)") { s.isOpen = false; s.style.spot = i }
                shot("38-\(tag)-\(side)-music") { s.music.track = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 91); s.timer.start(600); s.agents.pretend([AgentSession(id: "a", project: "a", doing: .working, line: "", at: Date())], []) }
                shot("38-\(tag)-\(side)-open") { s.music.track = nil; s.timer.stop(); s.agents.pretend([], []); s.page = .home; s.isOpen = true }
            }
            s.isOpen = false; s.style.spot = 1; wait(1.2)
            // On its way from the left to the right. The pictures are taken beside it, so that it keeps moving.
            for (i, at) in [0.05, 0.12, 0.2, 0.3, 0.45].enumerated() {
                s.style.spot = 1; wait(1.2)
                withAnimation(.open) { s.style.spot = 2 }
                let path = "\(out)/39-\(tag)-flow-\(i).png"
                DispatchQueue.global().asyncAfter(deadline: .now() + at) { capture(path) }
                wait(1.2)
            }
        }
        s.style = plainStyle; s.isOpen = false; s.place = real
        // On its way in, and one that takes the place of another.
        for (tag, app) in [("in", "Mail"), ("next", "Calendar")] {
            for (i, at) in [0.02, 0.1, 0.2, 0.35, 0.55].enumerated() {
                let icon = NSWorkspace.shared.icon(forFile: "/System/Applications/\(app).app")
                s.pop = tag == "in" ? nil : Pop(left: "Ben", right: "See you at noon", kind: .card, picture: icon); wait(1.2)
                withAnimation(.open) { s.pop = Pop(left: "Anna", right: "Lunch at noon?", kind: .card, picture: icon, from: app, light: IconTint.of(icon, key: app)) }
                let path = "\(out)/97e-\(tag)-\(i).png"
                DispatchQueue.global().asyncAfter(deadline: .now() + at) { capture(path) }
                wait(1.2)
            }
        }
        s.pop = nil
        s.style = plainStyle
        if Edition.notch { WidgetChecks.pictures(out, s); MovingChecks.pictures(out) }
        MainActor.assumeIsolated { PermitsChecks.draw(out); if Edition.notch { DockChecks.shots(out); ListsChecks.pictures(out); MotionChecks.pictures(out) }; sign(out) }
        n.state.music.stop()
        exit(0)
    }
    /// The setup as it really comes out of the notch, screen by screen.
    private static func panel(_ m: Setup, mirror: () -> Void, me: CGImage?, shot: (String, () -> Void) -> Void) {
        m.problem = nil
        let p = SetupPanel(m)
        p.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.dockWindow)) + 1); p.makeKeyAndOrderFront(nil)
        m.resize = { p.fit($0) }
        func step(_ name: String, _ st: Step, _ change: () -> Void = {}) { m.go(st); change(); shot("new-setup-\(name)") {} }
        step("1-welcome", .welcome)
        m.needs = .camera; step("2-camera", .allow)
        step("3-scan", .face) { mirror(); m.title = "Slowly turn your head"; m.scene.left = 0.6; m.scene.right = 0.15 }
        shot("new-setup-4-scanned") { m.scene.photo = me; m.captured = true; m.title = "Got it"; m.scene.left = 1; m.scene.right = 1; m.scene.show(.done, sun: 0) }
        m.captured = false
        step("5-name", .name); step("6-password", .password); step("7-look", .look); step("8-inside", .inside); step("9-done", .done)
        p.orderOut(nil); p.contentView = nil; m.resize = { _ in }
    }
    /// Every tab of the notch, More, and each tool under it.
    private static func tabs(_ s: NotchState, _ shot: (String, () -> Void) -> Void) {
        let was = Gizmos.shared.current
        s.music.track = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 91)
        for p in s.tabs { shot("new-tab-\(p.rawValue)") { s.page = p } }
        shot("new-more") { s.page = .more }
        for g in Gizmo.allCases { shot("new-tool-\(g.rawValue)") { Gizmos.shared.current = g; s.page = .gizmo } }
        Gizmos.shared.current = was; s.music.track = nil; s.page = .home
    }
    /// The three parts of the page Wallpaper.
    private static func wallpapers(_ s: NotchState, _ shot: (String, () -> Void) -> Void) {
        let w = SettingsWindow.shared
        w.state = s
        for (i, name) in SettingsView.paperTabs.enumerated() { shot("new-wallpaper-\(name.lowercased())") { w.open(.wallpaper); w.model.papers = i } }
        w.model.papers = 0; w.close()
    }
    /// The lock in every state, on its way from one to the next: on a notch at the left, in a disc at the right.
    @MainActor private static func sign(_ out: String) {
        let order: [FaceSign.State] = [.looking, .checking, .yes, .no, .resting], times = [0.05, 0.15, 0.25, 0.35, 0.5, 0.8], side = 160
        let cg = CGContext(data: nil, width: times.count * 2 * side, height: order.count * side, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)
        for (half, tight) in [1, 0.8].enumerated() {
            let l = FaceSign(tight: tight)
            for (row, state) in order.enumerated() {
                l.state = state
                var at = 0.0
                for (n, t) in times.enumerated() {
                    while at < t { l.step(1 / 120, still: false); at += 1 / 120 }
                    let r = ImageRenderer(content: Canvas { g, z in l.draw(g, CGPoint(x: z.width / 2, y: z.height / 2), 1.6) }.frame(width: 160, height: 160)
                        .background { if half == 0 { Color.black } else { Color(white: 0.3).overlay(Circle().fill(.black).frame(width: 121.6, height: 121.6)) } })
                    if let i = r.cgImage { cg?.draw(i, in: CGRect(x: (half * times.count + n) * side, y: (order.count - 1 - row) * side, width: side, height: side)) }
                }
            }
        }
        if let i = cg?.makeImage() { try? NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(out)/sign.png")) }
    }
}

/// Draws the icon of the app, with --icon and a folder.
enum Icon {
    /// A tile of color, the notch from its top edge, and one white dot, on Apple's grid: 824 of 1024.
    struct Art: View {
        /// The dot's radius, in thousandths of the tile.
        var dot = 62.0
        private func glow(_ color: Int, _ x: Double, _ y: Double, _ wide: Double, _ high: Double) -> some View {
            Rectangle().fill(EllipticalGradient(stops: [.init(color: Surface.rgb(color), location: 0), .init(color: Surface.rgb(color).opacity(0), location: 1)], center: UnitPoint(x: x, y: y), startRadiusFraction: 0, endRadiusFraction: 0.65 * wide))
                .scaleEffect(x: 1, y: high / wide, anchor: UnitPoint(x: x, y: y))
        }
        var body: some View {
            let u = 0.824
            ZStack(alignment: .topLeading) {
                Rectangle().fill(LinearGradient(colors: [Surface.rgb(0x4AA3FF), Surface.rgb(0x3150D8)], startPoint: UnitPoint(x: 0.4, y: -0.07), endPoint: UnitPoint(x: 0.6, y: 1.07)))
                glow(0x8A5CF6, 0.95, 0.85, 0.9, 0.9)
                glow(0xFF8F6B, 0.15, 1, 0.9, 0.8)
                Eared(ears: 90 * u, corner: 190 * u).fill(.black).frame(width: 740 * u, height: 430 * u).offset(x: 130 * u)
                Circle().fill(.white).frame(width: 2 * dot * u, height: 2 * dot * u).offset(x: (500 - dot) * u, y: (215 - dot) * u)
            }.frame(width: 824, height: 824).clipShape(RoundedRectangle(cornerRadius: 0.225 * 824, style: .continuous)).frame(width: 1024, height: 1024)
        }
    }
    /// What's behind the app in the disk image. macOS doesn't know who made the app, so the way past that is on it,
    /// in the order it happens.
    struct Cover: View {
        private func step(_ n: Int, _ symbol: String, _ title: String, _ words: Text) -> some View {
            VStack(spacing: 0) {
                ZStack(alignment: .topTrailing) {
                    Image(systemName: symbol).font(.system(size: 26, weight: .medium)).foregroundStyle(Color(white: 0.12)).frame(width: 60, height: 34)
                    Text("\(n)").font(.system(size: 11, weight: .bold)).foregroundStyle(.white).frame(width: 19, height: 19).background(Circle().fill(Color(white: 0.12))).offset(x: 8, y: -5)
                }
                Text(title).font(.system(size: 14.5, weight: .bold)).foregroundStyle(Color(white: 0.08)).frame(height: 18).padding(.top, 8)
                words.font(.system(size: 12)).lineSpacing(2).multilineTextAlignment(.center).foregroundStyle(Color(white: 0.28)).fixedSize(horizontal: false, vertical: true).padding(.top, 5)
                Spacer(minLength: 0)
            }.padding(.horizontal, 10).padding(.top, 16).frame(width: 192, height: 156)
                .background(RoundedRectangle(cornerRadius: 16, style: .continuous).fill(.white)).shadow(color: .black.opacity(0.07), radius: 8, y: 2)
        }
        var body: some View {
            VStack(spacing: 0) {
                HStack(spacing: 9) {
                    Text("1").font(.system(size: 13, weight: .bold)).foregroundStyle(.white).frame(width: 24, height: 24).background(Circle().fill(Color(white: 0.12)))
                    Text("Drag FaceNotch into Applications").font(.system(size: 22, weight: .bold)).tracking(-0.4).foregroundStyle(Color(white: 0.08))
                }.frame(height: 28).padding(.top, 22)
                // The way the app has to go, between the two icons
                HStack(spacing: 7) {
                    ForEach(0..<4) { i in Image(systemName: "chevron.right").font(.system(size: 30, weight: .bold)).foregroundStyle(Color(white: 0.1).opacity([0.14, 0.32, 0.6, 1][i])) }
                }.frame(height: 175).offset(y: -10)
                Text("Then, the first time only").font(.system(size: 13, weight: .semibold)).foregroundStyle(Color(white: 0.36)).frame(height: 17)
                HStack(spacing: 10) {
                    step(2, "folder", "Open it", Text("Double-click **Applications**, then **FaceNotch**."))
                    step(3, "exclamationmark.shield", "Click Done", Text("macOS says it can't check the app. Don't move it to the Trash."))
                    step(4, "gearshape", "Open Anyway", Text("In **System Settings > Privacy & Security**, scroll down and click **Open Anyway**."))
                }.padding(.top, 10)
                Spacer(minLength: 0)
            }.frame(width: 640, height: 440).background(LinearGradient(colors: [Color(white: 0.98), Color(white: 0.91)], startPoint: .top, endPoint: .bottom)).environment(\.colorScheme, .light)
        }
    }
    @MainActor static func cover() {
        let a = CommandLine.arguments, out = a[a.firstIndex(of: "--cover")! + 1]
        for k in [1, 2] {
            let r = ImageRenderer(content: Cover()); r.scale = Double(k)
            guard let c = r.cgImage else { exit(1) }
            try? NSBitmapImageRep(cgImage: c).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(out)/cover\(k == 2 ? "@2x" : "").png"))
        }
        exit(0)
    }
    @MainActor static func write() {
        let a = CommandLine.arguments, out = a[a.firstIndex(of: "--icon")! + 1]
        for n in [16, 32, 128, 256, 512] {
            for k in [1, 2] {
                // The same drawing at every size, with a dot of 2 pixels at least.
                let dot = max(62, 1 / (0.824 * Double(n * k) / 1024))
                guard let art = ImageRenderer(content: Art(dot: dot)).cgImage else { exit(1) }
                let side = n * k, g = CGContext(data: nil, width: side, height: side, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
                g.interpolationQuality = .high
                g.draw(art, in: CGRect(x: 0, y: 0, width: side, height: side))
                try? NSBitmapImageRep(cgImage: g.makeImage()!).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(out)/icon_\(n)x\(n)\(k == 2 ? "@2x" : "").png"))
            }
        }
        exit(0)
    }
}
