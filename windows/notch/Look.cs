using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The colours and shapes that can be chosen in the settings.</summary>
public static class Look
{
    public static readonly SKColor[] Colours = [SKColors.White, new(255, 69, 58), new(255, 149, 40), new(255, 214, 60), new(60, 214, 110), new(70, 150, 255), new(170, 120, 255), new(255, 110, 175)];
    /// <summary>What the notch itself is made of. All dark enough for white text.</summary>
    public static readonly SKColor[] Backs = [SKColors.Black, new(26, 26, 28), new(16, 22, 42), new(42, 12, 18), new(12, 32, 24), new(32, 18, 48)];
    /// <summary>The dots to choose the background by. The last one stands for any color.</summary>
    public static readonly SKColor[] BackSwatches = [.. Backs, default];
    public static SKColor Colour(int i) => Colours[Math.Clamp(i, 0, Colours.Length - 1)];
    public static SKColor Back(int i) => Backs[Math.Clamp(i, 0, Backs.Length - 1)];
    /// <summary>The place of someone's own colour, behind the ones that are there.</summary>
    public const int Own = 8;
    /// <summary>A bright colour of the rainbow, for the slider.</summary>
    public static SKColor Rainbow(float hue) => SKColor.FromHsv(hue, 66, 100);
    /// <summary>Black or white, whichever is easier to see on top of a colour.</summary>
    public static SKColor On(SKColor c) => c.Red * 0.3 + c.Green * 0.59 + c.Blue * 0.11 > 140 ? SKColors.Black : SKColors.White;
}

/// <summary>One hour of the forecast, in the time of the town itself.</summary>
/// <param name="Wet">The chance of rain or snow in percent, when the service tells.</param>
public sealed record WeatherHour(DateTime At, double Degrees, int Code, bool Day, int? Wet);
public sealed record WeatherDay(DateOnly Date, int Code, double Low, double High, int? Wet);

/// <summary>What the closed notch can show at its left, middle and right.</summary>
/// <remarks>The numbers are in people's files. The sixth is gone, and becomes the weather when a file still has it.</remarks>
public enum Slot { Nothing, Clock, Date, Battery, Weather, Limit, Gone, Meeting, Both }

/// <param name="Code">The weather code of the World Meteorological Organization.</param>
public sealed record WeatherNow(double Degrees, int Code, bool Day, string Place)
{
    /// <summary>When it will start to rain, if that is soon.</summary>
    public DateTime? Rain { get; init; }
    public IReadOnlyList<WeatherHour> Hours { get; init; } = [];
    public IReadOnlyList<WeatherDay> Days { get; init; } = [];
    public double? Feels { get; init; }
    public double? Damp { get; init; }
    public string Wind { get; init; } = "";
    /// <summary>The sun today, in the time of the town.</summary>
    public DateTime? Rises { get; init; }
    public DateTime? Sets { get; init; }
    /// <summary>How far the clocks of the town are ahead of UTC.</summary>
    public TimeSpan Offset { get; init; }
    public string Icon => IconOf(Code, Day);
    public static string IconOf(int code, bool day) => code switch { 0 or 1 => day ? "sun" : "moon", 2 when day => "weather", 2 or 3 => "cloud", 45 or 48 => "fog", >= 71 and <= 77 or 85 or 86 => "snow", >= 95 => "storm", _ => "rain" };
    public string Words => Code switch
    {
        0 or 1 => Day ? "Sunny" : "Clear", 2 => "Partly cloudy", 3 => "Cloudy", 45 or 48 => "Fog", >= 51 and <= 57 => "Drizzle",
        >= 71 and <= 77 or 85 or 86 => "Snow", >= 95 => "Thunder", _ => "Rain"
    };
}

/// <summary>A Bluetooth device that is connected.</summary>
/// <param name="Battery">In percent, or null when the device doesn't tell.</param>
public sealed record Gadget(string Name, string Kind, int? Battery)
{
    /// <summary>Its Bluetooth address, if it's one that Windows can disconnect.</summary>
    public string Address { get; init; } = "";

    /// <summary>What sort of thing it is, from what Windows says and from its name. The names are those of the icons.</summary>
    public static string KindOf(string category, string name)
    {
        bool Any(string where, params string[] words) => words.Any(w => where.Contains(w, StringComparison.OrdinalIgnoreCase));
        foreach (var from in new[] { name, category })
        {
            if (Any(from, "headset", "headphone", "earbud", "airpod", "buds", "earphone")) return "headphones";
            if (Any(from, "controller", "gamepad", "gaming")) return "gamepad";
            if (Any(from, "keyboard")) return "keyboard";
            if (Any(from, "mouse")) return "mouse";
            if (Any(from, "phone", "galaxy s", "pixel")) return "phone";
            if (Any(from, "speaker", "soundbar")) return "speaker";
        }
        return Any(category, "audio") ? "headphones" : "bluetooth";
    }
}

/// <summary>A pop-up with two lines that can be clicked.</summary>
/// <param name="Open">What a click opens: a file, a link or an app. Empty for a page of the notch.</param>
/// <param name="Tone">Colours the picture, to tell good news from bad at a glance.</param>
/// <param name="Private">Whether it holds someone's message, which can be left out.</param>
public sealed record Alert(string From, string Title, string Body, string Open, SKImage? Picture, string Icon, bool Private = false, string Button = "", SKColor? Tone = null, string Second = "", Landing? Lands = null);

/// <summary>How much of a plan has been used, in percent, and when that starts over.</summary>
public sealed record Limits(string Agent, double? Hours, DateTime? HoursReset, double? Week, DateTime? WeekReset);

/// <summary>What AirPods and Beats say about themselves to everything around them.</summary>
public static class AppleBattery
{
    /// <summary>In percent, of the emptier one of the two. Null for any other message.</summary>
    public static int? Read(ReadOnlySpan<byte> said)
    {
        // Message 7 with 25 bytes. The seventh byte has a digit from 0 to 10 for each side, and 15 for one that isn't there.
        if (said.Length < 8 || said[0] != 0x07 || said[1] != 0x19) return null;
        int one = said[6] >> 4, two = said[6] & 15, least = Math.Min(one > 10 ? 99 : one, two > 10 ? 99 : two);
        return least == 99 ? null : least * 10;
    }
}
