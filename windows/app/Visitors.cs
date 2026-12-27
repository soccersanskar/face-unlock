using System.Globalization;
using System.Security.Cryptography;
using OpenCvSharp;

namespace FaceUnlock;

/// <summary>One stranger whose face didn't open the PC.</summary>
public sealed record Visitor(string Id, DateTime When);

/// <summary>
/// "Who tried to get in": one small picture for each stranger the lock screen turned down. They are encrypted, in the
/// folder that only Windows and administrators can read, and never leave this PC. Old ones go by themselves.
/// </summary>
public static class Visitors
{
    public const int Most = 24, Days = 30;
    const string Stamp = "yyyyMMdd-HHmmss-fff";

    static string Dir(string sid) => Path.Combine(Store.DataDir, sid + ".visitors");
    static string OffFile(string sid) => Path.Combine(Store.DataDir, sid + ".novisitors");
    static string SeenFile(string sid) => Path.Combine(Store.DataDir, sid + ".visitorsseen");
    static string FileOf(string sid, string id) => Path.Combine(Dir(sid), id + ".jpg");

    public static bool On(string sid) => !File.Exists(OffFile(sid));
    public static void Set(string sid, bool on) { if (on) File.Delete(OffFile(sid)); else File.WriteAllText(OffFile(sid), ""); Status.Write(sid); }

    /// <summary>Never gets in the way of unlocking, whatever goes wrong.</summary>
    public static void Save(string sid, Mat frame)
    {
        if (!On(sid)) return;
        try
        {
            using var small = new Mat();
            double scale = Math.Min(1, 640.0 / frame.Width);
            Cv2.Resize(frame, small, new Size(), scale, scale, InterpolationFlags.Area);
            Cv2.ImEncode(".jpg", small, out var jpg, new ImageEncodingParam(ImwriteFlags.JpegQuality, 85));
            Directory.CreateDirectory(Dir(sid));
            File.WriteAllBytes(FileOf(sid, DateTime.Now.ToString(Stamp, CultureInfo.InvariantCulture)), ProtectedData.Protect(jpg, null, DataProtectionScope.LocalMachine));
            Tidy(sid);
            Status.Write(sid);
            Store.Log("kept a picture of a stranger");
        }
        catch (Exception e) { Store.Log("couldn't keep the picture: " + e.GetType().Name); }
    }

    /// <summary>Newest first.</summary>
    public static List<Visitor> All(string sid)
    {
        if (!Directory.Exists(Dir(sid))) return [];
        Tidy(sid);
        return Read(sid);
    }

    static List<Visitor> Read(string sid) =>
        [.. Directory.GetFiles(Dir(sid), "*.jpg").Select(f => Path.GetFileNameWithoutExtension(f)!)
            .Select(id => DateTime.TryParseExact(id, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? new Visitor(id, t) : null)
            .OfType<Visitor>().OrderByDescending(v => v.When)];

    static void Tidy(string sid)
    {
        int n = 0;
        foreach (var v in Read(sid)) if (++n > Most || DateTime.Now - v.When > TimeSpan.FromDays(Days)) File.Delete(FileOf(sid, v.Id));
    }

    /// <summary>The JPEG itself, or null if it can't be read any more.</summary>
    public static byte[]? Picture(string sid, string id)
    {
        try { return ProtectedData.Unprotect(File.ReadAllBytes(FileOf(sid, id)), null, DataProtectionScope.LocalMachine); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { return null; }
    }

    public static void Delete(string sid, string id) { if (Directory.Exists(Dir(sid))) File.Delete(FileOf(sid, id)); Status.Write(sid); }
    public static void DeleteAll(string sid) { if (Directory.Exists(Dir(sid))) Directory.Delete(Dir(sid), true); Status.Write(sid); }
    /// <summary>With the account's other data, so that nothing about it stays behind.</summary>
    public static void Forget(string sid) { DeleteAll(sid); File.Delete(OffFile(sid)); File.Delete(SeenFile(sid)); }

    /// <summary>When the owner last looked at the list.</summary>
    public static DateTime Seen(string sid) => File.Exists(SeenFile(sid)) ? File.GetLastWriteTime(SeenFile(sid)) : DateTime.MinValue;
    public static void MarkSeen(string sid) { File.WriteAllText(SeenFile(sid), ""); Status.Write(sid); }
}
