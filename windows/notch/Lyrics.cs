using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>One line of a song, and when it's sung.</summary>
public readonly record struct Sung(double At, string Words);

/// <summary>The words of the song that plays, from lrclib.net, a free collection that anyone can add to. Only when switched on.</summary>
public static partial class Lyrics
{
    static readonly HttpClient Web = Client();
    static HttpClient Client() { var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) }; c.DefaultRequestHeaders.UserAgent.ParseAdd("FaceUnlockNotch/" + Updates.Mine); return c; }

    /// <summary>Returns the lines with their times, or none if nobody has added them. Throws when it can't get through.</summary>
    public static async Task<IReadOnlyList<Sung>> Read(string title, string artist, double seconds, CancellationToken gone)
    {
        var (t, a) = Clean(title, artist);
        if (t == "" || a == "") return [];
        string names = $"track_name={Uri.EscapeDataString(t)}&artist_name={Uri.EscapeDataString(a)}";
        if (seconds is >= 1 and <= 3600)
        {
            using var exact = await Web.GetAsync("https://lrclib.net/api/get?" + names + "&duration=" + Math.Round(seconds).ToString(CultureInfo.InvariantCulture), gone);
            if (exact.IsSuccessStatusCode)
            {
                using var one = JsonDocument.Parse(await exact.Content.ReadAsStringAsync(gone));
                if (Timed(one.RootElement) is { Count: > 0 } lines) return lines;
            }
            else if (exact.StatusCode != HttpStatusCode.NotFound) exact.EnsureSuccessStatusCode();
        }
        return Pick(await Web.GetStringAsync("https://lrclib.net/api/search?" + names, gone), seconds);
    }

    /// <summary>The version whose length is closest. Another recording would run ahead or behind.</summary>
    public static IReadOnlyList<Sung> Pick(string json, double seconds)
    {
        using var d = JsonDocument.Parse(json);
        if (d.RootElement.ValueKind != JsonValueKind.Array) return [];
        return d.RootElement.EnumerateArray()
            .Select(r => (Lines: Timed(r), Off: seconds > 0 && r.TryGetProperty("duration", out var l) && l.ValueKind == JsonValueKind.Number ? Math.Abs(l.GetDouble() - seconds) : 0))
            .Where(x => x.Lines.Count > 0 && x.Off <= 4).OrderBy(x => x.Off).Select(x => x.Lines).FirstOrDefault() ?? [];
    }

    static IReadOnlyList<Sung> Timed(JsonElement r) => r.TryGetProperty("syncedLyrics", out var s) && s.ValueKind == JsonValueKind.String ? Parse(s.GetString()!) : [];

    public static IReadOnlyList<Sung> Parse(string lrc)
    {
        var lines = new List<Sung>();
        foreach (var raw in lrc.Split('\n'))
        {
            var times = Time().Matches(raw);
            if (times.Count == 0) continue;
            var words = Inner().Replace(raw[(times[^1].Index + times[^1].Length)..], "").Trim();
            foreach (Match m in times) lines.Add(new(int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture), words));
        }
        return [.. lines.OrderBy(l => l.At)];
    }

    /// <summary>Video sites add words to a title that no song has, and often put the artist in it.</summary>
    public static (string Title, string Artist) Clean(string title, string artist)
    {
        artist = Channel().Replace(artist, "").Trim();
        title = Extra().Replace(title, "").Trim();
        int dash = title.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0 && !After().IsMatch(title[(dash + 3)..]))
        {
            // "Artist - Title". The channel that put it online is seldom the artist.
            artist = title[..dash].Trim();
            title = title[(dash + 3)..].Trim();
        }
        return (title.Trim(' ', '"', '“', '”'), artist);
    }

    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)\]")] private static partial Regex Time();
    [GeneratedRegex(@"<\d{1,3}:\d{1,2}(?:\.\d{1,3})?>")] private static partial Regex Inner();
    [GeneratedRegex(@"\s*-\s*Topic$|VEVO$|\s+Official$", RegexOptions.IgnoreCase)] private static partial Regex Channel();
    [GeneratedRegex(@"\s*[\(\[][^\)\]]*\b(official|video|audio|lyrics?|visuali[sz]er|remaster(ed)?|hd|hq|4k|mv)\b[^\)\]]*[\)\]]", RegexOptions.IgnoreCase)] private static partial Regex Extra();
    [GeneratedRegex(@"^(\d{4}\s+)?(remaster(ed)?|live|radio edit|single version|mono|stereo)\b", RegexOptions.IgnoreCase)] private static partial Regex After();
}

public sealed partial class NotchView
{
    /// <summary>The song's lines, null while they are being looked for, empty if there are none.</summary>
    public IReadOnlyList<Sung>? Sung { get; set; }
    const double LyricsRoom = 92;
    bool Sings => Settings.Lyrics && Music != null;
    double _sings, _line;

    int LineNow
    {
        get
        {
            if (Sung is not { Count: > 0 } all || Music is not { } t) return 0;
            double at = t.Seconds(Clock.ToUniversalTime()) + 0.2; // the eye is a little slower than the ear
            int i = 0;
            while (i + 1 < all.Count && all[i + 1].At <= at) i++;
            return i;
        }
    }

    void StepLyrics(double dt)
    {
        _sings = Fade(_sings, Sings ? 1 : 0, dt, 12);
        // A jump through the song isn't scrolled past line by line.
        _line = Math.Abs(LineNow - _line) > 4 ? LineNow : Fade(_line, LineNow, dt, 9);
    }

    /// <summary>The line that is sung now in the middle, with the ones around it quieter.</summary>
    void Singing(SKCanvas g, double a)
    {
        if (a < 0.01) return;
        var area = new SKRect(L - 8, 214, R + 8, 214 + (float)LyricsRoom - 6);
        if (Sung is not { Count: > 0 } all)
        {
            var words = Sung == null ? "Looking for the lyrics" : "No synced lyrics for this one";
            Turn(g, "lyrics", words, a, area, (w, x) => Text.Draw(g, w, -Text.Width(w, 14, SKFontStyleWeight.Normal) / 2, area.MidY + 5, 14, White, x * 0.5));
            return;
        }
        g.Save();
        g.ClipRect(area);
        bool begun = Music is { } t && t.Seconds(Clock.ToUniversalTime()) + 0.2 >= all[0].At;
        for (int i = Math.Max(0, (int)_line - 2); i < Math.Min(all.Count, (int)_line + 4); i++)
        {
            double off = i - _line, near = begun ? Math.Clamp(1 - Math.Abs(off), 0, 1) : 0;
            float y = area.MidY + 5.5f + (float)off * 29;
            double seen = a * Lerp(0.34, 1, near) * Ramp(y, area.Top - 2, area.Top + 18) * Ramp(-y, -area.Bottom - 6, -area.Bottom + 12);
            var words = all[i].Words == "" ? "♪" : all[i].Words;
            // A long line gets smaller letters first, and only then an ellipsis. Its size doesn't change while it moves.
            float size = Math.Clamp(16.5f * (R - L) / Math.Max(1, Text.Width(words, 16.5f, Semi)), 12, 16.5f), wide = Math.Min(Text.Width(words, size, Semi), R - L);
            g.Save();
            float s = Lerp(0.93, 1, near);
            g.Scale(s, s, 0, y);
            Text.Draw(g, words, -wide / 2, y, size, near > 0.5 ? Accent : White, seen, Semi, R - L + 1);
            g.Restore();
        }
        g.Restore();
    }
}
