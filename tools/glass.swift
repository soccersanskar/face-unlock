// Puts macOS' own glass over a wallpaper on the second screen and takes real screenshots of that screen.
import AppKit
let app = NSApplication.shared; app.setActivationPolicy(.accessory)
let from = CommandLine.arguments[1], out = CommandLine.arguments[2]
guard #available(macOS 26, *), let screen = NSScreen.screens.last, let main = NSScreen.screens.first else { print("no glass here"); exit(1) }
print("macOS \(ProcessInfo.processInfo.operatingSystemVersionString), screen \(screen.frame), \(screen.backingScaleFactor) pixels to a point, reduce transparency \(NSWorkspace.shared.accessibilityDisplayShouldReduceTransparency)")
final class Flat: NSView { override var isFlipped: Bool { true } }
let window = NSWindow(contentRect: screen.frame, styleMask: .borderless, backing: .buffered, defer: false)
window.level = .statusBar; window.isOpaque = true; window.setFrame(screen.frame, display: true)
let size = CGSize(width: 1600, height: 1000)
let shapes: [(String, CGRect, CGFloat)] = [("pill", CGRect(x: 160, y: 80, width: 420, height: 74), 37), ("card", CGRect(x: 160, y: 560, width: 336, height: 160), 28), ("panel", CGRect(x: 840, y: 300, width: 468, height: 384), 46)]
for s in shapes { print("\(s.0): x \(Int(s.1.minX)) y \(Int(s.1.minY)) from the top left, \(Int(s.1.width)) x \(Int(s.1.height)), corners \(Int(s.2)), in points; twice that in the picture") }
print("The wallpaper fills the window: scaled so that it covers it, cut evenly at both sides. Tint: black at 38%. Nothing lies on the glass.")
func wait(_ s: Double) { RunLoop.main.run(until: Date().addingTimeInterval(s)) }
func shoot(_ name: String) {
    let p = Process(); p.executableURL = URL(fileURLWithPath: "/usr/sbin/screencapture")
    let f = screen.frame, top = main.frame.maxY - f.maxY
    p.arguments = ["-x", "-R", "\(Int(f.minX)),\(Int(top)),1600,1000", "\(out)/\(name).png"]
    try? p.run(); p.waitUntilExit()
}
for w in ["anime-lantern-lake", "calm-first-snow"] {
    guard let picture = NSImage(contentsOfFile: "\(from)/\(w).webp") else { print("no \(w)"); continue }
    // "none" is the wallpaper alone, so that each difference can be measured.
    for (name, style, tint, dark) in [("none", nil, false, true), ("regular", .regular, false, true), ("regular-tint", .regular, true, true), ("clear", .clear, false, true), ("clear-tint", .clear, true, true), ("regular-light", .regular, false, false)] as [(String, NSGlassEffectView.Style?, Bool, Bool)] {
        let ground = Flat(frame: CGRect(origin: .zero, size: size)); ground.wantsLayer = true
        ground.layer?.contents = picture; ground.layer?.contentsGravity = .resizeAspectFill; ground.layer?.masksToBounds = true
        window.appearance = NSAppearance(named: dark ? .darkAqua : .aqua)
        window.contentView = ground
        if let style {
            for s in shapes {
                let g = NSGlassEffectView(frame: s.1); g.style = style; g.cornerRadius = s.2
                if tint { g.tintColor = NSColor.black.withAlphaComponent(0.38) }
                ground.addSubview(g)
            }
        }
        window.orderFrontRegardless(); wait(1.4); shoot("\(w)-\(name)")
    }
}
