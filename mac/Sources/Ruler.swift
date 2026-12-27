import SwiftUI

/// Sets the timer by dragging a ruler under a mark in the middle, one tick for a minute.
struct RulerTimer: View {
    @ObservedObject var timer: Countdown
    @AppStorage("gizmo.minutes") private var kept = 10
    @State private var from: Int?
    @State private var live: Int?
    @Environment(\.style) private var style
    private static let step: CGFloat = 8, most = 180
    static func minutes(_ start: Int, _ dragged: CGFloat) -> Int { max(1, min(most, start - Int((dragged / step).rounded()))) }
    private var now: Int { live ?? max(1, min(Self.most, kept)) }

    var body: some View {
        VStack(spacing: 6) {
            Text("\(now) min").font(Letters.face(28, .semibold)).monospacedDigit().rolls(now, live: from != nil).frame(height: 32)
            Canvas { c, size in
                let mid = size.width / 2, reach = Int(mid / Self.step) + 1
                for m in max(0, now - reach)...min(Self.most, now + reach) {
                    let x = mid + CGFloat(m - now) * Self.step, five = m % 5 == 0, fade = 1 - min(1, abs(x - mid) / mid)
                    c.fill(Path(roundedRect: CGRect(x: x - 0.75, y: 0, width: 1.5, height: five ? 18 : 10), cornerRadius: 0.75), with: .color(.white.opacity(0.15 + 0.55 * fade)))
                    if m % 10 == 0 { c.draw(Text("\(m)").font(.system(size: 9.5, weight: .semibold)).foregroundColor(.white.opacity(0.2 + 0.5 * fade)), at: CGPoint(x: x, y: 28)) }
                }
            }
            .frame(height: 36)
            .overlay(alignment: .top) { Capsule().fill(style.tint).frame(width: 3, height: 22) }
            .contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0)
                .onChanged { d in let s = from ?? now; from = s; live = Self.minutes(s, d.translation.width) }
                .onEnded { _ in kept = now; from = nil; live = nil })
            .accessibilityElement().accessibilityLabel("Minutes").accessibilityValue("\(now)")
            .accessibilityAdjustableAction { d in kept = max(1, min(Self.most, now + (d == .increment ? 1 : -1))) }
            HStack(spacing: 8) {
                ForEach(PresetRow.minutes, id: \.self) { m in Chip("\(m) min", on: now == m) { withAnimation(.small) { kept = m } } }
                Spacer(minLength: 0)
                Chip("Start", "play.fill", on: true) { withAnimation(.open) { timer.start(Double(now * 60)) } }
            }.frame(height: 30)
        }
    }
}
