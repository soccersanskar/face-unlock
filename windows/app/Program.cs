using System.Diagnostics;
using System.Text;
using Microsoft.Win32;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace FaceUnlock;

static class Program
{
    // Exit codes read by the lock screen add-on. Only Match unlocks.
    /// <summary>It only learns from someone who clearly looked real.</summary>
    const double LearnReal = 4;
    const int Match = 10, Paused = 4, NotReady = 5, Error = 6;

    [STAThread]
    static int Main(string[] args)
    {
        // A program that ends by itself leaves why behind.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Note(e.ExceptionObject);
        switch (args)
        {
            case ["--watch", var sid]: return Watch(sid);
            case ["--pill", .. var rest]: return PillWindow.Run(anyDesktop: rest.Contains("--here"), calm: rest.Contains("--calm"));
            case ["--guard", ..]: return 0; // version 1.6 started itself this way, and an old copy still may
            case ["--signed-in"]: Win.AfterSignIn(); return 0;
            case ["--prepare"]: Store.Prepare(); Win.AfterUpdate(); Status.WriteAll(); Win.StartAppLocks(); return 0;
            case ["--apps"]: return Guard.Run();
            case ["--off"]: Win.TurnOff(); return 0;
            case ["--self-test"]: return SelfTest();
            case ["--uninstall"]: Win.TurnOff(); Win.RemoveAppLocks(); Store.DeleteAll(); return 0;
#if !FACEONLY
            // A single switch of the notch's settings window. Windows asked before this program could start.
            case ["--do", var what]: return Do(what);
#endif
        }
#if FACEONLY
        var backend = new WindowsBackend();
        var opens = args.Contains("--updated") ? Opens.Updated : args.Contains("--updates") ? Opens.Update : Opens.App;
        if (opens == Opens.Update && !IsNewer(backend)) return 0;
#else
        var backend = new WindowsBackend { NotchWaits = args.Contains("--installed") };
        var opens = Opens.App;
#endif
        var (step, middle) = Asked(args);
        var app = AppBuilder.Configure(() => new App(backend, opens, step, middle)).UsePlatformDetect().WithInterFont();
        // For a PC whose graphics driver shows an empty window.
        if (args.Contains("--software"))
            app = app.With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software], CompositionMode = [Win32CompositionMode.RedirectionSurface] });
        return app.StartWithClassicDesktopLifetime(args);
    }

    /// <summary>Errors nothing else caught, in this account's own folder.</summary>
    internal static void Note(object error)
    {
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FaceNotch");
            Directory.CreateDirectory(folder);
            var file = new FileInfo(Path.Combine(folder, "app-crash.txt"));
            if (file.Exists && file.Length > 100_000) file.Delete();
            File.AppendAllText(file.FullName, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {typeof(Program).Assembly.GetName().Version} {error}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>"--step faces" opens on one screen only, "--at 960,540" in the middle of the window it came from. Anything else counts as neither.</summary>
    static (Step, PixelPoint?) Asked(string[] args)
    {
        var step = Step.None;
        PixelPoint? middle = null;
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--step") step = Enum.GetValues<Step>().FirstOrDefault(s => s.ToString().Equals(args[i + 1], StringComparison.OrdinalIgnoreCase));
            if (args[i] == "--at" && args[i + 1].Split(',') is [var a, var b] && int.TryParse(a, out int x) && int.TryParse(b, out int y)) middle = new(x, y);
        }
        return (step, middle);
    }

#if !FACEONLY
    static int Do(string what)
    {
        try
        {
            Store.Prepare();
            if (Win.CurrentUser()?.Sid is not { } sid) return Error;
            // Nothing is switched on or tried that was not set up and tested in this app before.
            bool ready = Store.LoadFaces(sid).Count > 0 && Store.HasPassword(sid) && Store.Tested(sid);
            switch (what)
            {
                case "on" when ready: Win.TurnOn(); break;
                case "off": Win.TurnOff(); break;
                case "skipclock": Win.SkipClock = true; break;
                case "showclock": Win.SkipClock = false; break;
                case "keep": Visitors.Set(sid, true); break;
                case "nokeep": Visitors.Set(sid, false); break;
                case "try" when ready && Win.IsOn: new WindowsBackend().LockNow(); break;
                // The page may still show what was true before the lock screen dropped a refused password.
                default: Status.Write(sid); return NotReady;
            }
            Status.Write(sid);
            return 0;
        }
        catch (Exception e) { Store.Log("--do " + what + ": " + e.GetType().Name); return Error; }
    }
#endif

#if FACEONLY
    /// <summary>Quietly, after signing in, when the network may still be on its way, after an unlock, and every 3 hours. Not twice within a quarter of an hour, and the same version is offered once a day at most.</summary>
    static bool IsNewer(WindowsBackend backend)
    {
        for (int i = 0; i < 6; i++)
        {
            if (i > 0) Thread.Sleep(20_000);
            try
            {
                Store.Prepare();
                using var told = Registry.CurrentUser.CreateSubKey(@"Software\FaceUnlock");
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (told.GetValue("Looked") is string last && long.TryParse(last, out long before) && Math.Abs(now - before) < 15 * 60) return false;
                var newer = Task.Run(backend.NewerVersion).Result;
                told.SetValue("Looked", now.ToString());
                if (newer is not { } version) return false;
                if (told.GetValue("Offered") is string had && had.Split(' ') is [var which, var at] && which == version
                    && long.TryParse(at, out long then) && Math.Abs(now - then) < 24 * 3600) return false;
                told.SetValue("Offered", $"{version} {now}");
                return true;
            }
            catch (Exception) { } // an update is never worth an error message
        }
        return false;
    }

#endif
    /// <summary>Checks that encryption and the face models work on this PC, without a camera.</summary>
    static int SelfTest()
    {
        using var output = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
        try
        {
            Store.Prepare();
            var t = new Templates { Front = [[1f]], Left = [[1f]], Right = [[1f]], WidthFront = 1 };
            Store.SaveFace("self-test", t);
            bool stored = Store.LoadFace("self-test") != null;
            Store.DeleteUser("self-test");
            output.WriteLine("encrypted storage: " + (stored ? "ok" : "FAILED"));
            using var engine = new FaceEngine(Store.ModelDir);
            using var blank = new OpenCvSharp.Mat(480, 640, OpenCvSharp.MatType.CV_8UC3, new OpenCvSharp.Scalar(90, 90, 90));
            bool quiet = engine.Detect(blank).Count == 0;
            var v = engine.Embed(blank, new Face(new(200, 150, 160, 200), [new(240, 220), new(320, 220), new(280, 260), new(250, 300), new(310, 300)], 1));
            output.WriteLine($"face models: {(quiet && v.Length == 128 ? "ok" : "FAILED")}");
            bool live = double.IsFinite(engine.Live(blank, new Face(new(200, 150, 160, 200), [], 1)));
            output.WriteLine("photo check: " + (live ? "ok" : "FAILED"));
            return stored && quiet && v.Length == 128 && live ? 0 : 1;
        }
        catch (Exception e) { output.WriteLine("FAILED: " + e); return 1; }
    }

    /// <summary>How long the camera keeps looking for you after the PC was last used or a face was near.</summary>
    static double AwakeFor => Win.OnBattery ? 5 * 60 : 2 * 60 * 60;

    /// <summary>Seconds between locking the PC and looking for its owner.</summary>
    const double LeaveTime = 1.5;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool TerminateProcess(nint process, int code);

    /// <summary>Runs while the PC is locked. Messages go to the add-on through standard output.</summary>
    static int Watch(string sid)
    {
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        string shown = "";
        void Say(string s) { if (s != shown) { output.WriteLine(shown = s); Store.Log(s); } }
        try
        {
            if (Store.LoadFaces(sid) is not { Count: > 0 } faces) { Say("Face unlock is not set up for this account"); return NotReady; }

            var clock = Stopwatch.StartNew();
            double Now() => clock.Elapsed.TotalSeconds;
            using var someone = new Presence(Now);
            using var pill = new PillLink(() => Win.Calm(sid));
            var trying = Store.Trying;
            // The models load while the camera starts, since both take a moment.
            var loading = Task.Run(() => { var e = new FaceEngine(Store.ModelDir); e.WarmUp(); return e; });
            bool signedIn = Win.SomeoneIsSignedIn(), started = !trying && !signedIn && Win.JustStarted();
            // Sitting there and looking is enough, once the person who locked the PC has had time to leave.
            // Not after signing out, or they would be signed straight back in.
            double? readyAt = trying ? Now() + 1.5 : started ? 0 : signedIn ? Now() - Win.SecondsLocked() + LeaveTime : null;
            var watch = new Watcher(t => new Scanner(faces, t),
                Store.Fails(sid), Store.MaxFails, n => Store.SetFails(sid, n), Now() - Win.SecondsLocked(), faces[0].YawFront, readyAt);
            if (watch.State == WatchState.Paused) { Say(watch.Message); return Paused; }

            double LastUse() => Math.Max(0, Math.Max(someone.Last, watch.LastNear));
            // Ends the program at once. Closing the camera and the models properly can take half a second,
            // and Windows does it anyway.
            void Unlock(Scanner scan)
            {
                Store.SetFails(sid, 0);
                Store.EndTry();
                Win.NoteFace();
                if (scan.LastLive >= LearnReal && scan.Who!.Learn(scan.Look)) { Store.SaveFaces(sid, faces); Store.Log("learned this look"); }
                pill.Flush();
                TerminateProcess(-1, Match);
            }
            string? armed = null;
            bool lifted = false;
            double since = -1, noted = 0;
            Store.Log($"ready, locked {Win.SecondsLocked():0.0}s ago{(trying ? ", trying it out" : started ? ", the PC has just started" : "")}");
            while (true)
            {
                bool on = false;
                using (var cap = CameraLoop.Open(Cameras.Find(faces[0].Camera)))
                {
                    on = cap != null;
                    if (cap != null) Store.Log("camera on");
                    if (cap == null) Say("The camera is not available");
                    else
                        CameraLoop.Run(cap, loading.Result, (frame, o) =>
                        {
                            // One clock for frames and key presses, also after the camera has rested.
                            double now = Now();
                            watch.Feed(o with { Time = now }, someone.Last);
                            if (watch.Armed != armed) Store.Log($"may unlock now: {armed = watch.Armed}");
                            Say(watch.Message);
                            if (o.Face == null) since = -1; else if (since < 0) (since, noted) = (now, now);
                            // The clock can start lifting while the last frames are checked.
                            if (!lifted && watch.Scan?.Who != null) { lifted = true; output.WriteLine("\u0001lift"); }
                            bool passed = watch.State == WatchState.Passed;
                            if (watch.Scan is { } scan && o.Face is { } f && (passed || now - noted > 2))
                            {
                                noted = now;
                                Store.Log(FormattableString.Invariant($"{(passed ? "passed" : "looking")} after {now - since:0.0}s: match {scan.LastScore:0.00}, real {scan.LastLive:0.0}, turn {f.Yaw - faces[0].YawFront:0.00}, size {f.Box.Width:0}{(o.Dark ? ", dark" : "")}{(o.Close ? ", close" : "")}"));
                            }
                            pill.Show(watch);
                            if (watch.Caught) Visitors.Save(sid, frame);
                            if (passed) Unlock(watch.Scan!);
                            return watch.State == WatchState.Watching && now - LastUse() < AwakeFor;
                        }, CancellationToken.None, () => Now() - LastUse() > 10 ? Win.OnBattery ? 0.2 : 0.1 : 0);
                }
                pill.Show(watch, resting: true);
                if (watch.State == WatchState.Paused) return Paused;

                // Camera off until someone touches the PC, or for a moment if another app had the camera.
                watch.CameraRested();
                if (on) Store.Log("camera off");
                double rested = Now();
                bool idle = rested - LastUse() >= AwakeFor;
                if (idle) Say("Press a key to wake the camera");
                while (idle ? someone.Last < rested - 0.2 : Now() - rested < 1) Thread.Sleep(100);
                if (idle) Store.Log("woken by " + someone.How);
            }
        }
        catch (Exception e)
        {
            try { Say("FaceNotch had a problem: " + e.GetType().Name); Store.Log(e.ToString()); } catch { }
            return Error;
        }
    }
}

public sealed class App(Backend backend, Opens opens = Opens.App, Step step = Step.None, PixelPoint? middle = null) : Application
{
    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // One button going wrong doesn't close the window on the person.
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) => { Program.Note(e.Exception); e.Handled = true; };
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = new SetupWindow(backend, opens, step, middle);
        base.OnFrameworkInitializationCompleted();
    }
}
