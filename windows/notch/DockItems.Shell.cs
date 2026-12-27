using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>What the dock's items show, as Windows tells it. It's only asked while the dock is on, in sight and has that item.</summary>
sealed unsafe partial class Shell
{
    DockSampler? _sampler;
    bool _sampling;

    void SampleDock(double now)
    {
        if (!DockOn || _locked || settings.DockItems.Count == 0) return;
        var wanted = _docks.SelectMany(d => d.View.Sampled).ToHashSet();
        if (wanted.Count == 0) return;
        _sampler ??= new(ProcessorTimes, MemoryUsed, NetBytes, DiskSpace);
        if (_sampling) return;
        if (!_sampler.Due(now)) { _dockUntil = Math.Min(_dockUntil, _sampler.Next - now); return; }
        _sampling = true;
        // Some network cards take their time over it.
        Task.Run(() =>
        {
            DockReadings? read = null;
            try { read = _sampler.Read(now, wanted); }
            catch (Exception e) when (e is NetworkInformationException or IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException) { }
            Quietly(() =>
            {
                _sampling = false;
                if (read == null) return;
                _view.DockReadings = read;
                foreach (var d in _docks) d.View.Readings = read;
            });
        });
    }

    // ---- dragged from the library onto the real dock ----

    void LibraryDragged(NotchView win, double x, double y)
    {
        win.LibraryMove(x, y);
        if (win.LibraryCarried is not { } item) return;
        GetCursorPos(out var p);
        foreach (var d in _docks)
        {
            var (u, v) = d.In(p);
            bool here = p.X >= d.Screen.Left && p.X < d.Screen.Right && p.Y >= d.Screen.Top && p.Y < d.Screen.Bottom;
            if (here) d.View.Offer(item, u, v); else d.View.Unoffer();
        }
    }

    /// <summary>Whether it was something from the library that was let go of, on the real dock or in the window.</summary>
    bool LibraryDropped(NotchView win, nint l)
    {
        if (!win.LibraryHeld) return false;
        var (x, y) = InWindow(l);
        if (win.LibraryCarried != null) LibraryDragged(win, x, y);
        if (_docks.Find(d => d.View.Offering) is { } on && on.View.Land() is { } items)
        {
            settings.DockItems = items;
            settings.Save();
            win.LibraryCancel();
            return true;
        }
        return win.LibraryRelease(x, y);
    }

    void LibraryLost(NotchView win)
    {
        if (!win.LibraryHeld) return;
        win.LibraryCancel();
        foreach (var d in _docks) d.View.Unoffer();
    }

    static (long, long)? ProcessorTimes() => GetSystemTimes(out long idle, out long kernel, out long user) ? (idle, kernel + user) : null; // the kernel's time includes the idle time

    static double? MemoryUsed()
    {
        var m = new MemoryStatus { Size = Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref m) ? m.Load / 100.0 : null;
    }

    /// <summary>Only the connections that lead somewhere, so that virtual ones don't count the same twice.</summary>
    static (long, long)? NetBytes()
    {
        long down = 0, up = 0;
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel || n.GetIPProperties().GatewayAddresses.Count == 0) continue;
            var s = n.GetIPStatistics();
            (down, up) = (down + s.BytesReceived, up + s.BytesSent);
        }
        return (down, up);
    }

    static (long, long)? DiskSpace()
    {
        var disk = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        return disk.IsReady ? (disk.AvailableFreeSpace, disk.TotalSize) : null;
    }
}
