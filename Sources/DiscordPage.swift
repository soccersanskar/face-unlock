import SwiftUI

/// The way to Discord's page, at the end of the controls. While Discord is closed it can be opened right there.
struct DiscordRow: View {
    @ObservedObject var state: NotchState
    @ObservedObject private var call = DiscordCall.shared
    private var detail: String { !call.here ? call.opening ? "Opening" : "Not open" : call.now.map { ($0.room?.name ?? "Not in a call") + ($0.deaf ? ", deafened" : $0.muted ? ", muted" : "") } ?? "Mute and deafen" }
    var body: some View {
        if call.row {
            Button { state.go(.discord) } label: {
                Tile {
                    HStack(spacing: 9) {
                        Hop(name: call.now?.muted == true ? "mic.slash" : "headphones").font(.system(size: 14, weight: .medium)).frame(width: 20)
                        Text("Discord").font(Letters.face(12.5, .semibold)).fixedSize()
                        Text(detail).font(Letters.face(11.5)).foregroundStyle(Color.dim).lineLimit(1).contentTransition(.interpolate).animation(.small, value: detail)
                        Spacer(minLength: 4)
                        if call.here || call.opening { Image(systemName: "chevron.right").font(.system(size: 10, weight: .bold)).foregroundStyle(Color.dim).transition(.opacity) }
                    }
                }.frame(height: 42)
            }.buttonStyle(Press(grow: 1.01))
            .overlay(alignment: .trailing) {
                if !call.here, !call.opening { Button { call.open() } label: { Text("Open").font(Letters.face(11.5, .semibold)).padding(.horizontal, 13).frame(height: 26).background(Capsule().fill(.white.opacity(0.13))) }.buttonStyle(Press()).padding(.trailing, 10).transition(.opacity) }
            }.transition(.opacity)
        }
    }
}

/// On the home page while a call is on: its name, mute and deafen.
struct CallRow: View {
    @ObservedObject var state: NotchState
    @ObservedObject private var call = DiscordCall.shared
    private var name: String { (call.linked ? call.now?.room?.name : nil).flatMap { $0.isEmpty ? nil : $0 } ?? "In a Discord call" }
    var body: some View {
        if call.inCall {
            HStack(spacing: 8) {
                Button { state.go(.discord) } label: {
                    Tile { HStack(spacing: 9) { Hop(name: "headphones").font(.system(size: 14, weight: .medium)).frame(width: 20); Text(name).font(Letters.face(12.5, .semibold)).lineLimit(1).contentTransition(.interpolate).animation(.small, value: name) } }.frame(height: 44)
                }.buttonStyle(Press()).help("Your call in Discord")
                VoiceButtons(call: call, short: true)
            }.transition(.blurReplace)
        }
    }
}

/// The bubble beside the closed notch.
struct CallMark: View {
    @ObservedObject var call = DiscordCall.shared
    var body: some View {
        let n = call.linked ? call.now : nil, off = n?.deaf == true || n?.muted == true, talking = call.people.contains(where: \.talking)
        Image(systemName: n?.deaf == true ? "speaker.slash.fill" : n?.muted == true ? "mic.slash.fill" : "headphones").font(.system(size: 9.5, weight: .semibold))
            .foregroundStyle(off ? Color.orange : .white).contentTransition(.symbolEffect(.replace)).frame(width: 19, height: 19)
            .overlay(Circle().strokeBorder(talking ? Color.green : .white.opacity(0.28), lineWidth: 1.5)).animation(.small, value: talking).animation(.small, value: off).help("Your call in Discord")
    }
}

/// Mute, deafen, and leave for who connected it. Without that nobody can tell whether the microphone is on.
struct VoiceButtons: View {
    @ObservedObject var call: DiscordCall
    var short = false
    var body: some View {
        let n = call.linked ? call.now : nil
        tile(n?.muted == true ? "mic.slash" : "mic", n.map { $0.muted ? "Unmute" : "Mute" } ?? (short ? "Mute" : "Mute on or off"), n?.muted == true) { call.press(deafen: false) }
        tile(n?.deaf == true ? "speaker.slash" : "headphones", n.map { $0.deaf ? "Undeafen" : "Deafen" } ?? (short ? "Deafen" : "Deafen on or off"), n?.deaf == true) { call.press(deafen: true) }
        if n?.room != nil {
            Button { call.leave() } label: {
                HStack(spacing: 9) { Hop(name: "phone.down.fill").font(.system(size: 14, weight: .medium)); Text("Leave").font(Letters.face(12.5, .semibold)) }
                    .frame(maxWidth: .infinity, maxHeight: .infinity).background(RoundedRectangle(cornerRadius: 15, style: .continuous).fill(Color.red.opacity(0.85))).frame(height: 44)
            }.buttonStyle(Press()).help("Leave the call").transition(.blurReplace)
        }
    }
    private func tile(_ s: String, _ t: String, _ on: Bool, go: @escaping () -> Void) -> some View {
        Button(action: go) {
            Tile(on: on) { HStack(spacing: 9) { Hop(name: s).font(.system(size: 14, weight: .medium)).frame(width: 20); Text(t).font(Letters.face(12.5, .semibold)).lineLimit(1).minimumScaleFactor(0.8).contentTransition(.interpolate) }.frame(maxWidth: .infinity) }.frame(height: 44)
        }.buttonStyle(Press()).animation(.small, value: on).animation(.small, value: t)
    }
}

/// Two buttons that work for everyone, and the voice call itself once the person has connected it.
struct DiscordPage: View {
    @ObservedObject var call: DiscordCall
    var back: () -> Void

    static let steps = ["Make a new application on Discord's site. Any name works.", "On its OAuth2 page, add the redirect http://localhost", "Turn on Public Client there, save, and copy the Client ID."]
    /// With the room above and below that every page has.
    static func height(_ c: DiscordCall) -> CGFloat { away(c) ? 128 : c.step != .none ? 184 : !c.linked ? 148 : c.now?.room != nil ? 220 : 138 }

    private static func away(_ c: DiscordCall) -> Bool { !c.here && c.step == .none }
    private var title: String { Self.away(call) ? call.opening ? "Opening Discord" : call.found ? "Discord isn't open" : "Discord isn't on this Mac" : call.step != .none ? "Connect Discord" : !call.linked ? "Discord" : call.now.map { $0.room?.name ?? "Not in a call" } ?? "Connecting to Discord" }
    var body: some View {
        VStack(spacing: 10) {
            Heading(title: title, back: back).animation(.small, value: title)
            if Self.away(call) {
                VStack(alignment: .leading, spacing: 10) {
                    Text(call.found ? "Open it to mute, deafen and see your call from here." : "This needs the Discord app. It can't use Discord in a browser.").font(Letters.face(12)).foregroundStyle(Color.dim).lineLimit(1).minimumScaleFactor(0.8)
                    white(call.found ? "Open Discord" : "Get Discord") { call.open() }.opacity(call.opening ? 0 : 1).disabled(call.opening)
                }.frame(maxWidth: .infinity, alignment: .leading).transition(.blurReplace)
            } else if call.step != .none { steps.transition(.blurReplace) } else {
                VStack(spacing: 10) {
                    if call.now?.room != nil { people.transition(.blurReplace) }
                    buttons
                    if call.linked { small("Disconnect") { call.forget(); call.did("Discord disconnected", false) }.frame(maxWidth: .infinity, alignment: .leading) }
                    else { footer(call.trouble ?? "See who's talking, and leave a call from here") { white("Connect") { call.begin() } } }
                }.transition(.blurReplace)
            }
        }
    }

    // MARK: The buttons

    private var buttons: some View { HStack(spacing: 8) { VoiceButtons(call: call) } }
    private func small(_ t: String, go: @escaping () -> Void) -> some View { Button(action: go) { Text(t).font(Letters.face(12, .semibold)).foregroundStyle(Color.dim).frame(height: 22) }.buttonStyle(Press()) }
    private func white(_ t: String, go: @escaping () -> Void) -> some View { Button(action: go) { Text(t).font(Letters.face(12, .semibold)).foregroundStyle(.black).padding(.horizontal, 16).frame(height: 30).background(Capsule().fill(.white)) }.buttonStyle(Press()) }
    private func footer<B: View>(_ words: String, @ViewBuilder _ b: () -> B) -> some View {
        HStack(spacing: 10) {
            Text(words).font(Letters.face(12)).foregroundStyle(call.trouble == nil ? Color.dim : .red).lineLimit(1).minimumScaleFactor(0.8).contentTransition(.interpolate).animation(.small, value: words)
            Spacer(minLength: 0)
            b()
        }.frame(height: 30)
    }

    // MARK: Connecting

    private var steps: some View {
        VStack(alignment: .leading, spacing: 6) {
            ForEach(Array(Self.steps.enumerated()), id: \.offset) { i, s in
                HStack(spacing: 10) {
                    Text("\(i + 1)").font(Letters.face(11.5, .semibold)).frame(width: 20, height: 20).background(Circle().fill(.white.opacity(0.14)))
                    Text(s).font(Letters.face(12.5)).lineLimit(1).minimumScaleFactor(0.8)
                }.frame(height: 22)
            }
            footer(call.trouble ?? (call.step == .asking ? "Now say yes in Discord's own window" : "The notch takes the ID once it's copied")) {
                small("Cancel") { call.cancel() }
                white("Open the site") { call.site() }
            }.padding(.top, 6)
        }
    }

    // MARK: The people

    private var people: some View {
        let more = (call.now?.room?.people.count ?? 0) - call.people.count
        return HStack(spacing: 6) {
            ForEach(call.people) { p in Person(who: p, face: call.faces[p.picture]).transition(.scale(scale: 0.6).combined(with: .opacity)) }
            if more > 0 { Text("+\(more)").font(Letters.face(13, .semibold)).rolls(more).frame(width: 40, height: 40).background(Circle().fill(.white.opacity(0.12))).frame(width: 66, height: 62, alignment: .top).padding(.top, 5).transition(.opacity) }
        }.frame(maxWidth: .infinity).frame(height: 72)
    }
    private struct Person: View {
        var who: Talker, face: NSImage?
        var body: some View {
            VStack(spacing: 5) {
                ZStack {
                    // The first letter of their name, until there's a picture.
                    Circle().fill(Color(red: 0.345, green: 0.396, blue: 0.949)).overlay(Text(who.name.first.map { String($0).uppercased() } ?? "?").font(Letters.face(16, .semibold)))
                    if let face { Image(nsImage: face).resizable().interpolation(.high).scaledToFill().clipShape(Circle()).transition(.opacity) }
                }
                .frame(width: 40, height: 40).opacity(who.muted ? 0.55 : 1)
                .background(Circle().strokeBorder(Color.green, lineWidth: 2.6).padding(who.talking ? -4.5 : 0).opacity(who.talking ? 1 : 0))
                .overlay(alignment: .bottomTrailing) {
                    if who.muted || who.deaf { Image(systemName: who.deaf ? "speaker.slash.fill" : "mic.slash.fill").font(.system(size: 8.5, weight: .bold)).frame(width: 17, height: 17).background(Circle().fill(Color(white: 0.24))).offset(x: 3, y: 3).transition(.scale.combined(with: .opacity)) }
                }
                Text(who.name).font(Letters.face(11.5)).opacity(who.talking ? 1 : 0.65).lineLimit(1).truncationMode(.tail)
            }
            .frame(width: 66, height: 67, alignment: .top).padding(.top, 5)
            .animation(.small, value: who).accessibilityElement(children: .ignore).accessibilityLabel(who.name + (who.talking ? ", talking" : who.deaf ? ", deafened" : who.muted ? ", muted" : ""))
        }
    }
}
