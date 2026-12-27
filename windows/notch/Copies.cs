using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// What was copied lately. It lives in memory and is gone when the notch closes, except for pinned text, which is
/// kept encrypted for this Windows account. Anything a password manager marks as private is skipped.
/// </summary>
sealed unsafe class Copies
{
    const int MaxItems = 40, MaxPictures = 10, MaxText = 200_000, MaxPicture = 60_000_000;
    const uint TextFormat = 13, DibFormat = 8;
    static readonly uint Png = RegisterClipboardFormatW("PNG"), Never = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing"),
        Ignore = RegisterClipboardFormatW("Clipboard Viewer Ignore"), Allowed = RegisterClipboardFormatW("CanIncludeInClipboardHistory"),
        Upload = RegisterClipboardFormatW("CanUploadToCloudClipboard");

    sealed record Item(Clip Clip, byte[]? Dib, byte[]? Png);
    readonly List<Item> _items = [];
    int _next = 1;

    static string PinFile => Path.Combine(Settings.Folder, "pinned.dat");
    public IReadOnlyList<Clip> Clips { get; private set; } = [];
    void Publish() => Clips = [.. _items.Select(i => i.Clip)];

    public void LoadPins()
    {
        try
        {
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(PinFile), null, DataProtectionScope.CurrentUser);
            foreach (var text in JsonSerializer.Deserialize<string[]>(plain) ?? []) _items.Add(new(new(_next++, text, null, true), null, null));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException) { }
        Publish();
    }

    void SavePins()
    {
        try
        {
            var texts = _items.Where(i => i.Clip is { Pinned: true, Picture: null }).Select(i => i.Clip.Text).ToArray();
            if (texts.Length == 0) { File.Delete(PinFile); return; }
            Directory.CreateDirectory(Settings.Folder);
            File.WriteAllBytes(PinFile, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(texts), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { }
    }

    static bool Open(nint hwnd)
    {
        // The app that copied may still be holding it.
        for (int i = 0; i < 8; i++) { if (OpenClipboard(hwnd)) return true; Thread.Sleep(12); }
        return false;
    }

    static byte[]? Read(uint format, int max)
    {
        nint h = GetClipboardData(format);
        if (h == 0) return null;
        nint p = GlobalLock(h);
        if (p == 0) return null;
        try { nuint n = GlobalSize(h); return n == 0 || n > (nuint)max ? null : new ReadOnlySpan<byte>((void*)p, (int)n).ToArray(); }
        finally { GlobalUnlock(h); }
    }

    /// <summary>Called when something was copied anywhere in Windows.</summary>
    public void Changed(nint hwnd)
    {
        if (IsClipboardFormatAvailable(Never) || IsClipboardFormatAvailable(Ignore) || !Open(hwnd)) return;
        byte[]? text = null, dib = null, png = null;
        try
        {
            if (IsClipboardFormatAvailable(Allowed) && Read(Allowed, 64) is [0, ..]) return;
            if (IsClipboardFormatAvailable(TextFormat)) text = Read(TextFormat, MaxText * 2);
            else
            {
                if (IsClipboardFormatAvailable(Png)) png = Read(Png, MaxPicture);
                if (IsClipboardFormatAvailable(DibFormat)) dib = Read(DibFormat, MaxPicture);
            }
        }
        finally { CloseClipboard(); }

        if (text != null)
        {
            var s = Encoding.Unicode.GetString(text);
            int end = s.IndexOf('\0');
            if (end >= 0) s = s[..end];
            s = s.Replace("\r\n", "\n");
            if (string.IsNullOrWhiteSpace(s)) return;
            var old = _items.FirstOrDefault(i => i.Clip.Picture == null && i.Clip.Text == s);
            if (old != null) _items.Remove(old);
            Add(old ?? new(new(_next++, s, null, false), null, null));
        }
        else if (Decode(png, dib) is { } thumb)
        {
            var old = _items.FirstOrDefault(i => Same(i.Png, png) && Same(i.Dib, dib));
            if (old != null) { _items.Remove(old); thumb.Dispose(); }
            Add(old ?? new(new(_next++, "", thumb, false), dib, png));
        }
    }

    /// <summary>
    /// The text on the clipboard if it may be remembered for a while: nothing that is marked as private, as a password
    /// manager does.
    /// </summary>
    public static string? TextToKeep(nint hwnd)
    {
        if (IsClipboardFormatAvailable(Never) || IsClipboardFormatAvailable(Ignore) || !IsClipboardFormatAvailable(TextFormat) || !Open(hwnd)) return null;
        try
        {
            if (IsClipboardFormatAvailable(Allowed) && Read(Allowed, 64) is [0, ..]) return null;
            var s = Read(TextFormat, MaxText * 2) is { } b ? Encoding.Unicode.GetString(b).Split('\0')[0].Replace("\r\n", "\n") : "";
            return string.IsNullOrWhiteSpace(s) ? null : s;
        }
        finally { CloseClipboard(); }
    }

    static bool Same(byte[]? a, byte[]? b) => a == null ? b == null : b != null && a.AsSpan().SequenceEqual(b);

    void Add(Item item)
    {
        // Pinned ones stay in front.
        _items.Insert(item.Clip.Pinned ? 0 : _items.Count(i => i.Clip.Pinned), item);
        while (_items.Count(i => !i.Clip.Pinned) > MaxItems) _items.RemoveAt(_items.FindLastIndex(i => !i.Clip.Pinned));
        while (_items.Count(i => i.Clip is { Pinned: false, Picture: not null }) > MaxPictures)
            _items.RemoveAt(_items.FindLastIndex(i => i.Clip is { Pinned: false, Picture: not null }));
        Publish();
    }

    /// <summary>A small version for the card.</summary>
    static SKImage? Decode(byte[]? png, byte[]? dib)
    {
        try
        {
            using var full = png != null ? SKBitmap.Decode(png) : dib is { Length: > 40 } ? SKBitmap.Decode(AsFile(dib)) : null;
            if (full == null) return null;
            float s = Math.Min(1, 420f / Math.Min(full.Width, full.Height));
            using var small = full.Resize(new SKImageInfo(Math.Max(1, (int)(full.Width * s)), Math.Max(1, (int)(full.Height * s)), SKColorType.Bgra8888, SKAlphaType.Premul),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            return small == null ? null : SKImage.FromBitmap(small);
        }
        catch (Exception e) when (e is ArgumentException or OverflowException) { return null; }
    }

    /// <summary>The clipboard leaves out the first 14 bytes of a .bmp file.</summary>
    static byte[] AsFile(byte[] dib)
    {
        int header = BitConverter.ToInt32(dib, 0), bits = BitConverter.ToInt16(dib, 14), kind = BitConverter.ToInt32(dib, 16), used = BitConverter.ToInt32(dib, 32);
        int colours = used != 0 ? used : bits <= 8 ? 1 << bits : 0;
        int start = 14 + header + (header == 40 && kind == 3 ? 12 : 0) + colours * 4;
        var file = new byte[14 + dib.Length];
        file[0] = (byte)'B'; file[1] = (byte)'M';
        BitConverter.GetBytes(file.Length).CopyTo(file, 2);
        BitConverter.GetBytes(start).CopyTo(file, 10);
        dib.CopyTo(file, 14);
        return file;
    }

    static void Put(uint format, byte[] data)
    {
        nint h = GlobalAlloc(2, (nuint)data.Length);
        if (h == 0) return;
        nint p = GlobalLock(h);
        data.CopyTo(new Span<byte>((void*)p, data.Length));
        GlobalUnlock(h);
        if (SetClipboardData(format, h) == 0) GlobalFree(h);
    }

    /// <summary>Puts an earlier copy back on the clipboard, ready to paste.</summary>
    public bool Use(int id, nint hwnd)
    {
        if (_items.FirstOrDefault(i => i.Clip.Id == id) is not { } item || !Open(hwnd)) return false;
        try
        {
            EmptyClipboard();
            if (item.Clip.Picture == null) Put(TextFormat, Encoding.Unicode.GetBytes(item.Clip.Text.Replace("\n", "\r\n") + "\0"));
            if (item.Png != null) Put(Png, item.Png);
            if (item.Dib != null) Put(DibFormat, item.Dib);
        }
        finally { CloseClipboard(); }
        return true;
    }

    /// <summary>Puts new text on the clipboard.</summary>
    /// <param name="here">Windows must not carry it to their other devices.</param>
    public bool Put(string text, nint hwnd, bool here = false)
    {
        if (text == "" || !Open(hwnd)) return false;
        try
        {
            EmptyClipboard();
            Put(TextFormat, Encoding.Unicode.GetBytes(text.Replace("\n", "\r\n") + "\0"));
            if (here) Put(Upload, new byte[4]);
        }
        finally { CloseClipboard(); }
        return true;
    }

    /// <summary>The text on the clipboard right now, for pasting into the note.</summary>
    public static string Text(nint hwnd)
    {
        if (!IsClipboardFormatAvailable(TextFormat) || !Open(hwnd)) return "";
        try { return Read(TextFormat, MaxText * 2) is { } b ? Encoding.Unicode.GetString(b).Split('\0')[0] : ""; }
        finally { CloseClipboard(); }
    }

    public void Pin(int id)
    {
        int at = _items.FindIndex(i => i.Clip.Id == id);
        if (at < 0) return;
        var item = _items[at];
        _items.RemoveAt(at);
        Add(item with { Clip = item.Clip with { Pinned = !item.Clip.Pinned } });
        SavePins();
    }

    /// <summary>Takes them out, and gives what brings them back to where they were.</summary>
    Action Without(Func<Clip, bool> which)
    {
        var lost = _items.Select((item, at) => (At: at, Item: item)).Where(l => which(l.Item.Clip)).ToArray();
        bool pinned = lost.Any(l => l.Item.Clip.Pinned);
        _items.RemoveAll(i => which(i.Clip));
        Publish();
        if (pinned) SavePins();
        return () =>
        {
            // One that was copied again since then is there already.
            foreach (var (at, item) in lost)
                if (!_items.Any(i => i.Clip.Id == item.Clip.Id || i.Clip.Picture == null && item.Clip.Picture == null && i.Clip.Text == item.Clip.Text))
                    _items.Insert(Math.Clamp(at, item.Clip.Pinned ? 0 : _items.Count(i => i.Clip.Pinned), item.Clip.Pinned ? _items.Count(i => i.Clip.Pinned) : _items.Count), item);
            Publish();
            if (pinned) SavePins();
        };
    }

    public Action Forget(int id) => Without(c => c.Id == id);

    /// <summary>Pinned ones stay.</summary>
    public Action Clear() => Without(c => !c.Pinned);
}
