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
        // Windows also puts a small icon into a large picture with a thin frame around it. The frame isn't part of the icon.
        if (right >= 0 && side >= map.Width * 0.8)
        {
            int rim = map.Width / 8, l = map.Width, t = map.Height, r = -1, b = -1;
            for (int y = rim; y < map.Height - rim; y++)
                for (int x = rim; x < map.Width - rim; x++)
                    if (map.GetPixel(x, y).Alpha > 24) (l, r, t, b) = (Math.Min(l, x), Math.Max(r, x), Math.Min(t, y), Math.Max(b, y));
            // Only when what is inside is small: a large icon drawn as a ring stays as it is.
            int inner = Math.Max(r - l, b - t) + 1;
            if (r >= 0 && inner >= 8 && inner <= map.Width * 2 / 5) (left, right, top, bottom, side) = (l, r, t, b, inner);
        }
        if (right < 0 || side >= map.Width * 0.8) return icon;
        // Square, and with a little air around it.
        int whole = Math.Min(map.Width, side + side / 10), x0 = Math.Clamp((left + right + 1 - whole) / 2, 0, map.Width - whole), y0 = Math.Clamp((top + bottom + 1 - whole) / 2, 0, map.Height - whole);
        return icon.Subset(new SKRectI(x0, y0, x0 + whole, y0 + whole)) ?? icon;
    }
}
