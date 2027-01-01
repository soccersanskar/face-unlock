using System.Runtime.InteropServices;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>When the pointers are put on, and what the page of the pointer asks for.</summary>
sealed partial class Shell
{
    const int PointerSoon = 0x5150;

    /// <summary>A moment later and once, so that dragging a color doesn't draw them for every step.</summary>
    void PointersSoon() => SetTimer(_hwnd, PointerSoon, 150, 0);

    void Pointers_()
    {
        KillTimer(_hwnd, PointerSoon);
        PointerSwap.Apply(settings);
        Clicks.Set(settings.CursorClicks, settings.CursorInk);
    }

    void PointersOff() { Clicks.Set(0, default); PointerSwap.GiveBack(); }

    /// <summary>Their picture, for the page to show. Only read while there is one.</summary>
    void PointerPictureRead()
    {
        var path = Path.Combine(Settings.Folder, "Pointers", Path.GetFileName(settings.CursorPicture));
        _view.PointerPicture = settings.CursorPicture.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? SKImage.FromEncodedData(path) : null;
        if (_win != null) _win.PointerPicture = _view.PointerPicture;
    }

    void PointerPick()
    {
        if (Wall.AskPointer() is not { } chosen) return;
        if (PointerSwap.Keep(chosen) is not { } name) { Trouble("That file can't be used as a pointer"); return; }
        (settings.CursorPicture, settings.CursorTip) = (name, "0,0");
        PointerDone();
    }

    void PointerDrop() { settings.CursorPicture = ""; PointerDone(); }

    void PointerTipAt(int cell)
    {
        settings.Tip = (cell % 16 / 15f, cell / 16 / 15f);
        PointerDone();
    }

    void PointerDone()
    {
        settings.Save();
        PointerPictureRead();
        Pointers_();
        Changed();
    }

}
