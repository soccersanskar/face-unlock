using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using OpenCvSharp;
using Window = Avalonia.Controls.Window;
using Size = Avalonia.Size;

namespace FaceUnlock;

/// <summary>What the window is there for: everything, or as a small one in the corner to offer a new version or to say that it's installed.</summary>
public enum Opens { App, Update, Updated, News }

/// <summary>One thing that the notch's settings window asks for. The window then shows just that, and closes after it.</summary>
public enum Step { None, Add, Faces, Test, Password, Visitors, Log, Delete, Camera, Apps }

/// <summary>One window for everything: a black panel that drops from the top of the screen and changes size from screen to screen, with the words and buttons at the bottom.</summary>
public sealed partial class SetupWindow : Window
{
    readonly Backend _backend;
    readonly Stage _stage;
    readonly Parts _parts;
    readonly Scene _scene = new() { IsHitTestVisible = false };
    readonly SwapText _title, _detail;
    readonly StackPanel _words = new() { Spacing = 8, IsHitTestVisible = false };
    readonly StackPanel _actions = new() { Spacing = 10 };
    readonly StackPanel _content = new() { Spacing = 22, Margin = new Thickness(36, 112, 36, 0), VerticalAlignment = VerticalAlignment.Top };
    readonly List<string> _log = [];
    CancellationTokenSource _stop = new();
    WriteableBitmap? _picture;
    int _camera;
    /// <summary>The name of the camera they picked, so that it is found again.</summary>
    string? _cameraName;
    string _wantDetail = "";
    double _wantSince;
    int _busyFrames;

    static readonly CameraChoice[] Ways =
        [new(0, "DSHOW"), new(1, "DSHOW"), new(2, "DSHOW"), new(3, "DSHOW"), new(0, "MSMF"), new(1, "MSMF"), new(2, "MSMF")];

    readonly Opens _opens;
    readonly Step _step;
    /// <summary>The way off a step's first screen.</summary>
    string Out => _step == Step.None ? "Back" : "Done";

    public SetupWindow(Backend backend, Opens opens = Opens.App, Step step = Step.None, PixelPoint? middle = null)
    {
        _opens = opens;
        _step = step;
        _backend = backend;
        _stage = new Stage(this);
        _parts = new Parts(_stage);
        _title = new SwapText(_stage, () => new TextBlock { FontSize = 30, LineHeight = 36, FontWeight = FontWeight.SemiBold, LetterSpacing = -0.6, TextWrapping = TextWrapping.Wrap });
        _detail = new SwapText(_stage, () => new TextBlock { FontSize = 15, LineHeight = 22, TextWrapping = TextWrapping.Wrap });
        Title = "FaceNotch";
        Width = 460; Height = 48;
        CanResize = false;
        WindowDecorations = WindowDecorations.None;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        if (Small) { ShowActivated = false; Topmost = true; }
        Opened += (_, _) => { ToTop(middle); Frame(); };
        FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI, Inter, fonts:Inter#Inter");
        if (typeof(SetupWindow).Assembly.GetManifestResourceStream("app.ico") is { } icon) Icon = new WindowIcon(icon);

        _words.Children.AddRange([_title, _detail]);
        _content.Children.AddRange([_words, _actions]);
        _content.Opacity = 0;
        Content = new Panel { Children = { _scene, _content, _parts.Close(Close) } };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        _content.LayoutUpdated += (_, _) => { _scene.Floor = _content.Bounds.Y; Glide(); };
        Activated += (_, _) => _scene.Resting = false;
        Deactivated += (_, _) => _scene.Resting = true;
        Opened += (_, _) => { WatchLock(); Start(); };
        Closing += (_, _) =>
        {
            _stop.Cancel();
            // A change still on its way to Windows is let through first.
            try { _writes.Wait(5000); } catch (AggregateException) { }
            _backend.StartNotch();
        };
    }

    // ---- moving between screens ----

    void Start()
    {
        try { _backend.Prepare(); }
        catch (Exception e) { Screen("Something went wrong", e.Message); return; }
        if (_opens == Opens.Updated) { Updated(); return; }
        if (_opens == Opens.News) { WhatsNew(); return; }
        if (_backend.Updates) _ = LookForUpdate();
        if (_opens == Opens.Update) return;
        if (!_backend.HasAccount) Screen("Can't tell who is signed in", "Sign in to Windows normally, then open FaceNotch again.");
        // A step is only for somebody who is set up. Everyone else gets the setup.
        else if (_step != Step.None && _backend.Face != null && _backend.Tested && _backend.HasPassword) Go(_step);
        // Deleting needs no password: the lock screen drops it by itself when Windows refuses it.
        else if (_step == Step.Delete && _backend.Face != null) Go(_step);
        else if (_backend.Face is { LiveUsual: null } && _backend.HasPassword) Relearn();
        else if (_backend.Face != null && _backend.Tested && _backend.HasPassword) Home();
        else if (_backend.Face != null && _backend.Tested) Password();
        else Welcome();
    }

    void Go(Step step)
    {
        switch (step)
        {
            case Step.Add: if (_backend.Faces.Count < Store.MaxFaces) Proven(() => _ = Enrol(_backend.Faces.Count), Close); else Faces(); break;
            case Step.Apps: LockedApps(); break;
            case Step.Faces: Faces(); break;
            case Step.Test: _ = Test(home: true); break;
            case Step.Password: Password(); break;
            case Step.Visitors: TriedToGetIn(); break;
            case Step.Delete: ConfirmDelete(); break;
            case Step.Camera: ChangeCamera(); break;
            case Step.Log:
                SeeHome();
                Screen("Lock screen log", "It has times and events only, no names or passwords.", _parts.Primary("Copy", CopyLockLog), _parts.Quiet("Done", Close));
                break;
        }
    }

    bool _looksAway;

    /// <summary>What the picture shows on a screen, and how light it is there: 0 is night, 1 is day.</summary>
    void See(SceneMode mode, double sun)
    {
        _scene.Reset();
        _scene.Plain = false;
        (_scene.Mode, _scene.Sun) = (mode, sun);
        if (mode != SceneMode.Key) _scene.Picture = null;
    }

    /// <summary>The screens after the setup: it's day while face unlock is on.</summary>
    void SeeHome() => See(SceneMode.Small, _backend.IsOn ? 1 : 0);

    /// <summary>Passes the words and buttons out, and brings the new ones in one after the other.</summary>
    async void Screen(string title, string detail, params Control[] actions)
    {
        _log.Add("screen: " + title);
        _looksAway = _steady = false;
        _live = _scene.Mode == SceneMode.Waiting;
        _actions.IsHitTestVisible = false;
        int mine = ++_screen;
        _stage.Leave(_words);
        foreach (var c in _actions.Children) _stage.Leave(c);
        await Task.Delay(150);
        if (mine != _screen) return;
        // Room for a hint, so that the title keeps its place while they come and go.
        _detail.MinHeight = _live || _steady ? 44 : 0;
        Say(title, detail, swap: false);
        _actions.Children.Clear();
        _actions.Children.AddRange(actions);
        _places.Clear();
        _stage.Arrive(_words, 0.04);
        for (int i = 0; i < actions.Length; i++) _stage.Arrive(actions[i], 0.10 + 0.035 * i, 16);
        _actions.IsHitTestVisible = true;
        (actions.FirstOrDefault(a => a is TextBox) ?? actions.FirstOrDefault(a => a is Press { Risky: false }))?.Focus();
    }
    int _screen;
    bool Small => _opens is Opens.Update or Opens.Updated;

    /// <summary>Where the words and buttons of this screen stand.</summary>
    readonly Dictionary<Control, double> _places = [];

    /// <summary>When a line comes or goes, everything above it moves. It glides there instead of jumping.</summary>
    void Glide()
    {
        void Look(Control c, double y)
        {
            if (!c.IsVisible) { _places.Remove(c); return; }
            if (_places.TryGetValue(c, out double was) && Math.Abs(was - y) > 0.5) _stage.Glide(c, was - y);
            _places[c] = y;
        }
        Look(_words, _words.Bounds.Y);
        foreach (var c in _actions.Children) Look(c, _actions.Bounds.Y + c.Bounds.Y);
    }

    /// <summary>Brings in something that waited out of sight.</summary>
    void Reveal(Control c)
    {
        if (c.IsVisible) return;
        c.IsVisible = true;
        _stage.Arrive(c, 0.08);
    }

    bool _live;
    /// <summary>The words change while the buttons stay.</summary>
    bool _steady;

    void Say(string title, string detail, bool swap = true, bool problem = false)
    {
        _title.Set(title, Ink.White, swap ? 0 : null);
        Tell(detail, problem, swap ? 0.03 : null);
    }

    void Tell(string detail, bool problem = false, double? delay = 0) => _detail.Set(_wantDetail = detail, problem ? Ink.Red : Ink.Soft, delay);

    /// <summary>Live words during a scan. A hint has to last a moment before it shows, so it never flickers.</summary>
    void SayLive(string title, string detail, double time)
    {
        if (title != _title.Text) { _title.Set(title, Ink.White); _log.Add($"{time:0.0}s {title}"); }
        if (detail != _wantDetail) { _wantDetail = detail; _wantSince = time; }
        if (_wantDetail != _detail.Text && time - _wantSince > 0.45) { _detail.Set(_wantDetail, Ink.Soft); _log.Add($"{time:0.0}s   {detail}"); }
    }

    void Welcome()
    {
        See(SceneMode.Demo, 0);
        Screen("Your face opens this PC", "It takes about a minute. It uses your camera and, once, your Windows password. What it learns stays on this PC, encrypted.",
            _parts.Primary("Start", AskFirst));
    }

    void Relearn()
    {
        See(SceneMode.Demo, 0);
        Screen("Now it only takes a look", "Let it learn your face once more, so it knows you from every angle. Then you never have to turn your head or pick an icon.",
            _parts.Primary("Learn my face", () => ChooseThenEnrol(Relearn)), _parts.Quiet("Later", Home));
    }

    void Home() => Home(null);

    /// <param name="tour">Walks through these stops on the home screen itself, one after the other.</param>
    void Home(Stop[]? tour)
    {
        // A step is over where the app would go home.
        if (_step != Step.None && tour == null && _backend.Face != null && _backend.Tested && _backend.HasPassword) { Close(); return; }
        SeeHome();
        int visitors = _backend.NewVisitors;
        var main = new Panel();
        // A newer version may turn up while this is open, and then the line for it slides in.
        var offer = new Panel { IsVisible = false };
        _offer = () =>
        {
            if (tour != null || offer.Children.Count > 0) return;
            void Away() { offer.IsHitTestVisible = false; _stage.Leave(offer, () => offer.IsVisible = false); }
            Border line;
            if (_newer != null && !_later) line = _parts.Offer($"FaceNotch {_newer} is out", "Later", () => { _later = true; Away(); }, "Update", GetUpdate);
            else if (HasNews) line = _parts.Offer($"Updated to {_backend.Version} Beta", "Not now", () => { _seenNews = true; Away(); }, "See what's new", WhatsNew);
            else return;
            offer.Children.Add(line);
            Reveal(offer);
        };
        _offer();
        var test = _parts.Primary("Lock now and try it", () => Try(_backend.LockNow));
        var turnOn = _parts.Primary("Turn on", () => { });
        main.Children.AddRange([test, turnOn]);
        Press onOff = null!;

        bool shown = false;
        // Asleep when it's off, awake when it's on.
        void Match(bool on)
        {
            (_scene.Awake, _scene.Sun) = (on, on ? 1 : 0);
            var (comes, goes) = on ? (test, turnOn) : (turnOn, test);
            (comes.IsHitTestVisible, goes.IsHitTestVisible) = (true, false);
            if (!shown) { goes.IsVisible = false; shown = true; return; }
            comes.IsVisible = true;
            _stage.Arrive(comes, 0.05, 8);
            _stage.Leave(goes, () => goes.IsVisible = false);
        }
        (string, string) Words(bool on) => on
            ? ("Face unlock is on", visitors == 0 ? "Just look at the camera when your PC is locked." : visitors == 1 ? "Someone else tried to get in." : $"Someone else tried to get in {visitors} times.")
            : ("Face unlock is off", "Your face and password are saved and ready.");
        async Task<bool> Flip(bool on)
        {
            // The screen says so at once. Windows takes a moment to hear of it.
            void Show(bool to) { Match(to); var (a, b) = Words(to); Say(a, b); }
            Show(on);
            if (on) _scene.Hop();
            bool failed = !await Write(() => _backend.IsOn = on);
            bool now = _backend.IsOn;
            if (now != on && !failed) Show(now);
            else if (now != on) Match(now);
            return now;
        }
        turnOn.Click += (_, _) => onOff.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        onOff = _parts.Switch("Unlock with my face", null, _backend.IsOn, Flip);
        Match(_backend.IsOn);
        var (title, detail) = Words(_backend.IsOn);
        Control[] notch = _backend.HasNotch ? [_parts.Row("Set up the notch", SetUpNotch)] : [];
        Press apps = _parts.Row("Locked apps", LockedApps), here = _parts.Row("Try it here", () => _ = Test(home: true)), faces = _parts.Row("Faces", Faces), who = _parts.Row("Who tried to get in", () => Try(() => TriedToGetIn())), more = _parts.Row("More", More);
        if (tour != null)
        {
            var spots = new Dictionary<Spot, Control> { [Spot.Lock] = main, [Spot.OnOff] = onOff, [Spot.Faces] = faces, [Spot.Visitors] = who, [Spot.Apps] = apps, [Spot.More] = more };
            // There's nothing to try while it's off.
            Walk(_backend.IsOn ? tour : [.. tour.Where(s => s.Spot != Spot.Lock)], spots, [main, onOff, here, apps, faces, who, .. notch, more],
                new Panel { Children = { main } }, Parts.Group(onOff), Parts.Group([here, apps, faces, who, .. notch, more]));
            return;
        }
        Screen(title, detail,
            offer,
            main,
            Parts.Group(onOff),
            Parts.Group([here, apps, faces, who, .. notch, more]),
            Parts.Pair(_parts.Quiet("Copy lock screen log", () => Try(CopyLockLog)), _parts.Quiet("Delete my data", ConfirmDelete)));
    }

    void More()
    {
        SeeHome();
        Control[] updates = _backend.Updates ? [_parts.Row("Look for updates", () => _ = LookForUpdate(asked: true))] : [];
        Screen("More", "Things you rarely need.",
            Parts.Group([_parts.Switch("Skip the clock screen", "Shows the face unlock sign right away", _backend.SkipClock, on => { Try(() => _backend.SkipClock = on); return _backend.SkipClock; }), _parts.Row("Camera", ChangeCamera), _parts.Row("Change password", Password), .. updates]),
            Parts.Group(_parts.Row("Walkthrough", () => Home(Tour.All)), _parts.Row("What's new", () => Home(Tour.Newest))),
            Parts.Group(_parts.Row("Uninstall FaceNotch", ConfirmUninstall)),
            _parts.Quiet("Back", Home));
    }

    // ---- walkthrough ----

    bool _seenNews;
    Stop[] News => Tour.After(_backend.Before);
    /// <summary>After an update with something new in this window. Where there is a notch, that says it.</summary>
    bool HasNews => !_backend.HasNotch && !_seenNews && News.Length > 0;

    void WhatsNew() { _seenNews = true; Home(News); }

    /// <summary>The home screen, with everything stepped back except what is being talked about.</summary>
    void Walk(Stop[] stops, Dictionary<Spot, Control> spots, Control[] all, params Control[] screen)
    {
        if (stops.Length == 0) { Home(); return; }
        int at = 0;
        Action onward = () => { };
        var (line, skip, count, word, next) = _parts.Steps(Home, () => onward());
        onward = () => { if (++at < stops.Length) Show(swap: true); else Home(); };
        foreach (var c in screen) c.IsHitTestVisible = false; // only shown, not to be pressed by accident
        foreach (var c in all) (c as Press)?.Focusable = false;
        foreach (var b in ((Panel)spots[Spot.Lock]).Children) b.Focusable = false;
        next.AttachedToVisualTree += (_, _) => next.Focus();
        Screen(stops[0].Title, stops[0].Detail, [.. screen, line]);
        _steady = true;
        Show(swap: false);

        void Show(bool swap)
        {
            var spot = spots[stops[at].Spot];
            foreach (var c in all) _stage.Dim(c, c != spot);
            bool last = at == stops.Length - 1;
            count.Set(stops.Length == 1 ? "" : $"{at + 1} of {stops.Length}", Ink.Muted, swap ? 0 : null);
            word.Set(last ? "Done" : "Next", Brushes.Black, swap ? 0 : null);
            if (last) // Done says the same
            {
                skip.IsHitTestVisible = skip.Focusable = false;
                if (swap) _stage.Leave(skip, () => skip.IsVisible = false); else skip.IsVisible = false;
            }
            if (swap) Say(stops[at].Title, stops[at].Detail);
            // It looks at what it's talking about.
            _looksAway = true;
            _scene.Look = new(0.6, 0.2 + 0.8 * Array.IndexOf(all, spot) / (all.Length - 1));
        }
    }

    // ---- new versions ----

    /// <summary>The newer version, once one is found.</summary>
    string? _newer;
    /// <summary>They said "Later", so the line stays away until the window is opened again.</summary>
    bool _later;
    /// <summary>Shows the line on the home screen.</summary>
    Action? _offer;

    async Task LookForUpdate(bool asked = false)
    {
        if (asked) Tell("Looking for updates");
        int from = _screen;
        try { _newer = await Task.Run(_backend.NewerVersion); }
        catch (Exception)
        {
            if (_opens == Opens.Update) Close(); // there is nothing to show
            if (asked && from == _screen) Tell("Can't reach the update page. Check that you're online.", problem: true);
            return;
        }
        if (asked && from != _screen) return; // they went on to something else
        if (_newer == null) { if (_opens == Opens.Update) Close(); if (asked) Tell($"You have the newest version, {_backend.Version} Beta."); }
        else if (asked || _opens == Opens.Update) NewVersion();
        else _offer?.Invoke();
    }

    void NewVersion()
    {
        SeeHome();
        Screen($"FaceNotch {_newer} is out", $"You have {_backend.Version} Beta. Updating keeps your face, your password and your settings.",
            _parts.Primary("Update", GetUpdate), _parts.Quiet("Later", Later));
    }

    void Later()
    {
        _later = true;
        if (Small) Close(); else Home();
    }

    async void GetUpdate()
    {
        SeeHome();
        Screen("Getting the update", "Just a moment");
        int mine = _screen, told = 0;
        string? wrong = null;
        await Task.Delay(300); // until these words are there
        try
        {
            bool allowed = await Task.Run(() => _backend.Update(part => Dispatcher.UIThread.Post(() =>
            {
                if ((int)(part * 100) is var now && now >= told + 5 && mine == _screen) Tell($"{told = now}%");
            })));
            if (!allowed) wrong = "Windows needs your permission to install it.";
        }
        catch (Exception) { wrong = "It didn't come through. Check that you're online."; }
        if (mine != _screen) return;
        if (wrong == null)
        {
            Screen("Installing the update", "This window closes by itself.");
            mine = _screen;
            await Task.Delay(TimeSpan.FromMinutes(3)); // the setup closes this program long before that
            if (mine != _screen) return;
            wrong = "The setup didn't finish.";
        }
        Screen("Not updated yet", wrong + $" You still have {_backend.Version} Beta, and it works as before.", _parts.Primary("Try again", GetUpdate), _parts.Quiet("Later", Later));
        _scene.Shake();
    }

    async void Updated()
    {
        SeeHome();
        bool news = HasNews && _backend is { Face: not null, Tested: true, HasPassword: true };
        Screen($"Updated to FaceNotch {_backend.Version} Beta", "Your face, your password and your settings are as you left them.",
            news ? [_parts.Primary("See what's new", Grow), _parts.Quiet("Not now", Close)] : [_parts.Primary("Done", Close)]);
        int mine = _screen;
        await Task.Delay(TimeSpan.FromSeconds(news ? 20 : 10));
        while (IsPointerOver && mine == _screen) await Task.Delay(1000); // someone is still reading
        if (mine == _screen) Close();
    }

    /// <summary>The whole window takes over from the small one. Windows opens and closes them with its own animation.</summary>
    void Grow()
    {
        Whole = new SetupWindow(_backend, Opens.News);
        Whole.Show();
        Whole.Activate();
        Close();
    }
    public SetupWindow? Whole { get; private set; }

    /// <summary>The panel hangs from the top of the screen, in the middle, where the notch is: on the screen it was asked from.</summary>
    void ToTop(PixelPoint? from)
    {
        if ((from is { } m ? Screens.ScreenFromPoint(m) ?? Screens.Primary : Screens.ScreenFromWindow(this)) is not { } screen) return;
        var room = screen.WorkingArea;
        _most = room.Height / screen.Scaling;
        Position = new PixelPoint(room.X + (room.Width - (int)(Width * screen.Scaling)) / 2, room.Y);
    }

    // It grows out of the notch once, and afterwards only its height follows what each screen holds.
    readonly Spring _grow = new(0, 0.5, 0.86), _high = new(48, 0.42, 0.95), _head = new(112, 0.42, 0.95);
    double _most = 2000;
    TimeSpan _framed = TimeSpan.MinValue;

    void Frame() => RequestAnimationFrame(t =>
    {
        double dt = _framed == TimeSpan.MinValue ? 0 : Math.Min((t - _framed).TotalSeconds, 0.1);
        _framed = t;
        double words = _words.Bounds.Height + _actions.Bounds.Height + _content.Spacing + 30;
        // A long list on a small screen takes its room from the picture above it.
        double head = Math.Max(48, Math.Min(_scene.Head, _most - words - Scene.Under));
        double target = Math.Min(_most, Math.Round(head + words + Scene.Under));
        _grow.Target = 1;
        // The first size is the one it grows into.
        if (_grow.Value < 0.02) { _high.Snap(target); _head.Snap(head); }
        (_high.Target, _head.Target) = (target, head);
        if (Motion.Reduced) { _grow.Snap(1); _high.Snap(target); _head.Snap(head); }
        else { _grow.Step(dt); _high.Step(dt); _head.Step(dt); }
        double top = Math.Round(_head.Value);
        if (Math.Abs(_content.Margin.Top - top) >= 1) _content.Margin = new Thickness(36, top, 36, 0);
        double height = Math.Round(_high.Value);
        if (Math.Abs(Height - height) >= 1) Height = height;
        _content.Opacity = Math.Clamp((_grow.Value - 0.6) / 0.4, 0, 1);
        if (Math.Abs(_scene.Grown - _grow.Value) > 0.0005) { _scene.Grown = _grow.Value; _scene.InvalidateVisual(); }
        Frame();
    });

    // ---- who tried to get in ----

    static string TimeOf(Visitor v) => v.When.Date == DateTime.Today ? "Today, " + v.When.ToString("t") : v.When.Date == DateTime.Today.AddDays(-1) ? "Yesterday, " + v.When.ToString("t") : v.When.ToString("MMM d, ") + v.When.ToString("t");

    Bitmap? PictureOf(Visitor v)
    {
        try { return _backend.VisitorPicture(v) is { } jpg ? new Bitmap(new MemoryStream(jpg)) : null; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; }
    }

    /// <param name="from">The first picture to show: six fit at a time.</param>
    void TriedToGetIn(int from = 0)
    {
        const int Fit = 6;
        var all = _backend.Visitors;
        if (from >= all.Count) from = 0;
        _backend.VisitorsSeen();
        SeeHome();
        var actions = new List<Control>();
        if (all.Count > 0)
        {
            var grid = new Grid { ColumnDefinitions = new("*,10,*,10,*"), RowDefinitions = new("Auto,12,Auto") };
            foreach (var (k, v) in all.Skip(from).Take(Fit).Index())
            {
                var p = _parts.Picture(PictureOf(v), v.When.Date == DateTime.Today ? v.When.ToString("t") : v.When.ToString("MMM d"), 78, () => OneVisitor(v, from));
                Grid.SetColumn(p, k % 3 * 2);
                Grid.SetRow(p, k / 3 * 2);
                grid.Children.Add(p);
            }
            actions.Add(grid);
        }
        actions.Add(Parts.Group(_parts.Switch("Keep a picture", "When your PC turns a stranger down", _backend.KeepVisitors, on => { Try(() => _backend.KeepVisitors = on); return _backend.KeepVisitors; })));
        if (all.Count > Fit) actions.Add(_parts.Quiet(from + Fit < all.Count ? "Show older" : "Show newest", () => TriedToGetIn(from + Fit)));
        actions.Add(all.Count == 0 ? _parts.Quiet(Out, Home) : Parts.Pair(_parts.Quiet("Delete all", () => Try(() => { _backend.DeleteVisitor(null); TriedToGetIn(); })), _parts.Quiet(Out, Home)));
        Screen("Who tried to get in", all.Count == 0 ? "Nobody so far." : "They stay on this PC and go after 30 days.", [.. actions]);
    }

    void OneVisitor(Visitor v, int from)
    {
        SeeHome();
        Screen(TimeOf(v), "This face didn't open your PC.",
            _parts.Picture(PictureOf(v), "", 249, () => TriedToGetIn(from)),
            _parts.Danger("Delete", () => Try(() => { _backend.DeleteVisitor(v); TriedToGetIn(from); })), _parts.Quiet("Back", () => TriedToGetIn(from)));
    }

    // ---- the faces ----

    static string NameOf(List<Templates> faces, int i) => faces[i].Name != "" ? faces[i].Name : $"Face {i + 1}";

    void Faces() => Proven(FaceList, Home);

    void FaceList()
    {
        SeeHome();
        var faces = _backend.Faces;
        var actions = new List<Control> { Parts.Group([.. faces.Select((_, i) => _parts.Row(NameOf(faces, i), () => OneFace(i)))]) };
        if (faces.Count < Store.MaxFaces) actions.Add(_parts.Primary("Add a face", () => _ = Enrol(faces.Count)));
 actions.Add(_parts.Quiet(Out, Home));
        Screen("Faces", "Everyone here can open your account.", [.. actions]);
    }

    void OneFace(int i)
    {
        SeeHome();
        var faces = _backend.Faces;
        bool only = faces.Count == 1;
        var actions = new List<Control> { Parts.Group(_parts.Row("Learn again", () => _ = Enrol(i)), _parts.Row("Rename", () => AskName(i, added: false))) };
        if (!only) actions.Add(_parts.Danger("Remove", () => Try(() => { var camera = faces[0].Camera; faces.RemoveAt(i); faces[0].Camera = camera; _backend.Faces = faces; Faces(); })));
        actions.Add(_parts.Quiet("Back", Faces));
        Screen(NameOf(faces, i), only ? "This is the only face, so it can't be removed." : "This face can open your account.", [.. actions]);
    }

    /// <param name="added">Right after learning a new face, which is already saved without a name.</param>
    void AskName(int i, bool added)
    {
        SeeHome();
        var faces = _backend.Faces;
        var box = Parts.Box("Name");
        box.MaxLength = 20;
        box.Text = NameOf(faces, i);
        box.AttachedToVisualTree += (_, _) => box.SelectAll();
        void Back() { if (added) Faces(); else OneFace(i); }
        void Save() => Try(() =>
        {
            // The name it has anyway isn't kept, so the numbers stay right when a face is removed.
            var name = (box.Text ?? "").Trim();
            faces[i].Name = name == $"Face {i + 1}" ? "" : name;
            _backend.Faces = faces;
            Back();
        });
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
        Screen("Whose face is this?", "Pick a name you'll know in the list.", box, _parts.Primary("Save", Save), _parts.Quiet(added ? "Skip" : "Back", Back));
        _looksAway = true;
        _scene.Look = new(0, 0.9);
    }

    void ConfirmDelete() => Proven(AskDelete, Home);

    void AskDelete()
    {
        SeeHome();
        Screen("Delete everything?", "This turns face unlock off and removes your saved face and password from this PC.",
            _parts.Danger("Delete my data", () => Try(() => { _backend.DeleteEverything(); if (_step == Step.None) Welcome(); else Close(); })), _parts.Quiet("Keep it", () => { if (_backend.HasPassword) Home(); else if (_step == Step.None) Password(); else Close(); }));
    }

    void ConfirmUninstall()
    {
        SeeHome();
        Screen("Uninstall FaceNotch?", "It closes and is removed from this PC, with its setup file, your saved face and your password.",
            _parts.Danger("Uninstall", () => Try(() => { _stop.Cancel(); if (!_backend.Uninstall()) throw new InvalidOperationException("Remove it in Windows' Settings, under Apps."); Screen("Uninstalling", "This window closes by itself."); })),
            _parts.Quiet("Keep it", More));
    }

    // Changes that wait for Windows, made off the screen's thread and one after another.
    Task _writes = Task.CompletedTask;

    /// <summary>Returns false, and says why, if it didn't work.</summary>
    async Task<bool> Write(Action change)
    {
        var before = _writes;
        var mine = Task.Run(async () => { await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing); change(); });
        _writes = mine;
        try { await mine; return true; }
        catch (Exception e) { _scene.Shake(); Say("That didn't work", e.Message, problem: true); return false; }
    }

    void Try(Action a)
    {
        try { a(); }
        catch (Exception e) { _scene.Shake(); Say("That didn't work", e.Message, problem: true); }
    }

    // ---- camera ----

    [DllImport("wtsapi32.dll")] static extern bool WTSRegisterSessionNotification(nint window, int which);
    int _watching; // runs of the camera that haven't ended yet
    // One run has a camera at a time. Windows' camera code ends the whole program when a second one opens
    // or closes while the first is still doing so.
    static readonly SemaphoreSlim OneCamera = new(1, 1);

    /// <summary>The camera doesn't stay on behind a locked or sleeping PC, and the lock screen can have it.</summary>
    void WatchLock()
    {
        if (!OperatingSystem.IsWindows() || TryGetPlatformHandle() is not { Handle: var window }) return;
        WTSRegisterSessionNotification(window, 0);
        Win32Properties.AddWndProcHookCallback(this, (nint _, uint message, nint what, nint _, ref bool _) =>
        {
            // The session was locked, or the PC is about to sleep.
            if (message == 0x2B1 && what == 7 || message == 0x218 && what == 4) PauseCamera();
            return 0;
        });
    }

    void PauseCamera()
    {
        if (_watching == 0 || _stop.IsCancellationRequested) return;
        _stop.Cancel();
        See(SceneMode.Small, 0);
        Screen("Paused", "The camera went off when the PC was locked.", _parts.Primary("Continue", Start));
    }

    async Task<bool> WithCamera(Func<Mat, Observation, bool> onFrame, Action again, Action back)
    {
        _stop.Cancel();
        var stop = _stop = new CancellationTokenSource();
        bool plain = _scene.Plain;
        See(SceneMode.Waiting, 0);
        _scene.Plain = plain;
        int first = _camera;
        _watching++;
        try
        {
            return await Task.Run(() =>
            {
                if (!OneCamera.Wait(TimeSpan.FromSeconds(20), stop.Token))
                    throw new InvalidOperationException("The camera before this one didn't let go. Close this window and open it again.");
                try
                {
                    using var engine = new FaceEngine(_backend.ModelDir);
                    VideoCapture? cap = null;
                    int way = first;
                    for (int i = 0; i < Ways.Length && cap == null && !stop.IsCancellationRequested; i++)
                    {
                        way = (first + i) % Ways.Length;
                        cap = CameraLoop.Open(Ways[way]);
                    }
                    if (cap == null) throw new InvalidOperationException("no camera");
                    using (cap)
                    {
                        // Given up on while it was opening: what's picked now is not for this run to change.
                        if (stop.IsCancellationRequested) return false;
                        _camera = way;
                        // The picked one didn't start, so this is not it.
                        if (_cameraName != null && !Is(way, _cameraName))
                        {
                            _cameraName = null;
                            Dispatcher.UIThread.Post(() => { if (!stop.IsCancellationRequested) Tell("That camera didn't start, so this is another one.", problem: true); });
                        }
                        lock (_log) _log.Add($"camera {Ways[way]} {cap.FrameWidth}x{cap.FrameHeight}");
                        if (CameraLoop.Run(cap, engine, onFrame, stop.Token)) return !stop.IsCancellationRequested;
                        throw new InvalidOperationException("It stopped sending pictures. Check that it's still plugged in.");
                    }
                }
                finally { OneCamera.Release(); }
            });
        }
        catch (Exception e)
        {
            if (stop.IsCancellationRequested) return false;
            _log.Add("problem: " + e.Message);
            See(SceneMode.Small, 0);
            _scene.Shake();
            if (!_backend.CameraAllowed)
            {
                Screen("The camera is switched off", "Windows keeps it from desktop apps. Switch on Camera access and the one for desktop apps, then try again.",
                    _parts.Primary("Try again", again), Parts.Pair(_parts.Quiet("Open Windows' settings", () => Try(_backend.OpenCameraSettings)), _parts.Quiet("Back", back)));
                return false;
            }
            Screen(e.Message == "no camera" ? "No camera found" : "The camera had a problem",
                e.Message == "no camera"
                    ? "Close other apps that use it. Then check Settings > Privacy & security > Camera, and allow desktop apps."
                    : e.Message,
                _parts.Primary("Try again", again), _parts.Quiet("Back", back));
            return false;
        }
        finally { _watching--; }
    }

    /// <summary>Hands the newest picture to the mirror, with the place of the face in it. Skips one if the window is still busy with the last.</summary>
    void Show(Mat frame, Face? face, Action update)
    {
        if (Interlocked.CompareExchange(ref _busyFrames, 1, 0) != 0) return;
        var bgra = new Mat();
        try
        {
            Cv2.Flip(frame, bgra, FlipMode.Y);
            Cv2.CvtColor(bgra, bgra, ColorConversionCodes.BGR2BGRA);
        }
        catch (Exception e) when (e is OpenCVException or OpenCvSharpException)
        {
            // A picture in a form it can't turn round is left out, and the next one is tried.
            bgra.Dispose();
            Interlocked.Exchange(ref _busyFrames, 0);
            return;
        }
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var size = new PixelSize(bgra.Width, bgra.Height);
                if (_picture == null || _picture.PixelSize != size) _picture = new WriteableBitmap(size, new Avalonia.Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
                using (var to = _picture.Lock())
                    for (int y = 0; y < size.Height; y++)
                        unsafe { Buffer.MemoryCopy((void*)bgra.Ptr(y), (byte*)to.Address + y * to.RowBytes, to.RowBytes, size.Width * 4); }
                _scene.Picture = _picture;
                if (face is { Box: var b }) _scene.Seen = new(size.Width - b.X - b.Width, b.Y, b.Width, b.Height);
                update();
            }
            finally { bgra.Dispose(); Interlocked.Exchange(ref _busyFrames, 0); }
        }, DispatcherPriority.Render);
    }

    // Media Foundation counts the cameras its own way, so a name from DirectShow's list says nothing about its numbers.
    static bool Is(int way, string name) => Ways[way].Backend == "DSHOW" && Cameras.Names() is var names && Ways[way].Index < names.Count && names[Ways[way].Index] == name;

    /// <summary>Every camera by name, with what it sees behind the list. Picking one shows it at once.</summary>
    /// <param name="then">What "Continue" does.</param>
    async Task PickCamera(Action then, Action back)
    {
        var names = Cameras.Names();
        var faces = _backend.Faces;
        // The one in use: what they picked just now, else what was saved, else the first one.
        if (_cameraName == null && faces.Count == 0) _camera = 0;
        if (_cameraName == null && faces.Count > 0)
        {
            var saved = Cameras.Find(faces[0].Camera, names);
            (_camera, _cameraName) = (Math.Max(0, Array.FindIndex(Ways, c => (c.Index, c.Backend) == (saved.Index, saved.Backend))), saved.Name);
        }
        int at = _cameraName != null && names.ToList().IndexOf(_cameraName) is var named and >= 0 ? named : Ways[_camera].Index;
        List<Control> rows = [.. names.Take(4).Select((name, i) => (Control)_parts.Choice(name, i == at, () => Pick(i)))];
        See(SceneMode.Waiting, 0);
        _scene.Plain = true;
        List<Control> actions = [];
        if (rows.Count > 0) actions.Add(Parts.Group([.. rows]));
        actions.Add(_parts.Primary("Continue", () => { _stop.Cancel(); _scene.Plain = false; then(); }));
        actions.Add(_parts.Quiet("Back", () => { _stop.Cancel(); _scene.Plain = false; back(); }));
        Screen("Choose your camera", names.Count == 0 ? "Windows didn't name any camera. The first one that works is used." : "Use the one you usually sit in front of.", [.. actions]);
        int mine = _screen;
        await WithCamera((frame, o) =>
        {
            Show(frame, o.Face, () => { if (mine == _screen) _scene.Mode = SceneMode.Camera; });
            return true;
        }, () => _ = PickCamera(then, back), back);

        void Pick(int i)
        {
            int way = Array.FindIndex(Ways, c => c.Index == i);
            if (way < 0 || i == at) return;
            _stop.Cancel();
            (_camera, _cameraName) = (way, names[i]);
            _ = PickCamera(then, back);
        }
    }

    /// <summary>From the setup: asks only when there is something to choose.</summary>
    void ChooseThenEnrol(Action back)
    {
        if (Cameras.Names().Count > 1) _ = PickCamera(() => _ = Enrol(), back);
        else _ = Enrol();
    }

    /// <summary>From Settings: the lock screen uses the new one from the next lock on.</summary>
    void ChangeCamera()
    {
        _cameraName = null;
        _ = PickCamera(() => Try(() => { KeepCamera(); Home(); }), _step == Step.None ? More : Home);
    }

    void KeepCamera()
    {
        var faces = _backend.Faces;
        if (_cameraName == null || faces.Count == 0) return;
        foreach (var f in faces) f.Camera = Ways[_camera] with { Name = _cameraName };
        _backend.Faces = faces;
    }

    /// <param name="at">Which face to learn: null in the first setup, or a place in the list. The place after the last adds one.</param>
    async Task Enrol(int? at = null)
    {
        bool adding = at is { } n && n >= _backend.Faces.Count;
        Action again = () => _ = Enrol(at), back = at == null ? Start : adding ? Faces : () => OneFace(at.Value);
        var enrol = new Enroller();
        // The camera they chose before, or learning a face again would go back to the first one.
        if (_cameraName == null && _backend.Faces is [var main, ..])
        {
            var saved = Cameras.Find(main.Camera);
            (_camera, _cameraName) = (Math.Max(0, Array.FindIndex(Ways, c => (c.Index, c.Backend) == (saved.Index, saved.Backend))), saved.Name);
        }
        var copy = _parts.Quiet("Copy details", CopyLog);
        copy.IsVisible = false;
        _log.Clear();
        See(SceneMode.Waiting, 0);
        var other = _parts.Quiet("Change camera", () => { _stop.Cancel(); _ = PickCamera(() => _ = Enrol(at), back); });
        Screen(adding ? "Add a face" : "Starting your camera", adding ? "It can be someone you trust,\nor you with glasses or a new look." : "",
            at == null ? other : Parts.Pair(other, _parts.Quiet("Back", () => { _stop.Cancel(); back(); })), copy);
        int mine = _screen;
        // Time to read the words, and to let the other person sit down.
        double noted = 0, wait = adding ? 2.5 : 0;
        bool ok = await WithCamera((frame, o) =>
        {
            if (o.Time < wait) { Show(frame, o.Face, () => { if (mine == _screen) _scene.Mode = SceneMode.Camera; }); return true; }
            enrol.Feed(o, _cameraName == null ? Ways[_camera] : Ways[_camera] with { Name = _cameraName });
            if (o.Time - noted > 1) { noted = o.Time; lock (_log) _log.Add($"{o.Time:0}s {Numbers(o)} left {enrol.Left:0.00} right {enrol.Right:0.00}"); }
            Show(frame, o.Face, () =>
            {
                // A late picture must not undo the finished state.
                if (mine != _screen || enrol.Result != null) return;
                _scene.Mode = SceneMode.Camera;
                // The picture is a mirror, so the person's left is the left of the screen.
                (_scene.LeftFill, _scene.RightFill, _scene.Turn, _scene.Centre) = (enrol.Left, enrol.Right, -enrol.Turn, enrol.Centre);
                SayLive(enrol.Title, enrol.Hint, o.Time);
                if (o.Time > 20) Reveal(copy);
            });
            return enrol.Result == null;
        }, again, back);
        if (!ok || enrol.Result == null || mine != _screen) return;
        try { Keep(enrol.Result, at); }
        catch (Exception e) { Screen("Couldn't save your face", e.Message, _parts.Primary("Try again", again), _parts.Quiet("Back", back)); return; }
        Done("Got it", opened: false);
        await Task.Delay(1900);
        if (mine != _screen) return;
        if (at == null) _ = Test(home: false); else if (adding) AskName(at.Value, added: true); else OneFace(at.Value);
    }

    void Keep(Templates learned, int? at)
    {
        var faces = _backend.Faces;
        if (at == null) _backend.Face = learned; // this also asks for a new test
        int i = at ?? 0;
        if (i < faces.Count) { learned.Name = faces[i].Name; faces[i] = learned; } else faces.Add(learned);
        if (at != null || faces.Count > 1) _backend.Faces = faces;
    }

    static string Numbers(Observation o) => o.Face is { } f
        ? $"turn {f.Yaw:0.00} width {f.Width:0.00} size {f.Box.Width:0}{(o.Dark ? " dark" : "")}{(o.Small ? " small" : "")}{(o.Close ? " close" : "")}" : "no face" + (o.Dark ? " dark" : "");

    /// <param name="opened">It knew the face, so it gets light.</param>
    void Done(string title, bool opened)
    {
        _scene.LeftFill = _scene.RightFill = 1;
        _scene.Mode = SceneMode.Done;
        if (opened) _scene.Sun = 1;
        Say(title, "");
        foreach (var c in _actions.Children) _stage.Leave(c);
        _actions.IsHitTestVisible = false;
    }

    async Task Test(bool home)
    {
        // The first setup tests the face it just learned. Later any of them will do.
        var faces = _backend.Faces;
        if (faces.Count == 0) { Welcome(); return; }
        if (!home) faces = [faces[0]];
        var saved = Cameras.Find(faces[0].Camera);
        (_camera, _cameraName) = (Math.Max(0, Array.FindIndex(Ways, c => (c.Index, c.Backend) == (saved.Index, saved.Backend))), faces[0].Camera.Name);
        var redo = _parts.Quiet(home ? "Learn a face again" : "Set up my face again", () => { if (home) { _stop.Cancel(); Faces(); } else _ = Enrol(); });
        redo.IsVisible = false;
        See(SceneMode.Waiting, 0);
        Screen("Now let's try it", "Just look at the camera.", redo, _parts.Quiet(home ? "Back" : "Start over", () => { _stop.Cancel(); if (home) Home(); else Welcome(); }));
        int mine = _screen, fails = 0;
        Scanner? scan = null;
        double pause = 1.2;
        bool ok = await WithCamera((frame, o) =>
        {
            if (o.Time < pause) { Show(frame, o.Face, () => { if (mine == _screen && _scene.Mode != SceneMode.Done) _scene.Mode = SceneMode.Camera; }); return true; }
            scan ??= new Scanner(faces, o.Time);
            var s = scan;
            s.Feed(o);
            Show(frame, o.Face, () =>
            {
                if (mine != _screen || s.State != ScanState.Running) return;
                _scene.Mode = SceneMode.Camera;
                _scene.Checking = true;
                SayLive("Look at the camera", s.Message == "Look at the camera" ? "" : s.Message, o.Time);
            });
            if (s.State == ScanState.Running) return true;
            lock (_log) _log.Add($"{o.Time:0.0}s test: {s.State}, {s.Message}, {Numbers(o)} score {s.LastScore:0.00} real {s.LastLive:0.0}");
            if (s.State == ScanState.Passed) return false;

            scan = null;
            pause = o.Time + 1.6;
            int n = ++fails;
            Dispatcher.UIThread.Post(() =>
            {
                if (mine != _screen) return;
                _scene.Checking = false;
                _scene.Shake();
                Say(s.Message, "Let's try that again.");
                _title.Set(s.Message, Ink.Red);
                if (n >= 3) Reveal(redo);
            });
            return true;
        }, home ? () => _ = Test(home) : () => _ = Enrol(), home ? Home : Start);
        if (!ok || scan?.State != ScanState.Passed || mine != _screen) return;
        try { if (!home) _backend.Tested = true; }
        catch (Exception e) { Screen("Couldn't save", e.Message, _parts.Primary("Try again", () => _ = Test(home))); return; }
        Done(home && scan.Who is { Name: not "" } who ? $"Hi, {who.Name}" : "That's you", opened: true);
        await Task.Delay(1900);
        if (mine != _screen) return;
        if (home) Home(); else if (_backend.HasPassword) Ready(); else Password();
    }

    // ---- password and turning on ----

    void Password()
    {
        See(SceneMode.Key, _backend.IsOn ? 1 : 0);
        string account = _backend.AccountName;
        var box = Parts.Box(_backend.IsMicrosoftAccount ? "Microsoft account password" : "Windows password");
        box.PasswordChar = '●';
        // The lock dims while the password is typed.
        box.TextChanged += (_, _) => _scene.Awake = string.IsNullOrEmpty(box.Text);
        Press go = null!;
        async void Save()
        {
            var typed = box.Text ?? "";
            bool pin = typed.Length is >= 4 and <= 8 && typed.All(char.IsAsciiDigit);
            box.IsEnabled = go.IsEnabled = false;
            Tell("Checking with Windows");
            string? problem;
            try { problem = await Task.Run(() => _backend.SavePassword(typed)); }
            catch (Exception e) { problem = e.Message; }
            box.Text = "";
            box.IsEnabled = go.IsEnabled = true;
            if (problem == null) { Ready(); return; }
            if (pin) problem = $"That looks like your PIN. Windows only accepts the password for {account} here.";
            _scene.Shake();
            _stage.Shake(box);
            Tell(problem, problem: true);
            box.Focus();
        }
        go = _parts.Primary("Continue", Save);
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter && go.IsEnabled) Save(); };
        var actions = new List<Control> { box, go };
        if (_backend.IsMicrosoftAccount) actions.Add(_parts.Quiet("I don't know my password", () => Try(_backend.OpenPasswordReset)));
        if (_step == Step.Password) actions.Add(_parts.Quiet("Cancel", Close));
        else if (_backend.Face != null && !_backend.HasPassword) actions.Add(_parts.Quiet("Delete my data", ConfirmDelete));
        Screen("Your password, just once",
            $"Type the password for {account}, not your PIN. Windows checks it, and it's kept encrypted on this PC so your face can sign you in. FaceNotch sends it nowhere. Your PIN still works.", [.. actions]);
        _looksAway = true;
        _scene.Look = new(0, 0.9);
    }

    void Ready()
    {
        if (_backend.IsOn) { Home(); return; }
        See(SceneMode.Lock, 0);
        Screen("Add it to your lock screen", "Your face takes you straight to your desktop, and your PIN stays as a backup. A stranger it turns away leaves a picture on this PC for 30 days; you can switch that off. A good photo or video of you could still fool a webcam.",
            _parts.Primary("Turn on face unlock", TurnOn), _parts.Quiet("Not now", Home));
    }

    void TurnOn() => Try(() =>
    {
        _backend.IsOn = true;
        See(SceneMode.Small, 1);
        _scene.Bright = true;
        _scene.Hop();
        Control[] notch = _backend.HasNotch ? [Parts.Group(_parts.Row("Set up your notch", SetUpNotch))] : [];
        Screen("You're all set", "Lock your PC and look at the camera. Nothing to press, pick or click.",
            [_parts.Primary("Show me around", () => Home(Tour.All)), .. notch, _parts.Quiet("Skip", Home)]);
    });

    /// <summary>The notch takes over at the top of the screen, so this window steps aside.</summary>
    void SetUpNotch()
    {
        _backend.SetUpNotch();
        WindowState = WindowState.Minimized;
    }

    async void CopyLockLog()
    {
        var log = _backend.LockLog;
        if (Clipboard is { } c) await c.SetTextAsync("FaceNotch 4.0 Beta\n" + (log == "" ? "nothing yet" : log.Length > 12_000 ? log[^12_000..] : log));
        Tell("Copied. It has times and events only, no names or passwords.");
    }

    async void CopyLog()
    {
        string text;
        lock (_log) text = "FaceNotch 4.0 Beta\n" + string.Join("\n", _log);
        try { if (Clipboard is { } c) { await c.SetTextAsync(text); Tell("Copied. Only numbers, no pictures."); } }
        catch (Exception e) { Tell("Couldn't copy: " + e.Message, problem: true); }
    }
}
