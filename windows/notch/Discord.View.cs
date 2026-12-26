using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>How far connecting Discord is.</summary>
public enum DiscordStep { None, Steps, Asking }

// The page for Discord: two buttons that always work, and the voice call itself once the person has connected it.
public sealed partial class NotchView
{
    /// <summary>What a button on this page does, as the number of its Hot.</summary>
    public const int VoicePage = 0, VoiceMute = 1, VoiceDeafen = 2, VoiceLeave = 3, VoiceConnect = 4, VoiceForget = 5, VoiceSite = 6, VoiceCancel = 7, VoiceOpen = 8;

    /// <summary>Discord is running, and the settings want it here.</summary>
    public bool DiscordHere { get; set; }
    /// <summary>It's on this PC, running or not.</summary>
    public bool DiscordFound { get; set; }
    /// <summary>It was opened from here and isn't there yet.</summary>
    public bool DiscordOpening { get; set; }
    /// <summary>It has a row of its own in the controls. Without Discord on this PC there is nothing.</summary>
    bool DiscordRow => Settings.Discord && (DiscordHere || DiscordFound);
    const float DiscordRowH = TileH + TileGap;
    bool VoiceAway => !DiscordHere && !VoiceSteps;
    string DiscordWords => !DiscordHere ? DiscordOpening ? "Opening" : "Not open" : !DiscordLinked || Voice == null ? "Mute and deafen" : (Voice.Room?.Name ?? "Not in a call") + (Voice.Deaf ? ", deafened" : Voice.Muted ? ", muted" : "");
    /// <summary>The person has connected their own app, so there is more than the two buttons.</summary>
    public bool DiscordLinked { get; set; }
    public DiscordStep Linking { get; set; }
    public string DiscordTrouble { get; set; } = "";
    /// <summary>The voice call, for as long as Discord tells about it.</summary>
    public VoiceNow? Voice { get; set; }
    /// <summary>Pictures of people, by the address they came from.</summary>
    public Dictionary<string, SKImage> Faces { get; } = [];

    /// <summary>Discord holds the microphone. That is how a call is known without having connected anything.</summary>
    public bool DiscordTalks { get; set; }
    /// <summary>In a call, and it may be shown outside its own page. Discord's own answer counts more than the microphone.</summary>
    public bool InCall => Settings.Discord && Settings.DiscordCall && DiscordHere && (DiscordLinked && Voice is { } now ? now.Room != null : DiscordTalks);

    const float VoiceTop = 70, FaceR = 20;
    const int MostTalkers = 6;
    static readonly SKColor Speaks = new(48, 209, 88);

    bool VoiceSteps => Linking != DiscordStep.None;
    double DiscordHeight => VoiceAway ? 146 : VoiceSteps || !DiscordLinked ? 208 : Voice?.Room != null ? 250 : 172;

    /// <summary>What the page looks like, apart from what moves by itself.</summary>
    int VoiceLooks
    {
        get
        {
            var h = new HashCode();
            h.Add(VoiceAway); h.Add(DiscordFound); h.Add(DiscordOpening); h.Add(Linking); h.Add(DiscordLinked); h.Add(DiscordTrouble); h.Add(Voice == null); h.Add(Voice?.Room?.Id); h.Add(Voice?.Room?.Name); h.Add(Voice?.Muted); h.Add(Voice?.Deaf); h.Add(Voice?.Room?.People.Count > MostTalkers ? Voice.Room.People.Count : 0);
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
        if (VoiceAway)
        {
            Text.Draw(g, DiscordOpening ? "Opening Discord" : DiscordFound ? "Discord isn't open" : "Discord isn't on this PC", L + 2, VoiceTop, 15, White, a, Semi, R - L - 4);
            Text.Draw(g, DiscordFound ? "Open it to mute, deafen and see your call from here." : "This needs the Discord app. It can't use Discord in a browser.", L + 2, VoiceTop + 23, 12.5f, White, a * 0.6, room: R - L - 4);
            if (!DiscordOpening) Pill(g, SKRect.Create(L, 107, 118, 28), DiscordFound ? "Open Discord" : "Get Discord", a, Do.Discord, VoiceOpen, strong: true);
        }
        else if (VoiceSteps) Steps(g, a, bottom);
        else
        {
            var room = DiscordLinked ? Voice?.Room : null;
            var title = room != null ? room.Name : !DiscordLinked ? InCall ? "In a Discord call" : "Discord" : Voice != null ? "Not in a call" : "Connecting to Discord";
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

    /// <summary>The way to the page, below the other buttons in Main. While Discord is closed it can be opened right there.</summary>
    void VoiceRow(SKCanvas g, float top, double a)
    {
        var at = SKRect.Create(L, top, R - L, TileH);
        Push(g, at, Do.Discord, VoicePage);
        Tile(g, at, 14, a, 0.1 + 0.08 * Hover(Do.Discord, VoicePage));
        Icon(g, "talk", at.Left + 20, at.MidY + Hop(Do.Discord, VoicePage), 19, White, a);
        float w = Text.Draw(g, "Discord", at.Left + 36, at.MidY + 4.5f, 12.5f, White, a, Semi);
        Turn(g, "discord words", DiscordWords, a, new SKRect(at.Left + 44 + w, at.Top, at.Right - 74, at.Bottom), (words, k) => Text.Draw(g, words, at.Left + 46 + w, at.MidY + 4.5f, 12.5f, White, k * 0.55, room: at.Width - w - 124));
        using (var line = Line(White, a * 0.5, 1.8))
        {
            // An arrow, where the button to open it isn't.
            double seen = Seen("discord arrow", DiscordHere || DiscordOpening);
            line.Color = White.WithAlpha((byte)(127 * a * seen));
            g.DrawLine(at.Right - 21, at.MidY - 4.5f, at.Right - 16.5f, at.MidY, line);
            g.DrawLine(at.Right - 16.5f, at.MidY, at.Right - 21, at.MidY + 4.5f, line);
        }
        g.Restore();
        Spot(at, Do.Discord, VoicePage);
        if (!DiscordHere && !DiscordOpening) Pill(g, SKRect.Create(at.Right - 68, at.MidY - 13, 58, 26), "Open", a, Do.Discord, VoiceOpen);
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

    // ---- a call, outside the page ----

    string CallIcon => Voice is { Deaf: true } ? "deaf" : Voice is { Muted: true } ? "micoff" : "headphones";
    int CallLooks => HashCode.Combine(Voice == null, Voice?.Room?.Name, Voice?.Muted, Voice?.Deaf);

    /// <summary>In the bubble at the left: headphones, or what is off in red, in a ring that is green while someone talks.</summary>
    void DrawCall(SKCanvas g, float cy, float r, double a)
    {
        double talks = Seen("call talks", Voice?.Room?.People.Any(p => p.Talking) == true, 16);
        using (var ring = Line(Mix(White, Speaks, talks), a * Lerp(0.2, 1, talks), 2.2)) g.DrawCircle(0, cy, r, ring);
        Turn(g, "call", CallIcon, a, new SKRect(-r, cy - r, r, cy + r), (icon, k) => Icon(g, icon, 0, cy, 13, icon == "headphones" ? White : Red, k));
    }

    /// <summary>The call on the home page, with its buttons right there. A click on its name goes to the page.</summary>
    void CallCard(SKCanvas g, float y, double a)
    {
        var at = SKRect.Create(L, y, R - L, 36);
        bool known = DiscordLinked && Voice?.Room != null;
        Push(g, at, Do.Discord, VoicePage);
        Tile(g, at, 12, a, 0.1 + 0.05 * Hover(Do.Discord, VoicePage));
        Turn(g, "call card", CallIcon, a, SKRect.Create(L + 6, y + 4, 26, 28), (icon, k) => Icon(g, icon, L + 19, at.MidY, 17, icon == "headphones" ? Accent : Red, k));
        float x = R - 5;
        void Round(string icon, int which, bool on)
        {
            x -= 38;
            var button = SKRect.Create(x, y + 5, 38, 26);
            double lit = Seen("call " + which, on);
            var ink = which == VoiceLeave ? Red : White;
            Push(g, button, Do.Discord, which);
            using (var back = Ink(Mix(ink, Red, lit), a * Lerp(which == VoiceLeave ? 1 : 0.14 + 0.1 * Hover(Do.Discord, which), 1, lit))) g.DrawRoundRect(button, 13, 13, back);
            Turn(g, "call button " + which, icon, a, button, (name, k) => Icon(g, name, button.MidX, button.MidY + Hop(Do.Discord, which), which == VoiceLeave ? 20 : 15, White, k));
            g.Restore();
            x -= 6;
        }
        if (known) Round("hangup", VoiceLeave, false);
        Round(known && Voice!.Deaf ? "deaf" : "headphones", VoiceDeafen, known && Voice!.Deaf);
        Round(known && Voice!.Muted ? "micoff" : "mic", VoiceMute, known && Voice!.Muted);
        Text.Draw(g, known ? Voice!.Room!.Name : "In a Discord call", L + 36, at.MidY + 4.6f, 13, White, a, Semi, x - 6 - (L + 36));
        g.Restore();
        Spot(new SKRect(L, y, x, y + 36), Do.Discord, VoicePage);
        x = R - 5;
        foreach (int which in known ? [VoiceLeave, VoiceDeafen, VoiceMute] : new[] { VoiceDeafen, VoiceMute }) { x -= 38; Spot(SKRect.Create(x - 3, y, 44, 36), Do.Discord, which); x -= 6; }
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
