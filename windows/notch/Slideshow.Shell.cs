using System.Runtime.InteropServices;
using SkiaSharp;

namespace FaceUnlock.Notch;

// The Photo widget's folder: reading the next picture in the background, and choosing the folder.
sealed partial class Shell
{
    /// <summary>Only one picture of the folder is kept, and the one before it until it has faded out.</summary>
    void LoadSlide(WidgetWindow d, string folder, int seconds)
    {
        int w = (int)Math.Round(d.Size.Width * d.Scale), h = (int)Math.Round(d.Size.Height * d.Scale);
        var of = $"{d.Is.More}|{w}|{h}";
        if (of != d.PhotoOf || d.Slides == null)
        {
            (d.PhotoOf, d.Slides, d.Waits, d.Reading, d.SeenAt) = (of, new(), d.New == null, false, -1);
        }
        double now = Now;
        // Asking what is in front of it isn't free.
        if (now >= d.SeenAt) (d.SeenAt, d.InView) = (now + 0.5, !_locked && InSight(d));
        if (d.Reading || !d.Slides.Due(now, d.InView, seconds)) return;
        d.Reading = true;
        var (turn, more) = (d.Slides, d.Is.More);
        Task.Run(() =>
        {
            SKImage? read = null;
            string file = "";
            var all = Slideshow.Pictures(folder);
            // A broken one is passed over.
            for (int i = 0; i < Math.Min(all.Count, 5) && read == null; i++)
            {
                file = turn.Next(all, i)!;
                try { read = NotchView.ReadPhoto(file, w, h); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            }
            Later(() =>
            {
                if (d.PhotoOf != of || d.Slides != turn || d.Goes) { read?.Dispose(); d.Waits = false; return; }
                (d.Waits, d.Reading) = (false, false);
                turn.Showed(file);
                var old = d.Photo;
                d.Photo = read;
                if (read != null) _view.WidgetPhotos[more] = read; else _view.WidgetPhotos.Remove(more);
                // What is fading out holds on to the picture by itself.
                if (old != null && old != read && _widgets.All(o => o.Photo != old) && !_view.WidgetPhotos.ContainsValue(old)) old.Dispose();
            });
        });
    }

    void ChooseFolder(Widget w)
    {
        Close();
        var t = new Thread(() =>
        {
            string? folder = null;
            try { folder = Wall.AskFolder("Choose a folder of pictures"); } catch (Exception e) when (e is COMException or IOException) { }
            if (folder != null) Later(() =>
            {
                if (settings.Widgets.Find(o => o.Id == w.Id) is not { } now) return;
                int every = Slideshow.Read(now.More).Seconds;
                Replace(now, now with { More = Slideshow.Keep(folder, every > 0 ? every : Slideshow.Usual) });
            });
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }
}

static unsafe partial class Wall
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Browse
    {
        public nint Owner, Root, Name;
        public string Title;
        public uint Flags;
        public nint Callback, Param;
        public int Image;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern nint SHBrowseForFolderW(ref Browse b);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool SHGetPathFromIDListW(nint id, char* path);

    /// <summary>Windows' own window to choose a folder. Null if nothing was chosen.</summary>
    public static string? AskFolder(string title)
    {
        var name = stackalloc char[260];
        var b = new Browse { Name = (nint)name, Title = title, Flags = 0x1 | 0x40 | 0x200 }; // only folders, the newer window, no "new folder"
        nint id = SHBrowseForFolderW(ref b);
        if (id == 0) return null;
        var path = stackalloc char[1024];
        try { return SHGetPathFromIDListW(id, path) ? new string(path) : null; }
        finally { Marshal.FreeCoTaskMem(id); }
    }
}
