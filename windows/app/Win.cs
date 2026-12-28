using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace FaceUnlock;

/// <summary>Accounts, sign-in checks and turning the lock screen add-on on and off.</summary>
public static class Win
{
    public const string ProviderId = "{7B0C6A52-3F0E-4C0B-9C55-6E2B5D0F8A41}";
    const string ProviderKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\" + ProviderId;
    const string ClassKey = @"SOFTWARE\Classes\CLSID\" + ProviderId;
    const string OwnKey = @"SOFTWARE\FaceUnlock";
    const string TaskName = "FaceUnlock reset after sign-in";

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int info, out IntPtr buffer, out int bytes);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool LogonUserW(string user, string? domain, string password, int type, int provider, out IntPtr token);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInputInfo info);
    [StructLayout(LayoutKind.Sequential)]
    struct LastInputInfo { public uint Size, Tick; }

    /// <summary>How long the sign-in screen has been up. It may start this program only once someone presses a key.</summary>
    public static double SecondsLocked()
    {
        int here = Process.GetCurrentProcess().SessionId;
        double longest = 0;
        foreach (var p in Process.GetProcessesByName("LogonUI"))
            using (p)
                try { if (p.SessionId == here) longest = Math.Max(longest, (DateTime.Now - p.StartTime).TotalSeconds); }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
        return longest;
    }

    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus s);
    [StructLayout(LayoutKind.Sequential)]
    struct PowerStatus { public byte Ac, Flag, Percent, Saver; public int Left, Full; }
    public static bool OnBattery => GetSystemPowerStatus(out var s) && s.Ac == 0;

    /// <summary>True when the PC is locked, false when nobody is signed in to this session.</summary>
    public static bool SomeoneIsSignedIn()
    {
        using var me = Process.GetCurrentProcess();
        var shells = Process.GetProcessesByName("explorer");
        try { return shells.Any(p => p.SessionId == me.SessionId); }
        finally { foreach (var p in shells) p.Dispose(); }
    }

    /// <summary>
    /// True when the PC was switched on in the last few minutes and nobody has signed in since. After signing
    /// out it's false, or the person who just left would be signed straight back in.
    /// </summary>
    public static bool JustStarted()
    {
        try
        {
            var started = DateTime.UtcNow.AddMilliseconds(-Environment.TickCount64);
            // Windows' fast startup keeps counting from the previous start, but it notes every start in its log.
            if (DateTime.UtcNow - started > TimeSpan.FromMinutes(5) && LastStartNoted() is { } noted) started = noted;
            using var m = Machine;
            using var k = m.OpenSubKey(OwnKey);
            var signedIn = k?.GetValue("SignedIn") is long t ? DateTime.FromFileTimeUtc(t) : DateTime.MinValue;
            return DateTime.UtcNow - started < TimeSpan.FromMinutes(5) && signedIn < started;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FormatException) { return false; }
    }

    static DateTime? LastStartNoted()
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wevtutil.exe"))
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
        foreach (var a in new[] { "qe", "System", "/q:*[System[Provider[@Name='Microsoft-Windows-Kernel-Boot'] and EventID=27]]", "/c:1", "/rd:true", "/f:xml" })
            info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        var read = p.StandardOutput.ReadToEndAsync();
        if (!read.Wait(2000)) { p.Kill(); return null; }
        var m = System.Text.RegularExpressions.Regex.Match(read.Result, "SystemTime=['\"]([^'\"]+)");
        return m.Success ? DateTime.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal) : null;
    }

    /// <summary>Whether this person switched "Animation effects" off in Windows. Right after a start Windows hasn't loaded their settings yet, and then it's no.</summary>
    public static bool Calm(string sid)
    {
        try
        {
            using var users = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64);
            using var k = users.OpenSubKey(sid + @"\Control Panel\Desktop");
            return k?.GetValue("UserPreferencesMask") is byte[] { Length: > 4 } mask && (mask[4] & 2) == 0; // SPI_GETCLIENTAREAANIMATION
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    /// <summary>Notes when a face was last recognised at the lock screen, for the notch. Never gets in the way of unlocking.</summary>
    public static void NoteFace()
    {
        try
        {
            using var m = Machine;
            using var k = m.CreateSubKey(OwnKey);
            k.SetValue("LastFace", DateTime.UtcNow.ToFileTimeUtc(), RegistryValueKind.QWord);
        }
        catch (Exception e) { Store.Log("couldn't note the time: " + e.Message); }
    }

    const string ClockKey = @"SOFTWARE\Policies\Microsoft\Windows\Personalization";

    /// <summary>Windows' own "Do not display the lock screen" setting. Only ever undone if it was set here.</summary>
    public static bool SkipClock
    {
        get { using var m = Machine; using var k = m.OpenSubKey(ClockKey); return k?.GetValue("NoLockScreen") is 1; }
        set
        {
            using var m = Machine;
            using var own = m.CreateSubKey(OwnKey);
            if (value)
            {
                if (SkipClock) return;
                using var k = m.CreateSubKey(ClockKey);
                k.SetValue("NoLockScreen", 1);
                own.SetValue("SkipClock", 1);
            }
            else if (own.GetValue("SkipClock") is 1)
            {
                using var k = m.OpenSubKey(ClockKey, true);
                k?.DeleteValue("NoLockScreen", false);
                own.DeleteValue("SkipClock", false);
            }
        }
    }

    /// <summary>Seconds since a key or the mouse was used.</summary>
    public static double SecondsSinceInput()
    {
        var i = new LastInputInfo { Size = 8 };
        return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.Tick) / 1000.0 : double.MaxValue;
    }

    public sealed record Account(string Sid, string Name);

    static string Query(int session, int info)
    {
        if (!WTSQuerySessionInformationW(IntPtr.Zero, session, info, out var p, out _)) return "";
        try { return Marshal.PtrToStringUni(p) ?? ""; } finally { WTSFreeMemory(p); }
    }

    static Account? SessionAccount(int session)
    {
        string user = Query(session, 5), domain = Query(session, 7);
        if (user == "") return null;
        var name = domain == "" ? user : domain + "\\" + user;
        try { return new(((SecurityIdentifier)new NTAccount(name).Translate(typeof(SecurityIdentifier))).Value, name); }
        catch (Exception e) when (e is IdentityNotMappedException or SystemException) { return null; }
    }

    /// <summary>The person at the desktop, even when a different administrator approved this app.</summary>
    public static Account? CurrentUser() => SessionAccount(Process.GetCurrentProcess().SessionId);

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    static extern int NetUserGetInfo(string? server, string user, int level, out IntPtr buffer);
    [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr p);
    [StructLayout(LayoutKind.Sequential)]
    struct UserInfo24 { public int IsInternet; public int Flags; public IntPtr Provider; public IntPtr Name; public IntPtr Sid; }

    /// <summary>The email of the Microsoft account this Windows account signs in with, or null for a local one.</summary>
    public static string? MicrosoftEmail(Account a)
    {
        if (NetUserGetInfo(null, a.Name.Split('\\')[^1], 24, out var p) != 0) return null;
        try
        {
            var info = Marshal.PtrToStructure<UserInfo24>(p);
            return info.IsInternet != 0 && Marshal.PtrToStringUni(info.Name) is { Length: > 0 } mail ? mail : null;
        }
        finally { NetApiBufferFree(p); }
    }

    /// <summary>The Windows setting that only allows Hello (PIN, face, fingerprint) for Microsoft accounts.</summary>
    static bool OnlyHelloAllowed
    {
        get
        {
            using var m = Machine;
            using var k = m.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device");
            return k?.GetValue("DevicePasswordLessBuildVersion") is int and not 0;
        }
    }

    /// <summary>Returns null when Windows accepts the password, otherwise what went wrong.</summary>
    public static string? CheckPassword(Account a, string password)
    {
        var parts = a.Name.Split('\\', 2);
        var mail = MicrosoftEmail(a);
        var (user, domain) = mail != null ? (mail, "MicrosoftAccount") : (parts[^1], parts.Length == 2 ? parts[0] : ".");
        if (LogonUserW(user, domain, password, 2, 0, out var token)) { CloseHandle(token); return null; }
        int error = Marshal.GetLastWin32Error();
        if (error != 1326) return new Win32Exception(error).Message;
        if (mail == null) return "Windows didn't accept that password. Check Caps Lock and try again.";
        return OnlyHelloAllowed
            ? "Not accepted. If it's right, open Settings > Accounts > Sign-in options, turn off \"only allow Windows Hello sign-in\", and try again."
            : "Not accepted. It's the password you use at outlook.com or account.microsoft.com. Check that you're online too.";
    }

    static RegistryKey Machine => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

    public static bool IsOn
    {
        get { using var m = Machine; using var k = m.OpenSubKey(ProviderKey); return k != null; }
    }

    public static void TurnOn()
    {
        var dll = Path.Combine(Store.AppDir, "FaceUnlockProvider.dll");
        if (!File.Exists(dll)) throw new FileNotFoundException("The lock screen add-on is missing. Reinstall the app.", dll);
        CreateResetTask();
        using var m = Machine;
        using (var k = m.CreateSubKey(OwnKey)) k.DeleteValue("Loads", false);
        using (var k = m.CreateSubKey(ClassKey + @"\InprocServer32"))
        {
            k.SetValue("", dll);
            k.SetValue("ThreadingModel", "Apartment");
        }
        using (var k = m.CreateSubKey(ProviderKey)) k.SetValue("", "FaceNotch");
        PreferFace();
    }

    public static void TurnOff()
    {
        SkipClock = false;
        using (var m = Machine)
        {
            m.DeleteSubKeyTree(ProviderKey, false);
            m.DeleteSubKeyTree(ClassKey, false);
            m.DeleteSubKeyTree(OwnKey, false);
        }
        ForgetFace();
        Schtasks("/delete", "/tn", TaskName, "/f");
    }

    const string LogonKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI";

    /// <summary>Makes the sign-in screen open on the face option next time. Windows notes the option that was used
    /// last, which after a PIN sign-in would be the PIN.</summary>
    static void PreferFace()
    {
        using var m = Machine;
        using var k = m.OpenSubKey(LogonKey, true);
        k?.SetValue("LastLoggedOnProvider", ProviderId);
        using var users = m.OpenSubKey(LogonKey + @"\UserTile", true);
        if (users == null) return;
        foreach (var sid in Store.Users()) users.SetValue(sid, ProviderId);
    }

    /// <summary>Face unlock may already be on from an earlier version.</summary>
    public static void AfterUpdate() { CleanUpAfter16(); if (IsOn) PreferFace(); }

    /// <summary>Version 1.6 could lock the PC when its owner left. Removes that setting and its log, if they're there.</summary>
    static void CleanUpAfter16()
    {
        static void Quietly(Action a)
        {
            try { a(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
        static void DeleteLog(string folder) => Quietly(() => File.Delete(Path.Combine(folder, "FaceUnlockGuard.log")));

        Quietly(() => { using var m = Machine; using var k = m.OpenSubKey(OwnKey, true); k?.DeleteValue("LockWhenAway", false); });
        DeleteLog(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        // Another administrator may have approved the update, so look in the folders of the people who use it too.
        Quietly(() =>
        {
            using var m = Machine;
            foreach (var sid in Store.Users())
            {
                using var k = m.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid);
                if (k?.GetValue("ProfileImagePath") is string home) DeleteLog(Path.Combine(home, "AppData", "Local"));
            }
        });
    }

    static void ForgetFace()
    {
        using var m = Machine;
        foreach (var path in new[] { LogonKey, LogonKey + @"\UserTile" })
        {
            using var k = m.OpenSubKey(path, true);
            if (k == null) continue;
            foreach (var name in k.GetValueNames())
                if (k.GetValue(name) is string v && v.Equals(ProviderId, StringComparison.OrdinalIgnoreCase)) k.DeleteValue(name, false);
        }
    }

    /// <summary>Runs after any successful sign-in: allows face unlock again and clears the crash guard.</summary>
    public static void AfterSignIn()
    {
        Store.ClearAllFails();
        using (var m = Machine)
        using (var k = m.CreateSubKey(OwnKey))
        {
            k.DeleteValue("Loads", false);
            k.SetValue("SignedIn", DateTime.UtcNow.ToFileTimeUtc(), RegistryValueKind.QWord);
        }
        if (!IsOn) return;
        // Windows writes its own note around the same time, so do it again a little later.
        PreferFace();
        Thread.Sleep(10_000);
        PreferFace();
    }

    static void CreateResetTask()
    {
        var exe = System.Security.SecurityElement.Escape(Path.Combine(Store.AppDir, "FaceUnlock.exe"));
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers>
                <LogonTrigger><Enabled>true</Enabled></LogonTrigger>
                <SessionStateChangeTrigger><Enabled>true</Enabled><StateChange>SessionUnlock</StateChange></SessionStateChangeTrigger>
              </Triggers>
              <Principals><Principal id="A"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT1M</ExecutionTimeLimit>
              </Settings>
              <Actions Context="A"><Exec><Command>"{exe}"</Command><Arguments>--signed-in</Arguments></Exec></Actions>
            </Task>
            """;
        var file = Path.Combine(Store.DataDir, "task.xml");
        File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
        try
        {
            if (Schtasks("/create", "/tn", TaskName, "/xml", file, "/f") != 0)
                throw new InvalidOperationException("Windows would not create the scheduled task that FaceNotch needs.");
        }
        finally { File.Delete(file); }
    }

    static string AppTask(string sid) => "FaceNotch locked apps " + sid;

    /// <summary>Starts the watcher for locked apps now and at every sign-in of this account, or takes that away.
    /// It runs as that person, on their desktop, with their administrator rights, so it can read the saved face.</summary>
    public static void AppLock(Account a, bool on)
    {
        if (!on)
        {
            Schtasks("/delete", "/tn", AppTask(a.Sid), "/f"); // the watcher leaves by itself once its list is empty
            return;
        }
        var exe = System.Security.SecurityElement.Escape(Path.Combine(Store.AppDir, "FaceUnlock.exe"));
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{a.Sid}</UserId></LogonTrigger></Triggers>
              <Principals><Principal id="A"><UserId>{a.Sid}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
              <Settings>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
              </Settings>
              <Actions Context="A"><Exec><Command>"{exe}"</Command><Arguments>--apps</Arguments></Exec></Actions>
            </Task>
            """;
        var file = Path.Combine(Store.DataDir, "apps-task.xml");
        File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
        try
        {
            if (Schtasks("/create", "/tn", AppTask(a.Sid), "/xml", file, "/f") != 0)
                throw new InvalidOperationException("Windows would not create the scheduled task that locked apps need.");
        }
        finally { File.Delete(file); }
        Schtasks("/run", "/tn", AppTask(a.Sid));
    }

    /// <summary>After an install, which closed the watchers.</summary>
    public static void StartAppLocks()
    {
        foreach (var sid in Store.AppUsers()) Schtasks("/run", "/tn", AppTask(sid));
    }

    public static void RemoveAppLocks()
    {
        foreach (var sid in Store.AppUsers()) Schtasks("/delete", "/tn", AppTask(sid), "/f");
    }

    static int Schtasks(params string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe")) { CreateNoWindow = true, UseShellExecute = false };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        if (p.WaitForExit(15000)) return p.ExitCode;
        p.Kill(); // turning off or uninstalling must never hang on this
        return -1;
    }
}
