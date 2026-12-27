using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>One wallpaper. Only a small picture of it comes along, the full one is loaded once somebody picks it.</summary>
public sealed record Wallpaper(string Id, int Kind, string Name, string File, long Bytes, string Sum)
{
    /// <summary>What moves on it, if anything.</summary>
    public Move[] Moves { get; init; } = [];
    /// <summary>The loop that plays on the desktop, for those that are a video. The picture itself is its first frame.</summary>
    public WallVideo? Video { get; init; }
}

public sealed record WallVideo(string File, long Bytes, string Sum);

/// <summary>The pictures for the desktop. Where each is from stands in walls/SOURCES.md.</summary>
public static class Wallpapers
{
    const string Home = "https://raw.githubusercontent.com/soccersanskar/face-unlock/";
    public static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "Walls");

    static readonly Lazy<(string From, string[] Kinds, Wallpaper[] All, int[][] Of)> List = new(ReadList);
    public static string[] Kinds => List.Value.Kinds;
    public static Wallpaper[] All => List.Value.All;
    /// <summary>The places in <see cref="All"/> of the pictures of a kind.</summary>
    public static int[] Of(int kind) => (uint)kind < (uint)List.Value.Of.Length ? List.Value.Of[kind] : [];
    public static int Find(string id) => Array.FindIndex(All, w => w.Id == id);
    /// <summary>One of the section whose pictures move as soon as they're picked.</summary>
    public static bool Alive(Wallpaper w) => w.Moves.Length > 0 && (uint)w.Kind < (uint)Kinds.Length && Kinds[w.Kind] == "Live";

    static (string, string[], Wallpaper[], int[][]) ReadList()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Folder, "walls.json")));
            var root = doc.RootElement;
            string Text(JsonElement e, string name) => e.GetProperty(name).GetString() ?? "";
            string[] kinds = [.. root.GetProperty("sections").EnumerateArray().Select(e => e.GetString() ?? "")];
            var all = root.GetProperty("pictures").EnumerateArray()
                .Select(e => new Wallpaper(Text(e, "id"), Array.IndexOf(kinds, Text(e, "section")), Text(e, "name"), Text(e, "file"), e.GetProperty("bytes").GetInt64(), Text(e, "sha256")) { Moves = Move.Read(e), Video = e.TryGetProperty("video", out var v) && Plain(Text(v, "file")) ? new(Text(v, "file"), v.GetProperty("bytes").GetInt64(), Text(v, "sha256")) : null })
                .Where(w => w.Kind >= 0 && Plain(w.Id) && Plain(w.File)).ToArray();
            return (Text(root, "from"), kinds, all, [.. kinds.Select((_, k) => Enumerable.Range(0, all.Length).Where(i => all[i].Kind == k).ToArray())]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return ("", [], [], []); }
    }

    /// <summary>These names become names of files, so nothing else may be in them.</summary>
    static bool Plain(string name) => name.Length is > 0 and < 80 && name[0] != '.' && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    /// <summary>The small picture of a wallpaper.</summary>
    public static SKImage? Preview(int which, int w, int h) => Read(Path.Combine(Folder, All[which].Id + ".webp"), w, h);

    /// <summary>The small map of what flows in it, or null.</summary>
    public static SKBitmap? Map(int which)
    {
        if (!All[which].Moves.Any(m => m.Kind is "flow" or "sway" or "water")) return null;
        using var codec = SKCodec.Create(Path.Combine(Folder, All[which].Id + ".move.webp"));
        if (codec == null) return null;
        // These are numbers and no colours, so nothing may be done to them.
        var map = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        if (codec.GetPixels(map.Info, map.GetPixels()) == SKCodecResult.Success) return map;
        map.Dispose();
        return null;
    }

    /// <summary>What makes a wallpaper move at this size, or null if it can't. The still picture is one that already has that size. Takes a moment.</summary>
    public static WallMotion? Motion(int which, SKImage still, double bold = 1)
    {
        if (All[which].Moves.Length == 0) return null;
        using var map = Map(which);
        return new WallMotion(Pixels(still), All[which].Moves, map, bold);
    }

    public static SKBitmap Pixels(SKImage picture)
    {
        var all = new SKBitmap(new SKImageInfo(picture.Width, picture.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        picture.ReadPixels(all.Info, all.GetPixels(), all.RowBytes, 0, 0);
        return all;
    }

    /// <summary>The small moving picture of a video, which comes with the app.</summary>
    public static string LoopOf(int which) => Path.Combine(Folder, All[which].Id + ".loop.webp");

    /// <summary>The video of a wallpaper, loaded and checked like the picture.</summary>
    public static Task<string> FetchVideo(HttpClient web, Wallpaper wall, string folder, Action<double> sofar) =>
        Fetch(web, wall with { File = wall.Video!.File, Bytes = wall.Video.Bytes, Sum = wall.Video.Sum }, folder, sofar);

    /// <summary>The full picture as a file in this folder. It's loaded only if it isn't there yet, and used only if it arrived whole.</summary>
    public static async Task<string> Fetch(HttpClient web, Wallpaper wall, string folder, Action<double> sofar)
    {
        var file = Path.Combine(folder, wall.File);
        if (File.Exists(file) && Whole(await File.ReadAllBytesAsync(file), wall)) return file;
        var from = List.Value.From;
        if (!from.StartsWith(Home, StringComparison.Ordinal) || wall.Bytes is <= 0 or > 30_000_000) throw new IOException("There is no address for it");
        using var over = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        using var answer = await web.GetAsync(from + wall.File, HttpCompletionOption.ResponseHeadersRead, over.Token);
        answer.EnsureSuccessStatusCode();
        await using var stream = await answer.Content.ReadAsStreamAsync(over.Token);
        var all = new byte[wall.Bytes];
        int got = 0;
        for (int n; got < all.Length && (n = await stream.ReadAsync(all.AsMemory(got, Math.Min(1 << 16, all.Length - got)), over.Token)) > 0;) sofar((double)(got += n) / all.Length);
        if (got < all.Length || await stream.ReadAsync(new byte[1], over.Token) > 0 || !Whole(all, wall)) throw new IOException("The picture didn't arrive whole");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(file + ".new", all);
        File.Move(file + ".new", file, true);
        return file;
    }

    static bool Whole(byte[] all, Wallpaper wall) => all.LongLength == wall.Bytes && Convert.ToHexString(SHA256.HashData(all)).Equals(wall.Sum, StringComparison.OrdinalIgnoreCase);

    /// <summary>A picture as it is, only made smaller when it's wider than this.</summary>
    public static SKImage? ReadWhole(string file, int most)
    {
        using var codec = SKCodec.Create(file);
        if (codec == null) return null;
        int w = Math.Min(codec.Info.Width, most);
        return Read(file, w, Math.Max(1, (int)((long)codec.Info.Height * w / codec.Info.Width)));
    }

    /// <summary>The picture as chosen: darker, blurred, with more or less color. A copy also when nothing is changed.</summary>
    public static SKImage Adjusted(SKImage picture, int dim, int blur, int vivid)
    {
        using var on = SKSurface.Create(new SKImageInfo(picture.Width, picture.Height));
        float s = vivid / 100f, k = 1 - dim / 100f, r = 0.2126f * (1 - s), g = 0.7152f * (1 - s), b = 0.0722f * (1 - s);
        using var color = SKColorFilter.CreateColorMatrix([(r + s) * k, g * k, b * k, 0, 0, r * k, (g + s) * k, b * k, 0, 0, r * k, g * k, (b + s) * k, 0, 0, 0, 0, 0, 1, 0]);
        float sigma = blur * picture.Width / 1920f;
        using var soft = sigma > 0 ? SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp) : null;
        using var paint = new SKPaint { ColorFilter = color, ImageFilter = soft };
        on.Canvas.DrawImage(picture, 0, 0, paint);
        return on.Snapshot();
    }

    /// <summary>A picture, cut and scaled to fill this size. Null if it can't be read. Takes a moment, so not for the window's thread.</summary>
    public static SKImage? Read(string file, int w, int h)
    {
        using var codec = SKCodec.Create(file);
        if (codec == null) return null;
        // A small one is read small right away, which takes far less memory.
        var full = codec.Info;
        var near = codec.GetScaledDimensions(Math.Clamp(1.5f * Math.Max((float)w / full.Width, (float)h / full.Height), 0.05f, 1));
        using var all = new SKBitmap(new SKImageInfo(near.Width, near.Height, SKColorType.Bgra8888, SKAlphaType.Opaque, SKColorSpace.CreateSrgb()));
        if (codec.GetPixels(all.Info, all.GetPixels()) != SKCodecResult.Success) return null;
        all.SetImmutable();
        using var picture = SKImage.FromBitmap(all);
        using var s = SKSurface.Create(new SKImageInfo(w, h));
        float scale = Math.Max((float)w / near.Width, (float)h / near.Height), pw = w / scale, ph = h / scale;
        s.Canvas.DrawImage(picture, SKRect.Create((near.Width - pw) / 2, (near.Height - ph) / 2, pw, ph), new SKRect(0, 0, w, h), scale < 0.999f ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : new SKSamplingOptions(SKCubicResampler.CatmullRom));
        return s.Snapshot();
    }
}
