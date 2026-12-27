using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What the PC is made of and how full it is. Sizes are in bytes, and what can't be read is empty, 0 or null.</summary>
public sealed record ComputerInfo(string Processor, string Graphics, long Memory, long MemoryFree, long Disk, long DiskFree, double? Celsius);

// The page about this computer.
public sealed partial class NotchView
{
    /// <summary>Null until it has been read.</summary>
    public ComputerInfo? Computer { get; set; }
    const float PartH = 72, PartsTop = PageTop + 26;

    double ComputerHeight => PageTop + (Computer?.Celsius == null ? 188 : 224);
    void StepComputer(double dt) { }

    public static string Size(long bytes) =>
        bytes >= 1L << 40 ? $"{bytes / (double)(1L << 40):0.#} TB" : bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.#} GB" : $"{bytes / (double)(1L << 20):0} MB";

    /// <summary>A maker's name for a part, without the marks and speeds that leave no room for the model.</summary>
    public static string Short(string name)
    {
        foreach (var mark in new[] { "(R)", "(TM)", "(tm)", " CPU", " Processor" }) name = name.Replace(mark, "");
        foreach (var tail in new[] { " @ ", " w/ ", " with " }) if (name.IndexOf(tail, StringComparison.Ordinal) is > 0 and var at) name = name[..at];
        return string.Join(" ", name.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    void ComputerPage(SKCanvas g, double a)
    {
        ToolBack(g, a);
        Text.Draw(g, "This computer", L + 2, PageTop + 14, 13, White, a, Semi);
        var pc = Computer;
        string Or(string? words) => pc == null ? "Reading" : words is { Length: > 0 } ? Short(words) : "Name not known";
        double disk = pc is { Disk: > 0 } ? 1 - pc.DiskFree / (double)pc.Disk : 0;

        PcPart(g, 0, "chip", "Processor", $"{_cpu * 100:0}%", "busy", Or(pc?.Processor), _cpu, a);
        PcPart(g, 1, "app", "Memory", $"{_memory * 100:0}%", "used",
            pc is { Memory: > 0 } ? $"{Size(pc.Memory - pc.MemoryFree)} of {Size(pc.Memory)}" : "Reading", _memory, a);
        PcPart(g, 2, "screen", "Graphics", More.Gpu == null ? "" : $"{_gpu * 100:0}%", "busy", Or(pc?.Graphics), More.Gpu == null ? null : _gpu, a);
        PcPart(g, 3, "shelf", Ssd ? "SSD" : "Disk", pc is { Disk: > 0 } ? $"{disk * 100:0}%" : "", "full",
            pc is { Disk: > 0 } ? $"{Size(pc.DiskFree)} free of {Size(pc.Disk)}" + (More.Disk is { } ? $", {_disk * 100:0}% busy" : "") : "Reading", pc is { Disk: > 0 } ? disk : null, a);

        // Only where Windows hands it out. It's the warmest of the places that the PC's maker lets it measure.
        if (pc?.Celsius is { } warm)
        {
            var box = new SKRect(L, PartsTop + 2 * PartH + 16, R, PartsTop + 2 * PartH + 46);
            Tile(g, box, 15, a, 0.09);
            var degrees = Settings.Fahrenheit ? $"{warm * 9 / 5 + 32:0} °F" : $"{warm:0} °C";
            Text.Draw(g, "Temperature", box.Left + 14, box.MidY + 4.4f, 12.5f, White, a * 0.62);
            Text.Draw(g, degrees, box.Left + 100, box.MidY + 4.6f, 13, warm >= 85 ? Orange : White, a, Semi);
            var from = "Windows' thermal zone";
            Text.Draw(g, from, box.Right - 14 - Text.Width(from, 11.5f, SKFontStyleWeight.Normal), box.MidY + 4.2f, 11.5f, White, a * 0.4);
        }
    }

    /// <param name="part">How full the bar is, or null for none.</param>
    void PcPart(SKCanvas g, int n, string icon, string name, string value, string means, string about, double? part, double a)
    {
        float wide = (R - L - 8) / 2;
        var at = SKRect.Create(L + n % 2 * (wide + 8), PartsTop + n / 2 * (PartH + 8), wide, PartH);
        Arrive(g, Notch.Page.Computer, n, p =>
        {
            double k = a * p;
            Tile(g, at, 18, k, 0.09);
            Icon(g, icon, at.Left + 20, at.Top + 20, 16, White, k * 0.75);
            Text.Draw(g, name, at.Left + 36, at.Top + 24.5f, 12.5f, White, k * 0.62);
            if (value != "")
            {
                float w = Text.Width(value, 17, Semi);
                Text.Draw(g, value, at.Right - 14 - w, at.Top + 26, 17, White, k, Semi);
                Text.Draw(g, means, at.Right - 19 - w - Text.Width(means, 11, SKFontStyleWeight.Normal), at.Top + 25.5f, 11, White, k * 0.4);
            }
            Text.Draw(g, about, at.Left + 14, at.Top + 46, 11.5f, White, k * 0.85, room: wide - 28);
            var rail = SKRect.Create(at.Left + 14, at.Bottom - 16, wide - 28, 5);
            using (var back = Ink(White, k * 0.14)) g.DrawRoundRect(rail, 2.5f, 2.5f, back);
            if (part is { } full)
            {
                using var fill = Ink(Mix(MeterHues[n], Red, Seen("pc full " + n, full > 0.9, 8)), k);
                g.DrawRoundRect(SKRect.Create(rail.Left, rail.Top, Math.Max(5, rail.Width * (float)Math.Clamp(full, 0, 1) * (float)p), 5), 2.5f, 2.5f, fill);
            }
        });
    }
}
