using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>Asks the view where something is, so that a check says what it is about and still holds when a page is arranged anew.</summary>
static class Where
{
    /// <summary>A point that presses it, its middle if nothing lies over that. Null when it can't be pressed.</summary>
    public static (float X, float Y)? At(this NotchView v, Do what, int which = -1)
    {
        if (which >= 0 && v.SpotOf(what, which) is { } r && v.HitTest(r.MidX, r.MidY) == new Hot(what, which)) return (r.MidX, r.MidY);
        for (int y = 1; y < 560; y += 3) for (int x = -250; x < 251; x += 3) if (v.HitTest(x, y) is var h && h.What == what && (which < 0 || h.Which == which)) return v.SpotOf(what, h.Which) is { } s && v.HitTest(s.MidX, s.MidY) == h ? (s.MidX, s.MidY) : (x, y);
        return null;
    }
    public static bool Can(this NotchView v, Do what, int which = -1) => v.At(what, which) != null;
    public static void PointAt(this NotchView v, Do what, int which = -1) => v.Pointer = v.At(what, which);

    /// <summary>Whether it can be pressed exactly where it is drawn: pointing at it has to light up that very place. It may lie in a row that is lit with it.</summary>
    public static bool Shows(this NotchView v, Do what, int which = -1)
    {
        if (v.At(what, which) is not { } at) return false;
        var area = v.SpotOf(what, v.HitTest(at.X, at.Y).Which)!.Value;
        const int W = 560, H = 580;
        byte[] Picture() { using var b = new SKBitmap(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul)); using var g = new SKCanvas(b); g.Clear(new SKColor(120, 132, 156)); g.Translate(W / 2, 0); v.Draw(g); return b.Bytes; }
        void Go() { for (int i = 0; i < 40; i++) v.Step(1 / 60.0); }
        // The wave of a song would count as lit, so it pauses for this.
        var (was, song) = (v.Pointer, v.Track); if (song != null) v.Track = song with { Playing = false }; v.Pointer = null; for (int i = 0; i < 5; i++) Go(); var calm = Picture(); v.Pointer = at; Go(); var lit = Picture(); (v.Pointer, v.Track) = (was, song); Go();
        int all = 0, inside = 0; double x = 0, y = 0;
        for (int i = 0; i < calm.Length; i += 4)
        {
            if (Math.Abs(calm[i] - lit[i]) + Math.Abs(calm[i + 1] - lit[i + 1]) + Math.Abs(calm[i + 2] - lit[i + 2]) <= 12) continue;
            float px = i / 4 % W - W / 2 + 0.5f, py = i / 4 / W + 0.5f; all++;
            if (SKRect.Inflate(area, 3, 3).Contains(px, py)) { inside++; x += px; y += py; }
        }
        // Much of it in its place, or much of the place lit, and around the middle of it. Of a level only the empty part lights up, so it lies to the right of the middle.
        bool shows = inside > 20 && (inside > all * 0.5 || inside > area.Width * area.Height * 0.5) && Math.Abs(x / inside - area.MidX) < area.Width / (area.Width > 400 ? 2 : 4) + 3 && Math.Abs(y / inside - area.MidY) < area.Height / (area.Height > 80 ? 2 : 4) + 3;
        if (!shows) Console.WriteLine($"       {what} {which}: pressed in {area}, lit {inside} of {all} there, around {x / Math.Max(1, inside):0} {y / Math.Max(1, inside):0}");
        return shows;
    }
}
