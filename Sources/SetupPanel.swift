import AppKit
import Combine
import SwiftUI

/// The notch's outline: a flat top, ears that curve inward, and smooth lower corners.
struct Eared: Shape {
    var ears: CGFloat, corner: CGFloat
    func path(in r: CGRect) -> Path {
        let e = min(ears, r.height / 2, r.width / 4), c = max(0, min(corner, r.height - e, r.width / 2 - e)), k = c * 0.36
        let x = r.minX, y = r.minY, w = r.width, h = r.height
        func at(_ px: CGFloat, _ py: CGFloat) -> CGPoint { CGPoint(x: x + px, y: y + py) }
        var p = Path()
        p.move(to: at(0, 0))
        p.addCurve(to: at(e, e), control1: at(e * 0.55, 0), control2: at(e, e * 0.45))
        p.addLine(to: at(e, h - c))
        p.addCurve(to: at(e + c, h), control1: at(e, h - k), control2: at(e + k, h))
        p.addLine(to: at(w - e - c, h))
        p.addCurve(to: at(w - e, h - c), control1: at(w - e - k, h), control2: at(w - e, h - k))
        p.addLine(to: at(w - e, e))
        p.addCurve(to: at(w, 0), control1: at(w - e, e * 0.45), control2: at(w - e * 0.55, 0))
        p.closeSubpath()
        return p
    }
}

/// The window of the first setup: one black panel that grows out of the notch. On a Mac without one it's an island that
/// comes down from the top of the screen. What it shows always begins below the camera.
final class SetupPanel: NSWindow {
    /// See-through room around the panel, for its shadow.
    static let side: CGFloat = 48, below: CGFloat = 56
    static let ears: CGFloat = 14
    /// How much of the top the camera has.
    private(set) var inset: CGFloat = 0
    private var links: Set<AnyCancellable> = []

    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { true }
    // macOS would keep it below the menu bar.
    override func constrainFrameRect(_ r: NSRect, to screen: NSScreen?) -> NSRect { r }
    // There's no close button of macOS' own for Command-W to press.
    override func performClose(_ sender: Any?) { close() }
    // Without a title bar, the menu's Close may stay gray, so Command-W is heard here too.
    override func performKeyEquivalent(with e: NSEvent) -> Bool {
        if e.modifierFlags.intersection([.command, .option, .control, .shift]) == .command, e.charactersIgnoringModifiers == "w" { close(); return true }
        return super.performKeyEquivalent(with: e)
    }

    convenience init(_ s: Setup) {
        self.init(contentRect: .zero, styleMask: [.borderless, .closable, .miniaturizable], backing: .buffered, defer: false)
        let screen = NSScreen.screens.first ?? NSScreen.main, place = screen.map { Place($0) }
        let notch = place.map { $0.real ? CGSize(width: $0.width, height: $0.height) : CGSize(width: 120, height: 10) } ?? CGSize(width: 120, height: 10)
        inset = place?.real == true ? notch.height : 0
        isOpaque = false; backgroundColor = .clear; hasShadow = false; isReleasedWhenClosed = false; title = "FaceNotch"
        appearance = NSAppearance(named: .darkAqua); isMovableByWindowBackground = inset == 0
        setFrame(spot(Setup.size(s.step), on: screen), display: false)
        let v = NSHostingView(rootView: SetupShell(s: s, inset: inset, notch: notch, close: { [weak self] in self?.close() })); v.sizingOptions = []
        contentView = v
        // Above the menu bar at a notch, but never over macOS' questions or System Settings.
        Permits.shared.$asking.receive(on: DispatchQueue.main).sink { [weak self] a in self?.rise(a == nil && NSApp.isActive) }.store(in: &links)
        let c = NotificationCenter.default
        c.publisher(for: NSApplication.didResignActiveNotification).sink { [weak self] _ in self?.rise(false) }.store(in: &links)
        c.publisher(for: NSApplication.didBecomeActiveNotification).sink { [weak self] _ in self?.rise(Permits.shared.asking == nil) }.store(in: &links)
    }
    private func rise(_ up: Bool) { level = up && inset > 0 ? .statusBar : .normal }

    private func spot(_ z: CGSize, on screen: NSScreen?) -> NSRect {
        let wide = z.width + (inset > 0 ? 2 * Self.ears : 0) + 2 * Self.side
        guard let screen else { return NSRect(x: 0, y: 0, width: wide, height: z.height + Self.below) }
        let all = screen.frame, high = z.height + inset + Self.below
        let x = all.midX + (inset > 0 ? Place(screen).shift : 0) - wide / 2, top = inset > 0 ? all.maxY : screen.visibleFrame.maxY - 8
        return NSRect(x: x.rounded(), y: top - high, width: wide, height: high)
    }
    /// It grows and shrinks from the top, in 0.26 s.
    func fit(_ z: CGSize) {
        let to = spot(z, on: screen ?? NSScreen.screens.first)
        if abs(frame.width - to.width) < 0.5, abs(frame.height - to.height) < 0.5 { return }
        if !isVisible || NSWorkspace.shared.accessibilityDisplayShouldReduceMotion { return setFrame(to, display: true) }
        NSAnimationContext.runAnimationGroup { $0.duration = 0.26; $0.timingFunction = CAMediaTimingFunction(name: .easeOut); self.animator().setFrame(to, display: true) }
    }
}

/// The black shape around the setup, and the way it grows out of the closed notch.
struct SetupShell: View {
    let s: Setup
    let inset: CGFloat, notch: CGSize
    let close: () -> Void
    @State private var open = false
    @Environment(\.accessibilityReduceMotion) private var reduced

    private var shape: AnyShape {
        inset > 0 ? AnyShape(Eared(ears: SetupPanel.ears, corner: 46)) : AnyShape(RoundedRectangle(cornerRadius: 46, style: .continuous))
    }

    var body: some View {
        GeometryReader { g in
            let w = max(0, g.size.width - 2 * SetupPanel.side), h = max(0, g.size.height - SetupPanel.below)
            let now = CGSize(width: open || reduced ? w : min(w, notch.width + 2 * SetupPanel.ears), height: open || reduced ? h : min(h, notch.height))
            ZStack(alignment: .top) {
                shape.fill(.black).frame(width: now.width, height: now.height).shadow(color: .black.opacity(0.5), radius: 18, y: 8)
                MainWindow(s: s).padding(.top, inset).padding(.horizontal, inset > 0 ? SetupPanel.ears : 0)
                    .frame(width: w, height: h).opacity(open ? 1 : 0)
                    .mask(alignment: .top) { shape.frame(width: now.width, height: now.height) }
                shape.stroke(LinearGradient(colors: [.clear, .white.opacity(0.1)], startPoint: .top, endPoint: .bottom), lineWidth: 1).frame(width: now.width, height: now.height).allowsHitTesting(false)
                // There's no title bar, and the first screen has no other way out.
                Button(action: close) { Image(systemName: "xmark").font(.system(size: 10, weight: .bold)).foregroundStyle(.white.opacity(0.55)).frame(width: 22, height: 22).background(Circle().fill(.white.opacity(0.1))).contentShape(Circle()) }
                    .buttonStyle(.plain).help("Close").accessibilityLabel("Close")
                    .padding(.top, inset > 0 ? max(4, (inset - 22) / 2) : 12).padding(.trailing, 20)
                    .frame(width: w, alignment: .topTrailing).opacity(open ? 1 : 0)
            }.frame(width: g.size.width, height: g.size.height, alignment: .top)
        }
        .opacity(reduced && !open ? 0 : 1)
        .environment(\.colorScheme, .dark).ignoresSafeArea()
        .onAppear { withAnimation(reduced ? .easeOut(duration: 0.15) : .spring(response: 0.28, dampingFraction: 1)) { open = true } }
    }
}
