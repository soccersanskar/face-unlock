import AppKit
import CoreAudio
import SwiftUI

/// A song from before. Only its name is kept, on this Mac.
struct Heard: Codable, Equatable, Identifiable {
    var title: String, artist: String, app: String
    var id: String { title + "\n" + artist }
}

/// What played before, the newest first.
final class Played: ObservableObject {
    static let shared = Played()
    static let most = 12
    @Published private(set) var list: [Heard]
    /// The covers are small and only there until the app quits.
    private(set) var covers: [String: NSImage] = [:]
    private let store: UserDefaults?
    init(_ store: UserDefaults? = .standard) {
        self.store = store
        list = store?.data(forKey: "played").flatMap { try? JSONDecoder().decode([Heard].self, from: $0) } ?? []
    }
    func add(_ t: Track, _ cover: NSImage?) {
        let h = Heard(title: t.title, artist: t.artist, app: t.app)
        withAnimation(.open) { list = Array(([h] + list.filter { $0.id != h.id }).prefix(Self.most)) }
        covers[h.id] = cover.map { Self.small($0) }
        covers = covers.filter { c in list.contains { $0.id == c.key } }
        store?.set(try? JSONEncoder().encode(list), forKey: "played")
    }
    func clear() { withAnimation(.open) { list = [] }; covers = [:]; store?.removeObject(forKey: "played") }
    private static func small(_ i: NSImage) -> NSImage {
        let z = NSSize(width: 40, height: 40), s = NSImage(size: z)
        guard let r = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: 80, pixelsHigh: 80, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0) else { return i }
        r.size = z
        NSGraphicsContext.saveGraphicsState(); NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: r)
        let side = min(i.size.width, i.size.height)
        i.draw(in: NSRect(origin: .zero, size: z), from: NSRect(x: (i.size.width - side) / 2, y: (i.size.height - side) / 2, width: side, height: side), operation: .copy, fraction: 1)
        NSGraphicsContext.restoreGraphicsState()
        s.addRepresentation(r); return s
    }
    func pretend(_ l: [Heard], _ cover: NSImage?) { list = l; covers = [:]; if let cover { for h in l { covers[h.id] = cover } } }

    /// Looks for the song in the player it came from. An app can't start any song in another one.
    static func link(_ h: Heard) -> URL? {
        let base = h.app == "com.spotify.client" ? "spotify:search:" : h.app == "com.apple.Music" ? "music://music.apple.com/search?term=" : nil
        guard let base, let q = (h.title + " " + h.artist).addingPercentEncoding(withAllowedCharacters: .alphanumerics) else { return nil }
        return URL(string: base + q)
    }
}

/// The next songs, as Apple's Music app tells them. Other players keep that to themselves.
final class ComingUp: ObservableObject {
    static let shared = ComingUp()
    @Published private(set) var list: [Heard] = []
    /// macOS asks once whether that's all right, so nothing happens before somebody wants it.
    @Published var on = UserDefaults.standard.bool(forKey: "comingUp") { didSet { UserDefaults.standard.set(on, forKey: "comingUp") } }
    private var song = "", turn = 0
    static func can(_ t: Track?) -> Bool { t?.app == "com.apple.Music" }

    private static let script = """
    tell application "Music"
        if shuffle enabled then return ""
        set n to index of current track
        set p to current playlist
        set c to count of tracks of p
        set o to ""
        repeat with k from n + 1 to n + 4
            if k > c then exit repeat
            set t to track k of p
            set o to o & (name of t) & tab & (artist of t) & linefeed
        end repeat
        return o
    end tell
    """
    static func read(_ s: String) -> [Heard] {
        s.split(separator: "\n").compactMap { l in
            let p = l.split(separator: "\t", omittingEmptySubsequences: false).map(String.init)
            return p[0].isEmpty ? nil : Heard(title: p[0], artist: p.count > 1 ? p[1] : "", app: "com.apple.Music")
        }
    }
    func follow(_ t: Track?) {
        let key = on && Self.can(t) ? (t?.title ?? "") + "\n" + (t?.artist ?? "") + "\n\(t?.shuffle ?? 1)" : ""
        guard key != song else { return }
        song = key; turn += 1
        guard !key.isEmpty else { return show([]) }
        let mine = turn
        DispatchQueue.global(qos: .utility).async {
            let p = Process(), pipe = Pipe()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/osascript"); p.arguments = ["-e", Self.script]
            p.standardOutput = pipe; p.standardError = FileHandle.nullDevice
            guard (try? p.run()) != nil else { return }
            // The question of macOS may stand there for a while.
            DispatchQueue.global().asyncAfter(deadline: .now() + 60) { if p.isRunning { p.terminate() } }
            let d = pipe.fileHandleForReading.readDataToEndOfFile(); p.waitUntilExit()
            let no = p.terminationStatus != 0, l = Self.read(String(decoding: d, as: UTF8.self))
            DispatchQueue.main.async { if self.turn == mine { self.show(no ? [] : l) } }
        }
    }
    private func show(_ l: [Heard]) { if l != list { withAnimation(.open) { list = l } } }
}

/// Where the sound comes out.
struct Speaker: Identifiable, Equatable {
    var id: AudioObjectID, name: String, symbol: String
    static var now: AudioObjectID { Sound.get(Sound.system, kAudioHardwarePropertyDefaultOutputDevice, 0) ?? 0 }
    static func all() -> [Speaker] {
        Sound.list(Sound.system, kAudioHardwarePropertyDevices).compactMap { d in
            var a = Sound.address(kAudioDevicePropertyStreams), size = UInt32(0)
            a.mScope = kAudioDevicePropertyScopeOutput
            let way = Sound.get(d, kAudioDevicePropertyTransportType, UInt32(0)) ?? 0
            guard AudioObjectGetPropertyDataSize(d, &a, 0, nil, &size) == noErr, size > 0, way != kAudioDeviceTransportTypeAggregate, let n = Sound.text(d, kAudioObjectPropertyName) else { return nil }
            return Speaker(id: d, name: n, symbol: symbol(way, n))
        }
    }
    static func symbol(_ way: UInt32, _ name: String) -> String {
        switch way {
        case kAudioDeviceTransportTypeBluetooth, kAudioDeviceTransportTypeBluetoothLE: return "headphones"
        case kAudioDeviceTransportTypeAirPlay: return "airplay.audio"
        case kAudioDeviceTransportTypeHDMI, kAudioDeviceTransportTypeDisplayPort: return "display"
        case kAudioDeviceTransportTypeBuiltIn: return name.lowercased().contains("headphone") ? "headphones" : "laptopcomputer"
        default: return "hifispeaker"
        }
    }
    func use() -> Bool {
        var a = Sound.address(kAudioHardwarePropertyDefaultOutputDevice), d = id
        return AudioObjectSetPropertyData(Sound.system, &a, 0, nil, UInt32(MemoryLayout<AudioObjectID>.size), &d) == noErr
    }
}

/// Everything about the music, on a page of its own.
struct MusicPage: View {
    @ObservedObject var state: NotchState
    @ObservedObject var music: Music
    @ObservedObject var c: Controls
    @ObservedObject private var played = Played.shared
    @ObservedObject private var next = ComingUp.shared
    @ObservedObject private var lyrics = Lyrics.shared
    @State private var speakers: [Speaker] = []
    @State private var out = Speaker.now
    @Environment(\.style) private var style
    init(state: NotchState, music: Music, c: Controls) { self.state = state; self.music = music; self.c = c }

    private static func list(_ s: NotchState) -> (title: String, songs: [Heard]) {
        // With the lyrics there's only room for one row of them.
        let most = Prefs.lyrics && s.music.track != nil ? 2 : 4
        if ComingUp.can(s.music.track), !ComingUp.shared.list.isEmpty { return ("Next", Array(ComingUp.shared.list.prefix(most))) }
        return ("Played before", Array(Played.shared.list.filter { $0.title != s.music.track?.title }.prefix(most)))
    }
    static func height(_ s: NotchState) -> CGFloat {
        let n = list(s).songs.count, below: CGFloat = n == 0 ? 0 : 16 + 20 + 6 + CGFloat((n + 1) / 2) * 50 - 6
        guard s.music.track != nil else { return 30 + 150 + below }
        return 30 + 148 + 45 + 52 + 38 + (Prefs.lyrics ? 83 : 0) + below
    }

    var body: some View {
        VStack(spacing: 0) {
            if let t = music.track { song(t).transition(.blurReplace) } else { silence.transition(.blurReplace) }
            songs
        }.animation(.open, value: music.track == nil)
            .onAppear { speakers = Speaker.all(); out = Speaker.now; next.follow(music.track) }
            .onChange(of: music.track) { _, t in next.follow(t) }
    }

    // MARK: The song

    private func song(_ t: Track) -> some View {
        VStack(spacing: 0) {
            HStack(spacing: 18) {
                Button { music.openPlayer() } label: { Cover(image: music.cover, size: 148, corner: Plate.card).dimmed(!t.playing) }.buttonStyle(Press()).help("Open the app it plays in")
                VStack(alignment: .leading, spacing: 0) {
                    VStack(alignment: .leading, spacing: 0) {
                        Glide(text: t.title, size: 20).frame(height: 26)
                        Glide(text: t.artist, size: 14, weight: .regular).foregroundStyle(Color.dim).frame(height: 19).padding(.top, 2)
                    }.turns(t.title + t.artist)
                    Spacer(minLength: 0)
                    HStack(spacing: 8) {
                        if let a = Self.app(t.app) { Chip(a) { music.openPlayer() }.help("Open \(a)") }
                        Chip("Lyrics", "quote.bubble", on: Prefs.lyrics) { withAnimation(.open) { Prefs.lyrics.toggle() }; lyrics.follow(t); lyrics.objectWillChange.send() }.help("From lrclib.net")
                    }
                }.padding(.vertical, 6).frame(maxWidth: .infinity, alignment: .leading)
            }.frame(height: 148).aim("song")
            TimelineView(.periodic(from: .now, by: 0.5)) { now in
                let at = t.position(now.date)
                VStack(spacing: 4) {
                    Slide(value: t.length > 0 ? at / t.length : 0, tint: style.tint, height: 5, live: false, wave: t.playing) { music.seek($0 * t.length) }.frame(height: 14).disabled(t.length <= 0)
                    HStack { Text(Player.clock(at)); Spacer(); if t.length > 0 { Text("-" + Player.clock(t.length - at)) } }.font(Letters.face(11.5)).monospacedDigit().foregroundStyle(Color.dim).frame(height: 15)
                }
            }.frame(height: 33).padding(.top, 12)
            buttons(t).frame(height: 44).padding(.top, 8)
            sound.frame(height: 28).padding(.top, 10)
            if Prefs.lyrics { Singing(track: t).padding(.top, 10).transition(.opacity) }
        }
    }
    private func buttons(_ t: Track) -> some View {
        ZStack {
            HStack(spacing: 20) {
                Player.button("backward.end.fill", 22, 42) { music.previous() }.accessibilityLabel("Previous song")
                Player.button(t.playing ? "pause.fill" : "play.fill", 34, 44) { music.toggle() }.accessibilityLabel(t.playing ? "Pause" : "Play")
                Player.button("forward.end.fill", 22, 42) { music.next() }.accessibilityLabel("Next song")
            }
            HStack {
                if music.shuffles { side("shuffle", (t.shuffle ?? 1) > 1, (t.shuffle ?? 1) > 1 ? "Shuffle is on" : "Shuffle") { music.mix() } }
                Spacer()
                if music.repeats { side(t.again == 2 ? "repeat.1" : "repeat", (t.again ?? 1) > 1, t.again == 2 ? "Repeats this song" : t.again == 3 ? "Repeats all" : "Repeat") { music.again() } }
            }
        }
    }
    private func side(_ s: String, _ on: Bool, _ help: String, _ go: @escaping () -> Void) -> some View {
        Button { withAnimation(.small) { go() } } label: {
            Image(systemName: s).font(.system(size: 15, weight: .semibold)).morphs(s).foregroundStyle(on ? .white : .white.opacity(0.75)).frame(width: 36, height: 36)
                .background(Circle().fill(on ? AnyShapeStyle(style.fill) : AnyShapeStyle(Color.white.opacity(0.1))))
        }.buttonStyle(Press()).help(help).accessibilityLabel(help)
    }
    /// The volume, and a click on the name goes on to the next speaker.
    private var sound: some View {
        HStack(spacing: 10) {
            Button { c.toggleMute() } label: { Image(systemName: c.muted || c.volume == 0 ? "speaker.slash.fill" : "speaker.wave.2.fill").font(.system(size: 13, weight: .medium)).morphs(c.muted ? "off" : "on").foregroundStyle(Color.dim).frame(width: 24, height: 28) }.buttonStyle(Press()).accessibilityLabel("Mute")
            Slide(value: c.muted ? 0 : Double(c.volume), tint: style.tint) { c.setVolume(Float($0)) }.accessibilityLabel("Volume")
            if let n = speakers.first(where: { $0.id == out }) {
                Menu {
                    ForEach(speakers) { s in Button { if s.use() { withAnimation(.small) { out = s.id }; state.did("Sound goes to \(s.name)") } else { state.did("macOS didn't allow it", bad: true) } } label: { Label(s.name, systemImage: s.id == out ? "checkmark" : s.symbol) } }
                } label: {
                    HStack(spacing: 6) { Image(systemName: n.symbol).font(.system(size: 11, weight: .semibold)); Text(n.name).font(Letters.face(11.5, .semibold)).lineLimit(1).truncationMode(.tail) }
                        .padding(.horizontal, 12).frame(maxWidth: 170).frame(height: 28).background(Capsule().fill(.white.opacity(0.13))).contentShape(Capsule())
                }.menuStyle(.button).buttonStyle(Press()).menuIndicator(.hidden).fixedSize().help("Where the sound comes out")
            }
        }
    }

    // MARK: Without a song

    private var silence: some View {
        VStack(spacing: 12) {
            Empty(symbol: "music.note", title: "Nothing playing", detail: "Start a song in any app, and it's here.").frame(height: 100)
            HStack(spacing: 8) { ForEach(Self.apps, id: \.0) { id, name in Chip("Open " + name) { if let u = NSWorkspace.shared.urlForApplication(withBundleIdentifier: id) { NSWorkspace.shared.open(u) } } } }.frame(height: 28)
        }.frame(height: 150, alignment: .top)
    }
    private static let apps: [(String, String)] = [("com.spotify.client", "Spotify"), ("com.apple.Music", "Music")].filter { NSWorkspace.shared.urlForApplication(withBundleIdentifier: $0.0) != nil }
    private static func app(_ id: String) -> String? {
        guard !id.isEmpty, let u = NSWorkspace.shared.urlForApplication(withBundleIdentifier: id) else { return nil }
        let n = FileManager.default.displayName(atPath: u.path)
        return n.hasSuffix(".app") ? String(n.dropLast(4)) : n
    }

    // MARK: Next, and before

    @ViewBuilder private var songs: some View {
        let l = Self.list(state)
        if !l.songs.isEmpty {
            VStack(alignment: .leading, spacing: 6) {
                HStack {
                    Text(l.title).font(Letters.face(12, .semibold)).foregroundStyle(Color.dim).contentTransition(.interpolate)
                    Spacer()
                    if ComingUp.can(music.track), !next.on { Button("Show what's next") { next.on = true; next.follow(music.track) }.buttonStyle(Press()).font(Letters.face(12, .semibold)).help("macOS asks once if FaceNotch may ask the Music app") }
                    else if l.title != "Next" { Button("Clear") { played.clear() }.buttonStyle(Press()).font(Letters.face(12, .semibold)).foregroundStyle(Color.dim) }
                }.frame(height: 20)
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 6), count: 2), spacing: 6) { ForEach(l.songs) { row($0) } }
            }.padding(.top, 16).transition(.opacity)
        }
    }
    private func row(_ h: Heard) -> some View {
        Button {
            if let u = Played.link(h) { NSWorkspace.shared.open(u) } else {
                NSPasteboard.general.clearContents(); NSPasteboard.general.setString(h.title + (h.artist.isEmpty ? "" : " by " + h.artist), forType: .string); state.did("Name copied")
            }
        } label: {
            HStack(spacing: 9) {
                if let i = played.covers[h.id] { Image(nsImage: i).resizable().frame(width: 32, height: 32).clipShape(RoundedRectangle(cornerRadius: 9, style: .continuous)) }
                else { Image(systemName: "music.note").font(.system(size: 13, weight: .medium)).foregroundStyle(Color.dim).frame(width: 32, height: 32).background(RoundedRectangle(cornerRadius: 9, style: .continuous).fill(.white.opacity(0.1))) }
                VStack(alignment: .leading, spacing: 0) {
                    Text(h.title).font(Letters.face(12, .semibold)).frame(height: 16)
                    Text(h.artist).font(Letters.face(11)).foregroundStyle(Color.dim).frame(height: 14)
                }.lineLimit(1)
                Spacer(minLength: 0)
            }.padding(.horizontal, 6).frame(height: 44).modifier(Plate())
        }.buttonStyle(Press(tile: true)).help(Played.link(h) == nil ? "Copy its name" : "Find it in the app")
    }
}
