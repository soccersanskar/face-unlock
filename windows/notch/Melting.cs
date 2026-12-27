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
        var last = _shown;
        // While one thing still melts, the next one starts from what is seen of both. A few of them, not without end.
        _melts = _before != null && _melt > 0.05 ? _melts + 1 : 0;
        if (_before is { } before && _melts is > 0 and < 4)
        {
            using var recorder = new SKPictureRecorder();
            Mixed(recorder.BeginRecording(SKRect.Union(last.CullRect, before.CullRect)), last, before);
            last = recorder.EndRecording();
            _shown.Dispose();
        }
        _before?.Dispose();
        (_before, _shown, _melt, _fading) = (last, null, 1, true);
    }
    int _melts;

    /// <summary>Added together, what is the same in both doesn't dim halfway.</summary>
    void Mixed(SKCanvas g, SKPicture now, SKPicture before)
    {
        g.SaveLayer();
        using (var comes = Ink(White, 1 - _melt)) g.DrawPicture(now, comes);
        using (var goes = Ink(White, _melt)) { goes.BlendMode = SKBlendMode.Plus; g.DrawPicture(before, goes); }
        g.Restore();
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
                Of(_alert == null, _noteVolume, _noteVolume && Volume.Muted, _noteGadget?.Name, _noteCame, _noteSign, _noteIcon, _noteBad);
                return h.ToHashCode();
            }
            Of(Settings.Few, Settings.Font, Settings.ClockFont, Settings.DateFont, Settings.ClockWeight, Settings.Hours, Settings.Seconds, Settings.DateAs, Settings.SongLine, Power.Percent <= 20 && !Power.PluggedIn, Timer.Paused, Timer.Active && Timer.Left(utc).TotalSeconds <= 10);
            if (!Open)
            {
                Of(DayText, SongText == "", Watch.Running, _lit?.Agent, LimitText, Power.Percent == null, Weather == null);
                if (Soon is { } soon && Has(Slot.Meeting)) Of(Agenda.When(soon, Clock));
                if (Beside is { } d) Of(d.Kind, d.Battery / 4, d.Battery <= 15);
                return h.ToHashCode();
            }
            if (InTray.Contains(Page)) Of(TrayParts.Length);
            Of(Settings.DeskTab, Power.Percent == null, string.Join(",", _tabs.Order()));
            switch (Page)
            {
                case Page.Home:
                    Of(Music == null, Music?.CanNext, Music?.CanPrevious, Music?.CanSeek, Weather == null, Weather?.Icon, Settings.HomeWeather, Settings.HomeQuick, Newer, InCall, InCall ? CallLooks : 0, Soon, Soon is { } m ? Agenda.When(m, Clock) : "", Sung == null);
                    if (Music == null) foreach (var card in Glimpses) Of(card.Page, card.Bad, card.Ring);
                    break;
                case Page.Music:
                    Of(Music == null, Lengthy, Music?.CanNext, Music?.CanPrevious, Music?.CanSeek, Music?.Shuffle == null, Music?.Repeat == null, Singers.Count > 1, Singing_.Name == "", Sung == null, Sung?.Count, HeardBefore.Count == 0);
                    break;
                case Page.Calendar: Of(Next, Next is { } n ? Agenda.When(n, Clock) : "", Settings.Agenda == "", AgendaState, Awaited, SigningIn, DateOnly.FromDateTime(Clock)); break;
                case Page.Claude:
                    Of(Ask, ReadingId, Settings.ClaudeLimits, Sessions.Count > 3);
                    foreach (var s in Sessions.Take(3)) Of(s.Id, s.Doing, s.Agent);
                    foreach (var l in Limits) Of(l);
                    break;
                case Page.Shelf: Of(Phoning, PhoneSaid); break; // the cards of both have ways of their own
                case Page.Find: Of(Results.Count, Query.Text == "", Answering); break;
                case Page.Mirror: Of(Reflection == null, MirrorTrouble); break;
                case Page.Mixer: Of(Apps == null, Apps?.Count); foreach (var app in Apps ?? []) Of(app.Muted); break;
                case Page.Discord: Of(VoiceLooks, DiscordHere); break;
                case Page.Note: Of(NoteText.Text == ""); break;
                case Page.Snippets: Of(SnipEditing, _snipEdit, Snippets.Count == 0); break;
                case Page.Desktop: Of(DeskPart, DeskPart == 0 ? WidgetsLook : 0, Settings.ScreensHere.Length, Clock.Minute, Clock.Hour, Settings.DeskStyle, Settings.Wall, Settings.LookBefore == null, Settings.Looks.Count, OwnWall, Settings.WallBefore == "", Settings.WallFilm, Settings.DeskColour); break;
                case Page.Quick:
                    Of(ControlsPart, PowerMode >= 0, Arranging, Networks?.Count, DiscordHere, DiscordFound, DiscordOpening, DiscordWords, Wifi == null, BluetoothOn == null, CanTape, Brightness == null, More.Gpu == null, More.Disk == null, Ssd, InUse);
                    foreach (var d in Gadgets.Take(3)) Of(d.Name, d.Battery, d.Address);
                    break;
                case Page.Timer:
                    Of(TimerMode, Timer.Active, Watch.Active, Watch.Running, Watch.Rounds.Count, Remind.Text == "");
                    break;
                case Page.Weather: Of(Weather, TownSet); break;
                case Page.More: foreach (var p in TabRest) Of(p, Hint(p) == ""); break;
                case Page.Settings or Page.Welcome:
                    Of(Group, Settings.Gradient, WelcomeStep == 0, SetupTrouble, TownTrouble, CanAsk, Awaited, SigningIn, Settings.Agenda == "", AgendaState, !Settings.OwnTone(Settings.Tone), Town.Focused, Settings.TownName, Settings.HereName, Settings.Here, Settings.Alerts, AlertsRefused, Permissions.Of(Permissions.Notifications)?.State);
                    break;
            }
            return h.ToHashCode();
        }
    }
}
