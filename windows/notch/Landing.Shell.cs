using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace FaceUnlock.Notch;

/// <summary>
/// Does what a click on Windows' own pop-up would do. Windows lets no program press another one's pop-up, but it keeps
/// each one in a database of the person's own, with what the app is to be told, and the app can be told that the same way.
/// </summary>
static class Lander
{
    // ---- what Windows keeps ----

    [DllImport("winsqlite3.dll")] static extern int sqlite3_open_v2(byte[] file, out nint db, int flags, nint vfs);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_busy_timeout(nint db, int ms);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_prepare_v2(nint db, byte[] sql, int length, out nint statement, nint tail);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_bind_text(nint statement, int at, byte[] text, int length, nint keep);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_bind_int64(nint statement, int at, long value);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_step(nint statement);
    [DllImport("winsqlite3.dll")] static extern nint sqlite3_column_blob(nint statement, int column);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_column_bytes(nint statement, int column);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_finalize(nint statement);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_close(nint db);

    static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s + "\0");

    /// <summary>What a click on this notification would tell its app, or null if that can't be found out.</summary>
    public static Landing? Of(uint id, string app, IReadOnlyList<string> words)
    {
        nint db = 0, statement = 0;
        try
        {
            var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Notifications\wpndatabase.db");
            // Only ever read.
            if (!File.Exists(file) || sqlite3_open_v2(Utf8(file), out db, 1, 0) != 0) return null;
            sqlite3_busy_timeout(db, 500);
            const string sql = "SELECT n.Payload FROM Notification n JOIN NotificationHandler h ON n.HandlerId = h.RecordId WHERE h.PrimaryId = ?1 AND n.Type = 'toast' ORDER BY n.Id = ?2 DESC, n.ArrivalTime DESC LIMIT 20";
            if (sqlite3_prepare_v2(db, Utf8(sql), -1, out statement, 0) != 0) return null;
            sqlite3_bind_text(statement, 1, Utf8(app), -1, -1);
            sqlite3_bind_int64(statement, 2, id);
            var payloads = new List<string>();
            while (sqlite3_step(statement) == 100)
            {
                var bytes = new byte[sqlite3_column_bytes(statement, 0)];
                if (bytes.Length == 0) continue;
                Marshal.Copy(sqlite3_column_blob(statement, 0), bytes, 0, bytes.Length);
                payloads.Add(Encoding.UTF8.GetString(bytes));
            }
            return Landing.Find(app, payloads, words);
        }
        catch (Exception) { return null; } // another version of Windows may keep them elsewhere
        finally
        {
            if (statement != 0) sqlite3_finalize(statement);
            if (db != 0) sqlite3_close(db);
        }
    }

    // ---- telling the app ----

    [ComImport, Guid("53E31837-6600-4A81-9395-75CFFE746F94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IToastClick { void Activate([MarshalAs(UnmanagedType.LPWStr)] string app, [MarshalAs(UnmanagedType.LPWStr)] string launch, nint data, uint count); }

    [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IStoreApps { void ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string app, [MarshalAs(UnmanagedType.LPWStr)] string arguments, int options, out uint process); }

    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] class StoreApps { }

    [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid Set; public uint Id; }
    [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Type, A, B, C; public nint Value, More; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IProperties { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out PropKey key); [PreserveSig] int GetValue(in PropKey key, out PropVariant v); }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetPropertyStoreFromParsingName(string name, nint context, int flags, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IProperties store);
    [DllImport("ole32.dll")] static extern int CoCreateInstance(in Guid clsid, nint outer, int context, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object made);
    [DllImport("ole32.dll")] static extern int CoAllowSetForegroundWindow([MarshalAs(UnmanagedType.IUnknown)] object proxy, nint reserved);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant v);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);

    /// <summary>A detail of an app from the list of all apps, or "".</summary>
    static string Detail(string app, Guid set, uint id)
    {
        if (SHGetPropertyStoreFromParsingName(@"shell:AppsFolder\" + app, 0, 0, typeof(IProperties).GUID, out var store) != 0) return "";
        try
        {
            if (store.GetValue(new PropKey { Set = set, Id = id }, out var v) != 0) return "";
            var said = v.Type switch { 31 => Marshal.PtrToStringUni(v.Value) ?? "", 72 => Marshal.PtrToStructure<Guid>(v.Value).ToString("B"), _ => "" };
            PropVariantClear(ref v);
            return said;
        }
        finally { Marshal.ReleaseComObject(store); }
    }

    /// <summary>Who the app has said is to be called for a click: in the registry, or on its entry in the Start menu.</summary>
    static Guid? Clicker(string app)
    {
        var path = @"Software\Classes\AppUserModelId\" + app;
        using var mine = Registry.CurrentUser.OpenSubKey(path);
        using var all = Registry.LocalMachine.OpenSubKey(path);
        var said = mine?.GetValue("CustomActivator") as string ?? all?.GetValue("CustomActivator") as string ?? Detail(app, new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 26);
        return Guid.TryParse(said, out var id) ? id : null;
    }

    static bool Tell(Landing l)
    {
        if (l.Kind.Equals("protocol", StringComparison.OrdinalIgnoreCase))
        {
            if (!Landing.IsLink(l.Launch)) return false;
            Process.Start(new ProcessStartInfo(l.Launch) { UseShellExecute = true })?.Dispose();
            return true;
        }
        if (l.Launch == "") return false;
        // The click was on the notch, so it may pass the front on to the app.
        AllowSetForegroundWindow(-1);
        if (l.App.Contains('!'))
        {
            ((IStoreApps)new StoreApps()).ActivateApplication(l.App, l.Launch, 0, out _);
            return true;
        }
        // Only as a program of its own, never loaded into the notch.
        if (Clicker(l.App) is not { } id || CoCreateInstance(id, 0, 4, typeof(IToastClick).GUID, out var made) != 0) return false;
        try
        {
            CoAllowSetForegroundWindow(made, 0);
            ((IToastClick)made).Activate(l.App, l.Launch, 0, 0);
            return true;
        }
        finally { Marshal.ReleaseComObject(made); }
    }

    /// <summary>Without the app's own click, a browser can at least be shown the site.</summary>
    static bool Visit(Landing l)
    {
        if (l.Site == "") return false;
        var program = Detail(l.App, new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), 2);
        if (Path.GetFileNameWithoutExtension(program).ToLowerInvariant() is not ("chrome" or "msedge" or "brave" or "firefox" or "opera" or "vivaldi" or "shift") || !File.Exists(program)) return false;
        var start = new ProcessStartInfo(program);
        start.ArgumentList.Add(l.Site);
        Process.Start(start)?.Dispose();
        return true;
    }

    /// <summary>Lands where the notification came from, and opens the app if nothing better works. Never holds up the notch.</summary>
    public static void Go(Landing l, Action otherwise)
    {
        var thread = new Thread(() =>
        {
            bool done = false;
            try { done = Tell(l); } catch (Exception) { }
            if (!done) try { done = Visit(l); } catch (Exception) { }
            if (!done) otherwise();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }
}
