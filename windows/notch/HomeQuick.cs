using SkiaSharp;

namespace FaceUnlock.Notch;

// A slim row at the bottom of Home, off unless switched on: the next to-do to tick off, a place to add one, and timers to start.
// To-dos are the same list as the reminders and the To do widget.
public sealed partial class NotchView
{
    /// <summary>A to-do from Home without a written time is for tonight.</summary>
    public const int HomeRemindIn = 3;
    /// <summary>Do.Preset from Home: that of the timer page plus this, and the timer starts at once.</summary>
    public const int PresetStarts = 10;
    const float QuickH = 34, TimerChip = 46;
    static readonly int[] HomePresets = [0, 1, 2]; // 5, 15 and 25 minutes

    bool HomeQuick => Settings.HomeQuick && Settings.Timer;
    double QuickTop => CardsFrom + HomeCards * CardRoom;
    double HomeQuickHeight => QuickTop + QuickH + 14;

    void QuickRow(SKCanvas g, double a)
    {
        if (!HomeQuick) return;
        float y = (float)Ease("home quick", QuickTop);
        double timing = Seen("home timing", Timer.Active);
        float chips = (float)Ease("home chips", Timer.Active ? 96 : HomePresets.Length * TimerChip + (HomePresets.Length - 1) * 4);
        var todo = SKRect.Create(L, y, R - L - chips - 8, QuickH);
        bool writing = Remind.Focused;
        Tile(g, todo, QuickH / 2, a, Lerp(0.09 + 0.04 * Hover(Do.Remind), 0.14, Seen("home writing", writing)));
        float line = todo.MidY + 4.6f, cx = todo.Left + 18;
        if (writing || Remind.Text != "")
        {
            Icon(g, "bell", cx, todo.MidY, 14, White, a * 0.7);
            var (_, written) = Reminder.Read(Remind.Text, Clock);
            var when = new Reminder("", (written ?? Reminder.Chosen(HomeRemindIn, Clock)).ToUniversalTime()).When(Clock);
            bool any = Remind.Text.Trim() != "";
            float button = any ? Text.Width(when, 12.5f, Semi) + 22 : 0, right = todo.Right - button - 8;
            g.Save();
            g.ClipRect(new SKRect(todo.Left + 32, todo.Top, right, todo.Bottom));
            float caret = Remind.Where(13, 100000).X, slide = Math.Max(0, caret - (right - todo.Left - 38));
            if (Remind.Text == "") Text.Draw(g, "Add a to-do, then Enter", todo.Left + 34, line, 13, White, a * 0.42);
            Text.Draw(g, Remind.Text, todo.Left + 34 - slide, line, 13, White, a);
            if (writing) Caret(g, todo.Left + 34 + caret - slide, line, a);
            g.Restore();
            if (any) Pill(g, SKRect.Create(todo.Right - button - 4, todo.Top + 4, button, QuickH - 8), when, a, Do.AddReminder, strong: true);
            Spot(new SKRect(todo.Left, todo.Top, right, todo.Bottom), Do.Remind);
        }
        else
        {
            float plus = todo.Right - 18;
            if (Coming.Count > 0)
            {
                var next = Coming[0];
                double hover = Hover(Do.TickOff, 0);
                var ink = next.At <= Clock.ToUniversalTime() ? Red : White;
                PushSmall(g, cx, todo.MidY, Do.TickOff, 0);
                using (var ring = Line(ink, a * (0.5 + 0.5 * hover), 1.6)) g.DrawCircle(cx, todo.MidY, 7.5f, ring);
                Icon(g, "tick", cx, todo.MidY, 11, White, a * hover);
                g.Restore();
                Spot(SKRect.Create(todo.Left, todo.Top, 34, QuickH), Do.TickOff, 0);
                double undo = UndoSeen(Page.Home);
                float room = todo.Width - 70 - (float)undo * (UndoW + 2);
                var text = next.Text + (Coming.Count > 1 ? $"  +{Coming.Count - 1}" : "");
                Turn(g, "home todo", text, a, todo, (words, k) => Text.Draw(g, words, todo.Left + 34, line, 13, ink, k, Semi, room));
            }
            else
            {
                Icon(g, "bell", cx, todo.MidY, 14, White, a * 0.55);
                Text.Draw(g, "Add a to-do", todo.Left + 34, line, 13, White, a * 0.5);
            }
            double over = Hover(Do.Remind);
            Text.Draw(g, "+", plus - Text.Width("+", 19, SKFontStyleWeight.Normal) / 2, todo.MidY + 6.4f, 19, White, a * (0.65 + 0.35 * over));
            Spot(new SKRect(Coming.Count > 0 ? todo.Left + 34 : todo.Left, todo.Top, todo.Right, todo.Bottom), Do.Remind);
            UndoButton(g, Page.Home, SKRect.Create(todo.Right - 34 - UndoW, todo.Top + 4, UndoW, QuickH - 8), a);
        }

        // While a timer runs it is in their place, and leads to its page.
        if (timing > 0.01)
        {
            int from = _hot.Count;
            var left = Minutes(Math.Ceiling(Timer.Left(Clock.ToUniversalTime()).TotalSeconds));
            Pill(g, SKRect.Create(R - 96, y, 96, QuickH), left, a * timing, Do.Page, (int)Page.Timer, chosen: true);
            if (!Timer.Active) _hot.RemoveRange(from, _hot.Count - from);
        }
        if (timing < 0.99)
        {
            int from = _hot.Count;
            float x = R - HomePresets.Length * TimerChip - (HomePresets.Length - 1) * 4;
            foreach (int i in HomePresets) { Pill(g, SKRect.Create(x, y, TimerChip, QuickH), Presets[i] + "m", a * (1 - timing), Do.Preset, PresetStarts + i); x += TimerChip + 4; }
            if (Timer.Active) _hot.RemoveRange(from, _hot.Count - from);
        }
    }
}
