using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

// What the wallpaper maker needs Windows for: choosing a picture, painting at the size of the screen and hanging it,
// and painting it again as the time on it changes.
sealed partial class Shell
{
    /// <summary>Which minute the made wallpaper shows.</summary>
    string _madeShows = "";
    bool _making;

    void ActMaker(int which)
    {
        switch ((NotchView.Make)(which / 100))
        {
            case NotchView.Make.Set: HangMade(_win!.Made_.Copy()); break;
            case NotchView.Make.Add: ChooseForMaker(behind: false, replace: false); break;
            case NotchView.Make.Replace: ChooseForMaker(behind: false, replace: true); break;
            case NotchView.Make.BackPicture or NotchView.Make.Back: ChooseForMaker(behind: true, replace: false); break;
        }
    }

    bool _choosing;
    void ChooseForMaker(bool behind, bool replace)
    {
        if (_choosing) return;
        _choosing = true;
        var t = new Thread(() =>
        {
            string? file = null;
            try { file = Wall.Ask("Choose a picture"); }
            finally
            {
                Later(() =>
                {
                    _choosing = false;
                    if (file == null || _win == null) return;
                    _win.MakerPicked(file, behind, replace);
                    _winDirty = true;
                });
            }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    /// <summary>The size of the main screen, in its own dots.</summary>
    static (int Wide, int High) MainScreen()
    {
        var r = MonitorRect(MonitorFromPoint(new Pt(), 1));
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        return w > 0 && h > 0 ? (Math.Min(w, 7680), Math.Min(h, 4320)) : (1920, 1080);
    }

    /// <summary>Reads the pictures away from the window's thread, then paints on it, as the fonts may only be used there.</summary>
    void PaintMade(MakerDesign design, Action<SKImage?> done)
    {
        var (w, h) = MainScreen();
        Task.Run(() =>
        {
            SKImage? back = null;
            var pictures = new Dictionary<string, SKImage?>();
            bool failed = false;
            try
            {
                if (design.Back == "own") back = Wallpapers.Read(design.File, w, h) ?? throw new IOException("The picture can't be read");
                else if (design.Back == "wall" && Wallpapers.Find(design.Wall) is >= 0 and var i)
                {
                    var full = Wallpapers.Fetch(WallWeb.Value, Wallpapers.All[i], WallFolder, _ => { }).GetAwaiter().GetResult();
                    back = Wallpapers.Read(full, w, h) ?? throw new IOException("The picture can't be read");
                }
                foreach (var l in design.Layers.Where(l => l.Kind == "picture"))
                    pictures[l.File] = MakerArt.Load(l.File, Math.Max(w, h)) ?? throw new IOException("The picture can't be read");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException or ArgumentException) { failed = true; }
            Later(() =>
            {
                SKImage? made = null;
                if (!failed)
                {
                    var way = Times.Way;
                    Times.Way = settings.Hours;
                    using var on = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
                    if (on != null)
                    {
                        MakerArt.Draw(on.Canvas, design, w, h, DateTime.Now, back, f => pictures.GetValueOrDefault(f));
                        made = on.Snapshot();
                    }
                    Times.Way = way;
                }
                back?.Dispose();
                foreach (var p in pictures.Values) p?.Dispose();
                done(made);
            });
        });
    }

    static string MadeStart => Path.Combine(WallFolder, "made ");

    /// <summary>It's kept with our other pictures, so that "put my old one back" still means theirs. Two names take turns, or Windows wouldn't notice the change.</summary>
    static string SaveMade(SKImage picture)
    {
        Directory.CreateDirectory(WallFolder);
        string one = MadeStart + "1.jpg", two = MadeStart + "2.jpg";
        var file = File.Exists(one) && (!File.Exists(two) || File.GetLastWriteTimeUtc(one) > File.GetLastWriteTimeUtc(two)) ? two : one;
        using (var data = picture.Encode(SKEncodedImageFormat.Jpeg, 95)) File.WriteAllBytes(file + ".new", data.ToArray());
        File.Move(file + ".new", file, true);
        return file;
    }

    static string Shows(DateTime at) => at.ToString("yyyyMMddHHmm");

    void HangMade(MakerDesign design)
    {
        if (_view.Hanging >= 0 || _making) return;
        (_view.Hanging, _view.Loaded, _winDirty) = (int.MaxValue, 0, true);
        _making = true;
        var at = DateTime.Now;
        PaintMade(design, picture =>
        {
            _view.Hanging = -1;
            _making = false;
            _winDirty = true;
            if (picture == null) { Trouble("Couldn't make the wallpaper"); return; }
            _view.Hanging = int.MaxValue;
            Hang(() => { using (picture) return SaveMade(picture); }, "made", () =>
            {
                settings.Maker.Hung = design;
                (settings.WallFilm, settings.WallMoves) = ("", false);
                _madeShows = Shows(at);
                _backOf = null; // the preview reads what hangs there again
                FollowWalls();
            });
        });
    }

    /// <summary>Every time around: saves what was changed, and keeps the time on a made wallpaper current.</summary>
    void MakerTick()
    {
        if (_win is { MakerUnsaved: true, MakerHeld: false, MakerWords.Focused: false } w) { w.MakerUnsaved = false; settings.Save(); }
        if (_win != null) { var (wide, high) = MainScreenKept(); _win.MakerShape = (float)wide / high; }
        if (settings.Wall != "made" || settings.Maker.Hung is not { Ticks: true } design || _locked || _quit || _making || _view.Hanging >= 0) return;
        var at = DateTime.Now;
        if (_madeShows == Shows(at)) return;
        _madeShows = Shows(at);
        _making = true;
        PaintMade(design, picture =>
        {
            if (picture == null) { _making = false; return; }
            var t = new Thread(() =>
            {
                try
                {
                    // Only while ours is still what hangs there: another one may have been chosen in Windows.
                    if (Wall.Where(MadeStart).Count > 0 && settings.Wall == "made") Wall.Put(SaveMade(picture));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or System.Security.SecurityException) { }
                finally { picture.Dispose(); Later(() => _making = false); }
            }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        });
    }

    (int, int) _mainScreen;
    double _mainScreenAt = -10;
    (int, int) MainScreenKept()
    {
        if (Now - _mainScreenAt > 2) (_mainScreen, _mainScreenAt) = (MainScreen(), Now);
        return _mainScreen;
    }
}
