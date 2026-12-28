using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What the dock works out by itself, without asking Windows.</summary>
public static partial class DockApps
{
    [GeneratedRegex(@"[A-Za-z0-9.\-]{3,}_[a-z0-9]{13}![A-Za-z0-9.\-_]+")] private static partial Regex Packaged();
    [GeneratedRegex(@"[^\\/:*?""<>|\x00-\x1f]{1,120}\.lnk", RegexOptions.IgnoreCase)] private static partial Regex Shortcut();

    /// <summary>
    /// The order of Windows' taskbar, from what Explorer keeps about it: names of shortcuts, and apps from the Store. Windows
    /// doesn't say how that is written, so only names are looked for. Whatever isn't found is simply not in the list.
    /// </summary>
    public static List<string> Kept(byte[] raw, IEnumerable<string>? shortcuts = null)
    {
        var found = new List<(int At, string Name)>();
        // The bytes before a name can read as letters too, and then the pattern takes them along. So the shortcuts that
        // are there are looked for by their names, the longest first, as one name can end another.
        var left = new[] { Encoding.Unicode.GetString(raw), Encoding.Unicode.GetString(raw.AsSpan(Math.Min(1, raw.Length))) };
        foreach (var name in (shortcuts ?? []).OrderByDescending(n => n.Length))
        {
            int first = int.MaxValue;
            for (int from = 0; from < 2; from++)
                for (int at; (at = left[from].IndexOf(name, StringComparison.OrdinalIgnoreCase)) >= 0;)
                {
                    first = Math.Min(first, at * 2 + from);
                    left[from] = left[from].Remove(at, name.Length).Insert(at, new string('\0', name.Length));
                }
            if (first < int.MaxValue) found.Add((first, name));
        }
        // Two bytes for each letter, from an even or an odd place.
        for (int from = 0; from < 2; from++)
        {
            var words = Encoding.Unicode.GetString(raw.AsSpan(Math.Min(from, raw.Length)));
            foreach (Match m in Packaged().Matches(words)) found.Add((m.Index * 2 + from, m.Value));
            foreach (Match m in Shortcut().Matches(words)) found.Add((m.Index * 2 + from, m.Value));
        }
        var names = new List<string>();
        foreach (var (_, name) in found.OrderBy(f => f.At)) if (!names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
        return names;
    }

    /// <summary>The shortcuts that are there, in the order of the taskbar and with the Store's apps between them. Those it doesn't know come last.</summary>
    public static List<string> InOrder(IEnumerable<string> files, List<string> kept)
    {
        var left = files.Order(StringComparer.OrdinalIgnoreCase).ToList();
        var all = new List<string>();
        foreach (var name in kept)
            if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                int i = left.FindIndex(f => f[(f.LastIndexOfAny(['\\', '/']) + 1)..].Equals(name, StringComparison.OrdinalIgnoreCase));
                if (i < 0) continue;
                all.Add(left[i]);
                left.RemoveAt(i);
            }
            else all.Add(name);
        all.AddRange(left);
        return all;
    }

    /// <summary>Older programs have small icons in the middle of nothing. They are cut out, so that all look equally large.</summary>
    public static SKImage Trimmed(SKImage icon)
    {
        using var map = SKBitmap.FromImage(icon);
        int left = map.Width, top = map.Height, right = -1, bottom = -1;
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                if (map.GetPixel(x, y).Alpha > 24) (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
        int side = Math.Max(right - left, bottom - top) + 1;
        // Windows also puts a small icon into a large picture with a thin frame around it, and at the smaller sizes that icon
        // fills half of it or more. The frame is told by what it is: drawn all along the four sides, with nothing just inside.
        if (right >= 0 && side >= map.Width * 0.8 && Framed(map, left, top, right, bottom) is { } inside)
        {
            (left, top, right, bottom) = inside;
            side = Math.Max(right - left, bottom - top) + 1;
        }
        if (right < 0 || side >= map.Width * 0.8) return icon;
        // Square, and with a little air around it.
        int whole = Math.Min(map.Width, side + side / 10), x0 = Math.Clamp((left + right + 1 - whole) / 2, 0, map.Width - whole), y0 = Math.Clamp((top + bottom + 1 - whole) / 2, 0, map.Height - whole);
        return icon.Subset(new SKRectI(x0, y0, x0 + whole, y0 + whole)) ?? icon;
    }

    /// <summary>Where the icon is inside a thin frame. Null if there is no such frame, as for a ring or a filled card.</summary>
    static (int Left, int Top, int Right, int Bottom)? Framed(SKBitmap map, int left, int top, int right, int bottom)
    {
        bool Drawn(int x, int y) => map.GetPixel(x, y).Alpha > 24;
        int wide = right - left + 1, high = bottom - top + 1;
        // All four sides, apart from the corners, which may be round.
        int round = wide / 10, across = 0, down = 0;
        for (int x = left + round; x <= right - round; x++) if (Drawn(x, top) && Drawn(x, bottom)) across++;
        for (int y = top + round; y <= bottom - round; y++) if (Drawn(left, y) && Drawn(right, y)) down++;
        if (across < (wide - 2 * round) * 0.95 || down < (high - 2 * round) * 0.95) return null;
        bool Empty(int d)
        {
            for (int x = left + d; x <= right - d; x++) if (Drawn(x, top + d) || Drawn(x, bottom - d)) return false;
            for (int y = top + d; y <= bottom - d; y++) if (Drawn(left + d, y) || Drawn(right - d, y)) return false;
            return true;
        }
        int thin = Math.Max(2, map.Width / 24) + 2, from = 1;
        while (from <= thin && !Empty(from)) from++;
        if (from > thin) return null;
        for (int d = from + 1; d < from + Math.Max(3, map.Width / 16); d++) if (!Empty(d)) return null;
        int l = map.Width, t = map.Height, r = -1, b = -1;
        for (int y = top + from; y <= bottom - from; y++)
            for (int x = left + from; x <= right - from; x++)
                if (Drawn(x, y)) (l, r, t, b) = (Math.Min(l, x), Math.Max(r, x), Math.Min(t, y), Math.Max(b, y));
        return r < 0 || Math.Max(r - l, b - t) + 1 < 8 ? null : (l, t, r, b);
    }
}
