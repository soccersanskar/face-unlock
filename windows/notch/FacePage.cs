using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What the notch may know about face unlock: numbers and yes or no. Written by the face unlock app.</summary>
public sealed record FaceState(bool Ready, bool On, bool SkipClock, int Faces, int Kept, int New, bool Keep);

/// <summary>
/// The page of face unlock in the settings window. Switches and lists are on the page. What needs the camera, the password
/// or the pictures of strangers opens the face unlock app right on that step, since only an administrator may get at those.
/// </summary>
public sealed partial class NotchView
{
    public FaceState? FaceNow { get; set; }

    /// <summary>What the buttons of the page ask the app for, in the order of their numbers. The first is the app as it is.</summary>
    static readonly string[] FaceAsks =
        ["", "--step add", "--step faces", "--step test", "--step password", "--step visitors", "--step log", "--step delete",
         "--do try", "--do on", "--do off", "--do skipclock", "--do showclock", "--do keep", "--do nokeep", "--step camera", "--step apps"];
    public static string? FaceArgs(int what) => (uint)what < (uint)FaceAsks.Length ? FaceAsks[what] : null;
    static Hot FaceHot(string ask) => new(Do.Window, WinFace + Array.IndexOf(FaceAsks, ask));
    const int MostFaces = 5;

    void FaceBlocks(List<Block> all)
    {
        if (FaceNow is not { Ready: true } f)
        {
            all.Add(new("", [Link("face setup", "Set up face unlock", "Your face and your password. About a minute", "Set up", FaceHot(""))]));
            return;
        }
        all.Add(new("",
        [
            Flip("face on", "Unlock with my face", f.On ? "Look at the camera and you're in" : "Off. Your face and password are saved", f.On, FaceHot(f.On ? "--do off" : "--do on")),
            Flip("face clock", "Skip the clock screen", "Shows the face unlock sign right away", f.SkipClock, FaceHot(f.SkipClock ? "--do showclock" : "--do skipclock")),
            Link("face test", "Try it here", "The camera looks for you, nothing gets locked", "Try", FaceHot("--step test")),
            Link("face lock", "Lock now and try it", "Your PIN still works", "Lock", FaceHot("--do try"), f.On)
        ]));
        all.Add(new("Locked apps",
        [
            Link("face apps", "Locked apps", "Choose apps that only open for your face", "Choose", FaceHot("--step apps"))
        ]));
        all.Add(new("Faces and password",
        [
            Link("face camera", "Camera", "Which camera looks for you", "Choose", FaceHot("--step camera")),
            Link("faces", f.Faces == 1 ? "1 face opens this PC" : $"{f.Faces} faces open this PC", "Learn again, rename or remove", "Manage", FaceHot("--step faces")),
            Link("face add", "Add a face", "Someone you trust, or you with glasses", "Add", FaceHot("--step add"), f.Faces < MostFaces),
            Link("face password", "Windows password", "Change it here after you change it in Windows", "Change", FaceHot("--step password"))
        ]));
        all.Add(new("Who tried to get in",
        [
            Flip("face keep", "Keep a picture", "When your PC turns a stranger down", f.Keep, FaceHot(f.Keep ? "--do nokeep" : "--do keep")),
            Link("face visitors", "Pictures", f.Kept == 0 ? "Nobody so far" : f.New > 0 ? $"{f.Kept} kept, {f.New} new" : $"{f.Kept} kept", "Look", FaceHot("--step visitors"))
        ]));
        all.Add(new("",
        [
            Link("face log", "Lock screen log", "Times and events only", "Copy", FaceHot("--step log")),
            Link("face delete", "Delete my data", "Your saved face and password", "Delete", FaceHot("--step delete")),
            new("face why", "", "", 48, (g, at, a) => Write(g, "Windows asks first, as your face and password are kept for administrators only.", at.Left + WinIn, at.MidY + 4.4f, 12, a * 0.55, room: at.Width - 2 * WinIn))
                { Words = "administrator permission" }
        ]));
    }

    /// <summary>A switch for something that isn't the notch's own setting. The whole line switches it.</summary>
    Entry Flip(string key, string name, string more, bool on, Hot hot) => new(key, name, more, 54, (g, at, a) =>
    {
        float right = at.Right - WinIn, cy = at.MidY;
        Titled_(g, name, more, at, a, at.Width - 2 * WinIn - 76);
        double sits = Spring("flip " + key, on ? 1 : 0, Pilled).X, over = Hover(hot.What, hot.Which), held = Press(hot.What, hot.Which);
        var track = SKRect.Create(right - 42, cy - 12.5f, 42, 25);
        using (var back = Ink(White, 1))
        {
            back.Color = Mix(new SKColor(255, 255, 255), On, sits).WithAlpha((byte)(255 * a * Lerp(0.18 + 0.06 * over, 1, sits)));
            g.DrawRoundRect(track, 12.5f, 12.5f, back);
        }
        float mid = track.Left + 12.5f + 17 * (float)sits, reach = 10.5f + 2.5f * (float)held;
        using (var shade = Ink(SKColors.Black, a * 0.25)) g.DrawRoundRect(new SKRect(mid - reach, cy - 9.7f, mid + reach, cy + 11.3f), 10.5f, 10.5f, shade);
        using (var knob = Ink(White, a)) g.DrawRoundRect(new SKRect(mid - reach, cy - 10.5f, mid + reach, cy + 10.5f), 10.5f, 10.5f, knob);
        Spot(at, hot.What, hot.Which);
        Stopping(key, track, hot, 12.5f);
    }) { Words = name };
}
