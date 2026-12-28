using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Everything about one widget that can be changed: its shape, how large it is, what it is made of and its colors.</summary>
public sealed partial class NotchView
{
    public static readonly int[] Zooms = [70, 85, 100, 115, 130, 150];
    public static readonly (string Name, int Rgb)[] Paints =
    [
        ("Black", 0x0B0B0D), ("Cream", 0xE6D8C8), ("Taupe", 0xA89A8C), ("Charcoal", 0x3A3732), ("Rose", 0xFF9DC0), ("Coral", 0xFF8A65),
        ("Sun", 0xFFD27A), ("Leaf", 0x6FE39A), ("Sky", 0x6DB3FF), ("Violet", 0xB197FF), ("Navy", 0x1D2B4F), ("Forest", 0x1F3B2D)
    ];
    public static SKColor ColourFrom(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    public static float ZoomOf(Widget w) => Math.Clamp(w.Zoom, Zooms[0], Zooms[^1]) / 100f;
    public static SKSize SizeOf(Widget w) { var s = WidgetSize(w.Size); float k = ZoomOf(w); return new(s.Width * k, s.Height * k); }
    /// <summary>As it came: everything but where it is and what it shows.</summary>
    public static Widget Plain_(Widget w) => w with { Size = WidgetFirst(w.Kind), Surface = null, Zoom = 100, Colour = -1, Ink = -1 };

    /// <summary>The one whose choices are shown in Settings.</summary>
    public string Styled { get; set; } = "";
    public Widget? StyledWidget => Settings.Widgets.FirstOrDefault(w => w.Id == Styled) ?? Settings.Widgets.FirstOrDefault();

    public const int StylePick = 0, StyleShape = 1, StyleZoom = 2, StyleSurface = 3, StyleCard = 4, StyleInk = 5, StyleReset = 6, StyleRemove = 7, StyleBase = 8;
    /// <summary>Which widget stands for a page of the notch, when that page is pinned to the desktop.</summary>
    public static string? PinKind(Page page) => page switch
    {
        Page.Home => "clock", Page.Music => "music", Page.Calendar => "calendar", Page.Weather => "weather", Page.Quick => "rings",
        Page.Timer => "timer", Page.Note => "note", Page.Claude => "usage", _ => null
    };
    public static int Styling(int what, int value = 0) => what * 100 + value;

    /// <summary>How many shades the rainbow for a colour of their own has.</summary>
    public const int Shades = 36;
    static int Shade(int i) { var c = Look.Rainbow(i * 360f / Shades); return c.Red << 16 | c.Green << 8 | c.Blue; }
    /// <summary>A spot's colour: none, one of the paints, or behind them a shade of their own.</summary>
    static int Picked_(int value) => value == 0 ? -1 : value <= Paints.Length ? Paints[value - 1].Rgb : Shade(Math.Min(value - Paints.Length - 1, Shades - 1));

    /// <summary>What one button among a widget's choices makes of it. Null if it changes nothing.</summary>
    public Widget? Restyled(int which)
    {
        int what = which / 100, value = which % 100;
        if (what == StylePick) { if (value < Settings.Widgets.Count) Styled = Settings.Widgets[value].Id; _fading = true; return null; }
        if (StyledWidget is not { } w) return null;
        var now = what switch
        {
            StyleShape => w with { Size = Math.Clamp(value, 0, WidgetSizes.Length - 1) },
            StyleZoom => w with { Zoom = Zooms[Math.Clamp(value, 0, Zooms.Length - 1)] },
            StyleSurface => w with { Surface = value == 0 ? null : Math.Clamp(value - 1, 0, Surfaces.Names.Length - 1) },
            StyleCard => w with { Colour = Picked_(value) },
            StyleInk => w with { Ink = Picked_(value) },
            StyleReset => Plain_(w),
            StyleBase => w with { More = value == 1 ? "1M" : "1D" },
            _ => w
        };
        _fading = true;
        return now == w ? null : now;
    }
}
