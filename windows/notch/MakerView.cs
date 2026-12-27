using SkiaSharp;

namespace FaceUnlock.Notch;

// The page of the wallpaper maker: the wallpaper itself, on which things are moved, sized and turned, and below it what to add and change.
public sealed partial class NotchView
{
    const string MakerPage = "Maker";

    /// <summary>What Do.Maker is about: one of these times a hundred, plus which.</summary>
    public enum Make
    {
        // held and dragged
        Stage = 1, Resize, Spin, SizeBar, TurnBar, HueBar,
        // pressed
        Add = 10, Undo, Set, Pick, Up, Down, Remove, Color, Font, Bold, Words, Back, Wall, ColorA, ColorB, BackPicture, Open, Replace, Middle, Kind
    }
    public static Hot Maker(Make what, int which = 0) => new(Do.Maker, (int)what * 100 + which);

    MakerState Making => Settings.Maker;
    public MakerDesign Made_ => Making.Design;
    /// <summary>Width by height of the screen the wallpaper is for.</summary>
    public float MakerShape { get; set; } = 16 / 9f;
    /// <summary>The selected layer, or -1.</summary>
    public int MakerAt { get; private set; } = -1;
    MakerLayer? Picked_ => (uint)MakerAt < (uint)Made_.Layers.Count ? Made_.Layers[MakerAt] : null;
    public Editor MakerWords { get; } = new(false, 80);
    /// <summary>Something changed that isn't saved yet.</summary>
    public bool MakerUnsaved { get; set; }
    /// <summary>Something is being dragged.</summary>
    public bool MakerHeld => _makerDrag != null;
    /// <summary>For the test: where the wallpaper was drawn last.</summary>
    public SKRect MakerStage => _stage;

    readonly List<string> _makerUndo = [];
    int _makerChanges, _makerKind = -1;
    string? _undoFor; // what the last step back was kept for, so that a run of small changes is one step
    double _undoAt;
    SKRect _stage;
    readonly Dictionary<Make, SKRect> _makerBars = [];
    sealed record MakerDrag_(Make What, int Which, MakerLayer? Was, string Before, SKPoint From) { public bool Changed; }
    MakerDrag_? _makerDrag;
    (MakerLayer Layer, double At)? _gone; // what was just removed, while it shrinks away

    // ---- changing ----

    /// <param name="run">Changes with the same name right after each other are undone together.</param>
    void Change(MakerDesign to, string? run = null)
    {
        var before = Made_.Written();
        if (to.Written() == before) return;
        if (run == null || run != _undoFor || _time - _undoAt > 1.5) Keep(before);
        (_undoFor, _undoAt) = (run, _time);
        Set_(to);
    }

    void Keep(string before)
    {
        _makerUndo.Add(before);
        if (_makerUndo.Count > 100) _makerUndo.RemoveAt(0);
    }

    void Set_(MakerDesign to)
    {
        Making.Design = to;
        MakerUnsaved = true;
        _makerChanges++;
        _fading = true;
    }

    void ChangeChosen(Func<MakerLayer, MakerLayer> how, string? run = null)
    {
        if (Picked_ is not { } was) return;
        var layers = Made_.Layers.ToList();
        layers[MakerAt] = how(was);
        Change(Made_ with { Layers = layers }, run);
    }

    public void MakerUndo()
    {
        if (_makerUndo.Count == 0) return;
        var back = MakerDesign.Read(_makerUndo[^1]);
        _makerUndo.RemoveAt(_makerUndo.Count - 1);
        (_undoFor, _gone) = (null, null);
        Set_(back);
        Choose(Math.Min(MakerAt, back.Layers.Count - 1));
        if (Picked_ is { } l && MakerWords.Focused) { MakerWords.Text = l.Words; MakerWords.End(); }
    }

    public void Choose(int at)
    {
        if (at != MakerAt) { MakerWords.Focused = false; _undoFor = null; }
        MakerAt = at;
        if (Picked_ is { Kind: "words" } l && !MakerWords.Focused) { MakerWords.Text = l.Words; MakerWords.End(); }
        _makerChanges++;
        _fading = true;
    }

    public void MakerAdd(string kind, string file = "")
    {
        if (Made_.Layers.Count >= 30) { WindowSay("That's as many as fit", true); return; }
        var layer = MakerLayer.New(kind, file);
        // Never right on top of its twin.
        for (int i = 0; i < 8 && Made_.Layers.Any(l => Math.Abs(l.X - layer.X) < 0.005 && Math.Abs(l.Y - layer.Y) < 0.005); i++) layer = layer with { Y = Math.Min(1, layer.Y + 0.06), X = Math.Min(1, layer.X + 0.03) };
        // The light is behind what is written, and in front of pictures.
        var layers = Made_.Layers.ToList();
        int at = kind == "rays" && layers.FindIndex(l => l.Written) is >= 0 and var first ? first : layers.Count;
        layers.Insert(at, layer);
        Change(Made_ with { Layers = layers });
        MakerAt = -1;
        Choose(at);
    }

    /// <summary>A picture of their own was chosen, for a layer or as the ground.</summary>
    public void MakerPicked(string file, bool behind, bool replace = false)
    {
        _makerPictures.Remove(file);
        if (behind) Change(Made_ with { Back = "own", File = file });
        else if (replace && Picked_ is { Kind: "picture" }) ChangeChosen(l => l with { File = file });
        else MakerAdd("picture", file);
    }

    void Reorder(int from, int to)
    {
        if (from == to || (uint)from >= (uint)Made_.Layers.Count || (uint)to >= (uint)Made_.Layers.Count) return;
        var layers = Made_.Layers.ToList();
        var one = layers[from];
        layers.RemoveAt(from);
        layers.Insert(to, one);
        Change(Made_ with { Layers = layers });
        Choose(MakerAt == from ? to : MakerAt == to ? from : MakerAt);
    }

    void Drop_(int which)
    {
        if ((uint)which >= (uint)Made_.Layers.Count) return;
        var layers = Made_.Layers.ToList();
        layers.RemoveAt(which);
        var gone = Made_.Layers[which];
        Change(Made_ with { Layers = layers });
        _gone = (gone, _time);
        WindowSay(gone.Name + " removed. Ctrl+Z brings it back");
        int next = MakerAt > which || MakerAt >= layers.Count ? MakerAt - 1 : MakerAt;
        MakerAt = -1;
        Choose(next);
    }

    static readonly int[] MakerColors = [0xFFFFFF, 0x101014, 0xFFF1D0, 0xFF5F57, 0xFF9F45, 0xFFD24A, 0x4CD97B, 0x4AA8FF, 0x9B7BFF, 0xFF6FAE];

    /// <summary>Does what only changes the design. False for what needs Windows: a file to choose, or the desktop.</summary>
    bool MakerTake(Hot hot)
    {
        var (what, n) = ((Make)(hot.Which / 100), hot.Which % 100);
        switch (what)
        {
            case Make.Set or Make.BackPicture or Make.Replace: return false;
            case Make.Add when MakerLayer.Kinds[n] == "picture": return false;
            case Make.Add: MakerAdd(MakerLayer.Kinds[n]); break;
            case Make.Undo: MakerUndo(); break;
            case Make.Pick: Choose(n); break;
            case Make.Up: Reorder(n, n + 1); break;
            case Make.Down: Reorder(n, n - 1); break;
            case Make.Remove: Drop_(n); break;
            case Make.Color: ChangeChosen(l => l with { Color = MakerColors[n] }); break;
            case Make.ColorA: Change(Made_ with { ColorA = MakerColors[n] }); break;
            case Make.ColorB: Change(Made_ with { ColorB = MakerColors[n] }); break;
            case Make.Font: ChangeChosen(l => l with { Font = n }); break;
            case Make.Bold: ChangeChosen(l => l with { Bold = n == 1 }); break;
            case Make.Middle: ChangeChosen(l => l with { X = 0.5, Turn = 0 }); break;
            case Make.Words:
                if (MakerWords.Focused || Picked_ is not { Kind: "words" } words) break;
                LeaveFields();
                (MakerWords.Text, MakerWords.Focused) = (words.Words, true);
                MakerWords.End();
                _undoFor = null;
                Typed();
                break;
            case Make.Back:
                string[] backs = ["wall", "own", "gradient"];
                if (backs[n] == "own" && Made_.File == "") return false;
                Change(Made_ with { Back = backs[n] });
                break;
            case Make.Wall when n < Wallpapers.All.Length: Change(Made_ with { Back = "wall", Wall = Wallpapers.All[n].Id }); break;
            case Make.Kind: _makerKind = n; _makerChanges++; break;
            case Make.Open: GoWindow(MakerPage); break;
        }
        _fading = true;
        return true;
    }

    // ---- dragging ----

    void MakerDown(Hot hot, double x, double y)
    {
        if (hot.What != Do.Maker) return;
        var (what, n) = ((Make)(hot.Which / 100), hot.Which % 100);
        var from = new SKPoint((float)x, (float)y);
        if (what == Make.Words) { MakerTake(hot); return; }
        if (what == Make.Stage)
        {
            // What is in front is taken first. What is selected keeps the pointer where it is.
            float px = (float)x - _stage.Left, py = (float)y - _stage.Top;
            bool On(MakerLayer l) => MakerArt.On(l, px, py, _stage.Width, _stage.Height, Clock, Picture);
            int at = Picked_ is { } now && On(now) ? MakerAt : Made_.Layers.FindLastIndex(On);
            Choose(at);
        }
        if (what > Make.HueBar) return;
        if (what is Make.Stage or Make.Resize or Make.Spin && Picked_ == null) return;
        _makerDrag = new(what, n, Picked_, Made_.Written(), from);
        if (what is Make.SizeBar or Make.TurnBar or Make.HueBar) MakerDrag(x, y);
    }

    /// <summary>The pointer moved while something of the maker is held.</summary>
    public void MakerDrag(double x, double y)
    {
        if (_makerDrag is not { } d || _stage.Width <= 0) return;
        _fading = true;
        var design = Made_;
        if (d.What is Make.SizeBar or Make.TurnBar or Make.HueBar)
        {
            var key = (Make)((int)d.What * 100 + d.Which);
            if (!_makerBars.TryGetValue(key, out var bar)) return;
            double part = Math.Clamp((x - bar.Left) / bar.Width, 0, 1);
            if (d.What == Make.HueBar) Held(Hued(design, d.Which, part));
            else if (Picked_ is { } l)
                Held(With(design, d.What == Make.SizeBar ? l with { Size = SizeAt(l, part) } : l with { Turn = Snapped(part * 360 - 180) }));
            return;
        }
        if (d.Was is not { } was || Picked_ == null) return;
        var middle = new SKPoint(_stage.Left + (float)was.X * _stage.Width, _stage.Top + (float)was.Y * _stage.Height);
        switch (d.What)
        {
            case Make.Stage:
                // A click that shakes a little doesn't move anything.
                if (!d.Changed && Math.Abs(x - d.From.X) + Math.Abs(y - d.From.Y) < 3) return;
                double nx = Math.Clamp(was.X + (x - d.From.X) / _stage.Width, 0, 1), ny = Math.Clamp(was.Y + (y - d.From.Y) / _stage.Height, 0, 1);
                // It clicks into the middle.
                if (Math.Abs(nx - 0.5) < 0.012) nx = 0.5;
                if (Math.Abs(ny - 0.5) < 0.016) ny = 0.5;
                Held(With(design, was with { X = nx, Y = ny }));
                break;
            case Make.Resize:
                double first = Math.Max(8, SKPoint.Distance(d.From, middle)), now = SKPoint.Distance(new((float)x, (float)y), middle);
                Held(With(design, was with { Size = Math.Clamp(was.Size * now / first, was.Sizes.Least, was.Sizes.Most) }));
                break;
            case Make.Spin:
                double a0 = Math.Atan2(d.From.Y - middle.Y, d.From.X - middle.X), a1 = Math.Atan2(y - middle.Y, x - middle.X);
                Held(With(design, was with { Turn = Snapped(was.Turn + (a1 - a0) * 180 / Math.PI) }));
                break;
        }

        void Held(MakerDesign to)
        {
            if (to.Written() == Made_.Written()) return;
            if (!d.Changed) { Keep(d.Before); d.Changed = true; _undoFor = null; }
            Set_(to);
        }
    }

    public void MakerDrop() { if (_makerDrag == null) return; _makerDrag = null; _fading = true; _makerChanges++; }

    MakerDesign With(MakerDesign d, MakerLayer l)
    {
        var layers = d.Layers.ToList();
        layers[MakerAt] = l;
        return d with { Layers = layers };
    }

    MakerDesign Hued(MakerDesign d, int whose, double part)
    {
        var c = Look.Rainbow((int)Math.Round(part * 359));
        int color = c.Red << 16 | c.Green << 8 | c.Blue;
        if (whose == 1) return d with { ColorA = color };
        if (whose == 2) return d with { ColorB = color };
        return Picked_ is { } l ? With(d, l with { Color = color }) : d;
    }

    /// <summary>Sizes go by parts of themselves, so that the small ones can be set finely too.</summary>
    static double SizeAt(MakerLayer l, double part) => l.Sizes.Least * Math.Pow(l.Sizes.Most / l.Sizes.Least, part);
    static double PartOfSize(MakerLayer l) => Math.Clamp(Math.Log(l.Size / l.Sizes.Least) / Math.Log(l.Sizes.Most / l.Sizes.Least), 0, 1);

    static double Snapped(double turn)
    {
        turn = ((turn + 180) % 360 + 360) % 360 - 180;
        double near = Math.Round(turn / 90) * 90;
        return Math.Abs(turn - near) < 3 ? near : Math.Round(turn);
    }

    // ---- the keyboard ----

    bool MakerKey(int key, bool shift, bool ctrl)
    {
        if (_winPage != MakerPage || Seeking) return false;
        if (MakerWords.Focused)
        {
            if (key is 0x0D or 0x1B) { MakerWords.Focused = false; return true; }
            if (ctrl && key == 'Z') { MakerWords.Focused = false; MakerUndo(); return true; }
            return false;
        }
        if (WindowTyping != null) return false;
        if (ctrl && key == 'Z') { MakerUndo(); return true; }
        // Delete and Backspace remove what is selected, wherever the keyboard is on the page.
        if (key is 0x2E or 0x08 && Picked_ != null) { Drop_(MakerAt); return true; }
        if (!_byKeys || _halts.Find(h => h.Key == _halt) is not { Press.What: Do.Maker } halt) return false;
        var (what, n) = ((Make)(halt.Press.Which / 100), halt.Press.Which % 100);
        int side = key == 0x25 ? -1 : key == 0x27 ? 1 : 0, up = key == 0x26 ? -1 : key == 0x28 ? 1 : 0;
        if (what == Make.Stage)
        {
            if (key is 0x20 or 0x0D) { Choose(Made_.Layers.Count == 0 ? -1 : (MakerAt + 1) % Made_.Layers.Count); return true; }
            if (side == 0 && up == 0) return false;
            double step = shift ? 0.05 : 0.01;
            ChangeChosen(l => l with { X = Math.Clamp(l.X + side * step, 0, 1), Y = Math.Clamp(l.Y + up * step, 0, 1) }, "keys move");
            return true;
        }
        if (side == 0) return false;
        if (what == Make.SizeBar) { ChangeChosen(l => l with { Size = SizeAt(l, Math.Clamp(PartOfSize(l) + side * 0.04, 0, 1)) }, "keys size"); return true; }
        if (what == Make.TurnBar) { ChangeChosen(l => l with { Turn = Math.Clamp(l.Turn + side * 5, -180, 180) }, "keys turn"); return true; }
        if (what == Make.HueBar)
        {
            int now = n == 1 ? Made_.ColorA : n == 2 ? Made_.ColorB : Picked_?.Color ?? 0;
            Change(Hued(Made_, n, Math.Clamp(HueOf(now) + side * 10, 0, 359) / 359.0), "keys hue " + n);
            return true;
        }
        return false;
    }

    /// <summary>What was typed goes onto the wallpaper.</summary>
    void StepMaker()
    {
        if (MakerWords.Focused && _winPage != MakerPage) MakerWords.Focused = false;
        if (MakerWords.Focused && Picked_ is { Kind: "words" } l && l.Words != MakerWords.Text) ChangeChosen(x => x with { Words = MakerWords.Text }, "words " + MakerAt);
    }

    int MakerLooks() => _winPage == MakerPage ? HashCode.Combine(_makerChanges, MakerAt, MakerShape, MakerWords.Text, MakerWords.Caret, Hanging) : 0;

    // ---- pictures ----

    readonly Dictionary<string, SKImage?> _makerPictures = [];
    (string Key, SKImage? Picture) _makerBack;

    SKImage? Picture(string file)
    {
        if (_makerPictures.TryGetValue(file, out var there)) return there;
        if (_makerPictures.Count > 40) _makerPictures.Clear();
        return _makerPictures[file] = MakerArt.Load(file, 1200);
    }

    SKImage? BackSmall()
    {
        var d = Made_;
        var key = d.Back == "own" ? "own " + d.File : d.Back == "wall" ? d.Wall : "";
        if (_makerBack.Key == key) return _makerBack.Picture;
        SKImage? made = null;
        try
        {
            if (d.Back == "own") made = MakerArt.Load(d.File, 1400);
            else if (d.Back == "wall" && Wallpapers.Find(d.Wall) is >= 0 and var i) made = Wallpapers.Preview(i, 960, 600);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        _makerBack = (key, made);
        return made;
    }

    // ---- the page ----

    void MakerBlocks(List<Block> all)
    {
        if (Seeking)
        {
            all.Add(new("", [Link("maker open", "Wallpaper maker", "Time, words, pictures and light rays", "Open", Maker(Make.Open))]));
            return;
        }
        if (MakerAt >= Made_.Layers.Count) Choose(Made_.Layers.Count - 1);
        var shape = Math.Clamp(MakerShape, 1f, 3.6f);
        float high = Math.Min(336, 660 / shape);
        all.Add(new("", [new("maker stage", "Wallpaper", "", high + 14, (g, at, a) => DrawStage(g, at, a, high, high * shape))], false));
        all.Add(new("", [new("maker tools", "Add", "", 100, DrawTools)]));
        if (Picked_ is { } l)
        {
            var rows = new List<Entry>();
            if (l.Kind == "words") rows.Add(new("maker words", "Words", "", 50, DrawWordsField));
            rows.Add(new("maker size", "Size", "", 46, (g, at, a) => DrawBar(g, at, a, "Size", Make.SizeBar, PartOfSize(l), $"{l.Size * 100:0}%")));
            rows.Add(new("maker turn", "Turn", "", 46, (g, at, a) => DrawBar(g, at, a, "Turn", Make.TurnBar, (l.Turn + 180) / 360, $"{l.Turn:0}\u00B0")));
            if (l.Written)
            {
                rows.Add(new("maker font", "Font", "", 118, DrawFonts));
                rows.Add(new("maker bold", "Weight", "", 46, (g, at, a) => DrawChoice(g, at, a, "Weight", "maker bold", ["Regular", "Bold"], l.Bold ? 1 : 0, Make.Bold)));
            }
            if (l.Kind != "picture") rows.Add(new("maker color", "Color", "", 86, (g, at, a) => DrawColors(g, at, a, "Color", Make.Color, 0, l.Color)));
            else rows.Add(Link("maker replace", "Picture", System.IO.Path.GetFileName(l.File), "Change", Maker(Make.Replace)));
            rows.Add(Link("maker middle", "Straight in the middle", "", "Center", Maker(Make.Middle)));
            all.Add(new(l.Name, rows));
        }
        var layers = new List<Entry>();
        // The one in front comes first.
        for (int i = Made_.Layers.Count - 1; i >= 0; i--)
        {
            int which = i;
            layers.Add(new("maker layer " + i, "Layer", "", 46, (g, at, a) => DrawLayerRow(g, at, a, which)));
        }
        if (layers.Count > 0) all.Add(new("Layers", layers));
        var back = new List<Entry> { new("maker back", "Background", "", 50, (g, at, a) => DrawChoice(g, at, a, "Behind everything", "maker back", ["Wallpaper", "Your picture", "Two colors"], Made_.Back == "own" ? 1 : Made_.Back == "gradient" ? 2 : 0, Make.Back)) };
        if (Made_.Back == "own") back.Add(Link("maker backpic", "Your picture", System.IO.Path.GetFileName(Made_.File), "Change", Maker(Make.BackPicture)));
        if (Made_.Back == "gradient")
        {
            back.Add(new("maker first", "First color", "", 86, (g, at, a) => DrawColors(g, at, a, "First color", Make.ColorA, 1, Made_.ColorA)));
            back.Add(new("maker second", "Second color", "", 86, (g, at, a) => DrawColors(g, at, a, "Second color", Make.ColorB, 2, Made_.ColorB)));
        }
        if (Made_.Back == "wall" && Wallpapers.Kinds.Length > 0)
        {
            int kind = MakerKind;
            int rows = (Wallpapers.Of(kind).Length + 4) / 5;
            back.Add(new("maker walls", "Wallpapers", "", 48 + rows * 82 + 6, DrawWalls_));
        }
        all.Add(new("Background", back));
    }

    int MakerKind => _makerKind >= 0 ? _makerKind : Wallpapers.Find(Made_.Wall) is >= 0 and var i ? Wallpapers.All[i].Kind : 0;

    void DrawStage(SKCanvas g, SKRect at, double a, float high, float wide)
    {
        var stage = SKRect.Create(at.MidX - wide / 2, at.Top + 2, wide, high);
        _stage = stage;
        var back = BackSmall();
        using var round = new SKRoundRect(stage, 14);
        g.Save();
        g.ClipRoundRect(round, SKClipOperation.Intersect, true);
        using (var seen = Ink(White, a))
        {
            if (a < 0.995) g.SaveLayer(stage, seen); else g.Save();
            g.Translate(stage.Left, stage.Top);
            MakerArt.Draw(g, Made_, stage.Width, stage.Height, Clock, back, Picture);
            if (_gone is var (was, since))
            {
                double p = (_time - since) / 0.26;
                if (p >= 1) _gone = null;
                else
                {
                    float x = (float)was.X * stage.Width, y = (float)was.Y * stage.Height, small = Calm ? 1 : (float)(1 - 0.45 * p * p);
                    using var fading = Ink(White, 1 - p);
                    g.SaveLayer(fading);
                    g.Scale(small, small, x, y);
                    MakerArt.Alone(g, was, stage.Width, stage.Height, Clock, Picture);
                    g.Restore();
                }
                _fading = true;
            }
            g.Restore();
        }
        g.Restore();
        using (var rim = Line(White, a * 0.14, 1)) g.DrawRoundRect(round, rim);
        Spot(stage, Do.Maker, Maker(Make.Stage).Which);
        Stopping("maker stage", stage, Maker(Make.Stage), 14);
        // Lines that show it sits in the middle, while it's dragged.
        if (_makerDrag is { What: Make.Stage, Changed: true } && Picked_ is { } moved)
        {
            using var guide = Line(White, a * 0.6, 1);
            if (moved.X == 0.5) g.DrawLine(stage.MidX, stage.Top, stage.MidX, stage.Bottom, guide);
            if (moved.Y == 0.5) g.DrawLine(stage.Left, stage.MidY, stage.Right, stage.MidY, guide);
        }
        double shown = Seen("maker frame", Picked_ != null) * a;
        if (Picked_ is not { } l || shown < 0.01) return;
        var box = MakerArt.Box(l, stage.Width, stage.Height, Clock, Picture);
        var middle = new SKPoint(stage.Left + (float)l.X * stage.Width, stage.Top + (float)l.Y * stage.Height);
        float hw = box.Width / 2 + 3, hh = box.Height / 2 + 3;
        SKPoint Around(float x, float y) { var p = MakerArt.Turned(x, y, l.Turn); return new(middle.X + p.X, middle.Y + p.Y); }
        g.Save();
        g.ClipRect(SKRect.Inflate(stage, 12, 8));
        g.Save();
        g.Translate(middle.X, middle.Y);
        g.RotateDegrees((float)l.Turn);
        var frame = SKRect.Create(-hw, -hh, 2 * hw, 2 * hh);
        using (var dark = Line(SKColors.Black, shown * 0.35, 3)) g.DrawRoundRect(frame, 5, 5, dark);
        using (var light = Line(White, shown * 0.95, 1.4f)) g.DrawRoundRect(frame, 5, 5, light);
        g.Restore();
        // The handles stay where they can be taken hold of, also when the layer reaches beyond the wallpaper.
        SKPoint Within(SKPoint p) => new(Math.Clamp(p.X, stage.Left + 9, stage.Right - 9), Math.Clamp(p.Y, stage.Top + 9, stage.Bottom - 9));
        SKPoint corner = Within(Around(hw, hh)), top = Within(Around(0, -hh)), spin = Within(Around(0, -hh - 22));
        if (SKPoint.Distance(spin, top) < 16) spin = Within(Around(0, hh + 22));
        using (var stem = Line(White, shown * 0.8, 1.2f)) g.DrawLine(Math.Abs(SKPoint.Distance(spin, top) - 22) < 4 ? top : spin, spin, stem);
        Handle(spin, Make.Spin, "repeat");
        Handle(corner, Make.Resize, null);
        g.Restore();

        void Handle(SKPoint p, Make what, string? icon)
        {
            var hot = Maker(what);
            float r = 7 + 1.5f * (float)Hover(Do.Maker, hot.Which);
            using (var shade = Ink(SKColors.Black, shown * 0.35)) g.DrawCircle(p.X, p.Y + 1, r + 0.8f, shade);
            using (var dot = Ink(White, shown)) g.DrawCircle(p, r, dot);
            if (icon != null) Icon(g, icon, p.X, p.Y, r * 1.6f, SKColors.Black, shown);
            Spot(SKRect.Create(p.X - 11, p.Y - 11, 22, 22), Do.Maker, hot.Which);
        }
    }

    void DrawTools(SKCanvas g, SKRect at, double a)
    {
        float x = at.Left + WinIn, y = at.Top + 14;
        for (int i = 0; i < MakerLayer.Kinds.Length; i++)
        {
            var name = "+ " + MakerLayer.Names[i];
            float w = Text.Width(name, 13, Semi) + 28;
            Knob(g, SKRect.Create(x, y, w, 30), name, a, Maker(Make.Add, i));
            x += w + 8;
        }
        y += 44;
        float right = at.Right - WinIn;
        bool busy = Hanging >= 0;
        var set = busy ? "Setting\u2026" : "Set as wallpaper";
        float sw = Text.Width("Set as wallpaper", 13, Semi) + 40;
        Knob(g, SKRect.Create(right - sw, y, sw, 30), set, a, Maker(Make.Set), true);
        right -= sw + 8;
        float uw = 72;
        double can = Seen("maker undo", _makerUndo.Count > 0);
        Knob(g, SKRect.Create(right - uw, y, uw, 30), "Undo", a * Lerp(0.4, 1, can), Maker(Make.Undo));
        right -= uw + 8;
        if (Settings.WallBefore != "")
        {
            float pw = Text.Width("Put old one back", 13, Semi) + 28;
            Knob(g, SKRect.Create(right - pw, y, pw, 30), "Put old one back", a, new(Do.OldWall));
            right -= pw + 8;
        }
        var note = Made_.Ticks ? "The time stays current while FaceNotch runs" : "Drag things to move them";
        Write(g, note, at.Left + WinIn, y + 19.5f, 11.5f, a * 0.62, room: right - at.Left - WinIn);
    }

    void DrawWordsField(SKCanvas g, SKRect at, double a)
    {
        Write(g, "Words", at.Left + WinIn, at.MidY + 5, 14, a, Mid);
        var box = new SKRect(at.Right - WinIn - 420, at.MidY - 15, at.Right - WinIn, at.MidY + 15);
        var words = MakerWords.Focused ? MakerWords.Text : Picked_?.Words ?? "";
        Field(g, box, MakerWords, words, "Type something", a, Maker(Make.Words), 0);
    }

    void DrawBar(SKCanvas g, SKRect at, double a, string name, Make what, double part, string value)
    {
        Write(g, name, at.Left + WinIn, at.MidY + 5, 14, a, Mid);
        float right = at.Right - WinIn;
        var hot = Maker(what);
        var bar = SKRect.Create(right - 56 - 420, at.MidY - 2.5f, 420, 5);
        _makerBars[(Make)hot.Which] = bar;
        float x = Lerp(bar.Left, bar.Right, part);
        using (var rail = Ink(White, a * 0.15)) g.DrawRoundRect(bar, 2.5f, 2.5f, rail);
        using (var full = Ink(White, a)) g.DrawRoundRect(new SKRect(bar.Left, bar.Top, Math.Max(x, bar.Left + 5), bar.Bottom), 2.5f, 2.5f, full);
        Write(g, value, right - Text.Width(value, 12.5f, Semi), at.MidY + 4.4f, 12.5f, a * 0.62, Semi);
        KnobAt(g, x, at.MidY, a, hot, null);
        Spot(new SKRect(bar.Left - 13, at.MidY - 17, bar.Right + 13, at.MidY + 17), Do.Maker, hot.Which);
        Stopping("maker bar " + hot.Which, new SKRect(bar.Left - 12, at.MidY - 14, bar.Right + 12, at.MidY + 14), hot, 14);
    }

    void KnobAt(SKCanvas g, float x, float y, double a, Hot hot, SKColor? dot)
    {
        float r = 10.5f + 0.8f * (float)Hover(Do.Maker, hot.Which);
        using (var shade = Ink(SKColors.Black, a * 0.35)) g.DrawCircle(x, y + 1, r + 0.4f, shade);
        using (var knob = Ink(White, a)) g.DrawCircle(x, y, r, knob);
        if (dot is { } c) using (var ink = Ink(c, a)) g.DrawCircle(x, y, r - 3, ink);
    }

    void DrawFonts(SKCanvas g, SKRect at, double a)
    {
        Write(g, "Font", at.Left + WinIn, at.Top + 24, 14, a, Mid);
        int now = Picked_?.Font ?? 0;
        float wide = (at.Width - 2 * WinIn - 4 * 8) / 5;
        for (int i = 0; i < Text.Families.Length; i++)
        {
            var chip = SKRect.Create(at.Left + WinIn + i % 5 * (wide + 8), at.Top + 38 + i / 5 * 36, wide, 29);
            var hot = Maker(Make.Font, i);
            double on = Seen("maker font " + i, now == i, 16), hover = Hover(Do.Maker, hot.Which);
            Push(g, chip, Do.Maker, hot.Which);
            using (var back = Ink(White, a * Lerp(0.06 + 0.05 * hover, 0.25, on))) g.DrawRoundRect(chip, 14.5f, 14.5f, back);
            var name = Text.Families[i];
            float w = Math.Min(Text.Width(name, 13, Semi, i), wide - 16);
            Write(g, name, chip.MidX - w / 2, chip.MidY + 4.6f, 13, a * Lerp(0.75 + 0.25 * hover, 1, on), Semi, wide - 14, family: i);
            g.Restore();
            Spot(chip, Do.Maker, hot.Which);
            Stopping("maker font " + i, chip, hot, 14.5f);
        }
    }

    void DrawChoice(SKCanvas g, SKRect at, double a, string name, string key, string[] all, int now, Make what)
    {
        Write(g, name, at.Left + WinIn, at.MidY + 5, 14, a, Mid);
        var spots = new SKRect[all.Length];
        float right = at.Right - WinIn, x = right - 3;
        for (int c = all.Length - 1; c >= 0; c--) { float w = ChoiceWide(all[c]); x -= w; spots[c] = SKRect.Create(x, at.MidY - 13, w, 26); }
        using (var rail = Ink(White, a * 0.08)) g.DrawRoundRect(new SKRect(x - 3, at.MidY - 16, right, at.MidY + 16), 16, 16, rail);
        var pill = Spring(key, now, Pilled);
        double place = pill.X;
        Capsule(g, spots, pill, a, 0.19);
        for (int c = 0; c < all.Length; c++)
        {
            var hot = Maker(what, c);
            PushSmall(g, spots[c].MidX, at.MidY, Do.Maker, hot.Which);
            Write(g, all[c], spots[c].Left + 15, at.MidY + 4.4f, 12.5f, a * Lerp(0.69 + 0.2 * Hover(Do.Maker, hot.Which), 1, Upon(place, c)), Semi);
            g.Restore();
            Spot(spots[c], Do.Maker, hot.Which);
            Stopping(key + " " + c, spots[c], hot, 13);
        }
    }

    void DrawColors(SKCanvas g, SKRect at, double a, string name, Make what, int whose, int now)
    {
        Write(g, name, at.Left + WinIn, at.Top + 27, 14, a, Mid);
        const float pitch = 35;
        float first = at.Right - WinIn - 12 - (MakerColors.Length - 1) * pitch, cy = at.Top + 23;
        for (int c = 0; c < MakerColors.Length; c++)
        {
            var hot = Maker(what, c);
            float cx = first + c * pitch, r = Lerp(11.5, 12.5, Hover(Do.Maker, hot.Which));
            var colour = MakerArt.Colour(MakerColors[c]);
            using (var dot = Ink(colour, a)) g.DrawCircle(cx, cy, r, dot);
            using (var edge = Line(White, a * 0.25, 1)) g.DrawCircle(cx, cy, r, edge);
            double on = Seen($"maker color {whose} {c}", now == MakerColors[c], 16);
            if (on > 0.01) using (var ring = Line(White, a * on, 2)) g.DrawCircle(cx, cy, 15.5f, ring);
            Spot(SKRect.Create(cx - pitch / 2, cy - 17, pitch, 34), Do.Maker, hot.Which);
            Stopping($"maker color {whose} {c}", SKRect.Create(cx - 15, cy - 15, 30, 30), hot, 15);
        }
        // Any other color.
        var bar = new SKRect(at.Left + WinIn + 12, at.Top + 57, at.Right - WinIn - 12, at.Top + 62);
        var hue = Maker(Make.HueBar, whose);
        _makerBars[(Make)hue.Which] = bar;
        using (var all = Ink(White, a)) { all.Shader = SKShader.CreateLinearGradient(new(bar.Left, 0), new(bar.Right, 0), Hues, SKShaderTileMode.Clamp); g.DrawRoundRect(SKRect.Inflate(bar, 0, 1), 3.5f, 3.5f, all); }
        KnobAt(g, Lerp(bar.Left, bar.Right, HueOf(now) / 359.0), bar.MidY, a, hue, MakerArt.Colour(now));
        Spot(new SKRect(bar.Left - 13, bar.MidY - 13, bar.Right + 13, bar.MidY + 17), Do.Maker, hue.Which);
        Stopping("maker hue " + whose, SKRect.Inflate(bar, 12, 11), hue, 14);
    }

    void DrawLayerRow(SKCanvas g, SKRect at, double a, int i)
    {
        if ((uint)i >= (uint)Made_.Layers.Count) return;
        var l = Made_.Layers[i];
        var pick = Maker(Make.Pick, i);
        double on = Seen("maker row " + i, MakerAt == i, 16), hover = Hover(Do.Maker, pick.Which);
        var row = SKRect.Create(at.Left + 6, at.Top + 4, at.Width - 12, at.Height - 8);
        using (var back = Ink(White, a * Lerp(0.05 * hover, 0.13, on))) g.DrawRoundRect(row, 12, 12, back);
        var icon = l.Kind switch { "time" => "timer", "date" => "calendar", "words" => "words", "picture" => "photo", _ => "sun" };
        Icon(g, icon, at.Left + WinIn + 9, at.MidY, 17, White, a);
        var name = l.Kind switch { "words" when l.Words != "" => l.Words, "picture" => System.IO.Path.GetFileName(l.File), _ => l.Name };
        Write(g, name, at.Left + WinIn + 30, at.MidY + 4.8f, 13.5f, a, Mid, at.Width - 190);
        Spot(row, Do.Maker, pick.Which);
        Stopping("maker row " + i, row, pick, 12);
        float x = at.Right - WinIn - 11;
        Small(Maker(Make.Remove, i), "x", 0, true);
        Small(Maker(Make.Down, i), "down", 0, i > 0);
        Small(Maker(Make.Up, i), "down", 180, i < Made_.Layers.Count - 1);

        void Small(Hot hot, string sign, float turned, bool can)
        {
            double over = Hover(Do.Maker, hot.Which);
            PushSmall(g, x, at.MidY, Do.Maker, hot.Which);
            using (var back = Ink(White, a * (0.08 + 0.1 * over) * (can ? 1 : 0.4))) g.DrawCircle(x, at.MidY, 13, back);
            g.Save();
            g.RotateDegrees(turned, x, at.MidY);
            Icon(g, sign, x, at.MidY, 14, White, a * (can ? 0.75 + 0.25 * over : 0.25));
            g.Restore();
            g.Restore();
            if (can)
            {
                Spot(SKRect.Create(x - 15, at.MidY - 15, 30, 30), Do.Maker, hot.Which);
                Stopping("maker small " + hot.Which, SKRect.Create(x - 13, at.MidY - 13, 26, 26), hot, 13);
            }
            x -= 34;
        }
    }

    void DrawWalls_(SKCanvas g, SKRect at, double a)
    {
        int kind = MakerKind;
        float x = at.Left + WinIn;
        for (int k = 0; k < Wallpapers.Kinds.Length; k++)
        {
            var name = Wallpapers.Kinds[k];
            float w = ChoiceWide(name);
            var chip = SKRect.Create(x, at.Top + 12, w, 27);
            var hot = Maker(Make.Kind, k);
            double on = Seen("maker kind " + k, kind == k, 16), hover = Hover(Do.Maker, hot.Which);
            Push(g, chip, Do.Maker, hot.Which);
            using (var back = Ink(White, a * Lerp(0.06 + 0.05 * hover, 0.25, on))) g.DrawRoundRect(chip, 13.5f, 13.5f, back);
            Write(g, name, chip.Left + 15, chip.MidY + 4.4f, 12.5f, a * Lerp(0.75 + 0.25 * hover, 1, on), Semi);
            g.Restore();
            Spot(chip, Do.Maker, hot.Which);
            Stopping("maker kind " + k, chip, hot, 13.5f);
            x += w + 6;
        }
        var all = Wallpapers.Of(kind);
        const float gap = 10;
        float wide = (at.Width - 2 * WinIn - 4 * gap) / 5;
        for (int n = 0; n < all.Length; n++)
        {
            int i = all[n];
            var box = SKRect.Create(at.Left + WinIn + n % 5 * (wide + gap), at.Top + 50 + n / 5 * 82, wide, 72);
            var hot = Maker(Make.Wall, i);
            double on = Seen("maker wall " + i, Made_.Back == "wall" && Made_.Wall == Wallpapers.All[i].Id, 16);
            Push(g, box, Do.Maker, hot.Which);
            Pasted(g, Small(i), box, 11, a, Hover(Do.Maker, hot.Which));
            Chosen_(g, box, 11, a * on);
            g.Restore();
            Spot(box, Do.Maker, hot.Which);
            Stopping("maker wall " + i, box, hot, 11);
        }
    }
}
