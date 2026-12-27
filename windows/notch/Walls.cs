using SkiaSharp;

namespace FaceUnlock.Notch;

// The wallpapers: a card for each kind, behind it its nine pictures, and each of those large (WallLarge.cs).
public sealed partial class NotchView
{
    /// <summary>Small pictures of the wallpapers, in the order of <see cref="Wallpapers.All"/>, as far as they are read.</summary>
    public SKImage?[] Walls { get; set; } = [];
    /// <summary>The one that is being loaded or put on, or -1.</summary>
    public int Hanging { get; set; } = -1;
    /// <summary>How much of it is here, from 0 to 1.</summary>
    public double Loaded { get; set; }
    /// <summary>A small one of their own picture.</summary>
    public SKImage? OwnWall { get; set; }
    /// <summary>What hangs there from an older version, which had other pictures.</summary>
    public SKImage? OldLook { get; set; }
    /// <summary>The kind of wallpaper that is open, or -1.</summary>
    public int WallKind { get; set { if (value != field) WallLook = -1; if (value >= 0) ToKind(value, _windowed || field >= 0 && _fan > 0.5); field = value; } } = -1;
    int _kind;
    double _fan; // 0 on the first page, 1 with a kind open

    const float OwnH = 44, KindH = 62, KindsTop = StyleTop + OwnH + RowH + 14, PictureH = 70, PicturesTop = StyleTop + 32;
    const int PicturesAcross = 3;
    const string MovesRow = "Wallpapers that move";
    static int KindRows => (Wallpapers.Kinds.Length + PicturesAcross - 1) / PicturesAcross;
    static float KindsBottom => KindsTop + KindRows * (KindH + Gap) - Gap;
    static float PicturesBottom(int kind) => PicturesTop + (Wallpapers.Of(kind).Length + PicturesAcross - 1) / PicturesAcross * (PictureH + Gap) - Gap;
    double WallsHeight => WallLook >= 0 ? LookBottom + 18 : WallKind >= 0 ? PicturesBottom(WallKind) + 34 : KindsBottom + (Settings.WallBefore != "" ? 34 : 16);

    SKImage? Small(int i) => (uint)i < (uint)Walls.Length ? Walls[i] : null;

    /// <summary>A picture that was read just now fades in.</summary>
    double Showing(int i) => Seen("wall read " + i, Small(i) != null, 9);

    void StepWalls(bool unseen, double dt)
    {
        StepAlive(unseen, dt);
        if (unseen && WallKind >= 0) WallKind = -1;
        StepKinds(dt);
        StepLarge(unseen, dt);
        double to = WallKind >= 0 ? 1 : 0;
        if (unseen || Calm) _fan = to;
        else if (_fan != to) { _fan = to > _fan ? Math.Min(to, _fan + dt / 0.55) : Math.Max(to, _fan - dt / 0.45); _fading = true; }
    }

    static double Glide(double x) => x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(2 - 2 * x, 3) / 2;

    static SKRect KindAt(int kind)
    {
        float wide = (R - L - (PicturesAcross - 1) * Gap) / PicturesAcross;
        return SKRect.Create(L + kind % PicturesAcross * (wide + Gap), KindsTop + kind / PicturesAcross * (KindH + Gap), wide, KindH);
    }

    static SKRect PictureAt(int place)
    {
        float wide = (R - L - (PicturesAcross - 1) * Gap) / PicturesAcross;
        return SKRect.Create(L + place % PicturesAcross * (wide + Gap), PicturesTop + place / PicturesAcross * (PictureH + Gap), wide, PictureH);
    }

    /// <summary>A picture that fills its place, with round corners.</summary>
    void Hung(SKCanvas g, SKImage? small, SKRect at, float round, double a, double light, double read = 1)
    {
        if (a < 0.01) return;
        using var shape = new SKRoundRect(at, round);
        using (var empty = Ink(White, a * 0.08)) g.DrawRoundRect(shape, empty);
        if (small == null) return;
        // Smaller versions of a picture are made anew each time it's drawn with them, which takes thirty times as long as drawing it.
        // Down to 0.4 it does without them, and for a tiny one a smaller picture is kept.
        small = Halved(small, at);
        float s = Fill(small, at);
        var where = SKMatrix.CreateScaleTranslation(s, s, at.MidX - small.Width * s / 2, at.MidY - small.Height * s / 2);
        using (var look = small.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear, s < 0.4f ? SKMipmapMode.Linear : SKMipmapMode.None), where))
        using (var paint = Ink(White, a * read)) { paint.Shader = look; g.DrawRoundRect(shape, paint); }
        if (light > 0.01) using (var shine = Ink(White, a * 0.1 * light)) g.DrawRoundRect(shape, shine);
        // A dark picture would run into the black around it.
        using var rim = Line(White, a * read * 0.13, 1);
        g.DrawRoundRect(new SKRoundRect(SKRect.Inflate(at, -0.5f, -0.5f), round - 0.5f), rim);
    }

    static float Fill(SKImage small, SKRect at) => Math.Max(at.Width / small.Width, at.Height / small.Height);

    readonly System.Runtime.CompilerServices.ConditionalWeakTable<SKImage, SKImage> _halves = [];
    /// <summary>The picture, or half of it as often as it takes to still be sharp here on a screen at 200%.</summary>
    SKImage Halved(SKImage picture, SKRect at)
    {
        while (Fill(picture, at) < 0.25f && picture is { Width: > 1, Height: > 1 })
            picture = _halves.GetValue(picture, static p =>
            {
                using var s = SKSurface.Create(new SKImageInfo(p.Width / 2, p.Height / 2));
                using var copy = new SKPaint { BlendMode = SKBlendMode.Src };
                s.Canvas.DrawImage(p, new SKRect(0, 0, p.Width / 2, p.Height / 2), new SKSamplingOptions(SKFilterMode.Linear), copy);
                return s.Snapshot();
            });
        return picture;
    }

    void DeskWalls(SKCanvas g, double a)
    {
        double first = 1 - Ramp(_fan, 0, 0.4), second = Ramp(_fan, 0.45, 0.9);
        var area = new SKRect(-OpenW / 2, StyleTop - 10, OpenW / 2, 460);
        int from = _hot.Count;
        if (first > 0.01) Soft(g, first, 0, 0, area, () => WallKinds(g, a * first));
        if (WallKind >= 0) _hot.RemoveRange(from, _hot.Count - from);
        from = _hot.Count;
        if (_fan > 0) WallPictures(g, a, second);
        if (WallKind < 0) _hot.RemoveRange(from, _hot.Count - from);
    }

    void WallKinds(SKCanvas g, double a)
    {
        float half = (R - L - Gap) / 2;
        SKRect own = SKRect.Create(L, StyleTop, half, OwnH), film = SKRect.Create(L + half + Gap, StyleTop, half, OwnH);
        bool plays = Settings.WallFilm != "", mine = Settings.Wall == "own";
        Arrive(g, Page.Desktop, 0, p =>
        {
            OwnTile(g, own, "Your picture", Do.OwnWall, OwnWall != null && !plays, mine && !plays, a * p);
            OwnTile(g, film, "Your video", Do.WallFilm, OwnWall != null && plays, mine && plays, a * p);
        });
        Spot(own, Do.OwnWall);
        Spot(film, Do.WallFilm);
        Arrive(g, Page.Desktop, 1, p => Option(g, Settings.Find(MovesRow), StyleTop + OwnH + 8 + RowH / 2 - 1, a * p));
        for (int n = 0; n < Wallpapers.Kinds.Length; n++)
        {
            int kind = n;
            var at = KindAt(kind);
            Arrive(g, Page.Desktop, n + 2, p =>
            {
                Push(g, at, Do.WallKind, kind);
                // The open one's picture is on its way to its place among the nine.
                double here = a * p * (kind == _kind && _fan > 0 ? 0 : 1);
                var all = Wallpapers.Of(kind);
                if (all.Length > 0) Hung(g, Small(all[0]), at, 13, here, Hover(Do.WallKind, kind), Showing(all[0]));
                KindName(g, kind, at, here);
                double chosen = Seen("kind " + kind, all.Any(i => Wallpapers.All[i].Id == Settings.Wall));
                if (chosen > 0.01) using (var edge = Line(White, here * chosen, 2)) g.DrawRoundRect(new SKRoundRect(SKRect.Inflate(at, -1, -1), 12), edge);
                g.Restore();
            });
            Spot(at, Do.WallKind, kind);
        }
        double back = Seen("wall back", Settings.WallBefore != "");
        int kept = _hot.Count;
        Quietly(g, "Put my old one back", R - 2, KindsBottom + 22, a * back, Do.OldWall);
        if (Settings.WallBefore == "") _hot.RemoveRange(kept, _hot.Count - kept);
    }

    /// <summary>The name in the corner of a card, on a shade so that it can be read on any picture.</summary>
    static void KindName(SKCanvas g, int kind, SKRect at, double a)
    {
        if (a < 0.01) return;
        using (var shade = new SKPaint { IsAntialias = true, Shader = SKShader.CreateLinearGradient(new(0, at.Bottom - 38), new(0, at.Bottom), [SKColors.Black.WithAlpha(0), SKColors.Black.WithAlpha((byte)(165 * a))], SKShaderTileMode.Clamp) })
        {
            g.Save();
            g.ClipRoundRect(new SKRoundRect(at, 13), SKClipOperation.Intersect, true);
            g.DrawRect(at, shade);
            g.Restore();
        }
        Text.Draw(g, Wallpapers.Kinds[kind], at.Left + 11, at.Bottom - 10, 13, White, a, Semi);
    }

    /// <summary>A kind that is open: its name, a small button for each of the others, and its pictures.</summary>
    void WallPictures(SKCanvas g, double a, double words)
    {
        double grown = Math.Clamp(_grow.X, 0, 1);
        KindHead(g, a, words, 1 - Ramp(grown, 0, 0.5));
        for (int k = 0; k < _kindIn.Length; k++)
        {
            int kind = k;
            double seen = _kindIn[k];
            if (seen < 0.01) continue;
            int from = _hot.Count;
            g.Save();
            g.Translate((float)_kindX[k].X, 0);
            Soft(g, seen, 0, 0, new SKRect(-OpenW / 2 - 30, StyleTop + 16, OpenW / 2 + 30, 460), () => Nine(g, kind, a * seen, words * (1 - Ramp(grown, 0, 0.5))));
            g.Restore();
            if (kind != _kind || WallLook >= 0) _hot.RemoveRange(from, _hot.Count - from);
        }
        if (grown > 0 || WallLook >= 0) Large(g, a, grown);
    }

    /// <summary>The pictures of a kind. They lie on its card at first, and fan out from there.</summary>
    void Nine(SKCanvas g, int kind, double a, double words)
    {
        var all = Wallpapers.Of(kind);
        var card = KindAt(kind);
        double open = kind == _kind ? _fan : 1, rest = 1 - Ramp(_grow.X, 0, 0.5);
        string name = "";
        // The cover comes last, so that it lies on top of the others.
        for (int n = all.Length - 1; n >= 0; n--)
        {
            int i = all[n];
            double late = 0.3 * n / Math.Max(1, all.Length - 1), t = Glide(Ramp(open, late, late + 0.7));
            var to = PictureAt(n);
            var at = new SKRect(Lerp(card.Left, to.Left, t), Lerp(card.Top, to.Top, t), Lerp(card.Right, to.Right, t), Lerp(card.Bottom, to.Bottom, t));
            // The one that is seen large has left its place.
            double there = a * (n == 0 ? 1 : Ramp(t, 0.02, 0.35)) * (kind != _kind || _grow.X <= 0 ? 1 : n == Looked ? 0 : rest);
            Push(g, at, Do.WallLook, i);
            double busy = Seen("wall hangs " + i, Hanging == i);
            Hung(g, Livened(i), at, Lerp(13, 11, t), there, Hover(Do.WallLook, i), Showing(i));
            PlaySign(g, at, i, there * Showing(i) * Ramp(t, 0.6, 1) * (1 - busy));
            if (n == 0) KindName(g, kind, at, there * (1 - Ramp(open, 0, 0.35)));
            if (busy > 0.01) OnItsWay(g, at, there * busy);
            double chosen = Seen("wall " + i, Settings.Wall == Wallpapers.All[i].Id);
            if (chosen > 0.01) using (var edge = Line(White, there * chosen * Ramp(t, 0.5, 1), 2)) g.DrawRoundRect(new SKRoundRect(SKRect.Inflate(at, -1, -1), 10), edge);
            g.Restore();
            Spot(to, Do.WallLook, i);
            if (Hover(Do.WallLook, i) > 0.5) name = Wallpapers.All[i].Name;
        }
        if (name == "") name = all.Where(i => Wallpapers.All[i].Id == Settings.Wall).Select(i => Wallpapers.All[i].Name).FirstOrDefault("");
        float y = PicturesBottom(kind) + 22;
        if (kind == _kind) Turn(g, "wall name", name, a * words, new SKRect(L - 4, y - 16, R + 4, y + 8), (x, k) => Text.Draw(g, x, L + 2, y, 12.5f, White, k * 0.75, room: R - L - 4));
    }

    /// <summary>A small ring that fills while the picture is on its way.</summary>
    void OnItsWay(SKCanvas g, SKRect at, double a)
    {
        using (var dim = Ink(SKColors.Black, a * 0.45)) g.DrawRoundRect(at, 11, 11, dim);
        double full = Ease("wall loaded", Loaded, 10, 0);
        using (var ring = Line(White, a * 0.3, 2.5f)) g.DrawCircle(at.MidX, at.MidY, 11, ring);
        using var done = Line(White, a, 2.5f);
        g.DrawArc(SKRect.Create(at.MidX - 11, at.MidY - 11, 22, 22), -90, (float)(360 * Math.Clamp(full, 0.02, 1)), false, done);
    }
}
