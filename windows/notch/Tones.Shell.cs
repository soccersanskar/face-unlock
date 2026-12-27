using SkiaSharp;

namespace FaceUnlock.Notch;

sealed partial class Shell
{
    (string File, DateTime When, uint Colour)? _tonesOf;
    double _tonesAt;
    bool _toning;

    /// <summary>Reads the colours of the desktop's picture anew when another one is there. Only while the notch is a gradient, as the wallpaper is one of those that can be picked then.</summary>
    void FollowTones()
    {
        // Also while the settings are open, where the choice of surfaces shows it.
        bool hung = settings.Surface == Surfaces.YourWallpaper || settings.Widgets.Any(w => w.Surface == Surfaces.YourWallpaper) || _win != null || _view.Page == Page.Settings;
        if (!hung && settings.Surface != 4 && !settings.Matches) { _tonesOf = null; return; }
        double now = Environment.TickCount64 / 1000.0;
        // At once when it was just chosen, and then every few seconds.
        if (_toning || _tonesOf != null && now < _tonesAt) return;
        _tonesAt = now + 3;
        var paper = Wall.Of(_screen);
        DateTime when = default;
        try { if (paper.File != "") when = File.GetLastWriteTimeUtc(paper.File); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var of = (paper.File, when, (uint)paper.Colour);
        if (_tonesOf == of) return;
        _toning = true;
        Task.Run(() =>
        {
            int[]? tones = null;
            SKImage? small = null;
            try
            {
                using var picture = paper.File == "" ? null : Wallpapers.Read(paper.File, 96, 54);
                using var plain = picture == null ? SKSurface.Create(new SKImageInfo(8, 8)) : null;
                plain?.Canvas.Clear(paper.Colour);
                using var flat = plain?.Snapshot();
                tones = WallTones.Of(picture ?? flat!);
                small = paper.File == "" ? null : Wallpapers.Read(paper.File, 480, 270);
                if (small == null) { using var one = SKSurface.Create(new SKImageInfo(48, 27)); one.Canvas.Clear(paper.Colour); small = one.Snapshot(); }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            Later(() =>
            {
                (_toning, _tonesOf) = (false, of);
                if (small != null) { Surfaces.Hang(small); _dirty = _winDirty = _wallsFresh = true; }
                if (tones == null || tones.SequenceEqual(settings.WallTones)) return;
                settings.WallTones = tones;
                settings.Save();
                _dirty = _winDirty = true;
            });
        });
    }
}
