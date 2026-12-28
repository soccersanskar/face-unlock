using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Window = Avalonia.Controls.Window;

namespace FaceUnlock;

/// <summary>
/// Watches which app is in front and covers a locked one until its owner has been seen. It runs as that person
/// with administrator rights, started by a task, so an ordinary program can neither change the list nor close it.
/// </summary>
static class Guard
{
    public static int Run()
    {
        var user = Win.CurrentUser();
        if (user == null) return 1;
        using var one = new Mutex(true, @"Local\FaceNotchLockedApps", out bool first);
        if (!first || Store.LoadApps(user.Sid).Apps.Count == 0) return 0;
        return AppBuilder.Configure(() => new GuardApp(user)).UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime([]);
    }
}

sealed class GuardApp(Win.Account user) : Application
{
    Watch? _watch;
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _watch = new Watch(user, () => desktop.Shutdown());
        }
        base.OnFrameworkInitializationCompleted();
    }
}

sealed class Watch
{
    delegate void Hooked(nint hook, uint what, nint window, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint from, uint to, nint module, Hooked proc, uint process, uint thread, uint flags);
    [DllImport("wtsapi32.dll")] static extern bool WTSRegisterSessionNotification(nint window, int which);

    const int MaxFails = 5;
    readonly Win.Account _user;
    readonly Action _leave;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly AppGate _gate;
    readonly Hooked _hook;
    readonly Window _messages = new();
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    AppLockList _list = new();
    DateTime _read;
    Cover? _cover;
    int _fails, _ticks;

    public Watch(Win.Account user, Action leave)
    {
        _user = user;
        _leave = leave;
        _gate = new AppGate(() => _clock.Elapsed.TotalSeconds);
        _hook = (_, _, _, _, _, _, _) => Dispatcher.UIThread.Post(Check);
        SetWinEventHook(3, 3 /* another window came to the front */, 0, _hook, 0, 0, 0);
        // A window that is never shown, only to hear that the PC was locked or is about to sleep.
        if (_messages.TryGetPlatformHandle() is { Handle: var handle })
        {
            WTSRegisterSessionNotification(handle, 0);
            Win32Properties.AddWndProcHookCallback(_messages, (nint _, uint message, nint what, nint _, ref bool _) =>
            {
                if (message == 0x2B1 && what == 7 || message == 0x218 && what == 4) Forget();
                return 0;
            });
        }
        _tick.Tick += (_, _) => Check();
        _tick.Start();
    }

    void Forget()
    {
        _gate.ForgetAll();
        _cover?.Dispose();
        _cover = null;
    }

    void Check()
    {
        try
        {
            if (++_ticks % 5 == 1 && !Reload()) return;
            var front = Desktop.GetForegroundWindow();
            // A minimized window can still count as the one in front. Nothing of it can be seen.
            if (front == 0 || _cover == null && Desktop.IsIconic(front)) return;
            Desktop.GetWindowThreadProcessId(front, out var id);
            if (id == Environment.ProcessId) { _cover?.Follow(); return; }
            var exe = Desktop.Exe(front);
            if (exe is "lockapp.exe" or "logonui.exe") { Forget(); return; }

            if (_cover is { } cover)
            {
                if (string.Equals(exe, cover.Exe, StringComparison.OrdinalIgnoreCase)) { cover.Follow(); cover.TakeKeys(); return; }
                // Went somewhere else: the locked app is put away, or it would be left uncovered.
                cover.PutAway();
                _cover = null;
            }
            if (_gate.Front(exe, _list)) Ask(exe!, front);
            // An app with no window left was closed, so it asks again the next time.
            if (_ticks % 5 == 0)
                foreach (var open in _gate.Open.ToList())
                    if (Desktop.Windows(open).Count == 0) _gate.Closed(open);
        }
        catch (Exception e) { Store.Log("locked apps: " + e.GetType().Name + " " + e.Message); }
    }

    /// <summary>False when there is nothing left to watch for, and the program is leaving.</summary>
    bool Reload()
    {
        var changed = Store.AppsChanged(_user.Sid);
        if (changed != _read)
        {
            _read = changed;
            _list = Store.LoadApps(_user.Sid);
        }
        if (_list.Apps.Count > 0 && Store.LoadFace(_user.Sid) != null) return true;
        _tick.Stop();
        Forget();
        _leave();
        return false;
    }

    void Ask(string exe, nint window)
    {
        var name = _list.Apps.First(a => a.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)).Name;
        Cover cover = null!;
        cover = new Cover(exe, name, window, () => _fails >= MaxFails, password => Win.CheckPassword(_user, password), () => Store.LoadFaces(_user.Sid),
            passed =>
            {
                if (!passed) { _fails++; return; }
                _fails = 0;
                _gate.Unlocked(exe);
                cover.Open();
                if (_cover == cover) _cover = null;
            },
            () => { cover.PutAway(asked: true); if (_cover == cover) _cover = null; });
        _cover = cover;
        cover.Start();
    }
}

/// <summary>What lies over a locked app: one window with the sign and the buttons over the app's window in front,
/// and a plain one over each of its others.</summary>
sealed class Cover : IDisposable
{
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint window);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    public string Exe { get; }
    readonly nint _target;
    readonly Func<bool> _passwordOnly;
    readonly Func<string, string?> _check;
    readonly Func<List<Templates>> _faces;
    readonly Action<bool> _seen;
    readonly Action _close;
    readonly Window _front;
    readonly Dictionary<nint, Window> _others = [];
    readonly SignView _sign = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock _detail = Line(14, Ink.Soft);
    readonly TextBox _box = Parts.Box("Windows password");
    readonly Press _again, _password;
    CancellationTokenSource _stop = new();
    bool _gone, _opening;

    static TextBlock Line(double size, IBrush ink) => new() { FontSize = size, Foreground = ink, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };

    static Window Sheet(Control? content) => new()
    {
        WindowDecorations = WindowDecorations.None, ShowInTaskbar = false, Topmost = true, CanResize = false, ShowActivated = false,
        Background = Ink.Night, Width = 400, Height = 420, Content = content, Title = "FaceNotch",
        FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI, Inter, fonts:Inter#Inter")
    };

    public Cover(string exe, string name, nint target, Func<bool> passwordOnly, Func<string, string?> check, Func<List<Templates>> faces, Action<bool> seen, Action close)
    {
        (Exe, _target, _passwordOnly, _check, _faces, _seen, _close) = (exe, target, passwordOnly, check, faces, seen, close);
        var panel = new StackPanel { Width = 280, Spacing = 10, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        _front = Sheet(panel);
        var parts = new Parts(new Stage(_front));
        _box.PasswordChar = '●';
        _box.IsVisible = false;
        _again = parts.Primary("Try again", () => _ = Look());
        _password = parts.Primary("Use password", AskPassword);
        var away = parts.Quiet("Close", () => _close());
        away.HorizontalAlignment = HorizontalAlignment.Center;
        _again.HorizontalAlignment = _password.HorizontalAlignment = HorizontalAlignment.Stretch;
        _again.IsVisible = false;
        var title = Line(22, Ink.White);
        title.Text = name + " is locked";
        title.FontWeight = FontWeight.SemiBold;
        _detail.MinHeight = 40;
        panel.Children.AddRange([_sign, title, _detail, _again, _box, _password, away]);
        _box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Enter(); };
        _front.KeyDown += (_, e) => { if (e.Key == Key.Escape) _close(); };
        // Alt+F4 puts the app away. It never leaves it open.
        _front.Closing += (_, e) => { if (_gone) return; e.Cancel = true; _close(); };
    }

    public void Start()
    {
        _front.Show();
        Follow();
        TakeKeys();
        if (_passwordOnly()) { _detail.Text = "Too many tries. Use your password."; AskPassword(); }
        else _ = Look();
    }

    async Task Look()
    {
        _stop.Cancel();
        var stop = _stop = new CancellationTokenSource();
        _again.IsVisible = false;
        _sign.State = SignState.Looking;
        _detail.Text = "Look at the camera";
        ScanState? seen;
        try
        {
            var faces = _faces();
            seen = faces.Count == 0 ? null : await FaceCheck.Look(faces, Store.ModelDir,
                said => Dispatcher.UIThread.Post(() => { if (!stop.IsCancellationRequested) { _sign.State = SignState.Checking; _detail.Text = said; } }), stop.Token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception e) { Store.Log("locked apps: " + e.Message); seen = null; }
        if (stop.IsCancellationRequested || _gone) return;
        if (seen == ScanState.Passed) { _opening = true; _sign.State = SignState.Yes; _detail.Text = ""; await Task.Delay(650); if (!_gone) _seen(true); return; }
        if (seen == ScanState.Rejected) _seen(false);
        _sign.State = SignState.No;
        _detail.Text = seen == null ? "The camera isn't available" : _passwordOnly() ? "Too many tries. Use your password." : seen == ScanState.NoFace ? "No face seen" : "Face not recognised";
        _again.IsVisible = !_passwordOnly();
    }

    void AskPassword()
    {
        if (_box.IsVisible) { Enter(); return; }
        _stop.Cancel();
        _sign.State = SignState.Awake;
        _again.IsVisible = false;
        _detail.Text = "Type your Windows password, not your PIN.";
        _box.IsVisible = true;
        if (_password.Content is TextBlock words) words.Text = "Unlock";
        TakeKeys();
        _box.Focus();
    }

    async void Enter()
    {
        var typed = _box.Text ?? "";
        if (typed == "" || !_box.IsEnabled) return;
        _box.IsEnabled = false;
        string? problem;
        try { problem = await Task.Run(() => _check(typed)); }
        catch (Exception e) { problem = e.Message; }
        _box.Text = "";
        _box.IsEnabled = true;
        if (_gone) return;
        if (problem == null) { _sign.State = SignState.Yes; _detail.Text = ""; _opening = true; await Task.Delay(500); if (!_gone) _seen(true); return; }
        _sign.State = SignState.No;
        _detail.Text = problem;
        _box.Focus();
    }

    /// <summary>Lies over the app's windows wherever they are now.</summary>
    public void Follow()
    {
        if (_gone) return;
        if (Desktop.IsIconic(_target) || !Desktop.IsWindowVisible(_target)) { if (!_opening) _close(); return; }
        Place(_front, _target, 360, 420);
        var now = Desktop.Windows(Exe).Where(w => w != _target && !Desktop.IsIconic(w)).ToHashSet();
        foreach (var w in _others.Keys.Where(w => !now.Contains(w)).ToList()) { _others[w].Close(); _others.Remove(w); }
        foreach (var w in now)
        {
            if (!_others.TryGetValue(w, out var sheet)) { _others[w] = sheet = Sheet(null); sheet.Show(); }
            Place(sheet, w, 0, 0);
        }
    }

    static void Place(Window window, nint over, int minWide, int minHigh)
    {
        if (window.TryGetPlatformHandle() is not { Handle: var handle }) return;
        var r = Desktop.Area(over);
        double scale = GetDpiForWindow(over) is var dpi and > 0 ? dpi / 96.0 : 1;
        int w = Math.Max(r.Right - r.Left, (int)(minWide * scale)), h = Math.Max(r.Bottom - r.Top, (int)(minHigh * scale));
        SetWindowPos(handle, -1 /* on top */, (r.Left + r.Right - w) / 2, (r.Top + r.Bottom - h) / 2, w, h, 0x0010 | 0x0040 /* no focus change, shown */);
    }

    /// <summary>So that nothing typed lands in the locked app.</summary>
    public void TakeKeys()
    {
        if (_gone || _front.TryGetPlatformHandle() is not { Handle: var handle } || Desktop.GetForegroundWindow() == handle) return;
        uint front = Desktop.GetWindowThreadProcessId(Desktop.GetForegroundWindow(), out _), me = GetCurrentThreadId();
        bool joined = front != me && AttachThreadInput(me, front, true);
        SetForegroundWindow(handle);
        if (joined) AttachThreadInput(me, front, false);
        _front.Activate();
        if (_box.IsVisible) _box.Focus();
    }

    /// <summary>The owner is here: the cover goes, and the app is in front.</summary>
    public void Open()
    {
        SetForegroundWindow(_target);
        Dispose();
    }

    /// <summary>Not opened: the app is minimized, then the cover goes.</summary>
    /// <param name="asked">With Close, the next window takes over. Otherwise the focus stays where the person went.</param>
    public void PutAway(bool asked = false)
    {
        if (_gone) return;
        foreach (var w in Desktop.Windows(Exe)) Desktop.ShowWindowAsync(w, asked ? 6 /* minimized, the next one comes up */ : 7 /* minimized, focus stays */);
        Dispose();
    }

    public void Dispose()
    {
        if (_gone) return;
        _gone = true;
        _stop.Cancel();
        _front.Close();
        foreach (var w in _others.Values) w.Close();
        _others.Clear();
    }
}
