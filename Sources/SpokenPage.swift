import SwiftUI

/// What the notch shows while it listens, and what came of it.
struct SpokenPage: View {
    @ObservedObject private var spoken = Spoken.shared
    @ObservedObject private var model = SpokenModel.shared

    static func height() -> CGFloat {
        guard case .said(let r) = Spoken.shared.phase else { return 108 }
        return max(64, 36 + CGFloat(r.lines.count) * 20 + (r.fix == nil ? 0 : 40))
    }

    var body: some View {
        Group {
            switch spoken.phase {
            case .said(let r): said(r).transition(.blurReplace)
            case .asking: hearing(title: "Answer macOS' question", hint: "It only asks the first time").transition(.blurReplace)
            case .listening: hearing(title: !spoken.heard.isEmpty ? spoken.heard : spoken.thinking ? "Working it out\u{2026}" : "Listening", hint: model.getting.map { "Better voice (\(SpokenModel.size)): \($0)%" } ?? (spoken.heard.isEmpty ? "Try \u{201C}pause the music\u{201D}. Esc stops." : "Esc stops")).transition(.blurReplace)
            case .idle: idle.transition(.blurReplace)
            }
        }.frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
    }

    private func mic(_ level: Double) -> some View {
        Button { Spoken.shared.toggle() } label: {
            ZStack {
                Circle().fill(.white.opacity(0.1)).frame(width: 52, height: 52).scaleEffect(1 + 0.45 * level)
                Circle().fill(.white.opacity(0.1)).frame(width: 52, height: 52).scaleEffect(1 + 0.2 * level)
                Circle().fill(spoken.listening ? Color.sensor : .white.opacity(0.14)).frame(width: 44, height: 44)
                Image(systemName: "mic.fill").font(.system(size: 18, weight: .semibold)).foregroundStyle(spoken.listening ? Color.black : .white)
            }.frame(width: 76, height: 76).contentShape(Circle()).animation(.easeOut(duration: 0.12), value: level)
        }.buttonStyle(Press()).accessibilityLabel(spoken.listening ? "Stop listening" : "Say a command")
    }
    private func hearing(title: String, hint: String) -> some View {
        VStack(spacing: 4) {
            mic(spoken.level)
            Text(title).font(Letters.face(14, .semibold)).lineLimit(1).truncationMode(.head)
            Text(hint).font(Letters.face(11.5)).foregroundStyle(Color.dim).lineLimit(1)
        }
    }
    private var idle: some View {
        VStack(spacing: 4) {
            mic(0)
            Text("Press to say a command").font(Letters.face(12, .semibold)).foregroundStyle(Color.dim)
        }
    }
    private func said(_ r: Spoken.Reply) -> some View {
        VStack(spacing: 8) {
            HStack(spacing: 10) {
                SignMark(bad: r.bad)
                Text(r.words).font(Letters.face(14, .semibold)).lineLimit(2).minimumScaleFactor(0.85).multilineTextAlignment(.center)
            }
            if !r.lines.isEmpty {
                VStack(spacing: 3) {
                    ForEach(r.lines.indices, id: \.self) { i in Text(r.lines[i]).font(Letters.face(12.5)).foregroundStyle(Color.dim).lineLimit(1).minimumScaleFactor(0.8) }
                }
            }
            if let f = r.fix { Chip(Self.label(f)) { Spoken.shared.press(f) } }
        }
    }
    private static func label(_ f: Spoken.Fix) -> String {
        switch f {
        case .speech, .microphone: return "Open System Settings"
        case .dictation: return "Open Keyboard settings"
        case .unmute: return "Unmute and listen"
        case .shortcuts: return "Open Shortcuts"
        case .commands: return "All commands"
        }
    }
}

// MARK: Settings

/// Everything that can be said, as it's listed in the settings.
enum SpokenWords {
    static let all: [(String, [String])] = [
        ("Music", ["Play my music", "Pause", "Next song", "Previous song", "What\u{2019}s playing", "Shuffle"]),
        ("Sound and screen", ["Volume up", "Volume down", "Set volume to 40", "Mute", "Unmute", "Brightness up", "Brightness down", "Set brightness to 70"]),
        ("The notch", ["Open notch", "Close notch", "Hide the notch", "Open settings", "Open widgets settings", "Open wallpapers", "Open home, music, calendar, weather, timer or controls", "Open clipboard, files, note, search or mirror"]),
        ("Calendar and weather", ["What\u{2019}s on my calendar today", "What do I have tomorrow", "What\u{2019}s next", "What\u{2019}s the weather", "Weather tomorrow"]),
        ("Clipboard", ["Copy the thing I just copied", "Copy what I copied 2 copies ago (up to 40)"]),
        ("Timer", ["Set a timer for 5 minutes", "Add 2 minutes", "Pause the timer", "Stop the timer"]),
        ("Switches", ["Turn Wi-Fi off", "Turn Bluetooth on", "Dark mode", "Light mode", "Turn on focus mode", "Turn on airplane mode (Wi-Fi and Bluetooth off)", "Keep awake on", "Mute mic", "Turn on night light"]),
        ("Actions", ["Take a screenshot", "Record the screen", "Stop recording", "Copy text from the screen", "Pick a color", "Lock the computer", "Go to sleep", "Open Safari (or any app)", "Show desktop", "What time is it", "What day is it", "Battery level"]),
        ("Discord", ["Call Jonathan", "Message Jonathan", "Mute Discord", "Unmute Discord", "Deafen", "Undeafen"]),
    ]
}

/// The model of the better recognizer: whether it's here, on its way, or still to come.
private struct SpokenModelRow: View {
    @ObservedObject private var model = SpokenModel.shared
    var body: some View {
        if SpokenModel.there { Text(SpokenEar.better ? "Ready" : "Not used on this Mac").font(.system(size: 13, weight: .semibold)).foregroundStyle(Color.dim) }
        else if let n = model.getting { Text("Downloading \(n)%").font(.system(size: 13, weight: .semibold)).foregroundStyle(Color.dim) }
        else { Button { model.get() } label: { Text(model.failed ? "Try again" : "Download").font(.system(size: 12.5, weight: .semibold)).padding(.horizontal, 14).frame(height: 30).background(Capsule().fill(.white.opacity(0.13))) }.buttonStyle(Press()) }
    }
}

/// Whether macOS can do it by itself, looked at when the row comes on the screen.
private struct SpokenStatus: View {
    @State private var missing: String?
    @State private var looked = false
    var body: some View {
        Text(!looked ? "" : missing == nil ? "Ready" : "Not set up").font(.system(size: 13, weight: .semibold)).foregroundStyle(Color.dim).help(missing ?? "")
            .onAppear { missing = SpokenEar.missing; looked = true }
    }
}

private struct SpokenList: View {
    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            ForEach(SpokenWords.all, id: \.0) { g in
                VStack(alignment: .leading, spacing: 4) {
                    Text(g.0).font(.system(size: 12.5, weight: .semibold))
                    Text(g.1.joined(separator: "  \u{00B7}  ")).font(.system(size: 12.5)).foregroundStyle(Color.dim).fixedSize(horizontal: false, vertical: true)
                }
            }
        }.padding(18).frame(maxWidth: .infinity, alignment: .leading).background(Surface.rgb(0x1E1E23)).clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
    }
}

private struct SpokenPeople: View {
    @State private var list = Spoken.people
    @State private var typed = ""
    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 8) {
                TextField("A name as Discord shows it", text: $typed).textFieldStyle(.plain).font(.system(size: 13)).onSubmit(add)
                    .padding(.horizontal, 12).frame(height: 30).background(RoundedRectangle(cornerRadius: 10, style: .continuous).fill(.white.opacity(0.09)))
                Button(action: add) { Text("Add").font(.system(size: 12.5, weight: .semibold)).padding(.horizontal, 14).frame(height: 30).background(Capsule().fill(.white.opacity(0.13))) }.buttonStyle(Press())
            }
            ForEach(list, id: \.self) { n in
                HStack {
                    Text(n).font(.system(size: 13, weight: .medium)); Spacer()
                    Button { keep(list.filter { $0 != n }) } label: { Image(systemName: "xmark").font(.system(size: 10, weight: .bold)).foregroundStyle(Color.dim).frame(width: 22, height: 22) }.buttonStyle(Press()).help("Remove").accessibilityLabel("Remove \(n)")
                }
            }
        }.padding(18).frame(maxWidth: .infinity, alignment: .leading).background(Surface.rgb(0x1E1E23)).clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
    }
    private func add() {
        let n = typed.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !n.isEmpty, n.count <= 40, list.count < 50, !list.contains(where: { $0.caseInsensitiveCompare(n) == .orderedSame }) else { return }
        typed = ""; keep(list + [n])
    }
    private func keep(_ l: [String]) { withAnimation(.small) { list = l }; Spoken.people = l }
}

extension SettingsView {
    var voiceCommands: [SettingGroup] {
        [SettingGroup("Voice commands") {
            Setting("Voice commands", "Press the mic in the open notch and say what you want", words: "speech talk microphone listen") {
                Toggle("", isOn: Binding(get: { Spoken.enabled }, set: { Spoken.enable($0); model.touch(); state.changed() })).labelsHidden().toggleStyle(GreenSwitch()).accessibilityLabel("Voice commands")
            }
            Setting("Voice shortcut", "Press once to talk, again when you're done", words: "keys keyboard control option") {
                Segments(list: ["\u{2303}\u{2325} /", "\u{2303}\u{2325}\u{21E7} V", "None"], value: Binding(get: { Spoken.keys }, set: { Spoken.keys = $0; model.touch(); state.changed() }))
            }
            Setting("Better recognition", "Downloads \(SpokenModel.size) once, the first time you use the mic, from huggingface.co", words: "whisper model download accuracy") { SpokenModelRow() }
            Setting("Speech on this Mac", "What you say never leaves this Mac", words: "privacy offline dictation") { SpokenStatus() }
            Setting("Focus by voice", "Make two shortcuts named \u{201C}\(Spoken.focusOn)\u{201D} and \u{201C}\(Spoken.focusOff)\u{201D}", words: "do not disturb shortcuts") { EmptyView() }
        }, SettingGroup("Things you can say", bare: true) {
            Setting("Things you can say", words: SpokenWords.all.flatMap(\.1).joined(separator: " ")) { SpokenList() }
        }, SettingGroup("People on Discord", bare: true) {
            Setting("People on Discord", "Names on Discord, so they are heard right", words: "discord call message name") { SpokenPeople() }
        }]
    }
}
