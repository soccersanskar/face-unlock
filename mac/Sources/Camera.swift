import AVFoundation
import AppKit

/// Reads the camera on its own queue and says what each frame shows.
final class Camera: NSObject, AVCaptureVideoDataOutputSampleBufferDelegate {
    private let queue = DispatchQueue(label: "camera", qos: .userInteractive)
    /// Switching the camera on takes a while and holds up its queue, so that has one of its own.
    private let control = DispatchQueue(label: "camera control", qos: .userInteractive)
    private var anew = false, warmed = 0.0, starting = false, got = false
    // Made when they're first needed. Loading what they bring along would hold up the start of the app.
    private lazy var session = AVCaptureSession()
    private lazy var output = AVCaptureVideoDataOutput()
    private var used = false, lastPreview = 0.0
    private var onFrame: ((Observation) -> Void)?, onPicture: ((CGImage) -> Void)?
    private(set) var lastFrameAt = 0.0
    private var showing: CVPixelBuffer?
    private lazy var context = CIContext(options: [.useSoftwareRenderer: false])
    private static var engine: FaceEngine?
    private static let engineLock = NSLock()

    static func sharedEngine() -> FaceEngine? {
        engineLock.lock(); defer { engineLock.unlock() }
        if engine == nil {
            do { engine = try FaceEngine.bundled(); engine?.warmUp() } catch { Log.add("The face models didn't load: \(error.localizedDescription)") }
        }
        return engine
    }

    static var allowed: Bool { AVCaptureDevice.authorizationStatus(for: .video) == .authorized }
    static var refused: Bool { [.denied, .restricted].contains(AVCaptureDevice.authorizationStatus(for: .video)) }

    /// Every camera there is, a phone nearby among them.
    static func all() -> [AVCaptureDevice] {
        AVCaptureDevice.DiscoverySession(deviceTypes: [.builtInWideAngleCamera, .external, .continuityCamera], mediaType: .video, position: .unspecified).devices
    }
    /// The one that was chosen, while it's there. Else the Mac's own, then one that's plugged in. A phone is never taken unasked.
    static func choose() -> AVCaptureDevice? {
        if let id = Prefs.camera, let d = AVCaptureDevice(uniqueID: id), d.isConnected { return d }
        return AVCaptureDevice.default(.builtInWideAngleCamera, for: .video, position: .unspecified)
            ?? AVCaptureDevice.DiscoverySession(deviceTypes: [.external], mediaType: .video, position: .unspecified).devices.first
    }

    /// - Parameters:
    ///   - picture: Mirrored small pictures for showing on the screen, on the main queue.
    ///   - frame: Called on the camera's queue.
    ///   - failed: Called on the main queue when there is no camera to use.
    func start(picture: ((CGImage) -> Void)? = nil, failed: ((String) -> Void)? = nil, frame: @escaping (Observation) -> Void) {
        used = true; lastFrameAt = Self.now; starting = true; got = false
        queue.async { [self] in
            onFrame = frame; onPicture = picture; lastPreview = 0
            // While the camera wakes up. After hours the models may have been moved out of memory, and the first look would wait for them.
            if let e = Self.engine, Self.now - warmed > 60 { e.warmUp() }
            warmed = Self.now
        }
        control.async { [self] in
            guard Self.sharedEngine() != nil else { DispatchQueue.main.async { failed?("The face models are missing. Install the app again.") }; return }
            if let m = connect() { DispatchQueue.main.async { failed?(m) }; return }
            if !session.isRunning { session.startRunning() }
            lastFrameAt = Self.now; starting = false
        }
    }
    /// A camera that was already connected can turn out to be gone, so the first picture isn't waited for as long. Switching on may take its time.
    var stuck: Bool { Self.now - lastFrameAt > (starting ? 8 : got ? 4 : 2.5) }

    /// Gets everything ready that can be done without switching the camera on.
    func prepare() { control.async { [self] in if !session.isRunning { _ = connect() } } }
    /// The next start connects the camera again, whatever was there before.
    func renew() { control.async { [self] in anew = true } }

    /// Says what went wrong, or nil. After sleep a camera can come back as another device, so this is asked before every start.
    private func connect() -> String? {
        guard let d = Self.choose() else { return "No camera found" }
        if !anew, let i = session.inputs.first as? AVCaptureDeviceInput, i.device === d || i.device.uniqueID == d.uniqueID, i.device.isConnected, !session.outputs.isEmpty { return nil }
        session.beginConfiguration()
        defer { session.commitConfiguration() }
        session.inputs.forEach { session.removeInput($0) }
        session.sessionPreset = session.canSetSessionPreset(.hd1280x720) ? .hd1280x720 : .high
        guard let input = try? AVCaptureDeviceInput(device: d), session.canAddInput(input) else { return "The camera can't be used right now" }
        session.addInput(input)
        if session.outputs.isEmpty {
            output.videoSettings = [kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA]
            output.alwaysDiscardsLateVideoFrames = true
            output.setSampleBufferDelegate(self, queue: queue)
            if session.canAddOutput(output) { session.addOutput(output) }
        }
        anew = false
        return nil
    }

    func stop() {
        if !used { return }
        queue.async { [self] in onFrame = nil; onPicture = nil; warmed = Self.now }
        control.async { [self] in
            if session.isRunning { session.stopRunning() }
        }
    }

    static var now: Double { ProcessInfo.processInfo.systemUptime }

    func captureOutput(_ o: AVCaptureOutput, didOutput sample: CMSampleBuffer, from c: AVCaptureConnection) {
        guard let onFrame, let buffer = CMSampleBufferGetImageBuffer(sample), let engine = Self.engine else { return }
        let now = Self.now
        lastFrameAt = now; got = true
        if let onPicture, now - lastPreview > 0.03 {
            lastPreview = now
            let image = CIImage(cvPixelBuffer: buffer), k = min(1, 720 / image.extent.height)
            let small = image.transformed(by: CGAffineTransform(scaleX: -k, y: k))
            if let picture = context.createCGImage(small, from: small.extent) { DispatchQueue.main.async { onPicture(picture) } }
        }
        guard let frame = Frame(buffer) else { return }
        showing = buffer
        onFrame(Self.see(engine, frame, now))
        showing = nil
    }

    /// The frame that is being looked at, small and as a JPEG. Only while a frame is handled.
    func photo() -> Data? {
        guard let showing else { return nil }
        let i = CIImage(cvPixelBuffer: showing), k = min(1, 640 / i.extent.width)
        return context.jpegRepresentation(of: i.transformed(by: CGAffineTransform(scaleX: k, y: k)), colorSpace: CGColorSpace(name: CGColorSpace.sRGB)!)
    }

    static func see(_ engine: FaceEngine, _ frame: Frame, _ time: Double) -> Observation {
        let face = (try? engine.detect(frame))?.first
        // A Mac's camera is wider than tall. These shares were measured on 4:3 pictures.
        let width = min(Double(frame.width), Double(frame.height) * 4 / 3), share = (face?.box.width ?? 0) / width
        // Cleaning up a poor picture takes a moment, so both use the same one.
        var kept: Frame?
        func clear(_ f: Face) -> Frame { let k = kept ?? frame.cleared(for: f); kept = k; return k }
        return Observation(time: time, face: face, embed: { face.flatMap { try? engine.embed(frame, $0, cleared: clear($0)) } ?? [] },
                           live: { face.flatMap { try? engine.live(frame, $0, cleared: clear($0)) } ?? -6 },
                           dark: frame.brightness(step: 16) < 35, small: face != nil && share < 0.13, far: face != nil && share < 0.09, close: face.map { min(Double(frame.width) / Double($0.box.width), Double(frame.height) / Double($0.box.height)) < Scanner.tooClose } ?? false, place: face.map { f in
                               let w = CGFloat(frame.width), h = CGFloat(frame.height)
                               return CGRect(x: 1 - f.box.maxX / w, y: f.box.minY / h, width: f.box.width / w, height: f.box.height / h)
                           })
    }
}

/// The last things that happened, for finding out why it didn't unlock. It never holds a password or a picture.
enum Log {
    private static var lines: [String] = []
    private static let lock = NSLock()
    private static let clock: DateFormatter = { let f = DateFormatter(); f.dateFormat = "MM-dd HH:mm:ss.SSS"; return f }()
    static var file: URL { Store.folder.appendingPathComponent("log.txt") }

    static func add(_ s: String) {
        lock.lock(); defer { lock.unlock() }
        if lines.isEmpty, let old = try? String(contentsOf: file, encoding: .utf8) { lines = old.split(separator: "\n").map(String.init) }
        lines.append(clock.string(from: Date()) + "  " + s)
        if lines.count > 400 { lines.removeFirst(lines.count - 400) }
        // The file is written beside what goes on, which is often an unlock that shouldn't wait.
        let all = lines
        queue.async { try? all.joined(separator: "\n").write(to: file, atomically: true, encoding: .utf8) }
    }
    private static let queue = DispatchQueue(label: "log", qos: .utility)
    /// Waits until everything is in the file.
    static func finish() { queue.sync {} }
    static var text: String {
        finish()
        lock.lock(); defer { lock.unlock() }
        let v = ProcessInfo.processInfo.operatingSystemVersionString, app = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "?"
        return "FaceNotch \(app), macOS \(v)\n" + ((try? String(contentsOf: file, encoding: .utf8)) ?? "")
    }
}
