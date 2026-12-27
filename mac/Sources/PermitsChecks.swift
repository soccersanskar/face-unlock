import AppKit
import SwiftUI

/// The page of permissions, without asking for any.
enum PermitsChecks {
    static func run(_ check: (Bool, String) -> Void) {
        check(Permit.needed(notch: false, sound: true) == [.camera, .accessibility], "face unlock alone asks for two things")
        check(Permit.needed(notch: true, sound: true) == Permit.allCases && !Permit.needed(notch: true, sound: false).contains(.sound), "with a notch it's all of them, the sound only where macOS has it")
        check(Permit.allCases.allSatisfy { NSImage(systemSymbolName: $0.symbol, accessibilityDescription: nil) != nil } && NSImage(systemSymbolName: "globe", accessibilityDescription: nil) != nil, "every permission has its icon")
        let texts: [Permit: String] = [.camera: "NSCameraUsageDescription", .screen: "NSScreenCaptureUsageDescription", .sound: "NSAudioCaptureUsageDescription", .calendar: "NSCalendarsFullAccessUsageDescription", .bluetooth: "NSBluetoothAlwaysUsageDescription"]
        check(Permit.here.allSatisfy { p in texts[p].map { Bundle.main.object(forInfoDictionaryKey: $0) is String } ?? true }, "macOS can say what each one is for")
        check(Permit.camera.line(face: false, notch: true) == "The mirror only. Never records video." && !Permit.accessibility.line(face: false, notch: true).contains("unlock") && !Permit.accessibility.line(face: true, notch: false).contains("notch"), "nothing is said about what this edition doesn't have")

        let some: [Permit] = [.camera, .screen, .bluetooth]
        check(Permit.unpack(Permit.pack(some)) == some && Permit.pack([]) == 0 && Permit.pack(Permit.allCases) < 128, "a second copy can say what's allowed with its exit code")
        let now = Date()
        check(Permits.back("settings", now.addingTimeInterval(-60), now) == .settings && Permits.back("setup", now.addingTimeInterval(-3600), now) == nil && Permits.back("what", now, now) == nil && Permits.back(nil, now, now) == nil, "after a new start it comes back to the same page, but not an hour later")

        let p = Permits(pretend: [.camera, .accessibility, .screen, .calendar], [.camera: .given, .accessibility: .refused])
        check(p.given == 1 && p.next == .screen && !p.allGiven, "the next one is the first that nobody was asked about")
        check(Permits(pretend: [.camera], [.camera: .given]).allGiven, "and it knows when all are given")

        check(Variant.allCases.map(\.file) == ["FaceNotch-Mac.dmg", "FaceNotch-Mac-NoAI.dmg", "FaceNotch-Mac-NotchOnly.dmg", "FaceNotch-Mac-NotchOnly-NoAI.dmg", "FaceNotch-Mac-FaceOnly.dmg"] && Variant(rawValue: Updates.edition)?.file == Updates.file, "the choice at the start asks for the files the updates know")
        let one = Data("[{\"tag_name\":\"mac-v4.0\",\"draft\":false,\"prerelease\":false,\"assets\":[{\"name\":\"FaceNotch-Mac-NoAI.dmg\",\"browser_download_url\":\"\(Release.page)/download/mac-v4.0/FaceNotch-Mac-NoAI.dmg\",\"size\":1}]}]".utf8)
        check(Release.newest(one, file: Variant.noai.file, than: "4.0") == nil && Release.newest(one, file: Variant.noai.file, than: "4.0", orSame: true)?.version == "4.0" && Release.newest(one, file: Variant.noai.file, than: "4.1", orSame: true) == nil, "another kind is fetched in this version or a newer one, never an older one")

        func had(_ setUp: Bool, _ toured: Bool, _ known: String?, _ updated: Bool) -> Bool { Variant.had(setUp: setUp, toured: toured, known: known, updated: updated, now: "4.0") }
        check(had(true, true, "3.4", true) && had(true, false, nil, false) && had(false, false, "3.4", false) && had(false, false, nil, true) && !had(false, false, nil, false) && !had(false, false, "4.0", false), "coming from 3.4 or older never asks which kind, a new download does, also the second time it's opened")

        let screen = CGRect(x: 0, y: 0, width: 1512, height: 944), small = CGSize(width: 292, height: 190)
        func at(_ r: CGRect?) -> CGRect { CGRect(origin: Coach.spot(small, beside: r, in: screen), size: small) }
        let left = CGRect(x: 100, y: 200, width: 715, height: 620), right = CGRect(x: 780, y: 200, width: 715, height: 620), wide = CGRect(x: 10, y: 260, width: 1490, height: 660), full = CGRect(x: 0, y: 0, width: 1512, height: 944)
        check(at(left).minX >= left.maxX && at(left).maxY == left.maxY && at(right).maxX <= right.minX && at(wide).maxY <= wide.minY, "the small window stands beside System Settings, wherever there's room")
        check([left, right, wide, full, nil].allSatisfy { screen.contains(at($0)) }, "and never leaves the screen")

        check(PermitsView.size(rows: 2, room: 900) == CGSize(width: 560, height: 367) && PermitsView.size(rows: 7, room: 900).height == 697 && PermitsView.size(rows: 7, room: 620).height <= 620, "the window grows with its rows, and they move together on a small screen")
    }

    /// The page and the small windows in every state.
    @MainActor static func draw(_ out: String) {
        let flat = Alive.flat; Alive.flat = true; defer { Alive.flat = flat }
        func save<V: View>(_ name: String, _ v: V) {
            let r = ImageRenderer(content: v.environment(\.colorScheme, .dark)); r.scale = 2
            if let i = r.cgImage { try? NSBitmapImageRep(cgImage: i).representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(out)/permits-\(name).png")) }
        }
        func page(_ name: String, _ l: [Permit], _ s: [Permit: Permit.State], asking: Permit? = nil, why: String? = nil) {
            let z = PermitsView.size(rows: l.count + (PermitsView.google ? 1 : 0), room: 900)
            let v = PermitsView(place: .setup, why: why, permits: Permits(pretend: l, s, asking: asking)).padding(.horizontal, 34).frame(width: z.width, height: z.height)
            save(name, v.background { ZStack { Landscape.dusk?.resizable().scaledToFill(); Surface.rgb(0x141418).opacity(0.76) }.frame(width: z.width, height: z.height).clipped() })
        }
        let all = Permit.allCases, done = Dictionary(uniqueKeysWithValues: all.map { ($0, Permit.State.given) })
        page("new", all, [:])
        page("some", all, [.camera: .given, .accessibility: .given])
        page("asking", all, [.camera: .given], asking: .accessibility)
        page("refused", all, [.camera: .refused, .accessibility: .given, .sound: .refused])
        page("all", all, done)
        page("face", [.camera, .accessibility], [.camera: .given], why: "One thing is missing: Accessibility. FaceNotch types your password at the lock screen with it, and nowhere else.")
        let a = Agenda.shared, was = (a.google, a.link, a.hasAddress)
        if Edition.notch {
            for (n, l) in [("off", Agenda.Link.off), ("waiting", .waiting), ("on", .on), ("again", .again)] { a.pretend(Google(Google.Client(id: "x", secret: nil)), l, address: false); page("google-\(n)", all, done) }
            a.pretend(was.0, was.1, address: was.2)
        }
        save("settings", PermitsView(inSettings: true, permits: Permits(pretend: all, [.camera: .given, .screen: .refused])).frame(width: 600).padding(24).background(Surface.rgb(0x141418)))
        for p in all { save("beside-\(p.rawValue)", CoachView(permit: p, back: {}, again: {}).padding(20).background(Color(white: 0.4))) }
        let hints = VStack(spacing: 10) {
            PermitHint(.accessibility, permits: Permits(pretend: all, [:])); PermitHint(.camera, permits: Permits(pretend: all, [.camera: .refused])); PermitHint(.screen, permits: Permits(pretend: all, [:], asking: .screen))
        }
        save("hints", hints.foregroundStyle(.white).padding(20).background(.black))
    }
}
