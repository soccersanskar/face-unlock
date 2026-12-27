import AVFoundation
import AppKit
import SwiftUI

/// Short recordings from the microphone, kept in the app's own folder. macOS asks for the microphone at the first one.
final class VoiceNotes: NSObject, ObservableObject, AVAudioRecorderDelegate, AVAudioPlayerDelegate {
    static let shared = VoiceNotes()
    @Published private(set) var recording = false
    @Published private(set) var since = Date()
    @Published private(set) var list: [URL] = []
    @Published private(set) var playing: URL?
    private var recorder: AVAudioRecorder?, player: AVAudioPlayer?, asking = false
    private static var folder: URL {
        let u = Store.folder.appendingPathComponent("Voice")
        try? FileManager.default.createDirectory(at: u, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        return u
    }

    func load() {
        let all = (try? FileManager.default.contentsOfDirectory(at: Self.folder, includingPropertiesForKeys: nil)) ?? []
        list = all.filter { $0.pathExtension == "m4a" && $0 != recorder?.url }.sorted { $0.lastPathComponent > $1.lastPathComponent }
    }
    func record(_ refused: @escaping () -> Void) {
        guard !recording, !asking else { return }
        asking = true
        AVCaptureDevice.requestAccess(for: .audio) { ok in
            DispatchQueue.main.async {
                self.asking = false
                if ok { self.start(refused) } else { refused() }
            }
        }
    }
    private func start(_ failed: () -> Void) {
        player?.stop(); playing = nil
        let f = DateFormatter(); f.locale = Locale(identifier: "en_US_POSIX"); f.dateFormat = "yyyy-MM-dd HH.mm.ss"
        let file = Self.folder.appendingPathComponent(f.string(from: Date()) + ".m4a")
        let how: [String: Any] = [AVFormatIDKey: kAudioFormatMPEG4AAC, AVSampleRateKey: 44_100, AVNumberOfChannelsKey: 1, AVEncoderAudioQualityKey: AVAudioQuality.medium.rawValue]
        // Never longer than ten minutes, so a forgotten one ends by itself.
        guard let r = try? AVAudioRecorder(url: file, settings: how), r.record(forDuration: 600) else { return failed() }
        r.delegate = self; recorder = r; since = Date(); recording = true
    }
    func stop() {
        guard recording else { return }
        recorder?.stop(); recorder = nil; recording = false; load()
    }
    func audioRecorderDidFinishRecording(_ r: AVAudioRecorder, successfully: Bool) { DispatchQueue.main.async { if self.recorder === r { self.recorder = nil; self.recording = false; self.load() } } }
    func play(_ u: URL) {
        player?.stop()
        if playing == u { playing = nil; return }
        player = try? AVAudioPlayer(contentsOf: u); player?.delegate = self
        playing = player?.play() == true ? u : nil
    }
    func audioPlayerDidFinishPlaying(_ p: AVAudioPlayer, successfully: Bool) { DispatchQueue.main.async { if self.player === p { self.player = nil; self.playing = nil } } }
    func remove(_ u: URL) {
        if playing == u { player?.stop(); playing = nil }
        try? FileManager.default.trashItem(at: u, resultingItemURL: nil); load()
    }
}

struct VoicePage: View {
    var state: NotchState
    @ObservedObject private var voice = VoiceNotes.shared
    var body: some View {
        VStack(spacing: 8) {
            Button { if voice.recording { voice.stop() } else { voice.record { refused() } } } label: {
                HStack(spacing: 8) {
                    Image(systemName: voice.recording ? "stop.fill" : "mic.fill").font(.system(size: 13, weight: .semibold))
                    if voice.recording { TimelineView(.periodic(from: voice.since, by: 1)) { t in Text("Stop  " + Player.clock(t.date.timeIntervalSince(voice.since))).monospacedDigit() } } else { Text("Record") }
                }.font(Letters.face(13, .semibold)).frame(maxWidth: .infinity).frame(height: 44).modifier(Plate(on: voice.recording))
            }.buttonStyle(Press(tile: true))
            if voice.list.isEmpty { Empty(symbol: "waveform", title: "No voice notes yet", detail: "They stay on this Mac.") }
            else {
                ScrollView { VStack(spacing: 6) { ForEach(voice.list, id: \.self) { row($0) } } }.scrollIndicators(.never)
            }
        }.onAppear { voice.load() }
    }
    private func row(_ u: URL) -> some View {
        HStack(spacing: 10) {
            Button { voice.play(u) } label: { Image(systemName: voice.playing == u ? "stop.fill" : "play.fill").font(.system(size: 12, weight: .semibold)).frame(width: 24, height: 28).contentShape(Rectangle()) }.buttonStyle(Press())
            Text(u.deletingPathExtension().lastPathComponent).font(Letters.face(12, .semibold)).monospacedDigit().lineLimit(1)
            Spacer()
            Button { withAnimation(.gap) { voice.remove(u) } } label: { Image(systemName: "xmark").font(.system(size: 10, weight: .bold)).foregroundStyle(Color.dim).frame(width: 22, height: 22) }.buttonStyle(Press()).help("Move to the Trash")
        }.padding(.horizontal, 12).frame(height: 36).modifier(Plate(corner: 12))
        .onDrag { NSItemProvider(contentsOf: u) ?? NSItemProvider() }
    }
    private func refused() {
        state.did("Allow FaceNotch under Microphone", bad: true)
        if let u = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone") { NSWorkspace.shared.open(u) }
    }
}
