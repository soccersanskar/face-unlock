import Accelerate
import CoreML
import CoreVideo

/// One detected face, in the coordinates of its frame. The five points are in the order YuNet gives them:
/// two eyes, the tip of the nose, two corners of the mouth.
struct Face {
    var box: CGRect
    var points: [CGPoint]
    var score: Float

    /// How far the tip of the nose sits from the middle of the eyes, along the line between them and divided by
    /// their distance. The nose sticks out, so this changes a lot when a real head turns.
    var yaw: Double {
        let a = points[0], b = points[1], n = points[2]
        let dx = b.x - a.x, dy = b.y - a.y, d = dx * dx + dy * dy
        if d < 1 { return 0 }
        return Double(((n.x - (a.x + b.x) / 2) * dx + (n.y - (a.y + b.y) / 2) * dy) / d)
    }
    var centre: CGPoint { CGPoint(x: box.midX, y: box.midY) }
}

/// A picture as rows of blue, green, red and an unused byte.
final class Frame {
    let width: Int, height: Int
    var bytes: [UInt8]

    init(width: Int, height: Int, bytes: [UInt8]? = nil) {
        (self.width, self.height) = (width, height)
        self.bytes = bytes ?? [UInt8](repeating: 0, count: width * height * 4)
    }

    convenience init?(_ buffer: CVPixelBuffer) {
        guard CVPixelBufferGetPixelFormatType(buffer) == kCVPixelFormatType_32BGRA else { return nil }
        CVPixelBufferLockBaseAddress(buffer, .readOnly)
        defer { CVPixelBufferUnlockBaseAddress(buffer, .readOnly) }
        guard let base = CVPixelBufferGetBaseAddress(buffer) else { return nil }
        let w = CVPixelBufferGetWidth(buffer), h = CVPixelBufferGetHeight(buffer), row = CVPixelBufferGetBytesPerRow(buffer)
        self.init(width: w, height: h)
        bytes.withUnsafeMutableBytes { out in
            for y in 0..<h { memcpy(out.baseAddress! + y * w * 4, base + y * row, w * 4) }
        }
    }

    convenience init?(_ image: CGImage) {
        self.init(width: image.width, height: image.height)
        let info = CGImageAlphaInfo.noneSkipFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue
        let ok = bytes.withUnsafeMutableBytes { out -> Bool in
            guard let g = CGContext(data: out.baseAddress, width: image.width, height: image.height, bitsPerComponent: 8,
                                    bytesPerRow: image.width * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!, bitmapInfo: info) else { return false }
            g.draw(image, in: CGRect(x: 0, y: 0, width: image.width, height: image.height))
            return true
        }
        if !ok { return nil }
    }

    /// Averages whole areas when it gets smaller and blends neighbours when it gets larger. The edges are mirrored
    /// where the part sticks out of the picture.
    func part(x: Int, y: Int, width w: Int, height h: Int, to size: (Int, Int), blend: Bool = false) -> Frame {
        let out = Frame(width: size.0, height: size.1)
        let xs = Self.weights(from: w, to: size.0, blend: blend), ys = Self.weights(from: h, to: size.1, blend: blend)
        func mirror(_ v: Int, _ n: Int) -> Int {
            if n == 1 { return 0 }
            var k = v % (2 * n - 2)
            if k < 0 { k += 2 * n - 2 }
            return k < n ? k : 2 * n - 2 - k
        }
        let mx = (0..<w).map { mirror(x + $0, width) * 4 }, my = (0..<h).map { mirror(y + $0, height) * width * 4 }
        // First along the rows, then down the columns.
        let line = size.0 * 3, tall = size.1, across = size.0, row = across * 4
        var wide = [Float](repeating: 0, count: line * h)
        bytes.withUnsafeBufferPointer { src in wide.withUnsafeMutableBufferPointer { dst in
            mx.withUnsafeBufferPointer { mx in xs.k.withUnsafeBufferPointer { ks in xs.at.withUnsafeBufferPointer { at in
                for r in 0..<h {
                    let base = my[r]
                    var q = r * line
                    for c in 0..<across {
                        let (first, from, n) = at[c]
                        var b: Float = 0, g: Float = 0, d: Float = 0
                        for j in 0..<n { let p = base + mx[first + j], k = ks[from + j]; b += Float(src[p]) * k; g += Float(src[p + 1]) * k; d += Float(src[p + 2]) * k }
                        dst[q] = b; dst[q + 1] = g; dst[q + 2] = d; q += 3
                    }
                }
            } } }
        } }
        // A whole row at a time, so that the memory is read in its order.
        var sum = [Float](repeating: 0, count: line)
        wide.withUnsafeBufferPointer { src in out.bytes.withUnsafeMutableBufferPointer { dst in sum.withUnsafeMutableBufferPointer { sum in
            for r in 0..<tall {
                let (first, from, n) = ys.at[r]
                sum.update(repeating: 0)
                for j in 0..<n {
                    let k = ys.k[from + j], p = src.baseAddress! + (first + j) * line
                    for x in 0..<line { sum[x] += p[x] * k }
                }
                var o = r * row, x = 0
                for _ in 0..<across {
                    for ch in 0..<3 { dst[o + ch] = UInt8(max(0, min(255, sum[x + ch].rounded()))) }
                    o += 4; x += 3
                }
            }
        } } }
        return out
    }

    /// For every new point: the first old one it's made of, where its shares begin in the list, and how many there are.
    private static func weights(from n: Int, to m: Int, blend: Bool) -> (at: [(Int, Int, Int)], k: [Float]) {
        let scale = Double(n) / Double(m)
        var at: [(Int, Int, Int)] = [], k: [Float] = []
        at.reserveCapacity(m)
        for i in 0..<m {
            if scale > 1 && !blend {
                let a = Double(i) * scale, b = min(Double(n), a + scale), l = Int(a)..<min(n, Int(b.rounded(.up)))
                at.append((l.lowerBound, k.count, l.count))
                for x in l { k.append(Float((min(b, Double(x + 1)) - max(a, Double(x))) / (b - a))) }
                continue
            }
            let p = max(0, min(Double(n - 1), (Double(i) + 0.5) * scale - 0.5)), x = Int(p), f = Float(p - Double(x))
            at.append((x, k.count, x + 1 < n ? 2 : 1))
            k += x + 1 < n ? [1 - f, f] : [1]
        }
        return (at, k)
    }

    /// Red, green and blue in the usual proportions, 0 to 255.
    func brightness(in rect: CGRect? = nil, step: Int = 4) -> Double {
        let r = (rect ?? CGRect(x: 0, y: 0, width: width, height: height)).intersection(CGRect(x: 0, y: 0, width: width, height: height))
        if r.isNull || r.isEmpty { return 0 }
        var sum = 0.0, n = 0.0
        for y in stride(from: Int(r.minY), to: Int(r.maxY), by: step) {
            for x in stride(from: Int(r.minX), to: Int(r.maxX), by: step) {
                let p = (y * width + x) * 4
                sum += 0.114 * Double(bytes[p]) + 0.587 * Double(bytes[p + 1]) + 0.299 * Double(bytes[p + 2]); n += 1
            }
        }
        return n > 0 ? sum / n : 0
    }

    static let dim = 85.0, noisy = 5.0

    /// In a dim room, or with a camera that turns its gain up for one, noise hides the face from every model here.
    /// Smoothing it a little and turning up the light brings most of it back. Gives itself when it's fine as it is.
    func cleared(for face: Face) -> Frame {
        let light = brightness(of: face)
        return light < Self.dim || noise(of: face) > Self.noisy ? cleared(light) : self
    }
    func cleared(_ light: Double) -> Frame {
        let out = Frame(width: width, height: height), n: Int16 = 7
        // A bell curve with a sigma of 1, in whole numbers.
        let bell: [Int16] = [1, 7, 31, 50, 31, 7, 1], kernel = bell.flatMap { a in bell.map { a * $0 } }
        bytes.withUnsafeMutableBytes { src in
            out.bytes.withUnsafeMutableBytes { dst in
                var a = vImage_Buffer(data: src.baseAddress!, height: vImagePixelCount(height), width: vImagePixelCount(width), rowBytes: width * 4)
                var b = vImage_Buffer(data: dst.baseAddress!, height: vImagePixelCount(height), width: vImagePixelCount(width), rowBytes: width * 4)
                _ = vImageConvolve_ARGB8888(&a, &b, nil, 0, 0, kernel, UInt32(n), UInt32(n), 16384, nil, vImage_Flags(kvImageEdgeExtend))
            }
        }
        if light < Self.dim {
            let gain = min(6, 110 / max(1, light)), table = (0..<256).map { UInt8(min(255, (Double($0) * gain).rounded())) }
            out.bytes.withUnsafeMutableBufferPointer { p in for i in p.indices { p[i] = table[Int(p[i])] } }
        }
        return out
    }

    /// The whole points of a face that are inside the picture.
    private func area(_ f: Face) -> (x: Range<Int>, y: Range<Int>) {
        let x = Int(f.box.minX), y = Int(f.box.minY), r = min(width, x + Int(f.box.width) + 1), d = min(height, y + Int(f.box.height) + 1), l = max(0, x), t = max(0, y)
        return (l..<max(l, r), t..<max(t, d))
    }
    func brightness(of f: Face) -> Double {
        let a = area(f)
        return a.x.isEmpty || a.y.isEmpty ? Self.dim : brightness(in: CGRect(x: a.x.lowerBound, y: a.y.lowerBound, width: a.x.count, height: a.y.count), step: 1)
    }
    /// How much neighbouring points differ in a way that no edge or skin explains, in steps of brightness.
    /// A good camera in daylight stays below 1.
    func noise(of f: Face) -> Double {
        let a = area(f), w = a.x.count, h = a.y.count
        if w < 8 || h < 8 { return 0 }
        var grey = [Int32](repeating: 0, count: w * h), count = [Int](repeating: 0, count: 2048), all = 0
        bytes.withUnsafeBufferPointer { p in
            for y in 0..<h { for x in 0..<w {
                let i = ((a.y.lowerBound + y) * width + a.x.lowerBound + x) * 4
                grey[y * w + x] = (Int32(p[i]) * 117 + Int32(p[i + 1]) * 601 + Int32(p[i + 2]) * 306 + 512) >> 10
            } }
        }
        grey.withUnsafeBufferPointer { g in
            for y in stride(from: 1, to: h - 1, by: 2) { for x in 1..<(w - 1) {
                let i = y * w + x
                let v = g[i - w - 1] - 2 * g[i - w] + g[i - w + 1] - 2 * g[i - 1] + 4 * g[i] - 2 * g[i + 1] + g[i + w - 1] - 2 * g[i + w] + g[i + w + 1]
                count[min(2047, Int(abs(v)))] += 1; all += 1
            } }
        }
        // The middle value of all the differences, so that edges, eyes and hair don't count.
        var middle = 0, seen = count[0]
        while seen <= all / 2, middle < 2047 { middle += 1; seen += count[middle] }
        return Double(middle) / (6 * 0.6745)
    }
}

/// Finds faces (YuNet), tells people apart (SFace) and tells real faces from pictures (three MiniFASNet models).
/// Everything runs on this Mac.
final class FaceEngine {
    static let side = 640
    private let detector: MLModel, recogniser: MLModel, near: MLModel, far: MLModel, skin: MLModel

    // The five points SFace was trained on, for a picture of 112 by 112.
    private static let reference = [CGPoint(x: 38.2946, y: 51.6963), CGPoint(x: 73.5318, y: 51.5014), CGPoint(x: 56.0252, y: 71.7366),
                                    CGPoint(x: 41.5493, y: 92.3655), CGPoint(x: 70.7299, y: 92.2041)]

    init(folder: URL) throws {
        let c = MLModelConfiguration()
        c.computeUnits = .cpuOnly
        func load(_ name: String) throws -> MLModel { try MLModel(contentsOf: folder.appendingPathComponent(name + ".mlmodelc"), configuration: c) }
        detector = try load("yunet"); recogniser = try load("sface"); near = try load("minifasnet"); far = try load("minifasnet_se"); skin = try load("minifas_se")
    }

    static func bundled() throws -> FaceEngine { try FaceEngine(folder: Bundle.main.resourceURL!.appendingPathComponent("Models")) }

    /// The first run of a model is slower, so it's done before there is anyone to see.
    func warmUp() {
        let f = Frame(width: 640, height: 360), face = Face(box: CGRect(x: 240, y: 80, width: 160, height: 200), points: [
            CGPoint(x: 280, y: 160), CGPoint(x: 360, y: 160), CGPoint(x: 320, y: 200), CGPoint(x: 290, y: 240), CGPoint(x: 350, y: 240)], score: 1)
        _ = try? detect(f); _ = try? embed(f, face); _ = try? live(f, face)
    }

    private func run(_ m: MLModel, _ input: MLMultiArray) throws -> MLFeatureProvider {
        try m.prediction(from: MLDictionaryFeatureProvider(dictionary: ["input": MLFeatureValue(multiArray: input)]))
    }

    static func floats(_ a: MLMultiArray) -> [Float] {
        // Core ML may leave gaps between rows, so the strides decide where each number is.
        let shape = a.shape.map(\.intValue), strides = a.strides.map(\.intValue), n = shape.reduce(1, *)
        var out = [Float](repeating: 0, count: n)
        // Without gaps it's simply all of them in a row.
        var step = 1, close = a.dataType == .float32
        for d in shape.indices.reversed() { if shape[d] > 1, strides[d] != step { close = false }; step *= shape[d] }
        if close { return a.withUnsafeBufferPointer(ofType: Float.self) { Array($0.prefix(n)) } }
        var index = [Int](repeating: 0, count: shape.count)
        func fill(_ at: (Int) -> Float) {
            for i in 0..<n {
                var p = 0
                for d in 0..<shape.count { p += index[d] * strides[d] }
                out[i] = at(p)
                var d = shape.count - 1
                while d >= 0 { index[d] += 1; if index[d] < shape[d] { break }; index[d] = 0; d -= 1 }
            }
        }
        if a.dataType == .float32 {
            a.withUnsafeBufferPointer(ofType: Float.self) { p in fill { p[$0] } }
        } else {
            for i in 0..<n { out[i] = a[i].floatValue }
        }
        return out
    }

    /// The three colours one after the other, as the models want them.
    static func tensor(_ f: Frame, side: Int, rgb: Bool, scale: Float = 1) throws -> MLMultiArray {
        let a = try MLMultiArray(shape: [1, 3, NSNumber(value: side), NSNumber(value: side)], dataType: .float32)
        a.withUnsafeMutableBufferPointer(ofType: Float.self) { out, strides in
            out.update(repeating: 0)
            let sc = strides[1], sy = strides[2], sx = strides[3], wide = f.width, right = min(side, wide), down = min(side, f.height), first = rgb ? 2 : 0, last = rgb ? 0 : 2
            f.bytes.withUnsafeBufferPointer { src in
                for y in 0..<down {
                    for x in 0..<right {
                        let p = (y * wide + x) * 4, q = y * sy + x * sx
                        out[q] = Float(src[p + first]) * scale
                        out[q + sc] = Float(src[p + 1]) * scale
                        out[q + 2 * sc] = Float(src[p + last]) * scale
                    }
                }
            }
        }
        return a
    }

    /// Finds faces, the largest first.
    func detect(_ frame: Frame, threshold: Float = 0.8) throws -> [Face] {
        let longest = max(frame.width, frame.height), scale = longest > Self.side ? Double(Self.side) / Double(longest) : 1
        let small = scale < 1 ? frame.part(x: 0, y: 0, width: frame.width, height: frame.height,
                                           to: (Int((Double(frame.width) * scale).rounded()), Int((Double(frame.height) * scale).rounded()))) : frame
        let found = try look(small, 1 / scale, threshold)
        if !found.isEmpty { return found }
        // Nobody there, or too dark to tell? A second look at a brighter picture finds most of the faces the first one missed.
        let light = small.brightness(step: 2)
        return light < Frame.dim ? try look(small.cleared(light), 1 / scale, threshold) : []
    }

    private func look(_ small: Frame, _ grow: Double, _ threshold: Float) throws -> [Face] {
        let out = try run(detector, Self.tensor(small, side: Self.side, rgb: false))
        var found: [Face] = []
        for s in [8, 16, 32] {
            func get(_ n: String) -> [Float] { Self.floats(out.featureValue(for: "out_\(n)_\(s)")!.multiArrayValue!) }
            let cls = get("cls"), obj = get("obj"), box = get("bbox"), kps = get("kps"), cols = Self.side / s, f = Float(s)
            for i in 0..<cls.count {
                let score = (min(1, max(0, cls[i])) * min(1, max(0, obj[i]))).squareRoot()
                if score < threshold { continue }
                let c = Float(i % cols), r = Float(i / cols), k = Float(grow)
                let w = exp(box[i * 4 + 2]) * f * k, h = exp(box[i * 4 + 3]) * f * k
                let cx = (c + box[i * 4]) * f * k, cy = (r + box[i * 4 + 1]) * f * k
                found.append(Face(box: CGRect(x: CGFloat(cx - w / 2), y: CGFloat(cy - h / 2), width: CGFloat(w), height: CGFloat(h)),
                                  points: (0..<5).map { CGPoint(x: CGFloat((kps[i * 10 + 2 * $0] + c) * f * k), y: CGFloat((kps[i * 10 + 2 * $0 + 1] + r) * f * k)) },
                                  score: score))
            }
        }
        // Several boxes for one face: only the surest stays.
        var kept: [Face] = []
        for f in found.sorted(by: { $0.score > $1.score }) where !kept.contains(where: {
            let i = $0.box.intersection(f.box), a = i.isNull ? 0 : i.width * i.height
            return a / ($0.box.width * $0.box.height + f.box.width * f.box.height - a) > 0.3
        }) { kept.append(f) }
        return kept.sorted { $0.box.width * $0.box.height > $1.box.width * $1.box.height }
    }

    /// Turns a face into 128 numbers of length one. Who has the cleared picture already can hand it over.
    func embed(_ frame: Frame, _ face: Face, cleared: Frame? = nil) throws -> [Float] {
        let crop = Self.aligned(cleared ?? frame.cleared(for: face), face.points)
        let v = Self.floats(try run(recogniser, Self.tensor(crop, side: 112, rgb: true)).featureValue(for: "out_v")!.multiArrayValue!)
        let n = vDSP.sumOfSquares(v).squareRoot()
        return n < 1e-9 ? v : vDSP.divide(v, n)
    }

    /// Turns, moves and scales the picture so that the five points land where SFace expects them.
    static func aligned(_ m: Frame, _ p: [CGPoint]) -> Frame {
        let mx = p.map(\.x).reduce(0, +) / 5, my = p.map(\.y).reduce(0, +) / 5
        let rx = reference.map(\.x).reduce(0, +) / 5, ry = reference.map(\.y).reduce(0, +) / 5
        var a = 0.0, b = 0.0, s = 0.0
        for i in 0..<5 {
            let x = p[i].x - mx, y = p[i].y - my, u = reference[i].x - rx, v = reference[i].y - ry
            a += x * u + y * v; b += x * v - y * u; s += x * x + y * y
        }
        a /= max(s, 1e-6); b /= max(s, 1e-6)
        let tx = rx - a * mx + b * my, ty = ry - b * mx - a * my, d = max(a * a + b * b, 1e-9)
        let out = Frame(width: 112, height: 112), wide = m.width, high = m.height
        m.bytes.withUnsafeBufferPointer { src in out.bytes.withUnsafeMutableBufferPointer { dst in
        for y in 0..<112 {
            for x in 0..<112 {
                let u = Double(x) - tx, v = Double(y) - ty
                let sx = (a * u + b * v) / d, sy = (a * v - b * u) / d
                let x0 = Int(sx.rounded(.down)), y0 = Int(sy.rounded(.down)), fx = Float(sx - Double(x0)), fy = Float(sy - Double(y0))
                for c in 0..<3 {
                    func at(_ i: Int, _ j: Int) -> Float { i < 0 || j < 0 || i >= wide || j >= high ? 0 : Float(src[(j * wide + i) * 4 + c]) }
                    let top = at(x0, y0) * (1 - fx) + at(x0 + 1, y0) * fx, low = at(x0, y0 + 1) * (1 - fx) + at(x0 + 1, y0 + 1) * fx
                    dst[(y * 112 + x) * 4 + c] = UInt8(max(0, min(255, (top * (1 - fy) + low * fy).rounded())))
                }
            }
        }
        } }
        return out
    }

    /// How much a face looks like a real one and not a photo or a screen. About 9 is sure, 0 is undecided and below
    /// that it looks fake. One model sees the face with a little around it, one sees much more of the room, where the
    /// edge of a phone or a print shows, and one sees only the skin up close. They make different mistakes, so
    /// together they do better.
    func live(_ frame: Frame, _ face: Face, cleared: Frame? = nil) throws -> Double {
        let f = cleared ?? frame.cleared(for: face), b = face.box, c = face.centre
        let W = Double(f.width), H = Double(f.height)
        func ask(_ m: MLModel, _ crop: Frame, _ side: Int, rgb: Bool, scale: Float = 1) throws -> [Double] {
            Self.floats(try run(m, Self.tensor(crop, side: side, rgb: rgb, scale: scale)).featureValue(for: "out_v")!.multiArrayValue!).map(Double.init)
        }
        // So many times the face, moved inside the picture where it sticks out. Of three classes the middle one is "real".
        func around(_ m: MLModel, _ times: Double) throws -> Double {
            let s = min(times, min((H - 1) / b.height, (W - 1) / b.width)), w = b.width * s, h = b.height * s
            let x = max(0, min(c.x - w / 2, W - 1 - w)), y = max(0, min(c.y - h / 2, H - 1 - h))
            let p = try ask(m, f.part(x: Int(x), y: Int(y), width: max(1, min(Int(w) + 1, f.width - Int(x))), height: max(1, min(Int(h) + 1, f.height - Int(y))), to: (80, 80), blend: true), 80, rgb: false)
            return max(-6, min(6, p[1] - log(exp(p[0]) + exp(p[2]))))
        }
        // A square 1.5 times the face, mirrored at the edges.
        let side = max(2, Int(max(b.width, b.height) * 1.5))
        let q = try ask(skin, f.part(x: Int(c.x - Double(side) / 2), y: Int(c.y - Double(side) / 2), width: side, height: side, to: (128, 128)), 128, rgb: true, scale: 1 / 255)
        let real = try 0.4 * around(near, 2.7) + 0.65 * around(far, 4) + 0.45 * max(-6, min(6, q[0] - q[1]))
        // A dark picture shows less of what makes a face look real.
        return frame.brightness(of: face) < Frame.dim ? min(real + 0.7, 9) : real
    }
}
