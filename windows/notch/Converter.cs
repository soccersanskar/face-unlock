using System.IO.Compression;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What can be done with files that are dropped on the notch. The originals always stay as they are.</summary>
public static class Converter
{
    static readonly string[] Pictures = [".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif"];
    public static bool IsPicture(string path) => Pictures.Contains(Path.GetExtension(path).ToLowerInvariant());
    static bool IsJpeg(string path) => Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg";
    public const int LongestSide = 2048;

    /// <summary>What there is to choose from for these files.</summary>
    public static IReadOnlyList<DropChoice> Choices(IReadOnlyList<string> paths, bool tools)
    {
        var all = new List<DropChoice> { new(DropDo.Keep, "shelf", "Keep here") };
        if (!tools || paths.Count == 0) return all;
        if (!(paths.Count == 1 && Path.GetExtension(paths[0]).Equals(".zip", StringComparison.OrdinalIgnoreCase))) all.Add(new(DropDo.Zip, "zip", "Zip"));
        if (paths.All(IsPicture)) { all.Add(new(DropDo.Shrink, "shrink", "Shrink")); all.Add(new(DropDo.Convert, "swap", paths.All(IsJpeg) ? "To PNG" : "To JPG")); }
        return all;
    }

    /// <summary>Returns what was made, and a few words about it. Throws an IOException with words for the person when it can't.</summary>
    public static (List<string> Made, string Words) Run(DropDo what, IReadOnlyList<string> paths, string spare)
    {
        if (what == DropDo.Zip)
        {
            var name = paths.Count > 1 ? "Files" : Directory.Exists(paths[0]) ? Path.GetFileName(paths[0].TrimEnd('\\', '/')) : Path.GetFileNameWithoutExtension(paths[0]);
            return ([Write(paths[0], spare, name, ".zip", to => Zip(paths, to))], paths.Count == 1 ? "Zipped" : $"{paths.Count} things zipped");
        }
        var made = new List<string>();
        long before = 0, after = 0;
        bool png = what == DropDo.Convert && paths.All(IsJpeg);
        foreach (var path in paths)
        {
            using var picture = Load(path);
            var name = Path.GetFileNameWithoutExtension(path);
            if (what == DropDo.Convert)
            {
                if (!png && IsJpeg(path)) continue; // already is one
                made.Add(Write(path, spare, name, png ? ".png" : ".jpg", to => Save(picture, to, png ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 92)));
                continue;
            }
            double scale = Math.Min(1, LongestSide / (double)Math.Max(picture.Width, picture.Height));
            using var small = scale == 1 ? null : picture.Resize(new SKImageInfo((int)Math.Round(picture.Width * scale), (int)Math.Round(picture.Height * scale)), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            // See-through parts would turn black in a JPG.
            bool clear = HasHoles(small ?? picture);
            var file = Write(path, spare, name + " (smaller)", clear ? ".png" : ".jpg", to => Save(small ?? picture, to, clear ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 80));
            long was = new FileInfo(path).Length, now = new FileInfo(file).Length;
            if (now >= was * 0.95) { File.Delete(file); continue; }
            (before, after) = (before + was, after + now);
            made.Add(file);
        }
        if (made.Count == 0) throw new IOException(what == DropDo.Shrink ? "Already as small as it gets" : "Nothing to convert");
        return (made, what == DropDo.Convert ? png ? "Now a PNG" : "Now a JPG" : $"{100 - 100.0 * after / before:0}% smaller, now {Size(after)}");
    }

    public static string Size(long bytes) => bytes >= 1 << 20 ? $"{bytes / 1048576.0:0.#} MB" : $"{Math.Max(1, bytes >> 10)} KB";

    /// <summary>Writes next to the original, or in the spare folder where that isn't allowed. Never over anything.</summary>
    static string Write(string original, string spare, string name, string ending, Action<string> write)
    {
        foreach (var folder in new[] { Path.GetDirectoryName(original.TrimEnd('\\', '/')) ?? spare, spare })
        {
            if (folder == "" || !Directory.Exists(folder)) continue;
            var to = Path.Combine(folder, name + ending);
            for (int i = 2; File.Exists(to) || Directory.Exists(to); i++) to = Path.Combine(folder, $"{name} {i}{ending}");
            try { write(to); return to; }
            catch (UnauthorizedAccessException) when (folder != spare) { Drop(to); }
            catch { Drop(to); throw; }
        }
        throw new IOException("There is nowhere to save it");
        static void Drop(string to) { try { File.Delete(to); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    public static void Zip(IReadOnlyList<string> paths, string to)
    {
        using var zip = new ZipArchive(new FileStream(to, FileMode.CreateNew), ZipArchiveMode.Create);
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Links to other folders are left out, because they can lead round in circles.
        var every = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var path in paths)
        {
            var name = Path.GetFileName(path.TrimEnd('\\', '/'));
            if (!Directory.Exists(path)) { Add(path, name); continue; }
            foreach (var f in Directory.EnumerateFiles(path, "*", every)) if (f != to) Add(f, name + "/" + Path.GetRelativePath(path, f).Replace('\\', '/'));
        }
        void Add(string file, string name)
        {
            var free = name;
            for (int i = 2; !taken.Add(free); i++) free = Path.ChangeExtension(name, null) + " " + i + Path.GetExtension(name);
            zip.CreateEntryFromFile(file, free, CompressionLevel.Optimal);
        }
    }

    /// <summary>Reads a picture the right way up, the way phones mark it.</summary>
    static SKBitmap Load(string path)
    {
        using var codec = SKCodec.Create(path) ?? throw new IOException("Can't read this picture");
        if ((long)codec.Info.Width * codec.Info.Height > 150_000_000) throw new IOException("This picture is too large");
        var plain = SKBitmap.Decode(codec, new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul)) ?? throw new IOException("Can't read this picture");
        var o = codec.EncodedOrigin;
        if (o == SKEncodedOrigin.TopLeft) return plain;
        using (plain)
        {
            int w = plain.Width, h = plain.Height;
            bool side = o is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
            var turned = new SKBitmap(side ? h : w, side ? w : h);
            using var g = new SKCanvas(turned);
            g.SetMatrix(o switch
            {
                SKEncodedOrigin.TopRight => new(-1, 0, w, 0, 1, 0, 0, 0, 1),
                SKEncodedOrigin.BottomRight => new(-1, 0, w, 0, -1, h, 0, 0, 1),
                SKEncodedOrigin.BottomLeft => new(1, 0, 0, 0, -1, h, 0, 0, 1),
                SKEncodedOrigin.LeftTop => new(0, 1, 0, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightTop => new(0, -1, h, 1, 0, 0, 0, 0, 1),
                SKEncodedOrigin.RightBottom => new(0, -1, h, -1, 0, w, 0, 0, 1),
                _ => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1)
            });
            g.DrawBitmap(plain, 0, 0);
            return turned;
        }
    }

    static bool HasHoles(SKBitmap b)
    {
        var bytes = b.GetPixelSpan();
        for (int i = 3; i < bytes.Length; i += 4) if (bytes[i] < 250) return true;
        return false;
    }

    static void Save(SKBitmap picture, string to, SKEncodedImageFormat how, int quality)
    {
        SKBitmap? flat = null;
        if (how == SKEncodedImageFormat.Jpeg && HasHoles(picture))
        {
            flat = new SKBitmap(picture.Width, picture.Height);
            using var g = new SKCanvas(flat);
            g.Clear(SKColors.White);
            g.DrawBitmap(picture, 0, 0);
        }
        using (flat)
        {
            using var file = new FileStream(to, FileMode.CreateNew);
            if (!(flat ?? picture).Encode(file, how, quality)) throw new IOException("Can't save this picture");
        }
    }
}

public enum DropDo { Keep, Zip, Shrink, Convert }
public sealed record DropChoice(DropDo What, string Icon, string Name);
