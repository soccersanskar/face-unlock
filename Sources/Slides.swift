import AppKit
import ImageIO
import SwiftUI

/// The pictures of a folder that was picked, one after the other. Nothing is read until the page is open.
final class Slides: ObservableObject {
    static let shared = Slides()
    @Published private(set) var picture: NSImage?
    @Published private(set) var empty = false
    private var files: [URL] = [], at = 0, turn = 0
    var folder: URL? { UserDefaults.standard.string(forKey: "slides").map { URL(fileURLWithPath: $0) } }

    func pick() {
        NSApp.activate(ignoringOtherApps: true)
        let p = NSOpenPanel()
        p.canChooseDirectories = true; p.canChooseFiles = false; p.prompt = "Show these"; p.message = "Pick a folder of pictures"
        p.level = .floating
        p.begin { r in
            guard r == .OK, let u = p.url else { return }
            UserDefaults.standard.set(u.path, forKey: "slides"); self.load()
        }
    }
    func load() {
        turn += 1
        let mine = turn
        guard let folder else { files = []; picture = nil; empty = false; return }
        DispatchQueue.global(qos: .utility).async {
            let all = (try? FileManager.default.contentsOfDirectory(at: folder, includingPropertiesForKeys: nil, options: .skipsHiddenFiles)) ?? []
            let l = Array(all.filter { ["jpg", "jpeg", "png", "heic", "webp", "gif", "tif", "tiff"].contains($0.pathExtension.lowercased()) }.sorted { $0.lastPathComponent < $1.lastPathComponent }.prefix(2000))
            DispatchQueue.main.async {
                guard self.turn == mine else { return }
                self.files = l; self.at = 0; self.empty = l.isEmpty; if l.isEmpty { self.picture = nil } else { self.show() }
            }
        }
    }
    func step(_ by: Int) { guard !files.isEmpty else { return }; at = (at + by + files.count) % files.count; show() }
    /// Only as large as it's shown, so a camera's picture doesn't stay in memory whole.
    private func show() {
        let file = files[at], mine = turn, index = at
        DispatchQueue.global(qos: .utility).async {
            let how: [CFString: Any] = [kCGImageSourceCreateThumbnailFromImageAlways: true, kCGImageSourceCreateThumbnailWithTransform: true, kCGImageSourceThumbnailMaxPixelSize: 1200]
            let small = CGImageSourceCreateWithURL(file as CFURL, nil).flatMap { CGImageSourceCreateThumbnailAtIndex($0, 0, how as CFDictionary) }
            DispatchQueue.main.async {
                guard self.turn == mine, self.at == index, let small else { return }
                withAnimation(.easeInOut(duration: 0.5)) { self.picture = NSImage(cgImage: small, size: .zero) }
            }
        }
    }
    func rest() { turn += 1; picture = nil; files = [] }
}

struct SlidesPage: View {
    var state: NotchState
    @ObservedObject private var slides = Slides.shared
    var body: some View {
        VStack(spacing: 8) {
            ZStack {
                RoundedRectangle(cornerRadius: 18, style: .continuous).fill(.white.opacity(0.07))
                if let p = slides.picture {
                    Image(nsImage: p).resizable().aspectRatio(contentMode: .fit).id(ObjectIdentifier(p)).transition(.opacity)
                } else {
                    Text(slides.folder == nil ? "Pick a folder of pictures" : slides.empty ? "No pictures in that folder" : "").font(Letters.face(12.5)).foregroundStyle(Color.dim)
                }
            }.frame(height: 200).clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous)).onTapGesture { slides.step(1) }
            HStack(spacing: 8) {
                Chip("Choose folder", "folder") { state.later(); slides.pick() }
                Spacer()
                Chip("", "chevron.left") { slides.step(-1) }
                Chip("", "chevron.right") { slides.step(1) }
            }.frame(height: 32)
        }
        .task {
            slides.load()
            while !Task.isCancelled { try? await Task.sleep(nanoseconds: 6_000_000_000); if !Task.isCancelled { slides.step(1) } }
        }
        .onDisappear { slides.rest() }
    }
}
