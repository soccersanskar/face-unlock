using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// What is on the widgets on the desktop. It's drawn from what the notch knows, and nothing in here moves by itself: a
/// widget is only drawn again once <see cref="WidgetLooks"/> is another one.
/// </summary>
public sealed partial class NotchView
{
    /// <summary>In the order in which they're shown to choose from.</summary>
    public static readonly string[] WidgetKinds = ["clock", "weather", "battery", "pc", "music", "calendar", "todo", "note", "photo", "timer", "week", "worldclock", "performance", "sun", "countdown", "lyrics", "record", "bigdate", "focus", "day", "next", "rings", "network", "disk", "stocks", "usage"];
    public static readonly string[] WidgetNames = ["Clock", "Weather", "Batteries", "This PC", "Music", "Calendar", "To do", "Note", "Photo", "Timer", "This week", "World clock", "Performance", "Sun", "Countdown", "Lyrics", "Record player", "Big date", "Focus timer", "Day gone", "Next event", "PC rings", "Network", "Disk space", "Stocks", "AI usage"];
    public static readonly string[] WidgetSizes = ["Small", "Wide", "Flat"];
    public const float WidgetRound = 28;

    public static SKSize WidgetSize(int size) => size switch { 1 => new(336, 160), 2 => new(336, 128), _ => new(160, 176) };
    /// <summary>The size it comes in at first.</summary>
    public static int WidgetFirst(string kind) => kind switch { "weather" or "music" or "week" or "worldclock" or "sun" or "lyrics" or "network" or "usage" => 1, "todo" => 2, _ => 0 };
    /// <summary>What a widget is made of, its own or that of everything.</summary>
    public int WidgetSurface(Widget w) => Math.Clamp(w.Surface ?? Settings.Surface, 0, Surfaces.Names.Length - 1);

    /// <summary>A widget's outline, with its upper left corner at (0, 0).</summary>
    public static SKPath WidgetShape(float w, float h)
    {
        var p = Island(w, h, Math.Min(WidgetRound, Math.Min(w, h) / 2));
        p.Transform(SKMatrix.CreateTranslation(w / 2, 0));
        return p;
    }

    /// <summary>What it lies on.</summary>
    /// <param name="box">Where it lies on the prepared picture, in points.</param>
    /// <param name="wall">A colour of the wallpaper, for when nothing plays.</param>
    public void DrawWidgetPlate(SKCanvas g, Widget w, SKSize size, SKRect box, object? behind, SKColor wall = default, float turned = 0, bool moving = false)
    {
        if (WidgetBare(w.Kind)) return;
        using var shape = WidgetShape(size.Width, size.Height);
        var (one, two) = WidgetColours(wall);
        Surfaces.Fill(g, shape, new(WidgetSurface(w), Settings, box, WidgetRound, WidgetRound, false, 1, behind, one, two, moving) { Light = Surfaces.Daylight + turned });
        // Its own color stays that color, whatever the surface under it. Glass only shows through a little.
        if (w.Colour >= 0) using (var tint = Ink(ColourFrom(w.Colour), WidgetSurface(w) is 2 or 3 ? 0.92 : 1)) g.DrawPath(shape, tint);
    }

    /// <summary>The cover that gives a widget its colours.</summary>
    public SKImage? WidgetMusic => Music?.Art;
    (SKColor, SKColor) WidgetColours(SKColor wall)
    {
        var one = Music?.Art is { } art ? TintOf(art) : wall;
        return (one, one == default ? default : Beyond_(one));
    }
    public static SKColor ColourOf(SKImage? picture) => picture == null ? default : TintOf(picture);

    /// <summary>The PC first, then what is connected to it and tells how full it is.</summary>
    List<(string Icon, string Name, int Percent)> Charged => [.. Power.Percent is { } p ? [("laptop", "This PC", p)] : Array.Empty<(string, string, int)>(), .. Gadgets.Where(d => d.Battery != null).Select(d => (d.Kind, d.Name, d.Battery!.Value))];

    List<(string Name, double? Part, SKColor Colour)> PcParts
    {
        get
        {
            bool read = Load.Memory > 0;
            var all = new List<(string, double?, SKColor)> { ("Processor", read ? Load.Cpu : null, new(109, 179, 255)), ("Memory", read ? Load.Memory : null, new(177, 151, 255)) };
            if (More.Gpu is { } gpu) all.Add(("Graphics", gpu, new(111, 227, 154)));
            if (More.Disk is { } disk) all.Add((Ssd ? "SSD" : "Drive", disk, new(255, 183, 107)));
            if (all.Count == 2) all.Add(("Graphics", null, new(111, 227, 154)));
            return all;
        }
    }

    List<Meeting> WidgetDays(DateTime now) { var utc = now.ToUniversalTime(); return [.. Meetings.Where(m => m.End > utc && m.Start > utc.AddHours(-12)).Take(3)]; }

    /// <summary>A number that is another one as soon as the widget has to be drawn again.</summary>
    public int WidgetLooks(Widget w, DateTime now)
    {
        var h = new HashCode();
        void Of(params ReadOnlySpan<object?> all) { foreach (var one in all) h.Add(one); }
        Of(w.Kind, w.Size, w.More, WidgetSurface(w), (Settings.GlassColor, Settings.GlassOwn), Surfaces.WallpaperTurn, Settings.Font, Settings.Hours, w.Zoom, w.Colour, w.Ink);
        switch (w.Kind)
        {
            case "clock": Of(now.Date, now.Hour, now.Minute, Settings.ClockFont, Settings.ClockWeight, Settings.DateFont); break;
            case "weather": Of(Weather, TownSet, Weather == null ? 0 : now.Hour); break;
            case "music": Of(Music?.Title, Music?.Artist, Music?.Art, Music?.Playing, Music?.CanNext, Music?.CanPrevious); break;
            case "battery": Of(Power.PluggedIn); foreach (var (icon, name, percent) in Charged.Take(4)) Of(icon, name, percent); break;
            case "pc": foreach (var (name, part, _) in PcParts) Of(name, part is { } x ? (int)Math.Round(x * 100) : -1); break;
            case "calendar": Of(now.Date, Settings.Agenda == "", AgendaState); foreach (var m in WidgetDays(now)) Of(m.Title, m.Start, m.End, EventTime(m, now)); break;
            case "todo": Of(Coming.Count); for (int i = 0; i < Math.Min(4, Coming.Count); i++) Of(Coming[i].Text, Coming[i].When(now)); break;
            case "note": Of(NoteText.Text); break;
            case "timer": Of(Timer.Running, Timer.Paused, Timer.Length, Timer.Active ? Math.Ceiling(Timer.Left(now.ToUniversalTime()).TotalSeconds) : 0); break;
        }
        if (WidgetLooksMore(w, now) is { } more) Of(more);
        if (ExtraLooks(w, now) is { } extra) Of(extra);
        return h.ToHashCode();
    }

    /// <summary>What on it changes as a whole. Digits and signs have their own way to change, so for those nothing has to blend over.</summary>
    public int WidgetBones(Widget w, DateTime now) => w.Kind switch
    {
        "clock" => HashCode.Combine(w, now.Date, Settings.ClockFont, Settings.ClockWeight, Settings.DateFont, Settings.Hours),
        "timer" => HashCode.Combine(w, Timer.Paused, Timer.Active, Timer.Length),
        "battery" => HashCode.Combine(w, string.Join("|", Charged.Take(4).Select(c => c.Item1 + c.Item2))),
        "pc" => HashCode.Combine(w, PcParts.Count),
        "music" => HashCode.Combine(w, Music?.Title, Music?.Artist, Music?.Art, Music?.CanNext, Music?.CanPrevious),
        _ => WidgetBonesMore(w, now) ?? WidgetLooks(w, now)
    };

    /// <summary>When an event is, in a few words.</summary>
    static string EventTime(Meeting m, DateTime now) => m.Start <= now.ToUniversalTime() ? "Now, until " + Times.Digits(m.End.ToLocalTime())
        : m.Start.ToLocalTime().Date == now.Date && m.Start - now.ToUniversalTime() > TimeSpan.FromHours(1) ? $"{Times.Digits(m.Start.ToLocalTime())} to {Times.Digits(m.End.ToLocalTime())}"
        : Agenda.When(m, now) is { Length: > 0 } when ? char.ToUpper(when[0], CultureInfo.CurrentCulture) + when[1..] : "";

    /// <summary>Icons that only the widgets have.</summary>
    static void WidgetIcons()
    {
        if (Icons.ContainsKey("laptop")) return;
        Icons["laptop"] = ("M5 6 L19 6 L19 15.6 L5 15.6 Z M2.8 18.9 L21.2 18.9", false);
        Icons.TryAdd("song", ("M9 17.6 A2.6 2.6 0 1 1 3.8 17.6 A2.6 2.6 0 1 1 9 17.6 L9 6 L19.4 4 L19.4 15.6 M19.4 15.6 A2.6 2.6 0 1 1 14.2 15.6 A2.6 2.6 0 1 1 19.4 15.6", false));
        Icons.TryAdd("picture", ("M4 5 L20 5 L20 19 L4 19 Z M4.4 16.4 L9 11.8 L13 15.6 L15.4 13.6 L19.6 17 M16.6 9 A1.3 1.3 0 1 1 14 9 A1.3 1.3 0 1 1 16.6 9", false));
    }

    static readonly List<(SKImage Of, int W, int H, SKImage Small)> _fitted = [];
    /// <summary>A picture made small once, as making it small takes far longer than drawing it. The last four are kept.</summary>
    static SKImage? Fitted(SKImage picture, int w, int h)
    {
        if (w < 1 || h < 1) return null;
        int at = _fitted.FindIndex(f => f.Of == picture && f.W == w && f.H == h);
        if (at >= 0) return _fitted[at].Small;
        using var s = SKSurface.Create(new SKImageInfo(w, h));
        if (s == null) return null;
        float k = Math.Max((float)w / picture.Width, (float)h / picture.Height), wide = w / k, high = h / k;
        s.Canvas.DrawImage(picture, SKRect.Create((picture.Width - wide) / 2, (picture.Height - high) / 2, wide, high), new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        if (_fitted.Count >= 4) { _fitted[0].Small.Dispose(); _fitted.RemoveAt(0); }
        _fitted.Add((picture, w, h, s.Snapshot()));
        return _fitted[^1].Small;
    }

    /// <summary>A picture of their own, at the size it's needed. Phones write down how they were held instead of turning the picture.</summary>
    public static SKImage? ReadPhoto(string file, int w, int h)
    {
        SKEncodedOrigin held;
        using (var codec = SKCodec.Create(file)) { if (codec == null) return null; held = codec.EncodedOrigin; }
        if (held is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default) return Wallpapers.Read(file, w, h);
        bool lies = held >= SKEncodedOrigin.LeftTop;
        using var read = lies ? Wallpapers.Read(file, h, w) : Wallpapers.Read(file, w, h);
        if (read == null) return null;
        using var s = SKSurface.Create(new SKImageInfo(w, h));
        var m = held switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, w, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, w, -1, 0, h, 0, 0, 1),
            _ => new SKMatrix(0, 1, 0, -1, 0, h, 0, 0, 1)
        };
        s.Canvas.SetMatrix(m);
        s.Canvas.DrawImage(read, 0, 0);
        return s.Snapshot();
    }

    static readonly SKColor Pink = new(255, 157, 192), Yellow = new(255, 210, 122), Green = new(70, 224, 122), Low_ = new(255, 159, 67);
    static readonly SKColor[] PinkLit = [new(255, 126, 176), new(232, 69, 127)];
    static SKColor Charge(int percent) => percent <= 10 ? Red : percent <= 20 ? Low_ : Green;

    /// <summary>Draws what is on a widget, but not what it lies on.</summary>
    /// <param name="spots">Gets what can be clicked. The last one that fits is the one on top.</param>
    public void DrawWidget(SKCanvas g, Widget w, DateTime now, SKImage? photo = null, WidgetTouch? touch = null, List<(SKRect Area, Hot Hot)>? spots = null)
    {
        Wear();
        WidgetIcons();
        var size = WidgetSize(w.Size);
        using var shape = WidgetShape(size.Width, size.Height);
        g.Save();
        g.ClipPath(shape, SKClipOperation.Intersect, true);
        double shade = Text.Shade;
        Text.Shade = w.Kind == "photo" || WidgetBare(w.Kind) || Surfaces.Plain ? 0 : Surfaces.TextShade(WidgetSurface(w), Settings.Gradient);
        touch?.Draws();
        if (w.Ink >= 0 && w.Kind != "photo")
        {
            using var tint = new SKPaint { ColorFilter = SKColorFilter.CreateBlendMode(ColourFrom(w.Ink), SKBlendMode.Modulate) };
            g.SaveLayer(SKRect.Create(size), tint);
            new WidgetPen(this, g, w, size, now, touch, spots).Draw(photo);
            g.Restore();
        }
        else new WidgetPen(this, g, w, size, now, touch, spots).Draw(photo);
        Text.Shade = shade;
        g.Restore();
    }

    /// <summary>One widget being drawn.</summary>
    sealed partial class WidgetPen(NotchView v, SKCanvas g, Widget w, SKSize size, DateTime now, WidgetTouch? touch, List<(SKRect Area, Hot Hot)>? spots)
    {
        const SKFontStyleWeight Plain = SKFontStyleWeight.Normal;
        const float Side = 20;
        readonly float W = size.Width, H = size.Height;
        readonly double _dim = Surfaces.SecondLine(v.WidgetSurface(w), v.Settings.Gradient);
        static CultureInfo Culture => CultureInfo.CurrentCulture;
        bool Small => w.Size == 0;
        bool Flat => w.Size == 2;

        public void Draw(SKImage? photo)
        {
            switch (w.Kind)
            {
                case "day": Day(); break;
                case "next": Next(); break;
                case "rings": Rings(); break;
                case "network": Network(); break;
                case "disk": Disk(); break;
                case "stocks": Stocks(); break;
                case "usage": Usage(); break;
                case "clock": Clock(); break;
                case "weather": Weather(); break;
                case "music": Music(); break;
                case "battery": Batteries(); break;
                case "pc": Pc(); break;
                case "calendar": Calendar(); break;
                case "todo": Todo(); break;
                case "note": Note(); break;
                case "photo": Photo(photo); break;
                case "timer": Timer(); break;
                case "week": Week(); break;
                case "worldclock": Towns(); break;
                case "performance": Busy(); break;
                case "sun": SunToday(); break;
                case "countdown": Until(); break;
                case "lyrics": Sings(); break;
                case "record": Player(); break;
                case "bigdate": BigDate(); break;
                case "focus": Focus(); break;
            }
        }

        // ---- small parts ----

        void All(Do what, int which = 0) => spots?.Add((SKRect.Create(W, H), new(what, which)));
        void Can(SKRect area, Do what, int which = 0) => spots?.Add((area, new(what, which)));
        double Hover(Do what, int which = 0) => touch?.Over.GetValueOrDefault(new(what, which)) ?? 0;
        double Press(Do what, int which = 0) => touch?.Held.GetValueOrDefault(new(what, which)) ?? 0;
        float Grown(Do what, int which = 0) => v.Calm ? 1 : Given(0.08 * Hover(what, which), Press(what, which));

        // What moves needs to know how it was in the last picture. A widget in a preview has no last one.
        /// <summary>A number whose digits roll.</summary>
        void Number(string key, string text, float x, float baseline, float size, double a = 1, SKFontStyleWeight weight = Semi, SKColor? colour = null, int family = -1, int way = 0)
        {
            if (touch == null) Words(text, x, baseline, size, a, weight, 0, colour, family);
            else touch.Hand.Roll(g, key, text, x, baseline, size, colour ?? White, a, weight, family, way);
        }
        void MiddleNumber(string key, string text, float x, float baseline, float size) => Number(key, text, x - Text.Width(text, size, Semi) / 2, baseline, size);
        void RightNumber(string key, string text, float x, float baseline, float size) => Number(key, text, x - Text.Width(text, size, Semi), baseline, size);
        void Sign(string key, string icon, float x, float y, float size, double a = 1)
        {
            if (touch == null) NotchView.Icon(g, icon, x, y, size, White, a); else touch.Hand.Morph(g, key, icon, x, y, size, White, a);
        }

        void Words(string text, float x, float baseline, float size, double a = 1, SKFontStyleWeight weight = Plain, float room = 0, SKColor? colour = null, int family = -1) =>
            Text.Draw(g, text, x, baseline, size, colour ?? White, a, weight, room, family);
        void Middle(string text, float x, float baseline, float size, double a = 1, SKFontStyleWeight weight = Plain, float room = 0, SKColor? colour = null)
        {
            float wide = Text.Width(text, size, weight);
            Words(text, x - (room > 0 ? Math.Min(wide, room) : wide) / 2, baseline, size, a, weight, room > 0 ? room + 1 : 0, colour);
        }
        void Right(string text, float x, float baseline, float size, double a = 1, SKFontStyleWeight weight = Plain, float room = 0, SKColor? colour = null)
        {
            float wide = Text.Width(text, size, weight);
            Words(text, x - (room > 0 ? Math.Min(wide, room) : wide), baseline, size, a, weight, room > 0 ? room + 1 : 0, colour);
        }
        /// <summary>As large as asked for, or smaller if it wouldn't fit.</summary>
        static float Fit(string text, float size, float room, SKFontStyleWeight weight, int family = -1) => size * Math.Min(1, room / Math.Max(1, Text.Width(text, size, weight, family)));

        /// <summary>What it says while there is nothing to show.</summary>
        void Nothing(string icon, string title, string more)
        {
            float x = W / 2, room = W - 2 * Side + 8;
            var lines = Text.Wrap(more, 11.5f, room, 2);
            float tall = 30 + 14 + 17 + 15 * lines.Count, top = (H - tall) / 2;
            NotchView.Icon(g, icon, x, top + 15, 30, White, 0.9);
            Middle(title, x, Base(top + 41, 17, 13), 13, 1, Semi, room);
            for (int i = 0; i < lines.Count; i++) Middle(lines[i], x, Base(top + 59 + i * 15, 15, 11.5f), 11.5f, _dim, Plain, room);
        }

        void Bar(float x, float y, float wide, double part, SKColor colour)
        {
            using (var rail = Ink(White, 0.16)) g.DrawRoundRect(SKRect.Create(x, y, wide, 6), 3, 3, rail);
            if (part <= 0.001) return;
            using var ink = Ink(colour, 1);
            g.DrawRoundRect(SKRect.Create(x, y, Math.Max(6, wide * (float)Math.Min(part, 1)), 6), 3, 3, ink);
        }

        void Pill(SKRect at, string text, Do what, int which = 0, bool strong = false)
        {
            double hover = Hover(what, which);
            g.Save();
            if (v.Calm) hover *= 1 - 0.5 * Press(what, which); else { float s = Given(0.03 * hover, Press(what, which), IsTile(at)); g.Scale(s, s, at.MidX, at.MidY); }
            using (var back = Ink(White, strong ? 1 - 0.14 * hover : 0.14 + 0.1 * hover)) g.DrawRoundRect(at, at.Height / 2, at.Height / 2, back);
            Middle(text, at.MidX, at.MidY + 4.5f, 12.5f, 1, Semi, at.Width - 10, strong ? SKColors.Black : White);
            g.Restore();
            Can(at, what, which);
        }

        // ---- the widgets ----

        void Clock()
        {
            var time = Times.Digits(now);
            int family = v.ClockFont;
            string day = Culture.TextInfo.ToTitleCase(now.ToString("dddd", Culture)), date = now.ToString("M", Culture);
            if (Small)
            {
                Words(day, Side, Base(18, 17, 13), 13, 1, Semi, W - 2 * Side + 6, Pink, v.DateFont);
                float size = Fit(time, 50, W - 2 * Side + 4, v.ClockWeight(50), family);
                Number("clock", time, Side - 2, H / 2 + size * 0.3635f + 1, size, 1, v.ClockWeight(50), null, family, 1);
                Words(date, Side, Base(H - 18 - 17, 17, 13), 13, _dim, Plain, W - 2 * Side + 6, null, v.DateFont);
            }
            else if (Flat)
            {
                float side = Math.Min(108, Math.Max(Text.Width(day, 14, Semi, v.DateFont), Text.Width(date, 13, Plain, v.DateFont)) + 1);
                float size = Fit(time, 70, W - 2 * Side - side - 18, v.ClockWeight(70), family);
                Number("clock", time, Side - 3, H / 2 + size * 0.3635f, size, 1, v.ClockWeight(70), null, family, 1);
                Words(day, W - Side - side, H / 2 - 4, 14, 1, Semi, side + 1, Pink, v.DateFont);
                Words(date, W - Side - side, H / 2 + 15, 13, _dim, Plain, side + 1, null, v.DateFont);
            }
            else
            {
                float size = Fit(time, 84, W - 2 * Side, v.ClockWeight(84), family), wide = Text.Width(time, size, v.ClockWeight(84), family);
                var line = day + ", " + date;
                float small = Math.Clamp(Fit(line, 15, W - 2 * Side, Plain, v.DateFont), 12, 15), across = Math.Min(W - 2 * Side, Text.Width(line, small, Plain, v.DateFont));
                Number("clock", time, (W - wide) / 2, 68 + size * 0.3635f, size, 1, v.ClockWeight(84), null, family, 1);
                Words(line, (W - across) / 2, Base(H - 20 - 20, 20, small), small, _dim + 0.1, Plain, across + 1, null, v.DateFont);
            }
        }

        static string SkyIcon(int code, bool day) => WeatherNow.IconOf(code, day);

        void Weather()
        {
            if (v.Weather is not { } n)
            {
                All(Do.Weather, v.TownSet ? 0 : 1);
                Nothing("weather", v.TownSet ? "Not here yet" : "Weather", v.TownSet ? "It comes with the internet" : "Click to set your town");
                return;
            }
            All(Do.Weather);
            float right = W - Side;
            var today = n.Days.FirstOrDefault();
            string range = today == null ? "" : $"H {today.High:0}°  L {today.Low:0}°", place = n.Place == "" ? "Weather" : n.Place.Split(',')[0], warm = $"{n.Degrees:0}°";
            var offset = n.Offset;
            var ahead = n.Hours.Where(h => h.At > (now.ToUniversalTime() + offset)).ToList();
            if (Small)
            {
                Words(place, Side, Base(18, 17, 13), 13, 1, Semi, W - 2 * Side - 26);
                NotchView.Icon(g, SkyIcon(n.Code, n.Day), right - 10, 29, 24, White, 1);
                Words(warm, Side - 2, Base(38, 46, 42), 42, 1, Semi);
                Words(n.Words, Side, Base(range == "" ? 141 : 124, 17, 13), 13, 1, Semi, W - 2 * Side + 4);
                Words(range, Side, Base(143, 15, 11.5f), 11.5f, _dim, Plain, W - 2 * Side + 4);
                return;
            }
            float first = Flat ? 168 : Side + 11, last = right - (Flat ? 10 : 11);
            if (Flat)
            {
                Words(place, Side, Base(16, 17, 13), 13, 1, Semi, 120);
                Words(warm, Side - 2, Base(34, 44, 40), 40, 1, Semi);
                if (ahead.Count == 0) NotchView.Icon(g, SkyIcon(n.Code, n.Day), right - 14, 34, 28, White, 1);
                Words(n.Words, Side, Base(80, 17, 12.5f), 12.5f, 1, Semi, 126);
                Words(range, Side, Base(96, 15, 11.5f), 11.5f, _dim, Plain, 126);
            }
            else
            {
                Words(place, Side, Base(18, 17, 13), 13, 1, Semi, 190);
                Words(warm, Side - 2, Base(35, 46, 42), 42, 1, Semi);
                NotchView.Icon(g, SkyIcon(n.Code, n.Day), right - 12, 30, 24, White, 1);
                if (range != "") Right(range, right, Base(50, 15, 11.5f), 11.5f, _dim + 0.04, Plain, 150);
            }
            if (ahead.Count == 0) { if (!Flat) Words(n.Words, Side, Base(118, 17, 13), 13, 1, Semi, W - 2 * Side); return; }
            int shown = Math.Min(Flat ? 4 : 6, ahead.Count);
            float top = Flat ? 37 : 89;
            for (int i = 0; i < shown; i++)
            {
                float x = shown == 1 ? first : first + i * (last - first) / (shown - 1);
                Middle(ahead[i].At.ToString(Times.Short.Contains('H') ? "%H" : "%h", Culture), x, Base(top, 15, 11.5f), 11.5f, _dim);
                NotchView.Icon(g, SkyIcon(ahead[i].Code, ahead[i].Day), x, top + 27, 17, White, 1);
                Middle($"{ahead[i].Degrees:0}°", x, Base(top + 39, 15, 12), 12, 1, Semi);
            }
        }

        void Music()
        {
            if (v.Music is not { } t)
            {
                Nothing("song", "Nothing playing", "Your next song shows up here");
                return;
            }
            // Washed in the colour of the cover.
            if (t.Art != null)
            {
                var tint = TintOf(t.Art);
                using var wash = new SKPaint { IsAntialias = true, Shader = Strand.Over(SKRect.Create(W, H), new(0, 0), new(W, H), [tint.WithAlpha(112), Beyond_(tint).WithAlpha(84), Beyond_(tint).WithAlpha(30)], [0, 0.55f, 1]) };
                g.DrawRect(SKRect.Create(W, H), wash);
            }
            All(Do.Page, (int)Page.Home);
            var title = t.Title == "" ? "Playing" : t.Title;
            if (Small)
            {
                Cover(t.Art, SKRect.Create(18, 18, 58, 58), 14);
                Words(title, 18, Base(84, 17, 13), 13, 1, Semi, W - 32);
                Words(t.Artist, 18, Base(101, 15, 11.5f), 11.5f, _dim + 0.08, Plain, W - 32);
                Buttons(t, W / 2, 142, 42, 0.8f);
                return;
            }
            float side = H - 36, x = 18 + side + 16, room = W - Side - x;
            Cover(t.Art, SKRect.Create(18, 18, side, side), 16);
            Words(title, x, Base(Flat ? 20 : 26, 19, 15), 15, 1, Semi, room);
            Words(t.Artist, x, Base(Flat ? 40 : 47, 16, 12.5f), 12.5f, _dim + 0.08, Plain, room);
            Buttons(t, x + room / 2, Flat ? 88 : 111, 54, Flat ? 0.88f : 0.96f);
        }

        void Cover(SKImage? art, SKRect at, float round)
        {
            using var shape = new SKRoundRect(at, round);
            using (var back = Ink(White, 0.12)) g.DrawRoundRect(shape, back);
            if (art == null) { NotchView.Icon(g, "song", at.MidX - 1, at.MidY, at.Width * 0.42f, White, 0.8); return; }
            Filled(art, at, shape);
        }

        void Filled(SKImage picture, SKRect at, SKRoundRect? shape)
        {
            g.Save();
            if (shape != null) g.ClipRoundRect(shape, SKClipOperation.Intersect, true);
            float s = Math.Max(at.Width / picture.Width, at.Height / picture.Height), wide = at.Width / s, high = at.Height / s;
            using var paint = Ink(White, 1);
            float dots = g.TotalMatrix.ScaleX;
            if (dots * s < 0.98f && Fitted(picture, (int)MathF.Round(at.Width * dots), (int)MathF.Round(at.Height * dots)) is { } small) g.DrawImage(small, at, new SKSamplingOptions(SKFilterMode.Linear), paint);
            else g.DrawImage(picture, SKRect.Create((picture.Width - wide) / 2, (picture.Height - high) / 2, wide, high), at, new SKSamplingOptions(SKFilterMode.Linear), paint);
            g.Restore();
        }

        void Buttons(Track t, float mid, float y, float apart, float scale)
        {
            for (int i = -1; i <= 1; i++)
            {
                bool can = i == 0 || (i < 0 ? t.CanPrevious : t.CanNext);
                var what = i < 0 ? Do.Previous : i > 0 ? Do.Next : Do.Play;
                float x = mid + i * apart;
                g.Save();
                g.Translate(x, y);
                g.Scale(scale);
                if (can) { Can(SKRect.Create(x - apart / 2, y - 21, apart, 42), what); using var back = Ink(White, 0.16 * Hover(what)); g.DrawCircle(0, 0, 20, back); g.Scale(Grown(what)); }
                if (i < 0) g.Scale(-1, 1);
                using var ink = Ink(White, can ? 1 : 0.3);
                using var line = Line(White, can ? 1 : 0.3, 2.4);
                if (i == 0) { g.Scale(0.92f); PlayOrPause(g, touch?.Hand.Spring("plays", t.Playing ? 1 : 0, Signs).X ?? (t.Playing ? 1 : 0), White, 1); }
                else
                {
                    const float from = -7.6f, half = 7.2f;
                    using var p = new SKPath();
                    p.MoveTo(from, -half); p.LineTo(from + half * 1.6f, 0); p.LineTo(from, half); p.Close();
                    g.DrawPath(p, ink);
                    g.DrawPath(p, line);
                    g.DrawLine(9, -8, 9, 8, line);
                }
                g.Restore();
            }
        }

        void Batteries()
        {
            All(Do.Page, (int)Page.Quick);
            var all = v.Charged;
            if (all.Count == 0) { Nothing("battery", "No battery here", "Connect headphones or a mouse"); return; }
            int n = Math.Min(4, all.Count);
            if (Small)
            {
                if (n == 1) { Ring(all[0], W / 2, 74, 40, 6); MiddleNumber("full " + all[0].Name, all[0].Percent + "%", W / 2, Base(130, 24, 19), 19); return; }
                if (n == 2)
                {
                    for (int i = 0; i < 2; i++) { float y = 50 + i * 76; Ring(all[i], 47, y, 27, 5.5f); Number("full " + all[i].Name, all[i].Percent + "%", 86, y + 6.4f, 17); }
                    return;
                }
                for (int i = 0; i < n; i++) Ring(all[i], 47 + i % 2 * 66, 51 + i / 2 * 74, 27, 5.5f);
                return;
            }
            float pitch = (W - 2 * Side + 8) / n, top = Flat ? 22 : 25;
            for (int i = 0; i < n; i++)
            {
                float x = Side - 4 + pitch * (i + 0.5f);
                Ring(all[i], x, top + 28, 28, 5.7f);
                MiddleNumber("full " + all[i].Name, all[i].Percent + "%", x, Base(top + 65, 18, 14), 14);
                if (!Flat) Middle(all[i].Name, x, Base(top + 85, 15, 11.5f), 11.5f, _dim, Plain, pitch - 8);
            }
        }

        void Ring((string Icon, string Name, int Percent) d, float x, float y, float r, float thick)
        {
            using (var inside = Ink(new SKColor(27, 23, 38), 0.9)) g.DrawCircle(x, y, r - thick + 0.3f, inside);
            float mid = r - thick / 2;
            using (var rail = Line(White, 0.18, thick)) g.DrawCircle(x, y, mid, rail);
            using (var arc = Line(Charge(d.Percent), 1, thick)) { arc.StrokeCap = SKStrokeCap.Butt; if (d.Percent > 0) g.DrawArc(SKRect.Create(x - mid, y - mid, 2 * mid, 2 * mid), -90, 3.6f * Math.Min(d.Percent, 99.99f), false, arc); }
            NotchView.Icon(g, d.Icon, x, y, r * 0.76f, White, 1);
        }

        void Pc()
        {
            All(Do.Page, (int)Page.Quick);
            var all = v.PcParts;
            static string Of(double? part) => part is { } x ? $"{Math.Round(x * 100):0}%" : "–";
            if (Small)
            {
                for (int i = 0; i < 3; i++)
                {
                    float y = 20 + i * 47;
                    Words(all[i].Name, Side, Base(y, 17, 12.5f), 12.5f, _dim + 0.1, Plain, 80);
                    RightNumber("part " + i, Of(all[i].Part), W - Side, Base(y, 17, 12.5f), 12.5f);
                    Bar(Side, y + 24, W - 2 * Side, all[i].Part ?? 0, all[i].Colour);
                }
                return;
            }
            if (Flat)
            {
                float wide = (W - 2 * Side - (all.Count - 1) * 16) / all.Count;
                for (int i = 0; i < all.Count; i++)
                {
                    float x = Side + i * (wide + 16);
                    Number("part " + i, Of(all[i].Part), x, Base(24, 28, 22), 22);
                    Words(all[i].Name, x, Base(56, 15, 11.5f), 11.5f, _dim, Plain, wide + 8);
                    Bar(x, 90, wide, all[i].Part ?? 0, all[i].Colour);
                }
                return;
            }
            float half = (W - 2 * Side - 24) / 2;
            for (int i = 0; i < all.Count; i++)
            {
                float x = Side + i % 2 * (half + 24), y = 20 + i / 2 * 64, across = i == 2 && all.Count == 3 ? W - 2 * Side : half;
                Words(all[i].Name, x, Base(y + 7, 17, 12.5f), 12.5f, _dim + 0.1, Plain, across - 60);
                RightNumber("part " + i, Of(all[i].Part), x + across, Base(y, 26, 21), 21);
                Bar(x, y + 36, across, all[i].Part ?? 0, all[i].Colour);
            }
        }

        void MonthOf(float x, float top, float wide, float bottom)
        {
            var today = DateOnly.FromDateTime(now);
            var first = new DateOnly(today.Year, today.Month, 1);
            int start = (int)Culture.DateTimeFormat.FirstDayOfWeek, skip = ((int)first.DayOfWeek - start + 7) % 7, days = DateTime.DaysInMonth(today.Year, today.Month), rows = (skip + days + 6) / 7 + 1;
            Words(Culture.TextInfo.ToTitleCase(first.ToString("MMMM", Culture)), x + 4, Base(top, 17, 12), 12, 1, Semi, wide - 4, Pink);
            float column = wide / 7, row = Math.Min(21, (bottom - top - 23) / rows), size = row < 18 ? 10.5f : 11;
            for (int i = 0; i < 7; i++)
            {
                var name = Culture.DateTimeFormat.ShortestDayNames[(start + i) % 7];
                if (name.Length > 2 || Culture.TwoLetterISOLanguageName == "en") name = name[..1];
                Middle(name, x + column * (i + 0.5f), Base(top + 23, row, size), size, _dim);
            }
            for (int d = 1; d <= days; d++)
            {
                int at = skip + d - 1;
                float cx = x + column * (at % 7 + 0.5f), y = top + 23 + row * (at / 7 + 1);
                bool here = d == today.Day;
                float r = Math.Min(row, column) / 2;
                if (here) v.Lit(g, SKRect.Create(cx - r, y + row / 2 - r, 2 * r, 2 * r), r, PinkLit, 1);
                Middle(d.ToString(Culture), cx, Base(y, row, size), size, 1, here ? Semi : Plain);
            }
        }

        void Calendar()
        {
            All(Do.Page, (int)Page.Calendar);
            if (Small) { MonthOf(13, 14, W - 26, H - 8); return; }
            float left = Flat ? 118 : 178;
            if (Flat)
            {
                Middle(Culture.TextInfo.ToTitleCase(now.ToString("ddd", Culture)), 60, Base(20, 17, 13), 13, 1, Semi, 80, Pink);
                Middle(now.Day.ToString(Culture), 60, Base(37, 50, 46), 46, 1, Semi);
                Middle(Culture.TextInfo.ToTitleCase(now.ToString("MMMM", Culture)), 60, Base(91, 15, 11.5f), 11.5f, _dim, Plain, 90);
            }
            else MonthOf(13, 12, 148, H - 8);
            using (var line = Ink(White, 0.14)) g.DrawRect(SKRect.Create(left - 9, 24, 0.75f, H - 48), line);
            float x = left + 6, room = W - 16 - x;
            var all = v.WidgetDays(now);
            if (all.Count == 0)
            {
                bool has = v.Settings.Agenda != "" && v.AgendaState != SignedOut;
                Words(has ? "Nothing coming up" : "Your events", x, H / 2 - 3, 13, 1, Semi, room);
                Words(has ? "for the next days" : "Click to connect", x, H / 2 + 14, 11.5f, _dim, Plain, room);
                return;
            }
            int shown = Math.Min(Flat ? 2 : 3, all.Count);
            float pitch = Flat ? 44 : 43, top = (H - shown * pitch + 8) / 2;
            for (int i = 0; i < shown; i++)
            {
                float y = top + i * pitch;
                using (var bar = Ink(DayHues[i % 3], 1)) g.DrawRoundRect(SKRect.Create(x, y + 1, 4, pitch - 10), 2, 2, bar);
                Words(all[i].Title, x + 13, Base(y, 17, 13), 13, 1, Semi, room - 13);
                Words(EventTime(all[i], now), x + 13, Base(y + 18, 15, 11.5f), 11.5f, _dim, Plain, room - 13);
            }
        }

        void Todo()
        {
            All(Do.Page, (int)Page.Timer);
            var all = v.Coming;
            Words("To do", Side, Base(16, 17, 13), 13, 1, Semi, 0, Yellow);
            if (all.Count == 0)
            {
                Words("Nothing to do", Side, Base(45, 18, 13.5f), 13.5f, 1, Semi, W - 2 * Side + 4);
                Words(Small ? "Click to add one" : "Click to add a reminder", Side, Base(65, 15, 11.5f), 11.5f, _dim, Plain, W - 2 * Side + 4);
                return;
            }
            Right(all.Count.ToString(Culture), W - Side, Base(16, 17, 13), 13, _dim, Semi);
            int shown = Math.Min(Small ? 4 : Flat ? 2 : 3, all.Count);
            float pitch = Flat ? 30 : 29;
            for (int i = 0; i < shown; i++)
            {
                float y = (Flat ? 45 : 44) + i * pitch, cx = Side + 9, cy = y + 9;
                bool due = all[i].At <= now.ToUniversalTime();
                double hover = Hover(Do.TickOff, i);
                g.Save();
                g.Scale(Grown(Do.TickOff, i), Grown(Do.TickOff, i), cx, cy);
                using (var ring = Line(due ? Low_ : White, Lerp(0.56, 1, Math.Max(hover, due ? 1 : 0)), 1.5)) g.DrawCircle(cx, cy, 8.25f, ring);
                if (hover > 0.01) NotchView.Icon(g, "tick", cx, cy, 13, White, hover * 0.9);
                g.Restore();
                float x = Side + 28, room = W - 16 - x;
                if (!Small)
                {
                    var when = all[i].When(now);
                    float wide = Text.Width(when, 11.5f, Plain);
                    Right(when, W - Side, Base(y, 18, 11.5f), 11.5f, due ? 1 : _dim, Plain, 0, due ? Low_ : null);
                    room = W - Side - wide - 10 - x;
                }
                Words(all[i].Text, x, Base(y, 18, 13.5f), 13.5f, 1, Plain, room);
                Can(new SKRect(8, y - 5, Side + 24, y + 23), Do.TickOff, i);
            }
        }

        void Note()
        {
            All(Do.Page, (int)Page.Note);
            Words("Note", Side, Base(16, 17, 13), 13, 1, Semi, 0, Yellow);
            float room = W - 2 * Side + 4;
            var text = v.NoteText.Text;
            if (text.Trim() == "")
            {
                var hint = Text.Wrap("Click to write something down", 13.5f, room, 2);
                for (int i = 0; i < hint.Count; i++) Words(hint[i], Side, Base(41 + i * 18, 18, 13.5f), 13.5f, _dim);
                return;
            }
            int most = (int)((H - 41 - 12) / 18);
            var lines = Text.Wrap(text, 13.5f, room, most);
            for (int i = 0; i < Math.Min(most, lines.Count); i++) Words(lines[i], Side, Base(41 + i * 18, 18, 13.5f), 13.5f, 1, Plain, room);
        }

        void Photo(SKImage? photo)
        {
            if (photo == null)
            {
                All(Do.OwnWall); // here it is the picture of this widget
                bool folder = Slideshow.Read(w.More).Seconds > 0;
                Nothing("picture", w.More == "" ? "Choose a picture" : folder ? "No pictures there" : "Not there any more", w.More == "" ? "Any picture on this PC" : folder ? "Click to choose one" : "Click to choose another");
                return;
            }
            Filled(photo, SKRect.Create(W, H), null);
            // A dark picture would run into a dark wallpaper.
            using var rim = Line(White, 0.18, 1.5);
            using var shape = WidgetShape(W, H);
            g.DrawPath(shape, rim);
        }

        void Timer()
        {
            All(Do.Page, (int)Page.Timer);
            var t = v.Timer;
            var left = t.Left(now.ToUniversalTime());
            double part = t.Active ? left / t.Length : 1;
            float r = Small ? 42 : Flat ? 40 : 52, cx = Small ? W / 2 : 20 + r + 2, cy = Small ? 64 : H / 2;
            using (var rail = Line(White, 0.16, 5.5)) g.DrawCircle(cx, cy, r, rail);
            var tone = t.Active && left.TotalSeconds <= 10 ? Red : v.Settings.Accent == 0 ? Low_ : v.Picked;
            using (var arc = Line(tone, t.Paused ? 0.5 : 1, 5.5)) if (t.Active && part > 0.0005) g.DrawArc(SKRect.Create(cx - r, cy - r, 2 * r, 2 * r), -90, 360 * (float)Math.Min(part, 0.99999), false, arc);
            var time = Minutes(Math.Ceiling(left.TotalSeconds));
            float size = Fit(time, Small ? 21 : Flat ? 20 : 25, 2 * r - 18, Semi);
            MiddleNumber("left", time, cx, cy + size * 0.3635f, size);
            string go = t.Running ? "Pause" : t.Paused ? "Carry on" : "Start";
            if (Small)
            {
                Pill(SKRect.Create(18, 126, t.Active ? 88 : W - 36, 32), go, Do.StartTimer, 0, true);
                if (t.Active) Stop(W - 18 - 16, 142);
                return;
            }
            float x = cx + r + 24, room = W - Side - x;
            Words(t.Paused ? "Paused" : t.Running ? "Counting down" : "Timer", x, Base(Flat ? 22 : 26, 19, 15), 15, 1, Semi, room);
            if (t.Active) Words($"of {t.Length.TotalMinutes:0} minutes", x, Base(Flat ? 42 : 48, 16, 12), 12, _dim, Plain, room);
            else if (!Flat)
            {
                float wide = (room - 3 * 6) / 4;
                for (int i = 0; i < Presets.Length; i++) Pill(SKRect.Create(x + i * (wide + 6), 55, wide, 27), Presets[i].ToString(Culture), Do.Preset, i, t.Length.TotalMinutes == Presets[i]);
            }
            else Words("Click to set another time", x, Base(42, 16, 11.5f), 11.5f, _dim, Plain, room);
            float y = Flat ? 70 : 98;
            Pill(SKRect.Create(x, y, t.Active ? room - 44 : room, 34), go, Do.StartTimer, 0, true);
            if (t.Active) Stop(W - Side - 17, y + 17);
        }

        void Stop(float x, float y)
        {
            g.Save();
            g.Scale(Grown(Do.ResetTimer), Grown(Do.ResetTimer), x, y);
            using (var back = Ink(White, 0.14 + 0.1 * Hover(Do.ResetTimer))) g.DrawCircle(x, y, 16.5f, back);
            NotchView.Icon(g, "x", x, y, 16, White, 1);
            g.Restore();
            Can(SKRect.Create(x - 18, y - 18, 36, 36), Do.ResetTimer);
        }
    }
}
