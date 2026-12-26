import AppKit
import SwiftUI

/// Tests of what the lists share, and pictures of it.
enum ListsChecks {
    static func run(_ check: (Bool, String) -> Void) {
        // Sorting and coming back
        check(Places.move([1, 2, 3, 4], 1, to: 3) == [2, 3, 1, 4] && Places.move([1, 2, 3, 4], 4, to: 2) == [1, 4, 2, 3] && Places.move([1, 2], 1, to: 1) == [1, 2] && Places.move([1, 2], 9, to: 1) == [1, 2], "a row goes where another one is")
        check(Places.back(["b", "d"], [(at: 2, one: "c"), (at: 0, one: "a")]) == ["a", "b", "c", "d"] && Places.back(["a"], [(at: 0, one: "a"), (at: 7, one: "z")]) == ["a", "z"], "rows come back to their old places, once")

        // Undo
        let undo = Undo()
        var said: [String] = []
        undo.keep(.note) { said.append("first") }; undo.keep(.note) { said.append("second") }; undo.keep(.shelf) { said.append("file") }
        undo.back(.note); undo.back(.note); undo.back(.note)
        check(said == ["second", "first"] && !undo.can(.note) && undo.can(.shelf), "undo takes the last thing first, and each only once")

        let c = Copies()
        c.add(.text("one")); c.add(.text("two")); c.add(.text("three"))
        let two = c.list[1]
        c.pin(two); c.remove(two); Undo.shared.back(.copies)
        check(c.list.count == 3 && c.list.first?.id == two.id && c.pinned.contains(two.id), "a copy comes back, and stays in front")
        c.clear(); let left = c.list.count
        Undo.shared.back(.copies)
        check(left == 1 && c.list.map(\.words) == ["two", "three", "one"], "cleared copies come back")
        c.remove(two); c.add(.text("two")); Undo.shared.back(.copies)
        check(c.list.filter { $0.words == "two" }.count == 1, "a copy doesn't come back twice")

        let r = Reminders(nil), now = Date()
        _ = r.add("Call home", at: now.addingTimeInterval(7200), now); _ = r.add("Water the plants", at: now.addingTimeInterval(3600), now)
        r.remove(r.list[0]); let one = r.list.count; Undo.shared.back(.reminders)
        check(one == 1 && r.list.map(\.text) == ["Water the plants", "Call home"], "a reminder comes back in its place")
        r.list.forEach { r.remove($0) }

        // Swiping
        check(Swipe.does(-60, 128) && !Swipe.does(-50, 128) && !Swipe.does(60, 128) && !Swipe.does(-60, 0) && Swipe.shown(-90) == -90 && Swipe.shown(800) == 8, "a swipe does it past 40 percent, one way only")
        check(FileStack.turn(0) == 0 && FileStack.turn(1) == -5 && FileStack.turn(2) == 5 && FileStack.x(1, of: 3, false) == 0 && FileStack.x(2, of: 3, true) - FileStack.x(0, of: 3, true) == 28 && FileStack.x(1, of: 2, true) - FileStack.x(0, of: 2, true) == 28, "files lie on each other and spread by 28 points")

        // Notifications
        func note(_ n: String) -> Pop { Pop(symbol: "bell.fill", left: n, right: "Hello", kind: .card, app: "", from: "Mail") }
        let rain = Pop(symbol: "cloud.rain.fill", left: "Rain is on its way", kind: .card), a = note("Anna"), b = note("Ben")
        check(Pile.behind(nil, [], a).isEmpty && Pile.behind(rain, [], a).isEmpty && Pile.behind(a, [b], rain).isEmpty && Pile.behind(a, [], a).isEmpty, "one notification alone stays alone")
        var pile: [Pop] = [], front = note("0")
        for i in 1...7 { let n = note("\(i)"); pile = Pile.behind(front, pile, n); front = n }
        check(pile.map(\.left) == ["6", "5", "4", "3"] && Pile.behind(front, pile, note("5")).map(\.left) == ["7", "6", "4", "3"], "several lie behind the newest, four at most and none twice")
        check(Pile.height(0) == 0 && Pile.height(2) == 2 * Pile.row + Pile.foot, "the notch grows by what's spread")
        let s = NotchState(); s.pop = b; s.pile = [a]
        let flat = s.size.height; s.hover = true
        let wide = s.size.height; s.toss(b)
        check(wide - flat == Pile.height(1) && s.pop == a && s.pile.isEmpty, "the next one comes to the front")
        s.pile = [b]; s.pop = nil
        check(s.pile.isEmpty, "all of them go together")
    }

    private struct Sheet: View {
        var state: NotchState
        private let files = ["/etc/hosts", "/Applications", "/System/Applications/Notes.app"].map { URL(fileURLWithPath: $0) }
        var body: some View {
            VStack(spacing: 40) {
                ZStack(alignment: .top) {
                    let shape = NotchShape(top: 14, bottom: 24)
                    PileEdges(shape: shape, count: 2, spread: false)
                    shape.fill(.black)
                    if let p = state.pop { CardView(pop: p, tint: .white).padding(.top, 6) }
                }.frame(width: 448, height: 90)
                HStack(spacing: 60) { FileStack(files: files, spread: false); FileStack(files: files, spread: true) }.frame(width: 420, height: 90).background(Color.black)
            }.padding(40).background(LinearGradient(colors: [.teal, .indigo], startPoint: .top, endPoint: .bottom)).foregroundStyle(.white).environment(\.colorScheme, .dark).environment(\.style, state.style)
        }
    }
    /// A pile of notifications, and files on each other and spread. Not the rows themselves: those need a window.
    @MainActor static func pictures(_ out: String) {
        let flat = Alive.flat; Alive.flat = true; defer { Alive.flat = flat }
        let s = NotchState(); s.pop = Pop(symbol: "bell.fill", left: "Anna", right: "Lunch at noon?", kind: .card, app: "", from: "Messages")
        let r = ImageRenderer(content: Sheet(state: s)); r.scale = 2
        if let i = r.cgImage { try? NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(out)/lists.png")) }
    }
}
