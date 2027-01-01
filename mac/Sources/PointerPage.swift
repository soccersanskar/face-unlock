import AppKit
import SwiftUI
import UniformTypeIdentifiers

/// The page Cursor of the settings.
extension SettingsView {
    var cursor: [SettingGroup] {
        let p = PointerChoice.read(), works = pointers.available
        let styles = SettingGroup("Style", bare: true) {
            if works {
                Setting("Pointer style", words: "cursor mouse arrow " + PointerArt.styles.joined(separator: " ")) { PointerTiles(choice: p) { v in chose { $0.style = v } } }
            } else {
                Setting("Pointer style", "This version of macOS doesn\u{2019}t let FaceNotch change the pointer, so yours stays. Click effects still work.", words: "cursor mouse") { EmptyView() }
            }
        }
        let looks = SettingGroup("Color and size") {
            if (works && PointerArt.takesColor(p.style)) || p.clicks != 0 {
                Setting("Pointer color", words: "cursor mouse colour click") {
                    Swatches(list: PointerChoice.presets.map(Surface.rgb), value: Binding(get: { PointerChoice.presets.firstIndex(of: PointerChoice.read().rgb) ?? -1 }, set: { i in if PointerChoice.presets.indices.contains(i) { chose { $0.rgb = PointerChoice.presets[i] } } }))
                    OwnColor(color: PointerChoice.presets.contains(p.rgb) ? nil : Surface.rgb(p.rgb)) { Colours.shared.open(p.rgb) { v in chose { $0.rgb = v } } }
                }
            }
            if works {
                Setting("Pointer size", p.changes ? nil : "For a style or a picture of yours", words: "cursor mouse large small huge") {
                    Segments(list: PointerChoice.sizes, value: Binding(get: { p.size }, set: { v in chose { $0.size = v } }))
                }
            }
        }
        let own = SettingGroup("Your own picture") {
            if works {
                Setting("Your own picture", p.picture == nil ? "A PNG instead of the arrow" : "Click its tip in the picture", words: "cursor mouse png image hotspot remove") {
                    if let i = p.pictureImage { TipPicker(image: i, tip: p.tip) { t in chose { $0.tip = t } } }
                    VStack(spacing: 6) {
                        pill(p.picture == nil ? "Choose" : "Change") { choosePicture() }
                        if p.picture != nil { pill("Remove") { removePicture() } }
                    }
                }
            }
        }
        let clicks = SettingGroup("Clicks") {
            choice("Click effect", PointerClicks.names, Binding(get: { p.clicks }, set: { v in chose { $0.clicks = v } }), words: "cursor mouse ripple burst")
        }
        return [styles, looks, own, clicks]
    }

    private func chose(_ change: (inout PointerChoice) -> Void) {
        var p = PointerChoice.read()
        change(&p)
        withAnimation(.small) { p.write(); model.touch() }
        PointerKeeper.shared.soon()
    }
    private func choosePicture() {
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.png]; panel.allowsMultipleSelection = false; panel.canChooseDirectories = false
        panel.message = "Choose a PNG for your arrow"
        NSApp.activate(ignoringOtherApps: true)
        panel.begin { r in
            guard r == .OK, let u = panel.url else { return }
            guard let name = PointerChoice.keep(u) else { return model.say("That picture can\u{2019}t be read. It has to be a PNG", bad: true) }
            chose { $0.picture = name; $0.tip = .zero }
        }
    }
    private func removePicture() {
        if let n = PointerChoice.read().picture { try? FileManager.default.removeItem(at: PointerChoice.folder.appendingPathComponent((n as NSString).lastPathComponent)) }
        chose { $0.picture = nil; $0.tip = .zero }
    }
}

/// One pointer as a picture, `side` points wide and high.
struct PointerGlyph: View {
    var kind: PointerArt.Kind, style: Int, rgb: Int, side: CGFloat
    var body: some View {
        if style == PointerArt.system {
            // A sign for it: what macOS itself would hand out here is ours while a style is on.
            Image(systemName: kind == .hand ? "hand.point.up.left" : kind == .text ? "character.cursor.ibeam" : "cursorarrow").font(.system(size: side * 0.42, weight: .medium))
                .foregroundStyle(Surface.rgb(0x8A8A92)).frame(width: side, height: side)
        } else if let i = PointerArt.strip(kind, style: style, rgb: rgb, pixels: Int(side * 2), frames: 1) {
            Image(decorative: i, scale: 2).frame(width: side, height: side)
        }
    }
}

/// Arrow, hand and text beam, large, on light and on dark.
struct PointerPreview: View {
    var choice: PointerChoice, height: CGFloat
    var body: some View {
        // The chosen size shows too, but even the smallest is large enough to judge.
        let side = min(height - 30, 72 * (0.6 + 0.4 * choice.factor))
        let own = choice.pictureImage
        HStack(spacing: 0) {
            ForEach([0xF2F2F4, 0x1B1B1F], id: \.self) { back in
                HStack(spacing: 10) {
                    ForEach([PointerArt.Kind.arrow, .hand, .text], id: \.self) { k in
                        if k == .arrow, let own { Image(decorative: own, scale: 1).resizable().interpolation(.high).scaledToFit().frame(width: side * 0.8, height: side * 0.8).frame(width: side, height: side) }
                        else { PointerGlyph(kind: k, style: choice.style, rgb: choice.rgb, side: side) }
                    }
                }.frame(maxWidth: .infinity, maxHeight: .infinity).background(Surface.rgb(back))
            }
        }
        .frame(height: height).clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(.white.opacity(0.12), lineWidth: 0.8))
        .accessibilityLabel("The chosen pointer on light and dark")
    }
}

/// The styles to choose from.
struct PointerTiles: View {
    var choice: PointerChoice, choose: (Int) -> Void
    var body: some View {
        LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 14), count: 4), spacing: 14) {
            ForEach(Array(PointerArt.styles.indices), id: \.self) { i in
                let on = choice.style == i
                Button { choose(i) } label: {
                    VStack(spacing: 8) {
                        HStack(spacing: 2) {
                            PointerGlyph(kind: .arrow, style: i, rgb: choice.rgb, side: 44)
                            PointerGlyph(kind: .hand, style: i, rgb: choice.rgb, side: 44)
                        }.frame(maxWidth: .infinity).frame(height: 62)
                            .background(LinearGradient(colors: [Surface.rgb(0x8E8E98), Surface.rgb(0x55555E)], startPoint: .topLeading, endPoint: .bottomTrailing))
                            .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
                            .overlay { if on { RoundedRectangle(cornerRadius: 18, style: .continuous).strokeBorder(.white, lineWidth: 1.8).padding(-4).transition(.scale(scale: 0.94).combined(with: .opacity)) } }
                        Text(PointerArt.styles[i]).font(.system(size: 12, weight: on ? .semibold : .medium)).foregroundStyle(.white.opacity(on ? 1 : 0.7))
                    }
                }.buttonStyle(Press()).accessibilityLabel(PointerArt.styles[i]).accessibilityAddTraits(on ? .isSelected : [])
            }
        }.padding(.top, 4)
    }
}

/// The chosen picture: a click says where its tip is.
struct TipPicker: View {
    var image: CGImage, tip: CGPoint, set: (CGPoint) -> Void
    var body: some View {
        let long = CGFloat(max(image.width, image.height)), w = 110 * CGFloat(image.width) / long, h = 110 * CGFloat(image.height) / long
        Image(decorative: image, scale: 1).resizable().interpolation(.high).frame(width: w, height: h)
            .background(RoundedRectangle(cornerRadius: 4).fill(.white.opacity(0.14)).padding(-6))
            .overlay(alignment: .topLeading) {
                Circle().strokeBorder(.white, lineWidth: 1.5).background(Circle().fill(Surface.rgb(0xFF453A))).frame(width: 10, height: 10)
                    .offset(x: tip.x * w - 5, y: tip.y * h - 5).animation(.small, value: tip)
            }
            .contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0).onEnded { e in set(CGPoint(x: max(0, min(1, e.location.x / w)), y: max(0, min(1, e.location.y / h)))) })
            .padding(10).accessibilityLabel("The tip of your picture")
    }
}
