using System.Globalization;
using System.Text.RegularExpressions;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;

namespace FaceUnlock.Notch;

/// <summary>Something in the calendar, with times in UTC.</summary>
/// <param name="Link">Where to join it, or empty.</param>
public sealed record Meeting(string Title, DateTime Start, DateTime End, string Link)
{
    /// <summary>How many minutes before it the person wants to be reminded, as they chose in their calendar.</summary>
    public string Ahead { get; init; } = "";
    /// <summary>Half an hour before, whenever their calendar says, and when it starts.</summary>
    public IEnumerable<int> Before => Ahead.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).Append(Notch.Ahead.Usual).Append(0).Distinct();
    /// <summary>At most a week, and a few of them.</summary>
    public static string Minutes(IEnumerable<double> all) => string.Join(' ', all.Where(m => m is > 0 and <= 10080).Select(m => (int)Math.Round(m)).Distinct().Order().Take(5));
}

/// <summary>
/// What's coming up, from the private address that Google Calendar (and most others) has for every calendar. That
/// address can only read, and nothing has to sign in.
/// </summary>
public static partial class Agenda
{
    static readonly HttpClient Web = new() { Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = 40_000_000 };

    /// <summary>The address if it can be one, otherwise null.</summary>
    public static string? Address(string text)
    {
        text = text.Trim();
        if (text.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) text = "https" + text[6..];
        return text.Length < 2000 && Uri.TryCreate(text, UriKind.Absolute, out var u) && u.Scheme == "https" && u.AbsolutePath.Contains(".ics", StringComparison.OrdinalIgnoreCase) ? u.AbsoluteUri : null;
    }

    /// <summary>Throws when it can't get through or it isn't a calendar.</summary>
    public static async Task<IReadOnlyList<Meeting>> Read(string address, DateTime utc) => Parse(await Web.GetStringAsync(address), utc);

    /// <summary>What is going on or starts within a week. Whole days, such as birthdays, are left out.</summary>
    public static IReadOnlyList<Meeting> Parse(string text, DateTime utc)
    {
        if (!text.Contains("BEGIN:VCALENDAR")) throw new FormatException("Not a calendar.");
        var all = Ical.Net.Calendar.Load(text) ?? throw new FormatException("Not a calendar.");
        var found = new List<Meeting>();
        foreach (var o in all.GetOccurrences<CalendarEvent>(new CalDateTime(utc.AddDays(-1), "UTC")).TakeWhile(o => o.Period.StartTime.AsUtc < utc.AddDays(7)))
        {
            if (o.Source is not CalendarEvent e || !o.Period.StartTime.HasTime || string.Equals(e.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase)) continue;
            DateTime start = o.Period.StartTime.AsUtc, end = o.Period.EffectiveEndTime?.AsUtc ?? start.AddMinutes(30);
            if (end > utc) found.Add(new(string.IsNullOrWhiteSpace(e.Summary) ? "Busy" : e.Summary.Trim(), start, end, Link(e)) { Ahead = Meeting.Minutes(e.Alarms.Where(a => a.Action is not "EMAIL" && a.Trigger is { IsRelative: true, Duration: not null }).Select(a => -a.Trigger!.Duration!.Value.ToTimeSpanUnspecified().TotalMinutes)) });
        }
        return [.. found.OrderBy(m => m.Start).Take(20)];
    }

    static string Link(CalendarEvent e)
    {
        var said = e.Properties.FirstOrDefault(p => p.Name.Equals("X-GOOGLE-CONFERENCE", StringComparison.OrdinalIgnoreCase))?.Value as string;
        return RoomIn(said, e.Location, e.Url?.ToString(), e.Description);
    }

    /// <summary>The first link to a meeting in any of these.</summary>
    public static string RoomIn(params string?[] all)
    {
        foreach (var where in all)
            if (where != null && Room().Match(where) is { Success: true } m) return m.Value.Replace("&amp;", "&");
        return "";
    }

    // Only the meeting services themselves, so that a click never opens just any link someone put in an invitation.
    [GeneratedRegex(@"https://(?:meet\.google\.com|(?:[\w-]+\.)*zoom\.us|teams\.microsoft\.com|teams\.live\.com|(?:[\w-]+\.)*webex\.com|whereby\.com|meet\.jit\.si)/[^\s""'<>\\]+", RegexOptions.IgnoreCase)]
    private static partial Regex Room();

    /// <summary>"now", "in 12 min", "14:00" or "Fri 14:00".</summary>
    public static string When(Meeting m, DateTime now)
    {
        var left = m.Start - now.ToUniversalTime();
        if (left <= TimeSpan.Zero) return "now";
        if (left < TimeSpan.FromHours(1)) return $"in {Math.Ceiling(left.TotalMinutes):0} min";
        var at = m.Start.ToLocalTime();
        var time = Times.Full(at);
        return at.Date == now.Date ? time : at.Date == now.Date.AddDays(1) ? "tomorrow " + time : at.ToString("ddd ", CultureInfo.CurrentCulture) + time;
    }
}
