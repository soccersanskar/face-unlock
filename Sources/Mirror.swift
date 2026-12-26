import AVFoundation
import SwiftUI

/// The camera as a mirror. It only runs while the page is open, and nothing is kept.
final class Mirror: ObservableObject {
    enum State: Equatable { case off, asking, refused, none, on }
    @Published private(set) var state = State.off
    private(set) lazy var session = AVCaptureSession()
    private let queue = DispatchQueue(label: "mirror", qos: .userInitiated)
    private var wanted = false, still = false

    func follow(_ on: Bool) {
        if still { return }
        wanted = on
        if !on { if state == .off { return }; state = .off; queue.async { self.session.stopRunning(); self.session.inputs.forEach { self.session.removeInput($0) } }; return }
        switch AVCaptureDevice.authorizationStatus(for: .video) {
        case .authorized: begin()
        case .notDetermined:
            state = .asking
            AVCaptureDevice.requestAccess(for: .video) { ok in DispatchQueue.main.async { if self.wanted { if ok { self.begin() } else { self.state = .refused } } } }
        default: state = .refused
        }
    }
    private func begin() {
        queue.async {
            guard let d = Self.choose(), let i = try? AVCaptureDeviceInput(device: d) else { DispatchQueue.main.async { self.state = .none }; return }
            self.session.beginConfiguration()
            self.session.sessionPreset = self.session.canSetSessionPreset(.hd1280x720) ? .hd1280x720 : .high
            self.session.inputs.forEach { self.session.removeInput($0) }
            let ok = self.session.canAddInput(i)
            if ok { self.session.addInput(i) }
            self.session.commitConfiguration()
            if ok { self.session.startRunning() }
            DispatchQueue.main.async {
                if self.wanted { withAnimation(.open) { self.state = ok ? .on : .none } } else { self.queue.async { self.session.stopRunning() } }
            }
        }
    }
    /// The Mac's own camera first, and not a phone that happens to be near.
    private static func choose() -> AVCaptureDevice? {
        AVCaptureDevice.default(.builtInWideAngleCamera, for: .video, position: .unspecified) ?? AVCaptureDevice.DiscoverySession(deviceTypes: [.external], mediaType: .video, position: .unspecified).devices.first
    }
    func pretend(_ s: State) { still = true; state = s }

    struct Glass: NSViewRepresentable {
        let session: AVCaptureSession
        final class Layered: NSView {
            let picture: AVCaptureVideoPreviewLayer
            init(_ s: AVCaptureSession) {
                picture = AVCaptureVideoPreviewLayer(session: s)
                super.init(frame: .zero)
                picture.videoGravity = .resizeAspectFill
                layer = CALayer(); wantsLayer = true; layer?.addSublayer(picture)
            }
            required init?(coder: NSCoder) { nil }
            override func layout() {
                super.layout()
                CATransaction.begin(); CATransaction.setDisableActions(true); picture.frame = bounds; CATransaction.commit()
                // The other way round, as in a real mirror.
                if let c = picture.connection, c.isVideoMirroringSupported { c.automaticallyAdjustsVideoMirroring = false; c.isVideoMirrored = true }
            }
        }
        func makeNSView(context: Context) -> Layered { Layered(session) }
        func updateNSView(_ v: Layered, context: Context) { v.needsLayout = true }
    }
}

struct MirrorPage: View {
    @ObservedObject var mirror: Mirror
    var back: () -> Void
    var body: some View {
        VStack(spacing: 8) {
            Heading(title: "Mirror", back: back)
            ZStack {
                RoundedRectangle(cornerRadius: 18, style: .continuous).fill(.white.opacity(0.05))
                switch mirror.state {
                case .on: Mirror.Glass(session: mirror.session).transition(.opacity)
                case .refused:
                    VStack(spacing: 6) {
                        Empty(symbol: "video.slash", title: "macOS doesn't allow it yet", detail: "Nothing of what the mirror shows is kept.")
                        PermitHint(.camera) { mirror.follow(true) }.padding(.bottom, 14)
                    }
                case .none: Empty(symbol: "video.slash", title: "No camera found", detail: "Or another app doesn't let go of it.")
                case .asking: Empty(symbol: "person.crop.square", title: "macOS asks once", detail: "Allow the camera to see yourself here. Nothing is kept.")
                case .off: ProgressView().controlSize(.small)
                }
            }.clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
        }
    }
}
