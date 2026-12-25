using SkiaSharp;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Properties = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace FaceUnlock.Notch;

/// <summary>Follows whatever Windows' own media controls follow: Spotify, browsers, and most players.</summary>
sealed class Music(Action<Track?> changed)
{
    Manager? _all;
    Session? _now;
    int _asked;
    volatile bool _newProps;
    Sleeve? _sleeve;

    public async Task Start()
    {
        _sleeve = new(Picture, Part, Read, Task.Delay);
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
    void Props(Session s, MediaPropertiesChangedEventArgs e) { _newProps = true; Read(); }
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
            var (title, artist) = Names(props);
            string song = Song(s, props);
            if (title == "" && artist == "") { changed(null); return; }
            bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            // The player may have a new picture for the same song, too.
            if (song != _sleeve!.Song || _newProps) { _newProps = false; _ = _sleeve.Look(song); }
            changed(new(title, artist, _sleeve.Art, playing, time.Position - time.StartTime, time.EndTime - time.StartTime,
                time.LastUpdatedTime.Year < 2000 ? DateTime.UtcNow : time.LastUpdatedTime.UtcDateTime, can.IsPlaybackPositionEnabled, can.IsNextEnabled, can.IsPreviousEnabled));
        }
        catch (Exception) { if (mine == _asked) changed(null); } // whatever a player gets wrong, the notch goes on without it
    }

    static (string Title, string Artist) Names(Properties props) => (props.Title ?? "", props.Artist is { Length: > 0 } a ? a : props.AlbumArtist ?? "");
    static string Song(Session s, Properties props) { var (title, artist) = Names(props); return s.SourceAppUserModelId + "\n" + title + "\n" + artist; }

    async Task<(string, byte[]?)> Picture()
    {
        if (_now is not { } s) return ("", null);
        var props = await s.TryGetMediaPropertiesAsync();
        string song = Song(s, props);
        if (props.Thumbnail == null) return (song, null);
        using var stream = await props.Thumbnail.OpenReadAsync();
        if (stream.Size is 0 or > 20_000_000) return (song, null);
        using var copy = new MemoryStream();
        await stream.AsStreamForRead().CopyToAsync(copy);
        return (song, copy.ToArray());
    }

    /// <summary>Spotify's cover has a wide border with its logo below.</summary>
    static SKRectI Part(string song, SKBitmap full) =>
        song.Split('\n')[0].Contains("spotify", StringComparison.OrdinalIgnoreCase) && full is { Width: 300, Height: 300 } ? new(33, 0, 267, 234) : new(0, 0, full.Width, full.Height);

    async void Ask(Func<Session, Windows.Foundation.IAsyncOperation<bool>> what)
    {
        try { if (_now is { } s) await what(s); } catch (Exception) { }
    }
    public void Toggle() => Ask(s => s.TryTogglePlayPauseAsync());
    public void Next() => Ask(s => s.TrySkipNextAsync());
    public void Previous() => Ask(s => s.TrySkipPreviousAsync());
    public void Seek(TimeSpan to) => Ask(s => s.TryChangePlaybackPositionAsync((to + s.GetTimelineProperties().StartTime).Ticks));
}
