using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Something that was found: an app, a file, the answer to a sum, or the offer to ask Claude.</summary>
/// <param name="Open">What opening it means. For a sum it's the answer, which is copied.</param>
public sealed record Found(string Kind, string Name, string More, string Open, SKImage? Icon = null)
{
    public string Glyph => Kind switch { "app" => "app", "file" => "file", "sum" => "sum", _ => "spark" };
}

/// <summary>Finds apps and files by a few letters of their name.</summary>
public static class Finder
{
    /// <summary>How well a name fits what was typed. 0 is not at all.</summary>
    public static double Fit(string name, string typed)
    {
        string n = Plain(name), t = Plain(typed);
        if (t == "" || n == "") return 0;
        if (n == t) return 100;
        double shorter = 5.0 * t.Length / Math.Max(n.Length, 1);
        if (n.StartsWith(t)) return 80 + shorter;
        var words = n.Split([' ', '-', '_', '.', '(', ')'], StringSplitOptions.RemoveEmptyEntries);
        var asked = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // Every word that was typed starts a word of the name, in any order.
        if (asked.All(a => words.Any(w => w.StartsWith(a)))) return 60 + shorter;
        if (t.Length is > 1 and < 6 && string.Concat(words.Select(w => w[0])).StartsWith(t)) return 50 + shorter; // vsc for Visual Studio Code
        if (t.Length > 2 && n.Contains(t)) return 30 + shorter;
        return 0;
    }

    /// <summary>Without capitals and accents.</summary>
    static string Plain(string s) => string.Concat(s.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

    /// <param name="used">How often each has been opened from here.</param>
    public static List<Found> Best(IEnumerable<Found> all, string typed, IReadOnlyDictionary<string, int> used, int most) =>
        [.. all.Select(f => (f, Fit: Fit(f.Name, typed))).Where(x => x.Fit > 0)
            .OrderByDescending(x => x.Fit + Math.Min(18, 4 * used.GetValueOrDefault(x.f.Open))).ThenBy(x => x.f.Name.Length).ThenBy(x => x.f.Name).Take(most).Select(x => x.f)];

    /// <summary>What Windows' own search is asked for: files with words that start like these. Null if there is nothing to look for.</summary>
    public static string? Query(string typed)
    {
        // Only letters and digits go in, so nothing that was typed can change the question itself.
        var words = string.Concat(typed.Select(c => char.IsLetterOrDigit(c) ? c : ' ')).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6).ToArray();
        if (words.Length == 0 || words.Sum(w => w.Length) < 2) return null;
        return "SELECT TOP 12 System.ItemPathDisplay FROM SystemIndex WHERE scope='file:' AND CONTAINS(System.FileName, '" + string.Join(" AND ", words.Select(w => $"\"{w}*\"")) + "') ORDER BY System.DateModified DESC";
    }

    /// <summary>The answer to a sum such as 12*(3+4,5), or null if it isn't one.</summary>
    public static string? Sum(string typed)
    {
        var s = typed.Trim().TrimEnd('=').Replace('×', '*').Replace('÷', '/').Replace(" ", "");
        if (CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator == ",") s = s.Replace(',', '.'); else s = s.Replace(",", "");
        if (s.Length is < 3 or > 80 || !s.Any(char.IsDigit) || s.Skip(1).All(c => char.IsDigit(c) || c == '.') || s.Any(c => !char.IsDigit(c) && !"+-*/^().%".Contains(c))) return null;
        int at = 0;
        bool bad = false;
        double answer = Plus();
        return bad || at < s.Length || !double.IsFinite(answer) ? null : Math.Round(answer, 10).ToString("#,0.##########", CultureInfo.CurrentCulture);

        double Plus() { double x = Times(); while (at < s.Length && s[at] is '+' or '-') x = s[at++] == '+' ? x + Times() : x - Times(); return x; }
        double Times() { double x = Sign(); while (at < s.Length && s[at] is '*' or '/') x = s[at++] == '*' ? x * Sign() : x / Sign(); return x; }
        double Sign() { if (at < s.Length && s[at] == '-') { at++; return -Sign(); } return Power(); }
        double Power() { double x = One(); return at < s.Length && s[at] == '^' && at++ >= 0 ? Math.Pow(x, Sign()) : x; }
        double One()
        {
            double x = 0;
            if (at < s.Length && s[at] == '(') { at++; x = Plus(); if (at < s.Length && s[at] == ')') at++; else bad = true; }
            else
            {
                int from = at;
                while (at < s.Length && (char.IsDigit(s[at]) || s[at] == '.')) at++;
                if (!double.TryParse(s.AsSpan(from, at - from), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out x)) bad = true;
            }
            while (at < s.Length && s[at] == '%') { at++; x /= 100; }
            return x;
        }
    }

    // ---- on this PC ----

    /// <summary>Everything in the Start menu's list of apps. Run it on a thread of its own, set up for Windows' older parts.</summary>
    public static List<Found> Apps()
    {
        var found = new Dictionary<string, Found>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (Type.GetTypeFromProgID("Shell.Application") is { } type && Activator.CreateInstance(type) is { } made)
            {
                dynamic shell = made;
                dynamic? folder = shell.NameSpace("shell:AppsFolder");
                if (folder != null) foreach (dynamic item in folder.Items()) Add((string)item.Name, @"shell:AppsFolder\" + (string)item.Path);
            }
        }
        catch (Exception) { } // whatever goes wrong in there, the shortcuts below are still a list of apps
        if (found.Count < 5)
            foreach (var where in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs })
                try
                {
                    foreach (var f in Directory.EnumerateFiles(Environment.GetFolderPath(where), "*.lnk", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                        Add(Path.GetFileNameWithoutExtension(f), f);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return [.. found.Values];

        void Add(string name, string open)
        {
            // Links to websites and the ways to remove a program aren't apps.
            if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) || open.Contains("http://", StringComparison.OrdinalIgnoreCase) || open.Contains("https://", StringComparison.OrdinalIgnoreCase) || open.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) return;
            found.TryAdd(name, new("app", name, "App", open));
        }
    }

    /// <summary>Files by name, from Windows' own index. Without one, only the usual folders are looked through.</summary>
    public static List<Found> Files(string typed, CancellationToken gone)
    {
        if (Query(typed) is not { } query) return [];
        var paths = new List<string>();
        try
        {
            if (Type.GetTypeFromProgID("ADODB.Connection") is { } type && Activator.CreateInstance(type) is { } made)
            {
                dynamic db = made;
                db.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
                try { dynamic rows = db.Execute(query); while (!(bool)rows.EOF) { if (rows.Fields[0].Value is string path) paths.Add(path); rows.MoveNext(); } }
                finally { db.Close(); }
            }
        }
        catch (Exception) { }
        if (paths.Count == 0 && !gone.IsCancellationRequested) paths = Walk(typed, gone);
        return [.. paths.Where(p => !p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Select(File)];
    }

    public static Found File(string path) => new("file", Path.GetFileName(path.TrimEnd('\\', '/')), Path.GetFileName(Path.GetDirectoryName(path)) is { Length: > 0 } folder ? folder : "File", path);

    /// <summary>Windows knows where it is, so the window sets it.</summary>
    public static string? Downloads { get; set; }

    static List<string> Walk(string typed, CancellationToken gone)
    {
        var found = new List<(string Path, double Fit)>();
        var stop = DateTime.UtcNow.AddSeconds(1.5);
        foreach (var folder in new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Downloads ?? "" })
        {
            if (folder == "") continue;
            try
            {
                foreach (var p in Directory.EnumerateFileSystemEntries(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true }))
                {
                    if (gone.IsCancellationRequested || DateTime.UtcNow > stop) break;
                    if (Fit(Path.GetFileName(p), typed) is > 0 and var fit) found.Add((p, fit));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return [.. found.OrderByDescending(f => f.Fit).Take(12).Select(f => f.Path)];
    }
}
