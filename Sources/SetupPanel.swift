import AppKit
import Combine
import SwiftUI

/// The window of the first setup: one black panel that grows out of the notch. On a Mac without one it's a rounded panel
/// that comes down from the top of the screen. What it shows always begins below the camera.
final class SetupPanel: NSWindow {
    /// How much of the top the camera has.
    private(set) var inset: CGFloat = 0
    private var ears: Set<AnyCancellable> = []

    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { true }
    // macOS would keep it below the menu bar.
    override func constrainFrameRect(_ r: NSRect, to screen: NSScreen?) -> NSRect { r }
    // There's no close button of macOS' own for Command-W to press.
    override func performClose(_ sender: Any?) { close() }

    convenience init(_ s: Setup) {
        self.init(contentRect: .zero, styleMask: [.borderless, .closable, .miniaturizable], backing: .buffered, defer: false)
        let screen = NSScreen.screens.first ?? NSScreen.main, place = screen.map { Place($0) }
        let notch = place.map { $0.real ? CGSize(width: $0.width, height: $0.height) : CGSize(width: 120, height: 10) } ?? CGSize(width: 120, height: 10)
        inset = place?.real == true ? notch.height : 0
        isOpaque = false; backgroundColor = .clear; hasShadow = true; isReleasedWhenClosed = false; title = "FaceNotch"
        appearance = NSAppearance(named: .darkAqua); isMovableByWindowBackground = inset == 0
        setFrame(spot(Setup.size(s.step), on: screen), display: false)
        let v = NSHostingView(rootView: SetupShell(s: s, inset: inset, notch: notch) { [weak self] in self?.close() }); v.sizingOptions = []
        contentView = v
        // Above the menu bar at a notch, but never over macOS' questions or System Settings.
        Permits.shared.$asking.receive(on: DispatchQueue.main).sink { [weak self] a in self?.rise(a == nil && NSApp.isActive) }.store(in: &ears)
        let c = NotificationCenter.default
        c.publisher(for: NSApplication.didResignActiveNotification).sink { [weak self] _ in self?.rise(false) }.store(in: &ears)
        c.publisher(for: NSApplication.didBecomeActiveNotification).sink { [weak self] _ in self?.rise(Permits.shared.asking == nil) }.store(in: &ears)
    }
    private func rise(_ up: Bool) { level = up && inset > 0 ? .statusBar : .normal }

    private func spot(_ z: CGSize, on screen: NSScreen?) -> NSRect {
        guard let screen else { return NSRect(origin: .zero, size: z) }
        let all = screen.frame, high = z.height + inset
        let x = all.midX + (inset > 0 ? Place(screen).shift : 0) - z.width / 2, top = inset > 0 ? all.maxY : screen.visibleFrame.maxY - 8
        return NSRect(x: x.rounded(), y: top - high, width: z.width, height: high)
    }
    /// It grows and shrinks from the top.
    func fit(_ z: CGSize) {
        let to = spot(z, on: screen ?? NSScreen.screens.first)
        if abs(frame.width - to.width) < 0.5, abs(frame.height - to.height) < 0.5 { return }
        if !isVisible || NSWorkspace.shared.accessibilityDisplayShouldReduceMotion { setFrame(to, display: true); return invalidateShadow() }
        NSAnimationContext.runAnimationGroup({ $0.duration = 0.34; $0.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut); animator().setFrame(to, display: true) }) { [weak self] in self?.invalidateShadow() }
    }
}

/// The black shape around the setup, and the way it grows out of the notch.
struct SetupShell: View {
    let s: Setup
    let inset: CGFloat, notch: CGSize, close: () -> Void
    @State private var open = false
    @Environment(\.accessibilityReduceMotion) private var reduced

    private var shape: UnevenRoundedRectangle {
        let top: CGFloat = inset > 0 ? 0 : 30
        return UnevenRoundedRectangle(topLeadingRadius: top, bottomLeadingRadius: 30, bottomTrailingRadius: 30, topTrailingRadius: top, style: .continuous)
    }

    var body: some View {
        GeometryReader { g in
            MainWindow(s: s).padding(.top, inset).opacity(open ? 1 : 0)
                .frame(width: g.size.width, height: g.size.height).background(Color.black)
                .overlay(alignment: .topTrailing) {
                    Button(action: close) { Image(systemName: "xmark").font(.system(size: 10, weight: .bold)).foregroundStyle(.white.opacity(0.7)).frame(width: 24, height: 24).background(Circle().fill(.white.opacity(0.12))) }
                        .buttonStyle(Press()).help("Close").accessibilityLabel("Close").padding(.top, inset + 12).padding(.trailing, 14).opacity(open ? 1 : 0)
                }
                .overlay { shape.strokeBorder(.white.opacity(inset > 0 ? 0 : 0.12), lineWidth: 1) }
                .mask(alignment: .top) { shape.frame(width: open ? g.size.width : min(notch.width, g.size.width), height: open ? g.size.height : min(notch.height, g.size.height)) }
        }
        .environment(\.colorScheme, .dark).ignoresSafeArea()
        .onAppear {
            withAnimation(reduced ? .easeOut(duration: 0.15) : .spring(response: 0.46, dampingFraction: 0.86)) { open = true }
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) { NSApp.windows.first { $0 is SetupPanel }?.invalidateShadow() }
        }
    }
}
