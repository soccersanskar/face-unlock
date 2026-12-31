import AppKit

/// A small ripple or burst where somebody clicks, in a window that the pointer goes through.
/// The mouse is only listened to while one of them is chosen.
final class PointerClicks {
    static let shared = PointerClicks()
    static let names = ["Off", "Ripple", "Burst"]
    static let side: CGFloat = 80, time = 0.3
    private var kind = 0, rgb = 0, ears: [Any] = [], live: [NSPanel] = []
    var listening: Bool { !ears.isEmpty }
    /// How many signs are on the screen.
    var showing: Int { live.count }

    func set(_ kind: Int, rgb: Int) {
        (self.kind, self.rgb) = (kind, rgb)
        if kind == 0 {
            ears.forEach { NSEvent.removeMonitor($0) }; ears = []
            live.forEach { $0.orderOut(nil) }; live = []
        } else if ears.isEmpty {
            let what: NSEvent.EventTypeMask = [.leftMouseDown, .rightMouseDown]
            // One hears the clicks in other apps, one those in this one. Mouse clicks need no permission.
            if let a = NSEvent.addGlobalMonitorForEvents(matching: what, handler: { [weak self] _ in self?.show(NSEvent.mouseLocation) }) { ears.append(a) }
            if let b = NSEvent.addLocalMonitorForEvents(matching: what, handler: { [weak self] e in self?.show(NSEvent.mouseLocation); return e }) { ears.append(b) }
        }
    }

    /// The lines of the effect, at its start (0) and its end (1), around the middle of the window.
    static func path(_ kind: Int, _ t: CGFloat) -> CGPath {
        let c = side / 2, p = CGMutablePath()
        if kind == 2 {
            for i in 0..<8 {
                let a = CGFloat(i) * .pi / 4, from = 8 + 18 * t, long = 3 + 9 * (1 - t)
                p.move(to: CGPoint(x: c + cos(a) * from, y: c + sin(a) * from))
                p.addLine(to: CGPoint(x: c + cos(a) * (from + long), y: c + sin(a) * (from + long)))
            }
        } else {
            let r = 5 + 24 * t
            p.addEllipse(in: CGRect(x: c - r, y: c - r, width: 2 * r, height: 2 * r))
        }
        return p
    }

    private func show(_ at: CGPoint) {
        guard kind != 0, live.count < 6 else { return }
        let s = Self.side
        let w = NSPanel(contentRect: NSRect(x: at.x - s / 2, y: at.y - s / 2, width: s, height: s), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        w.isOpaque = false; w.backgroundColor = .clear; w.hasShadow = false; w.ignoresMouseEvents = true; w.hidesOnDeactivate = false
        w.level = .screenSaver; w.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        w.isReleasedWhenClosed = false; w.animationBehavior = .none
        let v = NSView(frame: NSRect(x: 0, y: 0, width: s, height: s))
        v.wantsLayer = true
        let l = CAShapeLayer()
        l.frame = v.bounds
        l.fillColor = nil; l.strokeColor = PointerArt.cg(rgb); l.lineWidth = 2.5; l.lineCap = .round
        l.shadowColor = PointerArt.cg(PointerArt.light(rgb) ? PointerArt.dark : 0xFFFFFF); l.shadowOpacity = 0.7; l.shadowRadius = 1.2; l.shadowOffset = .zero
        l.path = Self.path(kind, 1); l.opacity = 0
        v.layer?.addSublayer(l)
        w.contentView = v
        // Never the key window, so whoever was typing goes on.
        w.orderFrontRegardless()
        live.append(w)
        let grow = CABasicAnimation(keyPath: "path"); grow.fromValue = Self.path(kind, 0); grow.toValue = Self.path(kind, 1)
        let fade = CABasicAnimation(keyPath: "opacity"); fade.fromValue = 1; fade.toValue = 0
        fade.timingFunction = CAMediaTimingFunction(name: .easeIn)
        let both = CAAnimationGroup(); both.animations = [grow, fade]; both.duration = Self.time
        both.timingFunction = CAMediaTimingFunction(name: .easeOut)
        l.add(both, forKey: "click")
        DispatchQueue.main.asyncAfter(deadline: .now() + Self.time + 0.05) { [weak self] in w.orderOut(nil); w.contentView = nil; self?.live.removeAll { $0 === w } }
    }
}
