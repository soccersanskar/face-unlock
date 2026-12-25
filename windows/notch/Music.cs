using SkiaSharp;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace FaceUnlock.Notch;

/// <summary>Follows whatever Windows' own media controls follow: Spotify, browsers, and most players.</summary>
sealed class Music(Action<Track?> changed)
{
    Manager? _all;
    Session? _now;
    int _asked;
    string _artFor = "";
    SKImage? _art;

    public async Task Start()
    {
        // Right after signing in, this part of Windows may not be up yet.
        for (int i = 0; _all == null; i++)
        {
            try { _all = await Manager.RequestAsync(); }
            catch (Exception) when (i < 20) { await Task.Delay(3000); }
        }
        _all.CurrentSessionChanged += (_, _) => Follow();
        Follow();
    }

    void Follow()
    {
        try
        {
            if (_now != null) { _now.MediaPropertiesChanged -= Props; _now.PlaybackInfoChanged -= Playback; _now.TimelinePropertiesChanged -= Timeline; }
            _now = _all!.GetCurrentSession();
            if (_now != null) { _now.MediaPropertiesChanged += Props; _now.PlaybackInfoChanged += Playback; _now.TimelinePropertiesChanged += Timeline; }
        }
        catch (Exception) { _now = null; } // the player closed in the middle of this
        Read();
    }
    void Props(Session s, MediaPropertiesChangedEventArgs e) => Read();
    void Playback(Session s, PlaybackInfoChangedEventArgs e) => Read();
    void Timeline(Session s, TimelinePropertiesChangedEventArgs e) => Read();

    /// <summary>Players send several changes at once, so it waits a moment and reads them together.</summary>
    async void Read()
    {
        int mine = Interlocked.Increment(ref _asked);
        await Task.Delay(90);
        if (mine != _asked) return;
        try
        {
            if (_now is not { } s) { changed(null); return; }
            var info = s.GetPlaybackInfo();
            if (info.PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed) { changed(null); return; }
            var props = await s.TryGetMediaPropertiesAsync();
            if (mine != _asked) return;
            var time = s.GetTimelineProperties();
            var can = info.Controls;
            string title = props.Title ?? "", artist = props.Artist is { Length: > 0 } a ? a : props.AlbumArtist ?? "", key = s.SourceAppUserModelId + "\n" + title + "\n" + artist;
            if (title == "" && artist == "") { changed(null); return; }
            bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            Track Make() => new(title, artist, _art, playing, time.Position - time.StartTime, time.EndTime - time.StartTime,
                time.LastUpdatedTime.Year < 2000 ? DateTime.UtcNow : time.LastUpdatedTime.UtcDateTime, can.IsPlaybackPositionEnabled, can.IsNextEnabled, can.IsPreviousEnabled);

            if (key != _artFor)
            {
                _art = null; // not disposed, because the window may still be drawing it
                changed(Make());
            }
            // The cover often arrives a little after the title.
            for (int i = 0; i < 3 && _art == null && mine == _asked; i++)
            {
                if (i > 0) { await Task.Delay(500); props = await s.TryGetMediaPropertiesAsync(); }
                if (props.Title == title && await Cover(props, s.SourceAppUserModelId) is { } art && mine == _asked) _art = art;
            }
            if (mine != _asked) return;
            _artFor = key;
            changed(Make());
        }
        catch (Exception) { if (mine == _asked) changed(null); } // whatever a player gets wrong, the notch goes on without it
    }

    static async Task<SKImage?> Cover(GlobalSystemMediaTransportControlsSessionMediaProperties props, string app)
    {
        if (props.Thumbnail == null) return null;
        using var stream = await props.Thumbnail.OpenReadAsync();
        if (stream.Size is 0 or > 20_000_000) return null;
        using var copy = new MemoryStream();
        await stream.AsStreamForRead().CopyToAsync(copy);
        copy.Position = 0;
        using var full = SKBitmap.Decode(copy);
        if (full == null) return null;
        // Spotify's cover has a wide border with its logo below.
        var part = app.Contains("spotify", StringComparison.OrdinalIgnoreCase) && full is { Width: 300, Height: 300 } ? new SKRectI(33, 0, 267, 234) : new SKRectI(0, 0, full.Width, full.Height);
        using var cut = new SKBitmap();
        return full.ExtractSubset(cut, part) ? SKImage.FromBitmap(cut) : SKImage.FromBitmap(full);
    }

    async void Ask(Func<Session, Windows.Foundation.IAsyncOperation<bool>> what)
    {
        try { if (_now is { } s) await what(s); } catch (Exception) { }
    }
    public void Toggle() => Ask(s => s.TryTogglePlayPauseAsync());
    public void Next() => Ask(s => s.TrySkipNextAsync());
    public void Previous() => Ask(s => s.TrySkipPreviousAsync());
    public void Seek(TimeSpan to) => Ask(s => s.TryChangePlaybackPositionAsync((to + s.GetTimelineProperties().StartTime).Ticks));
}
