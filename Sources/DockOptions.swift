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
                Group { place; shows; apples; hint }.transition(.opacity)
            }
        }
        .animation(.open, value: book.on)
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in seen = DockWindows.seen }
    }
    private var place: some View {
        group {
            choice("Place", ["Bottom", "Left", "Right"], at(\.side)); line
            if keeper.screens > 1 { choice("Screen", Desk.places(keeper.screens), screen); line }
            size; line
            toggle("Hide by itself", "It comes back when you go to the edge.", \.hides)
        }
    }
    private var shows: some View {
        group {
            toggle("Names of the apps", nil, \.names); line
            toggle("Windows of an app when you point at it", seen ? nil : "Without Screen Recording you see icons and names.", \.previews)
            if book.previews, !seen { row("Show real pictures of the windows", nil) { Chip("Allow") { Permits.shared.ask(.screen) } } }
            line
            toggle("Numbers on the icons", nil, \.badges); line
            toggle("What's playing", nil, \.song); line
            toggle("Wi-Fi, sound and battery", nil, \.signs); line
            toggle("Time", nil, \.time)
        }
    }
    private var apples: some View {
        group {
            toggle("Keep Apple's Dock away from the edge", "Otherwise it slides out when you touch the edge. Apple's Dock restarts once when you change this, and when ours goes on or off.", \.firm); line
            row("The apps from Apple's Dock", "Begin again with what's in there.") { Chip("Take over") { withAnimation(.open) { keeper.again() } } }
        }
    }
    private var hint: some View {
        Text("macOS keeps no room for our dock, so a window that fills the screen reaches under it. Hide by itself helps. Drag an app onto the dock to add it, and off the dock to take it out.")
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
