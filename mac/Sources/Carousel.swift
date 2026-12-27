import SwiftUI

/// All wallpapers in one row to leaf through. The one in the middle is the largest. A click does what it does in its section:
/// one that can move goes on the desktop moving.
struct WallCarousel: View {
    var state: NotchState
    @ObservedObject var paper = Wallpaper.shared
    @State private var at: String?
    @Environment(\.accessibilityReduceMotion) private var calm
    private static let wide: CGFloat = 264

    var body: some View {
        let all = Scenery.all, flat = calm && !Glide.always
        GeometryReader { g in
            ScrollView(.horizontal) {
                LazyHStack(spacing: 14) {
                    ForEach(all, id: \.id) { w in
                        WallTile(s: w, state: state, paper: paper).frame(width: Self.wide, height: 165)
                            .scrollTransition(.interactive) { c, phase in c.scaleEffect(flat || phase.isIdentity ? 1 : 0.86).opacity(phase.isIdentity ? 1 : 0.55) }
                    }
                }.scrollTargetLayout()
            }
            .scrollIndicators(.never).scrollTargetBehavior(.viewAligned).scrollPosition(id: $at, anchor: .center)
            // So that the first and the last one can stand in the middle too.
            .contentMargins(.horizontal, max(0, (g.size.width - Self.wide) / 2), for: .scrollContent)
        }
        .frame(height: 173)
        .overlay(alignment: .leading) { arrow("chevron.left", -1, "Earlier wallpapers") }
        .overlay(alignment: .trailing) { arrow("chevron.right", 1, "More wallpapers") }
        .onAppear { if at == nil { at = all.first { $0.kept == paper.name }?.id ?? all.first?.id } }
    }
    private func arrow(_ symbol: String, _ by: Int, _ help: String) -> some View {
        Button {
            let all = Scenery.all
            guard !all.isEmpty else { return }
            let now = all.firstIndex { $0.id == at } ?? 0
            withAnimation(.small) { at = all[max(0, min(all.count - 1, now + by))].id }
        } label: {
            Image(systemName: symbol).font(.system(size: 11, weight: .bold)).foregroundStyle(.white).frame(width: 28, height: 28).background(Circle().fill(.black.opacity(0.6))).contentShape(Circle())
        }.buttonStyle(Press()).help(help).accessibilityLabel(help).padding(.horizontal, 4)
    }
}
