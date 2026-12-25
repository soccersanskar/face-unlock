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
var backend = new Fake(models);
AppBuilder.Configure(() => new App(backend)).UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont().SetupWithoutStarting();
bool old = args.Contains("--old"); // someone whose face was saved by an earlier version
if (old) { backend.Face = new Templates { Front = [[1f]], Left = [[1f]], Right = [[1f]], WidthFront = 1 }; backend.Tested = true; backend.SavePassword("right"); backend.IsOn = true; }
if (args.Contains("--password")) { backend.Face = new Templates { Front = [[1f]], Left = [[1f]], Right = [[1f]], WidthFront = 1, LiveUsual = 1 }; backend.Tested = true; }
var window = new SetupWindow(backend);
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
    if (++frames % 6 == 0) window.CaptureRenderedFrame()?.Save(Path.Combine(output, $"{shots++:0000}.png"));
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
    Press("Done");
    fine = fine && Until("Set up the notch", 5);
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
bool ok = Until("Unlock with a glance", 5);
Press("Set up my face");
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
    Press("Done");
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

sealed class Fake(string models) : Backend
{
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
    public override string ModelDir => models;
}
