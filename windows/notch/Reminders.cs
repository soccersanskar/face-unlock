using System.Globalization;
using System.Text.RegularExpressions;

namespace FaceUnlock.Notch;

/// <summary>Counts up, with rounds.</summary>
public sealed class Lapse
{
    DateTime? _since;
    TimeSpan _before;
    public List<TimeSpan> Rounds { get; } = [];
    public bool Running => _since != null;
    public bool Active => Running || _before > TimeSpan.Zero;
    public TimeSpan Time(DateTime utc) => _before + (_since is { } s && utc > s ? utc - s : TimeSpan.Zero);
    public void Start(DateTime utc) => _since ??= utc;
    public void Pause(DateTime utc) { _before = Time(utc); _since = null; }
    public void Reset() { _since = null; _before = TimeSpan.Zero; Rounds.Clear(); }
    public void Round(DateTime utc) { if (Rounds.Count < 99) Rounds.Add(Time(utc)); }
}

/// <param name="At">In UTC.</param>
/// <param name="Said">It has popped up. It stays in the list until it's ticked off.</param>
public sealed record Reminder(string Text, DateTime At, bool Said = false)
{
    public const int Most = 20;

    /// <summary>The times to choose from when none is written down.</summary>
    public static readonly string[] Choices = ["10 min", "30 min", "1 hour", "Tonight", "Tomorrow"];
    public static DateTime Chosen(int i, DateTime now) => i switch
    {
        0 => now.AddMinutes(10), 1 => now.AddMinutes(30), 2 => now.AddHours(1),
        3 => now.Hour < 19 ? now.Date.AddHours(19) : now.AddHours(2), _ => now.Date.AddDays(1).AddHours(9)
    };

    const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>Finds the time in something like "call home at 5" or "pizza in 20 minutes", and takes it out of the text.</summary>
    /// <param name="now">In local time, as is what comes back.</param>
    public static (string Text, DateTime? At) Read(string typed, DateTime now)
    {
        var text = Regex.Replace(typed.Trim(), @"^remind me (to|about|of) ", "", Loose);
        DateTime? at = null;
        if (Regex.Match(text, @"\bin (?<n>[0-9]{1,3}|an?|half an) ?(?<u>minutes?|mins?|hours?|hrs?|days?|[mhd])\b", Loose) is { Success: true } after)
        {
            var n = after.Groups["n"].Value.ToLowerInvariant() switch { "a" or "an" => 1, "half an" => 0.5, var s => double.Parse(s, CultureInfo.InvariantCulture) };
            at = char.ToLowerInvariant(after.Groups["u"].Value[0]) switch { 'm' => now.AddMinutes(n), 'h' => now.AddHours(n), _ => now.AddDays(n) };
            text = text.Remove(after.Index, after.Length);
        }
        else
        {
            int days = 0;
            bool evening = false;
            if (Regex.Match(text, @"\b(tomorrow|tonight|this evening)\b", Loose) is { Success: true } day)
            {
                if (day.Value.StartsWith("tom", StringComparison.OrdinalIgnoreCase)) days = 1; else evening = true;
                at = Chosen(days == 1 ? 4 : 3, now);
                text = text.Remove(day.Index, day.Length);
            }
            // A number alone could be anything, so it takes a word before it, a colon, or am or pm after it.
            var clock = Regex.Match(text, @"\b(?<w>at )?(?<h>[0-9]{1,2})(:(?<m>[0-5][0-9]))? ?(?<p>[ap]\.?m\b\.?)?(?![\d:])", Loose);
            while (clock.Success && !(clock.Groups["w"].Success || clock.Groups["m"].Success || clock.Groups["p"].Success)) clock = clock.NextMatch();
            if (clock.Success && int.Parse(clock.Groups["h"].Value, CultureInfo.InvariantCulture) is var h && h <= 23 && !(clock.Groups["p"].Success && h is 0 or > 12 && clock.Groups["p"].Success))
            {
                int m = clock.Groups["m"].Success ? int.Parse(clock.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
                bool half = false; // whether it could mean morning and evening
                if (clock.Groups["p"].Success) h = h % 12 + (char.ToLowerInvariant(clock.Groups["p"].Value[0]) == 'p' ? 12 : 0);
                else if (evening && h <= 12) h += 12; // twelve tonight is the end of today
                else if (days == 1 && h is > 0 and < 7) h += 12;
                else half = h is > 0 and <= 12 && days == 0 && !evening;
                var when = now.Date.AddDays(days).AddHours(h).AddMinutes(m);
                if (days == 0 && when <= now) when = half && when.AddHours(12) is var later && later > now && later.Date == now.Date ? later : when.AddDays(1).AddHours(half && h < 7 ? 12 : 0); // few people mean the night
                at = when;
                text = text.Remove(clock.Index, clock.Length);
            }
        }
        text = Regex.Replace(text, @"\s+", " ").Trim(' ', ',', '.', '-');
        if (at != null) text = Regex.Replace(text, @" (at|on|in)$", "", Loose);
        return (text == "" ? "Reminder" : char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..], at);
    }

    /// <summary>Its time in a few words.</summary>
    public string When(DateTime now)
    {
        var at = At.ToLocalTime();
        return at <= now ? "Now" : Clock(at, now);
    }

    public static string Clock(DateTime at, DateTime now)
    {
        var c = CultureInfo.CurrentCulture;
        var time = Times.Full(at);
        return at.Date == now.Date ? time : at.Date == now.Date.AddDays(1) ? "Tomorrow " + time : at.ToString("ddd ", c) + time;
    }
}
