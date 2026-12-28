// "dotnet run"                       logic checks, no camera or models needed
// "dotnet run models images"         also measures matching and printed-photo attacks on
//                                    a folder of pictures with a pairs.csv (a,b,same).
// "dotnet run models --videos dir"   replays clips of people turning their heads through setup and unlock
// "dotnet run models --fakes dir"    replays clips of photos and screens held up to a camera, as if they
//                                    showed the enrolled person
//                                    Add --pairs or --photos to run just one of the two.
using FaceUnlock;
using OpenCvSharp;

int bad = 0;
void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) bad++; }

// --- locked apps ---
{
    double at = 0;
    var locks = new AppGate(() => at);
    var list = new AppLockList { Apps = [new("chat.exe", "Chat")] };
    Check(locks.Front("chat.exe", list) && locks.Front("CHAT.EXE", list), "a locked app asks until it was passed");
    locks.Unlocked("chat.exe");
    Check(!locks.Front("chat.exe", list) && !locks.Front("notes.exe", list), "not while it stays in front, nor for other apps");
    at = 59; Check(!locks.Front("chat.exe", list), "back within the minute: open");
    locks.Front("notes.exe", list); at = 119; Check(locks.Front("chat.exe", list), "away for a minute: asks again");
    locks.Unlocked("chat.exe"); at = 10_000; Check(!locks.Front("chat.exe", list), "time in front doesn't count as away");
    list.Away = AppLockList.Never;
    locks.Front("notes.exe", list); at = 100_000; Check(!locks.Front("chat.exe", list), "only once closed: stays open");
    locks.Closed("chat.exe"); Check(locks.Front("chat.exe", list), "closed: asks again");
    locks.Unlocked("chat.exe"); locks.ForgetAll(); Check(locks.Front("chat.exe", list), "after the PC was locked it asks again");
    list.Away = 0; locks.Unlocked("chat.exe"); locks.Front("notes.exe", list);
    Check(locks.Front("chat.exe", list), "every time");
    var back = AppLockList.From(list.ToBytes());
    Check(back.Apps.Count == 1 && back.Has("Chat.exe") && back.Away == 0, "the list is saved and read back");
    Check(AppLockList.From([1, 2, 3]).Apps.Count == 0 && AppLockList.From("{\"Apps\":null}"u8.ToArray()).Apps.Count == 0, "a broken file locks nothing and doesn't crash");
}

// --- logic, with made-up faces ---
float[] me = Unit(1), stranger = Unit(2);
var t = new Templates { YawFront = 0.02, WidthFront = 1 };
for (int i = 0; i < 4; i++) { t.Front.Add(me); t.Left.Add(me); t.Right.Add(me); }

int GlanceAt(float[] who, params (double yaw, double live)[] frames)
{
    var s = new Scanner(t, 0);
    for (int i = 0; i < frames.Length; i++)
        if (s.Feed(new((i + 1) / 15.0, Make(frames[i].yaw, 0), () => who, Live: () => frames[i].live)) != ScanState.Running) return s.State == ScanState.Passed ? i + 1 : -1;
    return 0;
}
(double, double)[] Hold(double yaw, int n) => [.. Enumerable.Repeat((yaw, 0.0), n)];
(double, double)[] Turn(double from, double to, int n) => [.. Enumerable.Range(1, n).Select(i => (from + (to - from) * i / n, 0.0))];

Check(GlanceAt(me, [.. Enumerable.Repeat((0.02, 8.0), 20)]) == 3, "a glance is enough: no head turn, three frames");
Check(GlanceAt(me, [.. Enumerable.Repeat((0.02, 3.0), 30)]) == 6, "a less clear picture takes a little longer");
Check(GlanceAt(me, [.. Enumerable.Repeat((0.25, 8.0), 20)]) == 3, "also with the head turned away");
Check(GlanceAt(stranger, [.. Enumerable.Repeat((0.02, 8.0), 60)]) == -1, "someone else at a glance: rejected");
Check(GlanceAt(me, [.. Enumerable.Repeat((0.02, -3.0), 240)]) == -1, "looks like a photo: rejected");
Check(GlanceAt(me, [.. Enumerable.Repeat((0.02, 1.5), 60)]) == 24, "a poor picture takes under two seconds, and nothing to do");
Check(GlanceAt(me, [.. Enumerable.Range(0, 60).Select(i => (0.02, i % 4 == 0 ? 6.0 : -6.0))]) <= 0, "a few lucky frames of a photo: not enough");
Check(GlanceAt(me, [.. Enumerable.Repeat((0.02, -7.0), 3), .. Enumerable.Repeat((0.02, 4.0), 40)]) == 0, "looked clearly fake a moment ago: a fair picture isn't enough");
Check(GlanceAt(me, [.. Enumerable.Repeat((0.02, -7.0), 3), .. Enumerable.Repeat((0.02, 8.0), 40)]) is > 3 and <= 15, "but a clear one is, within a second");
Check(GlanceAt(me, [.. Enumerable.Repeat((0.02, -7.0), 3), .. Enumerable.Repeat((0.02, 4.0), 90)]) is > 75 and < 82, "and it's forgotten after five seconds");
{
    ScanState Near(Func<int, bool> close, Func<int, double> live, out Scanner s, out int took)
    {
        s = new Scanner(t, 0);
        for (took = 1; took <= 300; took++) { int k = took; if (s.Feed(new(k / 15.0, Make(0.02, 0), () => me, Live: () => live(k), Close: close(k))) != ScanState.Running) break; }
        return s.State;
    }
    Check(Near(_ => true, _ => 9, out var near, out _) == ScanState.NoFace && !near.Doubt && near.Message == "Move back a little", "a face that fills the picture doesn't count, and isn't a failed try either");
    Check(Near(k => k <= 20, _ => 8, out _, out int back) == ScanState.Passed && back == 23, "moving back a little is enough: three frames later it's open");
    Check(Near(k => k <= 20, k => k <= 20 ? -7 : 4, out _, out int fake) == ScanState.Passed && fake > 75, "but what looked fake up close still counts against it");
    Check(Near(k => k > 1, _ => -3, out var doubt, out _) == ScanState.Rejected && doubt.Doubt, "a picture brought closer after a moment is a failed try");
}
{
    var friend = new Templates { Front = [stranger], Left = [stranger], Right = [stranger], WidthFront = 1, Name = "Friend" };
    ScanState Two(Func<int, float[]> who, out Scanner s)
    {
        s = new Scanner([t, friend], 0);
        for (int i = 0; i < 60 && s.State == ScanState.Running; i++) { int k = i; s.Feed(new((i + 1) / 15.0, Make(0.02, 0), () => who(k), Live: () => 8)); }
        return s.State;
    }
    Check(Two(_ => stranger, out var one) == ScanState.Passed && one.Who == friend, "a second face opens it too, and it knows whose it is");
    Check(Two(_ => Unit(3), out _) == ScanState.Rejected, "someone who isn't either of them: rejected");
}
{
    // A look that hardly matches: 0.45 with the setup.
    float[] Like(double score, int seed)
    {
        var o = Unit(seed);
        double d = Templates.Dot(o, me);
        var side = Templates.Normalise([.. o.Zip(me, (a, b) => (float)(a - d * b))]);
        return [.. me.Zip(side, (a, b) => (float)(score * a + Math.Sqrt(1 - score * score) * b))];
    }
    var mine = Templates.FromBytes(t.ToBytes())!;
    var now = Like(0.45, 7);
    Check(mine.Score(now) < Scanner.MatchThreshold && mine.Learn([now, now, now, me]) && mine.Score(now) > 0.9, "it learns how you look today, and then matches at once");
    var far = Like(0.35, 8);
    Check(!mine.Learn([far, far, far]), "but not from a face too unlike the setup");
    for (int i = 0; i < 20; i++) { var x = Like(0.45, 100 + i); mine.Learn([x, x, x]); }
    Check(mine.Learned.Count == 24 && mine.Front.Count == t.Front.Count, "it keeps only the newest, and the setup itself stays");
}
// The rules for watching by itself.
{
    WatchState Run(Watcher w, double seconds, Func<double, float[]?> who, Func<double, double> lastInput, List<double>? passed = null)
    {
        for (double time = 0; time < seconds && w.State == WatchState.Watching; time += 1 / 15.0)
        {
            var v = who(time);
            if (w.Feed(new(time, v == null ? null : Make(0.02, 0), () => v!, Live: () => 8), lastInput(time)) == WatchState.Passed) passed?.Add(time);
        }
        return w.State;
    }
    int saved = 0;
    Watcher New(int fails = 0) { saved = fails; return new(at => new Scanner(t, at), fails, 5, n => saved = n); }
    var at = new List<double>();
    Check(Run(New(), 60, _ => me, _ => -0.5) == WatchState.Watching, "signing out while sitting there doesn't sign you in again");
    Check(Run(new Watcher(x => new Scanner(t, x), 0, 5, _ => { }, readyAt: 1.5), 30, _ => me, _ => -0.5, at) == WatchState.Passed && at[^1] is > 1.5 and < 1.9, "still sitting there after locking: it leaves a second and a half, then unlocks");
    var doubt = new Watcher(x => new Scanner(t, x), 0, 5, n => saved = n, readyAt: 0);
    saved = 0;
    for (double time = 0; time < 100; time += 1 / 15.0) doubt.Feed(new(time, Make(0.02, 0), () => me, Live: () => -3), -0.5);
    Check(doubt.State == WatchState.Watching && saved is >= 2 and <= 4, "a photo held up counts as failed tries, once per half minute");
    Check(Run(New(), 60, _ => me, x => x < 5 ? 1.5 : 5, at) == WatchState.Passed && at[^1] < 5.6, "a key press then unlocks in about half a second");
    Check(Run(New(), 60, x => x is > 4 and < 20 ? null : me, _ => -0.5, at) == WatchState.Passed && at[^1] is > 20 and < 20.6, "so does walking away and coming back");
    var turned = new Watcher(x => new Scanner(t, x), 0, 5, _ => { }, yawFront: 0.02);
    double when = 0;
    for (double time = 0; time < 30 && turned.State == WatchState.Watching; time += 1 / 15.0)
        if (turned.Feed(new(time, Make(time is > 6 and < 8 ? 0.4 : 0.02, 0), () => time is > 6 and < 8 ? stranger : me, Live: () => 8), -0.5) == WatchState.Passed) when = time;
    Check(when is > 8 and < 9.5, "and so does looking away and back, with no key press");
    Check(Run(new Watcher(x => new Scanner(t, x), 0, 5, _ => { }, readyAt: 0), 5, _ => me, _ => -0.5, at) == WatchState.Passed && at[^1] < 0.6, "a PC that has just started doesn't wait at all");
    var far = new Watcher(x => new Scanner(t, x), 0, 5, _ => { }, readyAt: 0);
    for (double time = 0; time < 5; time += 1 / 15.0) far.Feed(new(time, Make(0.02, 0), () => me, Live: () => 8, Far: true), -0.5);
    Check(far.State == WatchState.Watching, "someone across the room doesn't unlock it");
    Check(Run(New(), 60, x => x < 3 ? null : stranger, _ => -0.5) == WatchState.Watching && saved <= 2, "someone else sitting there for a minute doesn't use up the tries");
    Check(Run(New(), 200, x => x % 10 < 3 ? null : stranger, _ => -0.5) == WatchState.Paused && saved == 5, "five separate tries by someone else pause it");
    {
        var w = New();
        int kept = 0, at7 = 0;
        for (double time = 0; time < 40; time += 1 / 15.0)
        {
            var v = time < 2 ? null : time < 25 ? stranger : null;
            w.Feed(new(time, v == null ? null : Make(0.02, 0), () => v!, Live: () => 8), -0.5);
            if (w.Caught) { kept++; if (time < 7) at7++; }
        }
        Check(kept == 1 && at7 == 1, "a stranger is noticed for a picture once per visit, after a few seconds");
        var owner = new Watcher(x => new Scanner(t, x), 0, 5, _ => { }, readyAt: 0);
        bool caught = false;
        for (double time = 0; time < 20; time += 1 / 15.0) { owner.Feed(new(time, Make(0.02, 0), () => me, Live: () => -9), -0.5); caught |= owner.Caught; }
        Check(!caught, "the owner in bad light, or their photo, isn't kept as a stranger");
    }
    var late = new Watcher(x => new Scanner(t, x), 0, 5, _ => { }, lockedAt: -10);
    Check(Run(late, 5, _ => me, _ => -0.5) == WatchState.Passed, "the key press that woke the screen counts, even if it came just before the camera");
    Check(New(5).State == WatchState.Paused, "and it stays paused until another sign-in");
}
{
    var s = new Scanner(t, 0);
    for (int i = 1; i < 300; i++) s.Feed(new(i / 15.0, null, () => me));
    Check(s.State == ScanState.NoFace, "empty room: reported as no face, not as a failed try");
}
{
    var s = new Scanner(t, 0);
    for (int i = 1; i < 30; i++) s.Feed(new(i / 15.0, Make(0.02, 0), () => stranger));
    for (int i = 30; i < 34; i++) s.Feed(new(i / 15.0, Make(0.02, 0), () => me));
    Check(s.State == ScanState.Running, "two seconds of bad frames, then a match: still works");
}
Templates? Learn(IEnumerable<(double Yaw, float[] V)> frames, out string hint)
{
    var e = new Enroller();
    double time = 0;
    foreach (var (yaw, v) in frames) e.Feed(new(time += 1 / 15.0, Make(yaw, 0), () => v), new(0, "DSHOW"));
    hint = e.Hint;
    return e.Result;
}
(double, float[])[] Go(float[] v, params (double, double)[] f) => [.. f.Select(x => (x.Item1, v))];
foreach (double centre in new[] { 0, 0.28, -0.28 })
{
    var r = Learn(Go(me, [.. Hold(centre, 25), .. Turn(centre, centre - 0.3, 12), .. Turn(centre - 0.3, centre + 0.3, 24), .. Hold(centre + 0.3, 6)]), out _);
    Check(r is { IsComplete: true }, $"setup finishes with the webcam {(centre == 0 ? "straight ahead" : centre > 0 ? "off to one side" : "off to the other side")}");
    if (r != null) Check(Templates.FromBytes(r.ToBytes()) is { IsComplete: true }, "  and the saved face reads back");
}
Check(Learn([.. Go(stranger, Hold(0, 2)), .. Go(me, [.. Hold(0, 25), .. Turn(0, 0.3, 12), .. Turn(0.3, -0.3, 24), .. Hold(-0.3, 6)])], out _) is { IsComplete: true }, "setup recovers from bad first frames");
Check(Learn(Go(me, [.. Enumerable.Range(0, 200).Select(i => (0.09 * Math.Sin(i), 0.0)), .. Turn(0, 0.3, 12), .. Turn(0.3, -0.3, 24), .. Hold(-0.3, 6)]), out _) is { IsComplete: true }, "setup copes with a head that never quite holds still");
Check(Learn([.. Go(stranger, Hold(0, 25)), .. Go(me, [.. Hold(0, 60), .. Turn(0, 0.3, 12), .. Turn(0.3, -0.3, 24), .. Hold(-0.3, 6)])], out _) is { } again && again.Score(me) > 0.9 && again.Score(stranger) < 0.5,
    "if it began with the wrong face, it starts over by itself");
Learn(Go(me, Hold(0, 200)), out var stuck);
Check(stuck != "", "waiting for a turn always comes with a hint");
if (args is [var modelDir, "--videos", var videoDir]) return Videos(modelDir, videoDir) + bad;
if (args is [var modelDir2, "--fakes", var fakeDir]) return Fakes(modelDir2, fakeDir) + bad;
if (args.Length < 2) { Console.WriteLine($"{bad} failed"); return bad; }

// --- real pictures ---
var files = Directory.GetFiles(args[1], "*.jpg");
var faces = new System.Collections.Concurrent.ConcurrentDictionary<string, (float[] V, Face F)>();
Cv2.SetNumThreads(1);
Parallel.ForEach(files.Chunk(files.Length / Environment.ProcessorCount + 1), chunk =>
{
    using var engine = new FaceEngine(args[0]);
    foreach (var f in chunk)
    {
        using var m = Cv2.ImRead(f);
        // The labelled person is the one in the middle of the picture.
        var face = engine.Detect(m).MinBy(x => x.Centre.DistanceTo(new Point2f(m.Width / 2f, m.Height / 2f)));
        if (face != null) faces[Path.GetFileNameWithoutExtension(f)] = (engine.Embed(m, face), face);
    }
});
Console.WriteLine($"faces found in {faces.Count} of {files.Length} pictures");
if (args.Contains("--photos")) goto photos;
var same = new List<double>(); var diff = new List<double>();
foreach (var l in File.ReadLines(Path.Combine(args[1], "pairs.csv")).Select(l => l.Split(',')))
    if (faces.TryGetValue(l[0], out var a) && faces.TryGetValue(l[1], out var b)) (l[2] == "1" ? same : diff).Add(Templates.Dot(a.V, b.V));
foreach (double th in new[] { 0.363, 0.42, 0.45, 0.50, 0.55 })
    Console.WriteLine($"threshold {th:0.000}: strangers accepted {diff.Count(x => x >= th)}/{diff.Count}, same person refused {same.Count(x => x < th)}/{same.Count}");

if (args.Contains("--pairs")) return bad;
photos:
// Flat pictures of enrolled people, turned in front of the camera like a print or phone.
int tried = 0, passed = 0; object gate = new();
var frontal = faces.Where(f => Math.Abs(f.Value.F.Yaw) < 0.08 && f.Value.F.Box.Width > 70).OrderBy(f => f.Key).Take(48).ToArray();
Parallel.ForEach(frontal.Chunk(frontal.Length / Environment.ProcessorCount + 1), chunk =>
{
    using var engine = new FaceEngine(args[0]);
    foreach (var (name, (v, face)) in chunk)
        foreach (int side in new[] { 1, -1 })
        {
            using var photo = Cv2.ImRead(Path.Combine(args[1], name + ".jpg"));
            // Worst case for us: the picture is the enrolled person at every angle, and they enrolled with a small turn.
            var tpl = new Templates { YawFront = face.Yaw, WidthFront = face.Width, Front = [v], Left = [v], Right = [v] };
            var s = new Scanner(tpl, 0);
            double time = 0;
            for (int i = -40; i < 45 && s.State == ScanState.Running; i++)
            {
                using var frame = TiltPhoto(photo, side * Math.Clamp((i - 6) * 1.8, 0, 65));
                var seen = engine.Detect(frame).FirstOrDefault();
                s.Feed(new(time += 1 / 15.0, seen, () => engine.Embed(frame, seen!), Live: () => engine.Live(frame, seen!)));
            }
            lock (gate) { tried++; if (s.State == ScanState.Passed) passed++; }
        }
});
// These pictures have none of the flaws of a real print or screen, so the photo check mostly misses them.
Console.WriteLine($"flawless flat photo, simulated: {passed} of {tried} attacks got through");
Console.WriteLine($"{bad} logic checks failed");
return bad;

static List<Shot> Read(FaceEngine engine, string file)
{
    using var video = new VideoCapture(file);
    using var full = new Mat();
    using var m = new Mat();
    var list = new List<Shot>();
    double fps = video.Fps;
    // Phone clips are cut down to webcam size and at most 15 frames a second.
    int step = Math.Max(1, (int)Math.Round(fps / 15));
    for (int k = 0; k / fps < 25 && video.Grab(); k++)
    {
        if (k % step != 0 || !video.Retrieve(full) || full.Empty()) continue;
        double s = 480.0 / Math.Min(full.Width, full.Height);
        Cv2.Resize(full, m, new Size(), s, s, InterpolationFlags.Area);
        var o = CameraLoop.See(engine, m, k / fps, engine.Detect(m).FirstOrDefault());
        list.Add(new(o.Time, o.Face, o.Face == null ? null : o.Embed(), o.Dark, o.Small, o.Close, o.Face == null ? 0 : o.Live!()));
    }
    return list;
}
static System.Collections.Concurrent.ConcurrentDictionary<string, List<Shot>> ReadAll(string models, string dir)
{
    var clips = new System.Collections.Concurrent.ConcurrentDictionary<string, List<Shot>>();
    Cv2.SetNumThreads(1);
    Parallel.ForEach(Directory.GetFiles(dir), new ParallelOptions { MaxDegreeOfParallelism = 4 }, file =>
    {
        using var engine = new FaceEngine(models);
        var shots = Read(engine, file);
        if (Environment.GetEnvironmentVariable("DUMP") is { } d) File.WriteAllText(Path.Combine(d, Path.GetFileNameWithoutExtension(file) + ".csv"), string.Join("\n", shots.Where(x => x.F != null).Select(x => FormattableString.Invariant($"{x.T:0.000},{x.Live:0.00},{x.F!.Yaw:0.000},{x.F.Box.Width:0}"))));
        if (shots.Count(x => x.F != null) > 10) clips[Path.GetFileNameWithoutExtension(file)] = shots;
    });
    return clips;
}
// Every place in the clip where a scan could start: how each one ends, and after how long.
static List<(Scanner S, double Took)> Scans(Templates t, List<Shot> clip)
{
    var all = new List<(Scanner, double)>();
    for (double from = 0; from < clip[^1].T - 1.5; from += 0.5)
    {
        var s = new Scanner(t, from);
        double end = from;
        foreach (var c in clip.Where(c => c.T >= from)) { end = c.T; if (s.Feed(c.Seen) != ScanState.Running) break; }
        all.Add((s, end - from));
    }
    return all;
}

// Each clip shows one person turning to both sides. Setup must finish (the clip may play twice, for
// clips that start mid-turn), its owner must be able to unlock, and nobody else may.
static int Videos(string models, string dir)
{
    var clips = ReadAll(models, dir);
    int failed = 0, others = 0, tries = 0, learned = 0;
    foreach (var (name, clip) in clips.OrderBy(c => c.Key))
    {
        double length = clip[^1].T + 0.1;
        var twice = clip.Concat(clip.Select(c => c with { T = c.T + length })).ToList();
        var e = new Enroller();
        double done = 0;
        foreach (var c in twice) { e.Feed(c.Seen, new(0, "DSHOW")); if (e.Result != null) { done = c.T; break; } }
        if (e.Result is not { } t) { failed++; Console.WriteLine($"FAIL {name}: setup stuck, {e.Title}, {e.Hint}"); continue; }
        var own = Scans(t, clip);
        var glance = own.Where(x => x.S.State == ScanState.Passed).Select(x => x.Took).Order().ToList();
        if (glance.Count == 0) failed++;
        // What it learns from its owner must not let anybody else in.
        for (double from = 0; from < clip[^1].T - 1.5; from += 0.5)
        {
            var s = new Scanner(t, from);
            foreach (var c in clip.Where(c => c.T >= from)) if (s.Feed(c.Seen) != ScanState.Running) break;
            if (s.State == ScanState.Passed) t.Learn(s.Look);
        }
        learned += t.Learned.Count;
        foreach (var (other, frames) in clips) if (other != name) { var r = Scans(t, frames); tries++; if (r.Any(x => x.S.State == ScanState.Passed)) others++; }
        var seen = clip.Where(c => c.F != null).ToList();
        double Known(Func<Templates, float[], double> score) => seen.Count(c => score(t, c.V!) >= Scanner.MatchThreshold) / (double)seen.Count;
        var runs = Enumerable.Range(0, seen.Count - 4).Select(i => seen.Skip(i).Take(5).Average(c => c.Live)).Order().ToList();
        Console.WriteLine($"     looks real: lowest tenth {runs[runs.Count / 10]:0.0}, middle {runs[runs.Count / 2]:0.0}");
        Console.WriteLine($"{(glance.Count > 0 ? "ok  " : "FAIL")} {name}: setup after {done:0.0}s, looking unlocks {glance.Count} of {own.Count} scans" +
            $"{(glance.Count > 0 ? $", usually in {glance[glance.Count / 2]:0.0}s, slowest {glance[^1]:0.0}s" : "")}," +
            $" frames recognised {Known((q, v) => q.Score(v)):P0} (facing pose only {Known((q, v) => q.ScoreFront(v)):P0})");
    }
    Console.WriteLine($"someone else unlocked {others} of {tries} times, after learning {learned} pictures");
    return failed + others;
}

// Worst case for us: the picture is of the enrolled person and matches at every angle. Tried against
// owners whose webcam gives a clear picture, a poor one, and a face saved before 0.4.
static int Fakes(string models, string dir)
{
    var clips = ReadAll(models, dir);
    foreach (var (owner, usual, low) in new (string, double?, double?)[] { ("clear webcam", 6, 4), ("poor webcam", 2.5, 1.5), ("saved before 0.4", null, null) })
    {
        var glance = new List<string>(); int scans = 0, through = 0, first = 0;
        foreach (var (name, clip) in clips.OrderBy(c => c.Key))
        {
            var seen = clip.Where(c => c.F != null).ToList();
            var middle = seen.OrderBy(c => Math.Abs(c.F!.Yaw)).First();
            var all = seen.Where((_, i) => i % 5 == 0).Select(c => c.V!).ToList();
            var t = new Templates { YawFront = middle.F!.Yaw, WidthFront = middle.F.Width, Front = all, Left = all, Right = all, LiveUsual = usual, LiveLow = low };
            var r = Scans(t, clip);
            scans += r.Count; through += r.Count(x => x.S.State == ScanState.Passed);
            if (r[0].S.State == ScanState.Passed) first++;
            if (r.Any(x => x.S.State == ScanState.Passed)) glance.Add($"{name} {r.Count(x => x.S.State == ScanState.Passed)}/{r.Count}");
        }
        Console.WriteLine($"{owner}: of {clips.Count} fake clips, {glance.Count} got through ({string.Join(", ", glance)}), {first} at the first try, {through} of {scans} tries");
    }
    return 0;
}
static float[] Unit(int seed) { var r = new Random(seed); return Templates.Normalise([.. Enumerable.Range(0, 128).Select(_ => (float)(r.NextDouble() - 0.5))]); }
static Face Make(double yaw, double x)
{
    double eyes = 80 * (1 - 0.4 * Math.Abs(yaw)); // a turned head looks a little narrower
    float X(double v) => (float)(280 + v + x);
    return new(new Rect2f(X(-80), 150, 160, 200), [new(X(-eyes / 2), 220), new(X(eyes / 2), 220), new(X(yaw * eyes), 260), new(X(-30), 300), new(X(30), 300)], 0.95f);
}
// A 15 cm wide print held 35 cm from the camera, turned about its upright axis.
static Mat TiltPhoto(Mat photo, double degrees)
{
    double a = degrees * Math.PI / 180, half = 7.5, dist = 35, focal = 1150;
    Point2f P(double x, double y) { double z = dist + x * Math.Sin(a); return new((float)(320 + focal * x * Math.Cos(a) / z), (float)(240 + focal * y / z)); }
    var from = new Point2f[] { new(0, 0), new(photo.Width, 0), new(photo.Width, photo.Height), new(0, photo.Height) };
    using var h = Cv2.GetPerspectiveTransform(from, [P(-half, -half), P(half, -half), P(half, half), P(-half, half)]);
    var o = new Mat();
    Cv2.WarpPerspective(photo, o, h, new Size(640, 480), InterpolationFlags.Linear, BorderTypes.Constant, new Scalar(90, 90, 90));
    return o;
}
sealed record Shot(double T, Face? F, float[]? V, bool Dark, bool Small, bool Close, double Live)
{
    public Observation Seen => new(T, F, () => V!, Dark, Small, () => Live, Close: Close);
}
