import AppKit
import CoreImage.CIFilterBuiltins
import Network
import SwiftUI
import UniformTypeIdentifiers

/// Hands the files in the tray to a phone on the same Wi-Fi. The address has a long random part, only these files can be read,
/// nothing can be sent back, and it all ends after ten minutes or with Stop.
final class Sender: ObservableObject {
    static let shared = Sender()
    static let minutes = 10.0
    @Published private(set) var on = false
    @Published private(set) var code: CGImage?
    @Published private(set) var trouble: String?
    /// How many files a phone has fetched.
    @Published private(set) var sent = 0
    private(set) var files: [URL] = []
    var link: String? { listener == nil || host.isEmpty ? nil : "http://\(host)/\(secret)/" }
    private var listener: NWListener?, secret = "", host = "", end: Timer?, open: [ObjectIdentifier: Talk] = [:]
    private let queue = DispatchQueue(label: "phone")

    func start(_ all: [URL]) {
        stop()
        files = all.filter(Self.plain)
        guard !files.isEmpty else { trouble = "Folders can't be sent"; return }
        guard let ip = Self.address() else { trouble = "Connect to Wi-Fi first"; return }
        guard let l = try? NWListener(using: .tcp, on: .any) else { trouble = "It couldn't start"; return }
        secret = Self.random(); listener = l; trouble = nil; sent = 0
        l.newConnectionLimit = 200
        l.newConnectionHandler = { [weak self] c in DispatchQueue.main.async { self?.met(c) } }
        l.stateUpdateHandler = { [weak self, weak l] s in
            DispatchQueue.main.async {
                guard let self, let l, l === self.listener else { return }
                switch s {
                case .ready:
                    self.host = "\(ip):\(l.port?.rawValue ?? 0)"
                    withAnimation(.open) { self.code = self.link.flatMap(Self.draw); self.on = self.code != nil }
                case .failed: self.stop(); self.trouble = "It couldn't start"
                default: break
                }
            }
        }
        l.start(queue: queue)
        let t = Timer(timeInterval: Self.minutes * 60, repeats: false) { [weak self] _ in self?.stop() }
        RunLoop.main.add(t, forMode: .common); end = t
    }
    func stop() {
        listener?.cancel(); listener = nil; end?.invalidate(); end = nil; secret = ""; host = ""; trouble = nil
        open.values.forEach { $0.close() }; open = [:]
        if on { withAnimation(.open) { on = false; code = nil } }
    }
    private func met(_ c: NWConnection) {
        guard listener != nil, open.count < 12 else { c.cancel(); return }
        let t = Talk(c, host: host, secret: secret, files: files, queue: queue)
        let id = ObjectIdentifier(t); open[id] = t
        t.over = { [weak self] whole in DispatchQueue.main.async { self?.open[id] = nil; if whole { self?.sent += 1 } } }
        t.start()
    }

    static func plain(_ u: URL) -> Bool { (try? u.resourceValues(forKeys: [.isRegularFileKey]))?.isRegularFile == true }
    static func random() -> String {
        var b = [UInt8](repeating: 0, count: 16)
        guard SecRandomCopyBytes(kSecRandomDefault, b.count, &b) == errSecSuccess else { return UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased() }
        return b.map { String(format: "%02x", $0) }.joined()
    }
    /// This Mac's address in the Wi-Fi or on the cable.
    static func address() -> String? {
        var list: UnsafeMutablePointer<ifaddrs>?; guard getifaddrs(&list) == 0 else { return nil }
        defer { freeifaddrs(list) }
        var found: [(String, String)] = [], p = list
        while let i = p {
            p = i.pointee.ifa_next
            guard let a = i.pointee.ifa_addr, a.pointee.sa_family == UInt8(AF_INET), i.pointee.ifa_flags & UInt32(IFF_UP) != 0 else { continue }
            let n = String(cString: i.pointee.ifa_name); guard n.hasPrefix("en") else { continue }
            var h = [CChar](repeating: 0, count: Int(NI_MAXHOST))
            guard getnameinfo(a, socklen_t(a.pointee.sa_len), &h, socklen_t(h.count), nil, 0, NI_NUMERICHOST) == 0 else { continue }
            let s = String(cString: h); if !s.hasPrefix("169.254.") { found.append((n, s)) }
        }
        return found.min { $0.0.localizedStandardCompare($1.0) == .orderedAscending }?.1
    }
    static func draw(_ s: String) -> CGImage? {
        let f = CIFilter.qrCodeGenerator(); f.message = Data(s.utf8); f.correctionLevel = "M"
        return f.outputImage.flatMap { CIContext().createCGImage($0, from: $0.extent) }
    }

    /// What to answer: the page, one of the files, or nothing.
    enum Answer: Equatable { case page, file(Int), none }
    static func answer(_ request: String, host: String, secret: String, count: Int) -> Answer {
        let l = request.components(separatedBy: "\r\n"), first = (l.first ?? "").split(separator: " ", omittingEmptySubsequences: false)
        // The name has to be ours too, so no other page can reach in through a browser.
        guard !secret.isEmpty, first.count == 3, first[0] == "GET", l.dropFirst().contains(where: { $0.lowercased() == "host: " + host }) else { return .none }
        let p = first[1].split(separator: "/", omittingEmptySubsequences: false)
        guard p.count >= 2, p[0].isEmpty, p[1] == secret else { return .none }
        if p.count == 2 || p.count == 3 && p[2].isEmpty { return .page }
        guard p.count == 3, p[2].count < 5, p[2].allSatisfy({ $0.isASCII && $0.isNumber }), let i = Int(p[2]), i < count else { return .none }
        return .file(i)
    }
    private static func safe(_ s: String) -> String { s.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;").replacingOccurrences(of: "\"", with: "&quot;") }
    static func page(_ files: [URL], secret: String) -> String {
        let rows = files.enumerated().map { i, u in
            let n = (try? u.resourceValues(forKeys: [.fileSizeKey]))?.fileSize ?? 0
            return "<a href=\"/\(secret)/\(i)\"><b>\(safe(u.lastPathComponent))</b><span>\(ByteCountFormatter.string(fromByteCount: Int64(n), countStyle: .file))</span></a>"
        }.joined()
        return """
        <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>From your Mac</title><style>
        body{margin:0;background:#000;color:#fff;font:17px -apple-system,system-ui,sans-serif;padding:max(48px,env(safe-area-inset-top)) 20px 40px;max-width:520px;margin:auto}
        h1{font-size:30px;margin:0 0 6px;letter-spacing:-.02em}p{color:#98989f;margin:0 0 26px;line-height:1.4}
        a{display:flex;gap:14px;align-items:center;justify-content:space-between;background:#1c1c1e;color:#fff;text-decoration:none;padding:17px 18px;border-radius:16px;margin-bottom:10px;transition:transform .15s,background .15s}
        a:active{transform:scale(.98);background:#2c2c2e}b{font-weight:600;overflow-wrap:anywhere}span{color:#98989f;font-size:15px;white-space:nowrap}
        </style><h1>From your Mac</h1><p>Tap a file to get it. A picture opens first: hold it to save it.</p>\(rows)</html>
        """
    }
    /// How a file is sent. Only plain pictures open in the browser, everything else is saved.
    static func head(_ u: URL, _ size: UInt64) -> String {
        let t = UTType(filenameExtension: u.pathExtension), shown = [UTType.jpeg, .png, .heic, .gif, .webP].contains { t == $0 }
        let ok = CharacterSet(charactersIn: "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~")
        let name = u.lastPathComponent.addingPercentEncoding(withAllowedCharacters: ok) ?? "file"
        return top("200 OK", shown ? t?.preferredMIMEType ?? "application/octet-stream" : "application/octet-stream", size) + "Content-Disposition: \(shown ? "inline" : "attachment"); filename*=UTF-8''\(name)\r\n\r\n"
    }
    static func top(_ status: String, _ type: String, _ size: UInt64) -> String {
        "HTTP/1.1 \(status)\r\nContent-Type: \(type)\r\nContent-Length: \(size)\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; img-src 'self'\r\n"
    }
}

/// One question from the phone and its answer.
private final class Talk {
    private let c: NWConnection, host: String, secret: String, files: [URL], queue: DispatchQueue
    private var heard = Data(), file: FileHandle?, ended = false
    var over: ((Bool) -> Void)?
    init(_ c: NWConnection, host: String, secret: String, files: [URL], queue: DispatchQueue) { (self.c, self.host, self.secret, self.files, self.queue) = (c, host, secret, files, queue) }

    func start() {
        c.stateUpdateHandler = { [weak self] s in switch s { case .failed, .cancelled: self?.finish(false); default: break } }
        c.start(queue: queue)
        queue.asyncAfter(deadline: .now() + 10) { [weak self] in if let self, self.file == nil { self.finish(false) } }
        listen()
    }
    func close() { queue.async { self.finish(false) } }
    private func finish(_ whole: Bool) {
        guard !ended else { return }
        ended = true; try? file?.close(); file = nil; c.cancel(); over?(whole); over = nil
    }
    private func listen() {
        c.receive(minimumIncompleteLength: 1, maximumLength: 8192) { [weak self] d, _, done, e in
            guard let self, !self.ended else { return }
            if let d { self.heard.append(d) }
            if let r = self.heard.range(of: Data("\r\n\r\n".utf8)) { self.answer(String(decoding: self.heard[..<r.lowerBound], as: UTF8.self)) }
            else if done || e != nil || self.heard.count > 16_384 { self.finish(false) }
            else { self.listen() }
        }
    }
    private func answer(_ q: String) {
        switch Sender.answer(q, host: host, secret: secret, count: files.count) {
        case .page: let b = Data(Sender.page(files, secret: secret).utf8); last(Data((Sender.top("200 OK", "text/html; charset=utf-8", UInt64(b.count)) + "\r\n").utf8) + b)
        case .file(let i):
            guard Sender.plain(files[i]), let f = try? FileHandle(forReadingFrom: files[i]), let size = try? f.seekToEnd(), (try? f.seek(toOffset: 0)) != nil else { missing(); return }
            file = f
            c.send(content: Data(Sender.head(files[i], size).utf8), completion: .contentProcessed { [weak self] e in if e == nil { self?.more(size) } else { self?.finish(false) } })
        case .none: missing()
        }
    }
    private func missing() { last(Data((Sender.top("404 Not Found", "text/plain", 0) + "\r\n").utf8)) }
    private func last(_ d: Data) { c.send(content: d, contentContext: .finalMessage, isComplete: true, completion: .contentProcessed { [weak self] _ in self?.finish(false) }) }
    /// Piece by piece, so a large film never has to fit into memory.
    private func more(_ left: UInt64) {
        guard !ended, let f = file else { return }
        if left == 0 { c.send(content: nil, contentContext: .finalMessage, isComplete: true, completion: .contentProcessed { [weak self] _ in self?.finish(true) }); return }
        guard let d = try? f.read(upToCount: Int(min(left, 262_144))), !d.isEmpty else { finish(false); return }
        c.send(content: d, completion: .contentProcessed { [weak self] e in if e == nil { self?.more(left - UInt64(d.count)) } else { self?.finish(false) } })
    }
}

/// The code to point the phone at.
struct SenderView: View {
    @ObservedObject var sender = Sender.shared
    var body: some View {
        HStack(spacing: 18) {
            if let c = sender.code { Image(decorative: c, scale: 1).interpolation(.none).resizable().frame(width: 126, height: 126).padding(10).background(RoundedRectangle(cornerRadius: 14, style: .continuous).fill(.white)) }
            VStack(alignment: .leading, spacing: 5) {
                Text(sender.files.count == 1 ? "Send 1 file to your phone" : "Send \(sender.files.count) files to your phone").font(Letters.face(14, .semibold))
                Text("Point its camera at the code. It has to be in the same Wi-Fi. This ends after 10 minutes.").font(Letters.face(12)).foregroundStyle(Color.dim).fixedSize(horizontal: false, vertical: true)
                HStack(spacing: 10) {
                    Chip("Stop", "xmark") { sender.stop() }
                    if sender.sent > 0 { Text("\(sender.sent) fetched").font(Letters.face(12)).foregroundStyle(Color.dim).rolls(sender.sent).transition(.opacity) }
                }.padding(.top, 7)
            }
            Spacer(minLength: 0)
        }.padding(.horizontal, 12).padding(.vertical, 4).frame(maxWidth: .infinity, maxHeight: .infinity).animation(.small, value: sender.sent)
    }
}
