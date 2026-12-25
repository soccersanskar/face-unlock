using System.Globalization;

namespace FaceUnlock.Notch;

/// <summary>How times are written: the way Windows does, or with 12 or 24 hours whatever Windows does.</summary>
public static class Times
{
    /// <summary>0 for Windows' way, 1 for 12 hours, 2 for 24.</summary>
    public static int Way { get; set; }
    static bool Twelve => Way == 1 || Way != 2 && CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('h');
    /// <summary>Short, for the clock and for wherever there is little room.</summary>
    public static string Short => Twelve ? "h:mm" : "HH:mm";
    /// <summary>Hours and minutes, nothing else.</summary>
    public static string Digits(DateTime at) => at.ToString(Short.Replace(":", "\\:"), CultureInfo.CurrentCulture);
    /// <summary>With AM or PM where that matters.</summary>
    public static string Full(DateTime at)
    {
        var c = CultureInfo.CurrentCulture;
        return Way == 0 ? at.ToString(c.DateTimeFormat.ShortTimePattern, c) : Way == 2 ? at.ToString("HH:mm", c) : at.ToString("h:mm ", c) + (at.Hour < 12 ? "AM" : "PM");
    }
}
