using System.Runtime.InteropServices;

namespace FaceUnlock;

/// <summary>What the setup window needs from Windows. The tests use a stand-in.</summary>
public abstract class Backend
{
    public abstract void Prepare();
    public abstract bool HasAccount { get; }
    /// <summary>The main face. Setting it is for the first setup: the account then has only this one, and needs a test.</summary>
    public abstract Templates? Face { get; set; }
    /// <summary>Every face that opens this account, the main one first.</summary>
    public abstract List<Templates> Faces { get; set; }
    public abstract bool Tested { get; set; }
    public abstract bool HasPassword { get; }
    /// <summary>The account whose password is needed, as its owner knows it.</summary>
    public abstract string AccountName { get; }
    public abstract bool IsMicrosoftAccount { get; }
    public abstract void OpenPasswordReset();
    /// <summary>Checks the password with Windows and saves it. Returns null, or what went wrong.</summary>
    public abstract string? SavePassword(string password);
    public abstract bool IsOn { get; set; }
    public abstract void DeleteEverything();
    public abstract void LockNow();
    /// <summary>Leaves out the picture with the clock, so a locked PC goes straight to the sign-in screen.</summary>
    public abstract bool SkipClock { get; set; }
    /// <summary>Strangers the lock screen turned down, newest first.</summary>
    public abstract List<Visitor> Visitors { get; }
    /// <summary>How many of them are new since the list was last opened.</summary>
    public abstract int NewVisitors { get; }
    public abstract void VisitorsSeen();
    public abstract byte[]? VisitorPicture(Visitor v);
    /// <summary>Null deletes them all.</summary>
    public abstract void DeleteVisitor(Visitor? v);
    public abstract bool KeepVisitors { get; set; }
    /// <summary>False in the edition that is only face unlock.</summary>
    public virtual bool HasNotch => true;
    /// <summary>Whether this window offers new versions. Where there is a notch, that does it.</summary>
    public virtual bool Updates => false;
    /// <summary>The version that is running.</summary>
    public virtual string Version => "";
    /// <summary>The version that ran before this one was installed, or null when it's the first.</summary>
    public virtual string? Before => null;
    /// <summary>The newer version that can be installed, or null. Throws when the page can't be reached.</summary>
    public virtual Task<string?> NewerVersion() => Task.FromResult<string?>(null);
    /// <summary>Gets the newer version and starts its setup, which then closes this program. False when Windows wasn't allowed to.</summary>
    public virtual Task<bool> Update(Action<double> sofar) => Task.FromResult(false);
    /// <summary>Opens the notch after an install, once the setup is out of its way.</summary>
    public virtual void StartNotch() { }
    /// <summary>The camera was asked about.</summary>
    public virtual bool PermissionsSeen { get; set; }
    /// <summary>False when Windows' settings keep the camera from desktop apps.</summary>
    public virtual bool CameraAllowed => true;
    public virtual void OpenCameraSettings() { }
    /// <summary>Opens the notch's own setup.</summary>
    public virtual void SetUpNotch() { }
    /// <summary>Starts the uninstaller, which closes this program. False when there is none.</summary>
    public virtual bool Uninstall() => false;
    /// <summary>The apps that ask for a face. Saving also starts or stops the program that watches for them.</summary>
    public virtual AppLockList Apps { get; set; } = new();
    /// <summary>Why apps can't be locked for this account, or null when they can.</summary>
    public virtual string? NoAppLock => null;
    /// <summary>The apps with a window right now, to pick from.</summary>
    public virtual IReadOnlyList<LockedApp> RunningApps => [];
    /// <summary>Null when Windows accepts the password, otherwise what went wrong.</summary>
    public virtual string? CheckPassword(string password) => "Not available here.";
    public abstract string LockLog { get; }
    public abstract string ModelDir { get; }
}

public sealed class WindowsBackend : Backend
{
    [DllImport("user32.dll")] static extern bool LockWorkStation();

    readonly Win.Account? _user = Win.CurrentUser();
    string Sid => _user?.Sid ?? throw new InvalidOperationException("Could not work out which account is signed in.");

    public override void Prepare()
    {
        Store.Prepare();
        _before = Store.Ran(Version);
    }
    public override string Version { get; } = Short(typeof(WindowsBackend).Assembly.GetName().Version!.ToString(3));
    public override string? Before => _before;
    string? _before;
    /// <summary>"1.12.0" is said as 1.12.</summary>
    static string Short(string v) => v.EndsWith(".0") && v.Count(c => c == '.') == 2 ? v[..^2] : v;
    public override bool HasAccount => _user != null;
    public override Templates? Face
    {
        get => _user == null ? null : Store.LoadFace(Sid);
        set => Store.SaveFace(Sid, value!);
    }
    public override List<Templates> Faces
    {
        get => _user == null ? [] : Store.LoadFaces(Sid);
        set => Store.SaveFaces(Sid, value);
    }
    public override bool Tested
    {
        get => _user != null && Store.Tested(Sid);
        set { if (value) Store.MarkTested(Sid); }
    }
    public override bool HasPassword => _user != null && Store.HasPassword(Sid);
    string? Email => _user == null ? null : Win.MicrosoftEmail(_user);
    public override string AccountName => Email ?? _user?.Name.Split('\\')[^1] ?? "this account";
    public override bool IsMicrosoftAccount => Email != null;
    // Through Explorer, so that the browser doesn't run as administrator.
    public override void OpenPasswordReset() => System.Diagnostics.Process.Start("explorer.exe", "https://account.live.com/password/reset");
    public override string? SavePassword(string password)
    {
        if (password == "") return "Type your Windows password first.";
        if (Win.CheckPassword(_user!, password) is { } problem) return problem;
        Store.SavePassword(Sid, password);
        return null;
    }
    public override bool IsOn
    {
        get => Win.IsOn;
        set { if (value) Win.TurnOn(); else Win.TurnOff(); }
    }
    public override void DeleteEverything() { Win.TurnOff(); Win.AppLock(_user!, false); Store.DeleteUser(Sid); }
    public override List<Visitor> Visitors => _user == null ? [] : FaceUnlock.Visitors.All(Sid);
    public override int NewVisitors { get { if (_user == null) return 0; var seen = FaceUnlock.Visitors.Seen(Sid); return Visitors.Count(v => v.When > seen); } }
    public override void VisitorsSeen() => FaceUnlock.Visitors.MarkSeen(Sid);
    public override byte[]? VisitorPicture(Visitor v) => FaceUnlock.Visitors.Picture(Sid, v.Id);
    public override void DeleteVisitor(Visitor? v) { if (v == null) FaceUnlock.Visitors.DeleteAll(Sid); else FaceUnlock.Visitors.Delete(Sid, v.Id); }
    public override bool KeepVisitors { get => FaceUnlock.Visitors.On(Sid); set => FaceUnlock.Visitors.Set(Sid, value); }
    public override AppLockList Apps
    {
        get => _user == null ? new() : Store.LoadApps(Sid);
        set { Store.SaveApps(Sid, value); Win.AppLock(_user!, value.Apps.Count > 0); }
    }
    public override string? NoAppLock
    {
        get
        {
            using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
            // The watcher reads the saved face, which only an administrator may.
            return _user != null && me.User?.Value == _user.Sid ? null : "Locking apps needs your own Windows account to be an administrator.";
        }
    }
    public override IReadOnlyList<LockedApp> RunningApps => Desktop.RunningApps();
    public override string? CheckPassword(string password) => password == "" ? "Type your Windows password first." : Win.CheckPassword(_user!, password);
    public override string LockLog => Store.ReadLog();
    public override bool CameraAllowed => Allowing.Camera(_user?.Sid);
    public override void OpenCameraSettings() => Allowing.OpenCamera();
#if FACEONLY
    const string Own = @"Software\FaceUnlock", Seen = "PermissionsSeen";
    public override bool PermissionsSeen
    {
        get { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Own); return k?.GetValue(Seen) is 1; }
        set { using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Own); k.SetValue(Seen, value ? 1 : 0); }
    }
    public override bool HasNotch => false;
    public override bool Updates => true;
    Notch.Updates.Newer? _newer;

    public override async Task<string?> NewerVersion()
    {
        // This program is an administrator, so what it gets and starts must lie where nobody else can put anything beside it.
        var folder = Directory.CreateDirectory(Path.Combine(Store.DataDir, "update")).FullName;
        foreach (var name in new[] { "TMP", "TEMP" }) Environment.SetEnvironmentVariable(name, folder);
        Notch.Updates.Tidy();
        _newer ??= await Notch.Updates.Look();
        return _newer == null ? null : Short(_newer.Version);
    }
    public override Task<bool> Update(Action<double> sofar) => Notch.Updates.Install(_newer!, sofar);
#else
    public bool NotchWaits { get; init; }
    bool _notchStarted;
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string cls, string? name);
    [DllImport("user32.dll")] static extern bool PostMessageW(nint hwnd, uint msg, nint w, nint l);

    public override void StartNotch()
    {
        if (!NotchWaits || _notchStarted) return;
        OpenNotch();
    }

    /// <summary>
    /// The choices belong to whoever is signed in, and this window may run as another account. So the notch, which runs
    /// as that person, asks and saves them itself. It gets the message once it's there.
    /// </summary>
    public override async void SetUpNotch()
    {
        // Its shortcut also switches it on again for someone who had switched it off.
        var shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "FaceNotch - Open the notch.lnk");
        if (Notch == 0) OpenNotch(File.Exists(shortcut) ? shortcut : null);
        for (int i = 0; i < 40 && Notch == 0; i++) await Task.Delay(250);
        await Task.Delay(300);
        if (Notch != 0) PostMessageW(Notch, 0x8002, 0, 0);
    }
    static nint Notch => FindWindowW("FaceUnlockNotch", null);

    void OpenNotch(string? through = null)
    {
        _notchStarted = true;
        // Through Explorer, so that it doesn't run as administrator.
        try { System.Diagnostics.Process.Start("explorer.exe", $"\"{through ?? Path.Combine(AppContext.BaseDirectory, "Notch", "FaceUnlockNotch.exe")}\""); }
        catch (System.ComponentModel.Win32Exception) { } // it opens at the next sign-in
    }
#endif
    public override void LockNow() { StartNotch(); Store.MarkTry(); LockWorkStation(); }
    public override bool Uninstall()
    {
        var remover = Path.Combine(AppContext.BaseDirectory, "Uninstall.exe");
        if (!File.Exists(remover)) return false;
        // Without a window: it closes this program and the notch, and takes away everything.
        System.Diagnostics.Process.Start(remover, "/S").Dispose();
        return true;
    }
    public override bool SkipClock { get => Win.SkipClock; set => Win.SkipClock = value; }
    public override string ModelDir => Store.ModelDir;
}
