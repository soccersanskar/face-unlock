import AppKit
import SwiftUI

/// Tests of the pointers: what can be checked anywhere, pictures of every style and of the page, and, on a test
/// machine only, putting pointers on and taking them away again.
enum PointerChecks {
    static func run(_ check: (Bool, String) -> Void) {
        let name = "FaceNotch pointer \(UUID().uuidString)"
        if let d = UserDefaults(suiteName: name) {
            defer { d.removePersistentDomain(forName: name) }
            let off = PointerChoice.read(d)
            check(off == PointerChoice() && !off.changes && off.clicks == 0, "the pointer is left alone at first")
            var p = PointerChoice(); (p.style, p.rgb, p.size, p.picture, p.tip, p.clicks) = (6, 0x123456, 3, "a.png", CGPoint(x: 0.25, y: 0.5), 2)
            p.write(d)
            check(PointerChoice.read(d) == p && d.integer(forKey: "Cursor") == 6 && d.string(forKey: "CursorPicture") == "a.png", "what's chosen is kept")
        }
        let names = PointerNames.own.flatMap { $0.1 } + PointerNames.core.flatMap { $0.1 }.map(PointerNames.core)
        check(Set(names).count == names.count && Set(PointerNames.own.map { $0.0 }).union(PointerNames.core.map { $0.0 }) == Set(PointerArt.Kind.allCases), "every pointer has its names, and no name has two")
        check(PointerChoice.factors == [0.85, 1, 1.4, 2] && PointerArt.styles.count == 8 && PointerChoice.presets.count == 8, "four sizes, eight styles, eight colors")

        var wrong: [String] = []
        for style in 1..<PointerArt.styles.count {
            for k in PointerArt.Kind.allCases {
                for size in 0..<4 {
                    // All frames of the animated ones only once, the rest at every size.
                    if k.frames > 1, size != 1 { continue }
                    var p = PointerChoice(); p.style = style; p.size = size
                    guard let i = PointerSwap.images(k, p, picture: nil), i.images.count == 2, i.frames <= 24, i.frames == k.frames,
                          i.images[0].width == Int(i.size.width), i.images[0].height == Int(i.size.height) * i.frames, i.images[1].width == 2 * Int(i.size.width),
                          i.hot.x >= 0, i.hot.y >= 0, i.hot.x < i.size.width, i.hot.y < i.size.height else { wrong.append("\(k) \(style) \(size)"); continue }
                }
            }
        }
        check(wrong.isEmpty, "every pointer is drawn, in whole frames, with its tip inside\(wrong.isEmpty ? "" : ", but \(wrong.prefix(5))")")
        var plain = PointerChoice()
        check(PointerSwap.images(.arrow, plain, picture: nil) == nil, "System draws nothing")
        let own = sample()
        plain.tip = CGPoint(x: 1, y: 1); plain.picture = "x"
        let mine = PointerSwap.images(.arrow, plain, picture: own)
        check(mine.map { $0.hot.x == $0.size.width - 1 && $0.hot.y == $0.size.height - 1 && $0.size.width == 28 } == true && PointerSwap.images(.hand, plain, picture: own) == nil, "a picture of one's own replaces the arrow only")
        let long = PointerImages(size: CGSize(width: 8, height: 8), hot: .zero, frames: 30, time: 0.03, images: [PointerArt.strip(.wait, style: 1, rgb: 0, pixels: 8, frames: 30)!])
        let short = PointerSwap.thinned(long)
        check(short.frames == 24 && short.images.first?.height == 192 && abs(short.time - 0.0375) < 0.001, "a long animation of the system's is thinned to what it takes back")
        check(PointerClicks.path(1, 1).boundingBox.width < PointerClicks.side && PointerClicks.path(2, 1).boundingBox.width < PointerClicks.side && PointerClicks.time <= 0.31, "a click's sign is small and short")
        check(!PointerClicks.shared.listening, "the mouse isn't listened to while no effect is on")
        check(Lesson.fresh(Page.allCases, after: "4.3.5").contains { $0.part == .cursor } == Edition.notch, "the new page is in what's new")
    }

    /// A picture of one's own for the tests: a red triangle.
    private static func sample() -> CGImage {
        let c = CGContext(data: nil, width: 64, height: 64, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
        c.setFillColor(PointerArt.cg(0xFF453A))
        c.addLines(between: [CGPoint(x: 2, y: 62), CGPoint(x: 62, y: 40), CGPoint(x: 24, y: 2)]); c.fillPath()
        return c.makeImage()!
    }

    static func asked() -> Int32? {
        let a = CommandLine.arguments
        func after(_ flag: String) -> String? { a.firstIndex(of: flag).flatMap { a.count > $0 + 1 ? a[$0 + 1] : nil } }
        if a.contains("--cursor-hold") { hold() }
        if let out = after("--cursor-look") { look(out); return 0 }
        if let out = after("--cursor-test") { return test(out) }
        return nil
    }

    // MARK: On a test machine

    private static var bad = 0
    private static func check(_ ok: Bool, _ what: String) { print(ok ? "ok    " : "FAILED", what); if !ok { bad += 1 } }
    private static func wait(_ s: Double) { RunLoop.main.run(until: Date().addingTimeInterval(s)) }
    private static func save(_ i: CGImage, _ path: String) { try? NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: path)) }

    /// Like the app with the chosen pointers on, until it's killed or told to quit.
    private static func hold() -> Never {
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        signal(SIGTERM, SIG_IGN)
        let quit = DispatchSource.makeSignalSource(signal: SIGTERM, queue: .main)
        quit.setEventHandler { PointerKeeper.shared.stop(); exit(0) }
        quit.resume()
        DispatchQueue.main.async { PointerKeeper.shared.start() }
        app.run()
        exit(0)
    }

    /// What a program that starts now gets as macOS' standard pointers.
    private static func look(_ path: String) {
        _ = NSApplication.shared
        let all: [(String, NSCursor)] = [("arrow", .arrow), ("hand", .pointingHand), ("text", .iBeam), ("textSide", .iBeamCursorForVerticalLayout), ("resizeWE", .resizeLeftRight), ("resizeNS", .resizeUpDown), ("left", .resizeLeft), ("no", .operationNotAllowed), ("cross", .crosshair), ("menu", .contextualMenu)]
        sheet(path, all.map { ($0.0, $0.1.image) })
        // Which numbered pointer each of them really is, for the names in PointerNames.
        let kind = NSSelectorFromString("_coreCursorType")
        for (n, c) in all where c.responds(to: kind) { print("       number \(n): \(c.value(forKey: "_coreCursorType") ?? "?")") }
        for (n, c) in all { print("       look \(n): \(c.image.size) tip \(c.hotSpot)") }
    }
    private static func sheet(_ path: String, _ all: [(String, NSImage)]) {
        let cell: CGFloat = 110
        let i = NSImage(size: NSSize(width: cell * CGFloat(all.count), height: cell), flipped: false) { r in
            NSColor.gray.setFill(); r.fill()
            for (k, one) in all.enumerated() {
                let z = one.1.size
                one.1.draw(in: NSRect(x: cell * CGFloat(k) + (cell - z.width) / 2, y: 20 + (cell - 20 - z.height) / 2, width: z.width, height: z.height))
                (one.0 as NSString).draw(at: NSPoint(x: cell * CGFloat(k) + 6, y: 4), withAttributes: [.font: NSFont.systemFont(ofSize: 11), .foregroundColor: NSColor.white])
            }
            return true
        }
        if let t = i.tiffRepresentation, let b = NSBitmapImageRep(data: t) { try? b.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: path)) }
    }

    private static func launch(_ args: [String]) -> Process {
        let p = Process(); p.executableURL = Bundle.main.executableURL; p.arguments = args
        try? p.run()
        return p
    }

    /// Every style and every pointer, on light and dark.
    private static func drawn(_ out: String) {
        let cell = 96, kinds = PointerArt.Kind.allCases, rows = PointerArt.styles.count - 1
        let w = cell * kinds.count, h = cell * rows * 2
        guard let c = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return }
        for half in 0..<2 {
            for row in 0..<rows {
                let y = h - cell * (row + 1 + half * rows)
                c.setFillColor(PointerArt.cg(half == 0 ? 0xF2F2F4 : 0x1B1B1F)); c.fill(CGRect(x: 0, y: y, width: w, height: cell))
                for (i, k) in kinds.enumerated() {
                    if let s = PointerArt.strip(k, style: row + 1, rgb: 0x4696FF, pixels: cell, frames: 1) { c.draw(s, in: CGRect(x: i * cell, y: y, width: cell, height: cell)) }
                }
            }
        }
        c.makeImage().map { save($0, out + "/styles.png") }
        if let s = PointerArt.strip(.wait, style: 4, rgb: 0, pixels: 64) { save(s, out + "/wait-frames.png") }
        // The two click effects at their start, half way and near their end.
        let n = Int(PointerClicks.side) * 2
        if let c = CGContext(data: nil, width: n * 3, height: n * 2, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) {
            c.setFillColor(PointerArt.cg(0x55555E)); c.fill(CGRect(x: 0, y: 0, width: n * 3, height: n * 2))
            for kind in 1...2 { for (i, t) in [0.0, 0.5, 0.85].enumerated() {
                c.saveGState(); c.translateBy(x: CGFloat(i * n), y: CGFloat((kind - 1) * n)); c.scaleBy(x: 2, y: 2)
                c.addPath(PointerClicks.path(kind, t)); c.setStrokeColor(PointerArt.cg(0x4696FF, 1 - t * t)); c.setLineWidth(2.5); c.setLineCap(.round); c.strokePath()
                c.restoreGState()
            } }
            c.makeImage().map { save($0, out + "/clicks.png") }
        }
    }

    /// The page in the real window, with a few choices. Nothing is put on the pointer for these.
    private static func page(_ out: String) {
        let w = SettingsWindow.shared, s = NotchState()
        SettingsWindow.offer(s); w.state = s
        func shot(_ name: String, _ change: () -> Void) {
            change(); w.model.touch(); wait(1.2)
            Shots.capture("\(out)/\(name).png")
        }
        func choose(_ f: (inout PointerChoice) -> Void) { var p = PointerChoice(); f(&p); p.write() }
        choose { _ in }
        shot("page-system") { w.open(.cursor) }
        shot("page-gradient") { choose { $0.style = 4; $0.size = 2 } }
        shot("page-neon") { choose { $0.style = 6; $0.rgb = 0xAA78FF; $0.clicks = 1 } }
        let file = URL(fileURLWithPath: out + "/sample.png")
        save(sample(), file.path)
        let kept = PointerChoice.keep(file)
        check(kept != nil, "a PNG of one's own is taken")
        check(PointerChoice.keep(URL(fileURLWithPath: "/etc/hosts")) == nil, "and nothing else")
        shot("page-picture") { choose { $0.style = 5; $0.picture = kept; $0.tip = CGPoint(x: 0.03, y: 0.03) } }
        func low() {
            func all(_ v: NSView?) -> [NSScrollView] { guard let v else { return [] }; return ((v as? NSScrollView).map { [$0] } ?? []) + v.subviews.flatMap { all($0) } }
            for v in all(w.window?.contentView) { if let d = v.documentView, v.frame.width > 300, d.frame.height > v.contentView.bounds.height + 1 {
                v.contentView.scroll(to: NSPoint(x: 0, y: d.isFlipped ? d.frame.height - v.contentView.bounds.height : 0)); v.reflectScrolledClipView(v.contentView) } }
        }
        shot("page-picture-low") { low() }
        w.close(); wait(0.5)
        if let kept { try? FileManager.default.removeItem(at: PointerChoice.folder.appendingPathComponent(kept)) }
        choose { _ in }
    }

    private typealias CoreCopy = @convention(c) (Int32, Int32, UnsafeMutablePointer<UnsafeRawPointer?>, UnsafeMutablePointer<CGSize>, UnsafeMutablePointer<CGPoint>, UnsafeMutablePointer<Int>, UnsafeMutablePointer<CGFloat>) -> Int32
    private static func coreSize(_ n: Int) -> CGSize? {
        guard let server = PointerServer.shared, let s = dlsym(UnsafeMutableRawPointer(bitPattern: -2), "CoreCursorCopyImages") else { return nil }
        let copy = unsafeBitCast(s, to: CoreCopy.self)
        var list: UnsafeRawPointer?, size = CGSize.zero, hot = CGPoint.zero, frames = 0, time: CGFloat = 0
        guard copy(server.connection(), Int32(n), &list, &size, &hot, &frames, &time) == 0, let list else { return nil }
        Unmanaged<CFArray>.fromOpaque(list).release()
        return size
    }

    /// The sizes and tips macOS has now, for every name that's changed.
    private static func now() -> [String: String] {
        var all: [String: String] = [:]
        guard let server = PointerServer.shared else { return all }
        for n in PointerNames.own.flatMap({ $0.1 }) { all[n] = server.read(n).map { "\($0.size.width)x\($0.size.height) tip \($0.hot.x),\($0.hot.y) frames \($0.frames)" } ?? "none" }
        for n in PointerNames.core.flatMap({ $0.1 }) { all[PointerNames.core(n)] = coreSize(n).map { "\($0.width)x\($0.height)" } ?? "none" }
        return all
    }
    private static func shown(_ out: String, _ name: String) -> CGSize {
        CGWarpMouseCursorPosition(CGPoint(x: 300, y: 300))
        if let e = CGEvent(mouseEventSource: nil, mouseType: .mouseMoved, mouseCursorPosition: CGPoint(x: 301, y: 301), mouseButton: .left) { e.post(tap: .cghidEventTap) }
        wait(0.7)
        let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture"); p.arguments = ["-x", "-C", "-R", "270,270,90,90", "\(out)/screen-\(name).png"]
        try? p.run(); p.waitUntilExit()
        guard let c = NSCursor.currentSystem else { print("       no current pointer to read"); return .zero }
        sheet("\(out)/current-\(name).png", [(name, c.image)])
        print("       on screen (\(name)): \(c.image.size) tip \(c.hotSpot)")
        return c.image.size
    }

    private static func test(_ out: String) -> Int32 {
        setvbuf(stdout, nil, _IOLBF, 0)
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory); app.finishLaunching()
        try? FileManager.default.createDirectory(atPath: out, withIntermediateDirectories: true)
        print("macOS \(ProcessInfo.processInfo.operatingSystemVersionString)")
        drawn(out)
        run(check)
        page(out)
        live(out)
        clicks(out)
        print(bad == 0 ? "all pointer tests passed" : "\(bad) pointer tests FAILED")
        return bad == 0 ? 0 : 1
    }

    /// Like the app's own loop, which hands clicks to those who listen.
    private static func pump(_ seconds: Double) {
        let end = Date().addingTimeInterval(seconds)
        while Date() < end { if let e = NSApp.nextEvent(matching: .any, until: Date().addingTimeInterval(0.02), inMode: .default, dequeue: true) { NSApp.sendEvent(e) } }
    }

    /// Clicks with an effect on: a sign comes and goes again, and its window never takes the keyboard.
    private static func clicks(_ out: String) {
        PointerClicks.shared.set(1, rgb: 0x4696FF)
        check(PointerClicks.shared.listening, "the mouse is listened to while an effect is on")
        PointerClicks.shared.show(CGPoint(x: 400, y: 400))
        pump(0.1)
        check(PointerClicks.shared.showing == 1 && NSApp.windows.allSatisfy { !($0 is NSPanel && $0.level == .screenSaver && ($0.isKeyWindow || !$0.ignoresMouseEvents)) }, "a sign is on the screen, which the pointer goes through")
        Shots.capture(out + "/click.png")
        pump(0.6)
        check(PointerClicks.shared.showing == 0, "and it's gone soon")
        // Whether a made-up click arrives depends on what the test machine allows, so this only tells.
        for t in [CGEventType.leftMouseDown, .leftMouseUp] { CGEvent(mouseEventSource: nil, mouseType: t, mouseCursorPosition: CGPoint(x: 500, y: 400), mouseButton: .left)?.post(tap: .cghidEventTap) }
        pump(0.12)
        print("       signs after a made-up click: \(PointerClicks.shared.showing)")
        pump(0.6)
        PointerClicks.shared.set(0, rgb: 0)
        check(!PointerClicks.shared.listening, "off again, nothing listens")
    }

    private static func live(_ out: String) {
        guard let server = PointerServer.shared else { return check(false, "macOS has the switches for the pointers") }
        check(true, "macOS has the switches for the pointers")
        let before = now()
        for (n, v) in before.sorted(by: { $0.key < $1.key }) { print("       before \(n): \(v)") }
        _ = shown(out, "0-before")
        launch(["--cursor-look", out + "/look-before.png"]).waitUntilExit()

        /// Large Ink: 45 points, unlike anything of the system's.
        var p = PointerChoice(); p.style = 1; p.size = 2; p.write(); UserDefaults.standard.synchronize()
        func ours(_ t: [String: String], _ name: String) -> Bool { t[name]?.hasPrefix("45.0x45.0") == true }
        func held(_ name: String) -> Process {
            let h = launch(["--cursor-hold"]); wait(4)
            let t = now(), changed = t.keys.filter { ours(t, $0) }
            for (n, v) in t.sorted(by: { $0.key < $1.key }) where !ours(t, n) { print("       not ours \(n): \(v)") }
            check(ours(t, "com.apple.coregraphics.ArrowS") || ours(t, "com.apple.coregraphics.Arrow"), "\(name): the arrow is ours (\(changed.count) names)")
            check(ours(t, PointerNames.core(13)) && ours(t, PointerNames.core(19)), "\(name): the hand and the resize pointers are ours")
            return h
        }
        func back(_ name: String) {
            // The beach ball has 30 pictures and only 24 can be given back.
            let t = now(), differ = before.keys.filter { before[$0]?.replacingOccurrences(of: "frames 30", with: "frames 24") != t[$0]?.replacingOccurrences(of: "frames 30", with: "frames 24") }.sorted()
            for n in differ { print("       differs \(n): \(before[n] ?? "") -> \(t[n] ?? "")") }
            check(differ.isEmpty, "\(name): the system's pointers are back")
            check(!PointerNames.own.flatMap { $0.1 }.contains { server.registered(PointerNames.backup($0)) }, "\(name): no copy is left behind")
        }
        var h = held("running")
        _ = shown(out, "1-held")
        // As happens when the pointer comes over another window.
        NSCursor.iBeam.set(); _ = server.setCore(server.connection(), 0)
        check(shown(out, "1b-after-a-change") == CGSize(width: 45, height: 45), "with its next change the pointer on the screen is ours")
        launch(["--cursor-look", out + "/look-held.png"]).waitUntilExit()
        kill(h.processIdentifier, SIGKILL); h.waitUntilExit(); wait(4)
        back("after a crash")
        _ = shown(out, "2-after-crash")
        launch(["--cursor-look", out + "/look-after.png"]).waitUntilExit()

        h = held("running again")
        h.terminate(); h.waitUntilExit(); wait(2)
        back("after quit")

        // Back to System while it runs, and a picture alone.
        h = held("a third time")
        PointerChoice().write(); UserDefaults.standard.synchronize()
        h.terminate(); h.waitUntilExit(); wait(2)
        back("after System")

        let file = URL(fileURLWithPath: out + "/sample.png")
        let swap = PointerSwap(server: server)
        var own = PointerChoice(); own.picture = PointerChoice.keep(file)
        check(swap.apply(own) != nil, "a picture of one's own goes on")
        _ = shown(out, "3-picture")
        let only = now()
        check(only[PointerNames.core(13)] == before[PointerNames.core(13)], "and leaves the hand alone")
        swap.restore()
        back("after the picture")
        if let n = own.picture { try? FileManager.default.removeItem(at: PointerChoice.folder.appendingPathComponent(n)) }

        for style in 1..<PointerArt.styles.count {
            var p = PointerChoice(); p.style = style; p.size = 3
            let done = swap.apply(p)
            check(done != nil, "\(PointerArt.styles[style]) goes on")
            _ = shown(out, "4-\(PointerArt.styles[style])")
            swap.restore()
        }
        back("after every style")
        PointerChoice().write()
        UserDefaults.standard.removeObject(forKey: "cursorNames"); UserDefaults.standard.removeObject(forKey: "cursorOwner")
    }
}
