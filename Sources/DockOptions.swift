import SwiftUI

/// Everything about our dock, for the page Dock of the settings. As wide as the room it gets.
struct DockOptions: View {
    @ObservedObject private var keeper = DockKeeper.shared
    /// Permissions are given somewhere else, so they're looked up again when the person comes back.
    @State private var seen = DockWindows.seen
    private var book: DockBook { keeper.book }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            group { toggle("FaceNotch dock", "Apple's Dock hides while ours is on, and is back as it was when you switch ours off or quit.", \.on) }
            if book.on {
                Group { designs; place; shows; apples; hint }.transition(.opacity)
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
            if DockLook.all[book.design].grow > 0 { toggle("Icons grow under the pointer", nil, \.grows); line }
            if !book.hides { toggle("Hide behind windows", "While one reaches over its place. It comes back when you go to the edge.", \.clears); line }
            toggle("Always hide by itself", "It comes back when you go to the edge.", \.hides)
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
private struct DockSketch: View {
    var look: DockLook
    private static let tints: [Color] = [.cyan, .green, .orange, .purple]
    var body: some View {
        if look.stands { standing } else { lying }
    }
    private var sky: LinearGradient { LinearGradient(colors: [Color(red: 0.36, green: 0.36, blue: 0.62), Color(red: 0.72, green: 0.5, blue: 0.62)], startPoint: .topLeading, endPoint: .bottomTrailing) }
    /// The one at the left edge.
    private var standing: some View {
        ZStack(alignment: .leading) {
            sky
            Rectangle().fill(.black).frame(width: look.tall * 0.3)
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
                sky
                if look.ground {
                    ForEach(r.plates.indices, id: \.self) { n in
                        let p = r.plates[n], long = p.upperBound - p.lowerBound
                        if look.flare > 0 {
                            DockShape(side: 0, corner: look.corner * k, flare: look.flare * k, at: 0, high: 0, half: 1, room: 0).fill(.black).frame(width: long + 2 * look.flare * k, height: look.tall * k).position(x: from + p.lowerBound + long / 2, y: mid)
                        } else { RoundedRectangle(cornerRadius: look.corner * k, style: .continuous).fill(.black).frame(width: long, height: look.tall * k).position(x: from + p.lowerBound + long / 2, y: mid) }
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
