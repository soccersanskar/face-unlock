using System.Globalization;
using System.Text.RegularExpressions;

namespace FaceUnlock.Notch;

/// <summary>Everything that can be asked for by voice.</summary>
public enum Verb
{
    // music and sound
    Play, Pause, Next, Previous, WhatPlays, ShuffleOn, ShuffleOff,
    VolumeUp, VolumeDown, VolumeSet, Mute, Unmute, BrightnessUp, BrightnessDown, BrightnessSet,
    // the notch
    OpenNotch, CloseNotch, OpenSettings, OpenPage, Help, Cancel,
    // calendar, weather, clipboard
    Today, Tomorrow, NextEvent, Join, Weather, WeatherTomorrow, Rain, CopyAgo,
    // timer and writing
    TimerSet, TimerStart, TimerStop, TimerPause, TimerResume, TimerLeft, WatchStart, WatchStop, WatchReset, Remind, Note, Search,
    // switches
    WifiOn, WifiOff, BluetoothOn, BluetoothOff, Dark, Light, FocusOn, FocusOff, AirplaneOn, AirplaneOff, AwakeOn, AwakeOff, MicMute, MicUnmute, NightLight,
    // actions
    Screenshot, Record, StopRecord, CopyText, PickColor, Lock, Sleep, OpenApp, WindowsSettings, ShowDesktop, Time, Date, Battery,
    // Discord
    Call, Message, OpenDiscord, DiscordMute, DiscordUnmute, Deafen, Undeafen, Leave,
    /// <summary>Shut down, restart and the like are not done by voice.</summary>
    Refused
}

/// <param name="Text">A name, a page, or what to write.</param>
/// <param name="Number">A volume, seconds for a timer, or how many copies ago.</param>
public sealed record Command(Verb Verb, string Text = "", int Number = 0);

/// <summary>
/// Text in, command out. It knows nothing about microphones or Windows, so the tests can try any phrasing. The whole
/// sentence has to fit: what only contains a command somewhere is not one. When in doubt it is nothing.
/// </summary>
public static partial class Phrases
{
    // ---- tidying what was heard ----

    static readonly string[] Units = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    static readonly string[] Tens = ["twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    /// <summary>"twenty five" becomes 25. The rest stays as it was written.</summary>
    public static string Numbers(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var made = new List<string>();
        for (int i = 0; i < words.Count; i++)
        {
            var w = words[i].ToLowerInvariant();
            var parts = w.Split('-');
            int ten = Array.IndexOf(Tens, parts[0]);
            if (ten >= 0)
            {
                int n = (ten + 2) * 10;
                if (parts.Length == 2 && Array.IndexOf(Units, parts[1]) is > 0 and < 10 and var tail) n += tail;
                else if (parts.Length == 1 && i + 1 < words.Count && Array.IndexOf(Units, words[i + 1].ToLowerInvariant()) is > 0 and < 10 and var u) { n += u; i++; }
                made.Add(n.ToString(CultureInfo.InvariantCulture));
            }
            else if (w == "hundred")
            {
                if (made.Count > 0 && made[^1] is "a" or "A" or "1") made[^1] = "100"; else made.Add("100");
            }
            // "the next one" and "the one before" stay words.
            else if (Array.IndexOf(Units, w) is >= 0 and var unit && (unit != 1 || Counts(i + 1 < words.Count ? words[i + 1].ToLowerInvariant() : "", made.Count > 0 ? made[^1].ToLowerInvariant() : ""))) made.Add(unit.ToString(CultureInfo.InvariantCulture));
            else made.Add(words[i]);
        }
        return string.Join(' ', made);
    }

    static bool Counts(string next, string before) => next is "hundred" or "and" or "percent" || next.StartsWith("hour") || next.StartsWith("minute") || next.StartsWith("second") || next is "copy" or "copies" || before is "volume" or "brightness" or "to" or "at" or "for";

    [GeneratedRegex(@"[^\p{L}\p{Nd}' ]+")] private static partial Regex Marks_();
    [GeneratedRegex(@"^(?:(?:hey|hi|ok|okay|um+|uh+|so|and|now|notch|computer|please|can you|could you|would you|will you|i want to|i want you to|i'd like to|i would like to|go ahead and) )+")] private static partial Regex Before_();
    [GeneratedRegex(@"(?: (?:please|for me|right now|now|thanks|thank you))+$")] private static partial Regex After_();

    public static string Tidy(string heard)
    {
        var s = heard.Replace('’', '\'').ToLowerInvariant().Replace("%", " percent ").Replace("a.m.", "am").Replace("p.m.", "pm");
        s = string.Join(' ', Marks_().Replace(s, " ").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        s = Numbers(s);
        s = Regex.Replace(s, @"\bwi fi\b", "wifi");
        s = Regex.Replace(s, @"\bblue tooth\b", "bluetooth");
        s = Regex.Replace(s, @"\bscreen shot\b", "screenshot");
        s = Before_().Replace(s, "");
        s = After_().Replace(s, "");
        return s.Trim(' ', '\'');
    }

    // ---- matching ----

    static bool Is(string s, string pattern, out Match m)
    {
        m = Regex.Match(s, "^(?:" + pattern + ")$", RegexOptions.CultureInvariant);
        return m.Success;
    }
    static bool Is(string s, string pattern) => Is(s, pattern, out _);

    /// <summary>Whether it asks to switch this on, off, or neither.</summary>
    static bool? Switched(string s, string thing)
    {
        var t = "(?:(?:the|my) )?(?:" + thing + ")";
        if (Is(s, $"(?:turn|switch|put) on {t}|(?:turn|switch|put) {t}(?: back)? on|{t} on|(?:enable|start|activate) {t}")) return true;
        if (Is(s, $"(?:turn|switch|shut) off {t}|(?:turn|switch|shut) {t} off|{t} off|(?:disable|stop|deactivate|end) {t}")) return false;
        return null;
    }

    const string The = "(?:(?:the|my) )?";

    /// <summary>The command in what was heard, or null if it isn't clearly one.</summary>
    /// <param name="people">Names from the settings, for calls and messages.</param>
    public static Command? Match(string heard, IReadOnlyList<string>? people = null)
    {
        var s = Tidy(heard);
        if (s == "" || s.Length > 200) return null;
        return Writing(heard) ?? Sounds(s) ?? Notching(s) ?? Asking(s) ?? Copying(s) ?? Timing(s) ?? Switching(s) ?? Discording(s, people ?? []) ?? Doing_(s);
    }

    /// <summary>Reminders, notes and searches keep their words as they were said.</summary>
    static Command? Writing(string heard)
    {
        var s = Numbers(heard.Replace('’', '\'').Trim().TrimEnd('.', '!', '?'));
        const RegexOptions loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        var start = @"^(?:(?:hey|ok|okay|please|can you|could you)[ ,]+)*";
        if (Regex.Match(s, start + @"remind me (?<t>(?:to|about|in|at|tomorrow|tonight)\b.+)$", loose) is { Success: true } r)
        {
            var text = Regex.Replace(r.Groups["t"].Value, @"^(?:to|about) ", "", loose);
            return text.Trim().Length > 1 ? new(Verb.Remind, text.Trim()) : null;
        }
        if (Regex.Match(s, start + @"(?:(?:take|make) a note(?: that| to|:)?|note down|write down|add to (?:my )?notes?)[ ,:]+(?<t>.+)$", loose) is { Success: true } n) return new(Verb.Note, n.Groups["t"].Value.Trim());
        if (Regex.Match(s, start + @"(?:search(?: for)?|look up|google) (?<t>.+)$", loose) is { Success: true } q) return new(Verb.Search, q.Groups["t"].Value.Trim());
        return null;
    }

    static Command? Sounds(string s)
    {
        const string what = "(?:(?:the|my|this|some) )?(?:music|song|video|track|playback)";
        if (Is(s, $"(?:play|resume|unpause|continue)(?: {what})?|(?:start|resume) playing|start {The}music|put (?:on )?(?:some )?music(?: on)?")) return new(Verb.Play);
        if (Is(s, $"pause(?: (?:it|{what}))?|stop {what}|stop playing")) return new(Verb.Pause);
        if (Is(s, "(?:next|skip)(?: (?:this|the))?(?: (?:song|track|video|one))?|play (?:the )?next(?: (?:song|track|video|one))?|skip to the next (?:song|track|video)")) return new(Verb.Next);
        if (Is(s, "previous(?: (?:song|track|video|one))?|last (?:song|track|video)|(?:play )?(?:the )?(?:previous|last) (?:song|track|video)|go back (?:a|1) (?:song|track)|go back to the (?:previous|last) (?:song|track)")) return new(Verb.Previous);
        if (Is(s, "what(?:'s|s| is)? playing|what song is (?:this|that|playing)|what(?:'s| is) (?:this|that) song|who(?: is|'s)? sing(?:s|ing) this|who sings (?:this|that) song")) return new(Verb.WhatPlays);
        if (Switched(s, "shuffle(?: mode)?") is { } shuffle) return new(shuffle ? Verb.ShuffleOn : Verb.ShuffleOff);
        if (Is(s, "shuffle(?: (?:the )?(?:music|songs))?")) return new(Verb.ShuffleOn);

        // Discord and the microphone have their own "mute".
        if (Is(s, "mute(?: (?:(?:the|my) )?(?:sound|volume|music|pc|computer|speakers|audio))?|turn off the sound|turn the sound off|sound off|be quiet|silence")) return new(Verb.Mute);
        if (Is(s, "unmute(?: (?:(?:the|my) )?(?:sound|volume|music|pc|computer|speakers|audio))?|turn (?:the )?sound (?:back )?on|turn on the sound|sound on")) return new(Verb.Unmute);
        const string vol = "(?:(?:the|my) )?(?:volume|sound)";
        if (Is(s, $"(?:set |change |put |turn )?{vol} (?:to |at )?(?<n>\\d{{1,3}})(?: percent)?", out var m) && Percent(m) is { } level) return new(Verb.VolumeSet, Number: level);
        if (Is(s, "(?:max|maximum|full) volume|(?:turn )?(?:the )?volume (?:all the way up|to (?:the )?max)")) return new(Verb.VolumeSet, Number: 100);
        if (Is(s, "half volume|(?:set )?(?:the )?volume (?:to )?half")) return new(Verb.VolumeSet, Number: 50);
        if (Is(s, $"{vol} up|turn (?:it|{vol}|the music) up|turn up (?:{vol}|the music)|(?:make it )?louder|(?:increase|raise) {vol}")) return new(Verb.VolumeUp);
        if (Is(s, $"{vol} down|turn (?:it|{vol}|the music) down|turn down (?:{vol}|the music)|(?:make it )?(?:quieter|softer)|(?:decrease|lower|reduce) {vol}")) return new(Verb.VolumeDown);

        const string light = "(?:(?:the|my) )?(?:screen )?brightness";
        if (Is(s, $"(?:set |change |put |turn )?{light} (?:to |at )?(?<n>\\d{{1,3}})(?: percent)?", out m) && Percent(m) is { } bright) return new(Verb.BrightnessSet, Number: bright);
        if (Is(s, "(?:max|maximum|full) brightness")) return new(Verb.BrightnessSet, Number: 100);
        if (Is(s, $"{light} up|turn (?:{light}|the screen) up|turn up {light}|(?:increase|raise) {light}|(?:make (?:it|the screen) )?brighter")) return new(Verb.BrightnessUp);
        if (Is(s, $"{light} down|turn (?:{light}|the screen) down|turn down {light}|(?:decrease|lower|reduce) {light}|(?:make (?:it|the screen) )?(?:dimmer|darker)|dim (?:the |my )?screen")) return new(Verb.BrightnessDown);
        return null;
    }

    static int? Percent(Match m) => int.TryParse(m.Groups["n"].Value, out int n) && n <= 100 ? n : null;

    static Command? Notching(string s)
    {
        if (Is(s, "(?:open|show) (?:the )?notch")) return new(Verb.OpenNotch);
        if (Is(s, "(?:close|hide|shut) (?:the )?notch|close")) return new(Verb.CloseNotch);
        if (Is(s, "never ?mind|cancel|stop listening|forget it|nothing")) return new(Verb.Cancel);
        if (Is(s, "what can i say|what can you do|help|(?:show )?(?:the )?voice commands")) return new(Verb.Help);
        const string open = "(?:open|show|go to)(?: me)? (?:(?:the|my) )?";
        if (Is(s, "(?:open|show) (?:the )?windows settings")) return new(Verb.WindowsSettings);
        if (Is(s, open + "(?:notch )?settings|open the settings (?:of|for) (?:the )?notch")) return new(Verb.OpenSettings);
        if (Is(s, open + "(?:notch )?(?<p>widgets?|wallpapers?|look|dock|voice(?: commands?)?|notifications?|general|desktop clock) settings", out var m))
        {
            var p = m.Groups["p"].Value;
            return new(Verb.OpenSettings, p.StartsWith("widget") ? "Widgets" : p.StartsWith("wall") ? "Wallpaper" : p.StartsWith("voice") ? "Voice commands" : p.StartsWith("notif") ? "Notifications"
                : p == "look" ? "Look" : p == "dock" ? "Dock" : p == "general" ? "General" : "Desktop clock");
        }
        if (Is(s, open + "(?<p>wallpapers?|widgets?|desktop widgets)(?: page)?", out m)) return new(Verb.OpenSettings, m.Groups["p"].Value.Contains("wall") ? "Wallpaper" : "Widgets");
        if (Is(s, open + "(?<p>home|music|calendar|weather|timers?|reminders|controls|quick controls|files|file shelf|shelf|clipboard(?: history)?|copy bar|copied things|notes?|search|tools|mirror|calculator|volume mixer|mixer|speed test|voice notes|snippets|discord (?:page|controls))(?: page| tab)?", out m))
        {
            var p = m.Groups["p"].Value;
            return new(Verb.OpenPage, p.StartsWith("timer") || p == "reminders" ? "timer" : p.EndsWith("controls") && !p.StartsWith("discord") ? "controls" : p.Contains("shelf") || p == "files" ? "files"
                : p.StartsWith("clipboard") || p.StartsWith("cop") ? "copy" : p.StartsWith("note") ? "note" : p.EndsWith("mixer") ? "mixer" : p.StartsWith("discord") ? "discord" : p);
        }
        return null;
    }

    static Command? Asking(string s)
    {
        const string whats = "(?:what's|whats|what is)";
        const string day = "(?<d> (?:for )?(?:today|tomorrow))?";
        if (Is(s, $"(?:{whats} on (?:(?:my|the) )?(?:calendar|schedule|agenda)|{whats} (?:on )?my (?:calendar|schedule|agenda)|(?:show|read)(?: me)? my (?:schedule|agenda)){day}", out var m)
            || Is(s, $"(?:what do i have(?: on)?|do i have (?:anything|any (?:meetings|events))|(?:any )?(?:meetings|events)|{whats} (?:happening|on)|what are my (?:meetings|events)){"(?<d> (?:for )?(?:today|tomorrow))"}", out m)
            || Is(s, $"(?:what's|whats|what is) (?<d>today|tomorrow) (?:on my calendar|looking like)", out m))
            return new(m.Groups["d"].Value.EndsWith("tomorrow") ? Verb.Tomorrow : Verb.Today);
        if (Is(s, $"{whats} next(?: on my (?:calendar|schedule))?|(?:{whats}|when's|when is) my next (?:meeting|event|appointment|call)|next (?:meeting|event)")) return new(Verb.NextEvent);
        if (Is(s, "join (?:(?:the|my) )?(?:next )?meeting")) return new(Verb.Join);
        if (Is(s, $"(?:{whats}|how's|how is) (?:the )?weather(?: (?:like|going to be))? tomorrow|(?:the )?weather (?:for )?tomorrow|tomorrow's weather")) return new(Verb.WeatherTomorrow);
        if (Is(s, $"(?:(?:{whats}|how's|how is|show me|tell me) )?(?:the )?weather(?: like)?(?: (?:today|outside))?|{whats} (?:the temperature|it like outside)(?: outside)?|how (?:hot|cold|warm) is it(?: outside)?")) return new(Verb.Weather);
        if (Is(s, "(?:is it|will it) (?:going to )?rain(?:ing)?(?: (?:today|soon|later))?|(?:is it going to|is it gonna) rain(?: today)?|do i need an umbrella(?: today)?")) return new(Verb.Rain);
        if (Is(s, $"what time is it|{whats} the time|tell me the time")) return new(Verb.Time);
        if (Is(s, $"{whats} (?:the|today's) date|{whats} the date today|what day is (?:it|today)|what is today")) return new(Verb.Date);
        if (Is(s, $"(?:{whats} )?(?:(?:my|the) )?battery(?: level| percentage| status| at)?|how much battery(?: (?:do i have|is there|is))?(?: left)?|how(?:'s| is) (?:my|the) battery")) return new(Verb.Battery);
        return null;
    }

    static readonly Dictionary<string, int> Ordinals = new() { ["second"] = 2, ["2nd"] = 2, ["third"] = 3, ["3rd"] = 3, ["fourth"] = 4, ["4th"] = 4, ["fifth"] = 5, ["5th"] = 5 };

    static Command? Copying(string s)
    {
        if (Is(s, "copy (?:the )?text (?:from|off|on) (?:the |my )?screen|copy screen text|(?:grab|read) (?:the )?text (?:from|off) (?:the |my )?screen")) return new(Verb.CopyText);
        const string thing = "(?:(?:the )?(?:thing|one|item|text) (?:that )?|what )";
        // "2" is often heard as "to" or "too".
        if (Is(s, $"copy {thing}?i(?: had)? copied (?<n>\\d{{1,2}}|to|too) (?:copies|copy|things|items|times) (?:ago|back)", out var m))
        {
            int n = m.Groups["n"].Value is "to" or "too" ? 2 : int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            return n is >= 1 and <= 10 ? new(Verb.CopyAgo, Number: n) : null;
        }
        if (Is(s, $"copy (?:the )?(?<o>second|third|fourth|fifth|2nd|3rd|4th|5th) (?:to )?last(?: (?:thing|one|item|copy))?(?: (?:that )?i copied)?", out m)) return new(Verb.CopyAgo, Number: Ordinals[m.Groups["o"].Value]);
        if (Is(s, $"copy {thing}?i (?:just |last )?copied(?: last| just now)?|copy (?:the )?last (?:thing|one|item|copy)(?: (?:that )?i copied)?|copy (?:that|the last thing) again")) return new(Verb.CopyAgo, Number: 1);
        if (Is(s, $"copy (?:the )?(?:previous (?:thing|one|item|copy)(?: (?:that )?i copied)?|(?:thing|one) before (?:that|this)(?: one)?)|copy {thing}?i copied before (?:that|this)")) return new(Verb.CopyAgo, Number: 2);
        if (Is(s, "what did i copy")) return new(Verb.OpenPage, "copy");
        return null;
    }

    /// <summary>"5 minutes", "an hour and a half", "90 seconds" in seconds, or null.</summary>
    public static int? Span_(string s)
    {
        if (Is(s, "half (?:an|a) hour|half hour")) return 1800;
        if (Is(s, "(?:a )?quarter (?:of an )?hour")) return 900;
        if (Is(s, "half (?:a )?minute")) return 30;
        if (Is(s, @"(?<n>\d{1,3}|a|an) and a half (?<u>minute|hour)s?", out var m) || Is(s, @"(?<n>\d{1,3}|a|an) (?<u>minute|hour)s? and a half", out m))
        {
            int unit = m.Groups["u"].Value == "hour" ? 3600 : 60;
            return Count(m.Groups["n"].Value) * unit + unit / 2;
        }
        if (!Is(s, @"(?:(?<h>\d{1,2}|a|an) hours?)?(?:(?: and)? ?(?<m>\d{1,3}|a|an) minutes?)?(?:(?: and)? ?(?<s>\d{1,3}) seconds?)?", out m)) return null;
        int all = (m.Groups["h"].Success ? Count(m.Groups["h"].Value) * 3600 : 0) + (m.Groups["m"].Success ? Count(m.Groups["m"].Value) * 60 : 0) + (m.Groups["s"].Success ? Count(m.Groups["s"].Value) : 0);
        return all > 0 ? all : null;
        static int Count(string n) => n is "a" or "an" ? 1 : int.Parse(n, CultureInfo.InvariantCulture);
    }

    /// <summary>The longest timer there is, as on its page.</summary>
    public const int LongestTimer = 180 * 60;

    static Command? Timing(string s)
    {
        const string start = "(?:(?:set|start|create|make|put on) )?(?:(?:a|an|the) )?";
        if (Is(s, start + "timer (?:for |of )?(?<d>.+)", out var m) || Is(s, start + "(?<d>.+?) timer", out m) || Is(s, "time (?<d>.+ (?:minutes?|hours?|seconds?))", out m))
            if (Span_(m.Groups["d"].Value) is { } seconds) return seconds is >= 5 and <= LongestTimer ? new(Verb.TimerSet, Number: seconds) : null;
        if (Is(s, $"(?:start|begin) {The}timer")) return new(Verb.TimerStart);
        if (Is(s, $"(?:stop|cancel|end|reset|clear|delete|turn off) {The}timer")) return new(Verb.TimerStop);
        if (Is(s, $"pause {The}timer")) return new(Verb.TimerPause);
        if (Is(s, $"(?:resume|continue|unpause) {The}timer")) return new(Verb.TimerResume);
        if (Is(s, "how (?:much time|long)(?: is)?(?: there)? left(?: on (?:the|my) timer)?|how(?:'s| is) (?:the|my) timer(?: doing)?|time left on (?:the|my) timer")) return new(Verb.TimerLeft);
        if (Is(s, $"(?:start|begin|resume) (?:a |{The})?stop ?watch")) return new(Verb.WatchStart);
        if (Is(s, $"(?:stop|pause) {The}stop ?watch")) return new(Verb.WatchStop);
        if (Is(s, $"(?:reset|clear) {The}stop ?watch")) return new(Verb.WatchReset);
        return null;
    }

    static Command? Switching(string s)
    {
        static Command On(bool on, Verb yes, Verb no) => new(on ? yes : no);
        if (Switched(s, "wifi") is { } wifi) return On(wifi, Verb.WifiOn, Verb.WifiOff);
        if (Switched(s, "bluetooth") is { } blue) return On(blue, Verb.BluetoothOn, Verb.BluetoothOff);
        if (Switched(s, "dark (?:mode|theme)") is { } dark) return On(dark, Verb.Dark, Verb.Light);
        if (Switched(s, "light (?:mode|theme)") is { } pale) return On(pale, Verb.Light, Verb.Dark);
        if (Is(s, "(?:(?:go|switch|change) to )?dark (?:mode|theme)")) return new(Verb.Dark);
        if (Is(s, "(?:(?:go|switch|change) to )?light (?:mode|theme)")) return new(Verb.Light);
        const string focus = "focus(?: mode)?|do not disturb(?: mode)?";
        if (Switched(s, focus) is { } f) return On(f, Verb.FocusOn, Verb.FocusOff);
        if (Is(s, focus + "|don't disturb(?: me)?|do not disturb me")) return new(Verb.FocusOn);
        const string plane = "(?:airplane|aeroplane|air plane|flight) mode";
        if (Switched(s, plane) is { } air) return On(air, Verb.AirplaneOn, Verb.AirplaneOff);
        if (Is(s, plane)) return new(Verb.AirplaneOn);
        if (Switched(s, "(?:keep|stay) awake(?: mode)?") is { } awake) return On(awake, Verb.AwakeOn, Verb.AwakeOff);
        if (Is(s, "(?:keep|stay) awake|keep (?:(?:the|my) )?(?:pc|computer|laptop|screen) (?:awake|on)|don't (?:go to )?sleep|don't let (?:it|the (?:pc|computer|screen)) sleep")) return new(Verb.AwakeOn);
        if (Is(s, "(?:you can sleep again|let (?:it|(?:the|my) (?:pc|computer|laptop|screen)) sleep(?: again)?)")) return new(Verb.AwakeOff);
        const string night = "night ?(?:light|mode|shift)";
        if (Switched(s, night) != null || Is(s, night)) return new(Verb.NightLight);
        const string mic = "(?:(?:the|my) )?(?:mic|microphone)";
        if (Is(s, $"mute {mic}|mute me|turn (?:off {mic}|{mic} off)|{mic} off")) return new(Verb.MicMute);
        if (Is(s, $"unmute {mic}|unmute me|turn (?:on {mic}|{mic} on)|{mic} on")) return new(Verb.MicUnmute);
        return null;
    }

    static readonly HashSet<string> NoName = ["me", "it", "him", "her", "them", "that", "this", "these", "those", "a", "an", "the", "us", "you", "someone", "somebody", "back", "off", "on", "up", "down"];

    static Command? Discording(string s, IReadOnlyList<string> people)
    {
        if (Is(s, "open (?:up )?discord|start discord|launch discord|show discord")) return new(Verb.OpenDiscord);
        if (Is(s, "mute (?:me |myself )?(?:on |in )?discord|discord mute|mute me on discord")) return new(Verb.DiscordMute);
        if (Is(s, "unmute (?:me |myself )?(?:on |in )?discord|discord unmute")) return new(Verb.DiscordUnmute);
        if (Is(s, "deafen(?: (?:me|myself))?(?: (?:on |in )?discord)?|deafen discord|discord deafen")) return new(Verb.Deafen);
        if (Is(s, "un ?deafen(?: (?:me|myself))?(?: (?:on |in )?discord)?|un ?deafen discord|discord un ?deafen")) return new(Verb.Undeafen);
        if (Is(s, "(?:leave|end|disconnect from) (?:the )?(?:discord )?(?:call|voice chat|voice channel|voice)|hang up(?: (?:the call|discord|on discord))?")) return new(Verb.Leave);
        if (Is(s, "(?:start|make)(?: a)? discord (?:voice )?call|discord call|call (?:someone|somebody) on discord")) return new(Verb.Call);

        if (Is(s, "(?:start|make|begin)(?: a)?(?: discord)?(?: voice| video)? call (?:with|to) (?<who>.+?)(?: (?:on|in) discord)?", out var m)
            || Is(s, "discord call (?:with )?(?<who>.+)", out m) || Is(s, "(?:call|ring|phone) (?<who>.+?)(?: (?:on|in) discord)?", out m))
            return Named(Verb.Call, m.Groups["who"].Value, people);
        if (Is(s, "(?:message|dm|d m|text) (?<who>.+?)(?: (?:on|in) discord)?", out m)
            || Is(s, "send(?: a)? (?:message|dm|d m|text) to (?<who>.+?)(?: (?:on|in) discord)?", out m)
            || Is(s, "open (?:(?:the|my) )?(?:chat|dm|d m|messages?|conversation) with (?<who>.+?)(?: (?:on|in) discord)?", out m)
            || Is(s, "open (?<who>.+?)'s (?:chat|dm|d m|messages)", out m))
            return Named(Verb.Message, m.Groups["who"].Value, people);
        return null;
    }

    static Command? Named(Verb verb, string who, IReadOnlyList<string> people)
    {
        if (Person(who, people) is { } known) return new(verb, known);
        if (who.StartsWith("my ")) who = who[3..];
        var words = who.Split(' ');
        // "call it a day" and the like are not names, and nobody has a sentence for a name.
        if (words.Length > 3 || NoName.Contains(words[0]) || who.All(c => char.IsDigit(c) || c == ' ')) return null;
        return new(verb, string.Join(' ', words.Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w)));
    }

    /// <summary>Which of the listed people was meant: the name, its first word, or one that is a letter or two off.</summary>
    public static string? Person(string heard, IReadOnlyList<string> people)
    {
        var h = heard.Trim().ToLowerInvariant();
        if (h == "") return null;
        string? Only(Func<string, bool> fits) => people.Where(p => fits(p.Trim().ToLowerInvariant())).Distinct().Take(2).ToList() is [var one] ? one : null;
        return Only(p => p == h) ?? Only(p => p.Split(' ')[0] == h) ?? Only(p => h.Length >= 4 && Apart(p.Split(' ')[0], h) <= (h.Length >= 7 ? 2 : 1));
    }

    static int Apart(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int before = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++) (row[j], before) = (Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), before + (a[i - 1] == b[j - 1] ? 0 : 1)), row[j]);
        }
        return row[b.Length];
    }

    static Command? Doing_(string s)
    {
        if (Is(s, "(?:shut ?down|restart|reboot|sign out|log ?out|log off|power off|turn off)(?: (?:(?:the|my|this) )?(?:pc|computer|laptop|windows|machine))?|(?:shut|turn) (?:(?:the|my|this) )?(?:pc|computer|laptop) (?:down|off)|sign me out|log me out|empty (?:the )?(?:recycle bin|trash|bin)")) return new(Verb.Refused);
        if (Is(s, "(?:(?:take|grab|capture) (?:a )?)?screenshot")) return new(Verb.Screenshot);
        if (Is(s, "(?:start )?record(?:ing)? (?:(?:the|my) )?screen|start (?:a )?(?:screen )?recording")) return new(Verb.Record);
        if (Is(s, "(?:stop|end) (?:the )?(?:screen )?recording|stop recording (?:the )?screen")) return new(Verb.StopRecord);
        if (Is(s, "pick (?:a )?colou?r|(?:open )?(?:the )?colou?r picker")) return new(Verb.PickColor);
        if (Is(s, "lock(?: (?:(?:the|my|this) )?(?:computer|pc|screen|laptop))?")) return new(Verb.Lock);
        if (Is(s, "go to sleep|sleep(?: mode)?|sleep (?:(?:the|my) )?(?:pc|computer|laptop)|put (?:(?:the|my|this) )?(?:pc|computer|laptop) (?:to sleep|in(?:to)? sleep(?: mode)?)")) return new(Verb.Sleep);
        if (Is(s, "(?:show|go to) (?:(?:the|my) )?desktop|minimi[sz]e (?:everything|all(?: (?:the|my))?(?: windows)?)")) return new(Verb.ShowDesktop);
        if (Is(s, "(?:open|launch|start|run) (?:(?:the|my) )?(?<a>.+?)(?: app)?", out var m))
        {
            var app = m.Groups["a"].Value;
            var words = app.Split(' ');
            return words.Length <= 4 && !NoName.Contains(words[0]) ? new(Verb.OpenApp, app) : null;
        }
        return null;
    }

    // ---- how sure ----

    /// <summary>What would be a nuisance if it was misheard needs the recognizer to be surer.</summary>
    public static double Needed(Verb v) => v is Verb.Lock or Verb.Sleep or Verb.WifiOff or Verb.BluetoothOff or Verb.AirplaneOn ? 0.6 : v is Verb.Call or Verb.Message ? 0.35 : 0.2;

    // ---- what there is to say ----

    /// <summary>For the settings: what to say, by subject. A test says each of them.</summary>
    public static readonly (string Title, string[] Say)[] Help_ =
    [
        ("Music", ["Play my music", "Pause the music", "Next song", "Previous song", "What's playing", "Shuffle on"]),
        ("Sound and screen", ["Volume up", "Set volume to 30", "Mute", "Unmute", "Brightness down", "Set brightness to 70"]),
        ("The notch", ["Open notch", "Close notch", "Open settings", "Open weather", "Open widget settings", "Open wallpapers"]),
        ("Calendar and weather", ["What's on my calendar today", "What's on my calendar tomorrow", "What's next", "Join the meeting", "What's the weather", "Will it rain"]),
        ("Copied things", ["Copy the thing I just copied", "Copy what I copied 2 copies ago", "Copy text from the screen"]),
        ("Timer and notes", ["Set a timer for 5 minutes", "Stop the timer", "How long is left", "Start the stopwatch", "Remind me to call mom at 5", "Take a note buy milk"]),
        ("Switches", ["Turn off Wi-Fi", "Turn on Bluetooth", "Dark mode", "Turn on focus mode", "Turn on airplane mode", "Keep awake", "Mute my mic"]),
        ("Actions", ["Take a screenshot", "Record the screen", "Lock the computer", "Go to sleep", "Open Spotify", "Show desktop", "What time is it", "Battery level", "Search for invoices"]),
        ("Discord", ["Call Jonathan", "Message Jonathan", "Mute Discord", "Deafen", "Leave the call"]),
    ];

    /// <summary>Whole sentences that the recognizer listens for in particular. It hears these far better than free speech.</summary>
    public static IEnumerable<string> Listened()
    {
        foreach (var (_, say) in Help_)
            foreach (var one in say)
                if (!one.StartsWith("Remind") && !one.StartsWith("Take a note") && !one.StartsWith("Search") && !one.StartsWith("Call ") && !one.StartsWith("Message ") && one != "Open Spotify") yield return one;
        foreach (var one in new[]
        {
            "play", "resume", "resume my music", "pause", "stop the music", "next", "skip", "previous", "what song is this", "shuffle off",
            "volume down", "turn it up", "turn it down", "louder", "quieter", "max volume", "half volume", "brightness up", "brighter", "dimmer",
            "close the notch", "open the notch", "open notch settings", "open home", "open music", "open calendar", "open the timer", "open controls", "open widgets", "open files", "open clipboard", "open notes", "open search", "open tools", "open mirror", "open calculator", "open voice settings",
            "what's on my calendar", "what do i have today", "what's my next meeting", "what's the weather tomorrow", "do i need an umbrella",
            "copy the last thing", "copy the previous one", "copy what i copied 3 copies ago", "copy what i copied 4 copies ago", "copy what i copied 5 copies ago",
            "cancel the timer", "pause the timer", "resume the timer", "start the timer", "stop the stopwatch", "reset the stopwatch",
            "turn on wifi", "turn off bluetooth", "turn on dark mode", "turn on light mode", "light mode", "turn off focus mode", "turn on do not disturb", "turn off do not disturb", "turn off airplane mode", "turn off keep awake", "unmute my mic", "turn on night light",
            "stop recording", "pick a color", "lock the screen", "lock my pc", "put the computer to sleep", "what's the date", "how much battery do i have",
            "open discord", "unmute discord", "undeafen", "hang up", "start a discord call", "open windows settings", "what can i say", "never mind", "cancel", "shut down", "restart"
        }) yield return one;
    }
}

/// <summary>The last few texts that were copied, the newest first. Only in memory.</summary>
public sealed class Lately
{
    public const int Most = 10;
    readonly List<string> _all = [];
    public IReadOnlyList<string> All => _all;
    public void Add(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        _all.Remove(text);
        _all.Insert(0, text);
        if (_all.Count > Most) _all.RemoveAt(Most);
    }
    public void Clear() => _all.Clear();
}
