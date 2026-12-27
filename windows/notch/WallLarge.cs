using SkiaSharp;

namespace FaceUnlock.Notch;

// From kind to kind, and one wallpaper seen large, with its neighbours beside it.
public sealed partial class NotchView
{
    // ---- the kinds ----

    readonly double[] _kindIn = new double[Math.Max(1, Wallpapers.Kinds.Length)];
    readonly Spring[] _kindX = new Spring[Math.Max(1, Wallpapers.Kinds.Length)];
    Spring _kindRing;

    /// <summary>Goes to a kind. If another one is there, the new one comes from the side it lies on. In the middle of that it goes on from where things are.</summary>
    void ToKind(int kind, bool slides)
    {
        if ((uint)kind >= (uint)_kindIn.Length) return;
        if (!slides || !_kindIn.Any(x => x > 0))
        {
            for (int k = 0; k < _kindIn.Length; k++) (_kindIn[k], _kindX[k]) = (k == kind ? 1 : 0, new(0));
            _kindRing = new(kind);
        }
        else if (kind != _kind && _kindIn[kind] < 0.05) _kindX[kind] = new(Calm ? 0 : 24 * Math.Sign(kind - _kind));
        _kind = kind;
        _fading = true;
    }

    void StepKinds(double dt)
    {
        for (int k = 0; k < _kindIn.Length; k++)
        {
            bool on = k == _kind;
            double to = on ? 1 : 0, way = on || Calm ? 0 : 12 * Math.Sign(k - _kind);
            if (_kindIn[k] == 0 && !on) continue;
            if (_kindIn[k] != to) { _kindIn[k] = on ? Math.Min(1, _kindIn[k] + dt / (Calm ? 0.12 : 0.2)) : Math.Max(0, _kindIn[k] - dt / 0.12); _fading = true; }
            if (Calm) _kindX[k] = new(0); else _kindX[k].Step(way, dt, 900, 60);
            _fading |= !_kindX[k].Still(way);
        }
        if (Calm) _kindRing = new(_kind); else _kindRing.Step(_kind, dt, 576, 43.2, 0.002);
        _fading |= !_kindRing.Still(_kind);
    }

    const float DotW = 24, DotH = 16, DotGap = 6;

    /// <summary>The way back with the name of the kind, and at the right a small picture of each kind to go there at once.</summary>
    void KindHead(SKCanvas g, double a, double words, double dots)
    {
        var back = WallLook >= 0 ? new Hot(Do.WallLook, -1) : new Hot(Do.WallKind, -1);
        float cy = StyleTop + 10;
        int over = -1;
        for (int k = 0; k < Wallpapers.Kinds.Length; k++) if (k != _kind && dots > 0.5 && Hover(Do.WallKind, k) > 0.5) over = k;
        var name = Wallpapers.Kinds[over >= 0 ? over : _kind];
        Soft(g, words, 0, 8, new SKRect(-OpenW / 2, StyleTop - 12, OpenW / 2, PicturesTop), () =>
        {
            PushSmall(g, L + 20, cy, back.What, back.Which);
            using (var line = Line(White, a * words * Lerp(0.7, 1, Hover(back.What, back.Which)), 2))
            using (var arrow = new SKPath())
            {
                arrow.MoveTo(L + 9, cy - 6);
                arrow.LineTo(L + 3, cy);
                arrow.LineTo(L + 9, cy + 6);
                g.DrawPath(arrow, line);
            }
            // While another one is pointed at, its name shows here.
            Turn(g, "wall kind", name, a * words, new SKRect(L, StyleTop - 6, L + 150, StyleTop + 26), (x, k) => Text.Draw(g, x, L + 19, StyleTop + 15, 15, White, k * Lerp(1, 0.65, Seen("wall kind other", over >= 0)), Semi));
            g.Restore();
            if (dots < 0.01) return;
            for (int k = 0; k < Wallpapers.Kinds.Length; k++)
            {
                var at = Dot(k);
                var of = Wallpapers.Of(k);
                PushSmall(g, at.MidX, at.MidY, Do.WallKind, k);
                double near = Math.Clamp(1 - Math.Abs(_kindRing.X - k), 0, 1);
                if (of.Length > 0) Hung(g, Small(of[0]), at, 5, a * words * dots * Lerp(0.6 + 0.4 * Hover(Do.WallKind, k), 1, near), 0, Showing(of[0]));
                g.Restore();
            }
            // The ring slides, and stretches a little on its way.
            float x = L + (R - L) - Wallpapers.Kinds.Length * (DotW + DotGap) + DotGap + (float)_kindRing.X * (DotW + DotGap), wide = DotW * (float)(1 + Math.Min(0.12, Math.Abs(_kindRing.V) * 0.02));
            using var ring = Line(White, a * words * dots, 1.6);
            g.DrawRoundRect(SKRect.Inflate(SKRect.Create(x + (DotW - wide) / 2, cy - DotH / 2, wide, DotH), 2.4f, 2.4f), 7, 7, ring);
        });
        Spot(new SKRect(L - 8, StyleTop - 8, L + 40 + Text.Width(Wallpapers.Kinds[_kind], 15, Semi), StyleTop + 26), back.What, back.Which);
        if (dots < 0.5) return;
        for (int k = 0; k < Wallpapers.Kinds.Length; k++) { var at = Dot(k); Spot(new SKRect(at.Left - DotGap / 2, StyleTop - 8, at.Right + DotGap / 2, StyleTop + 26), Do.WallKind, k); }

        SKRect Dot(int k) => SKRect.Create(R - (Wallpapers.Kinds.Length - k) * (DotW + DotGap) + DotGap, cy - DotH / 2, DotW, DotH);
    }

    // ---- one of them, large ----

    /// <summary>The picture that is seen large, or -1.</summary>
    public int WallLook { get; set { if (value >= 0 && field < 0) { _aim = Math.Max(0, Array.IndexOf(Wallpapers.Of(_kind), value)); _slide = new(_aim); if (_grow.X <= 0) _grow = default; } else if (value >= 0 && Wallpapers.Of(_kind) is { Length: > 0 } all && all[InRing(_aim)] != value) _aim = Math.Max(0, Array.IndexOf(all, value)); field = value; _fading = true; } } = -1;
    /// <summary>The pictures of the open kind with more pixels, while one is seen large.</summary>
    public Dictionary<int, SKImage> WallsLarge { get; } = [];

    int _aim; // the place it goes to. The row goes round, so it can be less than 0 or more than there are
    Spring _grow, _slide; // from its place to large, and which one is in the middle
    readonly Dictionary<int, SKImage> _dimmed = [];
    bool _wallHeld;
    double _heldAt, _heldFrom, _heldTo, _rolled, _rolling;

    const float LookW = 268, LookH = 167.5f, LookPitch = LookW * 0.93f + 12, LookBottom = PicturesTop + LookH + 14 + 32;

    /// <summary>The place of the one in the middle.</summary>
    int Looked => InRing((int)Math.Round(_slide.X));
    /// <summary>With only one or two of them there is nothing to go round.</summary>
    bool Rings => Wallpapers.Of(_kind).Length > 2;
    int InRing(int place) => Wallpapers.Of(_kind).Length is > 0 and var all ? Rings ? (place % all + all) % all : Math.Clamp(place, 0, all - 1) : 0;
    bool LargeRests => _grow.X >= 1 && !_wallHeld && _rolling <= 0 && _slide.Still(LookAim);
    int LookAim => _aim;

    void StepLarge(bool unseen, double dt)
    {
        double to = WallLook >= 0 ? 1 : 0;
        if (unseen) _grow = new(to);
        else if (Calm) { double x = _grow.X + Math.Clamp(to - _grow.X, -dt / 0.12, dt / 0.12); _grow = new(Math.Abs(to - x) < 1e-6 ? to : x); }
        else _grow.Step(to, dt, 400, 36, 0.002);
        if (_grow.Still(0) && WallLook < 0)
        {
            foreach (var p in WallsLarge.Values.Concat(_dimmed.Values)) p.Dispose();
            WallsLarge.Clear();
            _dimmed.Clear();
            (_wallHeld, _rolling) = (false, 0);
            return;
        }
        _fading |= !_grow.Still(to);
        int last = Math.Max(0, Wallpapers.Of(_kind).Length - 1);
        if (_wallHeld)
        {
            // It stays under the finger. A row that doesn't go round gives way more and more slowly at its ends.
            double x = _heldFrom - (_heldTo - _heldAt) / LookPitch;
            if (!Rings) x = x < 0 ? x * 0.35 : x > last ? last + (x - last) * 0.35 : x;
            if (dt > 0) _slide.V += ((x - _slide.X) / dt - _slide.V) * Math.Min(1, dt * 30);
            _slide.X = x;
            return;
        }
        if (_rolling > 0)
        {
            if ((_rolling -= dt) <= 0) WallTo(_rolled + 0.3 * Math.Sign(_rolled - LookAim));
            _fading = true;
        }
        double aim = _rolling > 0 ? _rolled : LookAim;
        if (Calm) _slide = new(aim); else _slide.Step(aim, dt, 324, 34.2, 0.0005);
        _fading |= !_slide.Still(aim);
    }

    void WallTo(double place)
    {
        var all = Wallpapers.Of(_kind);
        if (all.Length == 0 || WallLook < 0) return;
        int to = (int)Math.Round(place);
        _aim = Rings ? to : Math.Clamp(to, 0, all.Length - 1);
        WallLook = all[InRing(_aim)];
    }

    public void WallHold(double x)
    {
        if (WallLook < 0) return;
        (_wallHeld, _heldAt, _heldTo, _heldFrom, _rolling) = (true, x, x, _slide.X, 0);
        _fading = true;
    }

    public void WallDrag(double x) { if (_wallHeld) { _heldTo = x; _fading = true; } }

    /// <summary>Let go: it glides on to where it was heading, at most one further. A click on a neighbour brings that one.</summary>
    public void WallDrop()
    {
        if (!_wallHeld) return;
        _wallHeld = false;
        _fading = true;
        int from = LookAim;
        if (Math.Abs(_heldTo - _heldAt) < 4) { if (Math.Abs(_heldAt) > LookW / 2) WallTo(from + Math.Sign(_heldAt)); return; }
        WallTo(Math.Clamp(_slide.X + _slide.V * 0.12, Math.Round(_slide.X) - 1, Math.Round(_slide.X) + 1));
    }

    /// <summary>A wheel goes one further with each notch. A touchpad sends small pieces, and the pictures go along with those.</summary>
    void WallRoll(double notches)
    {
        if (_rolling <= 0) _rolled = LookAim;
        _rolled = Rings ? _rolled - notches : Math.Clamp(_rolled - notches, 0, Math.Max(0, Wallpapers.Of(_kind).Length - 1));
        _rolling = 0.14;
    }

    void Large(SKCanvas g, double a, double grown)
    {
        var all = Wallpapers.Of(_kind);
        if (all.Length == 0) return;
        int middle = Looked;
        double beside = a * Ramp(grown, 0.35, 1), words = a * Ramp(grown, 0.4, 1);
        // The furthest first, so that the middle one lies on top while it grows.
        foreach (int n in Enumerable.Range((int)Math.Floor(_slide.X) - 1, 4).Where(n => Math.Abs(n - _slide.X) < 1.6 && (Rings || n >= 0 && n < all.Length)).OrderByDescending(n => Math.Abs(n - _slide.X)))
        {
            int i = all[InRing(n)];
            double off = n - _slide.X, far = Math.Min(1, Math.Abs(off));
            float s = (float)(1 - 0.14 * far), x = (float)off * LookPitch, cy = PicturesTop + LookH / 2;
            var at = new SKRect(x - LookW / 2 * s, cy - LookH / 2 * s, x + LookW / 2 * s, cy + LookH / 2 * s);
            float round = 16;
            double seen = beside;
            if (InRing(n) == middle)
            {
                seen = a;
                if (Calm) seen = a * grown;
                else
                {
                    var small = PictureAt(middle);
                    double t = _grow.X;
                    at = new SKRect(Lerp(small.Left, at.Left, t), Lerp(small.Top, at.Top, t), Lerp(small.Right, at.Right, t), Lerp(small.Bottom, at.Bottom, t));
                    round = Lerp(11, 16, Math.Clamp(t, 0, 1));
                }
            }
            // Without movement each only fades in where it belongs.
            if (Calm) seen *= Ease($"look {i} at {n - LookAim}", 1, 25, from: 0);
            if (seen < 0.01) continue;
            var picture = Livened(i) is { } alive && alive != Small(i) ? alive : WallsLarge.GetValueOrDefault(i) ?? Small(i);
            Hung(g, picture, at, round, seen, 0, Showing(i));
            if (far > 0.01 && Dimmed(i) is { } dim) Hung(g, dim, at, round, seen * far, 0);
            double busy = Seen("wall hangs " + i, Hanging == i);
            PlaySign(g, at, i, seen * (1 - far) * (1 - busy));
            if (busy > 0.01) OnItsWay(g, at, seen * busy);
        }
        int one = all[InRing(LookAim)];
        float top = PicturesTop + LookH + 14;
        bool hangs = Settings.Wall == Wallpapers.All[one].Id;
        Turn(g, "look name", Wallpapers.All[one].Name, words, new SKRect(L - 4, top, 40, top + 34), (x, k) => Text.Draw(g, x, L + 2, top + 21, 15, White, k, Semi, 200));
        double use = Seen("look use", !hangs, 16);
        const string there = "On your desktop";
        if (use < 0.99) Text.Draw(g, there, R - 2 - Text.Width(there, 13, Semi), top + 20.5f, 13, White, words * (1 - use) * 0.6, Semi);
        if (WallLook >= 0) Spot(new SKRect(-OpenW / 2, PicturesTop, OpenW / 2, PicturesTop + LookH), Do.WallSlide);
        if (use > 0.01)
        {
            int kept = _hot.Count;
            Pill(g, SKRect.Create(R - 146, top, 146, 32), Hanging == one ? "On its way" : "Set as wallpaper", words * use, Do.Wall, one, strong: true);
            if (hangs || WallLook < 0) _hot.RemoveRange(kept, _hot.Count - kept);
        }
    }

    /// <summary>How a neighbour looks: soft and at 60% of its light. Made once, as a blur on every frame would cost more than all the rest.</summary>
    SKImage? Dimmed(int i)
    {
        if (_dimmed.TryGetValue(i, out var made)) return made;
        if ((WallsLarge.GetValueOrDefault(i) ?? Small(i)) is not { } from) return null;
        const int w = 268, h = 168;
        using var s = SKSurface.Create(new SKImageInfo(w, h));
        using var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(3, 3, SKShaderTileMode.Clamp), ColorFilter = SKColorFilter.CreateBlendMode(new SKColor(153, 153, 153), SKBlendMode.Modulate) };
        s.Canvas.DrawImage(from, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        return _dimmed[i] = s.Snapshot();
    }
}
