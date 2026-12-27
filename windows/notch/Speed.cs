using System.Diagnostics;
using System.Globalization;
using System.Net;
using SkiaSharp;

namespace FaceUnlock.Notch;

public enum SpeedStage { Idle, Ping, Down, Up, Done, Stopped, Failed }

/// <summary>Where a speed test is. Speeds are in megabits a second, the ping in milliseconds, and what isn't measured yet is null.</summary>
/// <param name="Part">How far the step is that runs, from 0 to 1.</param>
public sealed record SpeedReading(SpeedStage Stage, double? Ping = null, double? Down = null, double? Up = null, double Part = 0, string Wrong = "");

/// <summary>How long and how much a test may take. It stops at whichever comes first.</summary>
public sealed record SpeedLimits(double Seconds = 8, long DownBytes = 100_000_000, long UpBytes = 30_000_000, int Pings = 8, int Streams = 4);

/// <summary>
/// Measures the connection against Cloudflare's speed test: <c>__down?bytes=n</c> answers with that many bytes, and <c>__up</c> takes
/// what is sent to it.
/// </summary>
public static class SpeedTest
{
    public const string Host = "https://speed.cloudflare.com";
    const int DownPiece = 10_000_000, SmallestUp = 100_000, LargestUp = 4_000_000;
    /// <summary>The start of a transfer is slower than the connection is, so it doesn't count once there is enough after it.</summary>
    const double WarmUp = 1;

    public static double Mbps(long bytes, double seconds) => seconds <= 0 ? 0 : bytes * 8 / seconds / 1e6;

    public static double Median(IReadOnlyList<double> all)
    {
        var sorted = all.Order().ToArray();
        return sorted.Length == 0 ? 0 : (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }

    /// <summary>How long the server itself took, from its Server-Timing header, such as "cfRequestDuration;dur=12.5". 0 if it doesn't say.</summary>
    public static double ServerTime(string header)
    {
        int at = header.IndexOf("dur=", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return 0;
        var number = new string([.. header[(at + 4)..].TakeWhile(c => char.IsAsciiDigit(c) || c == '.')]);
        return double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var ms) ? ms : 0;
    }

    /// <summary>Runs the whole test and reports on the way. It ends in Done, Stopped or Failed, and never throws.</summary>
    public static async Task Run(HttpMessageInvoker web, Action<SpeedReading> report, CancellationToken stop, SpeedLimits? limits = null)
    {
        limits ??= new();
        var now = new SpeedReading(SpeedStage.Ping);
        void Tell(SpeedReading next) => report(now = next);
        try
        {
            Tell(now);
            var times = new List<double>();
            // The first one also connects, so it doesn't count.
            for (int i = 0; i <= limits.Pings; i++)
            {
                using var patience = CancellationTokenSource.CreateLinkedTokenSource(stop);
                patience.CancelAfter(TimeSpan.FromSeconds(8));
                var clock = Stopwatch.StartNew();
                using var answer = await Send(web, new(HttpMethod.Get, $"{Host}/__down?bytes=0"), patience.Token);
                double ms = clock.Elapsed.TotalMilliseconds;
                if (answer.Headers.TryGetValues("Server-Timing", out var said)) ms -= ServerTime(string.Join(",", said));
                if (i > 0) times.Add(Math.Max(0, ms));
                Tell(now with { Part = (i + 1.0) / (limits.Pings + 1) });
            }
            Tell(now with { Stage = SpeedStage.Down, Ping = Median(times), Part = 0 });
            double down = await Transfer(limits, limits.DownBytes, false, web, (speed, part) => Tell(now with { Down = speed, Part = part }), stop);
            Tell(now with { Stage = SpeedStage.Up, Down = down, Part = 0 });
            double up = await Transfer(limits, limits.UpBytes, true, web, (speed, part) => Tell(now with { Up = speed, Part = part }), stop);
            Tell(now with { Stage = SpeedStage.Done, Up = up, Part = 1 });
        }
        catch (Exception) when (stop.IsCancellationRequested) { Tell(now with { Stage = SpeedStage.Stopped }); }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
        {
            var wrong = e is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } ? "Cloudflare has had enough tests for now. Try later."
                : e is HttpRequestException { StatusCode: not null } ? "Cloudflare turned the test down. Try later."
                : "Can't reach Cloudflare. Are you online?";
            Tell(now with { Stage = SpeedStage.Failed, Wrong = wrong });
        }
    }

    static async Task<HttpResponseMessage> Send(HttpMessageInvoker web, HttpRequestMessage ask, CancellationToken stop)
    {
        using (ask)
        {
            var answer = web is HttpClient client ? await client.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, stop) : await web.SendAsync(ask, stop);
            if (answer.IsSuccessStatusCode) return answer;
            using (answer) throw new HttpRequestException("turned down", null, answer.StatusCode);
        }
    }

    /// <summary>Several streams at once, because one alone doesn't fill a fast connection. Returns megabits a second.</summary>
    static async Task<double> Transfer(SpeedLimits limits, long budget, bool up, HttpMessageInvoker web, Action<double?, double> tell, CancellationToken stop)
    {
        using var enough = CancellationTokenSource.CreateLinkedTokenSource(stop);
        enough.CancelAfter(TimeSpan.FromSeconds(limits.Seconds));
        var clock = Stopwatch.StartNew();
        object gate = new();
        long left = budget, moved = 0, early = 0;
        double last = 0, warm = 0, told = 0;
        Exception? failed = null;

        void Count(long bytes)
        {
            lock (gate)
            {
                moved += bytes;
                last = clock.Elapsed.TotalSeconds;
                if (last < Math.Min(WarmUp, limits.Seconds / 4)) (early, warm) = (moved, last);
                if (last - told < 0.1) return;
                told = last;
                tell(Speed(), Math.Clamp(Math.Max(last / limits.Seconds, moved / (double)budget), 0, 1));
            }
        }
        double Speed() => warm > 0 && last - warm > warm / 2 ? Mbps(moved - early, last - warm) : Mbps(moved, last);
        // Nothing beyond the budget is ever asked for.
        long Take(long wanted) { lock (gate) { long got = Math.Min(wanted, left); left -= got; return got; } }

        async Task Stream()
        {
            var room = new byte[64 * 1024];
            long piece = up ? SmallestUp : DownPiece;
            try
            {
                while (!enough.IsCancellationRequested && Take(piece) is > 0 and var size)
                {
                    if (up)
                    {
                        double from = clock.Elapsed.TotalSeconds;
                        using var answer = await Send(web, new(HttpMethod.Post, $"{Host}/__up") { Content = new ByteArrayContent(new byte[size]) }, enough.Token);
                        Count(size);
                        // Larger pieces on a fast connection, so that the waiting in between matters less.
                        piece = (long)Math.Clamp(size * 0.5 / Math.Max(0.01, clock.Elapsed.TotalSeconds - from), SmallestUp, LargestUp);
                    }
                    else
                    {
                        using var answer = await Send(web, new(HttpMethod.Get, $"{Host}/__down?bytes={size}"), enough.Token);
                        using var body = await answer.Content.ReadAsStreamAsync(enough.Token);
                        for (int got; (got = await body.ReadAsync(room, enough.Token)) > 0;) Count(got);
                    }
                }
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
            {
                if (!enough.IsCancellationRequested) lock (gate) failed ??= e;
            }
        }

        await Task.WhenAll(Enumerable.Range(0, limits.Streams).Select(_ => Task.Run(Stream)));
        stop.ThrowIfCancellationRequested();
        // A stream that broke doesn't matter while others went on to the end.
        if (moved == 0 || failed != null && left > 0 && !enough.IsCancellationRequested) throw failed ?? new IOException("nothing came through");
        return Speed();
    }
}

// The page of the speed test.
public sealed partial class NotchView
{
    public SpeedReading SpeedNow { get; set; } = new(SpeedStage.Idle);
    public bool Testing => SpeedNow.Stage is SpeedStage.Ping or SpeedStage.Down or SpeedStage.Up;
    double _speedDown, _speedUp, _speedPart;

    double SpeedHeight => PageTop + 196;

    void StepSpeed(double dt)
    {
        var now = SpeedNow;
        bool seen = _open > 0.02 && !Calm;
        _speedDown = seen ? Fade(_speedDown, now.Down ?? 0, dt, 9) : now.Down ?? 0;
        _speedUp = seen ? Fade(_speedUp, now.Up ?? 0, dt, 9) : now.Up ?? 0;
        _speedPart = seen && now.Part >= _speedPart ? Fade(_speedPart, now.Part, dt, 9) : now.Part;
        if (Testing && Page == Notch.Page.Speed) _fading = true;
    }

    void SpeedPage(SKCanvas g, double a)
    {
        ToolBack(g, a);
        Text.Draw(g, "Speed test", L + 2, PageTop + 14, 13, White, a, Semi);
        var now = SpeedNow;
        float wide = (R - L - 16) / 3;
        SpeedTile(g, 0, "Download", now.Down == null ? null : _speedDown, "Mbps", now.Stage == SpeedStage.Down, a);
        SpeedTile(g, 1, "Upload", now.Up == null ? null : _speedUp, "Mbps", now.Stage == SpeedStage.Up, a);
        SpeedTile(g, 2, "Ping", now.Ping, "ms", now.Stage == SpeedStage.Ping, a);

        var words = now.Stage switch
        {
            SpeedStage.Ping => "Measuring the ping",
            SpeedStage.Down => "Downloading",
            SpeedStage.Up => "Uploading",
            SpeedStage.Done => "Done",
            SpeedStage.Stopped => "Stopped",
            SpeedStage.Failed => now.Wrong,
            _ => "Nothing is sent until you press Start"
        };
        Turn(g, "speed", words, a, new SKRect(L, PageTop + 112, R, PageTop + 134), (word, k) =>
            Text.Draw(g, word, -Text.Width(word, 12.5f, Semi) / 2, PageTop + 128, 12.5f, now.Stage == SpeedStage.Failed ? Orange : White, k * 0.75, Semi));

        Pill(g, SKRect.Create(-55, PageTop + 138, 110, 30), Testing ? "Stop" : now.Stage == SpeedStage.Idle ? "Start" : "Again", a, Do.Speed, 0, strong: !Testing);
        var about = "Contacts Cloudflare. Uses up to 130 MB of data.";
        Text.Draw(g, about, -Text.Width(about, 11.5f, SKFontStyleWeight.Normal) / 2, PageTop + 185, 11.5f, White, a * 0.45);

        void SpeedTile(SKCanvas g, int n, string name, double? value, string unit, bool running, double a)
        {
            var at = SKRect.Create(L + n * (wide + 8), PageTop + 26, wide, 82);
            Arrive(g, Notch.Page.Speed, n, p =>
            {
                double k = a * p, on = Seen("speed " + n, running);
                Tile(g, at, 18, k, 0.09 + 0.05 * on);
                Text.Draw(g, name, at.MidX - Text.Width(name, 12, SKFontStyleWeight.Normal) / 2, at.Top + 20, 12, White, k * 0.62);
                var text = value is not { } v ? "–" : v < 10 && unit == "Mbps" ? v.ToString("0.0") : v.ToString("0");
                Text.Draw(g, text, at.MidX - Text.Width(text, 28, Semi) / 2, at.Top + 52, 28, White, k * (value == null ? 0.35 : 1), Semi);
                Text.Draw(g, unit, at.MidX - Text.Width(unit, 11, SKFontStyleWeight.Normal) / 2, at.Top + 67, 11, White, k * 0.45);
                if (on > 0.01)
                {
                    using var rail = Ink(White, k * on * 0.14);
                    using var fill = Ink(Accent, k * on);
                    var bar = SKRect.Create(at.Left + 16, at.Bottom - 10, at.Width - 32, 3);
                    g.DrawRoundRect(bar, 1.5f, 1.5f, rail);
                    g.DrawRoundRect(SKRect.Create(bar.Left, bar.Top, Math.Max(3, bar.Width * (float)_speedPart), 3), 1.5f, 1.5f, fill);
                }
            });
        }
    }
}
