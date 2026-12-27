using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

// Voice notes: a record button with the level and the time, and the saved notes below it.
// Recording goes on when the page is left or the notch closed. The closed notch then has the red dot and the time.
public sealed partial class NotchView
{
    /// <summary>What Do.Voice stands for. Playing and deleting add the number of the note.</summary>
    public const int VoiceRecord = 0, VoiceFolderOpen = 1, VoiceAllow = 2, VoicePlay = 100, VoiceDelete = 1000;

    public string VoiceFolder { get; set; } = VoiceFile.Folder;
    public IReadOnlyList<Memo> Memos { get; private set; } = [];
    /// <summary>The microphone is being recorded.</summary>
    public bool Voicing { get; private set; }
    /// <summary>The file that is being written.</summary>
    string? _voiceFile;
    DateTime _voiceSince;
    /// <summary>How loud the microphone was since it was last asked, from 0 to 1.</summary>
    Func<float>? _voiceHear;
    /// <summary>What went wrong, and whether Windows' settings are what stands in the way.</summary>
    public string VoiceTrouble { get; private set; } = "";
    public bool VoiceBlocked { get; private set; }
    /// <summary>The note that plays.</summary>
    public string? VoicePlaying { get; private set; }
    DateTime _playingSince;
    /// <summary>Stops the sound of a note.</summary>
    public Action? VoiceHush { get; set; }

    const int VoiceBars = 34, MemoRows = 4;
    const float MemosFrom = PageTop + 100, MemoH = 36, MemoApart = 40;
    readonly float[] _bars = new float[VoiceBars];
    double _barAt, _level;
    bool _voiceBin;
    Page _voiceWas;

    public void VoiceStarted(string file, DateTime utc, Func<float> hear)
    {
        Voicing = true;
        (_voiceFile, _voiceSince, _voiceHear) = (file, utc, hear);
        (VoiceTrouble, VoiceBlocked, _level) = ("", false, 0);
        Array.Clear(_bars);
        HushMemo();
        _fading = true;
    }

    /// <param name="trouble">Why it ended, when that wasn't a click.</param>
    public void VoiceEnded(string trouble = "", bool blocked = false)
    {
        Voicing = false;
        (_voiceFile, _voiceHear, VoiceTrouble, VoiceBlocked) = (null, null, trouble, blocked);
        ReadMemos();
        _fading = true;
    }

    public void ReadMemos()
    {
        if (_voiceBin && !Undoes(Page.Voice)) { VoiceFile.Purge(VoiceFolder); _voiceBin = false; }
        Memos = VoiceFile.List(VoiceFolder, _voiceFile);
        _fading = true;
    }

    /// <summary>Puts a note aside. It can be brought back for a moment.</summary>
    public bool TakeMemo(int n)
    {
        if (n < 0 || n >= Memos.Count) return false;
        var path = Memos[n].Path;
        if (VoicePlaying == path) HushMemo();
        if (!Undoes(Page.Voice)) VoiceFile.Purge(VoiceFolder);
        if (VoiceFile.Delete(path) is not { } back) return false;
        _voiceBin = true;
        CanUndo(Page.Voice, () => { back(); ReadMemos(); });
        ReadMemos();
        return true;
    }

    public void PlayingMemo(string path) { (VoicePlaying, _playingSince) = (path, Clock.ToUniversalTime()); _fading = true; }
    public void HushMemo()
    {
        if (VoicePlaying == null) return;
        VoicePlaying = null;
        VoiceHush?.Invoke();
        _fading = true;
    }

    double VoiceSeconds => Voicing ? Math.Max(0, Math.Floor((Clock.ToUniversalTime() - _voiceSince).TotalSeconds)) : 0;
    double Played => (Clock.ToUniversalTime() - _playingSince).TotalSeconds;
    double VoiceHeight => MemosFrom + Math.Clamp(Memos.Count, 1, MemoRows) * MemoApart + 36;

    void StepVoice(double dt)
    {
        var shown = Open ? Page : Page.Home;
        if (shown == Page.Voice && _voiceWas != Page.Voice) ReadMemos();
        // A note is only heard while its page is looked at. A recording goes on.
        if (shown != Page.Voice) HushMemo();
        _voiceWas = shown;
        if (_voiceBin && !Undoes(Page.Voice)) { VoiceFile.Purge(VoiceFolder); _voiceBin = false; }
        if (VoicePlaying != null && Memos.FirstOrDefault(m => m.Path == VoicePlaying) is var playing && (playing == null || Played >= playing.Seconds)) VoicePlaying = null;
        if (VoicePlaying != null) _fading = true;
        if (!Voicing) return;
        // The level rises at once and falls gently, and every 60th of a second leaves a bar behind.
        double heard = Math.Sqrt(Math.Clamp(_voiceHear?.Invoke() ?? 0, 0, 1));
        _level = heard > _level ? heard : _level + (heard - _level) * (1 - Math.Exp(-dt * 7));
        _barAt += dt;
        while (_barAt >= 0.07)
        {
            _barAt -= 0.07;
            Array.Copy(_bars, 1, _bars, 0, VoiceBars - 1);
            _bars[^1] = (float)_level;
        }
        _fading |= shown == Page.Voice;
    }

    static string MemoName(Memo m, DateTime now)
    {
        var c = CultureInfo.CurrentCulture;
        var day = m.At.Date == now.Date ? "Today" : m.At.Date == now.Date.AddDays(-1) ? "Yesterday" : m.At.ToString("MMM d", c);
        return day + ", " + Times.Full(m.At);
    }

    void VoiceNotes(SKCanvas g, double a)
    {
        Text.Draw(g, "Voice notes", L + 2, PageTop + 14, 15, White, a, Semi);
        ToolBack(g, a);
        Recording(g, SKRect.Create(L, PageTop + 26, R - L, 64), a);

        if (Memos.Count == 0 && !Undoes(Page.Voice)) Text.Draw(g, "No voice notes yet", -Text.Width("No voice notes yet", 13, SKFontStyleWeight.Normal) / 2, MemosFrom + 23, 13, White, a * 0.5);
        int from = _hot.Count;
        float bottom = MemosFrom + MemoRows * MemoApart - (MemoApart - MemoH);
        g.Save();
        g.ClipRect(new SKRect(L - 4, MemosFrom, R + 4, bottom + 1));
        for (int i = 0; i < Memos.Count; i++)
        {
            int n = i;
            var memo = Memos[i];
            float y = (float)Ease("memo " + memo.Path, MemosFrom + i * MemoApart) - (float)_scroll[(int)Page.Voice];
            if (y > bottom || y + MemoH < MemosFrom) continue;
            double seen = a * Come("memos", memo.Path);
            Arrive(g, Page.Voice, n, p => MemoRow(g, memo, n, SKRect.Create(L, y, R - L, MemoH), seen * p));
        }
        g.Restore();
        // Rows that have slid out of view can't be clicked.
        for (int i = _hot.Count - 1; i >= from; i--) if (_hot[i].Area.MidY < MemosFrom || _hot[i].Area.MidY > bottom) _hot.RemoveAt(i);

        float foot = (float)VoiceHeight - 22;
        double undo = UndoSeen(Page.Voice);
        Text.Draw(g, "Saved on this PC only", L + 2, foot + 4.3f, 12, White, a * 0.45 * (1 - undo));
        UndoButton(g, Page.Voice, SKRect.Create(L, foot - 13, UndoW, 26), a);
        Quietly(g, "Open folder", R - 2, foot + 4.3f, a, Do.Voice, VoiceFolderOpen);
    }

    void Recording(SKCanvas g, SKRect at, double a)
    {
        double on = Seen("voicing", Voicing);
        Tile(g, at, 20, a, 0.09);
        float cx = at.Left + 34, cy = at.MidY;
        double hover = Hover(Do.Voice, VoiceRecord);
        PushSmall(g, cx, cy, Do.Voice, VoiceRecord);
        using (var ring = Line(White, a * (0.75 + 0.25 * hover), 2.2)) g.DrawCircle(cx, cy, 20, ring);
        // The red disc pulls together into the square that stops it.
        float half = Lerp(15, 8, on), round = Lerp(15, 4, on);
        using (var dot = Ink(Red, a)) g.DrawRoundRect(new SKRect(cx - half, cy - half, cx + half, cy + half), round, round, dot);
        g.Restore();
        Spot(SKRect.Create(cx - 26, at.Top, 52, at.Height), Do.Voice, VoiceRecord);

        bool trouble = VoiceTrouble != "" && !Voicing;
        string big = Voicing ? Minutes(VoiceSeconds) : "Record";
        if (Voicing) Roll(g, "voice time", big, at.Left + 68, cy - 1, 22, White, a, Semi);
        else Text.Draw(g, trouble ? "Can't record" : big, at.Left + 68, cy - 3, 16, White, a, Semi);
        var under = Voicing ? "Goes on if you leave" : trouble ? VoiceTrouble : "Uses the microphone";
        float room = VoiceBlocked && trouble ? at.Width - 68 - 130 : Voicing ? 130 : at.Width - 82;
        Turn(g, "voice says", under, a, at, (words, k) => Text.Draw(g, words, at.Left + 68, cy + 17, 12, trouble ? PermitAmber : White, k * (trouble ? 1 : 0.55), room: room));
        if (VoiceBlocked && trouble) Pill(g, SKRect.Create(at.Right - 122, cy - 13, 110, 26), "Open settings", a, Do.Voice, VoiceAllow, strong: true);

        if (on < 0.01) return;
        const float pitch = 6;
        float x = at.Right - 16 - (VoiceBars - 1) * pitch;
        using var line = Line(Red, a * on, 3);
        line.StrokeCap = SKStrokeCap.Round;
        for (int i = 0; i < VoiceBars; i++, x += pitch)
        {
            float high = 0.5f + 19 * _bars[i];
            line.Color = Red.WithAlpha((byte)(255 * a * on * Math.Min(1, 0.25 + i / 12.0)));
            g.DrawLine(x, cy - high, x, cy + high, line);
        }
    }

    void MemoRow(SKCanvas g, Memo memo, int n, SKRect at, double a)
    {
        bool playing = VoicePlaying == memo.Path;
        double hover = Hover(Do.Voice, VoicePlay + n);
        Tile(g, at, 12, a, 0.09 + 0.05 * hover);
        if (playing)
        {
            g.Save();
            using var shape = new SKPath();
            shape.AddRoundRect(at, 12, 12);
            g.ClipPath(shape, SKClipOperation.Intersect, true);
            using var done = Ink(Accent, a * 0.3);
            g.DrawRect(SKRect.Create(at.Left, at.Top, at.Width * (float)Math.Clamp(Played / Math.Max(0.1, memo.Seconds), 0, 1), at.Height), done);
            g.Restore();
        }
        float cx = at.Left + 20, cy = at.MidY;
        PushSmall(g, cx, cy, Do.Voice, VoicePlay + n);
        using (var ink = Ink(White, a * (Voicing ? 0.3 : 0.9)))
        {
            if (playing) g.DrawRoundRect(SKRect.Create(cx - 5, cy - 5, 10, 10), 2, 2, ink);
            else
            {
                using var p = new SKPath();
                p.MoveTo(cx - 4, cy - 6); p.LineTo(cx + 7, cy); p.LineTo(cx - 4, cy + 6); p.Close();
                g.DrawPath(p, ink);
            }
        }
        g.Restore();
        // Playing it while recording would end up in the recording.
        if (!Voicing) Spot(new SKRect(at.Left, at.Top, at.Right - 40, at.Bottom), Do.Voice, VoicePlay + n);
        Text.Draw(g, MemoName(memo, Clock), at.Left + 40, cy + 4.6f, 13, White, a, Semi, at.Width - 150);
        var length = Minutes(Math.Max(1, Math.Round(memo.Seconds)));
        Text.Draw(g, length, at.Right - 44 - Text.Width(length, 12, Semi), cy + 4.3f, 12, White, a * 0.55, Semi);
        float x = at.Right - 19;
        double over = Hover(Do.Voice, VoiceDelete + n);
        PushSmall(g, x, cy, Do.Voice, VoiceDelete + n);
        Icon(g, "x", x, cy, 13, White, a * (0.45 + 0.55 * over));
        g.Restore();
        Spot(SKRect.Create(x - 16, at.Top, 32, at.Height), Do.Voice, VoiceDelete + n);
    }
}
