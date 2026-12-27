namespace FaceUnlock.Notch;

/// <summary>Something in the dock that isn't an app: how busy the PC is, the network, the disk, or a large clock.</summary>
/// <param name="Kind">One of DockExtras.Kinds. There is at most one of each.</param>
/// <param name="Size">Small, medium or large.</param>
/// <param name="Style">One of the looks of its kind.</param>
/// <param name="Colour">Its color as 0xRRGGBB, or -1 for its own ones.</param>
/// <param name="After">What it stands behind: the name of an app or another of these, "" for the very front, and null for the end.</param>
public sealed record DockItem(string Kind, int Size = 1, int Style = 0, string? After = null, int Colour = -1);

/// <summary>What those show. Null or 0 while it isn't known.</summary>
/// <param name="Down">Bytes a second.</param>
/// <param name="Free">Bytes on the disk of Windows, and Total what it holds.</param>
/// <param name="Downs">The last speeds, the newest at the end.</param>
public sealed record DockReadings(double? Cpu = null, double? Memory = null, double? Down = null, double? Up = null, long Free = 0, long Total = 0, IReadOnlyList<double>? Downs = null)
{
    /// <summary>For the previews, where nothing is measured.</summary>
    public static readonly DockReadings Example = new(0.23, 0.58, 1_300_000, 86_000, 212L << 30, 476L << 30, [.. Enumerable.Range(0, 30).Select(i => 700_000 + 600_000 * Math.Sin(i * 0.45) * Math.Sin(i * 0.17))]);
}

/// <summary>The kinds there are, and what the dock and the library need to know about each.</summary>
public static class DockExtras
{
    public sealed record Kind(string Key, string Name, string About, string Group, string[] Styles, string Words);

    public static readonly Kind[] Kinds =
    [
        new("cpu", "Processor", "How busy the processor is", "System", ["Ring", "Bar", "Number"], "cpu load percent ring"),
        new("memory", "Memory", "How much of the memory is used", "System", ["Ring", "Bar", "Number"], "ram load percent ring"),
        new("net", "Network speed", "What comes in and goes out", "Network", ["Both", "Down", "Graph"], "internet download upload wifi ethernet"),
        new("disk", "Free space", "What is left on the disk of Windows", "System", ["Ring", "Bar", "Text"], "disk drive storage c"),
        new("clock", "Large clock", "The time in large digits, or with hands", "Time", ["Digits", "Stacked", "Hands"], "time watch analog"),
    ];
    public static readonly string[] Sizes = ["Small", "Medium", "Large"];
    static readonly double[] Scales = [0.8, 1, 1.28];

    public static string Id(string kind) => ":" + kind;
    public static int Of(string kind) => Array.FindIndex(Kinds, k => k.Key == kind);
    /// <summary>Whether that name in the dock is one of these.</summary>
    public static bool Is(string id) => id.Length > 1 && id[0] == ':' && Of(id[1..]) >= 0;
    public static double Scale(int size) => Scales[Math.Clamp(size, 0, 2)];

    /// <summary>Those that can be shown: known kinds, each once.</summary>
    public static IEnumerable<DockItem> Known(IEnumerable<DockItem>? items) => (items ?? []).Where(i => i != null && Of(i.Kind) >= 0).DistinctBy(i => i.Kind);

    /// <summary>How long it is along the bar, in icons.</summary>
    public static double Units(DockItem item, bool upright)
    {
        int style = Math.Clamp(item.Style, 0, 2);
        double[] along = item.Kind switch
        {
            "net" => upright ? [0.95, 0.85, 1.1] : [1.75, 1.6, 1.9],
            "disk" => upright ? [1, 0.85, 0.85] : [1, 1.9, 1.5],
            "clock" => upright ? [0.75, 1.15, 1] : [2.1, 1.25, 1],
            _ => upright ? [1, 0.8, 0.8] : [1, 1.6, 1.2],
        };
        return along[style] * Scale(item.Size);
    }

    /// <summary>A speed as it's read: "86 KB/s", "1.3 MB/s".</summary>
    public static (string Number, string Unit) Speed(double? bytes)
    {
        if (bytes is not { } b) return ("–", "KB/s");
        b = Math.Max(0, b) / 1024;
        if (b < 999.5) return (Math.Round(b).ToString("0"), "KB/s");
        b /= 1024;
        return b < 99.95 ? (b.ToString("0.0"), "MB/s") : (Math.Round(b).ToString("0"), "MB/s");
    }

    public static (string Number, string Unit) Space(long bytes)
    {
        double g = bytes / (double)(1L << 30);
        if (bytes <= 0) return ("–", "GB");
        if (g < 10) return (g.ToString("0.0"), "GB");
        return g < 999.5 ? (Math.Round(g).ToString("0"), "GB") : ((g / 1024).ToString("0.0"), "TB");
    }

    /// <summary>The words above an item when it's pointed at.</summary>
    public static string Told(string kind, DockReadings r)
    {
        string Percent(double? v) => v is { } p ? $"{Math.Round(p * 100):0}%" : "...";
        return kind switch
        {
            "cpu" => "Processor " + Percent(r.Cpu),
            "memory" => "Memory " + Percent(r.Memory),
            "net" => $"Down {Speed(r.Down).Number} {Speed(r.Down).Unit}, up {Speed(r.Up).Number} {Speed(r.Up).Unit}",
            "disk" => r.Total > 0 ? $"{Space(r.Free).Number} {Space(r.Free).Unit} free of {Space(r.Total).Number} {Space(r.Total).Unit}" : "Free space",
            _ => "Notifications and calendar",
        };
    }
}

/// <summary>
/// Measures what the items show. It asks for nothing that isn't wanted, and nothing at all while nothing is: that is when the dock
/// is off, out of sight, or has none of them. How Windows is asked comes from outside.
/// </summary>
/// <param name="cpu">Time the processor did nothing, and all of its time.</param>
/// <param name="net">Bytes received and sent since the start.</param>
public sealed class DockSampler(Func<(long Idle, long All)?> cpu, Func<double?> memory, Func<(long Down, long Up)?> net, Func<(long Free, long Total)?> disk)
{
    const double Every = 1, DiskEvery = 30, Stale = 2.5;
    (long Idle, long All)? _cpu;
    (long Down, long Up)? _net;
    double _cpuAt, _netAt, _diskAt = double.MinValue;
    readonly List<double> _downs = [];
    DockReadings _last = new();
    public double Next { get; private set; }

    public bool Due(double now) => now >= Next;

    public DockReadings Read(double now, IReadOnlySet<string> wanted)
    {
        Next = now + Every;
        var r = _last;
        if (wanted.Contains("cpu") && cpu() is { } c)
        {
            // After a rest the difference would be an average over all of it.
            double? busy = _cpu is { } was && now - _cpuAt < Stale && c.All > was.All ? Math.Clamp(1 - (c.Idle - was.Idle) / (double)(c.All - was.All), 0, 1) : null;
            (_cpu, _cpuAt) = (c, now);
            r = r with { Cpu = busy };
            if (busy == null) Next = now + 0.5;
        }
        if (wanted.Contains("memory")) r = r with { Memory = memory() };
        if (wanted.Contains("net") && net() is { } n)
        {
            if (_net is { } was && now - _netAt is > 0.05 and < Stale and var passed)
            {
                double down = Math.Max(0, n.Down - was.Down) / passed, up = Math.Max(0, n.Up - was.Up) / passed;
                _downs.Add(down);
                if (_downs.Count > 30) _downs.RemoveAt(0);
                r = r with { Down = down, Up = up, Downs = [.. _downs] };
            }
            else { _downs.Clear(); r = r with { Down = null, Up = null, Downs = null }; Next = now + 0.5; }
            (_net, _netAt) = (n, now);
        }
        if (wanted.Contains("disk") && now - _diskAt >= DiskEvery && disk() is { } d) { _diskAt = now; r = r with { Free = d.Free, Total = d.Total }; }
        return _last = r;
    }
}
