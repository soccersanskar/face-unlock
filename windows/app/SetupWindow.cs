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

/// <summary>One window for everything: the character moves from screen to screen, and the words and buttons change around it.</summary>
public sealed class SetupWindow : Window
{
    readonly Backend _backend;
    readonly Stage _stage;
    readonly Parts _parts;
    readonly FaceCard _card = new() { IsHitTestVisible = false };
    readonly SwapText _title, _detail;
    readonly StackPanel _words = new() { Width = 372, Spacing = 9, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    readonly StackPanel _actions = new() { Width = 332, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
    readonly Steps _steps = new() { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 22) };
    readonly List<string> _log = [];
    CancellationTokenSource _stop = new();
    WriteableBitmap? _picture;
    int _camera;
    string _wantDetail = "";
    double _wantSince;
    int _busyFrames;

    static readonly CameraChoice[] Cameras =
        [new(0, "DSHOW"), new(1, "DSHOW"), new(2, "DSHOW"), new(3, "DSHOW"), new(0, "MSMF"), new(1, "MSMF"), new(2, "MSMF")];

    public SetupWindow(Backend backend)
    {
        _backend = backend;
        _stage = new Stage(this);
        _parts = new Parts(_stage);
        _title = new SwapText(_stage, () => new TextBlock { FontSize = 27, FontWeight = FontWeight.SemiBold, LetterSpacing = -0.4, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        _detail = new SwapText(_stage, () => new TextBlock { FontSize = 14.5, LineHeight = 21, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        Title = "FaceNotch";
        Width = 460; Height = 712;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ExtendClientAreaToDecorationsHint = true;
        Background = Ink.Paper;
        FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI, Inter, fonts:Inter#Inter");
        if (typeof(SetupWindow).Assembly.GetManifestResourceStream("app.ico") is { } icon) Icon = new WindowIcon(icon);

        _words.Children.AddRange([_title, _detail]);
        Content = new Panel { Children = { _card, _words, _actions, _steps } };
        // The eyes follow the pointer.
        PointerMoved += (_, e) =>
        {
            if (_card.Mode != CardMode.Idle || _looksAway) return;
            var at = e.GetPosition(this);
            _card.Look = new(Math.Clamp((at.X - Width / 2) / 200, -1, 1), Math.Clamp((at.Y - _faceY) / 260, -1, 1));
        };
        PointerExited += (_, _) => { if (!_looksAway) _card.Look = default; };
        Activated += (_, _) => _card.Resting = false;
        Deactivated += (_, _) => _card.Resting = true;
        Opened += (_, _) => Start();
        Closing += (_, _) => { _stop.Cancel(); _backend.StartNotch(); };
    }

    // ---- moving between screens ----

    void Start()
    {
        try { _backend.Prepare(); }
        catch (Exception e) { Screen("Something went wrong", e.Message); return; }
        if (!_backend.HasAccount) Screen("Can't tell who is signed in", "Sign in to Windows normally, then open FaceNotch again.");
        else if (_backend.Face is { LiveUsual: null } && _backend.HasPassword) Relearn();
        else if (_backend.Face != null && _backend.Tested && _backend.HasPassword) Home();
        else if (_backend.Face != null && _backend.Tested) Password();
        else Welcome();
    }

    double _faceY;
    bool _looksAway;

    /// <summary>Where things are on a screen: the character, the words under it, and the step of the setup (-1 for none).</summary>
    void Place(double y, double size, double words, int step)
    {
        _card.Go(_faceY = y, size);
        (_wordsAt, _step) = (words, step);
    }
    double _wordsAt;
    int _step;

    /// <summary>Passes the words and buttons out, and brings the new ones in one after the other.</summary>
    async void Screen(string title, string detail, params Control[] actions)
    {
        _log.Add("screen: " + title);
        _looksAway = false;
        _actions.IsHitTestVisible = false;
        int mine = ++_screen;
        _steps.Go(_step);
        _stage.Leave(_words);
        foreach (var c in _actions.Children) _stage.Leave(c);
        await Task.Delay(150);
        if (mine != _screen) return;
        _words.Margin = new Thickness(0, _wordsAt, 0, 0);
        _actions.Margin = new Thickness(0, 0, 0, _step >= 0 ? 52 : 26);
        Say(title, detail, swap: false);
        _actions.Children.Clear();
        _actions.Children.AddRange(actions);
        _stage.Arrive(_words, 0.04);
        for (int i = 0; i < actions.Length; i++) _stage.Arrive(actions[i], 0.10 + 0.035 * i, 16);
        _actions.IsHitTestVisible = true;
        (actions.FirstOrDefault(a => a is TextBox) ?? actions.FirstOrDefault(a => a is Press { Risky: false }))?.Focus();
    }
    int _screen;

    void Say(string title, string detail, bool swap = true, bool problem = false)
    {
        _title.Set(title, Ink.Title, swap ? 0 : null);
        Tell(detail, problem, swap ? 0.03 : null);
    }

    void Tell(string detail, bool problem = false, double? delay = 0) => _detail.Set(_wantDetail = detail, problem ? Ink.Red : Ink.Muted, delay);

    /// <summary>Live words during a scan. A hint has to last a moment before it shows, so it never flickers.</summary>
    void SayLive(string title, string detail, double time)
    {
        if (title != _title.Text) { _title.Set(title, Ink.Title); _log.Add($"{time:0.0}s {title}"); }
        if (detail != _wantDetail) { _wantDetail = detail; _wantSince = time; }
        if (_wantDetail != _detail.Text && time - _wantSince > 0.45) { _detail.Set(_wantDetail, Ink.White); _log.Add($"{time:0.0}s   {detail}"); }
    }

    void Welcome()
    {
        _card.Mode = CardMode.Idle;
        _card.Reset();
        Place(226, 1, 414, 0);
        Screen("Unlock with a glance", "Your webcam learns your face in a few seconds. Your face never leaves this PC.",
            _parts.Primary("Set up my face", () => _ = Enrol()));
    }

    void Relearn()
    {
        _card.Reset();
        _card.Mode = CardMode.Idle;
        Place(214, 0.95, 390, 0);
        Screen("Now it only takes a look", "Let it learn your face once more, so it knows you from every angle. Then you never have to turn your head or pick an icon.",
            _parts.Primary("Learn my face", () => _ = Enrol()), _parts.Quiet("Later", Home));
    }

    void Home()
    {
        _card.Reset();
        _card.Mode = CardMode.Idle;
        Place(108, 0.48, 194, -1);
        int visitors = _backend.NewVisitors;
        var main = new Panel();
        var test = _parts.Primary("Lock now and try it", () => Try(_backend.LockNow));
        var turnOn = _parts.Primary("Turn on", () => { });
        main.Children.AddRange([test, turnOn]);
        Press onOff = null!;

        // Asleep when it's off, awake when it's on.
        void Match(bool on)
        {
            (_card.Open, _card.Smile) = on ? (1, 1) : (0, 0.25);
            (test.IsVisible, turnOn.IsVisible) = (on, !on);
        }
        (string, string) Words(bool on) => on
            ? ("Face unlock is on", visitors == 0 ? "Just look at the camera when your PC is locked." : visitors == 1 ? "Someone else tried to get in." : $"Someone else tried to get in {visitors} times.")
            : ("Face unlock is off", "Your face and password are saved and ready.");
        bool Flip(bool on)
        {
            Try(() => _backend.IsOn = on);
            bool now = _backend.IsOn;
            if (now != on) return now;
            Match(on);
            var (a, b) = Words(on);
            Say(a, b);
            if (on) _card.Hop();
            return on;
        }
        turnOn.Click += (_, _) => onOff.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        onOff = _parts.Switch("Unlock with my face", null, _backend.IsOn, Flip);
        Match(_backend.IsOn);
        var (title, detail) = Words(_backend.IsOn);
        Screen(title, detail,
            main,
            Parts.Group(onOff),
            Parts.Group(_parts.Row("Try it here", () => _ = Test(home: true)), _parts.Row("Faces", Faces), _parts.Row("Who tried to get in", () => Try(() => TriedToGetIn())), _parts.Row("Set up the notch", SetUpNotch), _parts.Row("More", More)),
            Parts.Pair(_parts.Quiet("Copy lock screen log", () => Try(CopyLockLog)), _parts.Quiet("Delete my data", ConfirmDelete)));
    }

    void More()
    {
        _card.Reset();
        _card.Mode = CardMode.Idle;
        Place(136, 0.52, 236, -1);
        Screen("More", "Things you rarely need.",
            Parts.Group(_parts.Switch("Skip the clock screen", "Shows the face animation right away", _backend.SkipClock, on => { Try(() => _backend.SkipClock = on); return _backend.SkipClock; }), _parts.Row("Change password", Password)),
            _parts.Quiet("Back", Home));
    }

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
        _card.Reset();
        _card.Mode = CardMode.Idle;
        if (all.Count == 0) Place(136, 0.52, 236, -1); else Place(92, 0.40, 162, -1);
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
        actions.Add(all.Count == 0 ? _parts.Quiet("Back", Home) : Parts.Pair(_parts.Quiet("Delete all", () => Try(() => { _backend.DeleteVisitor(null); TriedToGetIn(); })), _parts.Quiet("Back", Home)));
        Screen("Who tried to get in", all.Count == 0 ? "Nobody so far." : "They stay on this PC and go after 30 days.", [.. actions]);
    }

    void OneVisitor(Visitor v, int from)
    {
        _card.Reset();
        _card.Mode = CardMode.Idle;
        Place(92, 0.40, 162, -1);
        Screen(TimeOf(v), "This face didn't open your PC.",
            _parts.Picture(PictureOf(v), "", 249, () => TriedToGetIn(from)),
            _parts.Danger("Delete", () => Try(() => { _backend.DeleteVisitor(v); TriedToGetIn(from); })), _parts.Quiet("Back", () => TriedToGetIn(from)));
    }

    // ---- the faces ----

    static string NameOf(List<Templates> faces, int i) => faces[i].Name != "" ? faces[i].Name : $"Face {i + 1}";

    void Faces()
    {
        _card.Reset();
        _card.Mode = CardMode.Idle;
        Place(136, 0.52, 236, -1);
        var faces = _backend.Faces;
        var actions = new List<Control> { Parts.Group([.. faces.Select((_, i) => _parts.Row(NameOf(faces, i), () => OneFace(i)))]) };
        if (faces.Count < Store.MaxFaces) actions.Add(_parts.Primary("Add a face", () => _ = Enrol(faces.Count)));
        actions.Add(_parts.Quiet("Back", Home));
        Screen("Faces", "Everyone here can open your account.", [.. actions]);
    }

    void OneFace(int i)
    {
        _card.Reset();
        _card.Mode = CardMode.Idle;
        Place(196, 0.8, 340, -1);
        var faces = _backend.Faces;
        bool only = faces.Count == 1;
        var actions = new List<Control> { Parts.Group(_parts.Row("Learn again", () => _ = Enrol(i)), _parts.Row("Rename", () => AskName(i, added: false))) };
        if (!only) actions.Add(_parts.Danger("Remove", () => Try(() => { faces.RemoveAt(i); _backend.Faces = faces; Faces(); })));
        actions.Add(_parts.Quiet("Back", Faces));
        Screen(NameOf(faces, i), only ? "This is the only face, so it can't be removed." : "This face can open your account.", [.. actions]);
    }

    /// <param name="added">Right after learning a new face, which is already saved without a name.</param>
    void AskName(int i, bool added)
    {
        _card.Reset();
        _card.Mode = CardMode.Idle;
        Place(136, 0.52, 236, -1);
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
        _card.Look = new(0, 0.9);
    }

    void ConfirmDelete()
    {
        _card.Reset();
        _card.Smile = -0.6;
        Place(214, 0.8, 360, -1);
        Screen("Delete everything?", "This turns face unlock off and removes your saved face and password from this PC.",
            _parts.Danger("Delete my data", () => Try(() => { _backend.DeleteEverything(); Welcome(); })), _parts.Quiet("Keep it", Home));
    }

    void Try(Action a)
    {
        try { a(); }
        catch (Exception e) { _card.Shake(); Say("That didn't work", e.Message, problem: true); }
    }

    // ---- camera ----

    async Task<bool> WithCamera(Func<Mat, Observation, bool> onFrame, Action again, Action back)
    {
        _stop.Cancel();
        var stop = _stop = new CancellationTokenSource();
        _card.Reset();
        _card.Picture = null;
        _card.Mode = CardMode.Waiting;
        int first = _camera;
        try
        {
            return await Task.Run(() =>
            {
                using var engine = new FaceEngine(_backend.ModelDir);
                VideoCapture? cap = null;
                for (int i = 0; i < Cameras.Length && cap == null && !stop.IsCancellationRequested; i++)
                {
                    _camera = (first + i) % Cameras.Length;
                    cap = CameraLoop.Open(Cameras[_camera]);
                }
                if (cap == null) throw new InvalidOperationException("no camera");
                using (cap)
                {
                    lock (_log) _log.Add($"camera {Cameras[_camera]} {cap.FrameWidth}x{cap.FrameHeight}");
                    return CameraLoop.Run(cap, engine, onFrame, stop.Token) && !stop.IsCancellationRequested;
                }
            });
        }
        catch (Exception e)
        {
            if (stop.IsCancellationRequested) return false;
            _log.Add("problem: " + e.Message);
            _card.Mode = CardMode.Idle;
            _card.Shake();
            _card.Smile = -0.5;
            Place(214, 0.8, 360, -1);
            Screen(e.Message == "no camera" ? "No camera found" : "The camera had a problem",
                e.Message == "no camera"
                    ? "Close other apps that use it. Then check Settings > Privacy & security > Camera, and allow desktop apps."
                    : e.Message,
                _parts.Primary("Try again", again), _parts.Quiet("Back", back));
            return false;
        }
    }

    /// <summary>Hands the newest picture to the portrait. Skips one if the window is still busy with the last.</summary>
    void Show(Mat frame, Action update)
    {
        if (Interlocked.CompareExchange(ref _busyFrames, 1, 0) != 0) return;
        var bgra = new Mat();
        Cv2.Flip(frame, bgra, FlipMode.Y);
        Cv2.CvtColor(bgra, bgra, ColorConversionCodes.BGR2GRAY);
        Cv2.CvtColor(bgra, bgra, ColorConversionCodes.GRAY2BGRA);
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var size = new PixelSize(bgra.Width, bgra.Height);
                if (_picture == null || _picture.PixelSize != size) _picture = new WriteableBitmap(size, new Avalonia.Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
                using (var to = _picture.Lock())
                    for (int y = 0; y < size.Height; y++)
                        unsafe { Buffer.MemoryCopy((void*)bgra.Ptr(y), (byte*)to.Address + y * to.RowBytes, to.RowBytes, size.Width * 4); }
                _card.Picture = _picture;
                update();
            }
            finally { bgra.Dispose(); Interlocked.Exchange(ref _busyFrames, 0); }
        }, DispatcherPriority.Render);
    }

    Press OtherCamera(Func<Task> again) => _parts.Quiet("Use another camera", () => { _camera = (_camera + 1) % Cameras.Length; _ = again(); });

    /// <param name="at">Which face to learn: null in the first setup, or a place in the list. The place after the last adds one.</param>
    async Task Enrol(int? at = null)
    {
        bool adding = at is { } n && n >= _backend.Faces.Count;
        Action again = () => _ = Enrol(at), back = at == null ? Start : adding ? Faces : () => OneFace(at.Value);
        var enrol = new Enroller();
        var copy = _parts.Quiet("Copy details", CopyLog);
        copy.IsVisible = false;
        _log.Clear();
        Place(214, 1.14, 412, at == null ? 0 : -1);
        var other = OtherCamera(() => Enrol(at));
        Screen(adding ? "Add a face" : "Starting your camera", adding ? "It can be someone you trust,\nor you with glasses or a new look." : "",
            at == null ? other : Parts.Pair(other, _parts.Quiet("Back", () => { _stop.Cancel(); back(); })), copy);
        int mine = _screen;
        // Time to read the words, and to let the other person sit down.
        double noted = 0, wait = adding ? 2.5 : 0;
        bool ok = await WithCamera((frame, o) =>
        {
            if (o.Time < wait) { Show(frame, () => { if (mine == _screen) _card.Mode = CardMode.Camera; }); return true; }
            enrol.Feed(o, Cameras[_camera]);
            if (o.Time - noted > 1) { noted = o.Time; lock (_log) _log.Add($"{o.Time:0}s {Numbers(o)} left {enrol.Left:0.00} right {enrol.Right:0.00}"); }
            Show(frame, () =>
            {
                // A late picture must not undo the finished state.
                if (mine != _screen || enrol.Result != null) return;
                _card.Mode = CardMode.Camera;
                // The picture is a mirror, so the person's left is the left of the screen.
                (_card.LeftFill, _card.RightFill, _card.Turn, _card.Centre) = (enrol.Left, enrol.Right, -enrol.Turn, enrol.Centre);
                SayLive(enrol.Title, enrol.Hint, o.Time);
                if (o.Time > 20) copy.IsVisible = true;
            });
            return enrol.Result == null;
        }, again, back);
        if (!ok || enrol.Result == null || mine != _screen) return;
        try { Keep(enrol.Result, at); }
        catch (Exception e) { Screen("Couldn't save your face", e.Message, _parts.Primary("Try again", again), _parts.Quiet("Back", back)); return; }
        Done("Got it", "");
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
        ? $"turn {f.Yaw:0.00} width {f.Width:0.00} size {f.Box.Width:0}{(o.Dark ? " dark" : "")}{(o.Small ? " small" : "")}" : "no face" + (o.Dark ? " dark" : "");

    void Done(string title, string detail)
    {
        _card.LeftFill = _card.RightFill = 1;
        _card.Turn = 0;
        _card.Mode = CardMode.Success;
        _card.Go(_faceY = 262, 1.14);
        Say(title, detail);
        foreach (var c in _actions.Children) _stage.Leave(c);
        _actions.IsHitTestVisible = false;
    }

    async Task Test(bool home)
    {
        // The first setup tests the face it just learned. Later any of them will do.
        var faces = _backend.Faces;
        if (faces.Count == 0) { Welcome(); return; }
        if (!home) faces = [faces[0]];
        _camera = Math.Max(0, Array.IndexOf(Cameras, faces[0].Camera));
        var redo = _parts.Quiet(home ? "Learn a face again" : "Set up my face again", () => { if (home) { _stop.Cancel(); Faces(); } else _ = Enrol(); });
        redo.IsVisible = false;
        Place(214, 1.14, 412, home ? -1 : 1);
        Screen("Now let's try it", "Just look at the camera.", redo, _parts.Quiet(home ? "Back" : "Start over", () => { _stop.Cancel(); if (home) Home(); else Welcome(); }));
        int mine = _screen, fails = 0;
        Scanner? scan = null;
        double pause = 1.2;
        bool ok = await WithCamera((frame, o) =>
        {
            if (o.Time < pause) { Show(frame, () => { if (mine == _screen && _card.Mode != CardMode.Success) _card.Mode = CardMode.Camera; }); return true; }
            scan ??= new Scanner(faces, o.Time);
            var s = scan;
            s.Feed(o);
            Show(frame, () =>
            {
                if (mine != _screen || s.State != ScanState.Running) return;
                _card.Mode = CardMode.Camera;
                _card.Checking = true;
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
                _card.Reset();
                _card.Shake();
                Say(s.Message, "Let's try that again.");
                _title.Set(s.Message, Ink.Red);
                if (n >= 3) redo.IsVisible = true;
            });
            return true;
        }, home ? () => _ = Test(home) : () => _ = Enrol(), home ? Home : Start);
        if (!ok || scan?.State != ScanState.Passed || mine != _screen) return;
        try { if (!home) _backend.Tested = true; }
        catch (Exception e) { Screen("Couldn't save", e.Message, _parts.Primary("Try again", () => _ = Test(home))); return; }
        Done(home && scan.Who is { Name: not "" } who ? $"Hi, {who.Name}" : "That's you", "");
        await Task.Delay(1900);
        if (mine != _screen) return;
        if (home) Home(); else if (_backend.HasPassword) Ready(); else Password();
    }

    // ---- password and turning on ----

    void Password()
    {
        _card.Reset();
        _card.Mode = CardMode.Idle;
        Place(136, 0.52, 236, _backend.IsOn ? -1 : 2);
        string account = _backend.AccountName;
        var box = Parts.Box(_backend.IsMicrosoftAccount ? "Microsoft account password" : "Windows password");
        box.PasswordChar = '●';
        // It looks down at the box, and closes its eyes while the password is typed.
        box.TextChanged += (_, _) => _card.Open = string.IsNullOrEmpty(box.Text) ? 1 : 0;
        Press go = null!;
        async void Save()
        {
            var typed = box.Text ?? "";
            bool pin = typed.Length is >= 4 and <= 8 && typed.All(char.IsAsciiDigit);
            box.IsEnabled = go.IsEnabled = false;
            Tell("Checking with Windows");
            _card.Smile = 0.2;
            string? problem;
            try { problem = await Task.Run(() => _backend.SavePassword(typed)); }
            catch (Exception e) { problem = e.Message; }
            box.Text = "";
            box.IsEnabled = go.IsEnabled = true;
            _card.Smile = 1;
            if (problem == null) { Ready(); return; }
            if (pin) problem = $"That looks like your PIN. Windows only accepts the password for {account} here.";
            _card.Shake();
            _stage.Shake(box);
            Tell(problem, problem: true);
            box.Focus();
        }
        go = _parts.Primary("Continue", Save);
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter && go.IsEnabled) Save(); };
        var actions = new List<Control> { box, go };
        if (_backend.IsMicrosoftAccount) actions.Add(_parts.Quiet("I don't know my password", () => Try(_backend.OpenPasswordReset)));
        Screen("Your password, just once",
            $"Type the password for {account}, not your PIN. After this, your face opens your desktop and your PIN still works too.", [.. actions]);
        _looksAway = true;
        _card.Look = new(0, 0.9);
    }

    void Ready()
    {
        if (_backend.IsOn) { Home(); return; }
        _card.Reset();
        _card.Mode = CardMode.Lock;
        Place(196, 1.04, 340, 3);
        Screen("Add it to your lock screen", "Your face takes you straight to your desktop, and your PIN stays as a backup. It's a convenience: a good photo or video of you could still fool a webcam.",
            _parts.Primary("Turn on face unlock", TurnOn), _parts.Quiet("Not now", Home));
    }

    void TurnOn() => Try(() =>
    {
        _backend.IsOn = true;
        _card.Mode = CardMode.Success;
        Place(206, 1.02, 340, -1);
        Screen("You're all set", "Lock your PC and look at the camera. Nothing to press, pick or click.",
            _parts.Primary("Lock now and try it", _backend.LockNow), Parts.Group(_parts.Row("Set up your notch", SetUpNotch)), _parts.Quiet("Done", Home));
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
        if (Clipboard is { } c) await c.SetTextAsync("FaceNotch 1.10.2\n" + (log == "" ? "nothing yet" : log.Length > 12_000 ? log[^12_000..] : log));
        Tell("Copied. It has times and events only, no names or passwords.");
    }

    async void CopyLog()
    {
        string text;
        lock (_log) text = "FaceNotch 1.10.2\n" + string.Join("\n", _log);
        if (Clipboard is { } c) { await c.SetTextAsync(text); Tell("Copied. Only numbers, no pictures."); }
    }
}
