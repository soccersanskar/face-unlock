using Microsoft.Win32;
using System.Runtime.InteropServices;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

sealed partial class Shell
{
    double _computerAt;
    bool _computerBusy;
    (string Processor, string Graphics)? _made;
    readonly Stats _warmth = new();

    /// <summary>Reads about the PC once a second, only while its page is open.</summary>
    void ReadComputer()
    {
        if (!_view.Open || _view.Page != Page.Computer || Now < _computerAt || _computerBusy) return;
        _computerAt = Now + 1;
        _computerBusy = true;
        ReadLoad();
        var memory = new MemoryStatus { Size = Marshal.SizeOf<MemoryStatus>() };
        GlobalMemoryStatusEx(ref memory);
        // A drive that is slow to answer, and the counters, stay away from the thread that draws.
        Task.Run(() =>
        {
            _made ??= (ProcessorName(), GraphicsNames());
            long disk = 0, free = 0;
            try { var d = new DriveInfo(Environment.SystemDirectory[..3]); (disk, free) = (d.TotalSize, d.AvailableFreeSpace); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            var read = new ComputerInfo(_made.Value.Processor, _made.Value.Graphics, (long)memory.A, (long)memory.B, disk, free, _warmth.Temperature());
            Later(() => { _computerBusy = false; _view.Computer = read; _dirty = true; });
        });
    }

    static string ProcessorName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return ""; }
    }

    /// <summary>The names of the graphics drivers that are installed.</summary>
    static string GraphicsNames()
    {
        var names = new List<string>();
        try
        {
            using var all = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach (var name in all?.GetSubKeyNames() ?? [])
            {
                // Only the numbered ones are cards. The others can't be opened without rights.
                if (!name.All(char.IsAsciiDigit)) continue;
                using var card = all!.OpenSubKey(name);
                if ((card?.GetValue("DriverDesc") as string)?.Trim() is { Length: > 0 } words && !words.StartsWith("Microsoft ") && !names.Contains(words)) names.Add(words);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return string.Join(", ", names);
    }
}
