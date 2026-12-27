using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>A small place to type in: the note, and the town for the weather.</summary>
public sealed class Editor(bool lines, int longest)
{
    string _text = "";
    public string Text
    {
        get => _text;
        set { _text = value; Caret = Math.Min(Caret, value.Length); }
    }
    public int Caret { get; private set; }
    public bool Focused { get; set; }

    public void Type(string more)
    {
        more = new string([.. more.Replace("\r\n", "\n").Replace('\r', '\n').Where(c => !char.IsControl(c) || c == '\n' && lines)]);
        if (_text.Length + more.Length > longest) more = more[..Math.Max(0, longest - _text.Length)];
        int at = Caret;
        _text = _text.Insert(at, more);
        Caret = at + more.Length;
    }

    int Before(int at) => at == 0 ? 0 : StringInfo.ParseCombiningCharacters(_text[..at])[^1];
    int After(int at) => at >= _text.Length ? _text.Length : at + StringInfo.GetNextTextElement(_text, at).Length;

    public void Back(bool word = false)
    {
        int from = Before(Caret);
        if (word) { while (from > 0 && char.IsWhiteSpace(_text[from])) from--; while (from > 0 && !char.IsWhiteSpace(_text[from - 1])) from--; }
        _text = _text.Remove(from, Caret - from);
        Caret = from;
    }
    public void Delete() => _text = _text.Remove(Caret, After(Caret) - Caret);
    public void Left() => Caret = Before(Caret);
    public void Right() => Caret = After(Caret);
    public void End() => Caret = _text.Length;
    public void Home() => Caret = 0;
    public void Clear() => (_text, Caret) = ("", 0);

    // ---- where everything is ----

    (string, float, float) _for;
    List<(int From, int Length)> _rows = [];

    /// <summary>Breaks the text into rows that fit.</summary>
    public IReadOnlyList<(int From, int Length)> Rows(float size, float width)
    {
        if (_for == (_text, size, width) && _rows.Count > 0) return _rows;
        _for = (_text, size, width);
        _rows = [];
        int from = 0;
        foreach (var part in _text.Split('\n'))
        {
            int at = 0;
            while (lines && Wide(part[at..], size) > width)
            {
                var stops = StringInfo.ParseCombiningCharacters(part[at..]);
                int low = 1, high = stops.Length - 1;
                while (low < high) { int mid = (low + high + 1) / 2; if (Wide(part.Substring(at, stops[mid]), size) <= width) low = mid; else high = mid - 1; }
                if (high < 1) break;
                int cut = stops[low], space = part.LastIndexOf(' ', at + cut - 1, cut);
                if (space > at) cut = space + 1 - at;
                _rows.Add((from + at, cut));
                at += cut;
            }
            _rows.Add((from + at, part.Length - at));
            from += part.Length + 1;
        }
        return _rows;
    }

    static float Wide(string s, float size) => Notch.Text.Width(s, size, SKFontStyleWeight.Normal);

    /// <summary>The caret's row, and how far along it is.</summary>
    public (int Row, float X) Where(float size, float width)
    {
        var rows = Rows(size, width);
        int r = rows.Count - 1;
        while (r > 0 && rows[r].From > Caret) r--;
        return (r, Wide(_text[rows[r].From..Math.Max(rows[r].From, Caret)], size));
    }

    public void PutCaret(int row, float x, float size, float width)
    {
        var rows = Rows(size, width);
        row = Math.Clamp(row, 0, rows.Count - 1);
        var (from, length) = rows[row];
        var part = _text.Substring(from, length);
        int best = 0;
        float near = Math.Abs(x);
        foreach (int stop in StringInfo.ParseCombiningCharacters(part).Skip(1).Append(length))
            if (Math.Abs(Wide(part[..stop], size) - x) is var d && d < near) { near = d; best = stop; }
        // The end of a row that runs on belongs to the next one.
        if (best == length && row + 1 < rows.Count && rows[row + 1].From == from + length && best > 0) best = Before(from + best) - from;
        Caret = from + best;
    }

    public void Up(int rows, float size, float width) { var (r, x) = Where(size, width); PutCaret(r + rows, x, size, width); }
}
