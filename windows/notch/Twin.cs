namespace FaceUnlock.Notch;

/// <summary>With the notch on every screen, one of them can be opened, and the others are twins of it that stay closed.</summary>
public sealed partial class NotchView
{
    /// <summary>Closed again, and no longer on its way there.</summary>
    public bool Shut => !Open && _open < 0.02;

    /// <summary>Takes over what there is to show. How it moves, and whether it's hidden, is its own.</summary>
    public void Mirror(NotchView of)
    {
        (Settings, Clock, Power, Calm, Track, Weather, Gadgets, _limits, Meetings) = (of.Settings, of.Clock, of.Power, of.Calm, of.Track, of.Weather, of.Gadgets, of._limits, of.Meetings);
        (Sessions, Volume, InUse, MicMuted, Downloading, Beat, CanTape, Tape, TapeSince) = (of.Sessions, of.Volume, of.InUse, of.MicMuted, of.Downloading, of.Beat, of.CanTape, of.Tape, of.TapeSince);
        (Timer, Watch) = (of.Timer, of.Watch);
        (DiscordHere, DiscordLinked, DiscordTalks, Voice) = (of.DiscordHere, of.DiscordLinked, of.DiscordTalks, of.Voice);
        (_time, _lookedAt, _doneUntil, _failUntil, _faceAt, _faceSkips) = (of._time, of._lookedAt, of._doneUntil, of._failUntil, of._faceAt, of._faceSkips);
        (_noteText, _noteBad, _noteVolume, _noteAt, _noteFor, _noteIcon, _noteGadget, _noteCame) = (of._noteText, of._noteBad, of._noteVolume, of._noteAt, of._noteFor, of._noteIcon, of._noteGadget, of._noteCame);
        (_alert, _stack, _alertHit, _noteSign, _noteColor, _livelyAt) = (of._alert, of._stack, of._alertHit, of._noteSign, of._noteColor, of._livelyAt);
    }

    /// <summary>Looks exactly like that one, and moves on from there.</summary>
    public void Copy(NotchView of)
    {
        (Travel, Hidden, Slim) = (of.Travel, of.Hidden, of.Slim);
        Mirror(of);
        (Beneath, of.Beneath) = (of.Beneath, null);
        // Everything in it is in its place at once.
        Calm = true;
        Move(0.001);
        Calm = of.Calm;
        (_w, _h, _r, _front, _behind) = (of._w, of._h, of._r, of._front, of._behind);
        (_rest, _swell, _note, _face, _island, _lightColour, _turned, _headed, _halo) = (of._rest, of._swell, of._note, of._face, of._island, of._lightColour, of._turned, of._headed, of._halo);
    }

    /// <summary>The two change places, each on the other's screen, without a visible jump.</summary>
    public void Trade(NotchView with)
    {
        (Hidden, with.Hidden, Slim, with.Slim) = (with.Hidden, Hidden, with.Slim, Slim);
        (_w, with._w, _h, with._h, _r, with._r) = (with._w, _w, with._h, _h, with._r, _r);
        (_rest, with._rest, _swell, with._swell, Rising, with.Rising) = (with._rest, _rest, with._swell, _swell, with.Rising, Rising);
        (Beneath, with.Beneath) = (with.Beneath, Beneath);
    }
}
