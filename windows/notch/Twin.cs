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
        (Timer, Watch, OnBreak) = (of.Timer, of.Watch, of.OnBreak);
        (_time, _lookedAt, _doneUntil, _failUntil, _faceAt, _faceSkips) = (of._time, of._lookedAt, of._doneUntil, of._failUntil, of._faceAt, of._faceSkips);
        (_noteText, _noteBad, _noteVolume, _noteAt, _noteFor, _noteIcon, _noteGadget, _noteCame) = (of._noteText, of._noteBad, of._noteVolume, of._noteAt, of._noteFor, of._noteIcon, of._noteGadget, of._noteCame);
        (_alert, _alertHit, _noteSign, _noteColor) = (of._alert, of._alertHit, of._noteSign, of._noteColor);
    }

    /// <summary>The two change places, each on the other's screen, without a visible jump.</summary>
    public void Trade(NotchView with)
    {
        (Hidden, with.Hidden, Slim, with.Slim) = (with.Hidden, Hidden, with.Slim, Slim);
        (_w, with._w, _h, with._h, _r, with._r) = (with._w, _w, with._h, _h, with._r, _r);
        (_rest, with._rest, _swell, with._swell, Rising, with.Rising) = (with._rest, _rest, with._swell, _swell, with.Rising, Rising);
    }
}
