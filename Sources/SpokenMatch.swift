import Foundation

/// What a voice command asks for. This file is only text in and command out, so it can be tried without a microphone.
enum SpokenCommand: Equatable {
    enum Section: String, Equatable { case home, music, calendar, weather, timer, controls, clipboard, files, note, search, mirror }
    enum Subject: String, Equatable { case main, widgets, wallpapers, voice, look, dock, general, notifications }

    case play, pause, next, previous, nowPlaying, shuffle
    case volumeUp, volumeDown, volume(Int), mute, unmute
    case brightnessUp, brightnessDown, brightness(Int)
    case openNotch, closeNotch, hideNotch, showNotch, settings(Subject), page(Section)
    case calendarToday, calendarTomorrow, calendarNext, weather(tomorrow: Bool)
    /// 1 is the last thing that was copied, 2 the one before it, and so on.
    case copy(Int)
    case timer(seconds: Int), timerAdd(seconds: Int), timerStop, timerPause, timerResume
    case wifi(Bool), bluetooth(Bool), dark(Bool), focus(Bool), airplane(Bool), awake(Bool), nightLight(Bool)
    /// True is a microphone that's on.
    case mic(Bool)
    case screenshot, record(Bool), copyText, pickColor, lock, sleep, open(String), showDesktop, time, date, battery
    case call(String), message(String), discordMute(Bool), discordDeafen(Bool)
    case help, cancel

    /// How sure the recognizer has to be, from 0 to 1. What would be a nuisance if it was misheard needs more.
    var needed: Double {
        switch self {
        case .lock, .sleep, .wifi(false), .bluetooth(false), .airplane(true): return 0.5
        case .call, .message: return 0.55
        default: return 0.3
        }
    }
    /// Whether it is sure enough to be done. A name that isn't in the list needs more, as it may be anything.
    func sure(_ sure: Double, people: [String]) -> Bool {
        switch self {
        case .call(let n), .message(let n):
            if !people.isEmpty && SpokenMatch.pick(n, people) == nil { return sure >= 0.75 }
        default: break
        }
        return sure >= needed
    }
    /// What may be done although a letter or two were off: what does no harm and is undone in a moment.
    var harmless: Bool {
        switch self {
        case .play, .pause, .next, .previous, .nowPlaying, .shuffle, .volumeUp, .volumeDown, .mute, .unmute, .brightnessUp, .brightnessDown,
             .openNotch, .closeNotch, .showNotch, .settings, .page, .help, .calendarToday, .calendarTomorrow, .calendarNext, .weather, .copy, .copyText,
             .timerStop, .timerPause, .timerResume, .dark, .focus, .screenshot, .pickColor, .showDesktop, .time, .date, .battery, .mic: return true
        default: return false
        }
    }
}

enum SpokenMatch {
    /// The furthest back in the clipboard that can be asked for.
    static let oldest = 40

    /// The words without capitals, punctuation and politeness, with numbers as digits.
    static func normal(_ text: String) -> String {
        var t = once(text).folding(options: [.caseInsensitive, .diacriticInsensitive], locale: Locale(identifier: "en_US_POSIX"))
        for q in ["\u{2019}", "\u{2018}", "'"] { t = t.replacingOccurrences(of: q, with: "") }
        for (from, to) in [("wi-fi", "wifi"), ("wi fi", "wifi"), ("blue tooth", "bluetooth"), ("%", " percent "), ("&", " and "), ("a.m.", "am"), ("p.m.", "pm")] { t = t.replacingOccurrences(of: from, with: to) }
        var words = t.split { !$0.isLetter && !$0.isNumber }.map(String.init)
        words = numbers(words)
        t = words.joined(separator: " ")
        // Ways in which these are commonly misheard or written.
        t = " " + t + " "
        for (from, to) in [(" un mute ", " unmute "), (" my mike ", " my mic "), (" the mike ", " the mic "), (" set a time for ", " set a timer for ")] { t = t.replacingOccurrences(of: from, with: to) }
        t = t.trimmingCharacters(in: .whitespaces)
        // What people put around a command.
        let before = ["hey ", "hi ", "ok ", "okay ", "alright ", "all right ", "oh ", "yeah ", "um ", "uh ", "er ", "so ", "and ", "face notch ", "facenotch ", "notch please ", "computer ", "please ", "maybe ", "quickly ", "actually ", "can you ", "could you ", "would you ", "will you ", "can we ", "i want you to ", "i want to ", "id like to ", "id like you to ", "i would like to ", "i need you to ", "go ahead and ", "just ", "now "]
        let after = [" please", " for me", " right now", " now", " thanks", " thank you", " a bit", " a little bit", " a little", " a notch", " real quick", " quickly", " would you", " will you", " can you", " could you"]
        var changed = true
        while changed {
            changed = false
            for p in before where t.hasPrefix(p) { t.removeFirst(p.count); changed = true }
            for s in after where t.hasSuffix(s) { t.removeLast(s.count); changed = true }
        }
        return t
    }

    /// "Pause the music. Pause the music." is once what was meant.
    static func once(_ text: String) -> String {
        let parts = text.split { ".?!,".contains($0) }.map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        return parts.count > 1 && parts.allSatisfy { $0.caseInsensitiveCompare(parts[0]) == .orderedSame } ? parts[0] : text
    }

    /// Whether the words are a whole command that a short pause may end. One with a number or a name may still be going on.
    static func whole(_ text: String) -> Bool {
        switch match(text) {
        case nil, .volume, .brightness, .timer, .timerAdd, .copy, .call, .message: return false
        default: return true
        }
    }

    private static let small: [String: Int] = ["zero": 0, "one": 1, "two": 2, "three": 3, "four": 4, "five": 5, "six": 6, "seven": 7, "eight": 8, "nine": 9, "ten": 10, "eleven": 11, "twelve": 12, "thirteen": 13, "fourteen": 14, "fifteen": 15, "sixteen": 16, "seventeen": 17, "eighteen": 18, "nineteen": 19]
    private static let tens: [String: Int] = ["twenty": 20, "thirty": 30, "forty": 40, "fifty": 50, "sixty": 60, "seventy": 70, "eighty": 80, "ninety": 90]
    /// "twenty five" becomes "25", and "a hundred" 100.
    private static func numbers(_ words: [String]) -> [String] {
        var out: [String] = [], i = 0
        while i < words.count {
            let w = words[i]
            if let t = tens[w] {
                if i + 1 < words.count, let s = small[words[i + 1]], (1...9).contains(s) { out.append(String(t + s)); i += 2 } else { out.append(String(t)); i += 1 }
                continue
            }
            if w == "hundred" { if out.last == "a" || out.last == "one" || out.last == "1" { out.removeLast() }; out.append("100"); i += 1; continue }
            // "one" alone stays a word where it means a thing: "the one before".
            if w == "one", i > 0, ["the", "that", "this", "last", "previous", "next"].contains(words[i - 1]) { out.append(w); i += 1; continue }
            if let s = small[w] { out.append(String(s)); i += 1; continue }
            out.append(w); i += 1
        }
        return out
    }

    /// Nil when it isn't clear what was meant. Then nothing is done.
    static func match(_ text: String) -> SpokenCommand? {
        let t = normal(text)
        guard !t.isEmpty, t.count <= 120 else { return nil }
        // "Unmute" is often written as two words that would mean the opposite.
        if t == "mute", text.lowercased().trimmingCharacters(in: .whitespaces).range(of: "^(?:and|an|on|a) mute", options: .regularExpression) != nil { return nil }
        let found = fixed[t] ?? copies(t) ?? timers(t) ?? levels(t) ?? switches(t) ?? discord(t) ?? apps(t) ?? near(t)
        // Over noise the recognizer likes to write a name from its list twice. Nobody is called on the strength of that.
        if once(text) != text { switch found { case .call, .message: return nil; default: break } }
        return found
    }

    /// The listed sentence that is all but what was heard: at least two words, as many as were heard, and one or two
    /// letters off. If two commands are as close, such as on and off, it is neither.
    private static func near(_ t: String) -> SpokenCommand? {
        let words = t.split(separator: " ").count
        guard words >= 2, t.count >= 7 else { return nil }
        let most = t.count >= 14 ? 2 : 1
        var best = most + 1, found: SpokenCommand?, two = false
        for (said, c) in fixed where abs(said.count - t.count) <= most && said.split(separator: " ").count == words {
            // Another number is another command, however close it looks.
            if said.filter(\.isNumber) != t.filter(\.isNumber) { continue }
            let apart = distance(said, t)
            if apart < best { (best, found, two) = (apart, c, false) }
            else if apart == best && c != found { two = true }
        }
        return two ? nil : found.flatMap { $0.harmless ? $0 : nil }
    }

    /// Sentences that mean one thing as they are.
    private static let fixed: [String: SpokenCommand] = {
        var d: [String: SpokenCommand] = [:]
        func add(_ c: SpokenCommand, _ l: [String]) { for s in l { d[s] = c } }
        add(.play, ["play", "play music", "play my music", "play the music", "play some music", "play song", "play the song", "resume", "resume music", "resume my music", "resume the music", "resume song", "resume the song", "resume playing", "continue", "continue music", "continue the music", "continue playing", "unpause", "unpause music", "unpause the music", "start music", "start the music", "start playing"])
        add(.pause, ["pause", "pause music", "pause my music", "pause the music", "pause song", "pause the song", "pause it", "pause that", "stop music", "stop my music", "stop the music", "stop the song", "stop playing"])
        add(.next, ["next", "next song", "next track", "play next", "play the next song", "play next song", "skip", "skip song", "skip this song", "skip the song", "skip track", "skip this"])
        add(.previous, ["previous", "previous song", "previous track", "play previous", "play the previous song", "go back a song", "last song", "play the last song", "go back one song"])
        add(.nowPlaying, ["whats playing", "what is playing", "what song is this", "what song is playing", "what is this song", "whats this song", "whats the song", "who sings this", "who is this by"])
        add(.shuffle, ["shuffle", "shuffle music", "shuffle my music", "shuffle the music", "toggle shuffle"])

        add(.volumeUp, ["volume up", "turn up the volume", "turn the volume up", "turn volume up", "louder", "turn it up", "make it louder", "increase volume", "increase the volume", "raise the volume"])
        add(.volumeDown, ["volume down", "turn down the volume", "turn the volume down", "turn volume down", "quieter", "turn it down", "make it quieter", "decrease volume", "decrease the volume", "lower the volume", "lower volume"])
        add(.volume(100), ["max volume", "maximum volume", "full volume", "volume to max"])
        add(.mute, ["mute", "mute sound", "mute the sound", "mute volume", "mute the volume", "mute audio", "mute the audio", "mute my mac", "sound off"])
        add(.unmute, ["unmute", "unmute sound", "unmute the sound", "unmute volume", "unmute the volume", "unmute audio", "unmute the audio", "unmute my mac", "sound on"])
        add(.brightnessUp, ["brightness up", "turn up the brightness", "turn the brightness up", "turn brightness up", "brighter", "make it brighter", "increase brightness", "increase the brightness"])
        add(.brightnessDown, ["brightness down", "turn down the brightness", "turn the brightness down", "turn brightness down", "dimmer", "dim the screen", "make it darker", "decrease brightness", "decrease the brightness", "lower the brightness", "lower brightness"])
        add(.brightness(100), ["max brightness", "maximum brightness", "full brightness"])

        add(.openNotch, ["open notch", "open the notch", "show notch", "show the notch"])
        add(.closeNotch, ["close notch", "close the notch", "close"])
        add(.hideNotch, ["hide notch", "hide the notch", "tuck the notch away", "tuck away the notch"])
        add(.showNotch, ["bring back the notch", "bring the notch back", "unhide the notch", "unhide notch"])
        let subjects: [(SpokenCommand.Subject, [String])] = [(.main, ["settings", "notch settings", "the notch settings", "face notch settings", "facenotch settings", "the settings"]),
            (.widgets, ["widgets", "widget settings", "widgets settings", "widget"]), (.wallpapers, ["wallpapers", "wallpaper", "wallpaper settings", "wallpapers settings"]),
            (.voice, ["voice settings", "voice command settings", "voice commands settings", "voice commands"]), (.look, ["look settings", "appearance settings"]),
            (.dock, ["dock settings"]), (.general, ["general settings"]), (.notifications, ["notification settings", "notifications settings"])]
        let pages: [(SpokenCommand.Section, [String])] = [(.home, ["home", "home page"]), (.music, ["music", "music page", "my music"]), (.calendar, ["calendar", "my calendar", "calendar page"]),
            (.weather, ["weather", "weather page"]), (.timer, ["timer", "timers", "timer page", "reminders"]), (.controls, ["controls", "control page", "controls page"]),
            (.clipboard, ["clipboard", "clipboard history", "my clipboard", "what i copied"]), (.files, ["files", "my files page", "tray", "the tray", "shelf"]), (.note, ["note", "notes page", "my note"]),
            (.search, ["search", "the search"]), (.mirror, ["mirror", "the mirror"])]
        for verb in ["open", "show", "open the", "show me", "show me the", "show the", "go to", "go to the", "open up"] {
            for (s, names) in subjects { for n in names { d[verb + " " + n] = .settings(s) } }
            for (s, names) in pages { for n in names { d[verb + " " + n] = .page(s) } }
        }

        add(.calendarToday, ["whats on my calendar today", "what is on my calendar today", "whats on my calendar", "what is on my calendar", "what do i have today", "what do i have on today", "whats my schedule", "whats my schedule today", "my schedule today", "my calendar today", "any meetings today", "do i have any meetings today", "do i have anything today", "whats happening today", "what meetings do i have today", "what meetings do i have"])
        add(.calendarTomorrow, ["whats on my calendar tomorrow", "what is on my calendar tomorrow", "what do i have tomorrow", "whats my schedule tomorrow", "my schedule tomorrow", "my calendar tomorrow", "any meetings tomorrow", "do i have any meetings tomorrow", "do i have anything tomorrow", "whats happening tomorrow", "what meetings do i have tomorrow"])
        add(.calendarNext, ["whats next", "what is next", "whats next on my calendar", "whats my next meeting", "what is my next meeting", "whats my next event", "when is my next meeting", "whens my next meeting", "next meeting", "next event"])
        add(.weather(tomorrow: false), ["weather", "whats the weather", "what is the weather", "whats the weather like", "what is the weather like", "hows the weather", "how is the weather", "whats the weather today", "weather today", "whats the temperature", "what is the temperature", "how hot is it", "how cold is it", "is it going to rain", "is it going to rain today", "will it rain today"])
        add(.weather(tomorrow: true), ["weather tomorrow", "whats the weather tomorrow", "what is the weather tomorrow", "whats the weather like tomorrow", "hows the weather tomorrow", "what will the weather be tomorrow", "is it going to rain tomorrow", "will it rain tomorrow"])

        add(.screenshot, ["screenshot", "take a screenshot", "take screenshot", "screen shot", "take a screen shot", "capture the screen"])
        add(.record(true), ["record the screen", "record screen", "record my screen", "start recording", "start a screen recording", "start screen recording"])
        add(.record(false), ["stop recording", "stop the recording", "stop screen recording"])
        add(.copyText, ["copy text from screen", "copy text from the screen", "copy text off the screen", "copy the text on the screen", "grab text"])
        add(.pickColor, ["pick a color", "pick color", "color picker", "pick a colour"])
        add(.lock, ["lock", "lock screen", "lock the screen", "lock my screen", "lock computer", "lock the computer", "lock my computer", "lock mac", "lock my mac", "lock the mac"])
        add(.sleep, ["sleep", "go to sleep", "put the computer to sleep", "put my computer to sleep", "put my mac to sleep", "put the mac to sleep", "sleep my mac", "sleep the computer"])
        add(.showDesktop, ["show desktop", "show the desktop", "show my desktop", "hide all windows", "hide everything", "go to desktop", "go to the desktop"])
        add(.time, ["what time is it", "whats the time", "what is the time", "time", "tell me the time", "what time"])
        add(.date, ["whats the date", "what is the date", "whats todays date", "what day is it", "what is today", "what day is today", "todays date"])
        add(.battery, ["battery", "battery level", "whats my battery", "whats the battery", "whats my battery level", "whats the battery level", "how much battery", "how much battery do i have", "how much battery is left", "how is my battery"])
        add(.mic(false), ["mute mic", "mute my mic", "mute the mic", "mute microphone", "mute my microphone", "mute the microphone", "mic off", "microphone off"])
        add(.mic(true), ["unmute mic", "unmute my mic", "unmute the mic", "unmute microphone", "unmute my microphone", "unmute the microphone", "mic on", "microphone on"])
        add(.discordMute(true), ["mute discord", "mute me on discord", "mute me in discord", "mute my discord", "discord mute"])
        add(.discordMute(false), ["unmute discord", "unmute me on discord", "unmute me in discord", "unmute my discord", "discord unmute"])
        add(.discordDeafen(true), ["deafen", "deafen me", "deafen discord", "deafen me on discord", "discord deafen"])
        add(.discordDeafen(false), ["undeafen", "undeafen me", "undeafen discord", "undeafen me on discord", "discord undeafen"])
        add(.help, ["help", "what can i say", "what can you do", "show commands", "commands"])
        add(.cancel, ["cancel", "never mind", "nevermind", "stop listening", "forget it"])
        return d
    }()

    /// The groups of a pattern that has to fit the whole sentence.
    private static func fit(_ t: String, _ pattern: String) -> [String]? {
        guard let r = try? NSRegularExpression(pattern: "^(?:" + pattern + ")$"), let m = r.firstMatch(in: t, range: NSRange(t.startIndex..., in: t)) else { return nil }
        return (0..<m.numberOfRanges).map { Range(m.range(at: $0), in: t).map { String(t[$0]) } ?? "" }
    }

    // MARK: The clipboard

    private static func copies(_ t: String) -> SpokenCommand? {
        // "two" is often heard as "to" or "too", and "four" as "for".
        let count = "(\\d+|to|too|for)"
        func number(_ s: String) -> SpokenCommand? {
            guard let n = Int(s) ?? ["to": 2, "too": 2, "for": 4][s], (1...oldest).contains(n) else { return nil }
            return .copy(n)
        }
        if let g = fit(t, "(?:copy|get|bring back|recopy)(?: me)?(?: the thing| the one| the text| what| that)?(?: that)?(?: i)?(?: copied)? \(count) (?:copies|copy|things|thing|items|item|times|time) ago") { return number(g[1]) }
        if let g = fit(t, "(?:the thing|what) i copied \(count) (?:copies|copy|things|items|times) ago") { return number(g[1]) }
        if fit(t, "(?:copy|get|bring back|recopy)(?: the)? (?:last|latest) (?:thing|one|text|item|copy)(?: i copied| that i copied)?|(?:copy|get|bring back)(?: the thing| what| that thing)(?: that)? i (?:just |last )copied|(?:copy|recopy) that again") != nil { return .copy(1) }
        if fit(t, "(?:copy|get|bring back|recopy)(?: the)? (?:previous (?:thing|one|text|item|copy)|(?:thing|one) before(?: that| the last one)?)(?: i copied)?|(?:copy|get|bring back) the (?:second to last|second last) (?:thing|one|copy|item)(?: i copied)?") != nil { return .copy(2) }
        return nil
    }

    // MARK: Timers

    /// "5 minutes", "1 hour and 30 minutes", "half an hour". Nil if it isn't a length of time.
    static func length(_ text: String) -> Int? {
        var t = " " + text + " "
        for (from, to) in [(" an hour and a half ", " 90 minutes "), (" half an hour ", " 30 minutes "), (" half a hour ", " 30 minutes "), (" a half hour ", " 30 minutes "), (" quarter of an hour ", " 15 minutes "), (" a couple of ", " 2 "), (" a couple ", " 2 "), (" a minute and a half ", " 90 seconds ")] { t = t.replacingOccurrences(of: from, with: to) }
        if let g = fit(t.trimmingCharacters(in: .whitespaces), "(\\d{1,2}) and a half (hours?|minutes?)"), let n = Int(g[1]) { return n * (g[2].hasPrefix("h") ? 3600 : 60) + (g[2].hasPrefix("h") ? 1800 : 30) }
        let words = t.split(separator: " ").map(String.init).filter { $0 != "and" }
        guard !words.isEmpty, words.count % 2 == 0 else { return nil }
        var sum = 0, seen: Set<Int> = []
        for i in stride(from: 0, to: words.count, by: 2) {
            guard let n = Int(words[i]) ?? (["a", "an"].contains(words[i]) ? 1 : nil), n > 0, n <= 1000 else { return nil }
            let unit: Int
            switch words[i + 1] {
            case "hour", "hours": unit = 3600
            case "minute", "minutes", "min", "mins": unit = 60
            case "second", "seconds", "sec", "secs": unit = 1
            default: return nil
            }
            guard seen.insert(unit).inserted else { return nil }
            sum += n * unit
        }
        return sum <= 24 * 3600 ? sum : nil
    }
    private static func timers(_ t: String) -> SpokenCommand? {
        if fit(t, "(?:stop|cancel|end|clear|delete|turn off)(?: the| my)? timer") != nil { return .timerStop }
        if fit(t, "(?:pause|hold)(?: the| my)? timer") != nil { return .timerPause }
        if fit(t, "(?:resume|continue|unpause)(?: the| my)? timer") != nil { return .timerResume }
        if let g = fit(t, "add (.+?)(?: to(?: the| my)? timer)?"), let s = length(g[1]) { return .timerAdd(seconds: s) }
        for p in ["(?:set|start|make|create)(?: a| an| the| my)? timer (?:for |of )?(.+)", "(?:set|start|make|create)(?: a| an)? (.+) timer", "timer (?:for )?(.+)", "(.+) timer", "(?:set|start)(?: a| an| the)? (.+) countdown", "count down (?:from )?(.+)"] {
            if let g = fit(t, p), let s = length(g[1]) { return .timer(seconds: s) }
        }
        return nil
    }

    // MARK: Volume and brightness

    private static func levels(_ t: String) -> SpokenCommand? {
        if let g = fit(t, "(?:set |change |turn |put )?(?:the |my )?(volume|sound|brightness|screen brightness)(?: up| down)?(?: to| at)? (\\d+)(?: percent)?"), let n = Int(g[2]), (0...100).contains(n) {
            return g[1].hasSuffix("brightness") ? .brightness(n) : .volume(n)
        }
        return nil
    }

    // MARK: Things with an on and an off

    private static let subjects: [String: (Bool) -> SpokenCommand] = {
        var d: [String: (Bool) -> SpokenCommand] = [:]
        func add(_ c: @escaping (Bool) -> SpokenCommand, _ l: [String]) { for s in l { d[s] = c } }
        add({ .wifi($0) }, ["wifi", "internet wifi"])
        add({ .bluetooth($0) }, ["bluetooth"])
        add({ .dark($0) }, ["dark mode", "dark theme"])
        add({ .dark(!$0) }, ["light mode", "light theme"])
        add({ .focus($0) }, ["focus", "focus mode", "do not disturb", "dnd", "do not disturb mode"])
        add({ .airplane($0) }, ["airplane mode", "aeroplane mode", "flight mode"])
        add({ .awake($0) }, ["keep awake", "stay awake", "keeping awake", "keep awake mode", "caffeine"])
        add({ .nightLight($0) }, ["night light", "night shift", "nightlight"])
        add({ .mic($0) }, ["mic", "microphone"])
        add({ .discordDeafen($0) }, ["deafen"])
        return d
    }()
    private static func switches(_ t: String) -> SpokenCommand? {
        func make(_ verb: String, _ thing: String) -> SpokenCommand? {
            var name = thing
            for p in ["the ", "my "] where name.hasPrefix(p) { name.removeFirst(p.count) }
            return subjects[name].map { $0(["on", "enable", "start", "activate"].contains(verb)) }
        }
        if let g = fit(t, "(?:turn|switch|put) (on|off) (.+)") { return make(g[1], g[2]) }
        if let g = fit(t, "(?:turn|switch|put) (.+) (on|off)") { return make(g[2], g[1]) }
        if let g = fit(t, "(enable|disable|activate|deactivate|start|stop) (.+)") { return make(g[1], g[2]) }
        if let g = fit(t, "(.+) (on|off)") { return make(g[2], g[1]) }
        if fit(t, "(?:go|switch) to dark mode|dark mode") != nil { return .dark(true) }
        if fit(t, "(?:go|switch) to light mode|light mode") != nil { return .dark(false) }
        if fit(t, "keep (?:my |the )?(?:mac|computer|screen) awake|keep awake|stay awake|dont sleep|do not sleep") != nil { return .awake(true) }
        if fit(t, "let (?:my |the )?(?:mac|computer|screen) sleep") != nil { return .awake(false) }
        if t == "do not disturb" || t == "focus mode" { return .focus(true) }
        return nil
    }

    // MARK: Discord

    /// A name is a few words, and none of them is a sign that something else was meant.
    private static func name(_ s: String) -> String? {
        var w = s.split(separator: " ").map(String.init)
        if w.count > 2, w.suffix(2) == ["on", "discord"] || w.suffix(2) == ["in", "discord"] { w.removeLast(2) }
        guard (1...4).contains(w.count), !w.contains("and"), !["me", "it", "that", "this", "them", "him", "her", "back", "someone", "discord", "a", "the"].contains(w.joined(separator: " ")) else { return nil }
        return w.joined(separator: " ")
    }
    private static func discord(_ t: String) -> SpokenCommand? {
        let calls = ["(?:start|make|begin)(?: a| an)? (?:discord )?(?:voice |video )?call (?:with|to) (.+)", "(?:discord )?(?:voice |video )?call (?:with )?(.+)", "(?:ring|phone) (.+)"]
        for p in calls { if let g = fit(t, p), let n = name(g[1]) { return .call(n) } }
        let messages = ["(?:send|write)(?: a)? (?:discord )?(?:message|dm) to (.+)", "(?:discord )?(?:message|dm|text) (.+)", "(?:open|start)(?: a| the)? (?:discord )?chat with (.+)", "chat with (.+)", "open (.+) on discord"]
        for p in messages { if let g = fit(t, p), let n = name(g[1]) { return .message(n) } }
        return nil
    }

    // MARK: Apps

    private static func apps(_ t: String) -> SpokenCommand? {
        guard let g = fit(t, "(?:open|launch|open up)(?: the)? (.+?)(?: app)?") else { return nil }
        let words = g[1].split(separator: " ")
        // A sentence that goes on isn't the name of an app.
        guard (1...4).contains(words.count), !words.contains("and"), !words.contains("settings") || g[1] == "system settings" else { return nil }
        return .open(g[1])
    }

    // MARK: Names

    private static func plain(_ s: String) -> String { s.folding(options: [.caseInsensitive, .diacriticInsensitive], locale: Locale(identifier: "en_US_POSIX")).filter { $0.isLetter || $0.isNumber } }

    /// How many letters have to change to get from one to the other.
    static func distance(_ a: String, _ b: String) -> Int {
        let x = Array(a), y = Array(b)
        if x.isEmpty || y.isEmpty { return max(x.count, y.count) }
        var row = Array(0...y.count)
        for i in 1...x.count {
            var before = row[0]; row[0] = i
            for j in 1...y.count { let old = row[j]; row[j] = min(row[j] + 1, row[j - 1] + 1, before + (x[i - 1] == y[j - 1] ? 0 : 1)); before = old }
        }
        return row[y.count]
    }

    /// The one in the list that was meant: the same, the only one that begins like that, or the only one that's a letter
    /// or two away. Nil when none is, or more than one.
    static func pick(_ heard: String, _ list: [String]) -> String? {
        let h = plain(heard)
        guard !h.isEmpty else { return nil }
        if let same = list.first(where: { plain($0) == h }) { return same }
        func only(_ l: [String]) -> String? { Set(l.map(plain)).count == 1 ? l.first : nil }
        // The first name of somebody, or a word of an app's name.
        let word = list.filter { $0.split(separator: " ").contains { plain(String($0)) == h } }
        if !word.isEmpty { return only(word) }
        if h.count >= 3 { let start = list.filter { plain($0).hasPrefix(h) }; if !start.isEmpty { return only(start) } }
        let room = h.count >= 8 ? 2 : h.count >= 5 ? 1 : 0
        guard room > 0 else { return nil }
        let near = list.map { ($0, distance(h, plain($0))) }.filter { $0.1 <= room }
        guard let best = near.map(\.1).min() else { return nil }
        return only(near.filter { $0.1 == best }.map(\.0))
    }

    /// The name of an app as it was heard, among those that are there.
    static func app(_ heard: String, _ list: [String]) -> String? {
        let known = ["chrome": "Google Chrome", "word": "Microsoft Word", "excel": "Microsoft Excel", "powerpoint": "Microsoft PowerPoint", "vs code": "Visual Studio Code", "vscode": "Visual Studio Code", "system preferences": "System Settings", "settings app": "System Settings", "apple music": "Music", "imessage": "Messages"]
        if let k = known[heard], list.contains(k) { return k }
        return pick(heard, list)
    }
}
