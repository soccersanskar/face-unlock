using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The cover of what plays. Many players change the title first and the picture a moment later, and until then
/// Windows still hands out the picture of the song before. So it keeps looking for a while after every change.
/// </summary>
/// <param name="read">The song that plays now and its picture as it is at this moment.</param>
/// <param name="crop">The part of the picture to show.</param>
/// <param name="changed">There is another cover, or none any more.</param>
/// <param name="wait">Waits this many milliseconds.</param>
public sealed class Sleeve(Func<Task<(string Song, byte[]? Picture)>> read, Func<string, SKBitmap, SKRectI> crop, Action changed, Func<int, Task> wait)
{
    static readonly int[] Looks = [0, 250, 400, 700, 1200, 2000, 3500];
    int _turn;
    string _of = ""; // the song that the cover was settled for
    byte[]? _picture;

    /// <summary>The song it last looked for.</summary>
    public string Song { get; private set; } = "";
    public SKImage? Art { get; private set; }

    /// <summary>Looks for the cover of this song, now and a few times more.</summary>
    public async Task Look(string song)
    {
        int mine = Interlocked.Increment(ref _turn);
        // From one player to another, the picture is surely not the right one.
        if (App(song) != App(Song)) (Art, _picture) = (null, null);
        Song = song;
        for (int i = 0; i < Looks.Length; i++)
        {
            if (i > 0) await wait(Looks[i]);
            if (mine != _turn) return;
            byte[]? picture = null;
            try { (var now, picture) = await read(); if (now != song) continue; }
            catch (Exception) { } // players come and go in the middle of this
            if (mine != _turn) return;
            if (picture is { Length: > 0 })
            {
                // The same picture may be right, for another song of the same album, or still be the old one.
                if (Art != null && _picture is { } had && picture.AsSpan().SequenceEqual(had)) continue;
                if (Decode(song, picture) is { } art)
                {
                    // The one before isn't disposed, because the window may still be drawing it.
                    (Art, _picture, _of) = (art, picture, song);
                    changed();
                    continue;
                }
            }
            // This song has no picture, so the one of the song before has to go.
            if (i >= 2 && _of != song)
            {
                _of = song;
                if (Art != null) { (Art, _picture) = (null, null); changed(); }
            }
        }
        _of = song;
    }

    static string App(string song) => song.Split('\n')[0];

    SKImage? Decode(string song, byte[] picture)
    {
        try
        {
            using var full = SKBitmap.Decode(picture);
            if (full == null) return null;
            using var cut = new SKBitmap();
            return full.ExtractSubset(cut, crop(song, full)) ? SKImage.FromBitmap(cut) : SKImage.FromBitmap(full);
        }
        catch (Exception) { return null; }
    }
}
