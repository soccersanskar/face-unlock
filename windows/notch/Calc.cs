using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>A sum that was worked out, and its answer.</summary>
public sealed record Worked(string Sum, string Answer);

// The calculator: a keypad that can also be typed on. The sums are worked out as in the search.
public sealed partial class NotchView
{
    /// <summary>What has been typed. The window gives it the keyboard.</summary>
    public Editor CalcLine { get; } = new(false, 60);
    /// <summary>The newest first.</summary>
    public List<Worked> CalcHistory { get; } = [];
    /// <summary>The keys of the keypad, row by row. A click reports the place in here.</summary>
    public const string CalcKeys = "789/C456*(123-)0.%+=";
    /// <summary>What a click reports for taking back one character, for the answer, and for the first of the earlier ones.</summary>
    public const int CalcRub = 98, CalcNow = 99, CalcPast = 100;
    const int CalcKept = 4;
    const float CalcKeyW = 42, CalcKeyH = 32, CalcKeyGap = 6, CalcTop = PageTop + 26;

    /// <summary>The line is the answer of the sum before, so a digit begins anew.</summary>
    bool _calcDone;
    string _calcWorked = "", _calcWrong = "";
    int _copied = -1;
    double _copiedAt = -10;

    double CalcHeight => PageTop + 186;
    void StepCalc(double dt) { if (_time - _copiedAt < 1.5) _fading = true; }

    static string Decimal => CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;

    /// <summary>One key, from the keypad or the keyboard.</summary>
    public void CalcKey(char c)
    {
        c = c switch { 'x' or 'X' or '×' => '*', '÷' or ':' => '/', '−' => '-', '.' or ',' => Decimal[0], '\r' => '=', 'c' => 'C', _ => c };
        CalcLine.End();
        _calcWrong = "";
        var s = CalcLine.Text;
        if (c == 'C') { CalcLine.Clear(); (_calcDone, _calcWorked) = (false, ""); }
        else if (c == '\b') { if (_calcDone) CalcLine.Clear(); else if (s != "") CalcLine.Back(); (_calcDone, _calcWorked) = (false, ""); }
        else if (c == '=') Equal();
        else if (char.IsAsciiDigit(c) || c == Decimal[0] || "+-*/%()".Contains(c))
        {
            bool sign = "+-*/".Contains(c);
            if (_calcDone && !sign && c != '%') CalcLine.Clear();
            (_calcDone, _calcWorked) = (false, "");
            // A second sign takes the place of the first. Only a minus may follow times and divided by.
            if (sign && !(c == '-' && CalcLine.Text is [.., '*' or '/']))
            {
                while (CalcLine.Text is [.., '+' or '-' or '*' or '/']) CalcLine.Back();
                if (CalcLine.Text is "" or [.., '('] && c != '-') return;
            }
            CalcLine.Type(c.ToString());
        }
    }

    /// <summary>The answer so far, or null. Signs at the end are left out, and brackets that are open are closed.</summary>
    public string? CalcAnswer
    {
        get
        {
            var s = CalcLine.Text.TrimEnd('+', '-', '*', '/', '(');
            if (!s.Any(c => "+-*/%".Contains(c) || c == '(') || s.Skip(1).All(c => !"+-*/%()".Contains(c))) return null;
            s += new string(')', Math.Max(0, s.Count(c => c == '(') - s.Count(c => c == ')')));
            return Finder.Sum("(" + s + ")");
        }
    }

    void Equal()
    {
        if (_calcDone || CalcLine.Text == "") return;
        if (CalcAnswer is not { } answer)
        {
            if (CalcLine.Text.Skip(1).Any(c => "+-*/%".Contains(c))) _calcWrong = "Can't work that out";
            return;
        }
        var group = CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator;
        var plain = group == "" ? answer : answer.Replace(group, "");
        if (plain.Length > 30) { _calcWrong = "Too large to show"; return; }
        _calcWorked = CalcLine.Text;
        CalcHistory.Insert(0, new(_calcWorked, answer));
        if (CalcHistory.Count > CalcKept) CalcHistory.RemoveAt(CalcKept);
        CalcLine.Clear();
        CalcLine.Type(plain);
        CalcLine.End();
        _calcDone = true;
    }

    /// <summary>What a click copies: the answer, or one of the earlier ones. Null if there is none.</summary>
    public string? CalcCopy(int which) =>
        which >= CalcPast ? CalcHistory.ElementAtOrDefault(which - CalcPast)?.Answer : _calcDone ? CalcHistory.FirstOrDefault()?.Answer : CalcAnswer ?? (CalcLine.Text == "" ? null : CalcLine.Text);

    public void CalcCopied(int which) => (_copied, _copiedAt, _fading) = (which, _time, true);

    static string Pretty(string sum) => sum.Replace('*', '×').Replace('/', '÷').Replace('-', '−');

    void CalcPage(SKCanvas g, double a)
    {
        ToolBack(g, a);
        Text.Draw(g, "Calculator", L + 2, PageTop + 14, 13, White, a, Semi);

        for (int i = 0; i < CalcKeys.Length; i++)
        {
            int n = i;
            char key = CalcKeys[i];
            var at = SKRect.Create(L + i % 5 * (CalcKeyW + CalcKeyGap), CalcTop + i / 5 * (CalcKeyH + CalcKeyGap), CalcKeyW, CalcKeyH);
            Arrive(g, Notch.Page.Calc, i / 5 + i % 5, p =>
            {
                double k = a * p, hover = Hover(Do.Calc, n);
                Push(g, at, Do.Calc, n);
                bool digit = char.IsAsciiDigit(key) || key == '.', equals = key == '=';
                using (var back = Ink(equals ? Accent : White, k * (equals ? 0.92 + 0.08 * hover : (digit ? 0.11 : 0.2) + 0.08 * hover))) g.DrawRoundRect(at, 12, 12, back);
                var words = key == '.' ? Decimal : Pretty(key.ToString());
                float size = digit || key is 'C' or '%' or '(' or ')' ? 14 : 18;
                Text.Draw(g, words, at.MidX - Text.Width(words, size, Semi) / 2, at.MidY + size * 0.36f, size, equals ? Look.On(Accent) : White, k, Semi);
                g.Restore();
            });
            Spot(at, Do.Calc, i);
        }

        float left = L + 5 * (CalcKeyW + CalcKeyGap) + 4;
        var screen = new SKRect(left, CalcTop, R, CalcTop + 66);
        Push(g, screen, Do.Calc, CalcNow);
        Tile(g, screen, 16, a, 0.09 + 0.04 * Hover(Do.Calc, CalcNow));
        var answer = CalcAnswer;
        var top = _calcDone ? Pretty(_calcWorked) + " =" : answer != null ? "= " + answer : CalcLine.Text == "" ? "Click or type" : "";
        var big = _calcDone ? CalcHistory.FirstOrDefault()?.Answer ?? "" : CalcLine.Text == "" ? "0" : Pretty(CalcLine.Text);
        if (_calcWrong != "") top = _calcWrong;
        if (_copied == CalcNow && _time - _copiedAt < 1.4) top = "Copied";
        float room = screen.Width - 24, small = Math.Min(Text.Width(top, 11.5f, SKFontStyleWeight.Normal), room);
        Text.Draw(g, top, screen.Right - 12 - small, screen.Top + 20, 11.5f, _calcWrong != "" ? Orange : White, a * (_calcWrong != "" ? 1 : 0.55), room: room + 1);
        float size = Math.Clamp(26 * room / Math.Max(1, Text.Width(big, 26, Semi)), 14, 26);
        // A long sum shows its end, which is where one types.
        float wide = Text.Width(big, size, Semi);
        g.Save();
        g.ClipRect(new SKRect(screen.Left + 8, screen.Top, screen.Right - 6, screen.Bottom));
        Text.Draw(g, big, screen.Right - 12 - wide, screen.Top + 50, size, White, a, Semi);
        if (CalcLine.Focused && !_calcDone) Caret(g, screen.Right - 10.5f, screen.Top + 48, a);
        g.Restore();
        g.Restore();
        Spot(screen, Do.Calc, CalcNow);
        if (CalcLine.Text != "") RubKey(g, screen.Left + 17, screen.Top + 16, a);

        float y = screen.Bottom + 6;
        if (CalcHistory.Count == 0)
        {
            Text.Draw(g, "Answers stay here.", left + 4, y + 20, 11.5f, White, a * 0.4);
            Text.Draw(g, "Click one to copy it.", left + 4, y + 36, 11.5f, White, a * 0.4);
        }
        for (int i = 0; i < CalcHistory.Count; i++)
        {
            var was = CalcHistory[i];
            var row = SKRect.Create(left, y + i * 19, R - left, 19);
            double hover = Hover(Do.Calc, CalcPast + i), k = a * Come("worked", was.Sum + i);
            Push(g, row, Do.Calc, CalcPast + i);
            if (hover > 0.01) using (var back = Ink(White, a * 0.1 * hover)) g.DrawRoundRect(row, 8, 8, back);
            var said = _copied == CalcPast + i && _time - _copiedAt < 1.4 ? "Copied" : was.Answer;
            float takes = Math.Min(Text.Width(said, 12, Semi), 100);
            Text.Draw(g, Pretty(was.Sum), row.Left + 5, row.MidY + 4, 11, White, k * 0.5, room: row.Width - takes - 18);
            Text.Draw(g, said, row.Right - 5 - takes, row.MidY + 4, 12, White, k, Semi, 101);
            g.Restore();
            Spot(row, Do.Calc, CalcPast + i);
        }
    }

    /// <summary>Takes back the last character.</summary>
    void RubKey(SKCanvas g, float x, float y, double a)
    {
        PushSmall(g, x, y, Do.Calc, CalcRub);
        using (var ink = Line(White, a * (0.5 + 0.5 * Hover(Do.Calc, CalcRub)), 1.4))
        using (var shape = SKPath.ParseSvgPathData("M-8 0 L-3.5 -5 H7 V5 H-3.5 Z M-0.5 -2.5 L4 2.5 M4 -2.5 L-0.5 2.5"))
        {
            g.Translate(x, y);
            g.DrawPath(shape, ink);
        }
        g.Restore();
        Spot(SKRect.Create(x - 11, y - 10, 22, 20), Do.Calc, CalcRub);
    }
}
