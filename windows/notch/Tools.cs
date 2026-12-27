using SkiaSharp;

namespace FaceUnlock.Notch;

// The grid of tools: every small thing the notch can do, with a search.
public sealed partial class NotchView
{
    public Editor ToolQuery { get; } = new(false, 40);

    /// <param name="Page">The page a click opens, or null when the tool acts at once.</param>
    /// <param name="Keys">The shortcut that does the same from anywhere.</param>
    public sealed record ToolEntry(string Name, string Icon, Page? Page, Do Act, string Keys = "", string Also = "");

    /// <summary>Screen recording needs a newer Windows.</summary>
    IEnumerable<ToolEntry> AllTools
    {
        get
        {
            yield return new("Calculator", "calc", Notch.Page.Calc, Do.None, Also: "sum math add");
            yield return new("Timer", "timer", Notch.Page.Timer, Do.None, Also: "stopwatch reminder countdown");
            yield return new("Voice note", "mic", Notch.Page.Voice, Do.None, Also: "record microphone memo");
            yield return new("This computer", "screen", Notch.Page.Computer, Do.None, Also: "memory processor temperature cpu ram");
            yield return new("Speed test", "speed", Notch.Page.Speed, Do.None, Also: "internet download upload network");
            yield return new("App volume", "quick", Notch.Page.Mixer, Do.Mixer, Also: "sound mixer");
            yield return new("Screenshot", "shot", null, Do.Screenshot, Also: "snip capture");
            if (CanTape) yield return new("Record", "record", null, Do.Tape, Settings.TapeKeys ? "Ctrl+Alt+R" : "", "screen film video");
            yield return new("Copy text", "grab", null, Do.Words, Settings.WordKeys ? "Ctrl+Alt+T" : "", "ocr read");
            yield return new("Pick color", "drop", null, Do.Color, Settings.ColorKeys ? "Ctrl+Alt+C" : "", "pipette hex");
            yield return new("Mirror", "person", Notch.Page.Mirror, Do.Mirror, Also: "camera webcam");
        }
    }

    /// <summary>The tools that the search leaves, those whose name begins with it first.</summary>
    public List<ToolEntry> FoundTools
    {
        get
        {
            var q = ToolQuery.Text.Trim();
            var all = AllTools.Where(t => t.Page is not { } p || p == Notch.Page.Mixer || p == Notch.Page.Mirror || Has(p));
            if (q == "") return [.. all];
            bool Starts(string words) => words.Split(' ').Any(w => w.StartsWith(q, StringComparison.OrdinalIgnoreCase));
            return [.. all.Where(t => t.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || Starts(t.Also)).OrderByDescending(t => Starts(t.Name))];
        }
    }

    const int ToolsAcross = 4;
    const float ToolTall = 62, ToolGap = 8, ToolsFrom = PageTop + 38;
    double ToolsHeight => ToolsFrom + Math.Max(1, (FoundTools.Count + ToolsAcross - 1) / ToolsAcross) * (ToolTall + ToolGap) + 14;

    void StepTools(double dt)
    {
        if (Page != Notch.Page.Tools && ToolQuery.Text != "") ToolQuery.Clear();
        StepCalc(dt); StepVoice(dt); StepComputer(dt); StepSpeed(dt);
    }

    void ToolsPage(SKCanvas g, double a)
    {
        var field = new SKRect(L, PageTop, R, PageTop + 30);
        bool on = ToolQuery.Focused;
        Tile(g, field, 15, a, Lerp(0.09 + 0.03 * Hover(Do.ToolType), 0.13, Seen("tool search", on)));
        Spot(field, Do.ToolType);
        Icon(g, "find", L + 18, field.MidY, 14, White, a * 0.6);
        float from = L + 34;
        if (ToolQuery.Text == "") Text.Draw(g, on ? "Type a name, then Enter or its number" : "Search the tools", from, field.MidY + 4.5f, 12.5f, White, a * 0.45);
        else Text.Draw(g, ToolQuery.Text, from, field.MidY + 4.5f, 12.5f, White, a, room: R - from - 12);
        if (on) Caret(g, from + Text.Width(ToolQuery.Text[..ToolQuery.Caret], 12.5f, SKFontStyleWeight.Normal), field.MidY + 4.5f, a);

        var tools = FoundTools;
        if (tools.Count == 0) Text.Draw(g, "No tool has that name", -Text.Width("No tool has that name", 13, SKFontStyleWeight.Normal) / 2, ToolsFrom + 36, 13, White, a * 0.55);
        float wide = (R - L - ToolGap * (ToolsAcross - 1)) / ToolsAcross;
        for (int n = 0; n < tools.Count; n++)
        {
            var tool = tools[n];
            int i = n, id = AllTools.ToList().FindIndex(t => t.Name == tool.Name);
            var at = SKRect.Create(L + i % ToolsAcross * (wide + ToolGap), ToolsFrom + i / ToolsAcross * (ToolTall + ToolGap), wide, ToolTall);
            Arrive(g, Notch.Page.Tools, i, p =>
            {
                double k = a * p;
                Push(g, at, Do.Tool, id);
                Tile(g, at, 18, k, 0.09 + 0.05 * Hover(Do.Tool, id) + (on && ToolQuery.Text != "" && i == 0 ? 0.08 : 0));
                Icon(g, tool.Icon, at.MidX, at.Top + 24 + Hop(Do.Tool, id), 20, White, k);
                // Under the pointer the shortcut takes the name's place.
                var name = tool.Keys != "" && Hover(Do.Tool, id) > 0.5 ? tool.Keys : tool.Name;
                Text.Draw(g, name, at.MidX - Math.Min(Text.Width(name, 11.5f, Semi), wide - 8) / 2, at.Top + 50, 11.5f, White, k, Semi, room: wide - 8);
                if (on && i < 9) Text.Draw(g, (i + 1).ToString(), at.Left + 9, at.Top + 15, 10, White, k * 0.45);
                g.Restore();
            });
            Spot(at, Do.Tool, id);
        }
    }

    /// <summary>The tool with a given number, as a click reports it.</summary>
    public ToolEntry? ToolAt(int id) => AllTools.ElementAtOrDefault(id);

    /// <summary>The way back from a tool's page to the grid.</summary>
    void ToolBack(SKCanvas g, double a) => Quietly(g, "All tools", R - 2, PageTop + 14, a, Do.Page, (int)Notch.Page.Tools);
}
