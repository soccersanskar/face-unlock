// Plays the whole setup from start to finish with a recorded clip as the webcam, and saves a
// picture of the window ten times a second.   dotnet run models clip.mp4 output-folder
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FaceUnlock;

string models = args[0], clip = args[1], output = args[2];
Directory.CreateDirectory(output);
CameraLoop.TestSource = c => c == new CameraChoice(0, "DSHOW") ? new OpenCvSharp.VideoCapture(clip) : null;
var backend = new Fake(models, args.Contains("--only"));
AppBuilder.Configure(() => new App(backend)).UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont().SetupWithoutStarting();
bool old = args.Contains("--old"); // someone whose face was saved by an earlier version
if (old) { backend.Face = new Templates { Front = [[1f]], Left = [[1f]], Right = [[1f]], WidthFront = 1 }; backend.Tested = true; backend.SavePassword("right"); backend.IsOn = true; }
if (args.Contains("--password") || args.Contains("--only")) { backend.Face = new Templates { Front = [[1f]], Left = [[1f]], Right = [[1f]], WidthFront = 1, LiveUsual = 1 }; backend.Tested = true; }
if (args.Contains("--news")) backend.Was = "2.1";
if (args.Contains("--only")) { backend.Newer = args.Contains("--news") ? null : "2.2"; backend.SavePassword("right"); backend.IsOn = true; }
var window = new SetupWindow(backend, args.Contains("--popup") ? Opens.Update : args.Contains("--updated") ? Opens.Updated : Opens.App);
window.Show();

var clock = Stopwatch.StartNew();
int shots = 0, frames = 0;
double slowest = 0;
void Turn()
{
    double before = clock.Elapsed.TotalMilliseconds;
    Dispatcher.UIThread.RunJobs();
    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
    slowest = Math.Max(slowest, clock.Elapsed.TotalMilliseconds - before);
    if (++frames % 6 == 0 && window.IsVisible) window.CaptureRenderedFrame()?.Save(Path.Combine(output, $"{shots++:0000}.png"));
    Thread.Sleep(12);
}
string Words() => string.Join(" | ", window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text));
string last = "";
bool Until(string words, double seconds)
{
    double end = clock.Elapsed.TotalSeconds + seconds;
    while (clock.Elapsed.TotalSeconds < end)
    {
        Turn();
        var now = Words();
        if (now != last) Console.WriteLine($"{clock.Elapsed.TotalSeconds,6:0.0}s #{shots:0000} {last = now}");
        if (now.Contains(words)) { for (int i = 0; i < 14; i++) Turn(); return true; }
    }
    Console.WriteLine($"FAIL never saw: {words}");
    return false;
}
void Press(string text)
{
    var b = window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text));
    b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
}
void Type(string text) => window.GetVisualDescendants().OfType<TextBox>().First().Text = text;
string? Box() => window.GetVisualDescendants().OfType<TextBox>().First().Text;
// A face that nobody in the clip has.
static Templates Other(string name = "")
{
    float[] v = new float[128]; v[0] = 1;
    return new Templates { Name = name, Front = [v], Left = [v], Right = [v], WidthFront = 1, LiveUsual = 5 };
}

if (old)
{
    bool fine = Until("Now it only takes a look", 5);
    Press("Learn my face");
    fine = fine && Until("Got it", 30) && Until("That's you", 60) && Until("Face unlock is on", 6);
    Console.WriteLine(fine ? "ok" : "FAIL");
    return fine ? 0 : 1;
}
if (args.Contains("--apps")) // locking apps: the list, and that it can't be changed or got around without proof. Needs no clip
{
    bool fine = true;
    void See(string words) => fine = Until(words, 8) && fine;
    void Wait(int turns = 60) { for (int i = 0; i < turns; i++) Turn(); }
    void Good(bool right, string what) { if (!right) { fine = false; Console.WriteLine("FAIL " + what); } }
    void Shot(string name) { Wait(120); window.CaptureRenderedFrame()?.Save(Path.Combine(output, name + ".png")); }
    void Reopen(Step step = Step.None)
    {
        window.Close();
        window = new SetupWindow(backend, Opens.App, step, step == Step.None ? null : new PixelPoint(600, 500));
        window.Show();
    }
    CameraLoop.TestSource = _ => null;
    backend.Faces = [Other()]; backend.Tested = true; backend.SavePassword("right"); backend.IsOn = true;
    Reopen(); See("Face unlock is on"); Shot("apps-1-home");
    Press("Locked apps"); See("These only open for your face"); Shot("apps-2-list");
    Press("Discord"); Wait(); Good(backend.Apps.Has("discord.exe"), "locked");
    Press("Ask again: After 1 minute away"); See("Every time"); Shot("apps-3-again");
    Press("After 5 minutes away"); See("Ask again: After 5 minutes away"); Good(backend.Apps.Away == 300, "saved");
    foreach (var way in new[] { "Locked apps", "Faces" })
    {
        Reopen(); See("Face unlock is on"); Press(way);
        See("The camera isn't available"); Shot("apps-4-proof");
        Press("Use password"); See("Your Windows password"); Wait();
        Type("wrong"); Press("Continue"); See("didn't accept");
        Type("right"); Press("Continue"); See(way == "Faces" ? "Everyone here" : "These only open");
    }
    Reopen(); See("Face unlock is on"); Press("Delete my data"); See("The camera isn't available"); Press("Cancel"); See("Face unlock is on");
    Reopen(Step.Apps); See("The camera isn't available");
    Wait();
    Press("Use password"); Wait(); Type("right"); Press("Continue"); See("These only open");
    Press("Discord"); Wait(); Good(backend.Apps.Apps.Count == 0, "unlocked");
    Console.WriteLine(fine ? "ok" : "FAIL");
    return fine ? 0 : 1;
}
if (args.Contains("--steps")) // each step that the notch's settings window asks for: it opens on it, and closes after it
{
    window.Close();
    backend.Face = new Templates { Front = [[1f]], Left = [[1f]], Right = [[1f]], WidthFront = 1, LiveUsual = 1 }; backend.Tested = true; backend.SavePassword("right");
    bool fine = true;
    foreach (var (step, title, off) in new[] { (Step.Faces, "Faces", "Done"), (Step.Visitors, "Who tried to get in", "Done"), (Step.Password, "Your password, just once", "Cancel"), (Step.Log, "Lock screen log", "Done"), (Step.Delete, "Delete everything?", "Keep it") })
    {
        window = new SetupWindow(backend, Opens.App, step, new PixelPoint(600, 500));
        window.Show();
        bool here = Until(title, 5) && !Words().Contains("Face unlock is on");
        window.CaptureRenderedFrame()?.Save(Path.Combine(output, $"step {step}.png"));
        if (here) Press(off);
        for (int i = 0; i < 20; i++) Turn();
        Console.WriteLine($"{(here && !window.IsVisible ? "ok" : "FAIL")} step {step}");
        fine &= here && !window.IsVisible;
    }
    return fine ? 0 : 1;
}
if (args.Contains("--buttons")) // every button answers to the pointer: a little larger and brighter, smaller when pressed, and still again afterwards
{
    const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
    var stage = (Stage)typeof(SetupWindow).GetField("_stage", Hidden)!.GetValue(window)!;
    void Screen(string name, params object[] a) => typeof(SetupWindow).GetMethods(Hidden).First(m => m.Name == name && m.GetParameters().Length == a.Length).Invoke(window, a);
    void Settle() { for (int i = 0; i < 8 || stage.Running && i < 300; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(4); } }
    double Size(Control c) => c.RenderTransform?.Value.M11 ?? 1;
    int tried = 0, wrong = 0;
    // "2/4" tests the second quarter of the screens, so that four can run at once.
    var part = args.FirstOrDefault(a => a.Length == 3 && a[1] == '/') ?? "1/1";
    int at = 0;
    void Buttons(string screen)
    {
        if (at++ % (part[2] - '0') != part[0] - '1') return;
        for (int i = 0; i < 40; i++) { Settle(); Thread.Sleep(10); }
        foreach (var b in window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && !b.GetVisualAncestors().OfType<Control>().Any(c => !c.IsHitTestVisible)).ToList())
        {
            var name = Avalonia.Automation.AutomationProperties.GetName(b) ?? b.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()?.Text;
            var middle = b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), window)!.Value;
            object Look() => (((Avalonia.Media.ISolidColorBrush)b.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First().Background!).Color is { A: > 0 } c ? c : default, b.GetVisualDescendants().OfType<Border>().Select(x => Math.Round(x.Opacity, 2)).LastOrDefault());
            window.MouseMove(new Point(1, 1)); Settle();
            var before = Look();
            window.MouseMove(middle); Settle(); Thread.Sleep(160); Settle();
            double over = Size(b); bool brighter = !Look().Equals(before);
            window.MouseDown(middle, Avalonia.Input.MouseButton.Left); Settle();
            double down = Size(b);
            // Let go somewhere else, so that it isn't pressed.
            window.MouseMove(new Point(1, 1)); window.MouseUp(new Point(1, 1), Avalonia.Input.MouseButton.Left); Settle();
            for (int i = 0; i < 60 && !Look().Equals(before); i++) { Thread.Sleep(10); Settle(); }
            bool still = !stage.Running && Look().Equals(before);
            bool right = Motion.Reduced ? over == 1 && down == 1 : Math.Abs(over - 1.03) < 0.001 && Math.Abs(down - 0.93) < 0.001;
            tried++;
            if (right && brighter && still && Math.Abs(Size(b) - 1) < 0.001) continue;
            wrong++;
            Console.WriteLine($"FAIL {screen}, {name}: {over:0.000} {down:0.000} brighter {brighter} still {still}, moving {stage.Running}, from {before} to {Look()}");
        }
    }
    var me = backend.Face = Other(); backend.Tested = true; backend.IsOn = false;
    using (var grey = new OpenCvSharp.Mat(90, 120, OpenCvSharp.MatType.CV_8UC3, new OpenCvSharp.Scalar(90, 80, 70))) OpenCvSharp.Cv2.ImEncode(".jpg", grey, out backend.Shot);
    for (int i = 0; i < 8; i++) backend.Tried.Add(new("" + i, DateTime.Now.AddHours(-9 * i)));
    Motion.Reduced = args.Contains("--calm"); // as if Windows' animations were off
    window.GetVisualDescendants().OfType<Scene>().First().IsVisible = false; // the picture has nothing to do with this, and takes the longest to draw
    backend.Faces = [me, Other("Sam")];
    foreach (var name in new[] { "Welcome", "Relearn", "Password", "Ready", "TurnOn", "Home", "More", "Faces", "ConfirmDelete" }.Concat(args.Contains("--only") ? ["NewVersion"] : [])) { Screen(name); Buttons(name); }
    void Tours(Stop[] stops, string name) { Screen("Home", (object)stops); Buttons(name); }
    backend.IsOn = true; Tours(Tour.All, "Walkthrough"); Tours(Tour.Newest, "What's new");
    backend.IsOn = false; Screen("Home"); Buttons("Home, off");
    Screen("OneFace", 1); Buttons("OneFace");
    Screen("AskName", 1, false); Buttons("AskName");
    Screen("TriedToGetIn", 0); Buttons("TriedToGetIn");
    Screen("OneVisitor", backend.Tried[0], 0); Buttons("OneVisitor");
    Console.WriteLine($"{(wrong == 0 && tried > 0 ? "ok" : "FAIL")}: {tried} buttons, {wrong} wrong");
    return wrong == 0 && tried > 0 ? 0 : 1;
}
if (args.Contains("--shots")) // a picture of every screen of the face setup at twice the size, for the website
{
    const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
    window.SetRenderScaling(2);
    void Screen(string name, params object?[] a) => typeof(SetupWindow).GetMethods(Hidden).First(m => m.Name == name && m.GetParameters().Length == a.Length).Invoke(window, a);
    void Save(string file, int turns = 150) { for (int i = 0; i < turns; i++) Turn(); window.CaptureRenderedFrame()?.Save(Path.Combine(output, file + ".png")); }
    backend.Faces = []; backend.Tested = false; backend.IsOn = false;
    Screen("Welcome"); Save("face-1-welcome");
    backend.Camera = false; Screen("CameraPage"); Save("face-2-camera-switched-off"); backend.Camera = true;
    Cameras.TestNames = () => ["Laptop camera", "USB camera"];
    Press("Continue"); Save("face-3-choose-camera");
    Press("Continue"); Save("face-4-learning", 45);
    backend.Faces = []; Screen("Password"); Save("face-5-password");
    Screen("Ready"); Save("face-6-lock-screen");
    Screen("TurnOn"); Save("face-7-all-set");
    backend.IsOn = true; Screen("Home", (object)Tour.All); Save("face-8-walkthrough");
    return 0;
}
if (args.Contains("--allow")) // the camera between the welcome and the face setup. Needs no clip
{
    bool fine = true;
    void See(string words) => fine = Until(words, 6) && fine;
    void Wait(int turns = 60) { for (int i = 0; i < turns; i++) Turn(); }
    void Good(bool right, string what) { if (!right) { fine = false; Console.WriteLine("FAIL " + what); } }
    bool Shows(string text) => window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text && t.IsEffectivelyVisible && t.GetVisualAncestors().Prepend(t).All(v => v.Opacity > 0.9));
    backend.Faces = []; backend.Tested = false; backend.IsOn = false; backend.Camera = false; CameraLoop.TestSource = _ => null;
    typeof(SetupWindow).GetMethod("Welcome", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, null);
    See("Your face opens this PC"); Wait(); Press("Start");
    See("Allow the camera"); Wait();
    Good(Shows("Open") && !Shows("Allowed") && Shows("Switched off in Windows' settings"), "switched off");
    Press("Open"); Good(backend.CameraOpened, "opens the settings");
    backend.Camera = true; Wait(150);
    Good(!Shows("Open") && Shows("Allowed") && Shows("To unlock with your face"), "switched on");
    Press("Continue"); See("No camera found"); Wait(); Press("Back"); See("Your face opens this PC"); Wait();
    Good(backend.PermissionsSeen, "seen");
    // With the camera allowed and two to choose from, the list comes straight after the welcome.
    var opened = new List<CameraChoice>();
    CameraLoop.TestSource = c => { lock (opened) opened.Add(c); return c.Backend == "DSHOW" && c.Index < 2 ? new OpenCvSharp.VideoCapture(clip) : null; };
    Cameras.TestNames = () => ["Laptop camera", "USB camera"];
    Press("Start"); See("Choose your camera"); Wait(); See("USB camera"); Press("USB camera"); Wait(100);
    Good(opened.LastOrDefault() == new CameraChoice(1, "DSHOW"), "shows the picked one: " + opened.LastOrDefault());
    Press("Continue"); See("Change camera"); Wait();
    // And from Settings, for a face that is already saved.
    backend.Face = Other(); backend.Tested = true; backend.SavePassword("right"); backend.IsOn = true;
    Press("Change camera"); See("Choose your camera"); Wait(); Press("Back"); Wait();
    typeof(SetupWindow).GetMethod("More", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, null);
    See("Camera"); Wait(); Press("Camera"); See("Choose your camera"); Wait(); Press("USB camera"); Wait(100); Press("Continue"); See("Face unlock is on"); Wait();
    Good(backend.Faces[0].Camera == new CameraChoice(1, "DSHOW", "USB camera"), "saved: " + backend.Faces[0].Camera);
    // Plugged in somewhere else, it is found by its name. Unplugged, the number stays.
    Good(Cameras.Find(backend.Faces[0].Camera, ["USB camera", "Laptop camera"]).Index == 0, "found by name");
    Good(Cameras.Find(backend.Faces[0].Camera, ["Laptop camera"]) == backend.Faces[0].Camera, "kept when away");
    Console.WriteLine(fine ? "ok" : "FAIL");
    return fine ? 0 : 1;
}
if (args.Contains("--only")) // the edition that is only face unlock: nothing about the notch, and it offers its own updates
{
    bool fine = true, closed = false;
    window.Closed += (_, _) => closed = true;
    void See(string words, double seconds = 6) => fine = Until(words, seconds) && fine;
    void Never(string words) { if (Words().Contains(words)) { fine = false; Console.WriteLine("FAIL shows: " + words); } }
    void Wait(double seconds) { for (double end = clock.Elapsed.TotalSeconds + seconds; clock.Elapsed.TotalSeconds < end && !closed;) Turn(); }
    if (args.Contains("--updated") && args.Contains("--news")) // from 2.1: only what came after it, in the whole window
    {
        See("See what's new"); Wait(1); Press("See what's new"); for (int i = 0; i < 60 && window.Whole == null; i++) Turn();
        fine &= closed && window.Whole != null; closed = false; window = window.Whole!;
        See("Rings that find you"); See("1 of 2"); Wait(2);
        fine &= window.Height > 400; Press("Next"); See("Harder to fool"); Wait(1);
        Press("Done"); See("Face unlock is on"); Wait(1); Never("See what's new");
        Console.WriteLine(fine && !closed ? "ok" : "FAIL");
        return fine && !closed ? 0 : 1;
    }
    if (args.Contains("--news")) // updated by hand, so the home screen says it
    {
        See("Updated to 2.1"); Wait(1); Press("See what's new"); See("Rings that find you"); Wait(1); Press("Next"); See("Harder to fool"); Wait(1); Press("Done"); See("Face unlock is on"); Wait(1); Never("See what's new");
        Press("More"); See("Walkthrough"); Wait(1); Press("Walkthrough");
        foreach (var (i, s) in Tour.All.Index()) { See($"{i + 1} of {Tour.All.Length}"); See(s.Title); Wait(1.2); Press(i == Tour.All.Length - 1 ? "Done" : "Next"); }
        See("Face unlock is on"); Wait(1); Never(" of ");
        foreach (var b in window.GetVisualDescendants().OfType<Button>()) if (b.Opacity < 1) { fine = false; Console.WriteLine("FAIL still dimmed"); }
        Console.WriteLine(fine ? "ok" : "FAIL");
        return fine ? 0 : 1;
    }
    if (args.Contains("--updated"))
    {
        Never("See what's new");
        See("Updated to FaceNotch 2.1"); Wait(14);
        Console.WriteLine(fine && closed ? "ok" : "FAIL");
        return fine && closed ? 0 : 1;
    }
    if (args.Contains("--popup"))
    {
        See("FaceNotch 2.2 is out"); Wait(1);
        backend.Getting = _ => throw new IOException("The update didn't arrive whole");
        Press("Update"); See("Not updated yet"); See("It didn't come through"); Wait(1);
        backend.Getting = async got => { for (int i = 0; i <= 20; i++) { got(i / 20.0); await Task.Delay(120); } return false; };
        Press("Try again"); See("Getting the update"); See("%"); See("Windows needs your permission"); Wait(1);
        backend.Getting = _ => Task.FromResult(true);
        Press("Try again"); See("Installing the update"); Wait(1);
        window.GetType().GetMethod("NewVersion", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, null);
        See("FaceNotch 2.2 is out"); Wait(1); Press("Later"); Wait(1);
        Console.WriteLine(fine && closed ? "ok" : "FAIL");
        return fine && closed ? 0 : 1;
    }
    See("FaceNotch 2.2 is out"); Wait(1); Never("notch");
    Press("Later"); Wait(1); Never("2.2");
    Press("More"); See("Look for updates"); Wait(1); Never("notch");
    backend.Newer = null; Press("Look for updates"); See("You have the newest version, 2.1 Beta.");
    backend.Newer = "?"; Press("Look for updates"); See("Can't reach the update page");
    backend.Newer = "2.2"; Press("Look for updates"); See("FaceNotch 2.2 is out"); Wait(1);
    Press("Later"); See("Face unlock is on"); Wait(1); Never("2.2");
    window.GetType().GetMethod("TurnOn", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, null);
    See("You're all set"); Wait(1); Never("notch");
    Console.WriteLine(fine ? "ok" : "FAIL");
    return fine ? 0 : 1;
}
if (args.Contains("--smooth")) // nothing on a screen may jump when something else on it comes or goes
{
    const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
    object Field(string name) => typeof(SetupWindow).GetField(name, Hidden)!.GetValue(window)!;
    void Call(string name, params object?[] a) => typeof(SetupWindow).GetMethods(Hidden).First(m => m.Name == name && m.GetParameters().Length == a.Length).Invoke(window, a);
    var stage = (Stage)Field("_stage"); var words = (Control)Field("_words"); var actions = (Panel)Field("_actions");
    window.GetVisualDescendants().OfType<Scene>().First().IsVisible = false;
    Motion.Reduced = args.Contains("--calm");
    bool fine = true;
    void Rest() { for (int i = 0; i < 12 || stage.Running && i < 400; i++) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(8); } }
    double Y(Control c) => c.TranslatePoint(default, window)!.Value.Y;
    void Change(string name, Action change)
    {
        Rest();
        var all = actions.Children.Where(c => c.IsVisible).Append(words).ToList();
        var was = all.ConvertAll(Y); var first = was.ToList();
        double step = 0; int still = 0;
        change();
        for (int i = 0; i < 400 && still < 25; i++)
        {
            Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(8);
            for (int k = 0; k < all.Count; k++) { if (!all[k].IsEffectivelyVisible) continue; double y = Y(all[k]); step = Math.Max(step, Math.Abs(y - was[k])); was[k] = y; }
            still = stage.Running ? 0 : still + 1;
        }
        double way = was.Zip(first, (now, then) => Math.Abs(now - then)).Max(), title = Math.Abs(was[^1] - first[^1]); // the panel grows downward, so the rows travel and a title may stay
        bool good = !stage.Running && (Motion.Reduced || step < Math.Max(3, way * 0.45)); 
        fine &= good;
        Console.WriteLine($"{(good ? "ok  " : "FAIL")} {name}: the title moved {title:0}, a row {way:0}, at most {step:0.0} in one frame");
    }
    backend.Face = Other(); backend.Tested = true; backend.SavePassword("right"); backend.IsOn = true; backend.Was = null; backend.Newer = null;
    Call("Home"); Rest(); Thread.Sleep(200); Rest();
    typeof(SetupWindow).GetField("_newer", Hidden)!.SetValue(window, "2.9");
    Change("a new version turns up", () => ((Action)Field("_offer"))());
    Change("Later", () => Press("Later"));
    Change("copied, two lines", () => Press("Copy lock screen log"));
    Change("switched off", () => Press("Unlock with my face"));
    Change("switched on", () => Press("Turn on"));
    var line = new Border { Height = 40, IsVisible = false };
    actions.Children.Insert(0, line); Rest();
    Change("a button that waited", () => Call("Reveal", line));
    Call("Home", (object)Tour.All); Thread.Sleep(200); Rest();
    for (int i = 1; i < Tour.All.Length; i++) Change($"walkthrough, step {i + 1}", () => Press("Next"));
    Console.WriteLine(fine ? "ok" : "FAIL");
    return fine ? 0 : 1;
}
if (args.Contains("--password")) // from the password on, which needs no recorded clip
{
    bool fine = Until("Your password, just once", 5);
    Type("right"); Press("Continue");
    fine = fine && Until("Add it to your lock screen", 5);
    Press("Turn on face unlock");
    fine = fine && Until("Set up your notch", 5); for (int i = 0; i < 60; i++) Turn();
    Press("Set up your notch");
    fine = fine && backend.NotchSetUp && window.WindowState == WindowState.Minimized;
    backend.NotchSetUp = false; window.WindowState = WindowState.Normal;
    Press("Show me around");
    foreach (var (i, stop) in Tour.All.Index()) { fine = fine && Until(stop.Title, 5) && Words().Contains($"{i + 1} of {Tour.All.Length}"); Press(i == Tour.All.Length - 1 ? "Done" : "Next"); }
    fine = fine && Until("Face unlock is on", 5) && Until("Set up the notch", 5);
    // Who tried to get in: none, then eight, two pages, one of them, delete, switch off, delete all.
    void Go(string text, string next) { for (int i = 0; i < 12; i++) Turn(); Press(text); fine = fine && Until(next, 5); for (int i = 0; i < 12; i++) Turn(); }
    void Open(int which) => window.GetVisualDescendants().OfType<Button>().Where(b => (Avalonia.Automation.AutomationProperties.GetName(b) ?? "").StartsWith("Picture")).ElementAt(which).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    Go("Who tried to get in", "Nobody so far.");
    Go("Back", "Just look at the camera when your PC is locked.");
    using (var video = new OpenCvSharp.VideoCapture(args[1])) using (var m = new OpenCvSharp.Mat()) { video.PosFrames = 150; if (video.Read(m)) OpenCvSharp.Cv2.ImEncode(".jpg", m, out backend.Shot); }
    for (int i = 0; i < 8; i++) backend.Tried.Add(new("" + i, DateTime.Now.AddHours(-9 * i)));
    backend.New = 2;
    Go("Faces", "Add a face");
    Go("Back", "Someone else tried to get in 2 times.");
    Go("Who tried to get in", "They stay on this PC");
    Go("Show older", "Show newest");
    Go("Show newest", "Show older");
    Open(1); fine = fine && Until("This face didn't open your PC.", 5); for (int i = 0; i < 12; i++) Turn();
    Go("Delete", "They stay on this PC");
    fine = fine && backend.Tried.Count == 7 && backend.Tried.All(v => v.Id != "1");
    Press("Keep a picture"); fine = fine && !backend.KeepVisitors;
    Go("Delete all", "Nobody so far.");
    Go("Back", "Just look at the camera when your PC is locked.");
    for (int i = 0; i < 60; i++) Turn();
    Press("More");
    fine = fine && Until("Things you rarely need.", 5); for (int i = 0; i < 30; i++) Turn();
    Press("Skip the clock screen");
    fine = fine && backend.SkipClock;
    Press("Back");
    fine = fine && Until("Face unlock is on", 5);
    Press("Set up the notch");
    Console.WriteLine(fine && backend.NotchSetUp ? "ok" : "FAIL");
    return fine && backend.NotchSetUp ? 0 : 1;
}
bool ok = Until("Your face opens this PC", 5);
Press("Start");
ok = ok && Until("Got it", 30) && Until("Now let's try it", 6) && Until("That's you", 60) && Until("Your password, just once", 6);
if (ok)
{
    Type("1234"); Press("Continue");
    ok = Until("looks like your PIN", 5);
    Type("wrong"); Press("Continue");
    ok = ok && Until("Not accepted", 5);
    Type("right"); Press("Continue");
    ok = ok && Until("Add it to your lock screen", 5);
    Press("Turn on face unlock");
    ok = ok && Until("You're all set", 5) && backend.IsOn;
    Press("Skip");
    ok = ok && Until("Face unlock is on", 5);
    Press("Lock now and try it");
    ok = ok && backend.Locked;
    Press("More");
    ok = ok && Until("Things you rarely need.", 5); Pause();
    Press("Skip the clock screen");
    ok = ok && backend.SkipClock;
    Press("Back");
    ok = ok && Until("Face unlock is on", 5);
    Press("Unlock with my face");
    ok = ok && Until("Face unlock is off", 5) && !backend.IsOn;
    Press("Turn on");
    ok = ok && Until("Face unlock is on", 5) && backend.IsOn;

    // More faces: add one, name it, try it, learn it again, remove it.
    void Pause(int turns = 22) { for (int i = 0; i < turns; i++) Turn(); }
    void Row(string text, string next) { Pause(); Press(text); ok = ok && Until(next, 5); Pause(); }
    var main = backend.Faces[0];
    Row("Faces", "Everyone here can open your account.");
    Row("Face 1", "only face"); ok = ok && !Words().Contains("Remove");
    Row("Back", "Add a face");
    Press("Add a face");
    ok = ok && Until("someone you trust", 5) && Until("Got it", 30) && Until("Whose face is this?", 6);
    ok = ok && backend.Faces.Count == 2 && Box() == "Face 2"; Pause();
    Type("Sam with glasses"); Row("Save", "Everyone here can open your account.");
    ok = ok && Words().Contains("Face 1 | Sam with glasses") && backend.Faces[0] == main && backend.Tested;
    Row("Sam with glasses", "Remove");
    Row("Rename", "Whose face is this?");
    Type("Sam"); window.GetVisualDescendants().OfType<TextBox>().First().RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.Enter });
    ok = ok && Until("Remove", 5) && backend.Faces[1].Name == "Sam"; Pause();
    var before = backend.Faces[1];
    Press("Learn again");
    ok = ok && Until("Got it", 30) && Until("Remove", 6);
    ok = ok && backend.Faces.Count == 2 && backend.Faces[0] == main && backend.Faces[1] != before && backend.Faces[1].Name == "Sam" && backend.Tested; Pause();

    // Only Sam's vectors fit now, so the greeting must be for Sam.
    backend.Faces = [Other(), backend.Faces[1]];
    Row("Back", "Add a face"); Row("Back", "Face unlock is on");
    Press("Try it here");
    ok = ok && Until("Hi, Sam", 60) && Until("Face unlock is on", 6);

    backend.Faces = [main, backend.Faces[1], Other("Alexandra"), Other("WWWWWWWWWWWWWWWWWWWW"), Other()];
    Row("Faces", "Face 5"); ok = ok && !Words().Contains("Add a face");
    Row("WWWWWWWWWWWWWWWWWWWW", "Remove");
    Row("Back", "Face 5");
    backend.Faces = [main, backend.Faces[1]];
    Row("Sam", "Remove");
    Row("Remove", "Add a face");
    ok = ok && backend.Faces.Count == 1 && backend.Faces[0] == main && !Words().Contains("Sam");
    Row("Back", "Face unlock is on");

    Press("Delete my data");
    ok = ok && Until("Delete everything?", 5);
}
Console.WriteLine($"{(ok ? "ok" : "FAIL")}: {frames} frames, {frames / clock.Elapsed.TotalSeconds:0} a second");
return ok ? 0 : 1;

sealed class Fake(string models, bool only = false) : Backend
{
    // The edition without the notch, which offers its own updates.
    public override bool HasNotch => !only;
    public override bool Updates => only;
    public override string Version => "2.1";
    public string? Was;
    public override string? Before => Was;
    public string? Newer;
    public Func<Action<double>, Task<bool>> Getting = _ => Task.FromResult(true);
    public override Task<string?> NewerVersion() => Newer == "?" ? throw new HttpRequestException() : Task.FromResult(Newer);
    public override Task<bool> Update(Action<double> sofar) => Getting(sofar);
    public override void Prepare() { }
    public override bool HasAccount => true;
    // Like the real one: setting the main face drops the others and asks for a new test.
    public override Templates? Face { get => _faces.FirstOrDefault(); set { _faces = [value!]; Tested = false; } }
    List<Templates> _faces = [];
    public override List<Templates> Faces { get => [.. _faces]; set => _faces = [.. value]; }
    public override bool Tested { get; set; }
    bool _password;
    public override bool HasPassword => _password;
    public override string? SavePassword(string p) { Thread.Sleep(300); if (p != "right") return "Not accepted. It's the password you use at outlook.com or account.microsoft.com. Check that you're online too."; _password = true; return null; }
    public override string AccountName => "sam@example.com";
    public override bool IsMicrosoftAccount => true;
    public override void OpenPasswordReset() { }
    public override bool IsOn { get; set; }
    public override void DeleteEverything() { }
    public bool Locked;
    public override void LockNow() => Locked = true;
    public override bool SkipClock { get; set; }
    public bool NotchSetUp;
    public override void SetUpNotch() => NotchSetUp = true;
    public int Asked; public TaskCompletionSource? Page; public bool Camera = true, CameraOpened;
    public override bool CameraAllowed => Camera;
    public override void OpenCameraSettings() => CameraOpened = true;
    public List<Visitor> Tried = [];
    public byte[] Shot = [];
    public override List<Visitor> Visitors => [.. Tried];
    public int New;
    public override int NewVisitors => New;
    public override void VisitorsSeen() => New = 0;
    public override byte[]? VisitorPicture(Visitor v) => Shot;
    public override void DeleteVisitor(Visitor? v) { if (v == null) Tried.Clear(); else Tried.Remove(v); }
    public override bool KeepVisitors { get; set; } = true;
    public override string LockLog => "test";
    AppLockList _apps = new();
    public override AppLockList Apps { get => AppLockList.From(_apps.ToBytes()); set => _apps = AppLockList.From(value.ToBytes()); }
    public override IReadOnlyList<LockedApp> RunningApps => [new("discord.exe", "Discord"), new("outlook.exe", "Outlook"), new("photos.exe", "Photos"), new("steam.exe", "Steam")];
    public override string? CheckPassword(string p) => p == "right" ? null : "Windows didn't accept that password. Check Caps Lock and try again.";
    public override string ModelDir => models;
}
