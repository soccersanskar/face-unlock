import AppKit
import SwiftUI

/// How long things take, with --speed. Only for the build machine, to compare two versions on the same Mac.
enum Speed {
    private static func ms(_ go: () -> Void) -> Double { let a = DispatchTime.now().uptimeNanoseconds; go(); return Double(DispatchTime.now().uptimeNanoseconds - a) / 1e6 }
    private static func used(_ c: clockid_t) -> Double { Double(clock_gettime_nsec_np(c)) / 1e6 }
    private static func say(_ what: String, _ v: Double, _ unit: String = "ms") { print("speed  " + what.padding(toLength: 46, withPad: " ", startingAt: 0) + String(format: "%8.2f ", v) + unit) }
    private static var woke = 0.0, longest = 0.0

    /// Runs the main loop for a while. Says how long the main thread worked, and the longest it was busy in one go.
    private static func watch(_ seconds: Double, _ go: () -> Void) -> (work: Double, stuck: Double) {
        let was = used(CLOCK_THREAD_CPUTIME_ID)
        longest = 0; let first = ms(go); woke = used(CLOCK_UPTIME_RAW)
        RunLoop.main.run(until: Date().addingTimeInterval(seconds))
        return (used(CLOCK_THREAD_CPUTIME_ID) - was, max(first, longest))
    }

    static func start() {
        setvbuf(stdout, nil, _IOLBF, 0)
        NSApp.setActivationPolicy(.accessory); NSApp.finishLaunching()
        Glide.always = true
        let seen = CFRunLoopObserverCreateWithHandler(nil, CFRunLoopActivity([.afterWaiting, .beforeWaiting]).rawValue, true, 0) { _, a in
            let now = used(CLOCK_UPTIME_RAW)
            if a == .afterWaiting { woke = now } else { longest = max(longest, now - woke) }
        }
        CFRunLoopAddObserver(CFRunLoopGetMain(), seen, .commonModes)
        #if !NOTCHONLY
        engine(); vault()
        #endif
        var n: NotchController!
        say("notch: made and started", ms { n = NotchController(); n.start() })
        let s = n.state
        // The time the app has before someone points at it.
        _ = watch(5) {}
        s.music.stop(); s.music.track = nil
        s.battery.power = Power(percent: 82, charging: false, plugged: false, minutes: 312)
        s.controls.brightness = 0.7
        _ = watch(1) {}
        func open() { n.toggle(nil) }
        // Something for the profiler to look at.
        if let what = CommandLine.arguments.last, ["open", "tabs", "timer", "music"].contains(what) {
            let end = Date().addingTimeInterval(14)
            if what == "timer" || what == "music" { s.music.track = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 1) }
            if what == "timer" { s.timer.start(600) }
            if what == "tabs" { open() }
            var i = 0
            while Date() < end {
                if what == "open" { open(); _ = watch(0.6) {}; n.close(); _ = watch(0.6) {} } else if what == "tabs" { i += 1; s.go(s.tabs[i % s.tabs.count]); _ = watch(0.6) {} } else { _ = watch(1) {} }
            }
            exit(0)
        }
        for i in 1...4 {
            let call = ms { open() }, a = watch(0.8) {}
            say("open \(i): before it moves", call); say("open \(i): longest stop", a.stuck); say("open \(i): main thread", a.work)
            let b = watch(0.8) { n.close() }
            say("close \(i): main thread", b.work); say("close \(i): longest stop", b.stuck)
        }
        open(); _ = watch(1) {}
        for turn in 1...2 {
            var work = 0.0, stuck = 0.0
            for p in s.tabs + [.settings, .home] {
                let a = watch(0.7) { p == .settings ? s.settings(s.part) : s.go(p) }
                say("tab \(turn): \(p.rawValue), longest stop", a.stuck); work += a.work; stuck = max(stuck, a.stuck)
            }
            say("tab \(turn): all of them, main thread", work); say("tab \(turn): all of them, longest stop", stuck)
        }
        n.close(); _ = watch(1) {}
        say("size of the notch, 1000 times", ms { for _ in 0..<1000 { _ = s.size } })
        func rest(_ what: String) { let a = used(CLOCK_PROCESS_CPUTIME_ID); _ = watch(10) {}; say(what, (used(CLOCK_PROCESS_CPUTIME_ID) - a) / 100, "% of one processor") }
        rest("closed, nothing goes on")
        s.music.track = Track(title: "Paper Boats", artist: "The Made-Up Band", app: "", playing: true, length: 243, at: 1); _ = watch(1) {}
        rest("closed, with music")
        s.timer.start(600); _ = watch(1) {}
        rest("closed, with music and a timer")
        exit(0)
    }

    #if !NOTCHONLY
    private static func engine() {
        guard let e = try? FaceEngine.bundled() else { return print("no models") }
        e.warmUp()
        // Something like a picture, the same every time.
        func picture(_ w: Int, _ h: Int, _ light: Double) -> Frame {
            let f = Frame(width: w, height: h)
            for y in 0..<h { for x in 0..<w { let p = (y * w + x) * 4; for c in 0..<3 { f.bytes[p + c] = UInt8(max(0, min(255, light + 60 * sin(Double(x + 31 * c) / 37) * cos(Double(y) / 23) + Double((x * 7 + y * 13 + c * 5) % 11)))) } } }
            return f
        }
        let f = picture(1280, 720, 140), face = Face(box: CGRect(x: 480, y: 160, width: 320, height: 400), points: [CGPoint(x: 560, y: 320), CGPoint(x: 720, y: 320), CGPoint(x: 640, y: 400), CGPoint(x: 580, y: 480), CGPoint(x: 700, y: 480)], score: 1)
        func often(_ what: String, _ go: () -> Void) { go(); say(what, ms { for _ in 0..<20 { go() } } / 20) }
        often("face: finding it") { _ = try? e.detect(f) }
        often("face: who it is") { _ = try? e.embed(f, face) }
        often("face: whether it's real") { _ = try? e.live(f, face) }
        // The answers have to stay the same to the last digit.
        for (n, l) in [("light", 140.0), ("dim", 60.0)] {
            let p = picture(1280, 720, l), v = (try? e.embed(p, face)) ?? [], small = p.part(x: -40, y: -30, width: 700, height: 640, to: (128, 128)), wide = p.part(x: 100, y: 50, width: 500, height: 480, to: (80, 80), blend: true)
            func mix(_ b: [UInt8]) -> UInt64 { b.reduce(14695981039346656037) { ($0 ^ UInt64($1)) &* 1099511628211 } }
            print("answer", n, v.prefix(6).map { $0.bitPattern }, ((try? e.live(p, face)) ?? 0).bitPattern, mix(small.bytes), mix(wide.bytes), mix(FaceEngine.aligned(p, face.points).bytes), (try? e.detect(p, threshold: 0.05))?.prefix(3).map { "\($0.box) \($0.score)" } ?? [])
        }
    }
    private static func vault() {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString), v = Vault(service: "FaceNotch speed \(UUID().uuidString)", folder: folder)
        v.load()
        do { try v.setPassword("speed") } catch { return print("no vault: \(error)") }
        _ = v.hasPassword
        say("vault: is there a password", ms { for _ in 0..<10 { _ = v.hasPassword } } / 10)
        v.deleteAll()
    }
    #endif
}
