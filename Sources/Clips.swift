import AppKit
import SwiftUI

/// A piece of text to paste again and again.
struct Snippet: Codable, Identifiable, Equatable {
    var id = UUID()
    var text: String, pinned = false
}

final class Snippets: ObservableObject {
    static let shared = Snippets()
    @Published private(set) var list: [Snippet] = []
    private static var file: URL { Store.folder.appendingPathComponent("snippets.json") }
    init() { list = (try? Data(contentsOf: Self.file)).flatMap { try? JSONDecoder().decode([Snippet].self, from: $0) } ?? [] }
    /// The pinned ones first.
    static func sorted(_ l: [Snippet]) -> [Snippet] { l.filter(\.pinned) + l.filter { !$0.pinned } }
    func add(_ text: String) {
        guard !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty, !list.contains(where: { $0.text == text }), list.count < 60 else { return }
        list = Self.sorted(list + [Snippet(text: text)]); save()
    }
    func pin(_ s: Snippet) { if let i = list.firstIndex(where: { $0.id == s.id }) { var l = list; l[i].pinned.toggle(); list = Self.sorted(l); save() } }
    func remove(_ s: Snippet) { list.removeAll { $0.id == s.id }; save() }
    private func save() {
        guard let d = try? JSONEncoder().encode(list) else { return }
        do { try d.write(to: Self.file, options: .atomic); try FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: Self.file.path) } catch { Log.add("Couldn't save the snippets") }
    }
}

/// What was copied, the snippets and the note on one page of the tray.
struct ClipsPage: View {
    var state: NotchState
    @ObservedObject var note: Note
    @ObservedObject private var snippets = Snippets.shared
    @ObservedObject private var gizmos = Gizmos.shared
    /// How much more room it takes than the page with only the copies.
    static let more: CGFloat = 10 + 30 + 10 + 84

    var body: some View {
        VStack(spacing: 10) {
            CopiesPage(state: state, copies: state.copies).frame(height: 154)
            ScrollView(.horizontal) {
                HStack(spacing: 8) {
                    Chip("Snippet", "plus") { keep() }.help("Keep what was copied last as a snippet")
                    ForEach(snippets.list) { s in
                        Chip(Self.short(s.text), s.pinned ? "pin.fill" : nil) { use(s) }
                            .contextMenu {
                                Button(s.pinned ? "Unpin" : "Pin") { withAnimation(.open) { snippets.pin(s) } }
                                Button("Remove") { withAnimation(.gap) { snippets.remove(s) } }
                            }.help(s.text)
                    }
                }
            }.scrollIndicators(.never).frame(height: 30)
            Group {
                if gizmos.keys { NotePage(note: note) }
                else {
                    Button { gizmos.keys = true } label: {
                        Text(note.text.isEmpty ? "Write something down. It stays here." : note.text).font(Letters.face(13)).foregroundStyle(note.text.isEmpty ? Color.dim : .white)
                            .lineLimit(3).multilineTextAlignment(.leading).padding(12).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading).modifier(Plate())
                    }.buttonStyle(Press(grow: 1.01))
                }
            }.frame(height: 84)
        }.onAppear { note.load() }
    }
    private static func short(_ s: String) -> String {
        let one = s.split(whereSeparator: \.isNewline).first.map(String.init) ?? s
        return one.count > 24 ? String(one.prefix(23)) + "\u{2026}" : one
    }
    private func keep() {
        guard let c = state.copies.list.first else { return state.did("Copy some text first", bad: true) }
        switch c.kind {
        case .text(let t), .link(let t):
            let had = snippets.list.count
            withAnimation(.open) { snippets.add(t) }
            // Otherwise the button would seem to do nothing.
            if snippets.list.count == had { state.did(snippets.list.contains { $0.text == t } ? "Already a snippet" : "No room for more", bad: true) }
        default: state.did("Only text can be a snippet", bad: true)
        }
    }
    private func use(_ s: Snippet) {
        state.use(Copy(kind: .text(s.text)))
        state.did("Copied", says: true)
    }
}
