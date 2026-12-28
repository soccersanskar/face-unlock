using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>Takes files that are dropped on the notch.</summary>
sealed unsafe class DropTarget(Func<bool> accepts, Action<string[]?> over, Action<Pt> moved, Action<string[], Pt> dropped) : IDropTarget
{
    static FORMATETC Files = new() { cfFormat = 15, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
    /// <summary>A file from the shelf itself is being dragged.</summary>
    public bool Own;
    bool _files;

    // A link if the other app offers it, else a copy. Never a move, which would delete the original.
    int Effect(int offered) => !_files ? 0 : (offered & 4) != 0 ? 4 : offered & 1;

    public int DragEnter(IDataObject data, int keys, Pt at, ref int effect)
    {
        _files = !Own && accepts() && data.QueryGetData(ref Files) == 0;
        effect = Effect(effect);
        // Knowing which files they are decides what can be done with them.
        if (_files) { over(Read(data) ?? []); moved(at); }
        return 0;
    }
    public int DragOver(int keys, Pt at, ref int effect) { effect = Effect(effect); if (_files) moved(at); return 0; }
    public int DragLeave() { if (_files) over(null); return 0; }
    public int Drop(IDataObject data, int keys, Pt at, ref int effect)
    {
        effect = Effect(effect);
        if (!_files) return 0;
        var paths = Read(data);
        over(null);
        if (paths is { Length: > 0 }) dropped(paths, at); else effect = 0;
        return 0;
    }

    static string[]? Read(IDataObject data)
    {
        try
        {
            data.GetData(ref Files, out var medium);
            try
            {
                uint n = DragQueryFileW(medium.unionmember, uint.MaxValue, null, 0);
                var paths = new List<string>();
                for (uint i = 0; i < n; i++)
                {
                    uint length = DragQueryFileW(medium.unionmember, i, null, 0);
                    var name = new char[length + 1];
                    fixed (char* p = name) DragQueryFileW(medium.unionmember, i, p, length + 1);
                    paths.Add(new string(name, 0, (int)length));
                }
                return [.. paths];
            }
            finally { ReleaseStgMedium(ref medium); }
        }
        catch (COMException) { return null; }
    }
}

/// <summary>Ends a drag when the button is let go, or on Esc.</summary>
sealed class Dragging(Action? each) : IDropSource
{
    public int QueryContinueDrag(bool escape, int keys)
    {
        each?.Invoke();
        return escape ? 0x40101 : (keys & 1) == 0 ? 0x40100 : 0;
    }
    public int GiveFeedback(int effect) => 0x40102;
}

static class ShelfIcons
{
    static object? Item(string path, Guid iid) => SHCreateItemFromParsingName(path, 0, iid, out var item) == 0 ? item : null;

    /// <summary>Lets go of a file wherever the pointer drops it. Returns once it has been dropped.</summary>
    public static int DragOut(nint hwnd, string path, Action? each = null)
    {
        if (Item(path, typeof(IShellItem).GUID) is not IShellItem item) return -1;
        // BHID_DataObject
        if (item.BindToHandler(0, new("b8c0bd9f-ed24-455c-83e6-d5390c4fe8c4"), typeof(IDataObject).GUID, out var data) is var failed and not 0) return failed;
        var source = new Dragging(each);
        // Explorer's way shows the file under the pointer. The plain one is a spare.
        int result = SHDoDragDrop(hwnd, (IDataObject)data, source, 1 | 4, out _);
        return result >= 0 ? result : DoDragDrop((IDataObject)data, source, 1 | 4, out _);
    }

    /// <summary>What Windows calls an app or a file. Empty if it doesn't know it.</summary>
    public static string NameOf(string path)
    {
        try
        {
            if (Item(path, typeof(IShellItem).GUID) is not IShellItem item || item.GetDisplayName(0, out nint name) != 0) return "";
            var words = Marshal.PtrToStringUni(name) ?? "";
            Marshal.FreeCoTaskMem(name);
            return words;
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { return ""; }
    }

    /// <summary>The picture Explorer shows for a file: a preview for photos, an icon for the rest.</summary>
    public static SKImage? Load(string path, int side = 96)
    {
        bool app = path.StartsWith("shell:AppsFolder", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
        if (!app) return Raw(path, side);
        // An app without a large icon comes back small, in a thin frame. So it is cut to what is drawn, wherever it is shown,
        // and asked for again at the usual smaller sizes, where Windows may hand over more of it.
        SKImage? cut = null;
        foreach (int ask in new[] { 256, 128, 96 })
        {
            if (Raw(path, ask) is not { } got) continue;
            var drawn = DockApps.Trimmed(got);
            if (drawn != got) got.Dispose();
            if (cut == null || drawn.Width > cut.Width) { cut?.Dispose(); cut = drawn; }
            else drawn.Dispose();
            if (cut.Width >= 96) break;
        }
        if (cut == null) return null;
        if (cut.Width <= side) return cut;
        using var small = SKSurface.Create(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Premul));
        small.Canvas.Clear(SKColors.Black.WithAlpha(0));
        small.Canvas.DrawImage(cut, SKRect.Create(side, side), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        cut.Dispose();
        return small.Snapshot();
    }

    static SKImage? Raw(string path, int side)
    {
        try
        {
            if (Item(path, typeof(IShellItemImageFactory).GUID) is not IShellItemImageFactory factory) return null;
            if (factory.GetImage(new Sz { W = side, H = side }, 0, out nint bitmap) != 0) return null;
            nint dc = CreateCompatibleDC(0);
            try
            {
                var info = new BitmapInfo { Size = 40 };
                if (GetDIBits(dc, bitmap, 0, 0, null, ref info, 0) == 0) return null;
                int w = info.Width, h = Math.Abs(info.Height);
                info = new BitmapInfo { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
                var bits = new byte[w * h * 4];
                if (GetDIBits(dc, bitmap, 0, (uint)h, bits, ref info, 0) == 0) return null;
                bool alpha = false;
                for (int i = 3; i < bits.Length && !alpha; i += 4) alpha = bits[i] != 0;
                if (!alpha)
                {
                    // A picture without see-through parts leaves these at zero, which would make a hole in the notch.
                    if (!bits.AsSpan().ContainsAnyExcept((byte)0)) return null;
                    for (int i = 3; i < bits.Length; i += 4) bits[i] = 255;
                }
                return SKImage.FromPixelCopy(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul), bits, w * 4);
            }
            finally { DeleteDC(dc); DeleteObject(bitmap); }
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { return null; }
    }
}
