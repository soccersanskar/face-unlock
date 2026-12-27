import AppKit
import SwiftUI

/// The newly chosen wallpaper spreads over the old one in a growing circle. It lies where the wallpaper is, under all windows and icons,
/// takes no clicks, and macOS' window server moves it. The real wallpaper is only changed once the circle is full.
enum Reveal {
    private static var windows: [NSPanel] = [], round = 0
    private static let grows = 0.6

    /// - Parameter then: Changes the real wallpaper. A newer call comes first, then this one is never made.
    static func play(_ file: URL, then: @escaping () -> Void) {
        round += 1; let mine = round
        remove(windows)
        let screens = NSScreen.screens
        guard Animation.flows, !screens.isEmpty else { return then() }
        let side = Int(screens.map { max($0.frame.width, $0.frame.height) * $0.backingScaleFactor }.max() ?? 1920)
        DispatchQueue.global(qos: .userInitiated).async {
            let picture = CGImageSourceCreateWithURL(file as CFURL, nil).flatMap { CGImageSourceCreateThumbnailAtIndex($0, 0, [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceCreateThumbnailWithTransform: true, kCGImageSourceShouldCacheImmediately: true, kCGImageSourceThumbnailMaxPixelSize: side] as CFDictionary) }
            DispatchQueue.main.async {
                guard round == mine else { return }
                guard let picture else { return then() }
                let made = NSScreen.screens.map { window($0, picture) }
                windows = made
                // By the clock and not by the end of an animation, so that no window can stay behind.
                DispatchQueue.main.asyncAfter(deadline: .now() + grows + 0.05) { if round == mine { then() } }
                DispatchQueue.main.asyncAfter(deadline: .now() + grows + 0.4) { NSAnimationContext.runAnimationGroup { c in c.duration = 0.25; made.forEach { $0.animator().alphaValue = 0 } } }
                DispatchQueue.main.asyncAfter(deadline: .now() + grows + 0.75) { remove(made) }
            }
        }
    }
    private static func remove(_ l: [NSPanel]) {
        for w in l { w.orderOut(nil); w.contentView = nil }
        windows.removeAll { l.contains($0) }
    }
    /// The circle starts at the pointer, or in the middle of a screen that doesn't have it.
    private static func window(_ s: NSScreen, _ picture: CGImage) -> NSPanel {
        let p = NSPanel(contentRect: s.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        p.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopWindow))); p.ignoresMouseEvents = true
        p.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        p.hasShadow = false; p.isReleasedWhenClosed = false; p.hidesOnDeactivate = false; p.animationBehavior = .none; p.isExcludedFromWindowsMenu = true
        p.isOpaque = false; p.backgroundColor = .clear
        let view = NSView(frame: NSRect(origin: .zero, size: s.frame.size)), layer = CALayer(), circle = CAShapeLayer()
        layer.contents = picture; layer.contentsGravity = .resizeAspectFill; layer.masksToBounds = true
        view.layer = layer; view.wantsLayer = true
        let mouse = NSEvent.mouseLocation, z = s.frame.size
        let from = s.frame.contains(mouse) ? CGPoint(x: mouse.x - s.frame.minX, y: mouse.y - s.frame.minY) : CGPoint(x: z.width / 2, y: z.height / 2)
        let far = hypot(max(from.x, z.width - from.x), max(from.y, z.height - from.y))
        circle.bounds = CGRect(x: 0, y: 0, width: far * 2, height: far * 2); circle.position = from
        circle.path = CGPath(ellipseIn: circle.bounds, transform: nil)
        let a = CABasicAnimation(keyPath: "transform.scale")
        a.fromValue = 0.01; a.toValue = 1; a.duration = grows; a.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
        circle.add(a, forKey: "grow")
        layer.mask = circle
        p.contentView = view; p.setFrame(s.frame, display: false); p.orderFrontRegardless()
        return p
    }
}
