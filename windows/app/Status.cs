using Microsoft.Win32;

namespace FaceUnlock;

/// <summary>
/// What the settings window of the notch may know about face unlock: numbers and yes or no, never a name, a picture or
/// a password. It's in the machine's part of the registry, which only Windows and administrators can write.
/// </summary>
public static class Status
{
    const string Key = @"SOFTWARE\FaceNotch\Status";

    static void Quietly(Action<RegistryKey> a)
    {
        try
        {
            using var m = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            a(m);
        }
        // It's only for showing, and must never stop a face from being saved or a PC from being unlocked.
        catch (Exception) { }
    }

    public static void Write(string sid) => Quietly(m =>
    {
        int faces = Store.LoadFaces(sid).Count, fresh = 0, kept = 0;
        if (faces > 0)
        {
            var seen = Visitors.Seen(sid);
            var all = Visitors.All(sid);
            (kept, fresh) = (all.Count, all.Count(v => v.When > seen));
        }
        using var k = m.CreateSubKey(Key + "\\" + sid);
        k.SetValue("Faces", faces);
        k.SetValue("Ready", faces > 0 && Store.HasPassword(sid) && Store.Tested(sid) ? 1 : 0);
        k.SetValue("Kept", kept);
        k.SetValue("New", fresh);
        k.SetValue("Keep", Visitors.On(sid) ? 1 : 0);
    });

    /// <summary>For everyone who has a face, as after an update.</summary>
    public static void WriteAll()
    {
        try
        {
            if (Directory.Exists(Store.DataDir))
                foreach (var f in Directory.GetFiles(Store.DataDir, "*.face")) Write(Path.GetFileNameWithoutExtension(f));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void ForgetAll() => Quietly(m => m.DeleteSubKeyTree(Key, false));
}
