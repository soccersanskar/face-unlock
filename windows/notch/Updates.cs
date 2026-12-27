using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace FaceUnlock.Notch;

/// <summary>Looks on the app's GitHub page for a newer version, and gets it when the person says so.</summary>
public static class Updates
{
    /// <summary>The page, as owner/name. Set in Notch.csproj.</summary>
    public static readonly string Page = typeof(Updates).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "UpdatePage")?.Value ?? "";
    public static readonly string Mine = typeof(Updates).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0";

    /// <summary>How the app names itself to every service. The weather one wants a page where the makers can be found. It says nothing about the person.</summary>
    public static string Named => $"FaceNotch/{Mine} (+https://soccersanskar.github.io/face-unlock/)";

    public sealed record Newer(string Version, string Address, string Sum);

    static readonly HttpClient Web = Client();
    static HttpClient Client()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd(Named);
        return c;
    }

    /// <summary>Returns the newest version if it's newer than this one, else null. Throws when it can't get through.</summary>
    public static async Task<Newer?> Look()
    {
        if (Page == "") return null;
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var said = await Web.GetAsync($"https://api.github.com/repos/{Page}/releases/latest", stop.Token);
        if (said.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // nothing has been published yet
        said.EnsureSuccessStatusCode();
        return Read(await said.Content.ReadAsStringAsync(stop.Token), Mine, Page);
    }

    /// <summary>Only takes this edition's setup, from the page itself, and only when GitHub tells what its contents must add up to.</summary>
    public static Newer? Read(string json, string mine, string page)
    {
        using var d = JsonDocument.Parse(json);
        var tag = d.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v', 'V') ?? "";
        if (!Version.TryParse(tag.Contains('.') ? tag : tag + ".0", out var there) || Full(there) <= Full(Version.Parse(mine))) return null;
        foreach (var a in d.RootElement.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != Edition.Setup) continue;
            var address = a.GetProperty("browser_download_url").GetString() ?? "";
            var sum = a.TryGetProperty("digest", out var s) ? s.GetString() ?? "" : "";
            if (address.StartsWith($"https://github.com/{page}/releases/download/", StringComparison.OrdinalIgnoreCase) && sum.StartsWith("sha256:") && sum.Length == 71)
                return new(tag, address, sum[7..].ToUpperInvariant());
        }
        return null;
        static Version Full(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    /// <summary>Gets the setup, checks that it arrived whole, and starts it without a window. Windows then asks for permission. Returns whether it was given.</summary>
    public static async Task<bool> Install(Newer to, Action<double> sofar)
    {
        var folder = Path.Combine(Path.GetTempPath(), "FaceUnlock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, Edition.Setup);
        using (var from = await Web.GetAsync(to.Address, HttpCompletionOption.ResponseHeadersRead))
        {
            from.EnsureSuccessStatusCode();
            double all = from.Content.Headers.ContentLength ?? 0;
            await using var stream = await from.Content.ReadAsStreamAsync();
            await using var save = File.Create(file);
            var part = new byte[1 << 17];
            long got = 0;
            // The client's time limit ends once the download has begun, so a connection that goes quiet would wait for ever.
            using var quiet = new CancellationTokenSource(TimeSpan.FromMinutes(1));
            for (int n; (n = await stream.ReadAsync(part, quiet.Token)) > 0; quiet.CancelAfter(TimeSpan.FromMinutes(1))) { await save.WriteAsync(part.AsMemory(0, n)); got += n; if (all > 0) sofar(got / all); }
        }
        // Held open from the check until it has started, so that nothing can take its place in between.
        using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (Convert.ToHexString(await SHA256.HashDataAsync(held)) != to.Sum) { held.Close(); Directory.Delete(folder, true); throw new IOException("The update didn't arrive whole"); }
        try { using var p = Process.Start(new ProcessStartInfo(file, "/S") { UseShellExecute = true }); return true; }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { return false; } // they said no
    }

    /// <summary>Clears away what earlier updates left behind.</summary>
    /// <param name="all">Also the latest ones, as when it's uninstalled.</param>
    public static void Tidy(bool all = false)
    {
        try { foreach (var old in Directory.EnumerateDirectories(Path.GetTempPath(), "FaceUnlock-*")) if (Path.GetFileName(old).Length == 43 && (all || Directory.GetCreationTimeUtc(old) < DateTime.UtcNow.AddHours(-1))) Directory.Delete(old, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
