// The calculator, the speed test and the page about this computer, with a pretend Cloudflare.
using System.Globalization;
using System.Net;
using FaceUnlock.Notch;
using SkiaSharp;

static class ToolPages
{
    /// <summary>Answers like the speed test's server, a little at a time.</summary>
    sealed class Pretend : HttpMessageHandler
    {
        public long Down, Up;
        public int Asked;
        public bool Offline;
        public HttpStatusCode Says = HttpStatusCode.OK;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken stop)
        {
            Interlocked.Increment(ref Asked);
            if (Offline) throw new HttpRequestException("no such host");
            await Task.Delay(5, stop);
            var answer = new HttpResponseMessage(Says);
            if (ask.Method == HttpMethod.Post) Interlocked.Add(ref Up, (await ask.Content!.ReadAsByteArrayAsync(stop)).Length);
            else
            {
                var bytes = long.Parse(ask.RequestUri!.Query.Split('=')[1]);
                Interlocked.Add(ref Down, bytes);
                answer.Content = new ByteArrayContent(new byte[bytes]);
                answer.Headers.Add("Server-Timing", "cfRequestDuration;dur=2.5");
            }
            return answer;
        }
    }

    static List<SpeedReading> Test(Pretend server, SpeedLimits limits, CancellationToken stop = default)
    {
        var all = new List<SpeedReading>();
        SpeedTest.Run(new HttpMessageInvoker(server), r => { lock (all) all.Add(r); }, stop, limits).Wait(20000);
        return all;
    }

    public static void Run(string output, Action<string, bool> check)
    {
        var view = new NotchView { Clock = new DateTime(2026, 12, 26, 20, 41, 0, DateTimeKind.Local) };
        view.Settings.Left = Slot.Clock; view.Settings.Middle = Slot.Nothing; view.Settings.Few = false; view.Settings.Fahrenheit = false;
        using var scratch = SKSurface.Create(new SKImageInfo(520, 440));
        void Wait(double seconds = 1.2)
        {
            for (double t = 0; t < seconds; t += 1 / 60.0) { view.Clock = view.Clock.AddSeconds(1 / 60.0); view.Step(1 / 60.0); scratch.Canvas.ResetMatrix(); scratch.Canvas.Translate(260, 0); view.Draw(scratch.Canvas); }
        }
        void Shot(string name)
        {
            using var s = SKSurface.Create(new SKImageInfo(1000, 700));
            s.Canvas.Clear(new SKColor(150, 160, 175));
            s.Canvas.Translate(500, 0); s.Canvas.Scale(2); view.Draw(s.Canvas);
            using var img = s.Snapshot();
            using var data = img.Encode(SKEncodedImageFormat.Png, 90);
            File.WriteAllBytes(Path.Combine(output, name + ".png"), data.ToArray());
        }
        bool There(Do what, int which) { for (int y = 4; y < 420; y += 4) for (int x = -215; x < 216; x += 4) if (view.HitTest(x, y) is var h && h.What == what && h.Which == which) return true; return false; }
        void Type(string keys) { foreach (var c in keys) view.CalcKey(c); }

        // ---- the grid ----
        view.Open = true; view.Go(Page.Tools); Wait(); Shot("t-grid");
        check("the grid has every tool", view.FoundTools.Count >= 10 && There(Do.Tool, 0));
        view.ToolQuery.Type("sp"); Wait(); Shot("t-grid-search");
        check("the search finds by name", view.FoundTools[0].Name == "Speed test");
        view.Go(Page.Home); Wait(0.3);

        // ---- the calculator ----
        view.Open = true; view.Go(Page.Calc); Wait(); Shot("t-calc-empty");
        check("every key of the calculator can be clicked", view.Page == Page.Calc && Enumerable.Range(0, NotchView.CalcKeys.Length).All(n => There(Do.Calc, n)));
        Type("12*(3+4"); check("the answer shows while typing, with the bracket closed", view.CalcAnswer == "84");
        Type("\r"); check("Enter keeps the sum", view.CalcHistory is [{ Sum: "12*(3+4", Answer: "84" }] && view.CalcLine.Text == "84" && view.CalcCopy(NotchView.CalcNow) == "84");
        Type("+16="); check("a sign goes on from the answer", view.CalcHistory[0].Answer == "100");
        Type("7"); check("a digit begins anew", view.CalcLine.Text == "7");
        Type("C1000*1000="); check("large answers have their thousands apart and can still be used", view.CalcHistory[0].Answer == "1,000,000" && view.CalcLine.Text == "1000000");
        Type("C50%="); check("per cent", view.CalcHistory[0].Answer == "0.5");
        Type("C8+*2="); check("a second sign takes the place of the first", view.CalcHistory[0] is { Sum: "8*2", Answer: "16" });
        Type("C5/0="); check("no answer for dividing by nothing", view.CalcHistory[0].Answer == "16" && view.CalcAnswer == null); Wait(0.5); Shot("t-calc-wrong");
        Type("C9x9÷3\b2="); check("x and ÷ work, and Backspace", view.CalcHistory[0] is { Sum: "9*9/2", Answer: "40.5" });
        check("four answers are kept, and copied by a click", view.CalcHistory.Count == 4 && view.CalcCopy(NotchView.CalcPast) == "40.5" && view.CalcCopy(NotchView.CalcPast + 9) == null);
        view.PutCaret(new(Do.Calc, 0), 0, 0); Type("C1234.5*3-(2+8)"); Wait(); Shot("t-calc");
        check("it has the keyboard, and earlier answers can be clicked", view.Typing == view.CalcLine && There(Do.Calc, NotchView.CalcPast + 3) && There(Do.Calc, NotchView.CalcRub));
        view.Go(Page.Home); check("leaving the page gives the keyboard back", view.Typing == null);
        var was = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new("de-DE");
        Type("C1000,5*2="); var first = view.CalcHistory[0].Answer; Type("+1=");
        check("with a decimal comma", first == "2.001" && view.CalcHistory[0].Answer == "2.002");
        CultureInfo.CurrentCulture = was;

        // ---- the speed test ----
        check("megabits and the middle of the pings", SpeedTest.Mbps(12_500_000, 1) == 100 && SpeedTest.Median([30, 10, 20]) == 20 && SpeedTest.Median([4, 1, 3, 2]) == 2.5 && SpeedTest.ServerTime("cfRequestDuration;dur=12.5") == 12.5 && SpeedTest.ServerTime("x") == 0);
        var quick = new SpeedLimits(Seconds: 1.5, DownBytes: 25_000_000, UpBytes: 2_000_000, Pings: 3, Streams: 4);
        var server = new Pretend();
        var run = Test(server, quick);
        var end = run[^1];
        check("a whole test ends with all three numbers", end is { Stage: SpeedStage.Done, Ping: >= 0, Down: > 0, Up: > 0 });
        check("it never asks for more than its limits", server.Down == quick.DownBytes && server.Up <= quick.UpBytes && server.Up > 0);
        using (var stop = new CancellationTokenSource(150))
            check("it can be stopped", Test(new Pretend(), quick with { DownBytes = long.MaxValue, Seconds = 10 }, stop.Token)[^1].Stage == SpeedStage.Stopped);
        check("without internet it says so", Test(new Pretend { Offline = true }, quick)[^1] is { Stage: SpeedStage.Failed, Wrong: "Can't reach Cloudflare. Are you online?" });
        check("and when Cloudflare has had enough", Test(new Pretend { Says = HttpStatusCode.TooManyRequests }, quick)[^1].Wrong.Contains("Try later"));

        view.Go(Page.Speed); Wait(); Shot("t-speed-idle"); check("a test starts only with Start", There(Do.Speed, 0) && !view.Testing);
        view.SpeedNow = new(SpeedStage.Down, 14, 236.4, Part: 0.55); Wait(); Shot("t-speed-running");
        view.SpeedNow = new(SpeedStage.Done, 14, 241.8, 38.2, 1); Wait(); Shot("t-speed-done");
        view.SpeedNow = new(SpeedStage.Failed, Wrong: "Can't reach Cloudflare. Are you online?"); Wait(); Shot("t-speed-offline");

        // ---- this computer ----
        check("a thermal zone without a sensor is left out", Stats.Warmest([("a", 0), ("b", 3182)], 10) is { } c && Math.Abs(c - 45.05) < 0.01 && Stats.Warmest([("a", 0)], 1) == null && Stats.Warmest(null, 1) == null);
        check("part names are shortened", NotchView.Short("11th Gen Intel(R) Core(TM) i7-1165G7 @ 2.80GHz") == "11th Gen Intel Core i7-1165G7" && NotchView.Short("AMD Ryzen 7 7840U w/ Radeon 780M Graphics") == "AMD Ryzen 7 7840U");
        view.Go(Page.Computer); Wait(); Shot("t-computer-reading");
        view.Load = (0.23, 0.61); view.More = (0.12, 0.04); view.Ssd = true;
        view.Computer = new("AMD Ryzen 7 7840U w/ Radeon 780M Graphics", "AMD Radeon 780M Graphics", 16L << 30, 6L << 30, 953L << 30, 402L << 30, null); Wait(); Shot("t-computer");
        view.Computer = view.Computer with { Celsius = 47.4 }; Wait(); Shot("t-computer-warm");
        view.More = default; view.Computer = view.Computer with { Graphics = "", DiskFree = 20L << 30 }; Wait(); Shot("t-computer-unknown");
    }
}
