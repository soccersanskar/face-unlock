import AppKit
import AVFoundation
import SwiftUI

/// The wallpapers that move: when they rest, what's kept, and that they cost next to nothing.
enum MovingChecks {
    private static func wait(_ s: Double, until ok: () -> Bool = { false }) { let end = Date().addingTimeInterval(s); while Date() < end, !ok() { RunLoop.main.run(until: Date().addingTimeInterval(0.02)) } }

    static func run(_ check: (Bool, String) -> Void) {
        func rest(_ calm: Bool, _ low: Bool, _ battery: Bool, _ saves: Bool, _ away: Bool) -> Moving.Rest? { Moving.rest(calm: calm, low: low, battery: battery, saves: saves, away: away) }
        check(rest(false, false, false, true, false) == nil && rest(false, false, true, false, false) == nil, "the wallpaper moves on power, and on battery if it may")
        check(rest(false, false, true, true, false) == .battery && rest(false, true, false, false, false) == .low && rest(true, true, true, true, true) == .calm, "it rests on battery, and always in Low Power Mode and with Reduce motion")
        check(rest(false, false, false, true, true) == .away && Moving.Rest.away.gone == false && Moving.Rest.battery.gone, "behind the lock screen it only stands still")

        let all = MovingScene.all
        check(all.count >= 12 && Set(all.map(\.id)).count == all.count && Scenery.of("Live").allSatisfy { p in all.contains { $0.id == p.id } } && all.allSatisfy { $0.picture != nil && !$0.name.isEmpty && !$0.parts.isEmpty }, "every moving scene has its picture")
        check(Scenery.all.allSatisfy { p in p.moves?.kinds == nil || all.contains { $0.id == p.id } }, "one that the list says moves does")
        func listed(_ more: String) -> Scenery? { try? JSONDecoder().decode(Scenery.self, from: Data((#"{"id":"t","section":"Live","name":"T","file":"t.webp","bytes":1,"sha256":"""# + more + "}").utf8)) }
        let two = listed(##","moves":["rain","unknown"],"colors":["#102030","#A0B0C0"]"##).flatMap { MovingScene.made($0) }
        check(two?.parts.map(\.kind) == [.rain, .sparks] && two?.parts.last?.tints == [0x102030, 0xA0B0C0], "movement is made from the list, in the picture's colors")
        check(listed("").map { MovingScene.made($0) == nil } == true && listed(#","moves":false"#).map { MovingScene.made($0) == nil } == true && listed(#","moves":7,"colors":7"#).flatMap { MovingScene.made($0) }?.parts.isEmpty == false, "a still one stays still, and an odd entry breaks nothing")
        check(all.allSatisfy { $0.grows >= 1 && $0.parts.allSatisfy { CGRect(x: 0, y: 0, width: 1, height: 1).insetBy(dx: -0.001, dy: -0.001).contains($0.area) } }, "and moves only on the screen")
        check(all.allSatisfy { s in s.parts.allSatisfy { $0.many > 0 || !$0.spots.isEmpty } } && Known.panes("library-snowed-in").count == 8 && Known.panes("anime-late-night").count == 2, "the lights of our pictures are known, and the window panes")
        var a = Dice(at: 3), b = Dice(at: 3); check((0..<9).allSatisfy { _ in a.next() == b.next() }, "a scene is the same on every screen")
        check(Moving.place(0, 2) == 2 && Moving.place(1, 2) == 0 && Moving.place(2, 2) == 1 && Moving.place(3, 2) == 0, "every screen has its button")

        func read(_ s: String) -> Moving.Kept? { try? JSONDecoder().decode(Moving.Kept.self, from: Data(s.utf8)) }
        check(read("{}") == Moving.Kept() && read(#"{"choice":{"on":true,"scene":"calm-sakura"},"saves":false}"#).map { $0.choice.on && $0.choice.scene == "calm-sakura" && !$0.saves && $0.films.isEmpty } == true, "older settings open")
        var k = Moving.Kept(); k.choice = .init(on: true, film: "a"); k.films = [Film(id: "a", name: "Sea", file: "a.mp4", mark: nil)]; k.screen = 2; k.still = "Own-1.jpg"
        check((try? JSONEncoder().encode(k)).flatMap { try? JSONDecoder().decode(Moving.Kept.self, from: $0) } == k, "and what's kept comes back")
        check(k.films[0].url == nil && Film(id: "b", name: "", file: "/bin/ls", mark: nil).url?.path == "/bin/ls", "a video that's gone is noticed")

        let s = MovingStage(all[0], size: CGSize(width: 480, height: 300), picture: nil)
        s.hold(); let was = s.root.timeOffset; s.hold(); check(s.root.speed == 0 && s.root.timeOffset == was, "it stands still")
        wait(0.2); s.run(); let now = s.root.convertTime(CACurrentMediaTime(), from: nil)
        check(s.root.speed == 1 && abs(now - was) < 0.05, "and goes on from where it was")
        film(check); desktop(check)
    }

    /// Two seconds of a square that wanders, written here.
    private static func write(_ u: URL) -> Bool {
        guard let w = try? AVAssetWriter(outputURL: u, fileType: .mp4) else { return false }
        let i = AVAssetWriterInput(mediaType: .video, outputSettings: [AVVideoCodecKey: AVVideoCodecType.h264, AVVideoWidthKey: 320, AVVideoHeightKey: 200])
        let to = AVAssetWriterInputPixelBufferAdaptor(assetWriterInput: i, sourcePixelBufferAttributes: [kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA, kCVPixelBufferWidthKey as String: 320, kCVPixelBufferHeightKey as String: 200])
        w.add(i); guard w.startWriting() else { return false }
        w.startSession(atSourceTime: .zero)
        for n in 0..<60 {
            wait(3) { i.isReadyForMoreMediaData }
            var made: CVPixelBuffer?
            CVPixelBufferCreate(nil, 320, 200, kCVPixelFormatType_32BGRA, nil, &made)
            guard let p = made else { return false }
            CVPixelBufferLockBaseAddress(p, [])
            if let at = CVPixelBufferGetBaseAddress(p) {
                let row = CVPixelBufferGetBytesPerRow(p); memset(at, 60, row * 200)
                for y in 80..<120 { memset(at + y * row + n * 16, 230, 160) }
            }
            CVPixelBufferUnlockBaseAddress(p, [])
            guard to.append(p, withPresentationTime: CMTime(value: CMTimeValue(n), timescale: 30)) else { return false }
        }
        i.markAsFinished()
        w.finishWriting {}
        wait(5) { w.status != .writing }
        return w.status == .completed
    }
    private final class Got { var small: Film?, large: Film?, wrong: Film?, tracks: [AVMediaType] = [], long = 0.0, done = false }
    private static func film(_ check: (Bool, String) -> Void) {
        let u = FileManager.default.temporaryDirectory.appendingPathComponent("moving-test.mp4"), no = FileManager.default.temporaryDirectory.appendingPathComponent("moving-no.mp4")
        for f in [u, no] { try? FileManager.default.removeItem(at: f) }
        defer { for f in [u, no] { try? FileManager.default.removeItem(at: f) } }
        try? Data("no video at all".utf8).write(to: no)
        guard write(u) else { return check(false, "a video for the test was made") }
        let got = Got()
        Task { @MainActor in
            got.small = await Film.make(u); got.large = await Film.make(u, most: 10); got.wrong = await Film.make(no)
            if let a = await Film.silent(u) { got.tracks = ((try? await a.load(.tracks)) ?? []).map(\.mediaType); got.long = (try? await a.load(.duration))?.seconds ?? 0 }
            got.done = true
        }
        wait(15) { got.done }
        let small = got.small, large = got.large
        check(small.map { $0.name == "moving-test" && $0.url?.path.hasPrefix(Film.folder.path) == true && Scenery.small($0.still)?.width == 320 } == true, "a video is copied, with its first picture")
        check(large.map { $0.file == u.path && $0.url?.path == u.path } == true, "a very large one stays where it is"); large?.remove()
        check(FileManager.default.fileExists(atPath: u.path) && got.wrong == nil, "and is never deleted. What isn't a video is refused")
        check(got.tracks == [.video] && abs(got.long - 2) < 0.05, "it plays without a sound, exactly as long as it is")
        small?.remove(); check(small?.url == nil, "a removed one is gone")
    }

    /// Really on this desktop, for a moment.
    private static func desktop(_ check: (Bool, String) -> Void) {
        guard Animation.flows || Glide.always, let m = NSScreen.main, let p = MovingScene.all[7].picture, let u = Bundle.main.url(forResource: p.id, withExtension: "webp", subdirectory: "walls") else { return print("       the moving window wasn't tried") }
        let w = MovingWindow(m, .init(scene: MovingScene.all[7], still: u)), icons = Int(CGWindowLevelForKey(.desktopIconWindow)), clock = DeskPanel(m, DeskKeeper.shared).level.rawValue
        check(w.level.rawValue < clock && clock < icons && w.ignoresMouseEvents && w.frame == m.frame, "it lies under the clock and the icons, as large as the screen")
        wait(4) { w.running }; wait(1)
        check(w.running && w.probe.occlusionState.contains(.visible), "it moves while it can be seen")
        func spent() -> Double { var r = rusage(); getrusage(RUSAGE_SELF, &r); return Double(r.ru_utime.tv_sec + r.ru_stime.tv_sec) + Double(r.ru_utime.tv_usec + r.ru_stime.tv_usec) / 1_000_000 }
        let before = spent(); RunLoop.main.run(until: Date().addingTimeInterval(4))
        print(String(format: "       it takes %.2f%% of one core", (spent() - before) / 4 * 100))
        // As large as any window can be, with the menu bar still free.
        let over = NSPanel(contentRect: m.visibleFrame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        over.isReleasedWhenClosed = false; over.isOpaque = true; over.backgroundColor = .gray; over.orderFrontRegardless()
        wait(3) { !w.running }; check(!w.running, "it rests behind a window that fills the screen")
        over.orderOut(nil); wait(3) { w.running }; check(w.running, "and goes on when that's gone")
        w.held = true; check(!w.running, "it rests when the screen is locked"); w.leave(); wait(1); check(!w.isVisible, "and leaves")
    }

    /// Every scene without the window server, and the page in its states.
    static func pictures(_ out: String) {
        func save(_ i: CGImage?, _ name: String) { if let i { try? NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(out)/\(name).png")) } }
        for s in MovingScene.all {
            let z = CGSize(width: 1440, height: 900), stage = MovingStage(s, size: z, picture: s.picture?.small())
            guard let g = CGContext(data: nil, width: 1440, height: 900, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { continue }
            stage.root.render(in: g); save(g.makeImage(), "moving-" + s.id)
        }
        let moving = Moving.shared, was = moving.kept.choice, rest = moving.resting
        Wallpaper.shared.drawNow()
        func page(_ name: String, _ c: Moving.Choice, _ r: Moving.Rest? = nil, screens: Int = 1) {
            moving.pretend(c, rest: r); DeskKeeper.shared.pretend(screens: screens) { _ in }
            let v = MovingPicks { _, _ in }.frame(width: 428).padding(16).background(Color.black).foregroundStyle(.white).environment(\.colorScheme, .dark)
            save(MainActor.assumeIsolated { let r = ImageRenderer(content: v); r.scale = 2; return r.cgImage }, "moving-page-" + name)
        }
        page("off", .init()); page("on", .init(on: true, scene: "anime-lantern-lake")); page("battery", .init(on: true, scene: "calm-sakura"), .battery); page("screens", .init(on: true, scene: "anime-rain-street"), screens: 2)
        moving.pretend(was, rest: rest); DeskKeeper.shared.pretend(screens: max(1, NSScreen.screens.count)) { _ in }
    }
}
