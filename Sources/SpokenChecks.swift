import Foundation

/// Tests of what's made of the words. They need no microphone and nothing of macOS.
enum SpokenChecks {
    static func run(_ check: (Bool, String) -> Void) {
        let said: [(String, SpokenCommand)] = [
            ("Play my music", .play), ("Resume", .play), ("resume my music.", .play), ("Pause the music", .pause), ("Hey, can you skip this song please", .next), ("Previous song", .previous), ("What\u{2019}s playing?", .nowPlaying),
            ("Volume up", .volumeUp), ("turn the volume down", .volumeDown), ("Set volume to 40%", .volume(40)), ("volume to twenty five percent", .volume(25)), ("set the volume to one hundred", .volume(100)), ("Mute", .mute), ("unmute the sound", .unmute),
            ("brightness up", .brightnessUp), ("Set brightness to 70", .brightness(70)), ("dim the screen", .brightnessDown),
            ("open notch", .openNotch), ("Close the notch", .closeNotch), ("open settings", .settings(.main)), ("Open notch settings", .settings(.main)), ("open widgets settings", .settings(.widgets)), ("open wallpapers", .settings(.wallpapers)),
            ("open home", .page(.home)), ("open music", .page(.music)), ("show me my calendar", .page(.calendar)), ("open weather", .page(.weather)), ("go to timer", .page(.timer)), ("open controls", .page(.controls)),
            ("What's on my calendar today?", .calendarToday), ("what do i have tomorrow", .calendarTomorrow), ("What's next", .calendarNext), ("what's the weather", .weather(tomorrow: false)), ("weather tomorrow", .weather(tomorrow: true)),
            ("Copy the thing I just copied", .copy(1)), ("copy the last thing", .copy(1)), ("Copy the thing I copied 2 copies ago", .copy(2)), ("copy what I copied two copies ago", .copy(2)), ("copy the thing i copied to copies ago", .copy(2)), ("Copy 3 copies ago", .copy(3)), ("copy what i copied five copies ago", .copy(5)), ("copy the thing before that", .copy(2)),
            ("set a timer for 5 minutes", .timer(seconds: 300)), ("Set a timer for one hour and thirty minutes", .timer(seconds: 5400)), ("start a 10 minute timer", .timer(seconds: 600)), ("set a timer for half an hour", .timer(seconds: 1800)), ("timer 45 seconds", .timer(seconds: 45)), ("set a timer for an hour", .timer(seconds: 3600)), ("set a timer for two and a half minutes", .timer(seconds: 150)),
            ("stop the timer", .timerStop), ("pause the timer", .timerPause), ("resume the timer", .timerResume), ("add 5 minutes", .timerAdd(seconds: 300)),
            ("turn off Wi-Fi", .wifi(false)), ("turn wifi on", .wifi(true)), ("disable bluetooth", .bluetooth(false)), ("Bluetooth on", .bluetooth(true)), ("dark mode", .dark(true)), ("light mode", .dark(false)), ("turn off dark mode", .dark(false)),
            ("Turn on focus mode", .focus(true)), ("turn do not disturb off", .focus(false)), ("turn on airplane mode", .airplane(true)), ("airplane mode off", .airplane(false)), ("keep awake on", .awake(true)), ("turn keep awake off", .awake(false)), ("mute mic", .mic(false)), ("unmute the microphone", .mic(true)), ("turn on night light", .nightLight(true)), ("turn night shift off", .nightLight(false)),
            ("take a screenshot", .screenshot), ("lock the computer", .lock), ("go to sleep", .sleep), ("open Safari", .open("safari")), ("launch visual studio code", .open("visual studio code")), ("open system settings", .open("system settings")), ("show desktop", .showDesktop), ("what time is it", .time), ("battery level", .battery),
            ("Call Jonathan", .call("jonathan")), ("start a Discord call with Jonathan", .call("jonathan")), ("start a call with Jonathan on Discord", .call("jonathan")), ("message Jonathan", .message("jonathan")), ("send a message to Ana Maria", .message("ana maria")), ("mute discord", .discordMute(true)), ("unmute me on discord", .discordMute(false)), ("deafen", .discordDeafen(true)), ("undeafen", .discordDeafen(false)),
            ("what can I say", .help), ("never mind", .cancel),
        ]
        let wrong = said.filter { SpokenMatch.match($0.0) != $0.1 }.map { "\($0.0) -> \(String(describing: SpokenMatch.match($0.0)))" }
        check(wrong.isEmpty, "understands \(said.count) commands\(wrong.isEmpty ? "" : ", but not \(wrong)")")
        // Unclear does nothing, and what isn't offered stays that way.
        let not = ["", "hello there", "shut down", "shut down my mac", "restart the computer", "sign out", "log out", "empty the trash", "empty the bin", "don't turn off wifi", "turn off the computer", "play despacito", "call", "message me", "copy", "set a timer", "set a timer for bananas", "volume 300", "copy 99 copies ago", "stop", "turn on", "open", "i was saying that we should play music later"]
        let did = not.filter { SpokenMatch.match($0) != nil }.map { "\($0) -> \(String(describing: SpokenMatch.match($0)))" }
        check(did.isEmpty, "does nothing when it isn't clear\(did.isEmpty ? "" : ", but \(did)")")
        check(SpokenMatch.length("1 hour 1 hour") == nil && SpokenMatch.length("5") == nil && SpokenMatch.length("2000 hours") == nil, "only real lengths of time")
        let people = ["Jonathan Lee", "Jon", "Maria", "Marco", "Zoë"]
        check(SpokenMatch.pick("jonathan", people) == "Jonathan Lee" && SpokenMatch.pick("jon", people) == "Jon" && SpokenMatch.pick("zoe", people) == "Zoë", "finds a name in the list")
        check(SpokenMatch.pick("mar", people) == nil && SpokenMatch.pick("peter", people) == nil && SpokenMatch.pick("mario", people) == nil && SpokenMatch.pick("jonathon", ["Jonathan"]) == "Jonathan", "and doesn't guess between two")
        let apps = ["Google Chrome", "Safari", "System Settings", "Spotify", "Music", "Visual Studio Code"]
        check(SpokenMatch.app("chrome", apps) == "Google Chrome" && SpokenMatch.app("spotify", apps) == "Spotify" && SpokenMatch.app("vs code", apps) == "Visual Studio Code" && SpokenMatch.app("photoshop", apps) == nil, "finds an app by what it's called")
        check(SpokenMatch.match("Pause the musik") == .pause && SpokenMatch.match("take a screen shop") == .screenshot && SpokenMatch.match("lock my screeen") == nil && SpokenMatch.match("sigh out") == nil, "forgives a letter, but not for locking")
        check(SpokenMatch.match("Pause the music. Pause the music.") == .pause && SpokenMatch.match("Alright, turn it up a bit") == .volumeUp && SpokenMatch.match("un mute my mike") == .mic(true) && SpokenMatch.match("call Jonathan and Priya") == nil, "and what's said around it")
        check(SpokenMatch.match("And mute") == nil && SpokenMatch.match("Call Jonathan. Call Jonathan.") == nil && SpokenMatch.match("mute") == .mute, "nor does what noise is written as")
        check(!SpokenCommand.call("peter").sure(0.7, people: ["Jonathan"]) && Transcript.prompt(people: ["Jonathan"], apps: ["Spotify"]).hasSuffix("never mind."), "the prompt ends with what does nothing")
        check(SpokenMatch.whole("pause") && !SpokenMatch.whole("set volume to 4") && !SpokenMatch.whole("call Jon"), "doesn't cut off a number or a name")
        check(!SpokenCommand.call("peter").sure(0.56, people: ["Jonathan"]) && SpokenCommand.call("jonathan").sure(0.56, people: ["Jonathan"]), "a name that isn't listed needs more")
        hearing(check)
    }

    /// Loud enough is speaking, which is all the pieces around the model need to know here.
    private final class Loud: VoiceFinder {
        func find(_ sound: [Float]) -> [(from: Int, to: Int)] {
            guard let a = sound.firstIndex(where: { abs($0) > 0.1 }), let b = sound.lastIndex(where: { abs($0) > 0.1 }) else { return [] }
            return [(a, b + 1)]
        }
    }

    /// The pieces around the recognizer: the sound, where a sentence ends, and what's thrown away.
    private static func hearing(_ check: (Bool, String) -> Void) {
        var down = Resampler(from: 48000), made: [Float] = []
        let tone = (0..<48000).map { Float(sin(2 * Double.pi * 1000 * Double($0) / 48000)) * 0.5 }
        for i in stride(from: 0, to: tone.count, by: 960) { made += down.add(Array(tone[i..<min(i + 960, tone.count)])) }
        check(abs(made.count - 16000) < 100 && made.dropFirst(100).map { abs($0) }.max().map { $0 > 0.45 && $0 < 0.55 } == true, "brings 48 kHz to 16 kHz")
        let word = (0..<8000).map { Float(sin(Double($0) * 0.3)) * 0.5 }, hush = [Float](repeating: 0, count: 320)
        func run(_ u: Utterance, _ seconds: Double, complete: Bool = false) { for _ in 0..<Int(seconds * 50) { u.add(hush, complete: complete) } }
        let nothing = Utterance(Loud()); run(nothing, 4.9)
        let early = nothing.over; run(nothing, 0.2)
        check(!early && nothing.over && nothing.speech().isEmpty, "gives up after 5 quiet seconds")
        let some = Utterance(Loud()); some.add(word); run(some, 1.4)
        let still = some.over; run(some, 0.4)
        check(!still && some.over && !some.speech().isEmpty, "a sentence ends after a pause")
        let whole = Utterance(Loud()); whole.add(word); run(whole, 0.9, complete: true)
        check(whole.over, "and sooner once it's a whole command")
        func heard(_ t: String, _ sure: Double = 0.9, _ quiet: Double = 0) -> String { Transcript.checked(Decoded(text: t, sure: sure, quiet: quiet)).text }
        check(heard(" Pause the music. Thank you.") == "Pause the music." && heard("[BLANK_AUDIO]") == "" && heard(" Thank you.") == "" && heard("(keyboard clicking)") == "" && heard("Lock the computer", 0.2) == "" && heard("open notch", 0.5, 0.7) == "" && heard("go go go go go go go go") == "", "throws away what nobody said")
        check(Transcript.prompt(people: ["Jonathan"], apps: ["Spotify"]).contains("Call Jonathan") && Transcript.prompt(people: Array(repeating: "x", count: 50), apps: []).count <= 700, "tells the recognizer what to expect")
        check(SpokenCommand.lock.needed > SpokenCommand.play.needed && SpokenCommand.wifi(false).needed > SpokenCommand.wifi(true).needed, "locking needs more certainty than music")
    }
}
