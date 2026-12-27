using System.Runtime;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// Gives back the memory that only the start, the open notch and the settings needed. It waits until all of that has been out of sight
/// for a while, and then does it once, so nobody sees it and nothing is read again a moment later.
/// </summary>
sealed partial class Shell
{
    const double TidyAfterStart = 25, TidyAfterUse = 12;
    double _tidyAt = -1;

    void Tidy()
    {
        if (_view.Open || _win != null || _permit != null)
        {
            _tidyAt = Now + TidyAfterUse;
            return;
        }
        if (_tidyAt < 0) _tidyAt = Now + TidyAfterStart;
        if (_tidyAt == 0 || Now < _tidyAt || _view.Moving || _windowMoves || _dockMoves || Grab.Open || _view.Tape != Taping.No) return;
        _tidyAt = 0;
        // The small pictures of the wallpapers are read again when somebody looks at them, which is quick.
        (_view.Walls, _wallsDrawn, _view.OldLook) = ([], false, null);
        SKGraphics.PurgeAllCaches();
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        // What Windows had to load only for the start needn't stay in memory either.
        SetProcessWorkingSetSize(-1, -1, -1);
    }

    /// <summary>Skia keeps pictures it has already scaled. It never needs as much for that as it would take.</summary>
    static void Frugal()
    {
        SKGraphics.SetResourceCacheTotalByteLimit(8 << 20);
        SKGraphics.SetFontCacheLimit(1 << 20);
    }

    [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(nint process, nint least, nint most);
}
