using SkiaSharp;

namespace FaceUnlock.Notch;

// The window's pages for everything on the desktop, and taking back what was changed.
public sealed partial class NotchView
{
    // ---- the clock on the desktop ----

    void ClockBlocks(List<Block> all)
    {
        all.Add(new("", [new("clock shown", "Desktop clock", "", 220, (g, at, a) =>
        {
            var box = SKRect.Create(at.Left, at.Top, at.Width, at.Height - 8);
            g.Save();
            using (var round = new SKRoundRect(box, 20)) g.ClipRoundRect(round, SKClipOperation.Intersect, true);
            Pasted(g, Hanging_, box, 0, a, 0, rim: false);
            Clocked(g, box, Settings.DeskStyle, Settings.DeskInk, 0.86f, a * Lerp(0.45, 1, Seen("clock is on", Settings.Desk)), true);
            g.Restore();
        }) { Words = "preview clock desktop" }], false));
        all.Add(new("Style", [new("desk styles", "Style of the clock", "", 96, DeskPictures) { Words = "clock desktop style " + string.Join(' ', DeskClock.Styles) }], false));
    }

    // ---- the drawn choices of the shape ----

    void ShapePictures(SKCanvas g, SKRect at, double a)
    {
        int row = Settings.Find("Shape"), now = Settings.Rows[row].Get(Settings);
        var names = Settings.Rows[row].Choices!;
        for (int i = 0; i < names.Length; i++)
        {
            var box = SKRect.Create(at.Left + i * 156, at.Top, 140, 64);
            int which = row * 10 + i;
            Push(g, box, Do.Setting, which);
            Pasted(g, Hanging_, box, 14, a, Hover(Do.Setting, which));
            using (var black = Ink(SKColors.Black, a))
            {
                if (i == 0)
                {
                    // Grown out of the top edge.
                    g.Save();
                    g.ClipRect(box);
                    g.DrawRoundRect(SKRect.Create(box.MidX - 32, box.Top - 12, 64, 32), 11, 11, black);
                    g.Restore();
                }
                else g.DrawRoundRect(SKRect.Create(box.MidX - 32, box.Top + 8, 64, 20), 10, 10, black);
            }
            double on = Seen("shape " + i, now == i, 16);
            Chosen_(g, box, 14, a * on);
            g.Restore();
            NameUnder(this, g, names[i], box, a, on);
            Spot(new SKRect(box.Left, box.Top, box.Right, box.Bottom + 20), Do.Setting, which);
        }
        // One stop for the keyboard, where the arrows choose.
        Stopping("row " + row, new SKRect(at.Left, at.Top, at.Left + names.Length * 156 - 16, at.Top + 64), default, 14, row);
    }

    // ---- wallpapers that move ----

    sealed class Loop(WallMotion scene, SKBitmap shown) : IDisposable
    {
        public readonly WallMotion Scene = scene;
        public readonly SKBitmap Shown = shown;
        public SKImage? Now;
        public double At;
        public int Frame;
        public void Dispose() { Scene.Dispose(); Shown.Dispose(); Now?.Dispose(); }
    }
    readonly Dictionary<int, Loop> _loops = [];
    bool _plays;
    double _playedAt;
    const double PlayStep = 1 / 20.0;

    /// <summary>The small picture, moving. On battery only the one that's pointed at, and with movement off none.</summary>
    SKImage? Moving_(int i)
    {
        var small = Small(i);
        if (small == null || Calm || !Power.PluggedIn && Hover(Do.WallAlive, i) < 0.5) return small;
        if (!_loops.TryGetValue(i, out var p))
        {
            if (Wallpapers.Motion(i, small, 1.7 * Settings.MoveStrength / 100.0) is not { } scene) return small;
            _loops[i] = p = new(scene, new SKBitmap(new SKImageInfo(small.Width, small.Height, SKColorType.Bgra8888, SKAlphaType.Opaque)));
            p.At = -1;
        }
        p.Frame = _frame;
        _plays = true;
        if (_time - p.At >= PlayStep || p.Now == null)
        {
            p.At = _time;
            if (p.Scene.Step(40 + i + _time * Settings.MoveSpeed / 100.0) || p.Now == null)
            {
                foreach (var r in p.Scene.Changed) p.Scene.Paint(p.Shown.GetPixels() + r.Top * p.Shown.RowBytes + r.Left * 4, p.Shown.RowBytes, r);
                p.Now?.Dispose();
                p.Now = SKImage.FromBitmap(p.Shown);
            }
        }
        return p.Now;
    }

    sealed class Reel(SKCodec codec) : IDisposable
    {
        public readonly SKCodec Codec = codec;
        public readonly SKBitmap Shown = new(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        public SKImage? Now;
        public int At = -1, Frame;
        public void Dispose() { Codec.Dispose(); Shown.Dispose(); Now?.Dispose(); }
    }
    readonly Dictionary<int, Reel> _reels = [];
    const double ReelStep = 1 / 8.0;

    /// <summary>The small loop of a video, as it is now.</summary>
    SKImage? Reeling(int i)
    {
        var small = Small(i);
        if (Calm || !Power.PluggedIn && Hover(Do.WallAlive, i) < 0.5) return small;
        if (!_reels.TryGetValue(i, out var r))
        {
            var file = Wallpapers.LoopOf(i);
            if (!File.Exists(file) || SKCodec.Create(file) is not { } codec) return small;
            _reels[i] = r = new(codec);
        }
        r.Frame = _frame;
        _plays = true;
        int frames = Math.Max(1, r.Codec.FrameCount), at = (int)(_time / ReelStep) % frames;
        // Each frame builds on the one before, so none is left out. After a pause it goes on from where it was.
        if (at != r.At)
        {
            int next = r.At < 0 ? 0 : (r.At + 1) % frames;
            var options = new SKCodecOptions(next) { PriorFrame = next == 0 ? -1 : next - 1 };
            if (r.Codec.GetPixels(r.Shown.Info, r.Shown.GetPixels(), options) is SKCodecResult.Success or SKCodecResult.IncompleteInput)
            {
                r.At = next;
                r.Now?.Dispose();
                r.Now = SKImage.FromBitmap(r.Shown);
            }
        }
        return r.Now ?? small;
    }

    /// <summary>Lets go of those that are out of sight, or of all of them.</summary>
    void EndPlaying(bool all = false)
    {
        foreach (var i in _loops.Where(p => all || p.Value.Frame < _frame - 1).Select(p => p.Key).ToArray()) { _loops[i].Dispose(); _loops.Remove(i); }
        foreach (var i in _reels.Where(p => all || p.Value.Frame < _frame - 1).Select(p => p.Key).ToArray()) { _reels[i].Dispose(); _reels.Remove(i); }
    }

    int _strengthWas = 100;

    void AliveBlocks(List<Block> all)
    {
        all.Add(new("", [Link("own film", "Your own video", "Plays on your desktop, without sound", "Pick", new(Do.WallFilm))]));
        // The videos first, then the pictures that move by themselves.
        foreach (int k in Enumerable.Range(0, Wallpapers.Kinds.Length).OrderBy(k => Wallpapers.Kinds[k] switch { "Animated" => 0, "Gaming" => 1, _ => 2 }))
        {
            var moving = Wallpapers.Of(k).Where(i => Wallpapers.All[i].Moves.Length > 0 || Wallpapers.All[i].Video != null).ToArray();
            if (moving.Length == 0) continue;
            var kind = Wallpapers.Kinds[k] switch { "Live" => "Anime places", "Animated" => "Videos", var name => name };
            all.Add(new(kind, [AliveTiles(kind, moving)], false));
        }
    }

    Entry AliveTiles(string kind, int[] which)
    {
        const int across = 3;
        const float tall = 133, gap = 18;
        return new("alive " + kind, "Animated wallpapers", "", (which.Length + across - 1) / across * (tall + 30) - 4, (g, at, a) =>
        {
            float wide = (at.Width - (across - 1) * gap) / across;
            for (int n = 0; n < which.Length; n++)
            {
                int i = which[n];
                var box = SKRect.Create(at.Left + n % across * (wide + gap), at.Top + n / across * (tall + 30), wide, tall);
                var hit = new SKRect(box.Left, box.Top, box.Right, box.Bottom + 20);
                double on = Seen("alive wall " + i, Settings.WallMoves && Settings.WallFilm == "" && Settings.Wall == Wallpapers.All[i].Id, 16), busy = Seen("alive hangs " + i, Hanging == i);
                bool seen = box.Bottom > _winFrom && box.Top < WindowTall;
                Push(g, box, Do.WallAlive, i);
                if (seen)
                {
                    var picture = Wallpapers.All[i].Video != null ? Reeling(i) : Moving_(i);
                    if (picture != null)
                    {
                        g.Save();
                        using (var round = new SKRoundRect(box, 12)) g.ClipRoundRect(round, SKClipOperation.Intersect, true);
                        float fill = Math.Max(box.Width / picture.Width, box.Height / picture.Height), w = picture.Width * fill, h = picture.Height * fill;
                        using var ink = Ink(White, a * Showing(i));
                        g.DrawImage(picture, SKRect.Create(box.MidX - w / 2, box.MidY - h / 2, w, h), new SKSamplingOptions(SKFilterMode.Linear), ink);
                        g.Restore();
                    }
                }
                if (busy > 0.01) OnItsWay(g, box, a * busy);
                Chosen_(g, box, 12, a * on);
                g.Restore();
                NameUnder(this, g, Wallpapers.All[i].Name, box, a, on);
                Spot(hit, Do.WallAlive, i);
                Stopping("alive " + i, box, new(Do.WallAlive, i), 12);
            }
        }) { Words = "animated moving live wallpaper " + string.Join(' ', which.Select(i => Wallpapers.All[i].Name)) };
    }

    // ---- taking it back ----

    int[]? _known;
    readonly List<int[]> _past = [];
    const int PastMost = 60;

    /// <summary>A setting that can be taken back or reset: not a button or a field, not one that only says another one's thing, and nothing that writes into other programs.</summary>
    static bool Takeable(Settings.Row row) => row.Paste == Do.None && !row.Typed && !row.Words && row.Changing == null
        && row.Label is not ("Notch in the colors of the wallpaper" or "When nothing goes on" or "Claude Code" or "Claude Code's limits" or "Answer its requests here" or "Design");

    int[] NowAll() => [.. Settings.Rows.Select(r => Takeable(r) ? r.Get(Settings) : 0)];

    /// <summary>Notices what was changed, once a slider was let go.</summary>
    void Remember()
    {
        if (Pressed.What == Do.Slide) return;
        var now = NowAll();
        if (_known != null && !now.SequenceEqual(_known))
        {
            _past.Add(_known);
            if (_past.Count > PastMost) _past.RemoveAt(0);
        }
        _known = now;
    }

    List<(int Row, int Value)> Differs(int[] to, IEnumerable<int> rows) => [.. rows.Where(i => Takeable(Settings.Rows[i]) && Settings.Rows[i].Get(Settings) != to[i])
        // Following the wallpaper changes others, so it goes first and they have the last word.
        .OrderBy(i => Settings.Rows[i].Label == "Match everything to the wallpaper" ? 0 : 1).Select(i => (i, to[i]))];

    /// <summary>What to set to have it as before the last change. It counts as done.</summary>
    public List<(int Row, int Value)> TakeBack()
    {
        if (_past.Count == 0) return [];
        var to = _past[^1];
        _past.RemoveAt(_past.Count - 1);
        _known = null;
        _fading = true;
        return Differs(to, Enumerable.Range(0, Settings.Rows.Length));
    }

    IEnumerable<int> OnThisPage() => BlocksOf(_winPage).SelectMany(b => b.Entries).Where(e => e.Row >= 0).Select(e => e.Row).Distinct();
    static int[]? _defaults;
    static int[] Defaults
    {
        get
        {
            if (_defaults != null) return _defaults;
            var fresh = new Settings { Made = int.MaxValue };
            return _defaults = [.. Settings.Rows.Select(r => Takeable(r) ? r.Get(fresh) : 0)];
        }
    }

    /// <summary>What to set to have this page as it came.</summary>
    public List<(int Row, int Value)> PageReset() => Differs(Defaults, OnThisPage());

    /// <summary>The buttons beside the title: they're only there when there's something to do.</summary>
    void EditButtons(SKCanvas g, float right)
    {
        bool undo = _past.Count > 0, reset = !Seeking && _winPage != "Permissions" && PageReset().Count > 0;
        float x = right;
        void One(string word, int which, bool there, bool strong = false)
        {
            double seen = Seen("edit " + which, there);
            float w = Text.Width(word, 12.5f, Semi) + 26;
            if (seen > 0.01)
            {
                int hots = _hot.Count, stops = _halts.Count;
                Knob(g, SKRect.Create(x - w, 24.5f, w, 28), word, seen, new(Do.Window, which), strong);
                if (!there) { _hot.RemoveRange(hots, _hot.Count - hots); _halts.RemoveRange(stops, _halts.Count - stops); }
            }
            x -= (w + 8) * (float)seen;
        }
        One("Done", WinDone, undo, true);
        One("Reset page", WinReset, reset);
        One("Undo", WinUndo, undo);
    }
}
