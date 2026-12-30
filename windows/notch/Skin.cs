using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What the notch, its bubbles and its pop-ups are made of. How that is painted is in Surface.cs; here it runs over from one into the next.</summary>
public sealed partial class NotchView
{
    /// <summary>The picture behind the notch, without the notch. Null while there is none, and then glass is graphite.</summary>
    public Behind? Beneath { get; set; }
    /// <summary>The two strongest colours of the wallpaper, for when nothing plays.</summary>
    public (SKColor First, SKColor Second)? WallColours { get; set; }
    /// <summary>Whether the picture behind it is needed.</summary>
    public bool Glassy => Surfaces.IsGlass(Settings.Surface) && !Surfaces.Plain;

    SKPoint _underAt;
    /// <summary>Where the middle of the screen's upper edge is for this notch, in dots of the desktop.</summary>
    public void Stands(double middle, double top)
    {
        if (Beneath is { } u) _underAt = new((float)((middle - u.At.X) / u.Scale), (float)((top - u.At.Y) / u.Scale));
    }

    readonly record struct Skin(int Surface, int Gradient, int First, int Second);
    Skin _skin, _skinWas;
    double _skinIn = 1;
    Hue _coverOne = new(default), _coverTwo = new(default);
    SKImage? _coloursOf;
    (SKColor First, SKColor Second) _colours;

    Skin Worn => Surfaces.Real(Settings.Surface, Beneath) is var real && real == 4 ? new(4, Settings.Gradient, Settings.GradientA, Settings.GradientB) : new(real, 0, real == Surfaces.YourWallpaper ? Surfaces.WallpaperTurn : 0, 0);
    /// <summary>The two colours that what plays gives to the surface, or else the wallpaper.</summary>
    public (SKColor First, SKColor Second) SurfaceColours => (_coverOne.Now, _coverTwo.Now);

    void StepSkin(double dt)
    {
        var now = Worn;
        bool atOnce = !_placed || Calm || !Visible;
        // A colour that is being chosen is followed right away.
        if (atOnce || now.Surface == _skin.Surface && now.Gradient == _skin.Gradient) { _skin = now; if (atOnce) _skinIn = 1; }
        else if (now != _skin) (_skinWas, _skin, _skinIn) = (_skin, now, 0);
        if (_skinIn < 1) _skinIn = Fade(_skinIn, 1, dt, 10);

        if (now.Surface != 5) return;
        var art = Music?.Art;
        if (art == null) { _coloursOf = null; _colours = WallColours ?? default; }
        else if (art != _coloursOf) (_coloursOf, _colours) = (art, Surfaces.Strongest(art));
        if (_coverOne.Now.Alpha == 0 || atOnce) (_coverOne, _coverTwo) = (new(_colours.First), new(_colours.Second));
        _coverOne.Step(_colours.First, x => Fade(x, 1, dt, 5));
        _coverTwo.Step(_colours.Second, x => Fade(x, 1, dt, 5));
    }

    /// <summary>Its outline is another one with every frame.</summary>
    bool Reshaping => Target is var t && (!_w.Still(t.W) || !_h.Still(t.H) || !_r.Still(t.R) || Flowing || _island is > 0 and < 1);

    /// <summary>Paints the notch itself, or a bubble beside it.</summary>
    /// <param name="wide">The width of its body, without what reaches out at the top.</param>
    /// <param name="x">How far its middle is from that of the notch.</param>
    void Paint(SKCanvas g, SKPath shape, float wide, float round, double alpha, float x = 0)
    {
        var at = SKRect.Create(_underAt.X + x - wide / 2, _underAt.Y + (float)Lift, wide, shape.Bounds.Height);
        bool moves = Reshaping || x != 0 && (!_drop1.Out.Still(1) && _drop1.Out.X > 0 || !_drop2.Out.Still(1) && _drop2.Out.X > 0);
        void One(Skin s, double a) => Surfaces.Fill(g, shape, new(s.Surface, Settings, at, round, round, _island < 0.35, a, Beneath, s.Surface == 0 ? Backing : _coverOne.Now, _coverTwo.Now, moves) { Light = Ray, Eased = true });
        if (_skinIn < 1) One(_skinWas, alpha);
        One(_skin, alpha * _skinIn);
    }

    /// <summary>The light on the glass turns a little as it opens.</summary>
    float Ray => Surfaces.Daylight + (Calm ? 0 : 0.5f * (float)Math.Clamp(_open, 0, 1));
    /// <summary>It's made of something that moves like a drop.</summary>
    bool Drips => Surfaces.Flows(_skin.Surface) && !Calm;
    /// <summary>The bubbles and the notch are one piece of glass now, that flows together where they are near each other.</summary>
    bool Joined => Surfaces.Flows(_skin.Surface) && _skinIn >= 1 && Beneath != null && Math.Max(_drop1.Out.X, _drop2.Out.X) >= 0.002;

    /// <summary>Paints the notch together with its bubbles.</summary>
    void PaintJoined(SKCanvas g, SKPath shape, float wide, float round, double shadow)
    {
        var all = new List<Surfaces.Piece> { new(shape, wide, 0, round) };
        double near = 0;
        foreach (var d in new[] { _drop1, _drop2 })
        {
            if (d.Out.X < 0.002) continue;
            var (w, h, r, x) = PlaceOf(d);
            all.Add(new(Body(w, h, r), w, x, r));
            near = Math.Max(near, 1 - d.Out.X);
        }
        var at = SKRect.Create(_underAt.X - wide / 2, _underAt.Y + (float)Lift, wide, shape.Bounds.Height);
        Surfaces.Drops(g, [.. all], Lerp(6, 30, Math.Clamp(near, 0, 1)), new(3, Settings, at, round, round, _island < 0.35, 1, Beneath, Moving: Reshaping) { Light = Ray }, shadow);
        for (int i = 1; i < all.Count; i++) all[i].Shape.Dispose();
    }

    /// <summary>How strong second lines are on it now.</summary>
    double SecondLine => Lerp(Surfaces.SecondLine(_skinWas.Surface, _skinWas.Gradient), Surfaces.SecondLine(_skin.Surface, _skin.Gradient), _skinIn);
    double TextShade => Lerp(Surfaces.TextShade(_skinWas.Surface, _skinWas.Gradient), Surfaces.TextShade(_skin.Surface, _skin.Gradient), _skinIn);

    // ---- small pictures of it ----

    /// <summary>A piece of a desktop: light enough to tell the notch from it, and with something in it to see through to.</summary>
    static void Scenery(SKCanvas g, SKRect at, double a)
    {
        using (var sky = Ink(White, a))
        {
            sky.Shader = SKShader.CreateLinearGradient(new(at.Left, at.Top), new(at.Right, at.Bottom), [new(58, 84, 168), new(140, 104, 184), new(236, 138, 112)], SKShaderTileMode.Clamp);
            g.DrawRect(at, sky);
        }
        // With something to see through clear glass, and nothing of it through a frosted one.
        using (var sun = Ink(new(255, 214, 150), a)) g.DrawCircle(at.MidX - 40, at.Top + 24, 15, sun);
        Hill(new(66, 56, 128), -130, 0.75f, 0.2f, 96); Hill(new(48, 44, 104), 52, 0.8f, 0.12f, 88); Hill(new(34, 34, 80), -30, 0.7f, 0.5f, 120);
        void Hill(SKColor colour, float x, float till, float top, float wide)
        {
            using var hill = new SKPath();
            x += at.MidX;
            hill.MoveTo(x - wide, at.Bottom); hill.LineTo(x - 6, at.Top + at.Height * top + 4);
            hill.QuadTo(x, at.Top + at.Height * top - 2, x + 6, at.Top + at.Height * top + 4);
            hill.LineTo(x + wide * till, at.Bottom); hill.Close();
            using var ink = Ink(colour, a); g.DrawPath(hill, ink);
        }
    }

    static Behind? _outside;
    /// <summary>That piece of a desktop, ready to be behind glass. (0, 0) is in the middle of its upper edge.</summary>
    static Behind Preview
    {
        get
        {
            if (_outside != null) return _outside;
            using var s = SKSurface.Create(new SKImageInfo((int)(R - L), (int)PeekRoom));
            Scenery(s.Canvas, SKRect.Create(R - L, PeekRoom), 1);
            using var picture = s.Snapshot();
            return _outside = new(picture, 1) { At = new(L, 0) };
        }
    }

    const float LittleW = 27, LittleH = 21, LittlePitch = 34;

    /// <summary>A row whose choices are small pictures of what they look like. Its name tells which one is chosen, or pointed at.</summary>
    void Pictured(SKCanvas g, int i, Settings.Row row, float cy, double seen)
    {
        var choices = row.Choices!;
        int now = row.Get(Settings), named = now;
        float first = R - 2 - LittleW - (choices.Length - 1) * LittlePitch;
        for (int c = 0; c < choices.Length; c++) if (Pointer != null && Hover(Do.Setting, i * 10 + c) > 0.5) named = c;
        float x = L + 4 + Text.Width(row.Label, 13.5f, SKFontStyleWeight.Normal) + 9;
        Turn(g, "row " + i, choices[named], seen, new SKRect(x, cy - 12, first - 6, cy + 12), (words, k) => Text.Draw(g, words, x, cy + 4.6f, 12, White, k * 0.62, room: first - 10 - x));
        double sits = Spring("switch " + i, row.PlaceOf(now), Pilled).X;
        var ring = SKRect.Create(first + (float)sits * LittlePitch, cy - LittleH / 2, LittleW, LittleH);
        ring.Inflate(2.6f, 2.6f);
        using (var line = Line(White, seen, 1.6)) g.DrawRoundRect(ring, 8.6f, 8.6f, line);
        for (int place = 0; place < choices.Length; place++)
        {
            int c = row.At(place);
            var at = SKRect.Create(first + place * LittlePitch, cy - LittleH / 2, LittleW, LittleH);
            Push(g, at, Do.Setting, i * 10 + c);
            g.Save();
            using var round = new SKRoundRect(at, 6);
            g.ClipRoundRect(round, SKClipOperation.Intersect, true);
            if (row.Label == "Design") LittleBar(g, at, c, seen); else if (row.Label == "Gradient") Little(g, at, 4, c, seen); else Little(g, at, c, Settings.Gradient, seen);
            g.Restore();
            using (var edge = Line(White, seen * (0.18 + 0.3 * Hover(Do.Setting, i * 10 + c)), 1)) g.DrawRoundRect(at, 6, 6, edge);
            g.Restore();
            Spot(SKRect.Create(at.MidX - LittlePitch / 2, cy - 14, LittlePitch, 28), Do.Setting, i * 10 + c);
        }
    }

    readonly Settings _littles = new();
    /// <summary>A surface, or a gradient, no larger than a button.</summary>
    void Little(SKCanvas g, SKRect at, int surface, int gradient, double a)
    {
        (_littles.Gradient, _littles.GradientA, _littles.GradientB, _littles.WallTones, _littles.GlassColor, _littles.GlassOwn) = (gradient, Settings.GradientA, Settings.GradientB, Settings.WallTones, Settings.GlassColor, Settings.GlassOwn);
        using var shape = new SKPath();
        // From a little further away, so that what makes the glasses different fits in.
        const float away = 2.2f;
        bool glass = Surfaces.IsGlass(surface);
        if (glass) { g.Save(); g.Scale(1 / away, 1 / away, at.Left, at.Top); shape.AddRoundRect(SKRect.Create(at.Left, at.Top, at.Width * away, at.Height * away), 6 * away, 6 * away); }
        else shape.AddRect(at);
        var two = _colours.First.Alpha > 0 ? _colours : Track?.Art is { } art && _littleOf != art ? _littleColours = Surfaces.Strongest(_littleOf = art) : _littleColours.First.Alpha > 0 ? _littleColours : WallColours ?? default;
        // Taken from where there is the most to see through to.
        Surfaces.Fill(g, shape, new(surface, _littles, glass ? SKRect.Create((R - L) / 2 - 64, 4, at.Width * away, at.Height * away) : SKRect.Create(118, 6, at.Width, at.Height), glass ? 6 * away : 6, glass ? 6 * away : 6, false, a, Preview, default, two.Second) { First = surface == 0 ? SKColors.Black : two.First });
        if (glass) g.Restore();
    }
    SKImage? _littleOf;
    (SKColor First, SKColor Second) _littleColours;
}
