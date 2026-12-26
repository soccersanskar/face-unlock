import AppKit
import SwiftUI

/// Sums, with the keys on screen or those of the keyboard. It counts the same way as the search does.
struct Calculator: View {
    var state: NotchState
    @State private var typed = ""
    private static let keys = [["C", "(", ")", "\u{00F7}"], ["7", "8", "9", "\u{00D7}"], ["4", "5", "6", "-"], ["1", "2", "3", "+"], ["0", ".", "\u{232B}", "="]]
    static let height: CGFloat = 268   // field 38, answer 30, five rows of 32 and the gaps
    private var answer: String? { Finder.sum(typed) }
    private var mark: String { Locale.current.decimalSeparator ?? "." }
    var body: some View {
        VStack(spacing: 8) {
            KeyField($typed, prompt: "Type a sum", symbol: "equal") { take() }
            Button { copy() } label: {
                Text(answer ?? " ").font(Letters.face(22, .semibold)).monospacedDigit().lineLimit(1).minimumScaleFactor(0.5).frame(maxWidth: .infinity, alignment: .trailing).frame(height: 30).padding(.horizontal, 6).contentShape(Rectangle())
            }.buttonStyle(Press()).disabled(answer == nil).help("Click to copy")
            VStack(spacing: 6) {
                ForEach(Self.keys, id: \.self) { row in
                    HStack(spacing: 6) {
                        ForEach(row, id: \.self) { k in
                            Button { press(k) } label: {
                                Text(k == "." ? mark : k).font(Letters.face(14, .semibold)).frame(maxWidth: .infinity).frame(height: 32).modifier(Plate(corner: 12, on: k == "="))
                            }.buttonStyle(Press(tile: true))
                        }
                    }
                }
            }
        }
    }
    private func press(_ k: String) {
        switch k {
        case "C": typed = ""
        case "\u{232B}": if !typed.isEmpty { typed.removeLast() }
        case "=": take()
        case ".": typed += mark
        default: typed += k
        }
    }
    /// The answer becomes what's counted on with.
    private func take() {
        guard let a = answer else { return }
        typed = a.replacingOccurrences(of: Locale.current.groupingSeparator ?? ",", with: "")
    }
    private func copy() {
        guard let a = answer else { return }
        NSPasteboard.general.clearContents(); NSPasteboard.general.setString(a, forType: .string)
        state.did("\(a) copied", says: true)
    }
}
