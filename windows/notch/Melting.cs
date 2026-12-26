using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// Most things have a way of their own to change. What hasn't melts: the last picture of it fades into the new one. Which
/// changes those are is told here, in one place, so a new one only needs a word in one of these lists.
/// </summary>
public sealed partial class NotchView
{
    /// <summary>The last picture of what was in the notch.</summary>
    SKPicture? _shown;
    (int Where, int What) _looked;

    void Notice()
    {
        var now = (Place: Whereabouts, What: Looks);
        // Another page, or opening and closing, moves in its own way.
        if (now.Place == _looked.Where && now.What != _looked.What) Keep();
        _looked = now;
    }

    /// <summary>What was drawn last melts into what comes.</summary>
    void Keep()
    {
        if (!_placed || _shown == null || Calm || !Visible) return;
        _before?.Dispose();
        (_before, _shown, _melt, _fading) = (_shown, null, 1, true);
    }

    bool Messaging => InNote && !Open && !InFace && !Hidden;
    int Whereabouts => Open ? 10 + (int)Page + (Touring ? 100 : 0) : Messaging ? 1 : InFace ? 2 : Hidden ? 3 : Slim ? 4 : 0;

    /// <summary>Everything in view that would jump.</summary>
    int Looks
    {
        get
        {
            var h = new HashCode();
            void Of(params ReadOnlySpan<object?> all) { foreach (var one in all) h.Add(one); }
            var utc = Clock.ToUniversalTime();
            if (Messaging)
            {
                Of(_alert, _noteVolume, _noteVolume && Volume.Muted, _noteGadget?.Name, _noteCame, _noteSign, _noteIcon, _noteBad);
                return h.ToHashCode();
            }
            Of(Settings.Font, Settings.ClockFont, Settings.DateFont, Settings.ClockWeight, Settings.Hours, Settings.Seconds, Settings.DateAs, Settings.SongLine, Power.Percent <= 20 && !Power.PluggedIn, Timer.Paused, Timer.Active && Timer.Left(utc).TotalSeconds <= 10);
            if (!Open)
            {
                Of(DayText, SongText == "", Watch.Running, _lit?.Agent, LimitText, Power.Percent == null, Weather == null);
                if (Soon is { } soon && Has(Slot.Meeting)) Of(Agenda.When(soon, Clock));
                if (Beside is { } d) Of(d.Kind, d.Battery / 4, d.Battery <= 15);
                return h.ToHashCode();
            }
            if (InTray.Contains(Page)) Of(TrayParts.Length);
            Of(Settings.DeskTab, Power.Percent == null);
            switch (Page)
            {
                case Page.Home:
                    Of(Music == null, Music?.CanNext, Music?.CanPrevious, Music?.CanSeek, Weather == null, Weather?.Icon, Settings.HomeWeather, Newer, InCall, InCall ? CallLooks : 0, Soon, Soon is { } m ? Agenda.When(m, Clock) : "", Sung == null);
                    if (Music == null) foreach (var card in Glimpses) Of(card.Page, card.Bad, card.Ring);
                    break;
                case Page.Calendar: Of(Next, Next is { } n ? Agenda.When(n, Clock) : "", Settings.Agenda == "", AgendaState, Awaited, SigningIn, DateOnly.FromDateTime(Clock)); break;
                case Page.Claude:
                    Of(Ask, ReadingId, Settings.ClaudeLimits, Sessions.Count > 3);
                    foreach (var s in Sessions.Take(3)) Of(s.Id, s.Doing, s.Agent);
                    foreach (var l in Limits) Of(l);
                    break;
                case Page.Copy: foreach (var c in Clips.Take(8)) Of(c.Pinned); Of(Clips.Count == 0); break;
                case Page.Shelf: foreach (var f in Files.Take(8)) Of(f.Icon == null); Of(Files.Count == 0, Phoning, PhoneSaid); break;
                case Page.Find: Of(Results.Count, Query.Text == "", Answering); break;
                case Page.Mirror: Of(Reflection == null, MirrorTrouble); break;
                case Page.Mixer: Of(Apps == null, Apps?.Count); foreach (var app in Apps ?? []) Of(app.Muted); break;
                case Page.Discord: Of(VoiceLooks, DiscordHere); break;
                case Page.Note: Of(NoteText.Text == ""); break;
                case Page.Desktop: Of(DeskPart, Settings.ScreensHere.Length, Clock.Minute, Clock.Hour, Settings.DeskStyle, Settings.Wall, OwnWall, Settings.WallBefore == "", Settings.DeskColour); break;
                case Page.Quick:
                    Of(ControlsPart, DiscordHere, DiscordFound, DiscordOpening, DiscordWords, Wifi == null, BluetoothOn == null, CanTape, Brightness == null, More.Gpu == null, More.Disk == null, Ssd, InUse);
                    foreach (var d in Gadgets.Take(3)) Of(d.Name, d.Battery, d.Address);
                    break;
                case Page.Timer:
                    Of(TimerMode, Timer.Active, Timer.Active ? TimeSpan.Zero : Timer.Length, Watch.Active, Watch.Running, Watch.Rounds.Count, Remind.Text == "");
                    foreach (var r in Coming.Take(MostReminders + 1)) Of(r.Text, r.At, r.At <= utc);
                    break;
                case Page.Weather: Of(Weather, TownSet); break;
                case Page.Settings or Page.Welcome:
                    Of(Group, WelcomeStep == 0, SetupTrouble, TownTrouble, CanAsk, Awaited, SigningIn, Settings.Agenda == "", AgendaState, Settings.Tone >= Settings.WindowsTone, Town.Focused, Settings.TownName, Settings.HereName, Settings.Here, Settings.Alerts);
                    break;
            }
            return h.ToHashCode();
        }
    }
}
