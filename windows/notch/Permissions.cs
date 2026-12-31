using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Whether something may be used: not yet asked, Windows is asking right now, yes, or no.</summary>
public enum Grant { NotYet, Asking, Given, Refused }

/// <summary>One line of the page: what it is, what it's for, and how it stands.</summary>
/// <param name="Said">Said in place of what it's for: what to do while it's asked, or why it's off.</param>
public sealed record Permission(string Key, string Icon, uint From, uint To, string Name, string For, Grant State = Grant.NotYet, string Said = "")
{
    /// <summary>It's a sign-in, and nothing is missing without it. So it doesn't count.</summary>
    public bool Optional { get; init; }
    public string Button { get; init; } = "Allow";
    public string Done { get; init; } = "Allowed";
    /// <summary>What the button does after a no.</summary>
    public string Again { get; init; } = "Open";
    /// <summary>In plain words: what stays on this PC, what leaves it, whether it can be left out, and what Windows shows.</summary>
    public string Detail { get; init; } = "";
}

/// <summary>What this edition asks for. The same list for the first setup, the settings, and wherever one is missing.</summary>
public static class Permissions
{
    public const string Camera = "camera", Notifications = "notifications", Location = "location", Calendar = "calendar";
    public const string SwitchedOff = "Switched off in Windows' settings";
    /// <summary>Windows has no switch of our own for the location, only the ones for everything.</summary>
    public const string LocationOff = "Turn on Location services there";

    /// <summary>How each stands now. Whoever draws them only reads this.</summary>
    public static IReadOnlyList<Permission> Rows { get; set; } = For(Edition.Face, false);

    /// <param name="face">Only face unlock needs the camera from the start. The mirror asks when it's opened.</param>
    /// <param name="calendar">Signing in with Google only works in a build that Google knows.</param>
    public static Permission[] For(bool face, bool calendar) =>
    [
        .. face ? [new Permission(Camera, "photo", 0x6DB3FF, 0x2A6DF5, "Camera", "To unlock with your face, and for the mirror") { Detail = "Pictures are checked on this PC and never uploaded. Your face is kept as numbers. A stranger's picture is kept here 30 days (you can switch that off). Skip it and your PIN still works. Windows may ask you to allow the camera." }] : Array.Empty<Permission>(),
        new(Notifications, "bell", 0xFF8FBD, 0xE8457F, "Notifications", "To show messages of other apps in the notch") { Detail = "Read as they arrive and shown here, never saved or sent. Meanwhile those apps' own pop-ups are held back. Optional. Windows may ask to let FaceNotch see your notifications." },
        new(Location, "globe", 0x6FE39A, 0x1FA957, "Location", "For the weather where you are") { Detail = "Your position, rounded to about 1 km, goes to a weather service (Open-Meteo or MET Norway). If Windows can't find you, your internet address is used instead (ipwho.is or geojs.io). Optional: type a town instead. Windows may ask." },
        .. calendar ? [new Permission(Calendar, "calendar", 0xFF8F8F, 0xE84545, "Google Calendar", "Optional: sign in to see your events") { Optional = true, Button = "Sign in", Done = "Connected", Again = "Try again", Detail = "Read only: it can't change events. They come from Google to this PC, and the sign-in is kept encrypted here. No Windows question: your browser opens, you pick your account (if it warns: Advanced, then Go to FaceNotch) and tick the calendar box." }] : Array.Empty<Permission>()
    ];

    public static Permission? Of(string key) => Rows.FirstOrDefault(r => r.Key == key);

    static long _wanted = -1_000_000;
    /// <summary>Someone is looking at them, so it's worth asking Windows now and then how they stand.</summary>
    public static bool Wanted => Environment.TickCount64 - _wanted < 1500;
    public static void Want() => _wanted = Environment.TickCount64;

    /// <summary>For someone who had the app before: whether anything they use, or could use now, is still missing.</summary>
    /// <param name="read">How Windows has it, whatever the settings say.</param>
    public static bool Missing(Settings s, Func<string, Grant> read, bool? face = null) =>
        (face ?? Edition.Face) && read(Camera) != Grant.Given
        || (s.Alerts || !s.HereSaid) && read(Notifications) != Grant.Given
        || (s.Here || s.Town.Trim() == "" && (s.HomeWeather || s.WeatherPage)) && read(Location) != Grant.Given;
}

/// <summary>The page that asks for them, in a window of its own or in the settings, and the line where one is missing.</summary>
public sealed partial class NotchView
{
    /// <summary>What Do.Permit stands for besides the number of a row.</summary>
    public const int PermitSkip = 90, PermitDone = 91, PermitPage = 92;
    public const float PermitWide = 560, PermitRowH = 66, PermitMoreH = 15.5f;
    const float PermitIn = 34, PermitLead = 20, PermitFoot = 37;
    const string PermitTitle = "Allow what you want to use", PermitMore = "Each one is only for the thing beside it. You can change your mind in Settings at any time.";
    static readonly SKColor PermitGreen = new(0x5F, 0xE5, 0x8C), PermitAmber = new(0xFF, 0xB7, 0x6B), PermitCard = new(0x14, 0x14, 0x18), PermitPlate = new(0x1E, 0x1E, 0x23);

    /// <summary>Other rows than those of this edition. For the tests.</summary>
    public IReadOnlyList<Permission>? PermitRows { get; set; }
    IReadOnlyList<Permission> Permits => PermitRows ?? Permissions.Rows;

    /// <summary>What the keyboard is on.</summary>
    public Hot PermitFocus { get; set; }

    static bool Pressable(Permission p, bool asking) => p.State == Grant.Asking ? p.Optional : p.State != Grant.Given && !asking;

    /// <summary>What the Tab key goes through, from top to bottom.</summary>
    public IReadOnlyList<Hot> PermitStops
    {
        get
        {
            bool asking = Permits.Any(p => p.State == Grant.Asking);
            return [.. Permits.Select((p, i) => (p, i)).Where(x => Pressable(x.p, asking)).Select(x => new Hot(Do.Permit, x.i)), new(Do.Permit, PermitSkip), new(Do.Permit, PermitDone)];
        }
    }

    // ---- the rows ----

    /// <summary>The explanation under a row, in lines as long as the row allows.</summary>
    static List<string> MoreLines(Permission p, float width) => p.Detail == "" ? [] : Text.Wrap(p.Detail, 11.5f, width - 88, 6);
    static float RowHigh(Permission p, float width) => PermitRowH + (p.Detail == "" ? 0 : MoreLines(p, width).Count * PermitMoreH + 4);

    /// <summary>How high the rows are together.</summary>
    public float PermitsHigh => PermitsHighAt(PermitWide - 2 * PermitIn);
    float PermitsHighAt(float width) => Permits.Sum(p => RowHigh(p, width));

    /// <summary>The rows on their plate, from the top of the area. Clicks come back as Do.Permit with the number of the row.</summary>
    public void PermissionsPage(SKCanvas g, SKRect area, double a) => PermissionsPage(g, area, a, _ => 1);

    void PermissionsPage(SKCanvas g, SKRect area, double a, Func<int, double> came)
    {
        if (a < 0.01) return;
        Permissions.Want();
        var all = Permits;
        var plate = SKRect.Create(area.Left, area.Top, area.Width, PermitsHighAt(area.Width));
        using (var back = Ink(PermitPlate, a)) g.DrawRoundRect(plate, PermitLead, PermitLead, back);
        // The next one to give is white. Nothing is while Windows asks, or once only the optional one is left.
        int asking = -1, next = -1;
        for (int i = all.Count - 1; i >= 0; i--) { if (all[i].State == Grant.Asking) asking = i; else if (all[i].State != Grant.Given && !all[i].Optional) next = i; }
        float top = plate.Top;
        for (int i = 0; i < all.Count; i++)
        {
            var at = SKRect.Create(plate.Left, top, plate.Width, RowHigh(all[i], area.Width));
            top = at.Bottom;
            double k = came(i);
            if (k < 0.01) continue;
            if (i < all.Count - 1) using (var line = Line(White, a * k * 0.09, 0.5)) g.DrawLine(at.Left + 18, at.Bottom, at.Right - 18, at.Bottom, line);
            g.Save();
            g.Translate(0, Calm ? 0 : 8 * (1 - (float)k));
            PermitRow(g, all[i], i, at, a * k, asking < 0 && i == next, asking >= 0 && asking != i);
            g.Restore();
        }
    }

    void PermitRow(SKCanvas g, Permission p, int i, SKRect at, double a, bool next, bool rests)
    {
        var more = MoreLines(p, at.Width);
        float left = at.Left + 70;
        for (int n = 0; n < more.Count; n++) Text.Draw(g, more[n], left, at.Top + PermitRowH - 3 + n * PermitMoreH, 11.5f, White, a * 0.5);
        // What is above it is laid out as a row without an explanation.
        at.Bottom = at.Top + PermitRowH;
        var box = SKRect.Create(at.Left + 18, at.MidY - 19, 38, 38);
        using (var tile = new SKPaint { IsAntialias = true, Shader = Slant(box, new(0xFF000000 | p.From), new(0xFF000000 | p.To), a) }) g.DrawRoundRect(box, 10, 10, tile);
        Icon(g, p.Icon, box.MidX, box.MidY, 20, White, a);

        float x = box.Right + 14, end = PermitEnd(g, p, i, at, a, next, rests);
        Text.Draw(g, p.Name, x, at.MidY - 3.4f, 14, White, a, Semi, end - x);
        var words = p.State == Grant.Refused && p.Said == "" ? p.Key == Permissions.Location ? Permissions.LocationOff : Permissions.SwitchedOff : p.Said != "" ? p.Said : p.For;
        bool bad = p.State == Grant.Refused;
        Turn(g, "permit " + p.Key, (bad ? "!" : " ") + words, a, new SKRect(x - 6, at.MidY, end, at.MidY + 28), (said, k) =>
            Text.Draw(g, said[1..], x, at.MidY + 14, 12.5f, said[0] == '!' ? PermitAmber : White, k * (said[0] == '!' ? 1 : 0.62), room: end - x));
    }

    /// <summary>The button of a row, the ring while it's asked, or the tick. Returns where the words beside it have to end.</summary>
    float PermitEnd(SKCanvas g, Permission p, int i, SKRect at, double a, bool next, bool rests)
    {
        string key = "permit " + p.Key;
        double given = Seen(key + " given", p.State == Grant.Given, 11), asked = Seen(key + " asked", p.State == Grant.Asking, 14), rest = Seen(key + " rests", rests, 12), light = Seen(key + " next", next, 12);
        float right = at.Right - 18, y = at.MidY;
        var word = p.State == Grant.Refused ? p.Again : p.Button;
        // It shrinks to a round one, and the ring turns in there.
        float wide = (float)Ease(key + " wide", p.State is Grant.Asking or Grant.Given ? 30 : Text.Width(word, 13, Semi) + 32, 15);
        var pill = SKRect.Create(right - wide, y - 15, wide, 30);
        double button = Ramp(1 - given, 0.45, 1), hover = Hover(Do.Permit, i);
        if (button > 0.01)
        {
            Push(g, pill, Do.Permit, i);
            double plate = 1 - asked;
            using (var back = Ink(White, a * button * Lerp(Lerp(0.122 + 0.1 * hover, 1 - 0.14 * hover, light), 0.05 + 0.08 * hover, 1 - plate) * Lerp(1, 0.6, rest))) g.DrawRoundRect(pill, 15, 15, back);
            if (p.State != Grant.Given) Turn(g, key + " word", word, a * button * Ramp(plate, 0.5, 1) * Lerp(1, 0.4, rest), pill, (w, k) =>
                Text.Draw(g, w, pill.MidX - Text.Width(w, 13, Semi) / 2, y + 4.6f, 13, Mix(White, new SKColor(0x11, 0x11, 0x11), Ramp(light, 0.35, 0.6)), k, Semi));
            if (asked > 0.01) PermitRing(g, pill.MidX, y, a * button * Ramp(asked, 0.4, 1), p.Optional ? hover : 0);
            g.Restore();
            if (Pressable(p, rests)) Spot(SKRect.Inflate(pill, 6, 8), Do.Permit, i);
            if (PermitFocus == new Hot(Do.Permit, i)) PermitRim(g, pill, 15, a * button);
        }
        if (given > 0.01)
        {
            double tick = Ramp(given, 0.25, 1), said = Ramp(given, 0.4, 1);
            float w = Text.Width(p.Done, 13, Semi), slide = Calm ? 0 : 6 * (float)(1 - said);
            Text.Draw(g, p.Done, right - w + slide, y + 4.6f, 13, PermitGreen, a * said, Semi);
            // Drawn like with a pen, in 0.16 seconds, after the button has gone.
            double t = given >= 1 ? 9 : -Math.Log(1 - given) / 11;
            using var path = SKPath.ParseSvgPathData(Icons["tick"].Data)!;
            float s = 17 / 24f, long_ = 19;
            double drawn = Calm ? 1 : Ramp(t, 0.1, 0.1 + 0.16);
            g.Save();
            g.Translate(right - w - 6 - 8.5f, y);
            if (!Calm) s *= 1 + 0.04f * (float)Math.Sin(Math.PI * Ramp(t, 0.26, 0.36));
            g.Scale(s);
            g.Translate(-12, -12);
            using var pen = Line(PermitGreen, a * (Calm ? tick : 1), 2.5);
            if (drawn < 1) pen.PathEffect = SKPathEffect.CreateDash([long_ * (float)drawn, 60], 0);
            if (drawn > 0) g.DrawPath(path, pen);
            g.Restore();
            return right - Math.Max(w + 23, button > 0.01 ? wide : 0) - 14;
        }
        return pill.Left - 14;
    }

    /// <summary>Turns while Windows, or the browser, waits for an answer. One that can be given up has an x under the pointer.</summary>
    void PermitRing(SKCanvas g, float x, float y, double a, double stop)
    {
        _fading |= a > 0.01;
        var box = SKRect.Create(x - 8, y - 8, 16, 16);
        using (var rail = Line(White, a * 0.2, 2)) g.DrawOval(box, rail);
        using var arc = new SKPath();
        // With reduced motion it breathes instead.
        arc.AddArc(box, Calm ? -90 : (float)(_time * 330 % 360), Calm ? 359.9f : 92);
        using (var pen = Line(White, a * (Calm ? 0.45 + 0.35 * Math.Sin(_time * 3) : 0.95), 2)) g.DrawPath(arc, pen);
        Icon(g, "x", x, y, 11, White, a * stop);
    }

    static void PermitRim(SKCanvas g, SKRect at, float round, double a)
    {
        at.Inflate(3, 3);
        using var pen = Line(new SKColor(0x5A, 0xA8, 0xFF), a, 2);
        g.DrawRoundRect(at, round + 3, round + 3, pen);
    }

    /// <summary>A colour that runs over into another, a little slanted, as on all round buttons that are on.</summary>
    static SKShader Slant(SKRect at, SKColor from, SKColor to, double a)
    {
        float lean = (float)Math.Tan(20 * Math.PI / 180) * at.Height / 2, half = Math.Min(lean, at.Width / 2);
        byte alpha = (byte)(255 * Math.Clamp(a, 0, 1));
        return Strand.Along(new(at.MidX - half, at.Top), new(at.MidX + half, at.Bottom), [from.WithAlpha(alpha), to.WithAlpha(alpha)]);
    }

    // ---- where one is missing ----

    /// <summary>Someone wanted notifications just now, and Windows said no. Its row says so instead of a message.</summary>
    public bool AlertsRefused { get; set; }

    /// <summary>
    /// One line for the place of a feature that lacks its permission: what's wrong, and the button that sorts it out.
    /// False, and nothing is drawn, when it isn't missing.
    /// </summary>
    public bool PermissionLine(SKCanvas g, string key, float left, float right, float cy, double a)
    {
        Permissions.Want();
        int i = -1;
        for (int n = 0; n < Permits.Count; n++) if (Permits[n].Key == key) i = n;
        if (i < 0 || Permits[i] is not { State: not Grant.Given } p) return false;
        bool off = p.State == Grant.Refused;
        var word = off ? p.Again : p.Button;
        float w = Text.Width(word, 13, Semi) + 32;
        Turn(g, "lacks " + key, off ? Permissions.SwitchedOff : p.State == Grant.Asking ? "Windows is asking" : p.Name + " isn't allowed yet", a, new SKRect(left, cy - 12, right - w - 8, cy + 12), (said, k) =>
            Text.Draw(g, said, left, cy + 4.8f, 13, off ? PermitAmber : White, k * (off ? 1 : 0.62), room: right - w - 10 - left));
        if (p.State != Grant.Asking) Pill(g, SKRect.Create(right - w, cy - 13, w, 26), word, a, Do.Permit, i, strong: true);
        return true;
    }

    // ---- the window ----

    double _permitAt, _permitSeen;
    /// <summary>It's on its way out.</summary>
    public bool PermitLeaves { get; set; }
    public bool PermitGone => PermitLeaves && _permitSeen <= 0;
    SKImage? _permitBack;
    (float H, float Scale) _permitDrawn;

    static List<string> PermitLines => Text.Wrap(PermitMore, 14, PermitWide - 2 * PermitIn, 3);
    float PermitsTop => PermitIn + 31.5f + 8 + PermitLines.Count * 20 + 20;
    public float PermitHigh => PermitsTop + PermitsHigh + 24 + PermitFoot + 26;
    /// <summary>Room for the shadow: at the sides, above and below.</summary>
    public const float PermitSide = 88, PermitAbove = 50, PermitBelow = 128;

    /// <summary>Moves the page along. Returns whether the next picture will be another one.</summary>
    public bool StepPermit(double dt)
    {
        (_time, _moved, _dt, _fading) = (_time + dt, _moved + dt, dt, false);
        _permitAt += dt;
        _permitSeen = Fade(_permitSeen, PermitLeaves ? 0 : 1, dt, PermitLeaves ? 22 : 12);
        foreach (var turn in _turns.Values) turn.In = Fade(turn.In, 1, dt, 14);
        StepButtons(Pointer is { } p ? PermitHit(p.X, p.Y) : default, dt);
        return _fading || _permitAt < 1 || Permits.Any(r => r.State == Grant.Asking);
    }

    /// <summary>Drawing found something that is on its way.</summary>
    public bool PermitMoves => _fading;

    public Hot PermitHit(double x, double y)
    {
        if (_permitSeen < 0.5 || PermitLeaves) return default;
        for (int i = _hot.Count - 1; i >= 0; i--) if (_hot[i].Area.Contains((float)x, (float)y)) return _hot[i].Hot;
        return default;
    }

    /// <summary>Draws the page with (0, 0) at the corner of the card, at this scale.</summary>
    public void DrawPermit(SKCanvas g, float scale)
    {
        Wear();
        _frame++;
        _hot.Clear();
        float h = PermitHigh;
        double seen = _permitSeen;
        if (seen < 0.005) return;
        if (_permitBack == null || _permitDrawn != (h, scale)) { _permitBack?.Dispose(); _permitBack = PermitBack(h, scale); _permitDrawn = (h, scale); }
        g.Save();
        // Everything on it comes and goes as one.
        if (!Calm) { float s = Lerp(PermitLeaves ? 0.97 : 0.95, 1, seen); g.Scale(s, s, PermitWide / 2, h / 2); }
        if (seen < 1) { using var veil = new SKPaint { Color = White.WithAlpha((byte)(255 * seen)) }; g.SaveLayer(veil); } else g.Save();
        g.DrawImage(_permitBack, SKRect.Create(-PermitSide, -PermitAbove, PermitWide + 2 * PermitSide, h + PermitAbove + PermitBelow), new SKSamplingOptions(SKFilterMode.Linear));

        double Came(int place) => Calm ? 1 : 1 - Math.Pow(1 - Ramp(_permitAt, 0.06 + place * 0.045, 0.5 + place * 0.045), 3);
        void Rise(int place, Action<double> draw) { double k = Came(place); if (k < 0.01) return; g.Save(); g.Translate(0, Calm ? 0 : 8 * (1 - (float)k)); draw(k); g.Restore(); }
        Rise(0, k => Text.Draw(g, PermitTitle, PermitIn, PermitIn + 25.2f, 26, White, k, SKFontStyleWeight.SemiBold));
        Rise(1, k => { for (int i = 0; i < PermitLines.Count; i++) Text.Draw(g, PermitLines[i], PermitIn, PermitIn + 31.5f + 8 + 15 + i * 20, 14, White, k * 0.69); });
        PermissionsPage(g, SKRect.Create(PermitIn, PermitsTop, PermitWide - 2 * PermitIn, PermitsHigh), 1, i => Came(i + 2));

        int last = Permits.Count + 2;
        float foot = h - 26 - PermitFoot, cy = foot + PermitFoot / 2, right = PermitWide - PermitIn;
        Rise(last, k =>
        {
            float skip = Text.Width("Skip", 14, Semi);
            var away = SKRect.Create(PermitIn, foot, skip, PermitFoot);
            PushSmall(g, away.MidX, cy, Do.Permit, PermitSkip);
            Text.Draw(g, "Skip", PermitIn, cy + 5, 14, White, k * Lerp(0.66, 1, Hover(Do.Permit, PermitSkip)), Semi);
            g.Restore();
            Spot(SKRect.Inflate(away, 14, 2), Do.Permit, PermitSkip);
            if (PermitFocus == new Hot(Do.Permit, PermitSkip)) PermitRim(g, SKRect.Inflate(away, 6, -6), 9, k);

            float w = Text.Width("Continue", 14, Semi) + 48;
            var go = SKRect.Create(right - w, foot, w, PermitFoot);
            Push(g, go, Do.Permit, PermitDone);
            using (var blue = new SKPaint { IsAntialias = true, Shader = Slant(go, new(0x5A, 0xA8, 0xFF), new(0x2A, 0x6D, 0xF5), k) }) g.DrawRoundRect(go, PermitFoot / 2, PermitFoot / 2, blue);
            using (var glow = Ink(White, k * 0.12 * Hover(Do.Permit, PermitDone))) g.DrawRoundRect(go, PermitFoot / 2, PermitFoot / 2, glow);
            Text.Draw(g, "Continue", go.Left + 24, cy + 5, 14, White, k, Semi);
            g.Restore();
            Spot(go, Do.Permit, PermitDone);
            if (PermitFocus == new Hot(Do.Permit, PermitDone)) PermitRim(g, go, PermitFoot / 2, k);

            // In the middle of what is between them.
            var needed = Permits.Where(p => !p.Optional).ToList();
            var count = $"{needed.Count(p => p.State == Grant.Given)} of {needed.Count}";
            float mid = (PermitIn + skip + go.Left) / 2, cw = Text.Width(count, 12.5f, SKFontStyleWeight.Normal);
            Turn(g, "permit count", count, k, SKRect.Create(mid - cw, cy - 12, 2 * cw, 24), (said, x) => Text.Draw(g, said, mid - cw / 2, cy + 4.4f, 12.5f, White, x * 0.62));
        });
        g.Restore();
        g.Restore();
    }

    /// <summary>The card and its shadow, which stay as they are, so they're only painted once.</summary>
    static SKImage PermitBack(float h, float scale)
    {
        float w = PermitWide + 2 * PermitSide, all = h + PermitAbove + PermitBelow;
        using var s = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(w * scale), (int)Math.Ceiling(all * scale), SKColorType.Bgra8888, SKAlphaType.Premul));
        var g = s.Canvas;
        g.Clear(SKColors.Black.WithAlpha(0));
        g.Scale(s.PeekPixels().Width / w, s.PeekPixels().Height / all);
        g.Translate(PermitSide, PermitAbove);
        var card = new SKRoundRect(SKRect.Create(PermitWide, h), 28);
        g.Save();
        g.ClipRoundRect(card, SKClipOperation.Difference, true);
        using (var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 40))
        using (var dark = new SKPaint { Color = SKColors.Black.WithAlpha(0xAA), IsAntialias = true, MaskFilter = blur }) g.DrawRoundRect(SKRect.Create(0, 40, PermitWide, h), 28, 28, dark);
        g.Restore();
        using (var back = new SKPaint { Color = PermitCard.WithAlpha(0xF2), IsAntialias = true }) g.DrawRoundRect(card, back);
        using (var rim = Line(White, 0.19, 0.75)) g.DrawRoundRect(SKRect.Create(-0.375f, -0.375f, PermitWide + 0.75f, h + 0.75f), 28.375f, 28.375f, rim);
        return s.Snapshot();
    }

    /// <summary>Lets go of what was kept for the window.</summary>
    public void EndPermit() { _permitBack?.Dispose(); _permitBack = null; }
}
