import AVFoundation
import AppKit
import Carbon.HIToolbox
import ScreenCaptureKit
import SwiftUI
import Vision

/// Records the screen that the notch is on into a film, with the sound of the Mac but never a microphone. The notch
/// itself isn't in it.
final class Recorder: NSObject, ObservableObject, SCStreamOutput, SCStreamDelegate {
    enum State { case no, starting, on, saving }
    @Published var state = State.no
    /// When the first picture was taken.
    @Published var since: Date?
    var onEnd: ((URL?, String?) -> Void)?

    private let queue = DispatchQueue(label: "recorder", qos: .userInitiated)
    private var running: SCStream?, awake: NSObjectProtocol?, stopping = false
    // These belong to the queue.
    private var writer: AVAssetWriter?, video: AVAssetWriterInput?, audio: AVAssetWriterInput?, began = false, last = CMTime.zero, still: CMSampleBuffer?

    static func text(_ since: Date?, _ now: Date) -> String {
        let n = Int(max(0, now.timeIntervalSince(since ?? now)))
        return n >= 3600 ? String(format: "%d:%02d:%02d", n / 3600, n / 60 % 60, n % 60) : String(format: "%d:%02d", n / 60, n % 60)
    }

    static func newFile(_ d: Date = Date()) -> URL {
        let f = DateFormatter(); f.locale = Locale(identifier: "en_US_POSIX"); f.dateFormat = "yyyy-MM-dd 'at' HH.mm.ss"
        let folder = FileManager.default.urls(for: .moviesDirectory, in: .userDomainMask).first ?? FileManager.default.homeDirectoryForCurrentUser
        return folder.appendingPathComponent("Recording \(f.string(from: d)).mp4")
    }

    /// H.264 can't be wider or higher than 4096, and needs even numbers.
    static func size(_ w: Double, _ h: Double) -> (Int, Int) {
        let k = min(1, 4096 / max(w, h, 1))
        return (Int(w * k / 2) * 2, Int(h * k / 2) * 2)
    }

    @MainActor func start(display id: CGDirectDisplayID?, sound: Bool, to file: URL = newFile()) {
        guard state == .no else { return }
        state = .starting; stopping = false; since = nil
        Task { @MainActor in
            do {
                let all = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
                guard let d = all.displays.first(where: { $0.displayID == id }) ?? all.displays.first else { throw CocoaError(.featureUnsupported) }
                let filter = SCContentFilter(display: d, excludingApplications: all.applications.filter { $0.processID == getpid() }, exceptingWindows: [])
                let scale = Double(filter.pointPixelScale), (w, h) = Self.size(Double(d.width) * scale, Double(d.height) * scale)
                let c = SCStreamConfiguration()
                (c.width, c.height) = (w, h)
                c.minimumFrameInterval = CMTime(value: 1, timescale: 60); c.queueDepth = 6; c.showsCursor = true
                c.pixelFormat = kCVPixelFormatType_420YpCbCr8BiPlanarVideoRange; c.colorSpaceName = CGColorSpace.sRGB
                c.capturesAudio = sound; c.excludesCurrentProcessAudio = true; c.sampleRate = 48_000; c.channelCount = 2
                let writer = try AVAssetWriter(outputURL: file, fileType: .mp4)
                // Written in pieces, so that even after a crash most of it is there.
                writer.movieFragmentInterval = CMTime(value: 10, timescale: 1)
                let video = AVAssetWriterInput(mediaType: .video, outputSettings: [
                    AVVideoCodecKey: AVVideoCodecType.h264, AVVideoWidthKey: w, AVVideoHeightKey: h,
                    AVVideoCompressionPropertiesKey: [AVVideoAverageBitRateKey: min(40_000_000, max(4_000_000, w * h * 4)), AVVideoExpectedSourceFrameRateKey: 60, AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel]])
                video.expectsMediaDataInRealTime = true
                writer.add(video)
                var audio: AVAssetWriterInput?
                if sound {
                    let a = AVAssetWriterInput(mediaType: .audio, outputSettings: [AVFormatIDKey: kAudioFormatMPEG4AAC, AVSampleRateKey: 48_000, AVNumberOfChannelsKey: 2, AVEncoderBitRateKey: 192_000])
                    a.expectsMediaDataInRealTime = true
                    writer.add(a); audio = a
                }
                guard writer.startWriting() else { throw writer.error ?? CocoaError(.fileWriteUnknown) }
                queue.sync { (self.writer, self.video, self.audio, self.began, self.last) = (writer, video, audio, false, .zero) }
                let s = SCStream(filter: filter, configuration: c, delegate: self)
                try s.addStreamOutput(self, type: .screen, sampleHandlerQueue: queue)
                if sound { try s.addStreamOutput(self, type: .audio, sampleHandlerQueue: queue) }
                try await s.startCapture()
                running = s
                awake = ProcessInfo.processInfo.beginActivity(options: [.idleDisplaySleepDisabled, .userInitiated], reason: "Recording the screen")
                if stopping { stop() }
            } catch {
                Log.add("The recording didn't start: \(error.localizedDescription)")
                queue.sync { writer?.cancelWriting(); writer = nil; video = nil; audio = nil }
                state = .no
                onEnd?(nil, "The recording didn't start")
            }
        }
    }

    /// Ends it and keeps the film.
    @MainActor func stop() {
        stopping = true
        guard state == .on || state == .starting, let s = running else { return }
        state = .saving; running = nil
        Task { @MainActor in
            try? await s.stopCapture()
            finish()
        }
    }

    @MainActor private func finish() {
        if let awake { ProcessInfo.processInfo.endActivity(awake) }
        awake = nil
        queue.async { [self] in
            guard let w = writer else { DispatchQueue.main.async { self.end(nil, nil) }; return }
            let any = began
            guard any, w.status == .writing else { (writer, began, still) = (nil, false, nil); let e = w.error; w.cancelWriting(); DispatchQueue.main.async { self.end(nil, e) }; return }
            // The last picture stays until now, even if nothing moved since.
            let now = CMClockGetTime(CMClockGetHostTimeClock())
            again(now)
            (writer, began, still) = (nil, false, nil)
            video?.markAsFinished(); audio?.markAsFinished()
            w.endSession(atSourceTime: CMTimeMaximum(now, last))
            w.finishWriting { DispatchQueue.main.async { self.end(w.status == .completed ? w.outputURL : nil, w.error) } }
        }
    }
    private func end(_ file: URL?, _ e: Error?) {
        if let e { Log.add("Recording: \(e.localizedDescription)") }
        state = .no; since = nil
        onEnd?(file, file == nil ? "The recording couldn't be saved" : nil)
    }

    func stream(_ s: SCStream, didOutputSampleBuffer b: CMSampleBuffer, of type: SCStreamOutputType) {
        guard b.isValid, let writer, writer.status == .writing else { return }
        let at = b.presentationTimeStamp
        if type == .screen {
            guard let a = (CMSampleBufferGetSampleAttachmentsArray(b, createIfNecessary: false) as? [[SCStreamFrameInfo: Any]])?.first,
                  let r = a[.status] as? Int, SCFrameStatus(rawValue: r) == .complete, b.imageBuffer != nil else { return }
            if !began {
                began = true
                writer.startSession(atSourceTime: at)
                DispatchQueue.main.async { if self.state == .starting { self.since = Date(); self.state = .on } }
            }
            if video?.isReadyForMoreMediaData == true, at > last || last == .zero { video?.append(b); last = at; still = b }
        } else if type == .audio, began {
            if (at - last).seconds > 0.5 { again(at) }
            if audio?.isReadyForMoreMediaData == true { audio?.append(b) }
        }
    }

    /// macOS only sends a picture when something moves. Without this the film would hold back the sound meanwhile.
    private func again(_ at: CMTime) {
        guard at > last, video?.isReadyForMoreMediaData == true, let still,
              let b = try? CMSampleBuffer(copying: still, withNewTiming: [CMSampleTimingInfo(duration: .invalid, presentationTimeStamp: at, decodeTimeStamp: .invalid)]) else { return }
        video?.append(b); last = at
    }

    /// macOS ends it by itself when the screen goes away or someone stops it from the menu bar.
    func stream(_ s: SCStream, didStopWithError error: Error) {
        Log.add("The recording ended: \(error.localizedDescription)")
        DispatchQueue.main.async {
            guard self.running === s else { return }
            self.running = nil; self.state = .saving
            MainActor.assumeIsolated { self.finish() }
        }
    }
}

/// Reads words in a picture, on this Mac.
enum Reader {
    static func read(_ image: CGImage) throws -> String {
        let r = VNRecognizeTextRequest()
        r.recognitionLevel = .accurate; r.usesLanguageCorrection = true; r.automaticallyDetectsLanguage = true
        try VNImageRequestHandler(cgImage: image).perform([r])
        return lines((r.results ?? []).compactMap { o in o.topCandidates(1).first.map { (o.boundingBox, $0.string) } })
    }

    /// From top to bottom. What sits at the same height becomes one line, from left to right.
    static func lines(_ found: [(CGRect, String)]) -> String {
        var rows: [[(CGRect, String)]] = []
        for f in found.sorted(by: { $0.0.midY > $1.0.midY }) {
            if let l = rows.last?.first, abs(l.0.midY - f.0.midY) < min(l.0.height, f.0.height) * 0.5 { rows[rows.count - 1].append(f) } else { rows.append([f]) }
        }
        return rows.map { $0.sorted { $0.0.minX < $1.0.minX }.map(\.1).joined(separator: " ") }.joined(separator: "\n")
    }
}

/// What the buttons, the menu and the shortcuts do: record, copy words from the screen, and pick a color.
final class Tools {
    private weak var notch: NotchController?
    private var busy = false, sampler: NSColorSampler?, keys: [EventHotKeyRef?] = []

    init(_ n: NotchController) {
        notch = n
        n.state.recorder.onEnd = { [weak self] file, wrong in
            guard let s = self?.notch?.state else { return }
            guard let file else { if let wrong { s.did(wrong, bad: true) }; return }
            // It waits on the shelf, ready to be dragged somewhere.
            s.shelf.add([file])
            if s.isOpen { s.did("Recording saved", says: true) } else { s.show(Pop(symbol: "record.circle", left: "Recording saved", right: file.deletingLastPathComponent().lastPathComponent, tint: .white, kind: .card, page: .shelf, pressing: true), for: 7) }
        }
    }

    /// Control, Option and a letter. macOS gives these to the app without any permission.
    func shortcuts() {
        var kind = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, e, me in
            var id = EventHotKeyID()
            GetEventParameter(e, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil, MemoryLayout<EventHotKeyID>.size, nil, &id)
            let t = Unmanaged<Tools>.fromOpaque(me!).takeUnretainedValue(), n = Int(id.id)
            DispatchQueue.main.async { MainActor.assumeIsolated { t.pressed(n) } }
            return noErr
        }, 1, &kind, Unmanaged.passUnretained(self).toOpaque(), nil)
        letters()
    }
    /// Also after the AI parts were switched on or off, so a shortcut that does nothing isn't kept from other apps.
    func letters() {
        for k in keys { if let k { UnregisterEventHotKey(k) } }
        keys = []
        for (id, k) in Self.wanted {
            var ref: EventHotKeyRef?
            // The voice commands have keys of their own.
            let with = (id == 30 ? Spoken.shortcut(Spoken.keys)?.modifiers : nil) ?? controlKey | optionKey
            RegisterEventHotKey(UInt32(k), UInt32(with), EventHotKeyID(signature: 0x46554E4C, id: UInt32(id)), GetApplicationEventTarget(), 0, &ref)
            keys.append(ref)
        }
    }
    /// The pages that Control, Option and a number open.
    static let numbered: [Page] = [.home, .controls, .search, .tray, .timer, .calendar, .weather, .music, .claude]
    private static var wanted: [(Int, Int)] {
        var l: [(Int, Int)] = []
        if Prefs.tapeKeys { l.append((1, kVK_ANSI_R)) }
        if Prefs.wordKeys { l.append((2, kVK_ANSI_T)) }
        if Prefs.colorKeys { l.append((3, kVK_ANSI_C)) }
        if Prefs.askKeys, Edition.ai { l.append((4, kVK_ANSI_A)) }
        if Prefs.openKeys { l += [(5, kVK_ANSI_N), (6, kVK_ANSI_H), (7, kVK_ANSI_K), (21, kVK_ANSI_G)] }
        if Prefs.copyKeys { l.append((8, kVK_ANSI_V)) }
        if let k = Spoken.keyCode { l.append((30, k)) }
        if Prefs.micKeys { l.append((9, kVK_ANSI_M)) }
        if Prefs.pageKeys { l += [kVK_ANSI_1, kVK_ANSI_2, kVK_ANSI_3, kVK_ANSI_4, kVK_ANSI_5, kVK_ANSI_6, kVK_ANSI_7, kVK_ANSI_8, kVK_ANSI_9].enumerated().map { (11 + $0.offset, $0.element) } }
        return l
    }
    @MainActor private func pressed(_ n: Int) {
        guard let notch else { return }
        switch n {
        case 1: record()
        case 2: grab()
        case 3: pick()
        case 4: notch.askClaude()
        case 5: notch.toggle(nil)
        case 6: notch.hide()
        case 7: notch.toggle(.search)
        case 8: notch.toggle(.copies)
        case 9: mute()
        case 30: Spoken.shared.toggle()
        // Escape, while there's something of ours to close.
        case 90: Spoken.shared.escape()
        // The grid of tools, ready for its number or a few letters.
        case 21:
            guard Gizmos.shared.grid else { return }
            notch.toggle(.more)
            if notch.state.isOpen, notch.state.page == .more { Gizmos.shared.keys = true }
        default: if Self.numbered.indices.contains(n - 11) { notch.toggle(Self.numbered[n - 11]) }
        }
    }
    func mute() {
        guard let s = notch?.state, !s.locked else { return }
        s.controls.askMic()
        guard s.controls.micMuted != nil else { s.did("This microphone can't be muted", bad: true); return }
        s.controls.toggleMic()
        s.did(s.controls.micMuted == true ? "Mic is off" : "Mic is on", says: true)
    }

    /// An open notch gets out of the way first.
    private func clear(_ go: @escaping @MainActor () -> Void) {
        let open = notch?.state.isOpen == true
        if open { notch?.close() }
        DispatchQueue.main.asyncAfter(deadline: .now() + (open ? 0.45 : 0.05)) { MainActor.assumeIsolated { if !Typist.isLocked { go() } } }
    }

    private func mayLook() -> Bool {
        if Permission.screen { return true }
        clear { Permits.shared.ask(.screen); self.notch?.state.did("Allow it, then try again", bad: true) }
        return false
    }

    @MainActor func record() {
        guard let s = notch?.state else { return }
        if s.recorder.state == .on || s.recorder.state == .starting { s.recorder.stop(); return }
        guard s.recorder.state == .no, mayLook() else { return }
        clear { s.recorder.start(display: (Place.screen?.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value, sound: Prefs.tapeSound) }
    }

    /// Lets the person drag a box with macOS' own cross, and copies the words in it.
    @MainActor func grab() {
        guard !busy, mayLook() else { return }
        busy = true
        clear {
            let file = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString + ".png"), p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture"); p.arguments = ["-i", "-s", "-x", file.path]
            p.terminationHandler = { _ in
                let image = NSImage(contentsOf: file)?.cgImage(forProposedRect: nil, context: nil, hints: nil), words = image.map { i in Result { try Reader.read(i) } }
                try? FileManager.default.removeItem(at: file)
                DispatchQueue.main.async {
                    self.busy = false
                    guard let words, let s = self.notch?.state else { return } // cancelled
                    switch words {
                    case .failure: s.did("Couldn't read that", bad: true)
                    case .success(""): s.did("No words there", bad: true)
                    case .success(let t): self.copy(t); s.did("Text copied")
                    }
                }
            }
            do { try p.run() } catch { self.busy = false; self.notch?.state.did("Couldn't look at the screen", bad: true) }
        }
        // If the screen was locked in the meantime, it never began.
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { if Typist.isLocked { self.busy = false } }
    }

    /// macOS' own magnifying glass, which needs no permission.
    @MainActor func pick() {
        guard sampler == nil else { return }
        clear {
            let s = NSColorSampler()
            self.sampler = s
            s.show { c in
                self.sampler = nil
                guard let c, let hex = Self.words(c, Prefs.colorAs) else { return }
                self.copy(hex)
                self.notch?.state.did("\(hex) copied", swatch: Color(nsColor: c))
            }
        }
    }
    static let ways = ["HEX", "RGB", "HSL"]
    /// In the way that was chosen.
    static func words(_ c: NSColor, _ way: Int) -> String? {
        guard way > 0, let s = c.usingColorSpace(.sRGB) else { return hex(c) }
        let r = Double(max(0, min(1, s.redComponent))), g = Double(max(0, min(1, s.greenComponent))), b = Double(max(0, min(1, s.blueComponent)))
        if way == 1 { return "rgb(\(Int((r * 255).rounded())), \(Int((g * 255).rounded())), \(Int((b * 255).rounded())))" }
        let most = max(r, g, b), least = min(r, g, b), d = most - least, l = (most + least) / 2
        var h = d == 0 ? 0 : most == r ? (g - b) / d : most == g ? (b - r) / d + 2 : (r - g) / d + 4
        if h < 0 { h += 6 }
        let full = d == 0 ? 0 : d / (1 - abs(2 * l - 1))
        return "hsl(\(Int((h * 60).rounded()) % 360), \(Int((full * 100).rounded()))%, \(Int((l * 100).rounded()))%)"
    }
    static func hex(_ c: NSColor) -> String? {
        guard let s = c.usingColorSpace(.sRGB) else { return nil }
        func n(_ v: CGFloat) -> Int { Int((max(0, min(1, v)) * 255).rounded()) }
        return String(format: "#%02X%02X%02X", n(s.redComponent), n(s.greenComponent), n(s.blueComponent))
    }

    private func copy(_ s: String) { NSPasteboard.general.clearContents(); NSPasteboard.general.setString(s, forType: .string) }
}
