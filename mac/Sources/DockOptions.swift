import AppKit
import SwiftUI
import UniformTypeIdentifiers

/// Everything about our dock, for the page Dock of the settings. As wide as the room it gets.
struct DockOptions: View {
    @ObservedObject private var keeper = DockKeeper.shared
    @ObservedObject private var modes = Modes.shared
    /// Permissions are given somewhere else, so they're looked up again when the person comes back.
    @State private var seen = DockWindows.seen
    private var book: DockBook { keeper.book }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            group { toggle("FaceNotch dock", "Apple's Dock hides while ours is on, and is back as it was when you switch ours off or quit.", \.on) }
            if book.on {
                Group { designs; place; colors; items; shows; apples; hint }.transition(.opacity)
            }
        }
        .animation(.open, value: book.on)
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in seen = DockWindows.seen }
    }
    /// Small pictures, all of them in sight.
    private var designs: some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 14), count: 4), spacing: 14) {
            ForEach(DockLook.all.indices, id: \.self) { n in
                let on = book.design == n
                Button { keeper.change { $0.design = n } } label: {
                    VStack(spacing: 8) {
                        DockSketch(look: DockLook.all[n]).frame(height: 72).clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
                            .overlay { RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(.white.opacity(0.12), lineWidth: 0.8) }
                            .overlay { if on { RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(.white, lineWidth: 1.8).padding(-4).transition(.scale(scale: 0.94).combined(with: .opacity)) } }
                        Text(DockLook.all[n].name).font(.system(size: 12, weight: on ? .semibold : .medium)).foregroundStyle(.white.opacity(on ? 1 : 0.7))
                    }.contentShape(Rectangle())
                }.buttonStyle(Press()).accessibilityLabel(DockLook.all[n].name).accessibilityAddTraits(on ? .isSelected : [])
            }
        }.padding(.vertical, 4).animation(.small, value: book.design)
    }
    private var place: some View {
        group {
            if !DockLook.all[book.design].stands { choice("Place", ["Bottom", "Left", "Right"], at(\.side)); line }
            if keeper.screens > 1 { choice("Screen", Desk.places(keeper.screens), screen); line }
            size; line
            row("Space between icons", nil) {
                Slide(value: Double(book.spacing - 50) / 170, tint: .white, live: false) { x in keeper.change { $0.spacing = 50 + Int((x * 17).rounded()) * 10 } }.frame(width: 170)
                Text("\(book.spacing)%").font(.system(size: 13)).monospacedDigit().foregroundStyle(Color.dim).frame(width: 44, alignment: .trailing)
            }; line
            row("Icon tint", "All icons in one color.") { Tones(none: "None", list: Tones.light, value: book.tint) { c in keeper.change { $0.tint = c } } }; line
            row("Trash", nil) { Segments(list: ["At the end", "At the start"], value: Binding(get: { keeper.book.trashFirst ? 1 : 0 }, set: { v in keeper.change { $0.trashFirst = v == 1 } })) }; line
            if DockLook.all[book.design].grow > 0 { toggle("Icons grow under the pointer", nil, \.grows); line }
            row("Showing", ["Slides away when a window, full screen app or game is under it.", "Stays on top of windows. It steps aside only in full screen.", "Comes when the pointer is at its edge."][book.showing]) { Segments(list: ["Smart hide", "Always show", "Only on hover"], value: at(\.showing)) }
        }
    }
    @ViewBuilder private var colors: some View {
        // One of the designs is only the icons.
        if DockLook.all[book.design].ground {
            group {
                row("Surface", "What it lies on.") {
                    Steps(list: ["Like the notch"] + Surface.offered.map(\.name), value: Binding(get: { keeper.book.surface.flatMap { Surface.offered.firstIndex(of: $0) }.map { $0 + 1 } ?? 0 }, set: { v in keeper.change { $0.surface = v > 0 && v <= Surface.offered.count ? Surface.offered[v - 1] : nil; $0.color = nil } }))
                }; line
                row("Color", "One of your own, in place of the surface.") { Tones(none: "None", list: Tones.dark, value: book.color) { c in keeper.change { $0.color = c } } }
            }
        }
    }
    /// What's kept in it, in its order.
    private var items: some View {
        let apps = keeper.apps.filter(\.kept), folders = keeper.folders.filter { $0.kind == .folder }
        return group {
            ForEach(apps) { i in thing(i, apps) { other in keeper.move(i.id, to: other.id) }; line }
            ForEach(folders) { i in
                thing(i, folders) { other in
                    keeper.change { b in
                        var l = b.folders ?? []
                        if let a = l.firstIndex(of: i.path), let z = l.firstIndex(of: other.path) { l.swapAt(a, z) }
                        b.folders = l
                    }
                }; line
            }
            row("Add to the dock", "Or drag it onto the dock.") {
                Chip("An app", "plus") { choose(folders: false) }
                Chip("A folder", "plus") { choose(folders: true) }
            }
        }
    }
    private func thing(_ i: DockItem, _ list: [DockItem], swap: @escaping (DockItem) -> Void) -> some View {
        let n = list.firstIndex(of: i) ?? 0
        return HStack(spacing: 10) {
            if let p = keeper.icons[i.id] { Image(decorative: p, scale: 1).resizable().frame(width: 24, height: 24) }
            Text(i.name).font(.system(size: 14, weight: .medium)).lineLimit(1)
            Spacer(minLength: 8)
            Chip("Earlier", "chevron.up") { if n > 0 { withAnimation(.small) { swap(list[n - 1]) } } }.disabled(n == 0).opacity(n == 0 ? 0.4 : 1)
            Chip("Later", "chevron.down") { if n + 1 < list.count { withAnimation(.small) { swap(list[n + 1]) } } }.disabled(n + 1 >= list.count).opacity(n + 1 >= list.count ? 0.4 : 1)
            if i.id != DockItem.finder { Chip("Remove") { withAnimation(.small) { keeper.keep(i, false) } } }
        }.foregroundStyle(.white).frame(height: 44)
    }
    private func choose(folders: Bool) {
        let p = NSOpenPanel(); p.allowsMultipleSelection = true; p.prompt = "Add"
        p.canChooseDirectories = folders; p.canChooseFiles = !folders
        if !folders { p.allowedContentTypes = [.application]; p.directoryURL = URL(fileURLWithPath: "/Applications") }
        NSApp.activate(ignoringOtherApps: true)
        p.begin { r in
            guard r == .OK else { return }
            if folders { DockKeeper.shared.addFolders(p.urls) } else { DockKeeper.shared.add(p.urls, before: nil) }
        }
    }
    private var shows: some View {
        group {
            toggle("Names of the apps", nil, \.names); line
            toggle("Windows of an app when you point at it", seen ? nil : "Without Screen Recording you see icons and names.", \.previews)
            if book.previews, !seen { row("Show real pictures of the windows", nil) { Chip("Allow") { Permits.shared.ask(.screen) } } }
            line
            toggle("Numbers on the icons", nil, \.badges)
            // Two of the designs are only the icons.
            if DockLook.all[book.design].parts {
                line
                toggle("What's playing", nil, \.song); line
                toggle("Wi-Fi, sound and battery", nil, \.signs); line
                if modes.style.search { toggle("Search", "A magnifier that opens the notch's search.", \.search); line }
                toggle("Time", nil, \.time); line
                toggle("Large clock", "In place of the small one.", \.bigClock); line
                toggle("Processor and memory rings", nil, \.rings); line
                toggle("Network speed", nil, \.net); line
                toggle("Free disk space", nil, \.disk); line
                toggle("Bell for the notifications", DockBell.there ? nil : "Needs Accessibility", \.bell)
            }
        }
    }
    private var apples: some View {
        group {
            toggle("Keep Apple's Dock away from the edge", "Otherwise it slides out when you touch the edge. Apple's Dock restarts once when you change this, and when ours goes on or off.", \.firm); line
            row("The apps from Apple's Dock", "Begin again with what's in there.") { Chip("Take over") { withAnimation(.open) { keeper.again() } } }
        }
    }
    private var hint: some View {
        Text("macOS keeps no room for our dock, so it makes way for windows instead. Drag an app or a folder onto the dock to add it, and off the dock to take it out. A right click beside the icons has ready sets.")
            .font(.system(size: 12)).foregroundStyle(Color.dim).fixedSize(horizontal: false, vertical: true).padding(.horizontal, 16)
    }

    // The pieces

    private func at<T>(_ k: WritableKeyPath<DockBook, T>) -> Binding<T> { Binding(get: { keeper.book[keyPath: k] }, set: { v in keeper.change { $0[keyPath: k] = v } }) }
    private var screen: Binding<Int> {
        let n = keeper.screens
        return Binding(get: { let s = keeper.book.screen; return s == 0 ? n : min(s, n) - 1 }, set: { i in keeper.change { $0.screen = i == n ? 0 : i + 1 } })
    }
    private var line: some View { Rectangle().fill(.white.opacity(0.08)).frame(height: 1) }
    private func group<C: View>(@ViewBuilder _ c: () -> C) -> some View {
        VStack(spacing: 0, content: c).padding(.horizontal, 16).background(RoundedRectangle(cornerRadius: 18, style: .continuous).fill(Color(red: 0.118, green: 0.118, blue: 0.137)))
    }
    private func row<C: View>(_ t: String, _ more: String?, @ViewBuilder _ control: () -> C) -> some View {
        HStack(spacing: 12) {
            VStack(alignment: .leading, spacing: 2) {
                Text(t).font(.system(size: 14, weight: .medium))
                if let more { Text(more).font(.system(size: 12)).foregroundStyle(Color.dim).fixedSize(horizontal: false, vertical: true) }
            }
            Spacer(minLength: 8)
            control()
        }.foregroundStyle(.white).padding(.vertical, 8).frame(minHeight: more == nil ? 48 : 54)
    }
    private func toggle(_ t: String, _ more: String?, _ k: WritableKeyPath<DockBook, Bool>) -> some View {
        row(t, more) { Toggle("", isOn: at(k)).labelsHidden().toggleStyle(Switch()).accessibilityLabel(t) }
    }
    private func choice(_ t: String, _ list: [String], _ v: Binding<Int>) -> some View { row(t, nil) { Segments(list: list, value: v) } }
    private var size: some View {
        row("Size", nil) {
            Slide(value: Double(book.size - 70) / 70, tint: .white, live: false) { x in keeper.change { $0.size = 70 + Int((x * 14).rounded()) * 5 } }.frame(width: 170)
            Text("\(book.size)%").font(.system(size: 13)).monospacedDigit().foregroundStyle(Color.dim).frame(width: 44, alignment: .trailing)
        }
    }
}

/// A design at the lower edge of a small desktop, with the same numbers as the real one.
struct DockSketch: View {
    var look: DockLook
    var fill = Color.black
    /// Without it, it lies on what's behind.
    var sky = true
    /// The edge it's at.
    var side = 0
    private static let tints: [Color] = [.cyan, .green, .orange, .purple]
    var body: some View {
        if look.stands || side != 0 { standing } else { lying }
    }
    @ViewBuilder private var back: some View { if sky { dusk } else { Color.clear } }
    private var dusk: LinearGradient { LinearGradient(colors: [Color(red: 0.36, green: 0.36, blue: 0.62), Color(red: 0.72, green: 0.5, blue: 0.62)], startPoint: .topLeading, endPoint: .bottomTrailing) }
    /// The one at the left edge.
    private var standing: some View {
        ZStack(alignment: side == 2 ? .trailing : .leading) {
            back
            Rectangle().fill(fill).frame(width: look.tall * 0.3)
                .overlay { VStack(spacing: 3) { ForEach(Self.tints.indices, id: \.self) { tile(look.icon * 0.3, Self.tints[$0]) } } }
        }.accessibilityHidden(true)
    }
    private var lying: some View {
        GeometryReader { g in
            let k: CGFloat = 0.3, ids = Self.tints.indices.map { "\($0)" }
            let words: [String: CGFloat] = look.kind == .classic ? ["0": 46 * k, "1": 34 * k] : [:]
            let parts: [(String, CGFloat)] = [(DockRow.song, (look.cover + 44) * k), (DockRow.time, 40 * k)]
            let r = DockRow(apps: ids, parts: parts, words: words, look: look, room: g.size.width - 2 * look.edge * k, k: k)
            let from = (g.size.width - r.total) / 2, base = g.size.height - look.edge * k, mid = base - look.tall * k / 2
            ZStack(alignment: .topLeading) {
                back
                if look.ground {
                    ForEach(r.plates.indices, id: \.self) { n in
                        let p = r.plates[n], long = p.upperBound - p.lowerBound
                        if look.flare > 0 {
                            DockShape(side: 0, corner: look.corner * k, flare: look.flare * k, at: 0, high: 0, half: 1, room: 0).fill(fill).frame(width: long + 2 * look.flare * k, height: look.tall * k).position(x: from + p.lowerBound + long / 2, y: mid)
                        } else { RoundedRectangle(cornerRadius: look.corner * k, style: .continuous).fill(fill).frame(width: long, height: look.tall * k).position(x: from + p.lowerBound + long / 2, y: mid) }
                    }
                }
                ForEach(r.cells) { c in piece(c, k).position(x: from + c.at + c.long / 2, y: mid) }
            }
        }.accessibilityHidden(true)
    }
    @ViewBuilder private func piece(_ c: DockRow.Cell, _ k: CGFloat) -> some View {
        if c.id.hasPrefix("|line") { Rectangle().fill(.white.opacity(0.3)).frame(width: 0.5, height: look.line * k) }
        else if c.id == DockRow.song {
            HStack(spacing: 8 * k) { tile(look.cover * k, .indigo); bars(36 * k) }.frame(width: c.long, alignment: .leading)
        } else if c.id == DockRow.time { bars(c.long) }
        else {
            HStack(spacing: 8 * k) {
                tile(look.icon * k, Int(c.id).map { Self.tints[$0] } ?? .gray)
                if c.word > 0 { Capsule().fill(.white.opacity(0.7)).frame(width: c.word, height: 5 * k) }
            }.frame(width: c.long, alignment: .leading)
        }
    }
    private func tile(_ s: CGFloat, _ c: Color) -> some View { RoundedRectangle(cornerRadius: s * 0.26, style: .continuous).fill(c.gradient).frame(width: s, height: s) }
    private func bars(_ w: CGFloat) -> some View {
        VStack(alignment: .leading, spacing: 2.5) { Capsule().fill(.white.opacity(0.85)).frame(width: w, height: 2.5); Capsule().fill(.white.opacity(0.45)).frame(width: w * 0.7, height: 2.5) }
    }
}
