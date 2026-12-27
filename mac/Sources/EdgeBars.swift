import AppKit
import SwiftUI

/// Another look for volume and brightness: a slim bar at the right edge of the screen, instead of the notch.
final class EdgeBars {
    static let shared = EdgeBars()
    final class Level: ObservableObject {
        @Published var value = 0.0
        @Published var symbol = "speaker.wave.2.fill"
        @Published var shown = false
    }
    let level = Level()
    private var panel: NSPanel?, hide: DispatchWorkItem?, watch: Timer?, light: Float?
    private var on: Bool { Edition.notch && Gizmos.shared.isOn("edgeBars") }

    /// Brightness has no public way of telling that it changed, so it's asked for, only while the bars are on.
    func follow() {
        watch?.invalidate(); watch = nil; light = nil
        guard on else { panel?.orderOut(nil); return }
        let t = Timer(timeInterval: 0.5, repeats: true) { [weak self] _ in self?.look() }
        t.tolerance = 0.2; RunLoop.main.add(t, forMode: .common); watch = t
    }
    private func look() {
        guard CGDisplayIsAsleep(CGMainDisplayID()) == 0, !Typist.isLocked, let b = Private.brightness else { return }
        // A step of the keys is a sixteenth. What the light sensor does by itself is much finer.
        if let l = light, abs(b - l) > 0.03 { show(Double(b), "sun.max.fill") }
        light = b
    }
    /// Whether the volume would show here.
    var showsVolume: Bool { on && !Typist.isLocked }
    /// Whether it shows the volume, so the notch doesn't have to.
    func volume(_ v: Float, _ muted: Bool) -> Bool {
        guard showsVolume else { return false }
        show(muted ? 0 : Double(v), muted || v == 0 ? "speaker.slash.fill" : "speaker.wave.2.fill")
        return true
    }
    private func show(_ v: Double, _ symbol: String) {
        guard let screen = Place.screen else { return }
        let size = CGSize(width: 36, height: 220)
        let p: NSPanel = panel ?? { () -> NSPanel in
            let p = NSPanel(contentRect: NSRect(origin: .zero, size: size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
            p.isOpaque = false; p.backgroundColor = .clear; p.hasShadow = false; p.ignoresMouseEvents = true; p.isReleasedWhenClosed = false; p.hidesOnDeactivate = false; p.animationBehavior = .none
            p.level = .statusBar; p.collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenAuxiliary, .ignoresCycle]
            p.contentView = NSHostingView(rootView: EdgeBar(level: level))
            panel = p; return p
        }()
        p.setFrame(NSRect(x: screen.visibleFrame.maxX - size.width - 10, y: screen.frame.midY - size.height / 2, width: size.width, height: size.height), display: true)
        p.orderFrontRegardless()
        level.symbol = symbol
        withAnimation(.small) { level.value = max(0, min(1, v)); level.shown = true }
        hide?.cancel()
        let w = DispatchWorkItem { [weak self] in
            withAnimation(.easeOut(duration: 0.25)) { self?.level.shown = false }
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) { if self?.level.shown == false { self?.panel?.orderOut(nil) } }
        }
        hide = w
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.6, execute: w)
    }
}

private struct EdgeBar: View {
    @ObservedObject var level: EdgeBars.Level
    var body: some View {
        VStack(spacing: 10) {
            GeometryReader { g in
                ZStack(alignment: .bottom) { Capsule().fill(.white.opacity(0.18)); Capsule().fill(.white).frame(height: g.size.height * level.value) }
            }.frame(width: 6)
            Image(systemName: level.symbol).font(.system(size: 12, weight: .semibold)).foregroundStyle(.white).frame(height: 16)
        }
        .padding(.vertical, 14).frame(maxWidth: .infinity, maxHeight: .infinity).background(Capsule().fill(.black.opacity(0.85)))
        .opacity(level.shown ? 1 : 0)
    }
}
