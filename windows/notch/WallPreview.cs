using SkiaSharp;

namespace FaceUnlock.Notch;

// A wallpaper that can move shows that while it's pointed at, in its small picture.
public sealed partial class NotchView
{
    /// <summary>The one that moves now, or that is just calming down.</summary>
    (int Which, WallMotion Scene, SKBitmap Shown, double Time, double Since)? _alive;
    SKImage? _aliveNow;
    /// <summary>Which one had its turn, until something else is pointed at.</summary>
    int _aliveDone = -1;

    static bool CanMove(int which) => (uint)which < (uint)Wallpapers.All.Length && Wallpapers.All[which].Moves.Length > 0;

    /// <summary>Call it once for each frame of the page.</summary>
    void StepAlive(bool unseen, double dt)
    {
        int over = -1;
        if (!unseen && !Calm && WallKind >= 0 && _fan >= 1)
        {
            if (WallLook < 0) { foreach (int i in Wallpapers.Of(_kind)) if (Hover(Do.WallLook, i) > 0.5 && CanMove(i) && Small(i) != null) over = i; }
            else if (Hover(Do.WallSlide) > 0.5 && LargeRests && CanMove(WallLook) && WallsLarge.ContainsKey(WallLook)) over = WallLook;
        }
        if (over != _aliveDone) _aliveDone = -1;
        // It doesn't go on forever when the pointer is only left there.
        if (_alive is { Since: > 25 } old && old.Which == over) _aliveDone = over;
        if (_aliveDone >= 0) over = -1;
        if (_alive == null && over >= 0)
        {
            var small = WallLook >= 0 ? WallsLarge[over] : Small(over)!;
            if (Wallpapers.Motion(over, small, WallLook >= 0 ? 1.3 : 1.7) is { } scene) { scene.Amount = 0; _alive = (over, scene, new SKBitmap(new SKImageInfo(small.Width, small.Height, SKColorType.Bgra8888, SKAlphaType.Opaque)), 40 + over, 0); }
        }
        // The large one has more pixels, so it starts anew.
        if (_alive is { } was && over == was.Which && was.Shown.Width != (WallLook >= 0 ? WallsLarge[over] : Small(over)!).Width) over = -1;
        if (_alive is not { } a) return;
        double much = Math.Clamp(a.Scene.Amount + (a.Which == over ? dt / 0.5 : -dt / 0.25), 0, 1);
        if (unseen || much <= 0 && a.Which != over)
        {
            a.Scene.Dispose();
            a.Shown.Dispose();
            _aliveNow?.Dispose();
            (_alive, _aliveNow) = (null, null);
            return;
        }
        a.Scene.Amount = much;
        double time = a.Time + dt;
        if (a.Scene.Step(time))
        {
            foreach (var r in a.Scene.Changed) a.Scene.Paint(a.Shown.GetPixels() + r.Top * a.Shown.RowBytes + r.Left * 4, a.Shown.RowBytes, r);
            _aliveNow?.Dispose();
            _aliveNow = SKImage.FromBitmap(a.Shown);
        }
        _alive = a with { Time = time, Since = a.Since + dt };
        _fading = true;
    }

    /// <summary>The small picture as it is now.</summary>
    SKImage? Livened(int which) => _alive is { } a && a.Which == which && _aliveNow != null ? _aliveNow : Small(which);

    /// <summary>The small sign on a picture that can move: a play mark in its upper corner.</summary>
    void PlaySign(SKCanvas g, SKRect at, int which, double a)
    {
        if (a < 0.01 || !CanMove(which)) return;
        float x = at.Right - 13, y = at.Top + 12;
        using (var back = Ink(SKColors.Black, a * 0.5)) g.DrawCircle(x, y, 8, back);
        using var mark = new SKPath();
        mark.MoveTo(x - 2.2f, y - 3.8f);
        mark.LineTo(x + 4, y);
        mark.LineTo(x - 2.2f, y + 3.8f);
        mark.Close();
        using var ink = Ink(White, a * 0.96);
        g.DrawPath(mark, ink);
    }

    /// <summary>One of the two tiles for something of their own, with a small picture once there is one.</summary>
    void OwnTile(SKCanvas g, SKRect at, string words, Do what, bool mine, bool hangs, double a)
    {
        Push(g, at, what);
        Plate(g, at, a, 0, what, 0);
        double there = Seen("own there " + what, mine, 9);
        var small = SKRect.Create(at.Left + 7, at.Top + 7, 44, OwnH - 14);
        Hung(g, OwnWall, small, 7, a * there, 0);
        double chosen = Seen("own hangs " + what, hangs);
        if (chosen > 0.01) using (var edge = Line(White, a * chosen, 2)) g.DrawRoundRect(new SKRoundRect(SKRect.Inflate(small, -1, -1), 6), edge);
        Text.Draw(g, words, Lerp(at.Left + 14, small.Right + 11, there), at.MidY + 4.5f, 13, White, a, Semi);
        using var plus = Line(White, a * Lerp(0.7, 1, Hover(what)), 2);
        float x = at.Right - 19;
        g.DrawLine(x - 5.5f, at.MidY, x + 5.5f, at.MidY, plus);
        g.DrawLine(x, at.MidY - 5.5f, x, at.MidY + 5.5f, plus);
        g.Restore();
    }
}
