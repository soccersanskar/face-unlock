namespace FaceUnlock.Notch;

public enum SunTurn { Dawn, Sunrise, Sunset, Dusk }

/// <summary>When the sun comes and goes at a place, worked out on this PC. Nothing is asked for online.</summary>
public static class Sun
{
    /// <summary>The four moments of that day there, in UTC. In the far north and south some of them don't happen every day.</summary>
    public static IEnumerable<(SunTurn Turn, DateTime At)> Times(double lat, double lon, DateOnly day)
    {
        // Noon by the sun, roughly, is what decides which day it is there.
        var noon = day.ToDateTime(new(12, 0), DateTimeKind.Utc).AddHours(-lon / 15);
        const double r = Math.PI / 180;
        // Dawn and dusk are when it's light enough to see without lamps: the sun is six degrees under the horizon.
        foreach (var (turn, low, side) in new[] { (SunTurn.Dawn, -6.0, -1), (SunTurn.Sunrise, -0.833, -1), (SunTurn.Sunset, -0.833, 1), (SunTurn.Dusk, -6.0, 1) })
        {
            DateTime? at = noon;
            // Each round starts from the time before it, because the sun moves on a little during the day.
            for (int i = 0; i < 4 && at is { } t; i++)
            {
                var (tilt, off) = Stands(t);
                double top = (Math.Sin(low * r) - Math.Sin(lat * r) * Math.Sin(tilt)) / (Math.Cos(lat * r) * Math.Cos(tilt));
                at = Math.Abs(top) > 1 ? null : noon.AddMinutes(-off + side * Math.Acos(top) / r * 4);
            }
            if (at is { } found) yield return (turn, found);
        }
    }

    /// <summary>The first one after now that isn't left out.</summary>
    public static (SunTurn Turn, DateTime At)? Next(double lat, double lon, DateTime utc, Func<SunTurn, bool> counts)
    {
        var day = DateOnly.FromDateTime(utc);
        foreach (var t in Enumerable.Range(-1, 4).SelectMany(i => Times(lat, lon, day.AddDays(i))).Where(t => counts(t.Turn) && t.At > utc).OrderBy(t => t.At)) return t;
        return null;
    }

    /// <summary>How far the sun stands north or south, and how many minutes a sundial is ahead of a clock. The formulas are those of the American weather service.</summary>
    static (double Tilt, double Ahead) Stands(DateTime utc)
    {
        const double r = Math.PI / 180;
        double t = ((utc - DateTime.UnixEpoch).TotalDays + 2_440_587.5 - 2_451_545) / 36_525;
        double far = (280.46646 + t * (36_000.76983 + t * 0.0003032)) % 360, m = 357.52911 + t * (35_999.05029 - 0.0001537 * t), e = 0.016708634 - t * (0.000042037 + 0.0000001267 * t);
        double centre = Math.Sin(m * r) * (1.914602 - t * (0.004817 + 0.000014 * t)) + Math.Sin(2 * m * r) * (0.019993 - 0.000101 * t) + Math.Sin(3 * m * r) * 0.000289;
        double node = (125.04 - 1934.136 * t) * r, seen = (far + centre - 0.00569 - 0.00478 * Math.Sin(node)) * r;
        double slope = (23 + (26 + (21.448 - t * (46.815 + t * (0.00059 - t * 0.001813))) / 60) / 60 + 0.00256 * Math.Cos(node)) * r;
        double y = Math.Pow(Math.Tan(slope / 2), 2), l = far * r;
        double off = 4 / r * (y * Math.Sin(2 * l) - 2 * e * Math.Sin(m * r) + 4 * e * y * Math.Sin(m * r) * Math.Cos(2 * l) - 0.5 * y * y * Math.Sin(4 * l) - 1.25 * e * e * Math.Sin(2 * m * r));
        return (Math.Asin(Math.Sin(slope) * Math.Sin(seen)), off);
    }
}

/// <summary>
/// Which heads-ups are due. Each comes once, and only close to its time, so nothing old turns up after the PC slept. One that
/// can't be shown yet, because something fills the screen, may still come a little later.
/// </summary>
public sealed class Ahead
{
    public const int Usual = 30, Late = 10;
    readonly HashSet<(string What, DateTime At, int Before)> _told = [];

    /// <param name="before">How many minutes before it, each of them once. The one closest to now counts when several are due.</param>
    /// <returns>Whether to tell now. Call <see cref="Told"/> once it was.</returns>
    public bool Due(string what, DateTime at, DateTime utc, params IEnumerable<int> before) => Which(at, utc, before) is { } b && !_told.Contains((what, at, b));

    public void Told(string what, DateTime at, DateTime utc, params IEnumerable<int> before)
    {
        if (_told.Count > 400) _told.Clear();
        if (Which(at, utc, before) is { } b) _told.Add((what, at, b));
    }

    static int? Which(DateTime at, DateTime utc, IEnumerable<int> before)
    {
        double left = (at - utc).TotalMinutes;
        // Its beginning counts for two minutes, and everything before that for ten, but never past the beginning.
        return before.Where(b => b == 0 ? left is <= 0.09 and > -2 : left <= b + 0.09 && left > Math.Max(b - Late, 0.09)).Order().Select(b => (int?)b).FirstOrDefault();
    }
}
