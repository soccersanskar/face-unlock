import AppKit
import ApplicationServices
import ScreenCaptureKit
import SwiftUI

/// One window of an app.
struct DockWindow: Identifiable {
    var id: CGWindowID, title: String
    /// For bringing it in front, where Accessibility is allowed.
    var part: AXUIElement?
}

/// Which windows an app has. With Accessibility it's all of them with their names, with Screen Recording those that can be seen
/// with name and picture, and without either only how many there are. It never asks for a permission.
enum DockWindows {
    private static let number: (@convention(c) (AXUIElement, UnsafeMutablePointer<CGWindowID>) -> AXError)? = {
        guard let h = dlopen("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices", RTLD_LAZY), let s = dlsym(h, "_AXUIElementGetWindow") else { return nil }
        return unsafeBitCast(s, to: (@convention(c) (AXUIElement, UnsafeMutablePointer<CGWindowID>) -> AXError).self)
    }()
    private static func get(_ e: AXUIElement, _ what: String) -> CFTypeRef? { var v: CFTypeRef?; return AXUIElementCopyAttributeValue(e, what as CFString, &v) == .success ? v : nil }

    /// Those with a name, for the menu.
    static func named(_ pids: [pid_t]) -> [DockWindow] { list(pids).filter { !$0.title.isEmpty } }
    static func list(_ pids: [pid_t]) -> [DockWindow] {
        if AXIsProcessTrusted() {
            var l: [DockWindow] = []
            for (n, p) in pids.enumerated() {
                let app = AXUIElementCreateApplication(p)
                // An app that hangs doesn't hold up the dock.
                AXUIElementSetMessagingTimeout(app, 0.3)
                for (i, w) in (get(app, kAXWindowsAttribute) as? [AXUIElement] ?? []).enumerated() {
                    AXUIElementSetMessagingTimeout(w, 0.3)
                    let kind = get(w, kAXSubroleAttribute) as? String
                    guard kind == nil || kind == kAXStandardWindowSubrole || kind == kAXDialogSubrole else { continue }
                    var id: CGWindowID = 0
                    // One without a number still needs a name of its own in the list.
                    if number?(w, &id) != .success || id == 0 { id = CGWindowID.max - CGWindowID(n * 1000 + i) }
                    l.append(DockWindow(id: id, title: get(w, kAXTitleAttribute) as? String ?? "", part: w))
                }
            }
            return l
        }
        let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
        return all.compactMap { w in
            guard let p = w[kCGWindowOwnerPID as String] as? Int32, pids.contains(p), w[kCGWindowLayer as String] as? Int == 0, w[kCGWindowAlpha as String] as? Double ?? 1 > 0, let id = w[kCGWindowNumber as String] as? UInt32,
                  let b = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: b), r.width > 100, r.height > 60 else { return nil }
            return DockWindow(id: id, title: w[kCGWindowName as String] as? String ?? "")
        }
    }
    static func raise(_ w: DockWindow, _ i: DockItem) {
        if let e = w.part {
            if get(e, kAXMinimizedAttribute) as? Bool == true { AXUIElementSetAttributeValue(e, kAXMinimizedAttribute as CFString, kCFBooleanFalse) }
            AXUIElementPerformAction(e, kAXRaiseAction as CFString)
            var pid: pid_t = 0
            if AXUIElementGetPid(e, &pid) == .success, AXUIElementSetAttributeValue(AXUIElementCreateApplication(pid), kAXFrontmostAttribute as CFString, kCFBooleanTrue) == .success { return }
        }
        DockKeeper.shared.open(i)
    }

    /// Whether macOS lets us look at windows, asked without a question to the person.
    static var seen: Bool { CGPreflightScreenCaptureAccess() }
    /// A small picture of each, one after the other, on the main thread.
    static func pictures(_ ids: [CGWindowID], _ size: CGSize, _ then: @escaping (CGWindowID, CGImage) -> Void) {
        guard seen, !ids.isEmpty else { return }
        Task.detached(priority: .userInitiated) {
            guard let all = try? await SCShareableContent.excludingDesktopWindows(true, onScreenWindowsOnly: false) else { return }
            for w in all.windows where ids.contains(w.windowID) && w.frame.width > 1 && w.frame.height > 1 {
                let c = SCStreamConfiguration(), k = 2 * min(size.width / w.frame.width, size.height / w.frame.height)
                c.width = max(2, Int(w.frame.width * k)); c.height = max(2, Int(w.frame.height * k)); c.showsCursor = false
                guard let i = try? await SCScreenshotManager.captureImage(contentFilter: SCContentFilter(desktopIndependentWindow: w), configuration: c) else { continue }
                let id = w.windowID
                DispatchQueue.main.async { then(id, i) }
            }
        }
    }
}

/// The windows of the app under the pointer, above the dock. On the way to the next app they slide over with it.
final class DockPeek: ObservableObject {
    static let shared = DockPeek()
    static let card = CGSize(width: 220, height: 150), gap: CGFloat = 10, room: CGFloat = 26
    @Published private(set) var item: DockItem?
    @Published private(set) var windows: [DockWindow] = []
    @Published private(set) var pictures: [CGWindowID: CGImage] = [:]
    /// Without a permission nobody knows their names, so it's one card that says how many there are.
    var blind: Bool { windows.allSatisfy { $0.title.isEmpty && pictures[$0.id] == nil } }
    private var panel: DockPanel?, at: DockScreen?, turn = 0, inside = false

    func here(_ d: DockScreen) -> Bool { at === d && item != nil }
    /// Another app is under the pointer. The first one takes a moment, the next ones come at once.
    func point(_ i: DockItem, _ d: DockScreen) {
        turn += 1
        if item?.id == i.id, at === d { return }
        let mine = turn
        DispatchQueue.main.asyncAfter(deadline: .now() + (item == nil ? 0.4 : 0.03)) { [weak self] in
            guard let self, self.turn == mine else { return }
            DispatchQueue.global(qos: .userInitiated).async {
                let l = DockWindows.list(i.pids)
                DispatchQueue.main.async { guard self.turn == mine else { return }; if l.isEmpty { self.close() } else { self.show(i, l, d) } }
            }
        }
    }
    /// The pointer left the app. There's time to get to the windows.
    func away() {
        turn += 1
        guard item != nil else { return }
        let mine = turn
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.28) { [weak self] in if let s = self, s.turn == mine, !s.inside { s.close() } }
    }
    fileprivate func over(_ yes: Bool) { inside = yes; if yes { turn += 1 } else { away() } }
    func close(now: Bool = false) {
        turn += 1
        guard let p = panel, item != nil else { return }
        let mine = turn, d = at
        inside = false; item = nil; at = nil
        p.ignoresMouseEvents = true
        NSAnimationContext.runAnimationGroup({ c in c.duration = now ? 0 : 0.12; p.animator().alphaValue = 0 }) { [weak self] in
            guard let self, self.turn == mine || self.item == nil else { return }
            p.orderOut(nil); self.windows = []; self.pictures = [:]
        }
        if !now { d?.rest() }
    }

    private func show(_ i: DockItem, _ l: [DockWindow], _ d: DockScreen) {
        guard let from = d.middle(i.id) else { return }
        let first = item == nil, screen = d.on.frame, side = d.hand.side
        let most = max(1, Int((screen.width * (side == 0 ? 1 : 0.7) - 60) / (Self.card.width + Self.gap)))
        let shown = Array(l.prefix(min(most, 6)))
        if first { (item, windows, pictures, at) = (i, shown, [:], d) } else { withAnimation(.easeOut(duration: 0.15)) { (item, windows, pictures, at) = (i, shown, [:], d) } }
        let n = blind ? 1 : shown.count, z = Self.size(n), f = Self.frame(z, from, side, screen)
        let p = panel ?? make()
        p.ignoresMouseEvents = false
        if first {
            let rise: CGFloat = Animation.flows ? 8 : 0
            p.setFrame(f.offsetBy(dx: side == 1 ? -rise : side == 2 ? rise : 0, dy: side == 0 ? -rise : 0), display: true)
            p.alphaValue = 0; p.orderFrontRegardless()
        }
        NSAnimationContext.runAnimationGroup { c in
            c.duration = first ? 0.12 : Animation.flows ? 0.2 : 0; c.timingFunction = CAMediaTimingFunction(name: .easeOut)
            p.animator().alphaValue = 1; p.animator().setFrame(f, display: true)
        }
        // While names are known already the card doesn't change its size any more.
        DockWindows.pictures(shown.map(\.id), CGSize(width: 200, height: 108)) { [weak self] id, c in
            guard let self, self.item?.id == i.id, self.windows.contains(where: { $0.id == id }) else { return }
            let was = self.blind
            withAnimation(.easeOut(duration: 0.15)) { self.pictures[id] = c }
            if was, !self.blind, self.windows.count > 1 { p.setFrame(Self.frame(Self.size(self.windows.count), from, side, screen), display: true) }
        }
    }
    static func size(_ n: Int) -> CGSize { CGSize(width: CGFloat(n) * (card.width + gap) - gap + 20, height: card.height + 20) }
    /// Beside the dock, around the middle of the app, and never over the edge of the screen. With room for the shadow.
    static func frame(_ z: CGSize, _ from: CGPoint, _ side: Int, _ screen: CGRect) -> CGRect {
        var r = side == 0 ? CGRect(x: from.x - z.width / 2, y: from.y, width: z.width, height: z.height) : CGRect(x: side == 1 ? from.x : from.x - z.width, y: from.y - z.height / 2, width: z.width, height: z.height)
        r.origin.x = max(screen.minX + 12, min(screen.maxX - 12 - z.width, r.minX)); r.origin.y = max(screen.minY + 12, min(screen.maxY - 40 - z.height, r.minY))
        return r.insetBy(dx: -room, dy: -room)
    }
    private func make() -> DockPanel {
        let p = DockPanel()
        p.contentView = PeekHost(rootView: DockCards(peek: self)); panel = p
        return p
    }
    /// For the pictures.
    func pretend(_ i: DockItem?, _ l: [DockWindow], _ p: [CGWindowID: CGImage] = [:]) { (item, windows, pictures) = (i, l, p) }
}

private final class PeekHost: NSHostingView<DockCards> {
    required init(rootView: DockCards) { super.init(rootView: rootView); sizingOptions = [] }
    @available(*, unavailable) required init?(coder: NSCoder) { nil }
    override func acceptsFirstMouse(for e: NSEvent?) -> Bool { true }
    /// The whole window counts, with its see-through margin, so nothing is lost on the way up from the dock.
    private var mine: NSTrackingArea?
    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let mine { removeTrackingArea(mine) }
        let t = NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeAlways], owner: self, userInfo: nil)
        addTrackingArea(t); mine = t
    }
    override func mouseEntered(with e: NSEvent) { super.mouseEntered(with: e); if e.trackingArea === mine { rootView.peek.over(true) } }
    override func mouseExited(with e: NSEvent) { super.mouseExited(with: e); if let w = window, e.trackingArea === mine, !w.frame.contains(NSEvent.mouseLocation) { rootView.peek.over(false) } }
}

struct DockCards: View {
    @ObservedObject var peek: DockPeek
    @ObservedObject private var keeper = DockKeeper.shared
    @ObservedObject private var modes = Modes.shared
    var body: some View {
        HStack(spacing: DockPeek.gap) {
            if let i = peek.item {
                if peek.blind { DockCard(title: i.name, more: peek.windows.count > 1 ? "\(peek.windows.count) windows" : nil, icon: keeper.icons[i.id], picture: nil) { DockPeek.shared.close(); keeper.open(i) } }
                else { ForEach(peek.windows) { w in DockCard(title: w.title.isEmpty ? i.name : w.title, more: nil, icon: keeper.icons[i.id], picture: peek.pictures[w.id]) { DockPeek.shared.close(); DockWindows.raise(w, i) } } }
            }
        }
        .padding(10).frame(maxWidth: .infinity, maxHeight: .infinity)
        .ground(modes.style.surface, corner: 26, shadow: true).padding(DockPeek.room)
        .environment(\.style, modes.style).environment(\.colorScheme, .dark)
    }
}

/// One window: its picture and its name, or a large icon.
private struct DockCard: View {
    var title: String, more: String?, icon: CGImage?, picture: CGImage?, go: () -> Void
    @State private var on = false
    var body: some View {
        Button(action: go) {
            VStack(spacing: 8) {
                ZStack {
                    if let picture { Image(decorative: picture, scale: 2).resizable().aspectRatio(contentMode: .fit).clipShape(RoundedRectangle(cornerRadius: 7, style: .continuous)).transition(.opacity) }
                    else if let icon { Image(decorative: icon, scale: 1).resizable().interpolation(.high).frame(width: 58, height: 58) }
                }.frame(width: 200, height: 106)
                HStack(spacing: 6) {
                    if let icon, picture != nil { Image(decorative: icon, scale: 1).resizable().interpolation(.high).frame(width: 15, height: 15) }
                    Text(title).font(Letters.face(12, .semibold)).foregroundStyle(.white).lineLimit(1).truncationMode(.middle)
                    if let more { Text(more).font(Letters.face(11.5)).foregroundStyle(.white.opacity(0.77)).lineLimit(1).fixedSize() }
                }.frame(maxWidth: 200).frame(height: 16)
            }
            .frame(width: DockPeek.card.width, height: DockPeek.card.height)
            .background { RoundedRectangle(cornerRadius: 17, style: .continuous).fill(.white.opacity(on ? 0.16 : 0.07)) }.contentShape(Rectangle())
        }.buttonStyle(Press(grow: 1.01)).onHover { on = $0 }.animation(.easeOut(duration: 0.12), value: on).accessibilityLabel(title)
    }
}
