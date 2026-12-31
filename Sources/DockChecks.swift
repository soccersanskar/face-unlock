import AppKit
import SwiftUI

/// Tests of our dock. `run` needs no Dock, pointer or permission. `asked` is for tools/dock.sh and changes the real one.
enum DockChecks {
    static func run(_ check: (Bool, String) -> Void) {
        rows(check); lists(check); items(check); keeps(check)
        // An app's icon keeps its middle and loses its margin.
        let i = NSImage(size: NSSize(width: 100, height: 100), flipped: false) { _ in NSColor.red.setFill(); NSRect(x: 10, y: 10, width: 80, height: 80).fill(); return true }
        let c = DockIcons.picture(i, 60)
        check(c?.width == 60 && c.map { NSBitmapImageRep(cgImage: $0).colorAt(x: 2, y: 2)?.alphaComponent ?? 0 > 0.9 } == true, "icons fill the room they have")
        check(DockBadges.text(["label": "3"]) == "3" && DockBadges.text(["label": ""]) == nil && DockBadges.text(nil) == nil && DockBadges.text(["label": "12345"]) == "123\u{2026}", "the numbers on the icons")
        let s = CGRect(x: 0, y: 0, width: 1440, height: 900), z = DockPeek.size(3), f = DockPeek.frame(z, CGPoint(x: 60, y: 110), 0, s).insetBy(dx: DockPeek.room, dy: DockPeek.room)
        check(z == CGSize(width: 700, height: 170) && f.minX == 12 && f.minY == 110 && f.size == z, "the windows of an app stay on the screen")
        let r = DockPeek.frame(DockPeek.size(1), CGPoint(x: 1326, y: 450), 2, s).insetBy(dx: DockPeek.room, dy: DockPeek.room)
        check(r.maxX == 1326 && r.midY == 450, "and beside a dock at the right")
    }

    private static func rows(_ check: (Bool, String) -> Void) {
        func near(_ a: CGFloat, _ b: CGFloat) -> Bool { abs(a - b) < 0.002 }
        check(abs(DockRow.more(0) - 0.75) < 0.002 && abs(DockRow.more(1) - 0.273) < 0.002 && abs(DockRow.more(-1) - 0.273) < 0.002 && DockRow.more(2) == 0, "1.75 under the pointer, 1.27 beside it, then nothing")
        let r = DockRow(apps: ["a", "b", "c", "d", "e"], folders: ["trash"], parts: [(DockRow.song, 100), (DockRow.signs, 84), (DockRow.time, 34)])
        check(r.cells.map(\.id) == ["a", "b", "c", "d", "e", "|line", "trash", "|line" + DockRow.song, DockRow.song, "|line" + DockRow.signs, DockRow.signs, DockRow.time], "what comes after what")
        check(r.cells[0].at == 14 && r.cells[1].at == 74 && r.cells[4].at == 254 && r.cells[5].at == 318 && r.cells[6].at == 333, "the gaps are as in the picture")
        check(r.spread(nil, 1).plates == [0...r.total] && r.spread(100, 0).plates == [0...r.total], "at rest nothing is larger")
        let c = r.cells[2].at + 25, s = r.spread(c, 1)
        check(near(s.spots[2].scale, 1.75) && near(s.spots[1].scale, 1.273) && near(s.spots[3].scale, 1.273) && near(s.spots[0].scale, 1), "the middle one is the largest")
        check(near(s.spots[2].at + 25 * 1.75, c), "what's under the pointer stays there")
        check(zip(s.spots.indices.dropLast(), s.spots.indices.dropFirst()).allSatisfy { a, b in s.spots[b].at >= s.spots[a].at + r.cells[a].long * s.spots[a].scale + 9.99 }, "and nothing overlaps")
        // Every step of the pointer moves everything only a little.
        var worst: CGFloat = 0, last = r.spread(0, 1)
        for p in stride(from: CGFloat(0.5), through: r.total, by: 0.5) { let n = r.spread(p, 1); worst = max(worst, zip(n.spots, last.spots).map { abs($0.at - $1.at) }.max() ?? 0); last = n }
        check(worst < 1.6, "nothing jumps while the pointer goes along: \(worst)")
        check(r.hit(20)?.id == "a" && r.hit(67)?.id == "a" && r.hit(70)?.id == "b" && r.hit(2) == nil && r.hit(318) == nil, "what a click means")
        check(DockRow(apps: ["a"], k: 0.5).total == 39, "a smaller dock is smaller in all parts")
        let icons = ["a", "b", "c"], all: [(String, CGFloat)] = [(DockRow.song, 100), (DockRow.signs, 84), (DockRow.time, 34)]
        func row(_ n: Int, _ words: [String: CGFloat] = [:], _ room: CGFloat = 1400) -> DockRow { DockRow(apps: icons, folders: ["trash"], parts: all, words: words, look: DockLook.all[n], room: room) }
        for n in DockLook.all.indices {
            let r = row(n), m = DockLook.all[n], real = r.cells.filter { !$0.id.hasPrefix("|line") }
            check(zip(r.cells, r.cells.dropFirst()).allSatisfy { $1.at >= $0.at + $0.long } && r.cells.last.map { $0.at + $0.long <= r.total } == true, "\(m.name): one after the other")
            var want: [String] = icons + ["trash"]
            if m.parts { want.insert(DockRow.song, at: m.kind == .bar || m.kind == .islands ? 0 : 4); want.append(DockRow.signs); want.append(DockRow.time) }
            check(real.map(\.id) == want, "\(m.name): what's in it")
            check(m.full ? r.total == 1400 : r.total < 600, "\(m.name): how long it is")
            check(real.allSatisfy { r.hit($0.at + $0.long / 2)?.id == $0.id }, "\(m.name): each one can be clicked")
        }
        let bar = row(2), first = bar.cells.first { $0.id == "a" }, end = bar.cells.first { $0.id == "trash" }
        check(first != nil && end != nil && near((first!.at + end!.at + end!.long) / 2, 700), "the icons of the bar are in the middle")
        let isles = row(3), mid = isles.cells.first { $0.id == "b" }!, grown = isles.spread(mid.at + 20, 1)
        check(isles.plates.count == 3 && isles.main == 1 && grown.plates[0] == isles.plates[0] && grown.plates[2] == isles.plates[2] && grown.plates[1].upperBound > isles.plates[1].upperBound, "only the island with the icons grows")
        check(DockRow(apps: icons, look: DockLook.all[3], room: 1400).plates.count == 1, "an island with nothing on it isn't there")
        let named = row(4, ["b": 60])
        check(named.cells[1].word == 60 && named.cells[1].long == 98 && named.cells[2].at == named.cells[1].at + 116, "the name of an open app has room beside it")
        check(row(2, [:], 300).need > 300 && row(2, [:], 300).total == row(2, [:], 300).need, "and it says when there isn't enough room")
        check(DockRow().total == 0 && DockRow().hit(0) == nil, "an empty one is nothing")
    }

    private static func items(_ check: (Bool, String) -> Void) {
        var b = DockBook(); b.rings = true; b.net = true; b.disk = true; b.bigClock = true
        let l = DockParts.sizes(b, nil, false, Style(), false, 1, bell: false)
        check(l.map(\.0) == [DockRow.rings, DockRow.net, DockRow.disk, DockRow.signs, DockRow.search, DockRow.clock] && l.allSatisfy { $0.1 > 0 }, "the new items, with the large clock instead of the small one")
        let once = try? JSONDecoder().decode(DockBook.self, from: Data(#"{"screen":1}"#.utf8)), picked = try? JSONDecoder().decode(DockBook.self, from: Data(#"{"screen":1,"spread":true}"#.utf8))
        check(DockBook().screen == 0 && once?.screen == 0 && picked?.screen == 1, "on every screen, and a later choice of the main one stays")
        check(!DockBook().rings && !DockBook().net && !DockBook().disk && !DockBook().bigClock, "they're off until wanted")
        for p in DockPreset.allCases {
            var x = DockBook(); x.apps = ["/a.app"]; p.apply(&x)
            check(!x.on && !x.firm && x.apps == ["/a.app"] && DockLook.all.indices.contains(x.design), "\(p.name) neither switches it on nor touches what's in it")
        }
        var side = DockBook(); DockPreset.side.apply(&side); side.side = 0
        check(side.edge == 1 && DockBook().edge == 0, "the side bar stands at the left")
        let r = DockRow(apps: ["a", "b"], folders: ["trash"])
        check(r.landing(0, ["a", "b"]).before == "a" && r.landing(r.cells[1].at, ["a", "b"]).before == "b" && r.landing(r.total, ["a", "b"]).mark == DockMark(id: "b", after: true), "where a dropped app would land")
    }

    private static func lists(_ check: (Bool, String) -> Void) {
        var how = DockBook()
        check(how.showing == 0, "always there unless chosen otherwise")
        let old = try? JSONDecoder().decode(DockBook.self, from: Data(#"{"on":true,"clears":true}"#.utf8)), smart = try? JSONDecoder().decode(DockBook.self, from: Data(#"{"on":true,"clears":true,"eased":true}"#.utf8))
        check(old?.showing == 0 && smart?.showing == 1 && smart?.clears == false, "who had smart hide now has it on hover")
        how.showing = 1; check(how.hides, "only on hover"); how.showing = 0; check(!how.hides && !how.clears, "always there")
        var own = DockBook(); own.apps = ["/b.app", "/a.app"]
        DockKeeper.mirror(&own, ["/a.app", "/b.app"], [])
        check(own.apps == ["/a.app", "/b.app"], "Apple's order, until ours is arranged by hand")
        own.arranged = true; DockKeeper.mirror(&own, ["/b.app", "/a.app"], [])
        check(own.apps == ["/a.app", "/b.app"], "and then it stays as it was arranged")
        for side in 0...2 {
            let box = side == 0 ? CGRect(x: 0, y: 0, width: 324, height: 85) : CGRect(x: 0, y: 0, width: 85, height: 324)
            for at in [CGFloat(39), 285] {
                let p = DockShape(side: side, corner: 26, flare: 0, at: at, high: 11, half: 90, room: 11).path(in: box)
                let top = side == 0 ? CGPoint(x: at, y: 1) : CGPoint(x: side == 1 ? 84 : 1, y: at)
                check(p.contains(top) && box.insetBy(dx: -0.5, dy: -0.5).contains(p.boundingRect), "the edge rises over an icon at either end, side \(side)")
            }
        }
        func tile(_ s: String) -> [String: Any] { ["tile-data": ["file-data": ["_CFURLString": s, "_CFURLStringType": 15]]] }
        check(AppleTiles.paths([tile("file:///System/Applications/System%20Settings.app/"), tile("/Applications/Old.app"), tile(""), ["tile-type": "spacer-tile"]]) == ["/System/Applications/System Settings.app", "/Applications/Old.app"], "reads what's in Apple's Dock")
        check(AppleTiles.paths(nil).isEmpty && AppleTiles.paths("no").isEmpty, "and nothing where there's nothing")
        func item(_ id: String, _ pid: pid_t? = nil) -> DockItem { DockItem(id: id, path: "/\(id)", name: id, kept: pid == nil, pids: pid.map { [$0] } ?? []) }
        let l = DockKeeper.arrange([item("finder"), item("mail"), item("mail"), item("notes")], [item("web", 7), item("notes", 8), item("finder", 9), item("web", 10)])
        check(l.map(\.id) == ["finder", "mail", "notes", "web"] && l.map(\.open) == [true, false, true, true] && l[3].pids == [7, 10] && !l[3].kept && l[2].kept, "kept apps first, then what else is open, none twice")
        let b = try? JSONDecoder().decode(DockBook.self, from: Data(#"{"on":true,"side":7,"size":500}"#.utf8))
        check(b?.on == true && b?.side == 2 && b?.size == 140 && b?.names == true && b?.search == true && b?.design == 0 && b?.apps == nil, "an older dock opens, and nonsense is put right")
        check(DockBook().on == false && DockBook().firm == false, "off until someone switches it on")
        let t = Track(title: "Paper Boats", artist: "Nora Lind"), all = DockParts.sizes(DockBook(), t, true, Style(), false, 1, bell: false)
        check(all.map(\.0) == [DockRow.song, DockRow.signs, DockRow.search, DockRow.time] && DockParts.sizes(DockBook(), nil, false, Style(), true, 1, bell: false).map(\.0) == [DockRow.signs, DockRow.search, DockRow.time], "the song is only there while there's one")
        check(DockParts.sizes(DockBook(), nil, true, Style(), false, 1, bell: true).last?.0 == DockRow.bell, "the bell is at the end")
        var quiet = DockBook(); quiet.search = false; var none = Style(); none.search = false
        check([DockParts.sizes(quiet, nil, false, Style(), false, 1, bell: false), DockParts.sizes(DockBook(), nil, false, none, false, 1, bell: false)].allSatisfy { !$0.map(\.0).contains(DockRow.search) }, "no magnifier when it's switched off or there's no search")
        let flat = DockShape(side: 0, corner: 18, flare: 12, at: 150, high: 0, half: 72, room: 11), up = DockShape(side: 0, corner: 18, flare: 12, at: 150, high: 11, half: 72, room: 11), box = CGRect(x: 0, y: 0, width: 324, height: 67)
        check(abs(flat.path(in: box).boundingRect.minY - 11) < 0.1 && up.path(in: box).boundingRect.minY < 0.2 && up.path(in: box).contains(CGPoint(x: 162, y: 3)) && !up.path(in: box).contains(CGPoint(x: 60, y: 8)), "the edge rises only where the pointer is")
        check(NotchController.front([.init(layer: 0, box: CGRect(x: 0, y: 0, width: 50, height: 50)), .init(layer: 0, box: CGRect(x: 10, y: 10, width: 500, height: 500))], CGRect(x: 0, y: 0, width: 1000, height: 800))?.width == 500, "the window in front")
        check(DockParts.battery(Power(percent: 82, charging: false, plugged: false, minutes: nil)) == "battery.75percent" && DockParts.battery(Power(percent: 4, charging: true, plugged: true, minutes: nil)) == "battery.100percent.bolt", "the battery's symbol")
        for n in [0, 25, 50, 75, 100] { check(NSImage(systemSymbolName: "battery.\(n)percent", accessibilityDescription: nil) != nil, "macOS has a battery at \(n)") }
    }

    /// A pretend Dock, with several copies of the app around it.
    private final class Pretend {
        var hidden = false, delay: Double?, kept: DockWas?, restarts = 0, alive: Set<Int32> = [1], order: [String] = []
        func dock() -> AppleDock {
            AppleDock(AppleDock.Hand(hidden: { self.hidden }, hide: { self.hidden = $0; self.order.append("hide") }, delay: { self.delay }, setDelay: { self.delay = $0; self.order.append("delay") }, restart: { self.restarts += 1 },
                                     load: { self.kept }, save: { self.kept = $0; self.order.append($0 == nil ? "forget" : "note") }, lives: { self.alive.contains($0) }, alone: { $0() }))
        }
    }
    private static func keeps(_ check: (Bool, String) -> Void) {
        for was in [false, true] {
            let p = Pretend(), d = p.dock(); p.hidden = was
            d.take(1, firm: false)
            check(p.hidden && p.kept?.hide == was && p.order.first == "note" && p.restarts == 0, "Apple's Dock hides, and how it was is written down first (\(was))")
            check(d.give(1) && p.hidden == was && p.kept == nil && p.order.last == "forget", "and it's back as it was")
            check(!d.give(1) && p.hidden == was, "only once")
            // Gone without a word, and the watcher too.
            d.take(1, firm: false); p.alive = []
            check(d.tidy() && p.hidden == was, "the next start puts it back after a crash")
            // Started again with ours still on.
            p.alive = [1]; d.take(1, firm: false); d.take(2, firm: false)
            check(p.kept?.hide == was && p.kept?.owner == 2, "the next copy takes over what was written down")
            check(!d.give(1) && p.hidden, "and the one before it leaves it alone")
            check(d.give(2) && p.hidden == was, "the last one puts it back")
        }
        let p = Pretend(), d = p.dock(); p.delay = 0.4; p.alive = [1, 2]
        d.take(1, firm: true)
        check(p.delay == AppleDock.never && p.restarts == 1 && p.kept?.delay == 0.4, "kept away from the edge")
        d.take(2, firm: true); check(p.restarts == 1 && p.kept?.delay == 0.4, "without another restart for the next copy")
        check(!d.tidy(), "a copy that runs keeps it")
        d.take(2, firm: false); check(p.delay == 0.4 && p.restarts == 2 && p.hidden && p.kept?.firm == false, "and back to only hiding")
        p.delay = nil; d.take(2, firm: true); d.give(2)
        check(p.delay == nil && !p.hidden && p.restarts == 4, "what was never set isn't set afterwards")
    }

    // MARK: On the build machine

    /// --dock-state says how Apple's Dock is, --dock-test switches ours on and off, --dock-shots draws it into a folder.
    static func asked() -> Int32? {
        let a = CommandLine.arguments
        if a.contains("--dock-state") { print("hidden=\(AppleDock.hidden) delay=\(AppleDock.delay.map { "\($0)" } ?? "none") noted=\(AppleDock.kept != nil) direct=\(AppleDock.direct)"); return 0 }
        if a.contains("--dock-test") { return real() }
        if let i = a.firstIndex(of: "--dock-shots"), a.indices.contains(i + 1) { _ = NSApplication.shared; NSApp.setActivationPolicy(.accessory); NSApp.finishLaunching(); MainActor.assumeIsolated { shots(a[i + 1]) }; return 0 }
        return nil
    }
    private static func real() -> Int32 {
        _ = NSApplication.shared; NSApp.setActivationPolicy(.accessory); NSApp.finishLaunching()
        var bad: Int32 = 0
        func check(_ ok: Bool, _ what: String) { print(ok ? "ok    " : "FAILED", what); if !ok { bad += 1 } }
        func until(_ s: Double, _ so: () -> Bool) -> Bool { let end = Date().addingTimeInterval(s); while Date() < end { if so() { return true }; RunLoop.main.run(until: Date().addingTimeInterval(0.05)) }; return so() }
        run(check)
        let book = DockBook.kept, k = DockKeeper.shared
        k.change { $0 = DockBook() }
        k.start(NotchState())
        for firm in [false, true] {
            let was = AppleDock.hidden, delay = AppleDock.delay
            k.change { $0.firm = firm; $0.on = true }
            check(until(5) { AppleDock.hidden && AppleDock.kept?.firm == firm }, "Apple's Dock hides, firm \(firm)")
            check(!firm || until(5) { AppleDock.delay == AppleDock.never }, "and waits at the edge")
            check(NSApp.windows.contains { $0 is DockPanel && $0.isVisible }, "ours is there with \(k.apps.count) apps")
            _ = until(1.5) { false }
            k.on = false
            check(until(5) { AppleDock.hidden == was } && AppleDock.delay == delay && AppleDock.kept == nil, "switched off, Apple's Dock is what it was")
        }
        DockBook.kept = book
        print(bad == 0 ? "All good" : "\(bad) failed")
        return bad
    }

    /// Pictures of the dock in every state, on a wallpaper.
    @MainActor static func shots(_ out: String) {
        try? FileManager.default.createDirectory(atPath: out, withIntermediateDirectories: true)
        let flat = Alive.flat, look = Modes.shared.style
        Alive.flat = true; defer { Alive.flat = flat; Modes.shared.style = look }
        let k = DockKeeper.shared, s = NotchState(), paths = ["/System/Library/CoreServices/Finder.app"] + AppleTiles.plain
        var icons: [String: CGImage] = [:]
        let apps: [DockItem] = paths.compactMap { p in DockKeeper.who(p).map { DockItem(id: $0.id, path: p, name: $0.name) } }.enumerated().map { n, i in
            var i = i; if n % 3 == 0 { i.pids = [1] }; icons[i.id] = DockIcons.picture(NSWorkspace.shared.icon(forFile: URL(fileURLWithPath: i.path).resolvingSymlinksInPath().path), 150); return i
        }
        let trash = DockItem(id: DockItem.trash, path: "", name: "Trash", kind: .trash)
        icons[trash.id] = NSImage(named: NSImage.trashFullName).flatMap { DockIcons.picture($0, 150) }
        s.battery.power = Power(percent: 82, charging: false, plugged: false, minutes: 312); s.controls.volume = 0.6; s.controls.pretend(wifi: true)
        var book = DockBook(); book.on = true; book.design = 1
        DockBell.pretend = true; defer { DockBell.pretend = false }
        let mail = apps.dropFirst(2).first?.id ?? ""
        func save(_ v: some View, _ name: String) {
            let r = ImageRenderer(content: v); r.scale = 2
            if let i = r.cgImage { try? NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(out)/dock-\(name).png")) }
        }
        func shot(_ name: String, _ z: CGSize = CGSize(width: 1200, height: 220), opening: Set<String> = [], _ f: (DockHand) -> Void = { _ in }) {
            k.pretend(book, apps: apps, folders: [trash], front: apps.first?.id ?? "", badges: [mail: "3"], icons: icons); k.pretend(opening: opening)
            let h = DockHand(); h.side = book.edge; h.out = true
            h.row = DockRow.of(book, apps, [trash], s.music.track, true, Modes.shared.style, book.edge != 0, book.edge != 0 ? z.height : z.width)
            f(h)
            save(DockFace(keeper: k, hand: h, music: s.music, battery: s.battery, controls: s.controls).frame(width: z.width, height: z.height).background { LinearGradient(colors: [.indigo, .pink.opacity(0.7), .black], startPoint: .top, endPoint: .bottom) }, name)
        }
        func point(_ h: DockHand, _ n: Int, _ by: CGFloat = 0) { let c = h.row.cells[min(n, h.row.cells.count - 1)]; h.at = c.at + c.long / 2 + by; h.much = 1; h.over = c.id }
        shot("rest"); shot("pointed") { point($0, 3) }; shot("between") { point($0, 4, 24) }; shot("first") { point($0, 0) }
        s.music.track = Track(title: "Paper Boats", artist: "Nora Lind", app: "", playing: true, length: 243, at: 91)
        for g in Surface.allCases { Modes.shared.style.surface = g; shot("surface-\(g.rawValue)") { point($0, 2) } }
        Modes.shared.style.surface = look.surface
        shot("dragged") { h in h.held = mail; h.spot = CGPoint(x: 420, y: 140); h.far = true }
        shot("files") { point($0, 2); $0.note = "Open with Mail" }
        shot("opening", opening: [mail])
        for side in [1, 2] { book.side = side; shot("side-\(side)", CGSize(width: 360, height: 1000)) { point($0, 3) } }
        book.side = 0; book.size = 70; shot("small"); book.size = 100
        for (n, d) in DockLook.all.enumerated() {
            book.design = n
            shot("design-\(n)", CGSize(width: 1512, height: 190)) { h in point(h, h.row.cells.firstIndex { $0.id == mail } ?? 0) }
            if d.full || n == 0 { book.side = 1; shot("design-\(n)-left", CGSize(width: 260, height: 900)); book.side = 0 }
        }
        book.design = 1; book.song = false; book.signs = false; book.time = false; shot("bare")
        let i = apps.first, peek = DockPeek.shared
        peek.pretend(i, [DockWindow(id: 1, title: ""), DockWindow(id: 2, title: "")]); save(DockCards(peek: peek).frame(width: 292, height: 222).background(.indigo), "windows-blind")
        peek.pretend(i, [DockWindow(id: 1, title: "Downloads"), DockWindow(id: 2, title: "A long name of a window that doesn't fit")]); save(DockCards(peek: peek).frame(width: 522, height: 222).background(.indigo), "windows-named")
        if let p = icons[mail] { peek.pretend(i, [DockWindow(id: 1, title: "Downloads"), DockWindow(id: 2, title: "Pictures")], [1: p, 2: p]); save(DockCards(peek: peek).frame(width: 522, height: 222).background(.indigo), "windows-pictures") }
        peek.pretend(nil, [])
        k.pretend(DockBook(), apps: [], folders: [], front: "", badges: [:], icons: [:]); save(DockOptions().padding(24).frame(width: 720).background(Color(white: 0.08)), "settings-off")
        book = DockBook(); book.on = true; k.pretend(book, apps: apps, folders: [], front: "", badges: [:], icons: icons); save(DockOptions().padding(24).frame(width: 720).background(Color(white: 0.08)), "settings-on")
    }
}
