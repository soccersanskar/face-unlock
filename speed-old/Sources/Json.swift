import Foundation

/// JSON that keeps everything as it was written: the order of the names, the numbers and the way texts are quoted.
/// For changing a small part of a settings file that belongs to someone else.
indirect enum Json: Equatable {
    case object([Pair]), array([Json]), raw(String)
    struct Pair: Equatable { var name: String; var value: Json }

    static func text(_ s: String) -> Json { .raw(quote(s)) }
    static func quote(_ s: String) -> String {
        guard let d = try? JSONSerialization.data(withJSONObject: s, options: [.fragmentsAllowed, .withoutEscapingSlashes]) else { return "\"\"" }
        return String(decoding: d, as: UTF8.self)
    }
    var text: String? {
        guard case .raw(let r) = self, r.hasPrefix("\"") else { return nil }
        return try? JSONSerialization.jsonObject(with: Data(r.utf8), options: .fragmentsAllowed) as? String
    }
    var list: [Json]? { get { if case .array(let l) = self { return l }; return nil } }
    var isObject: Bool { if case .object = self { return true }; return false }

    subscript(_ name: String) -> Json? {
        get { if case .object(let p) = self { return p.last { $0.name == name }?.value }; return nil }
        set {
            guard case .object(var p) = self else { return }
            if let v = newValue { if let i = p.lastIndex(where: { $0.name == name }) { p[i].value = v } else { p.append(Pair(name: name, value: v)) } }
            else { p.removeAll { $0.name == name } }
            self = .object(p)
        }
    }

    // MARK: Reading

    /// Nil if it isn't proper JSON.
    init?(_ s: String) {
        let d = Data(s.utf8)
        // Apple's reader decides whether it's allowed, this one only keeps the form.
        guard (try? JSONSerialization.jsonObject(with: d, options: .fragmentsAllowed)) != nil else { return nil }
        var r = Reader(b: [UInt8](d))
        guard let v = r.value(0) else { return nil }
        self = v
    }

    private struct Reader {
        let b: [UInt8]
        var i = 0
        init(b: [UInt8]) { self.b = b; if b.starts(with: [0xEF, 0xBB, 0xBF]) { i = 3 } }
        mutating func space() { while i < b.count, [32, 9, 10, 13].contains(b[i]) { i += 1 } }
        mutating func take(_ c: Character) -> Bool { space(); if i < b.count, b[i] == c.asciiValue { i += 1; return true }; return false }
        mutating func string() -> String? {
            space()
            guard i < b.count, b[i] == 34 else { return nil }
            let from = i
            i += 1
            while i < b.count, b[i] != 34 { i += b[i] == 92 ? 2 : 1 }
            guard i < b.count else { return nil }
            i += 1
            return String(decoding: b[from..<i], as: UTF8.self)
        }
        mutating func value(_ deep: Int) -> Json? {
            guard deep < 200 else { return nil }
            space()
            guard i < b.count else { return nil }
            if take("{") {
                var p: [Pair] = []
                if take("}") { return .object(p) }
                repeat {
                    guard let raw = string(), let name = Json.raw(raw).text, take(":"), let v = value(deep + 1) else { return nil }
                    p.append(Pair(name: name, value: v))
                } while take(",")
                return take("}") ? .object(p) : nil
            }
            if take("[") {
                var l: [Json] = []
                if take("]") { return .array(l) }
                repeat { guard let v = value(deep + 1) else { return nil }; l.append(v) } while take(",")
                return take("]") ? .array(l) : nil
            }
            if b[i] == 34 { return string().map { .raw($0) } }
            let from = i
            while i < b.count, ![32, 9, 10, 13, 44, 93, 125].contains(b[i]) { i += 1 }
            return i > from ? .raw(String(decoding: b[from..<i], as: UTF8.self)) : nil
        }
    }

    // MARK: Writing

    func written(_ inset: String = "") -> String {
        let more = inset + "  "
        switch self {
        case .raw(let s): return s
        case .array(let l): return l.isEmpty ? "[]" : "[\n" + l.map { more + $0.written(more) }.joined(separator: ",\n") + "\n" + inset + "]"
        case .object(let p): return p.isEmpty ? "{}" : "{\n" + p.map { more + Self.quote($0.name) + ": " + $0.value.written(more) }.joined(separator: ",\n") + "\n" + inset + "}"
        }
    }
}
