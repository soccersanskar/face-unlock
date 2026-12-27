using System.Text.Json;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>A piece of text that is kept to be used again. The name can be empty.</summary>
public sealed record Snippet(int Id, string Name, string Text, bool Pinned);

/// <summary>
/// The part "Snippets" of the Tray. They stay on this PC, in a file of their own: nothing here or anywhere else sends them.
/// </summary>
public sealed partial class NotchView
{
    public const int MostSnippets = 200, LongestSnippet = 20_000;
    const float FieldY = Top + 38, FieldBottom = 178;

    List<Snippet> _snippets = [];
    int _nextSnippet = 1;
    readonly Rail _snipRail = new();
    /// <summary>Pinned ones first, then the newest.</summary>
    public IReadOnlyList<Snippet> Snippets => _snippets;
    /// <summary>Something about them is another way now, so they have to be written down again.</summary>
    public event Action? SnippetsChanged;
    /// <summary>One is being written or changed.</summary>
    public bool SnipEditing { get; private set; }
    int _snipEdit; // the one that is changed, or 0 for a new one
    public Editor SnipName { get; } = new(false, 60);
    public Editor SnipText { get; } = new(true, LongestSnippet);

    public static string WriteSnippets(IEnumerable<Snippet> all) => JsonSerializer.Serialize(all.Select(s => new Kept_(s.Name, s.Text, s.Pinned)));
    record Kept_(string Name, string Text, bool Pinned);

    /// <summary>Takes what was written down. Throws <see cref="JsonException"/> on something else.</summary>
    public void ReadSnippets(string json)
    {
        var read = JsonSerializer.Deserialize<Kept_[]>(json) ?? [];
        _snippets = [.. read.Where(s => !string.IsNullOrWhiteSpace(s?.Text)).Select(s => new Snippet(_nextSnippet++, s.Name ?? "", s.Text, s.Pinned)).OrderByDescending(s => s.Pinned)];
    }

    int PinnedSnippets => _snippets.Count(s => s.Pinned);

    void SnippetsAre()
    {
        _fading = true;
        SnippetsChanged?.Invoke();
    }

    /// <summary>False if there is nothing to keep, it's kept already, or there is no room.</summary>
    public bool AddSnippet(string text, string name = "")
    {
        text = Fitted(text);
        if (string.IsNullOrWhiteSpace(text) || _snippets.Count >= MostSnippets || _snippets.Any(s => s.Text == text)) return false;
        _snippets.Insert(PinnedSnippets, new(_nextSnippet++, name.Trim(), text, false));
        SnippetsAre();
        return true;
    }

    static string Fitted(string text)
    {
        if (text.Length <= LongestSnippet) return text;
        return text[..(char.IsHighSurrogate(text[LongestSnippet - 1]) ? LongestSnippet - 1 : LongestSnippet)];
    }

    public void PinSnippet(int id)
    {
        if (_snippets.Find(s => s.Id == id) is not { } s) return;
        _snippets.Remove(s);
        _snippets.Insert(PinnedSnippets, s with { Pinned = !s.Pinned });
        SnippetsAre();
    }

    public void TakeSnippet(int id)
    {
        int at = _snippets.FindIndex(s => s.Id == id);
        if (at < 0) return;
        var lost = _snippets[at];
        _snippets.RemoveAt(at);
        if (_snipEdit == id) CancelSnippet();
        CanUndo(Page.Snippets, () => { BackIn(_snippets, [(at, lost)], (a, b) => a.Id == b.Id); _snippets = [.. _snippets.OrderByDescending(s => s.Pinned)]; SnippetsAre(); });
        SnippetsAre();
    }

    /// <summary>Starts writing a new one, or changing one.</summary>
    public void EditSnippet(int id = 0)
    {
        var s = _snippets.Find(o => o.Id == id);
        (_snipEdit, SnipEditing, _fading) = (s?.Id ?? 0, true, true);
        (SnipName.Text, SnipText.Text) = (s?.Name ?? "", s?.Text ?? "");
        SnipName.End();
        SnipText.End();
    }

    public void CancelSnippet()
    {
        (_snipEdit, SnipEditing, _fading) = (0, false, true);
        SnipName.Focused = SnipText.Focused = false;
        SnipName.Clear();
        SnipText.Clear();
    }

    /// <summary>False while there is no text, so there is nothing to save.</summary>
    public bool SaveSnippet()
    {
        if (!SnipEditing || string.IsNullOrWhiteSpace(SnipText.Text)) return false;
        int at = _snippets.FindIndex(s => s.Id == _snipEdit);
        if (at >= 0) { _snippets[at] = _snippets[at] with { Name = SnipName.Text.Trim(), Text = SnipText.Text }; SnippetsAre(); }
        else if (!AddSnippet(SnipText.Text, SnipName.Text)) return false;
        CancelSnippet();
        return true;
    }

    void StepSnippets(double dt, bool unseen) =>
        StepRail(_snipRail, _snippets.Select((s, i) => ((object)s.Id, (object)s, i * (double)(ClipW + Gap), 0.0, (double)ClipW)), unseen, dt);

    int SnipTop(int rows) { int row = SnipText.Where(WriteSize, WriteW).Row; return _snipTop = Math.Clamp(_snipTop, Math.Max(0, row - rows + 1), row); }
    int _snipTop;
    const int SnipRows = 4;

    void Snipping(SKCanvas g, double a)
    {
        if (SnipEditing) { Composing(g, a); return; }
        if (_snippets.Count == 0) Empty(g, "No snippets yet", "Text you use often. Click it to paste it.", a);
        Cards(g, _snippets, _snipRail, ClipW, Page.Snippets, a, (_, s) => new(Do.SnipForget, s.Id), (s, _, at, a) =>
        {
            Push(g, at, Do.SnipUse, s.Id);
            double here = Math.Max(Math.Max(Hover(Do.SnipUse, s.Id), Hover(Do.SnipEdit, s.Id)), Math.Max(Hover(Do.SnipPin, s.Id), Hover(Do.SnipForget, s.Id)));
            Tile(g, at, 20, a, 0.1 + 0.07 * here);
            Spot(Seen(at), Do.SnipUse, s.Id);
            float y = at.Top + 24;
            if (s.Name != "") { Text.Draw(g, s.Name, at.Left + 13, y, 12.5f, White, a, Semi, at.Width - 42); y += 18; }
            var lines = Text.Wrap(s.Text, 12, at.Width - (s.Name == "" ? 42 : 26), s.Name == "" ? 5 : 4);
            for (int n = 0; n < lines.Count; n++) Text.Draw(g, lines[n], at.Left + 13, y + n * 16, 12, White, a * (s.Name == "" ? 0.92 : 0.7), room: at.Width - 24);
            PinButton(g, "snip pin " + s.Id, s.Pinned, here, at, a, Do.SnipPin, s.Id);
            SmallButton(g, "x", at.Right - 15, at.Bottom - 15, a * here, Do.SnipForget, s.Id);
            SmallButton(g, "note", at.Left + 15, at.Bottom - 15, a * here, Do.SnipEdit, s.Id);
            g.Restore();
        });
        UndoButton(g, Page.Snippets, SKRect.Create(R - UndoW, 167, UndoW, 26), a);
        float room = (UndoW + 8) * (float)UndoSeen(Page.Snippets);
        if (_snippets.Count > 0) Words(g, "Pin what you want to keep", a);
        Quietly(g, "New snippet", R - 2 - room, _snippets.Count == 0 ? 192 : 184, a, Do.SnipNew);
    }

    /// <summary>The pin of a card. It's always there to be found, and clearer under the pointer and once it holds.</summary>
    void PinButton(SKCanvas g, string which, bool pinned, double here, SKRect at, double a, Do what, int id) =>
        Turn(g, which, pinned ? "pinned" : "pin", a * Math.Max(0.65, Math.Max(here, Seen(which, pinned))), SKRect.Create(at.Right - 29, at.Top + 1, 28, 28), (icon, k) => SmallButton(g, icon, at.Right - 15, at.Top + 15, k, what, id));

    void Composing(SKCanvas g, double a)
    {
        var name = new SKRect(L, Top, R, Top + 30);
        var paper = new SKRect(L, FieldY, R, FieldBottom);
        Field(name, Do.SnipName, SnipName.Focused);
        Field(paper, Do.SnipText, SnipText.Focused);

        g.Save();
        g.ClipRect(name);
        if (SnipName.Text == "" && !SnipName.Focused) Text.Draw(g, "Name (you can leave it out)", L + 14, Top + 20, WriteSize, White, a * 0.45);
        var (_, at) = SnipName.Where(WriteSize, WriteW);
        float along = Math.Max(0, at - WriteW);
        Text.Draw(g, SnipName.Text, L + 14 - along, Top + 20, WriteSize, White, a * 0.95);
        if (SnipName.Focused) Caret(g, L + 14 + at - along, Top + 20, a);
        g.Restore();

        g.Save();
        g.ClipRect(new SKRect(paper.Left, paper.Top + 2, paper.Right, paper.Bottom - 2));
        if (SnipText.Text == "" && !SnipText.Focused) Text.Draw(g, "Click to write the text", L + 14, FieldY + 22, WriteSize, White, a * 0.45);
        var rows = SnipText.Rows(WriteSize, WriteW);
        var (row, x) = SnipText.Where(WriteSize, WriteW);
        int top = SnipTop(SnipRows);
        for (int i = top; i < Math.Min(rows.Count, top + SnipRows); i++)
            Text.Draw(g, SnipText.Text.Substring(rows[i].From, rows[i].Length).TrimEnd(), L + 14, FieldY + 22 + (i - top) * WriteLine, WriteSize, White, a * 0.95);
        if (SnipText.Focused) Caret(g, L + 14 + x, FieldY + 22 + (row - top) * WriteLine, a);
        g.Restore();

        Text.Draw(g, "Kept on this PC only", L + 2, 201, 12, White, a * 0.5);
        Quietly(g, "Save", R - 2, 201, a * Lerp(0.5, 1, Seen("snip ready", SnipText.Text.Trim() != "")), Do.SnipSave, dim: 1);
        Quietly(g, "Cancel", R - 50, 201, a, Do.SnipCancel);

        void Field(SKRect box, Do what, bool on)
        {
            Tile(g, box, box.Height > 40 ? 14 : 12, a, Lerp(0.09 + 0.03 * Hover(what), 0.13, Seen("field " + what, on)));
            Spot(box, what);
        }
    }

    /// <summary>Where in the fields the pointer clicked. The y is that of the window.</summary>
    void PutSnippetCaret(double x, double y)
    {
        if (SnipName.Focused) SnipName.PutCaret(0, (float)x - L - 14 + Math.Max(0, SnipName.Where(WriteSize, WriteW).X - WriteW), WriteSize, WriteW);
        if (SnipText.Focused) SnipText.PutCaret(SnipTop(SnipRows) + (int)Math.Floor((y - TrayLow - FieldY - 8) / WriteLine), (float)x - L - 14, WriteSize, WriteW);
    }
}
