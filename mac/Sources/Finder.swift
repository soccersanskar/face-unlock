import AppKit
import CoreServices
import SwiftUI

/// Something that was found: an app, a file, the answer to a sum, or the offer to ask Claude.
struct Found: Identifiable, Equatable {
    enum Kind { case app, file, sum, ask }
    var id: String { open + name }
    var kind: Kind, name: String, more: String
    /// Its path. For a sum it's the answer, which is copied.
    var open: String
}

/// Finds apps and files by a few letters of their name.
enum Finder {
    /// How well a name fits what was typed. 0 is not at all.
    static func fit(_ name: String, _ typed: String) -> Double {
        let n = plain(name), t = plain(typed)
        if t.isEmpty || n.isEmpty { return 0 }
        if n == t { return 100 }
        let shorter = 5 * Double(t.count) / Double(n.count)
        if n.hasPrefix(t) { return 80 + shorter }
        let words = n.split { " -_.()".contains($0) }, asked = t.split(separator: " ")
        // Every word that was typed starts a word of the name, in any order.
        if asked.allSatisfy({ a in words.contains { $0.hasPrefix(a) } }) { return 60 + shorter }
        if t.count > 1, t.count < 6, String(words.compactMap(\.first)).hasPrefix(t) { return 50 + shorter } // vsc for Visual Studio Code
        if t.count > 2, n.contains(t) { return 30 + shorter }
        return 0
    }
    /// Without capitals and accents.
    private static func plain(_ s: String) -> String { s.trimmingCharacters(in: .whitespacesAndNewlines).folding(options: [.caseInsensitive, .diacriticInsensitive], locale: nil).lowercased() }

    /// The best first. What has often been opened from here moves up.
    static func best(_ all: [Found], _ typed: String, used: [String: Int], most: Int) -> [Found] {
        let fits = all.map { f in (f, fit(f.name, typed)) }.filter { $0.1 > 0 }.map { ($0.0, $0.1 + Double(min(18, 4 * (used[$0.0.open] ?? 0)))) }
        return fits.sorted { a, b in a.1 != b.1 ? a.1 > b.1 : a.0.name.count != b.0.name.count ? a.0.name.count < b.0.name.count : a.0.name < b.0.name }.prefix(most).map(\.0)
    }

    /// What Spotlight is asked for: files with words that start like these. Only letters and digits go in, so nothing that was typed can change the question itself.
    static func query(_ typed: String) -> String? {
        let words = typed.split { !$0.isLetter && !$0.isNumber }.prefix(6)
        if words.reduce(0, { $0 + $1.count }) < 2 { return nil }
        return words.map { "kMDItemFSName == \"\($0)*\"cdw" }.joined(separator: " && ")
    }

    /// The answer to a sum such as 12*(3+4.5), or nil if it isn't one.
    static func sum(_ typed: String, _ here: Locale = .current) -> String? {
        var t = typed.trimmingCharacters(in: .whitespacesAndNewlines)
        while t.hasSuffix("=") { t.removeLast() }
        t = t.replacingOccurrences(of: "×", with: "*").replacingOccurrences(of: "÷", with: "/").replacingOccurrences(of: " ", with: "")
        t = here.decimalSeparator == "," ? t.replacingOccurrences(of: ",", with: ".") : t.replacingOccurrences(of: ",", with: "")
        let s = Array(t.utf8), digits = UInt8(ascii: "0")...UInt8(ascii: "9"), dot = UInt8(ascii: ".")
        func number(_ c: UInt8) -> Bool { digits.contains(c) || c == dot }
        guard (3...80).contains(s.count), s.contains(where: digits.contains), !s.dropFirst().allSatisfy(number), s.allSatisfy({ number($0) || "+-*/^()%".utf8.contains($0) }) else { return nil }
        var at = 0, bad = false
        func take(_ c: Character) -> Bool { if at < s.count, s[at] == c.asciiValue { at += 1; return true }; return false }
        func plus() -> Double { var x = times(); while true { if take("+") { x += times() } else if take("-") { x -= times() } else { return x } } }
        func times() -> Double { var x = sign(); while true { if take("*") { x *= sign() } else if take("/") { x /= sign() } else { return x } } }
        func sign() -> Double { take("-") ? -sign() : power() }
        func power() -> Double { let x = one(); return take("^") ? pow(x, sign()) : x }
        func one() -> Double {
            var x = 0.0
            if take("(") { x = plus(); if !take(")") { bad = true } } else {
                let from = at
                while at < s.count, number(s[at]) { at += 1 }
                if let v = Double(String(decoding: s[from..<at], as: UTF8.self)) { x = v } else { bad = true }
            }
            while take("%") { x /= 100 }
            return x
        }
        let answer = plus()
        guard !bad, at == s.count, answer.isFinite else { return nil }
        let f = NumberFormatter()
        f.locale = here; f.numberStyle = .decimal; f.maximumFractionDigits = 10
        return f.string(from: NSNumber(value: answer))
    }

    // MARK: On this Mac

    static func apps() -> [Found] {
        let files = FileManager.default
        var found: [String: Found] = [:]
        func add(_ path: String) {
            let name = files.displayName(atPath: path).replacingOccurrences(of: ".app", with: "")
            if found[name] == nil { found[name] = Found(kind: .app, name: name, more: "App", open: path) }
        }
        // Some makers put theirs in a folder of their own, or one deeper. Nothing inside an app is looked at.
        func look(_ folder: String, _ deeper: Int) {
            for n in (try? files.contentsOfDirectory(atPath: folder)) ?? [] where !n.hasPrefix(".") {
                let p = folder + "/" + n
                if n.hasSuffix(".app") { add(p) } else if deeper > 0 { look(p, deeper - 1) }
            }
        }
        for folder in ["/Applications", NSHomeDirectory() + "/Applications", "/System/Applications"] { look(folder, 2) }
        // Screen Sharing and its kind live here. Safari is apart from the others on newer Macs.
        look("/System/Library/CoreServices/Applications", 0)
        if files.fileExists(atPath: "/Applications/Safari.app") { add("/Applications/Safari.app") }
        add("/System/Library/CoreServices/Finder.app")
        return Array(found.values)
    }

    /// Files by name, from Spotlight. It waits for the answer, so never on the main thread.
    static func files(_ typed: String) -> [Found] {
        guard let question = query(typed), let q = MDQueryCreate(kCFAllocatorDefault, question as CFString, nil, [kMDItemContentModificationDate as Any] as CFArray) else { return [] }
        MDQuerySetSearchScope(q, [kMDQueryScopeHome as Any] as CFArray, 0)
        MDQuerySetSortOptionFlagsForAttribute(q, kMDItemContentModificationDate, UInt32(kMDQueryReverseSortOrderFlag.rawValue))
        MDQuerySetMaxCount(q, 60)
        guard MDQueryExecute(q, CFOptionFlags(kMDQuerySynchronous.rawValue)) else { return [] }
        var all: [Found] = []
        for i in 0..<MDQueryGetResultCount(q) {
            guard let raw = MDQueryGetResultAtIndex(q, i), let path = MDItemCopyAttribute(Unmanaged<MDItem>.fromOpaque(raw).takeUnretainedValue(), kMDItemPath) as? String else { continue }
            if path.hasSuffix(".app") || path.hasPrefix(NSHomeDirectory() + "/Library/") || path.contains("/node_modules/") || path.contains("/.") { continue }
            all.append(file(path))
            if all.count == 20 { break }
        }
        return all
    }
    static func file(_ path: String) -> Found {
        let u = URL(fileURLWithPath: path)
        return Found(kind: .file, name: u.lastPathComponent, more: u.deletingLastPathComponent().lastPathComponent, open: path)
    }
}

/// The box to open an app or a file in, to do a sum, or to ask Claude.
final class Search: ObservableObject {
    @Published var typed = "" { didSet { if typed != oldValue { look() } } }
    @Published private(set) var found: [Found] = []
    /// The one that Return opens.
    @Published var chosen = 0
    static let most = 5
    private var apps: [Found] = [], files: [Found] = [], turn = 0, read = Date.distantPast, still = false
    private let queue = DispatchQueue(label: "search", qos: .userInitiated)
    private var used: [String: Int] { get { UserDefaults.standard.dictionary(forKey: "used") as? [String: Int] ?? [:] } set { UserDefaults.standard.set(newValue, forKey: "used") } }

    func begin() {
        if still { return }
        typed = ""; files = []; look()
        if Date().timeIntervalSince(read) < 60 { return }
        read = Date()
        queue.async { let a = Finder.apps(); DispatchQueue.main.async { self.apps = a; self.put() } }
    }

    private func look() {
        if still { return }
        turn += 1; chosen = 0; files = []
        put()
        let mine = turn, t = typed
        // The disk is only asked once the typing pauses.
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) {
            guard mine == self.turn, !t.isEmpty else { return }
            self.queue.async { let f = Finder.files(t); DispatchQueue.main.async { if mine == self.turn { self.files = f; self.put() } } }
        }
    }
    private func put() {
        let t = typed.trimmingCharacters(in: .whitespacesAndNewlines), u = used
        var l: [Found] = []
        if t.isEmpty {
            // What is opened often.
            l = u.filter { FileManager.default.fileExists(atPath: $0.key) }.sorted { $0.value != $1.value ? $0.value > $1.value : $0.key < $1.key }.prefix(Self.most).map { k, _ in
                k.hasSuffix(".app") ? Found(kind: .app, name: FileManager.default.displayName(atPath: k).replacingOccurrences(of: ".app", with: ""), more: "App", open: k) : Finder.file(k) }
        } else {
            if let s = Finder.sum(t) { l.append(Found(kind: .sum, name: s, more: "Copy", open: s)) }
            let room = Self.most - l.count - (Edition.ai && Prefs.quickAsk ? 1 : 0)
            l += Finder.best(apps + files, t, used: u, most: room)
            if Edition.ai, Prefs.quickAsk { l.append(Found(kind: .ask, name: t, more: "Ask Claude", open: "ask")) }
        }
        if l != found { found = l }
        chosen = min(chosen, max(0, l.count - 1))
    }
    func move(_ by: Int) { if !found.isEmpty { chosen = max(0, min(found.count - 1, chosen + by)) } }
    func count(_ f: Found) { var u = used; u[f.open, default: 0] += 1; if u.count > 200 { u = u.filter { $0.value > 1 } }; used = u }
    /// For pictures of the screens.
    func pretend(_ t: String, _ l: [Found]) { still = true; typed = t; found = l; chosen = 0 }
}
