using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>How far connecting Discord is.</summary>
public enum DiscordStep { None, Steps, Asking }

// The page for Discord: two buttons that always work, and the voice call itself once the person has connected it.
public sealed partial class NotchView
{
    /// <summary>What a button on this page does, as the number of its Hot.</summary>
    public const int VoicePage = 0, VoiceMute = 1, VoiceDeafen = 2, VoiceLeave = 3, VoiceConnect = 4, VoiceForget = 5, VoiceSite = 6, VoiceCancel = 7;

    /// <summary>Discord is running, and the settings want it here.</summary>
    public bool DiscordHere { get; set; }
    /// <summary>The person has connected their own app, so there is more than the two buttons.</summary>
    public bool DiscordLinked { get; set; }
    public DiscordStep Linking { get; set; }
    public string DiscordTrouble { get; set; } = "";
    /// <summary>The voice call, for as long as Discord tells about it.</summary>
    public VoiceNow? Voice { get; set; }
    /// <summary>Pictures of people, by the address they came from.</summary>
    public Dictionary<string, SKImage> Faces { get; } = [];

    const float VoiceTop = 70, FaceR = 20;
    const int MostTalkers = 6;
    static readonly SKColor Speaks = new(48, 209, 88);

    bool VoiceSteps => Linking != DiscordStep.None;
    double DiscordHeight => VoiceSteps || !DiscordLinked ? 208 : Voice?.Room != null ? 250 : 172;

    /// <summary>What the page looks like, apart from what moves by itself.</summary>
    int VoiceLooks
    {
        get
        {
            var h = new HashCode();
            h.Add(Linking); h.Add(DiscordLinked); h.Add(DiscordTrouble); h.Add(Voice == null); h.Add(Voice?.Room?.Id); h.Add(Voice?.Room?.Name); h.Add(Voice?.Muted); h.Add(Voice?.Deaf); h.Add(Voice?.Room?.People.Count > MostTalkers ? Voice.Room.People.Count : 0);
            foreach (var p in Seated) { h.Add(p.Id); h.Add(p.Name); h.Add(p.Muted); h.Add(p.Deaf); h.Add(Faces.ContainsKey(p.Picture)); }
            return h.ToHashCode();
        }
    }

    readonly List<string> _seats = [];
    readonly Dictionary<string, double> _spoke = [];

    /// <summary>
    /// Who has a place. Nobody moves while there is room for all. In a full channel, whoever talks takes the place of
    /// the one who has been quiet for longest.
    /// </summary>
    IReadOnlyList<Talker> Seated
    {
        get
        {
            var all = Voice?.Room?.People ?? [];
            foreach (var p in all) if (p.Talking) _spoke[p.Id] = _time;
            _seats.RemoveAll(id => all.All(p => p.Id != id));
            foreach (var gone in _spoke.Keys.Where(id => all.All(p => p.Id != id)).ToArray()) _spoke.Remove(gone);
            int places = all.Count > MostTalkers ? MostTalkers - 1 : MostTalkers;
            if (_seats.Count > places) _seats.RemoveRange(places, _seats.Count - places);
            foreach (var p in all)
            {
                if (_seats.Contains(p.Id)) continue;
                if (_seats.Count < places) { _seats.Add(p.Id); continue; }
                if (!p.Talking) continue;
                int quiet = -1;
                for (int i = 0; i < _seats.Count; i++)
                    if (!all.First(x => x.Id == _seats[i]).Talking && (quiet < 0 || _spoke.GetValueOrDefault(_seats[i], -1) < _spoke.GetValueOrDefault(_seats[quiet], -1))) quiet = i;
                if (quiet >= 0) _seats[quiet] = p.Id;
            }
            return [.. _seats.Select(id => all.First(p => p.Id == id))];
        }
    }

    void DiscordPage(SKCanvas g, double a)
    {
        float bottom = (float)DiscordHeight - 16;
        if (VoiceSteps) Steps(g, a, bottom);
        else
        {
            var room = DiscordLinked ? Voice?.Room : null;
            var title = room != null ? room.Name : !DiscordLinked ? "Discord" : Voice != null ? "Not in a call" : DiscordHere ? "Connecting to Discord" : "Discord isn't running";
            Text.Draw(g, title, L + 2, VoiceTop, 15, White, a, Semi, R - L - 4);
            if (room != null) People(g, a);
            float top = room != null ? 160 : 86;
            bool known = DiscordLinked && Voice != null;
            int tiles = room != null ? 3 : 2;
            float wide = (R - L - (tiles - 1) * TileGap) / tiles;
            SKRect At(int i) => SKRect.Create(L + i * (wide + TileGap), top, wide, TileH);
            VoiceTile(g, At(0), known && Voice!.Muted ? "micoff" : "mic", !known ? "Mute on or off" : Voice!.Muted ? "Unmute" : "Mute", VoiceMute, known && Voice!.Muted, a);
            VoiceTile(g, At(1), known && Voice!.Deaf ? "deaf" : "headphones", !known ? "Deafen on or off" : Voice!.Deaf ? "Undeafen" : "Deafen", VoiceDeafen, known && Voice!.Deaf, a);
            if (room != null) VoiceTile(g, At(2), "hangup", "Leave", VoiceLeave, false, a);
            if (!DiscordLinked)
            {
                bool bad = DiscordTrouble != "";
                Text.Draw(g, bad ? DiscordTrouble : "See who's talking, and leave a call from here", L + 2, 157, 12.5f, bad ? Red : White, a * (bad ? 1 : 0.6), room: 300);
                Pill(g, SKRect.Create(R - 84, 139, 84, 28), "Connect", a, Do.Discord, VoiceConnect);
            }
            else Quietly(g, "Disconnect", L + 2 + Text.Width("Disconnect", 12, Semi), bottom, a, Do.Discord, VoiceForget, 0.45);
        }
        Quietly(g, "Done", R - 2, bottom, a, Do.Back);
    }

    public static readonly string[] ConnectSteps =
    [
        "Make a new application on Discord's site. Any name works.",
        "On its OAuth2 page, add the redirect http://localhost",
        "Turn on Public Client there, save, and copy the Client ID.",
    ];

    void Steps(SKCanvas g, double a, float bottom)
    {
        for (int i = 0; i < ConnectSteps.Length; i++)
        {
            float y = VoiceTop + i * 25;
            using (var back = Ink(White, a * 0.14)) g.DrawCircle(L + 10, y - 4.5f, 9.5f, back);
            var number = (i + 1).ToString();
            Text.Draw(g, number, L + 10 - Text.Width(number, 11.5f, Semi) / 2, y - 0.4f, 11.5f, White, a, Semi);
            Text.Draw(g, ConnectSteps[i], L + 28, y, 13, White, a * 0.9, room: R - L - 30);
        }
        bool bad = DiscordTrouble != "";
        Text.Draw(g, bad ? DiscordTrouble : Linking == DiscordStep.Asking ? "Now say yes in Discord's own window" : "The notch takes the ID once it's copied", L + 2, 161, 12.5f, bad ? Red : White, a * (bad ? 1 : 0.6), room: 268);
        Pill(g, SKRect.Create(R - 118, 143, 118, 28), "Open the site", a, Do.Discord, VoiceSite, strong: true);
        Quietly(g, "Cancel", L + 2 + Text.Width("Cancel", 12, Semi), bottom, a, Do.Discord, VoiceCancel, 0.45);
    }

    /// <summary>A button like those in the controls, lit while it's on.</summary>
    void VoiceTile(SKCanvas g, SKRect at, string icon, string name, int which, bool on, double a)
    {
        double lit = Seen("voice " + which, on);
        Push(g, at, Do.Discord, which);
        Tile(g, at, 14, a, 0.1 + 0.08 * Hover(Do.Discord, which));
        var full = which == VoiceLeave ? Red : Accent;
        if (which == VoiceLeave) lit = 0.75 + 0.25 * Hover(Do.Discord, which);
        using (var back = Ink(full, a * lit)) g.DrawRoundRect(at, 14, 14, back);
        var ink = which == VoiceLeave ? White : Mix(White, Look.On(Accent), lit);
        float words = Text.Width(name, 12.5f, Semi), from = at.MidX - (words + 26) / 2;
        Icon(g, icon, from + 9, at.MidY + Hop(Do.Discord, which), which == VoiceLeave ? 24 : 19, ink, a);
        Text.Draw(g, name, from + 26, at.MidY + 4.5f, 12.5f, ink, a, Semi);
        g.Restore();
        Spot(at, Do.Discord, which);
    }

    void People(SKCanvas g, double a)
    {
        var all = Seated;
        int more = (Voice?.Room?.People.Count ?? 0) - all.Count, places = all.Count + (more > 0 ? 1 : 0);
        const float y = 106;
        float apart = Math.Min(68, (R - L) / Math.Max(1, places));
        for (int i = 0; i < places; i++)
        {
            float to = (i - (places - 1) / 2f) * apart;
            if (i == all.Count)
            {
                var rest = "+" + more;
                using (var back = Ink(White, a * 0.12)) g.DrawCircle(to, y, FaceR, back);
                Text.Draw(g, rest, to - Text.Width(rest, 13, Semi) / 2, y + 4.6f, 13, White, a * 0.8, Semi);
                break;
            }
            var p = all[i];
            float x = (float)Ease("talker " + p.Id, to);
            double talks = Seen("talks " + p.Id, p.Talking, 20), quiet = p.Muted ? 0.55 : 1;
            if (talks > 0.01) using (var ring = Line(Speaks, a * talks, 2.6)) g.DrawCircle(x, y, FaceR + 1 + 2 * (float)talks, ring);
            Portrait(g, p, x, y, a * quiet);
            if (p.Muted || p.Deaf)
            {
                using (var back = Ink(new SKColor(60, 60, 60), a)) g.DrawCircle(x + 14, y + 14, 8.5f, back);
                Icon(g, p.Deaf ? "deaf" : "micoff", x + 14, y + 14, 11.5f, White, a);
            }
            float room = apart - 6, w = Math.Min(room, Text.Width(p.Name, 11.5f, SKFontStyleWeight.Normal));
            Text.Draw(g, p.Name, x - w / 2, y + 39, 11.5f, White, a * Lerp(0.65, 1, talks), room: room);
        }
    }

    /// <summary>Their picture, or the first letter of their name.</summary>
    void Portrait(SKCanvas g, Talker p, float x, float y, double a)
    {
        if (p.Picture != "" && Faces.TryGetValue(p.Picture, out var face))
        {
            using var round = new SKPath();
            round.AddCircle(x, y, FaceR);
            g.Save();
            g.ClipPath(round, SKClipOperation.Intersect, true);
            using var paint = Ink(White, a);
            g.DrawImage(face, SKRect.Create(x - FaceR, y - FaceR, 2 * FaceR, 2 * FaceR), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
            g.Restore();
            return;
        }
        using (var back = Ink(new SKColor(88, 101, 242), a)) g.DrawCircle(x, y, FaceR, back);
        var letter = p.Name == "" ? "?" : System.Globalization.StringInfo.GetNextTextElement(p.Name).ToUpperInvariant();
        Text.Draw(g, letter, x - Text.Width(letter, 16, Semi) / 2, y + 5.8f, 16, White, a, Semi);
    }
}
