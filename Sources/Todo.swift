import SwiftUI

/// Something to do, to be ticked off.
struct Todo: Codable, Identifiable, Equatable {
    var id = UUID()
    var text: String
}

final class Todos: ObservableObject {
    static let shared = Todos()
    @Published private(set) var list: [Todo] = [] { didSet { if let d = try? JSONEncoder().encode(list) { UserDefaults.standard.set(d, forKey: "todos") } } }
    init() { list = UserDefaults.standard.data(forKey: "todos").flatMap { try? JSONDecoder().decode([Todo].self, from: $0) } ?? [] }
    func add(_ text: String) {
        let t = text.trimmingCharacters(in: .whitespacesAndNewlines)
        if !t.isEmpty, list.count < 50 { list.append(Todo(text: t)) }
    }
    func done(_ t: Todo) { list.removeAll { $0.id == t.id } }
}

/// The next thing to do. The circle ticks it off, the rest opens the list.
struct TodoRow: View {
    var open: () -> Void
    @ObservedObject private var todos = Todos.shared
    var body: some View {
        HStack(spacing: 10) {
            if let t = todos.list.first { Button { withAnimation(.gap) { todos.done(t) } } label: { Image(systemName: "circle").font(.system(size: 16, weight: .medium)).frame(width: 24, height: 30) }.buttonStyle(Press()).help("Done") }
            Button(action: open) {
                HStack {
                    Text(todos.list.first?.text ?? "Add something to do").font(Letters.face(12.5, .semibold)).foregroundStyle(todos.list.isEmpty ? Color.dim : .white).lineLimit(1)
                    Spacer()
                    if todos.list.count > 1 { Text("\(todos.list.count - 1) more").font(Letters.face(11.5)).foregroundStyle(Color.dim) }
                }.contentShape(Rectangle())
            }.buttonStyle(Press(grow: 1.01))
        }.padding(.horizontal, 12).frame(height: 42).modifier(Plate())
    }
}

struct TodoPage: View {
    @ObservedObject private var todos = Todos.shared
    @State private var typed = ""
    var body: some View {
        VStack(spacing: 8) {
            KeyField($typed, prompt: "What needs doing?", symbol: "plus") { withAnimation(.open) { todos.add(typed) }; typed = "" }
            if todos.list.isEmpty { Empty(symbol: "checklist", title: "All done", detail: "Click the line above to add something.") }
            else {
                ScrollView {
                    VStack(spacing: 6) {
                        ForEach(todos.list) { t in
                            Button { withAnimation(.gap) { todos.done(t) } } label: {
                                HStack(spacing: 10) { Image(systemName: "circle").font(.system(size: 15, weight: .medium)).foregroundStyle(Color.dim); Text(t.text).font(Letters.face(12.5, .semibold)).lineLimit(1); Spacer() }
                                    .padding(.horizontal, 12).frame(height: 36).modifier(Plate(corner: 12))
                            }.buttonStyle(Press(grow: 1.01)).help("Tick it off").transition(.opacity)
                        }
                    }
                }.scrollIndicators(.never)
            }
        }
    }
}
