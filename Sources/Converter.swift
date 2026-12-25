import AppKit
import ImageIO
import UniformTypeIdentifiers

/// What can be done with files that are dropped on the notch. The originals always stay as they are.
enum Converter {
    enum What: Equatable { case keep, zip, shrink, convert }
    struct Choice: Identifiable, Equatable { var id: String { name }; var what: What, symbol: String, name: String }
    struct Problem: Error { var words: String }
    static let longest = 2048

    static func isPicture(_ u: URL) -> Bool { ["jpg", "jpeg", "png", "webp", "bmp", "gif", "heic", "heif", "tif", "tiff"].contains(u.pathExtension.lowercased()) }
    private static func isJpeg(_ u: URL) -> Bool { ["jpg", "jpeg"].contains(u.pathExtension.lowercased()) }

    static func choices(_ files: [URL], tools: Bool) -> [Choice] {
        var all = [Choice(what: .keep, symbol: "tray.and.arrow.down", name: "Keep here")]
        if !tools || files.isEmpty { return all }
        if !(files.count == 1 && files[0].pathExtension.lowercased() == "zip") { all.append(Choice(what: .zip, symbol: "doc.zipper", name: "Zip")) }
        if files.allSatisfy(isPicture) {
            all.append(Choice(what: .shrink, symbol: "arrow.down.right.and.arrow.up.left", name: "Shrink"))
            all.append(Choice(what: .convert, symbol: "arrow.triangle.2.circlepath", name: files.allSatisfy(isJpeg) ? "To PNG" : "To JPG"))
        }
        return all
    }

    /// Returns what was made, and a few words about it.
    static func run(_ what: What, _ files: [URL], spare: URL) throws -> (made: [URL], words: String) {
        guard let first = files.first else { throw Problem(words: "Nothing to convert") }
        if what == .zip {
            let name = files.count > 1 ? "Files" : folder(first) ? first.lastPathComponent : first.deletingPathExtension().lastPathComponent
            return ([try write(first, spare, name, "zip") { try zip(files, $0) }], files.count == 1 ? "Zipped" : "\(files.count) things zipped")
        }
        let png = what == .convert && files.allSatisfy(isJpeg)
        var made: [URL] = [], before = 0, after = 0
        for f in files {
            let name = f.deletingPathExtension().lastPathComponent
            if what == .convert {
                if !png, isJpeg(f) { continue } // already is one
                let i = try load(f, 0)
                made.append(try write(f, spare, name, png ? "png" : "jpg") { try save(i, $0, png, 0.92) })
                continue
            }
            // See-through parts would turn black in a JPG.
            let i = try load(f, longest), clear = hasHoles(i)
            let to = try write(f, spare, name + " (smaller)", clear ? "png" : "jpg") { try save(i, $0, clear, 0.8) }
            let was = size(f), now = size(to)
            if Double(now) >= Double(was) * 0.95 { try? FileManager.default.removeItem(at: to); continue }
            before += was; after += now; made.append(to)
        }
        if made.isEmpty { throw Problem(words: what == .shrink ? "Already as small as it gets" : "Nothing to convert") }
        return (made, what == .convert ? png ? "Now a PNG" : "Now a JPG" : "\(100 - 100 * after / max(1, before))% smaller, now \(ByteCountFormatter.string(fromByteCount: Int64(after), countStyle: .file))")
    }

    private static func folder(_ u: URL) -> Bool { (try? u.resourceValues(forKeys: [.isDirectoryKey]))?.isDirectory == true }
    private static func size(_ u: URL) -> Int { (try? FileManager.default.attributesOfItem(atPath: u.path))?[.size] as? Int ?? 0 }

    /// Next to the original, or in the spare folder where that isn't allowed. Never over anything.
    private static func write(_ original: URL, _ spare: URL, _ name: String, _ ending: String, _ go: (URL) throws -> Void) throws -> URL {
        var wrong: Error?
        for f in [original.deletingLastPathComponent(), spare] {
            var to = f.appendingPathComponent("\(name).\(ending)"), i = 2
            while FileManager.default.fileExists(atPath: to.path) { to = f.appendingPathComponent("\(name) \(i).\(ending)"); i += 1 }
            do { try go(to); return to } catch { try? FileManager.default.removeItem(at: to); if error is Problem { throw error }; wrong = error }
        }
        throw wrong.map { _ in Problem(words: "There is nowhere to save it") } ?? Problem(words: "There is nowhere to save it")
    }

    /// With macOS' own zip. Several things go into a folder of links first, so that names which are the same don't collide.
    private static func zip(_ files: [URL], _ to: URL) throws {
        let m = FileManager.default, work = m.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try m.createDirectory(at: work, withIntermediateDirectories: true)
        defer { try? m.removeItem(at: work) }
        var names: [String] = []
        for f in files {
            guard m.fileExists(atPath: f.path) else { throw Problem(words: "The file isn't there any more") }
            var n = f.lastPathComponent, i = 2
            while names.contains(where: { $0.lowercased() == n.lowercased() }) { n = f.deletingPathExtension().lastPathComponent + " \(i)" + (f.pathExtension.isEmpty ? "" : "." + f.pathExtension); i += 1 }
            // A copy on the same drive takes no room and no time.
            try m.copyItem(at: f, to: work.appendingPathComponent(n)); names.append(n)
        }
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/zip"); p.currentDirectoryURL = work
        p.arguments = ["-q", "-r", "-y", "-X", to.path, "--"] + names.map { "./" + $0 }
        p.standardOutput = FileHandle.nullDevice; p.standardError = FileHandle.nullDevice
        try p.run(); p.waitUntilExit()
        if p.terminationStatus != 0 { throw CocoaError(.fileWriteUnknown) }
    }

    /// The right way up, the way phones mark it. With 0 it keeps its size.
    private static func load(_ u: URL, _ most: Int) throws -> CGImage {
        guard let s = CGImageSourceCreateWithURL(u as CFURL, nil), let p = CGImageSourceCopyPropertiesAtIndex(s, 0, nil) as? [CFString: Any], let w = p[kCGImagePropertyPixelWidth] as? Int, let h = p[kCGImagePropertyPixelHeight] as? Int else { throw Problem(words: "Can't read this picture") }
        if w * h > 150_000_000 { throw Problem(words: "This picture is too large") }
        let side = most == 0 ? max(w, h) : min(most, max(w, h))
        let o: [CFString: Any] = [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceCreateThumbnailWithTransform: true, kCGImageSourceThumbnailMaxPixelSize: side]
        guard let i = CGImageSourceCreateThumbnailAtIndex(s, 0, o as CFDictionary) else { throw Problem(words: "Can't read this picture") }
        return i
    }
    private static func save(_ i: CGImage, _ to: URL, _ png: Bool, _ quality: Double) throws {
        var image = i
        if !png, hasHoles(i), let c = CGContext(data: nil, width: i.width, height: i.height, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) {
            let r = CGRect(x: 0, y: 0, width: i.width, height: i.height)
            c.setFillColor(.white); c.fill(r); c.draw(i, in: r); image = c.makeImage() ?? i
        }
        guard let d = CGImageDestinationCreateWithURL(to as CFURL, (png ? UTType.png : UTType.jpeg).identifier as CFString, 1, nil) else { throw CocoaError(.fileWriteNoPermission) }
        CGImageDestinationAddImage(d, image, [kCGImageDestinationLossyCompressionQuality: quality] as CFDictionary)
        if !CGImageDestinationFinalize(d) { throw CocoaError(.fileWriteUnknown) }
    }
    private static func hasHoles(_ i: CGImage) -> Bool {
        if [.none, .noneSkipFirst, .noneSkipLast].contains(i.alphaInfo) { return false }
        // A small copy is enough to see it.
        let w = min(i.width, 200), h = min(i.height, 200)
        var a = [UInt8](repeating: 0, count: w * h)
        guard let c = CGContext(data: &a, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w, space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.alphaOnly.rawValue) else { return true }
        c.draw(i, in: CGRect(x: 0, y: 0, width: w, height: h))
        return a.contains { $0 < 250 }
    }
}
