using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace FaceUnlock;

/// <summary>
/// Everything stored lives in the "data" folder next to the program (under Program Files),
/// readable only by Windows itself and administrators, and encrypted with Windows DPAPI.
/// </summary>
public static class Store
{
    public const int MaxFails = 5;
    public static readonly string AppDir = AppContext.BaseDirectory.TrimEnd('\\');
    public static readonly string DataDir = Path.Combine(AppDir, "data");
    public static string ModelDir => Path.Combine(AppDir, "models");

    static string FaceFile(string sid) => Path.Combine(DataDir, sid + ".face");
    static string PasswordFile(string sid) => Path.Combine(DataDir, sid + ".pw");
    static string FailsFile(string sid) => Path.Combine(DataDir, sid + ".fails");
    static string TestedFile(string sid) => Path.Combine(DataDir, sid + ".tested");

    public static void Prepare()
    {
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        foreach (var who in new[] { admins, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
            acl.AddAccessRule(new FileSystemAccessRule(who, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        acl.SetOwner(admins);
        var dir = new DirectoryInfo(DataDir);
        if (!dir.Exists) dir.Create(acl); else dir.SetAccessControl(acl);
    }

    /// <summary>Notes the version that runs, and returns the one before it, or null on a first install.</summary>
    public static string? Ran(string now)
    {
        var file = Path.Combine(DataDir, "version");
        try
        {
            // Until 2.0 nothing was noted, but by then there were faces.
            var before = File.Exists(file) ? File.ReadAllText(file).Trim() : Directory.EnumerateFiles(DataDir, "*.face").Any() ? "2.0" : null;
            if (before != now) File.WriteAllText(file, now);
            return Version.TryParse(before, out _) ? before : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // Machine scope, because the lock screen runs as Windows itself and not as the user.
    static void Save(string path, byte[] plain)
    {
        var temp = path + ".new";
        File.WriteAllBytes(temp, ProtectedData.Protect(plain, null, DataProtectionScope.LocalMachine));
        File.Move(temp, path, true);
    }

    public static void SaveFace(string sid, Templates t)
    {
        File.Delete(TestedFile(sid));
        Save(FaceFile(sid), t.ToBytes());
        Status.Write(sid);
    }

    public static Templates? LoadFace(string sid)
    {
        try
        {
            var t = Templates.FromBytes(ProtectedData.Unprotect(File.ReadAllBytes(FaceFile(sid)), null, DataProtectionScope.LocalMachine));
            return t is { IsComplete: true } ? t : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or System.Text.Json.JsonException) { return null; }
    }

    public const int MaxFaces = 5;

    /// <summary>Every face that opens this account, the first one first. Empty when it isn't set up.</summary>
    public static List<Templates> LoadFaces(string sid)
    {
        if (LoadFace(sid) is not { } first) return [];
        List<Templates> all = [first, .. first.Others.Where(o => o.IsComplete)];
        first.Others = [];
        return all;
    }

    /// <summary>Saves them all. "Tested" stays as it was: that's about the first setup.</summary>
    public static void SaveFaces(string sid, IReadOnlyList<Templates> faces)
    {
        if (faces.Count == 0) throw new ArgumentException("An account needs at least one face.");
        faces[0].Others = [.. faces.Skip(1)];
        try { Save(FaceFile(sid), faces[0].ToBytes()); }
        finally { faces[0].Others = []; }
        Status.Write(sid);
    }

    public static void SavePassword(string sid, string password)
    {
        var raw = Encoding.Unicode.GetBytes(password);
        Save(PasswordFile(sid), raw);
        CryptographicOperations.ZeroMemory(raw);
        Status.Write(sid);
    }

    /// <summary>The accounts that are fully set up.</summary>
    public static IEnumerable<string> Users() => !Directory.Exists(DataDir) ? [] :
        Directory.GetFiles(DataDir, "*.pw").Select(f => Path.GetFileNameWithoutExtension(f)!).Where(sid => File.Exists(FaceFile(sid)));
    public static bool HasPassword(string sid) => File.Exists(PasswordFile(sid));
    public static bool Tested(string sid) => File.Exists(TestedFile(sid));
    public static void MarkTested(string sid) { File.WriteAllText(TestedFile(sid), ""); Status.Write(sid); }

    public static int Fails(string sid)
    {
        try { return File.Exists(FailsFile(sid)) ? int.Parse(File.ReadAllText(FailsFile(sid))) : 0; }
        catch { return MaxFails; }
    }

    public static void SetFails(string sid, int n) => File.WriteAllText(FailsFile(sid), n.ToString());

    public static void ClearAllFails()
    {
        if (Directory.Exists(DataDir))
            foreach (var f in Directory.GetFiles(DataDir, "*.fails")) File.Delete(f);
    }

    static string AppsFile(string sid) => Path.Combine(DataDir, sid + ".apps");

    public static AppLockList LoadApps(string sid)
    {
        try { return AppLockList.From(File.ReadAllBytes(AppsFile(sid))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>The data folder is for administrators only, so no ordinary program can change what is locked.</summary>
    public static void SaveApps(string sid, AppLockList list)
    {
        var temp = AppsFile(sid) + ".new";
        File.WriteAllBytes(temp, list.ToBytes());
        File.Move(temp, AppsFile(sid), true);
    }

    public static DateTime AppsChanged(string sid) => File.GetLastWriteTimeUtc(AppsFile(sid));

    /// <summary>The accounts with at least one locked app.</summary>
    public static IEnumerable<string> AppUsers() => !Directory.Exists(DataDir) ? [] :
        Directory.GetFiles(DataDir, "*.apps").Select(f => Path.GetFileNameWithoutExtension(f)!).Where(sid => LoadApps(sid).Apps.Count > 0);

    static string TryFile => Path.Combine(DataDir, "try");

    /// <summary>Notes that the person locks the PC only to try it, so it should unlock without them looking away first.</summary>
    public static void MarkTry() => File.WriteAllText(TryFile, "");
    public static bool Trying => File.Exists(TryFile) && DateTime.UtcNow - File.GetLastWriteTimeUtc(TryFile) < TimeSpan.FromSeconds(20);
    public static void EndTry() => File.Delete(TryFile);

    static string LogFile => Path.Combine(DataDir, "lock.log");
    static readonly Lock _logging = new();

    /// <summary>A short diary of the lock screen, for finding out why a try failed. The add-on writes to it too.
    /// It never holds names, passwords, pictures or which keys were pressed.</summary>
    public static void Log(string text)
    {
        try
        {
            lock (_logging)
            {
                if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 200_000) File.Delete(LogFile);
                using var f = new FileStream(LogFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                f.Write(Encoding.UTF8.GetBytes($"{DateTime.Now:MM-dd HH:mm:ss.fff} camera: {text}\r\n"));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static string ReadLog()
    {
        if (!File.Exists(LogFile)) return "";
        using var f = new FileStream(LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return new StreamReader(f).ReadToEnd();
    }

    public static void DeleteUser(string sid)
    {
        // The ".new" ones are left when a save was cut off, and hold the same password or face.
        foreach (var f in new[] { PasswordFile(sid), PasswordFile(sid) + ".new", FaceFile(sid), FaceFile(sid) + ".new", FailsFile(sid), TestedFile(sid), AppsFile(sid), AppsFile(sid) + ".new" }) File.Delete(f);
        Visitors.Forget(sid);
        Status.Write(sid);
    }

    public static void DeleteAll()
    {
        if (Directory.Exists(DataDir)) Directory.Delete(DataDir, true);
        Status.ForgetAll();
    }
}
