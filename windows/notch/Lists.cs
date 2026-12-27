using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// How things in a list move: what is taken out fades and shrinks, and then the others close the gap. What comes back does the
/// same the other way round. Everything that travels is on a spring, so it goes on from where it is whenever something changes
/// halfway. Also here: what can be undone, and rows that are swiped away or carried to another place.
/// </summary>
public sealed partial class NotchView
{
    const double FadeFor = 0.1, OneByOne = 0.015, CalmFor = 0.12;
    /// <summary>Speed per second and damping: making room, and being let go of.</summary>
    public const double RoomSpeed = 22, RoomDamp = 0.85, DropSpeed = 24, DropDamp = 0.8;
    static readonly SKColor DoneGreen = new(52, 199, 89);

    /// <summary>One thing in a list. It outlives the thing itself for a moment, to leave nicely.</summary>
    sealed class Piece(object key, object thing)
    {
        public readonly object Key = key;
        public object Thing = thing;
        public int Place;
        /// <summary>Where it is, and where it's going once its turn has come.</summary>
        public Spring X, Y, W;
        public SKPoint3 Aim, Goal;
        public double Waits, In, Comes, Lift;
        public bool Gone, Drops;
        /// <summary>How far it is swiped, and whether letting go now does it.</summary>
        public Spring Pull;
        public bool Armed;
        public Wobble Wobble = new();
        public double Snap, Flies;
        public bool Rests => !Gone && Waits <= 0 && Comes <= 0 && In >= 1 && Lift <= 0 && X.Still(Goal.X) && Y.Still(Goal.Y) && W.Still(Goal.Z) && Pull.Still(0) && Wobble.Still;
    }

    /// <summary>A list, or the tiles of a page.</summary>
    sealed class Rail
    {
        public readonly Dictionary<object, Piece> All = [];
        /// <summary>What is in the hand, and where the upper left corner of it is.</summary>
        public object? Held;
        public (double X, double Y) Hand;
        /// <summary>To which side something was swiped away. It comes back from there.</summary>
        public readonly Dictionary<object, double> Went = [];
        public IEnumerable<Piece> Drawn => All.Values.OrderBy(p => p.Gone ? 0 : p.Key.Equals(Held) || p.Lift > 0 ? 2 : 1).ThenBy(p => p.Place);
    }

    readonly Rail _clipRail = new(), _fileRail = new(), _todoRail = new(), _keyRail = new(), _spareRail = new(), _blockRail = new(), _appRail = new(), _toastRail = new();

    static Spring Sprung(Spring s, double to, double dt, double speed, double damp, double near = 0.05) { s.Step(to, dt, speed * speed, 2 * damp * speed, near); return s; }

    /// <summary>Brings a list to what is in it now.</summary>
    /// <param name="unseen">Nobody sees it, so everything is in its place at once.</param>
    /// <param name="apart">How long after one another they set off.</param>
    void StepRail(Rail rail, IEnumerable<(object Key, object Thing, double X, double Y, double W)> things, bool unseen, double dt, double apart = OneByOne)
    {
        if (unseen) { rail.All.Clear(); rail.Held = null; rail.Went.Clear(); }
        List<(object Key, object Thing, double X, double Y, double W)> now = [.. things];
        HashSet<object> here = [.. now.Select(t => t.Key)];
        bool left = false, moved = false;
        foreach (var p in rail.All.Values) if (!here.Contains(p.Key) && !p.Gone) (p.Gone, left) = (true, true);
        if (left && Calm) FadeAll();
        int nth = 0, place = 0;
        List<Piece> fresh = [];
        here.Clear();
        foreach (var (key, thing, x, y, w) in now)
        {
            if (!here.Add(key)) continue;
            var goal = new SKPoint3((float)x, (float)y, (float)w);
            if (!rail.All.TryGetValue(key, out var p))
            {
                rail.All[key] = p = new(key, thing) { X = new(x), Y = new(y), W = new(w), Aim = goal, Goal = goal, In = unseen || Calm ? 1 : 0 };
                if (!unseen) { fresh.Add(p); if (Calm) FadeAll(); else if (rail.Went.Remove(key, out var side)) p.Pull = new(side); }
            }
            if (p.Gone) { p.Gone = false; if (p.Flies != 0) p.Flies = 0; }
            (p.Thing, p.Place) = (thing, place++);
            if (goal != p.Goal)
            {
                p.Goal = goal;
                moved = true;
                p.Waits = key.Equals(rail.Held) ? 0 : (left ? FadeFor : 0) + apart * Math.Min(nth++, 7);
            }
        }
        // First there is room for it, and then it comes.
        if (moved) foreach (var p in fresh) p.Comes = FadeFor;
        foreach (var p in rail.All.Values.ToArray())
        {
            bool held = p.Key.Equals(rail.Held) && !p.Gone;
            if (Calm)
            {
                if (p.Gone) { rail.All.Remove(p.Key); continue; }
                if (!held && (!p.X.Still(p.Goal.X) || !p.Y.Still(p.Goal.Y) || !p.W.Still(p.Goal.Z))) FadeAll();
                (p.Aim, p.Waits, p.Comes, p.In, p.Lift, p.W) = (p.Goal, 0, 0, 1, 0, new(p.Goal.Z));
                if (held) (p.X, p.Y) = (new(rail.Hand.X), new(rail.Hand.Y)); else (p.X, p.Y) = (new(p.Goal.X), new(p.Goal.Y));
                if (_swiped != p && !p.Pull.Still(0)) { p.Pull = new(0); FadeAll(); }
                continue;
            }
            p.Waits = p.Waits > dt ? p.Waits - dt : 0;
            if (p.Waits == 0) p.Aim = p.Goal;
            p.Comes = p.Comes > dt ? p.Comes - dt : 0;
            if (p.Gone) p.In -= dt / FadeFor; else if (p.Comes == 0) p.In = Math.Min(1, p.In + dt / FadeFor);
            if (p.In <= 0 && p.Gone) { rail.All.Remove(p.Key); _fading = true; continue; }
            p.Lift = held ? Math.Min(1, p.Lift + dt / 0.12) : Math.Max(0, p.Lift - dt / 0.12);
            if (held)
            {
                double dx = rail.Hand.X - p.X.X, dy = rail.Hand.Y - p.Y.X, soft = Math.Exp(-dt * 26);
                // Its speed is kept for when it's let go of.
                (p.X, p.Y) = (new(rail.Hand.X) { V = dx / dt + (p.X.V - dx / dt) * soft }, new(rail.Hand.Y) { V = dy / dt + (p.Y.V - dy / dt) * soft });
                if (Drips) p.Wobble.Step(dx, dy, dt);
                p.Drops = true;
            }
            else
            {
                var (speed, damp) = p.Drops ? (DropSpeed, DropDamp) : (RoomSpeed, RoomDamp);
                (p.X, p.Y) = (Sprung(p.X, p.Aim.X, dt, speed, damp), Sprung(p.Y, p.Aim.Y, dt, speed, damp));
                if (p.X.Still(p.Aim.X) && p.Y.Still(p.Aim.Y)) p.Drops = false;
                if (!p.Wobble.Still) p.Wobble.Step(0, 0, dt);
            }
            p.W = Sprung(p.W, p.Aim.Z, dt, RoomSpeed, RoomDamp);
            if (_swiped != p && p.Comes == 0) p.Pull = Sprung(p.Pull, p.Gone ? p.Flies : 0, dt, DropSpeed, p.Gone ? 1 : DropDamp);
            p.Snap = Fade(p.Snap, p.Armed ? 1 : 0, dt, 26);
            _fading |= !p.Rests || p.Gone;
        }
    }

    /// <summary>Without animations, what changed fades over into what is new, and nothing travels.</summary>
    void FadeAll()
    {
        if (!Calm || !_placed || _shown == null || !Visible) return;
        _before?.Dispose();
        (_before, _shown, _melt, _fading) = (_shown, null, 1, true);
    }

    void StepLists(double dt)
    {
        bool Unseen(Page page) => _open < 0.02 || _page[(int)page] < 0.02;
        CarryOn(dt);
        StepRail(_clipRail, Clips.Select((c, i) => ((object)c.Id, (object)c, i * (double)(ClipW + Gap), 0.0, (double)ClipW)), Unseen(Page.Copy), dt);
        StepRail(_fileRail, Files.Select((f, i) => ((object)f.Path, (object)f, i * (double)(FileW + Gap), 0.0, (double)FileW)), Unseen(Page.Shelf), dt);
        StepSnippets(dt, Unseen(Page.Snippets));
        StepRail(_todoRail, Coming.Take(MostReminders).Select((r, i) => ((object)(r.Text, r.At), (object)r, 0.0, i * 38.0, (double)(R - L))), Unseen(Page.Timer), dt);
        StepRail(_appRail, (Apps ?? []).Select((a, i) => ((object)a.Id, (object)a, 0.0, i * (double)AppH, (double)(R - L))), Unseen(Page.Mixer) && _grown.X <= 0, dt);
        StepPanel(Unseen(Page.Quick), dt);
        StepSwipe(dt);
    }

    /// <summary>Draws one of them: smaller while it comes or goes, larger and with a shadow while it's in the hand. Those that are leaving can't be clicked.</summary>
    /// <param name="at">Where it is now, without what it is swiped.</param>
    void InPlace(SKCanvas g, Piece p, SKRect at, float round, double a, Action<double> draw)
    {
        double seen = Smooth(Math.Clamp(p.In, 0, 1));
        if (seen * a < 0.01) return;
        int from = _hot.Count;
        g.Save();
        float s = Lerp(0.96, 1, seen) * (1 + 0.04f * (float)Smooth(p.Lift));
        var (wide, high) = p.Wobble.Now;
        g.Scale(s * (float)wide, s * (float)high, at.MidX, at.MidY);
        if (p.Lift > 0.01) Lifted(g, at, round, a * seen, p.Lift);
        draw(a * seen);
        g.Restore();
        if (p.Gone) _hot.RemoveRange(from, _hot.Count - from);
    }

    /// <summary>The shadow of something that is held above the others. It gets a body, or they would shine through.</summary>
    void Lifted(SKCanvas g, SKRect at, float round, double a, double lift)
    {
        using var soft = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Lerp(4, 18, lift) / 2);
        using (var dark = Ink(SKColors.Black, a * 0.55 * lift)) { dark.MaskFilter = soft; g.DrawRoundRect(SKRect.Create(at.Left, at.Top + 5 * (float)lift, at.Width, at.Height), round, round, dark); }
        using var body = Ink(new SKColor(38, 39, 44), a * lift * 0.94);
        g.DrawRoundRect(at, round, round, body);
    }

    /// <summary>Where something that can be pressed is now, for the tests.</summary>
    public SKRect? SpotOf(Do what, int which) { int i = _hot.FindLastIndex(h => h.Hot == new Hot(what, which)); return i < 0 ? null : _hot[i].Area; }

    // ---- undo ----

    /// <summary>What was done last can be taken back for this long.</summary>
    public const double UndoFor = 5;
    readonly List<(Page Page, Action Back)> _undos = [];
    double _undoUntil = -100;
    Page _undoPage;
    double _undoFrom;

    /// <summary>Something is gone or was moved, and this brings it back. Several in a row come back one by one, the last one first.</summary>
    public void CanUndo(Page page, Action back)
    {
        if (_undos.Count > 0 && _undos[^1].Page != page) _undos.Clear();
        _undos.Add((page, back));
        (_undoUntil, _undoPage, _undoFrom, _fading) = (_time + UndoFor, page, _time, true);
    }
    public bool Undoes(Page page) => _undos.Count > 0 && _undoPage == page;

    /// <summary>False if there is nothing to take back. Right after it came, a click was still meant for what was there before.</summary>
    public bool Undo()
    {
        if (_undos.Count == 0 || _time - _undoFrom < 0.3) return false;
        var back = _undos[^1].Back;
        _undos.RemoveAt(_undos.Count - 1);
        back();
        (_undoUntil, _undoFrom, _fading) = (_time + UndoFor, -100, true);
        return true;
    }

    /// <summary>Its time is over, and what was kept for it is let go.</summary>
    void PassUndo() { if (_undos.Count > 0 && _time >= _undoUntil) { _undos.Clear(); _fading = true; } }

    const float UndoW = 72;
    /// <summary>How far the button is out, for what has to make room.</summary>
    double UndoSeen(Page page) => Seen("undo " + page, Undoes(page), 16);

    void UndoButton(SKCanvas g, Page page, SKRect at, double a)
    {
        double seen = UndoSeen(page);
        if (seen * a < 0.01) return;
        int which = (int)page;
        Push(g, at, Do.Undo, which);
        if (!Calm) g.Scale(Lerp(0.8, 1, seen), Lerp(0.8, 1, seen), at.MidX, at.MidY);
        using (var back = Ink(White, a * seen * (0.14 + 0.08 * Hover(Do.Undo, which)))) g.DrawRoundRect(at, at.Height / 2, at.Height / 2, back);
        float x = at.MidX - (17 + Text.Width("Undo", 12.5f, Semi)) / 2;
        Icon(g, "undo", x + 6, at.MidY, 15, White, a * seen);
        Text.Draw(g, "Undo", x + 17, at.MidY + 4.4f, 12.5f, White, a * seen, Semi);
        g.Restore();
        if (Undoes(page)) Spot(at, Do.Undo, which);
    }

    static void BackIn<T>(List<T> all, IReadOnlyList<(int At, T Thing)> lost, Func<T, T, bool> same)
    {
        foreach (var (at, thing) in lost) if (!all.Any(o => same(o, thing))) all.Insert(Math.Clamp(at, 0, all.Count), thing);
    }

    /// <summary>Takes files out of the tray. Only the tray forgets them, the files themselves stay where they are.</summary>
    /// <param name="n">Which one, or null for all of them.</param>
    public void TakeFiles(int? n)
    {
        if (Settings.Files.Count == 0 || n >= Settings.Files.Count) return;
        (int, string)[] lost = [.. Settings.Files.Select((f, i) => (i, f)).Where(f => n == null || f.i == n)];
        if (n is { } one) Settings.Files.RemoveAt(one); else Settings.Files.Clear();
        CanUndo(Page.Shelf, () => BackIn(Settings.Files, lost, (a, b) => a.Equals(b, StringComparison.OrdinalIgnoreCase)));
    }

    public bool TakeReminder(int n)
    {
        if (n < 0 || n >= Settings.Reminders.Count) return false;
        var lost = Settings.Reminders[n];
        Settings.Reminders = [.. Settings.Reminders.Where((_, i) => i != n)];
        CanUndo(Page == Page.Home ? Page.Home : Page.Timer, () => { if (Settings.Reminders.Count < Reminder.Most && !Settings.Reminders.Contains(lost)) Settings.Reminders = [.. Settings.Reminders.Append(lost).OrderBy(r => r.At)]; });
        return true;
    }

    public void TakeNote()
    {
        var lost = NoteText.Text;
        if (lost == "") return;
        NoteText.Text = "";
        // What was written since then stays, below it.
        CanUndo(Page.Note, () => NoteText.Text = NoteText.Text.Trim() == "" ? lost : lost + "\n" + NoteText.Text);
    }

    public void TakeWidget(string id)
    {
        int at = Settings.Widgets.FindIndex(w => w.Id == id);
        if (at < 0) return;
        var lost = Settings.Widgets[at];
        Settings.Widgets.RemoveAt(at);
        CanUndo(Page.Desktop, () => BackIn(Settings.Widgets, [(at, lost)], (a, b) => a.Id == b.Id));
    }

    // ---- swiping ----

    /// <summary>Past this part of its size, letting go does it.</summary>
    const double SwipeFar = 0.4;
    readonly List<(SKRect Area, Piece Piece, bool Up, Hot Does, float Size)> _swipes = [];
    Piece? _swiped, _swipeOf;
    bool _swipeUp;
    Hot _swipeDoes;
    float _swipeSize;
    double _swipeX, _swipeY, _wheelAt = -100, _wheelRests = -100;
    bool _wheels;
    Hot _swipeDone;
    Rail? _swipeRail;

    /// <summary>A row that can be swiped. One that lies in a row of cards goes up, because sideways is for scrolling.</summary>
    void Swipes(SKRect area, Piece p, bool up, Hot does, float size) { if (!p.Gone) _swipes.Add((area, p, up, does, size)); }

    /// <summary>Whether a finger or the pointer has taken hold of a row.</summary>
    public bool Swiping => _swiped != null;
    /// <summary>Whether there is something to swipe at this place.</summary>
    public bool SwipeStart(double x, double y)
    {
        _swipeOf = null;
        int i = _swipes.FindLastIndex(s => s.Area.Contains((float)x, (float)y));
        if (i < 0 || _wheels) return false;
        (_, _swipeOf, _swipeUp, _swipeDoes, _swipeSize) = _swipes[i];
        (_swipeX, _swipeY) = (x, y);
        return true;
    }

    /// <summary>How far a row is swiped, for the tests.</summary>
    public double PullOf(Do what, int which) { int i = _swipes.FindLastIndex(s => s.Does == new Hot(what, which)); return i < 0 ? 0 : _swipes[i].Piece.Pull.X; }

    /// <summary>What a finger does at this place: 1 swipes sideways, 2 upwards, and 0 nothing.</summary>
    public int SwipeAt(double x, double y) { int i = _swipes.FindLastIndex(s => s.Area.Contains((float)x, (float)y)); return i < 0 ? 0 : _swipes[i].Up ? 2 : 1; }

    /// <summary>True as soon as it's a swipe, and nothing else any more.</summary>
    public bool SwipeMove(double x, double y)
    {
        if (_swipeOf is not { } p) return false;
        double along = _swipeUp ? y - _swipeY : x - _swipeX, across = _swipeUp ? x - _swipeX : y - _swipeY;
        if (_swiped == null)
        {
            if (Math.Abs(along) < 6 && Math.Abs(across) < 6) return false;
            if (Math.Abs(across) >= Math.Abs(along) || _swipeUp && along > 0) { _swipeOf = null; return false; }
            _swiped = p;
            // It starts from where the row is, also when that is still on its way back.
            if (_swipeUp) _swipeY = y - p.Pull.X; else _swipeX = x - p.Pull.X;
            along = p.Pull.X;
        }
        PullTo(p, along);
        return true;
    }

    void PullTo(Piece p, double to)
    {
        // The wrong way it hardly gives.
        if (_swipeUp && to > 0) to = 14 * (1 - Math.Exp(-to / 60));
        double was = p.Pull.X, t = Math.Max(1 / 240.0, _time - _pulledAt);
        p.Pull = new(to) { V = Math.Clamp(t > 0.1 ? 0 : p.Pull.V * 0.4 + (to - was) / t * 0.6, -4000, 4000) };
        _pulledAt = _time;
        p.Armed = Math.Abs(to) > SwipeFar * _swipeSize && !(_swipeUp && to > 0);
        _fading = true;
    }
    double _pulledAt;

    /// <summary>Let go of. What comes back is to be done, if it was far enough.</summary>
    public Hot SwipeEnd(bool cancel = false)
    {
        var p = _swiped;
        (_swiped, _swipeOf, _wheels, _fading) = (null, null, false, true);
        if (p == null) return default;
        bool does = p.Armed && !cancel;
        p.Armed = does;
        if (!does) return default;
        p.Flies = Math.Sign(p.Pull.X) * _swipeSize * 1.05;
        foreach (var rail in new[] { _clipRail, _fileRail, _todoRail, _snipRail }) if (rail.All.ContainsValue(p)) { if (rail.Went.Count > 20) rail.Went.Clear(); rail.Went[p.Key] = p.Flies * 0.6; }
        return _swipeDoes;
    }

    /// <summary>Two fingers sideways on a touchpad. It never says when they are lifted, so a short rest counts as that.</summary>
    /// <param name="notches">To the right, in notches of a wheel.</param>
    public bool SwipeWheel(double notches)
    {
        if (_time < _wheelRests) { _wheelRests = _time + 0.2; return true; } // what is left of the last one mustn't take the next row too
        if (!_wheels)
        {
            if (_swiped != null || Pointer is not { } at) return false;
            int i = _swipes.FindLastIndex(s => s.Area.Contains((float)at.X, (float)at.Y));
            if (i < 0 || _swipes[i].Up) return false;
            (_, _swiped, _swipeUp, _swipeDoes, _swipeSize) = _swipes[i];
            _wheels = true;
        }
        _wheelAt = _time;
        PullTo(_swiped!, _swiped!.Pull.X - notches * 60);
        return true;
    }

    void StepSwipe(double dt)
    {
        if (_swiped is { Gone: true }) SwipeEnd(true);
        if (!_wheels) return;
        _fading = true;
        if (_time - _wheelAt < 0.14) return;
        _swipeDone = SwipeEnd();
        if (_swipeDone.What != Do.None) _wheelRests = _time + 0.2;
    }

    /// <summary>What a swipe on the touchpad did, once.</summary>
    public Hot SwipeDone { get { var done = _swipeDone; _swipeDone = default; return done; } }

    /// <summary>What comes to light behind a row while it's pulled away, and stretches along with it.</summary>
    void BehindIt(SKCanvas g, SKRect at, Piece p, bool up, string icon, SKColor colour, float round, double a)
    {
        double pull = p.Pull.X;
        float wide = (float)Math.Abs(pull) - 6;
        if (wide < 2 || up && pull > 0) return;
        var box = up ? new SKRect(at.Left, Math.Max(at.Top, at.Bottom - wide), at.Right, at.Bottom) : pull > 0 ? new SKRect(at.Left, at.Top, Math.Min(at.Right, at.Left + wide), at.Bottom) : new SKRect(Math.Max(at.Left, at.Right - wide), at.Top, at.Right, at.Bottom);
        float small = Math.Min(round, Math.Min(box.Width, box.Height) / 2);
        double seen = a * Ramp(wide, 2, 16);
        using (var back = Ink(Mix(new SKColor(70, 71, 78), colour, 0.35 + 0.65 * p.Snap), seen)) g.DrawRoundRect(box, small, small, back);
        float s = (float)Lerp(0.7, 1, Ramp(wide, 10, 40)) * (Calm ? 1 : 1 + 0.2f * (float)p.Snap);
        Icon(g, icon, box.MidX, box.MidY, 18 * s, White, seen * Ramp(wide, 16, 34));
    }

    // ---- what a right-click offers ----

    /// <summary>Everything that a swipe does, and what the small buttons do, for whatever is at this place.</summary>
    public List<(string Words, Hot Does)> RowMenu(double x, double y)
    {
        if (!Open) return Toasts is { Length: > 0 } toasts ? [("Dismiss", new(Do.Toast, ToastAt(y))), .. toasts.Length > 1 ? [("Clear all", new Hot(Do.Toast, ClearToasts))] : Array.Empty<(string, Hot)>()] : [];
        var hot = HitTest(x, y);
        int n = hot.Which;
        if (Page == Page.Timer && TimerMode == 2 && _swipes.FindLastIndex(s => s.Area.Contains((float)x, (float)y)) is >= 0 and var row) return [("Mark as done", _swipes[row].Does)];
        return hot.What switch
        {
            Do.File or Do.Unshelve or Do.Phone when n < Files.Count => [("Open", new(Do.File, n)), ("Send to phone", new(Do.Phone, n)), ("Remove from the tray", new(Do.Unshelve, n))],
            Do.Clip or Do.Pin or Do.Forget when Clips.FirstOrDefault(c => c.Id == n) is { } c => [(Settings.PasteOnClick ? "Paste" : "Copy", new(Do.Clip, n)), (c.Pinned ? "Unpin" : "Pin", new(Do.Pin, n)), .. c.Picture == null && Settings.Snippets ? [("Save as snippet", new Hot(Do.SnipFromClip, n))] : Array.Empty<(string, Hot)>(), ("Remove", new(Do.Forget, n))],
            Do.SnipUse or Do.SnipPin or Do.SnipForget or Do.SnipEdit when Snippets.FirstOrDefault(s => s.Id == n) is { } s => [(Settings.PasteOnClick ? "Paste" : "Copy", new(Do.SnipUse, n)), (s.Pinned ? "Unpin" : "Pin", new(Do.SnipPin, n)), ("Edit", new(Do.SnipEdit, n)), ("Delete", new(Do.SnipForget, n))],
            Do.Held or Do.TakeOut => [("Take out", new(Do.TakeOut, n))],
            _ => []
        };
    }

    // ---- carrying a file to another place in the tray, and a tab ----

    double _grabX, _grabY, _atX, _atY;

    /// <summary>One of several files is taken by the hand. With only one there is nothing to sort.</summary>
    public bool CarryFile(int n, double x, double y)
    {
        if (n >= Files.Count || Files.Count < 2 || !_fileRail.All.TryGetValue(Files[n].Path, out var p)) return false;
        _fileRail.Held = p.Key;
        (_grabX, _grabY) = (x - p.X.X, y - p.Y.X);
        (_filesWere, _scrollWas) = ([.. Settings.Files], _scroll[2]);
        CarryTo(x, y);
        return true;
    }
    List<string> _filesWere = [];
    public bool Carrying => _fileRail.Held != null;

    /// <summary>Whether it's still among the others. Further away it's on its way to another app.</summary>
    public bool CarryInside(double x, double y) => x > L - 14 && x < R + 14 && y > Top + TrayLow - 16 && y < Top + TrayLow + CardH + 12;

    public void CarryTo(double x, double y) => (_atX, _atY, _fading) = (x, y, true);

    void CarryOn(double dt)
    {
        if (_fileRail.Held is not string path) return;
        float pitch = FileW + Gap;
        // At the ends the row moves along.
        double off = _atX > R - 26 ? 1 : _atX < L + 26 ? -1 : 0, room = ScrollRoom(Page.Shelf);
        if (off != 0 && room > 0) { _scrollTo[2] = _scroll[2] = Math.Clamp(_scroll[2] + off * 300 * dt, 0, room); _fading = true; }
        // The grip was taken in the row, which may have moved since.
        _fileRail.Hand = (_atX - _grabX + _scroll[2] - _scrollWas, _atY - _grabY);
        int from = Files.ToList().FindIndex(f => f.Path == path), to = Math.Clamp((int)Math.Round(_fileRail.Hand.X / pitch), 0, Files.Count - 1);
        if (from < 0 || from == to) return;
        List<ShelfFile> all = [.. Files];
        var one = all[from];
        all.RemoveAt(from); all.Insert(to, one);
        Files = all;
        int was = Settings.Files.FindIndex(f => f == path);
        if (was >= 0) { Settings.Files.RemoveAt(was); Settings.Files.Insert(Math.Min(to, Settings.Files.Count), path); }
    }
    double _scrollWas;

    /// <param name="back">It went to another app, so its place stays as it was.</param>
    public void CarryEnd(bool back = false)
    {
        if (_fileRail.Held == null) return;
        _fileRail.Held = null;
        _fading = true;
        if (back) { Settings.Files.Clear(); Settings.Files.AddRange(_filesWere); }
        if (back || Settings.Files.SequenceEqual(_filesWere)) return;
        List<string> were = _filesWere;
        CanUndo(Page.Shelf, () => Settings.Files = [.. were.Where(Settings.Files.Contains), .. Settings.Files.Except(were)]);
    }

    Page? _tabHeld;
    double _tabHand, _tabGrip, _tabLift;
    Page _tabWas;
    Spring _tabOff;

    /// <summary>The tabs somebody has picked can be put in another order by dragging them. Home stays the first.</summary>
    public bool CarryTab(int page, double x)
    {
        var p = (Page)page;
        if (p == Page.Home || !TabRow.Contains(p) || p == Page.Claude && Settings.Tabs?.Contains(p) != true || TabRow.Count < 3) return false;
        (_tabHeld, _tabWas, _tabHand, _tabGrip) = (p, p, x, x - TabAt(p) - _tabOff.X);
        _fading = true;
        return true;
    }
    public bool TabInHand => _tabHeld != null;

    public void CarryTabTo(double x)
    {
        if (_tabHeld is not { } page) return;
        (_tabHand, _fading) = (x, true);
        var row = TabRow;
        double at = x - _tabGrip, own = Spread(new(Do.Page, (int)page));
        // Its edge has to pass the middle of the next one.
        int from = row.IndexOf(page), to = from;
        while (to + 1 < row.Count && at + 16 + own > TabAt(row[to + 1])) to++;
        if (to == from) while (to > 1 && at - 16 < TabAt(row[to - 1])) to--;
        if (to == from || from < 0) return;
        row.RemoveAt(from); row.Insert(to, page);
        // Those that aren't in sight keep their place behind them.
        Settings.Tabs = [.. row.Where(p => p != Page.Home), .. TabIcons.Select(t => t.Item1).Where(p => p != Page.Home && !row.Contains(p))];
        SetTabs();
    }
    public void CarryTabEnd() { _tabHeld = null; _fading = true; }

    /// <summary>How far a tab is from its place because of the hand.</summary>
    float TabOff(Page page, double place)
    {
        if (page != _tabWas) return 0;
        double dt = Math.Clamp(_dt, 0, 0.05);
        if (_tabHeld == page)
        {
            double to = _tabHand - _tabGrip - place;
            _tabOff = new(Math.Clamp(to, TabX(Page.Home) - place + 12, R - 90 - place));
        }
        else if (!_tabOff.Still(0)) { _tabOff = Calm ? new(0) : Sprung(_tabOff, 0, dt, DropSpeed, DropDamp); _fading |= !_tabOff.Still(0); }
        _tabLift = Calm ? 0 : Fade(_tabLift, _tabHeld == page ? 1 : 0, dt, 26);
        return (float)_tabOff.X;
    }

    // ---- several files on one another ----

    /// <summary>The files that are being dragged over the notch, for their pictures.</summary>
    public IReadOnlyList<ShelfFile> Arriving { get; set; } = [];

    /// <summary>Up to three of them lie on each other, each turned a little. Pointed at they come apart.</summary>
    /// <param name="spread">From 0 to 1, and how far apart that is.</param>
    void Fan(SKCanvas g, IReadOnlyList<ShelfFile> files, float cx, float cy, float side, double spread, float apart, double a)
    {
        if (a < 0.01) return;
        int n = Math.Min(3, files.Count);
        for (int i = n - 1; i >= 0; i--)
        {
            float turned = i == 0 ? 0 : i == 1 ? -5 : 5, to = n == 2 ? (i == 0 ? 0.5f : -0.5f) : i == 0 ? 0 : i == 1 ? -1 : 1;
            g.Save();
            g.Translate(cx + to * apart * (float)spread, cy);
            g.RotateDegrees(turned);
            var at = SKRect.Create(-side / 2, -side / 2, side, side);
            using (var soft = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, side * 0.06f)) using (var dark = Ink(SKColors.Black, a * 0.35)) { if (n > 1) { dark.MaskFilter = soft; g.DrawRoundRect(SKRect.Create(at.Left, at.Top + 1.5f, side, side), side * 0.16f, side * 0.16f, dark); } }
            if (files[i].Icon is { } icon)
            {
                using var paint = Ink(White, a);
                float s = Math.Min(side / icon.Width, side / icon.Height), w = icon.Width * s, h = icon.Height * s;
                g.DrawImage(icon, SKRect.Create(-w / 2, -h / 2, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
            }
            else
            {
                using (var body = Ink(new SKColor(58, 60, 68), a)) g.DrawRoundRect(at, side * 0.16f, side * 0.16f, body);
                using (var edge = Line(White, a * 0.22, 0.8)) g.DrawRoundRect(at, side * 0.16f, side * 0.16f, edge);
                Icon(g, "file", 0, 0, side * 0.72f, White, a * 0.9);
            }
            g.Restore();
        }
    }
}
