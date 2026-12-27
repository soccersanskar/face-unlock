using System.Runtime.InteropServices;

namespace FaceUnlock.Notch;

/// <summary>
/// How busy the graphics card and the drive with Windows on it are, from the same counters that the Task Manager uses.
/// It needs no administrator. A PC that doesn't count one of them gives null for it.
/// </summary>
sealed class Stats
{
    nint _query, _gpu, _disk;
    bool _tried;
    int _reads;
    /// <summary>The drive has no moving parts.</summary>
    public bool Ssd { get; private set; }

    /// <summary>From 0 to 1 since the last time it was asked. Takes too long the first time for the thread that draws.</summary>
    public (double? Gpu, double? Disk) Read()
    {
        if (!_tried)
        {
            _tried = true;
            Ssd = Solid(Environment.SystemDirectory[0]);
            if (PdhOpenQueryW(0, 0, out _query) != 0) _query = 0;
            else
            {
                if (PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _gpu) != 0) _gpu = 0;
                if (PdhAddEnglishCounterW(_query, @"\PhysicalDisk(*)\% Idle Time", 0, out _disk) != 0) _disk = 0;
            }
        }
        // The first reading only starts the count.
        if (_query == 0 || PdhCollectQueryData(_query) != 0 || _reads++ == 0) return default;
        return (Gpu(All(_gpu)), Disk(All(_disk), Environment.SystemDirectory[..2]));
    }

    nint _thermalQuery, _thermal, _fine;
    bool _thermalTried;

    /// <summary>
    /// The warmest thermal zone in °C, from Windows' counters, which need no administrator. Many PCs have none: then it's null.
    /// </summary>
    public double? Temperature()
    {
        if (!_thermalTried)
        {
            _thermalTried = true;
            if (PdhOpenQueryW(0, 0, out _thermalQuery) != 0) _thermalQuery = 0;
            else
            {
                if (PdhAddEnglishCounterW(_thermalQuery, @"\Thermal Zone Information(*)\High Precision Temperature", 0, out _fine) != 0) _fine = 0;
                if (PdhAddEnglishCounterW(_thermalQuery, @"\Thermal Zone Information(*)\Temperature", 0, out _thermal) != 0) _thermal = 0;
            }
        }
        if (_thermalQuery == 0 || PdhCollectQueryData(_thermalQuery) != 0) return null;
        // The fine one counts in tenths of a kelvin, the other one in kelvins.
        return Warmest(All(_fine), 10) ?? Warmest(All(_thermal), 1);
    }

    /// <summary>What can't be true is left out, such as the 0 kelvin of a zone without a sensor.</summary>
    internal static double? Warmest(List<(string Name, double Value)>? all, double perKelvin) =>
        all?.Select(z => z.Value / perKelvin - 273.15).Where(c => c is > 1 and < 125).Select(c => (double?)c).Max();

    /// <summary>
    /// Every program has a number for every part of the card, such as 3D or video. Like the Task Manager, it adds up the
    /// programs, and the busiest part counts.
    /// </summary>
    internal static double? Gpu(List<(string Name, double Value)>? all) =>
        all is not { Count: > 0 } ? null : Math.Clamp(all.GroupBy(e => e.Name.IndexOf("luid_", StringComparison.Ordinal) is > 0 and var at ? e.Name[at..] : e.Name).Max(e => e.Sum(v => v.Value)) / 100, 0, 1);

    /// <summary>A drive's name starts with its number and has its letters after it, as in "0 C: D:".</summary>
    internal static double? Disk(List<(string Name, double Value)>? all, string letter)
    {
        foreach (var (name, idle) in all ?? []) if (name.Split(' ').Contains(letter, StringComparer.OrdinalIgnoreCase)) return Math.Clamp(1 - idle / 100, 0, 1);
        return null;
    }

    static unsafe List<(string, double)>? All(nint counter)
    {
        uint size = 0;
        const uint Double = 0x200 | 0x8000; // also above 100
        if (counter == 0 || PdhGetFormattedCounterArrayW(counter, Double, ref size, out _, null) != 0x800007D2 || size == 0) return null;
        var room = new byte[size + 512];
        size = (uint)room.Length;
        fixed (byte* p = room)
        {
            if (PdhGetFormattedCounterArrayW(counter, Double, ref size, out uint n, p) != 0) return null;
            var all = new List<(string, double)>((int)n);
            for (var i = (Item*)p; n > 0; n--, i++) if (i->Status is 0 or 1) all.Add((new string(i->Name), i->Value));
            return all;
        }
    }

    static bool Solid(char letter)
    {
        // Without any access, which is enough to ask what kind of drive it is.
        nint drive = CreateFileW($@"\\.\{letter}:", 0, 3, 0, 3, 0, 0);
        if (drive is 0 or -1) return false;
        try
        {
            var ask = new Question { What = 7 }; // whether it has to look for a place first
            return DeviceIoControl(drive, 0x2D1400, ref ask, 12, out var said, 12, out _, 0) && said.Seeks == 0;
        }
        finally { CloseHandle(drive); }
    }

    [StructLayout(LayoutKind.Sequential)] unsafe struct Item { public char* Name; public uint Status; public double Value; }
    [StructLayout(LayoutKind.Sequential)] struct Question { public int What, How; public int More; }
    [StructLayout(LayoutKind.Sequential)] struct Answer { public int Version, Size; public byte Seeks; }
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQueryW(nint source, nint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern unsafe uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, byte* items);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint CreateFileW(string name, uint access, uint share, nint security, uint how, uint flags, nint template);
    [DllImport("kernel32.dll")] static extern bool DeviceIoControl(nint device, uint code, ref Question ask, int askSize, out Answer said, int saidSize, out int got, nint overlapped);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
}
