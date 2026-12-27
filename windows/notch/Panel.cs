using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Controls, in three: Main, Tools and System, with one switch at the top. What is on the first two, everyone can put together their own way.</summary>
public sealed partial class NotchView
{
    /// <summary>From 0 to 1, or null when no screen lets it be set.</summary>
    public double? Brightness { get; set; }
    /// <summary>Whether these are on. Null when the PC doesn't have them.</summary>
    public bool? Wifi { get; set; }
    public bool? BluetoothOn { get; set; }
    /// <summary>The network it's on.</summary>
    public string Network { get; set; } = "";
    /// <summary>The networks in reach, or null while they are looked for.</summary>
    public IReadOnlyList<Net>? Networks { get; set; }
    /// <summary>What the first tile lists: nothing, 1 the networks, 2 the devices.</summary>
    public int Listing { get; set { if (value > 0) (_listed, ControlsPart) = (value, 0); field = value; } }
    int _listed = 1;
    /// <summary>The page is being put together.</summary>
    public bool Arranging { get; set; }
    static readonly string[] ControlNames = ["Main", "Tools", "System"];
    /// <summary>Which of the three Controls shows.</summary>
    public int ControlsPart
    {
        get;
        set
        {
            field = Math.Clamp(value, 0, ControlNames.Length - 1);
            if (field != 0) (Listing, AppsOpen) = (0, false);
            if (field == 2) Arranging = false;
        }
    }
    Spring _controlsAt;
    /// <summary>Where the blocks of a part begin, below the switch.</summary>
    static float BlocksTop => PageTop + (float)Below;
    /// <summary>Windows' power mode: 0 saves, 1 balanced, 2 fastest. Below zero when the PC has none.</summary>
    public int PowerMode { get; set; } = -1;
    /// <summary>Performance mode: the fastest power mode, no sleep, and the wallpaper holds still, until it's switched off.</summary>
    public bool Boost { get; set; }
    static readonly string[] PowerNames = ["Efficiency", "Balanced", "Performance"];
    const float PowerH = 74, BoostH = 54;

    double _bright = 0.5, _brightShown, _wifi, _blue;
    const float LevelH = 44, KeyH = 66, TileH = 42, TileGap = 8, PcRow = 24;
    const int KeysAcross = 4;
    /// <summary>How far a level has to be dragged from nothing to all of it.</summary>
    public const double LevelWide = R - L;
    static readonly SKColor[] BlueLit = [new(90, 168, 255), new(42, 109, 245)], RubyLit = [new(255, 112, 104), new(236, 48, 62)];

    // ---- what is on it ----

    static readonly string[] AllBlocks = ["levels", "keys"], UsualBlocks = ["levels", "keys"];
    static readonly string[] AllKeys = ["mic", "shot", "tape", "awake", "lock", "dark", "words", "color", "mirror", "sound", "timer", "desktop", "wifi", "bluetooth", "focus"], UsualKeys = ["wifi", "bluetooth", "focus", "mic", "dark", "awake", "lock", "sound", "shot", "tape", "words", "color", "mirror"];
    /// <summary>The buttons that are on Tools. The others are on Main.</summary>
    static bool IsTool(string k) => k is "shot" or "tape" or "words" or "color" or "mirror" or "desktop" or "timer";
    static string BlockName(string b) => b == "levels" ? "Brightness and volume" : "Buttons";
    public List<string> Blocks => [.. (Settings.Blocks ?? [.. UsualBlocks]).Where(AllBlocks.Contains)];
    /// <summary>The buttons of the part that shows.</summary>
    public List<string> Keys => ControlsPart == 2 ? [] : [.. (Settings.Keys ?? [.. UsualKeys]).Where(k => AllKeys.Contains(k) && KeyThere(k) && IsTool(k) == (ControlsPart == 1))];
    bool KeyThere(string k) => k switch { "wifi" => Wifi != null, "bluetooth" => BluetoothOn != null, "focus" or "timer" => Settings.Timer, "tape" => CanTape, _ => true };

    (string Icon, string Name, Hot Hot, double On, SKColor[] Hues) KeyOf(string k) => k switch
    {
        "mic" => (MicMuted ? "micoff" : "mic", MicMuted ? "Mic is off" : "Mute mic", new(Do.MuteMic), _micOff, BlueLit),
        "shot" => ("shot", "Screenshot", new(Do.Screenshot), 0, BlueLit),
        "tape" => ("record", TapeName == "Record screen" ? "Record" : TapeName, new(Do.Tape), _tape, RubyLit),
        "awake" => ("cup", "Awake", new(Do.Awake), _awake, BlueLit),
        "lock" => ("lock", "Lock", new(Do.Lock), 0, BlueLit),
        "dark" => (Dark ? "sun" : "moon", Dark ? "Light mode" : "Dark mode", new(Do.Dark), 0, BlueLit),
        "words" => ("grab", "Copy text", new(Do.Words), 0, BlueLit),
        "color" => ("drop", "Pick color", new(Do.Color), 0, BlueLit),
        "mirror" => ("person", "Mirror", new(Do.Mirror), 0, BlueLit),
        "sound" => ("quick", "App sound", new(Do.Mixer), 0, BlueLit),
        "wifi" => ("wifi", "Wi-Fi", new(Do.Wifi), _wifi, BlueLit),
        "bluetooth" => ("bluetooth", "Bluetooth", new(Do.Bluetooth), _blue, BlueLit),
        "focus" => ("moon", "Focus", new(Do.Focus), Seen("focus", Quiet), BlueLit),
        "timer" => ("timer", "Timer", new(Do.Page, (int)Page.Timer), 0, BlueLit),
        _ => ("screen", "Desktop", new(Do.Desktop), 0, BlueLit)
    };

    /// <summary>The blocks from top to bottom, with how high each is.</summary>
    List<(string[] Names, float Tall)> Rows_
    {
        get
        {
            var all = new List<(string[], float)>();
            float KeysHigh(int count) => (count + KeysAcross - 1) / KeysAcross * (KeyH + Gap) - Gap;
            if (ControlsPart == 1)
            {
                if (Keys.Count > 0) all.Add((["keys"], KeysHigh(Keys.Count)));
                return all;
            }
            if (ControlsPart == 2)
            {
                if (PowerMode >= 0) all.Add((["power"], PowerH));
                all.Add((["boost"], BoostH));
                all.Add((["pc"], Meters.Count * PcRow + 24));
                return all;
            }
            foreach (var b in Blocks)
            {
                if (b == "levels") all.Add(([b], Brightness != null ? 2 * LevelH + Gap : LevelH));
                else if (Keys.Count > 0) all.Add(([b], KeysHigh(Keys.Count)));
            }
            if (DiscordRow) all.Add((["call"], TileH + 2));
            if (InUse != default) all.Add((["use"], 16));
            return all;
        }
    }

    double RowsHigh => Math.Max(0, Rows_.Sum(r => r.Tall + Gap) - Gap);
    double PanelHeight => Math.Max(BlocksTop + RowsHigh + (Arranging ? 16 + AddRows * 36 : 0) + 26, GrownOn ? PageTop + GrownLeast + 20 : 0);
    List<string> Spare => [.. ControlsPart == 0 ? AllBlocks.Except(Blocks) : [], .. AllKeys.Where(k => KeyThere(k) && IsTool(k) == (ControlsPart == 1) && !Keys.Contains(k) && ControlsPart != 2)];
    int AddRows => Spare.Count == 0 ? 0 : SpareAt().Max(s => s.Row) + 1;

    void StepControls(double dt)
    {
        _bright = Fade(_bright, Brightness ?? _bright, dt, 22);
        _brightShown = _open < 0.02 ? Brightness != null ? 1 : 0 : Fade(_brightShown, Brightness != null ? 1 : 0, dt, 12);
        _wifi = Fade(_wifi, Wifi == true ? 1 : 0, dt, 14);
        _blue = Fade(_blue, BluetoothOn == true ? 1 : 0, dt, 14);
        if (!Open || Page != Page.Quick) (Arranging, Listing, AppsOpen, _drag) = (false, 0, false, "");
        if (Calm || _open < 0.02 || _page[(int)Page.Quick] < 0.02) _controlsAt = new(ControlsPart); else { _controlsAt.Step(ControlsPart, dt, Pilled.K, Pilled.C, 0.002); _fading |= !_controlsAt.Still(ControlsPart); }
    }

    void Panel(SKCanvas g, double whole)
    {
        double a = whole * Around;
        int from = _hot.Count;
        // The switch of the three. A tile that has grown covers it.
        if (a > 0.01) Switcher(g, ControlNames, _controlsAt, Do.Part, a);
        foreach (var p in _blockRail.Drawn.ToArray())
        {
            var box = SKRect.Create((float)p.X.X, (float)p.Y.X, (float)p.W.X, (float)p.Thing);
            Arrive(g, Page.Quick, p.Place, k => InPlace(g, p, box, 22, a * k, seen => BlockTile(g, (string)p.Key, box, seen, p.Gone)));
        }
        float y = (float)PanelHeight - 26 - (Arranging ? 16 + AddRows * 36 : 0);
        double edits = Seen("arranging", Arranging);
        if (Arranging) Spares(g, y + 16, a * edits);
        // At the very end, and only as loud as it needs to be.
        float end = (float)Ease("panel end", PanelHeight) - 10;
        // The third part is as it is, with nothing to move.
        if (ControlsPart == 2) { if (GrownOn) _hot.RemoveRange(from, _hot.Count - from); GrownTile(g, whole); return; }
        UndoButton(g, Page.Quick, SKRect.Create(R - UndoW, end - 17, UndoW, 26), a);
        string word = Arranging ? "Done" : "Edit";
        float half = Text.Width(word, 11.5f, Semi) / 2;
        PushSmall(g, 0, end - 4, Do.Arrange);
        Turn(g, "arrange", word, a, new SKRect(-40, end - 16, 40, end + 6), (text, k) => Text.Draw(g, text, -Text.Width(text, 11.5f, Semi) / 2, end, 11.5f, White, k * Lerp(Arranging ? 0.9 : 0.5, 1, Hover(Do.Arrange)), Semi));
        g.Restore();
        Spot(new SKRect(-half - 16, end - 16, half + 16, end + 9), Do.Arrange);
        if (GrownOn) _hot.RemoveRange(from, _hot.Count - from);
        GrownTile(g, whole);
    }

    void BlockTile(SKCanvas g, string name, SKRect box, double k, bool gone)
    {
        if (name == "levels") Levels(g, box, k);
        else if (name == "keys") KeyRows(g, box.Top, k);
        else if (name == "pc") Pc(g, box, k);
        else if (name == "power") PowerRow(g, box, k);
        else if (name == "boost") BoostRow(g, box, k);
        else if (name == "call") VoiceRow(g, box.Top, k);
        else InUseLine(g, box.Top, k);
        if (AllBlocks.Contains(name) && name != "keys") TakeOut(g, name, box, k);
    }

    // ---- lit from within ----

    /// <summary>A light that is on: from light to deep, from the upper left.</summary>
    void Lit(SKCanvas g, SKRect at, float round, SKColor[] hues, double a)
    {
        if (a < 0.01) return;
        // Whoever chose a colour of their own gets it here too.
        if (hues == BlueLit && Settings.Accent != 0) { var own = Accent; hues = [Mix(own, White, 0.22), Mix(own, SKColors.Black, 0.14)]; }
        using var ink = new SKPaint { IsAntialias = true };
        ink.Shader = Strand.Over(at, new(at.MidX - at.Width * 0.17f, at.Top), new(at.MidX + at.Width * 0.17f, at.Bottom), [hues[0].WithAlpha((byte)(255 * a)), hues[1].WithAlpha((byte)(255 * a))]);
        g.DrawRoundRect(at, round, round, ink);
    }

    // ---- connections ----

    /// <summary>Focus runs on the timer: no pop-ups until it's up.</summary>
    string FocusWords => Quiet ? "Until " + Times.Digits(Clock + Timer.Left(Clock.ToUniversalTime())) : "Off";

    /// <summary>What a connection's tile says while the pointer is on it, and where its corner leads.</summary>
    (string More, Hot List)? LinkOf(string k) => k switch
    {
        "wifi" => (Wifi != true ? "Off" : Network != "" ? Network : "Not connected", new(Do.Links, 1)),
        "bluetooth" => (BluetoothOn != true ? "Off" : Gadgets.Count > 1 ? Gadgets.Count + " devices" : Gadgets.Count == 1 ? Gadgets[0].Name + (Gadgets[0].Battery is { } full ? $", {full}%" : "") : "On", new(Do.Links, 2)),
        "focus" => (FocusWords, new(Do.Page, (int)Page.Timer)),
        _ => null
    };

    string Listed_ => _listed == 1 ? "wifi" : "bluetooth";

    /// <summary>All networks, or all devices.</summary>
    void Listed(SKCanvas g, SKRect at, double a)
    {
        if (a < 0.01) return;
        bool nets = _listed == 1;
        float x = at.Left + 18, top = at.Top;
        string empty = nets ? Networks == null ? "Looking for networks" : "Windows shows the list" : "Nothing connected";
        int count = nets ? Networks?.Count ?? 0 : Gadgets.Count;
        if (count == 0) { Text.Draw(g, empty, x, Base(top + 6, 17, 12.5f), 12.5f, White, a * 0.62, room: at.Width - 26); return; }
        const float row = 34;
        for (int i = 0; i < Math.Min(count, (int)((at.Height - 6) / row)); i++)
        {
            float cy = top + i * row + row / 2;
            var box = SKRect.Create(at.Left + 8, top + i * row, at.Width - 16, row);
            if (nets)
            {
                var n = Networks![i];
                bool on = n.Name == Network;
                Push(g, box, Do.Network, i);
                using (var back = Ink(White, a * 0.09 * Hover(Do.Network, i))) g.DrawRoundRect(box, 10, 10, back);
                Icon(g, "wifi", x + 7, cy - 1, 14, White, a * (0.45 + 0.55 * n.Bars / 4.0));
                Text.Draw(g, n.Name, x + 22, cy + 4.5f, 12.5f, White, a * (on ? 1 : 0.85), on ? Semi : SKFontStyleWeight.Normal, at.Width - 70);
                if (on) Icon(g, "tick", at.Right - 21, cy, 15, White, a); else if (n.Locked) Icon(g, "lock", at.Right - 21, cy, 12, White, a * 0.5);
                g.Restore();
                Spot(box, Do.Network, i);
            }
            else
            {
                var d = Gadgets[i];
                Badge(g, d, x + 9, cy, 0.86f, a);
                bool can = d.Address != "";
                float w = Text.Draw(g, d.Name, x + 26, cy + 4.5f, 12.5f, White, a, SKFontStyleWeight.Normal, at.Width - (can ? 104 : 76) - (d.Battery == null ? 0 : 14));
                if (d.Battery is { } b) Text.Draw(g, b + "%", x + 32 + w, cy + 4.3f, 11.5f, b <= 15 ? Red : White, a * 0.62);
                // Windows can't disconnect low energy devices, so those have no button.
                if (!can) continue;
                double over = Hover(Do.Unlink, i);
                PushSmall(g, at.Right - 22, cy, Do.Unlink, i);
                using (var back = Ink(White, a * (0.12 + 0.12 * over))) g.DrawCircle(at.Right - 22, cy, 10, back);
                Icon(g, "x", at.Right - 22, cy, 12, White, a * (Leaving == d.Name ? 0.3 : 0.9));
                g.Restore();
                Spot(SKRect.Create(at.Right - 36, cy - 14, 28, 28), Do.Unlink, i);
            }
        }
    }

    // ---- brightness and volume ----

    void Levels(SKCanvas g, SKRect at, double a)
    {
        double sun = _brightShown;
        var last = new SKRect(at.Left, at.Bottom - LevelH, at.Right, at.Bottom);
        if (sun > 0.01) Level(g, SKRect.Create(at.Left, at.Top, at.Width, LevelH), "sun", _bright, a * Ramp(sun, 0.3, 1), Do.Brightness);
        if (_growsApps) _growFrom = last;
        if (!_growsApps || _grown.X < 0.002) Level(g, last, Volume.Muted || Volume.Level < 0.005 ? "muted" : "speaker", _volume, a, Do.Volume);
        if (Brightness == null) _hot.RemoveAll(h => h.Hot.What == Do.Brightness);
        else Spot(SKRect.Create(at.Left, at.Top, at.Width, LevelH), Do.Brightness);
        // The picture on the left switches the sound off and on. The rest of it is the level.
        Spot(last, Do.Volume);
        Spot(SKRect.Create(last.Left + 8, last.MidY - 20, 40, 40), Do.Mute);
    }

    /// <summary>The level that a point on one of them stands for.</summary>
    public double? LevelAt(Do what, double x) => _hot.FindIndex(h => h.Hot.What == what) is >= 0 and var i ? Math.Clamp((x - _hot[i].Area.Left) / _hot[i].Area.Width, 0, 1) : null;

    const float LevelRound = 22, LevelIcon = 30;
    static readonly SKColor LevelInk = new(58, 61, 69);

    void Level(SKCanvas g, SKRect at, string icon, double part, double a, Do what)
    {
        if (a < 0.01 || at.Width < 8) return;
        double held = Press(what), over = Math.Max(Hover(what), what == Do.Volume ? Hover(Do.Mute) : 0);
        g.Save();
        // Held, it stretches a little, like something soft.
        if (!Calm) g.Scale(1 + 0.006f * (float)held, 1 - 0.03f * (float)held, at.MidX, at.MidY);
        Tile(g, at, LevelRound, a, 0.10 + 0.03 * over);
        float till = at.Left + at.Width * (float)Math.Clamp(part, 0, 1);
        LevelFill(g, at, part, a);
        float cx = at.Left + LevelIcon + (what == Do.Volume ? Hop(Do.Mute) : 0);
        Morph(g, "level " + what, icon, cx, at.MidY, 20, Mix(White, LevelInk, Ramp(till - at.Left, LevelIcon - 8, LevelIcon + 8)), a);
        var number = $"{Math.Round(part * 100):0}";
        float wide = Text.Width(number, 13, Semi), x = at.Right - 18 - wide;
        Text.Draw(g, number, x, at.MidY + 4.6f, 13, Mix(White, LevelInk, Ramp(till, x, x + wide)), a * 0.9, Semi);
        g.Restore();
    }

    void LevelFill(SKCanvas g, SKRect at, double part, double a)
    {
        float till = at.Left + at.Width * (float)Math.Clamp(part, 0, 1);
        if (part > 0.002)
        {
            g.Save();
            g.ClipRoundRect(new SKRoundRect(at, LevelRound), SKClipOperation.Intersect, true);
            using var fill = new SKPaint { IsAntialias = true };
            fill.Shader = Strand.Along(new(at.Left, 0), new(till, 0), [White.WithAlpha((byte)(235 * a)), White.WithAlpha((byte)(250 * a))]);
            g.DrawRect(new SKRect(at.Left, at.Top, till, at.Bottom), fill);
            g.Restore();
        }
    }

    // ---- buttons ----

    static float KeyW => (R - L - (KeysAcross - 1) * Gap) / KeysAcross;
    static SKRect KeyAt(int i, float top) => SKRect.Create(L + i % KeysAcross * (KeyW + Gap), top + i / KeysAcross * (KeyH + Gap), KeyW, KeyH);

    void KeyRows(SKCanvas g, float top, double a)
    {
        foreach (var p in _keyRail.Drawn.ToArray())
        {
            var at = SKRect.Create((float)p.X.X, top + (float)p.Y.X, (float)p.W.X, KeyH);
            // One that has grown is drawn last, over all the others.
            if ((string)p.Key == Listed_ && !_growsApps) { _growFrom = at; if (_grown.X >= 0.002) continue; }
            InPlace(g, p, at, KeyRound, a, k => One((string)p.Key, at, k, p.Lift));
        }

        void One(string key, SKRect at, double k, double held)
        {
            var (icon, name, hot, on, hues) = KeyOf(key);
            var link = LinkOf(key);
            Push(g, at, hot.What, hot.Which);
            Tile(g, at, KeyRound, k, 0.09 + 0.06 * Hover(hot.What, hot.Which) + 0.06 * held);
            Lit(g, at, KeyRound, hues, k * on);
            float cy = at.Top + 24 + Hop(hot.What, hot.Which);
            if (key == "dark") SunOrMoon(g, at.MidX, cy, 21, White, k);
            else Morph(g, "key icon " + key, icon, at.MidX, cy, 21, White, k);
            // Time that counts doesn't fade with every second.
            bool counts = key == "tape" && Tape == Taping.On;
            // Under the pointer a connection says what it's connected to.
            var says = counts ? "#" : link is { } l && !Arranging && (OnIt(hot) || OnIt(l.List)) ? l.More : name;
            Turn(g, "key " + key, says, k, at, (words, s) => KeyName(g, words == "#" ? TapeName : words, at.MidX, at, s * Lerp(0.82, 1, on)));
            if (link is { List: var opens } && !Arranging)
            {
                double over = Hover(opens.What, opens.Which);
                float x = at.Right - 15 + 1.5f * (float)over, y = at.Top + 15;
                PushSmall(g, x, y, opens.What, opens.Which);
                using (var back = Ink(White, k * 0.16 * over)) g.DrawCircle(at.Right - 14, y, 10, back);
                using (var line = Line(White, k * Lerp(0.45, 1, over), 1.6)) { g.DrawLine(x - 1.5f, y - 3.6f, x + 2, y, line); g.DrawLine(x + 2, y, x - 1.5f, y + 3.6f, line); }
                g.Restore();
            }
            g.Restore();
            Spot(at, hot.What, hot.Which);
            if (link is { List: var list } && !Arranging) Spot(new SKRect(at.Right - 32, at.Top, at.Right, at.Top + 30), list.What, list.Which);
            TakeOut(g, key, at, k);
        }
    }

    const float KeyRound = 18;
    bool OnIt(Hot hot) => Pointer is { } p && HitTest(p.X, p.Y) == hot;

    void KeyName(SKCanvas g, string words, float cx, SKRect tile, double a) =>
        Text.Draw(g, words, cx - Math.Min(Text.Width(words, 11.5f, Semi), tile.Width - 12) / 2, tile.Top + 52, 11.5f, White, a, Semi, tile.Width - 11);

    // ---- power ----

    /// <summary>Windows' own three, as one capsule that glides to the chosen one.</summary>
    void PowerRow(SKCanvas g, SKRect at, double a)
    {
        Tile(g, at, 22, a, 0.09);
        Text.Draw(g, "Power mode", at.Left + 16, at.Top + 22, 12.5f, White, a * 0.62, room: at.Width - 32);
        var rail = new SKRect(at.Left + 10, at.Top + 32, at.Right - 10, at.Bottom - 10);
        using (var back = Ink(White, a * 0.08)) g.DrawRoundRect(rail, rail.Height / 2, rail.Height / 2, back);
        float wide = rail.Width / 3, on = (float)Ease("power at", Math.Max(0, PowerMode), 18);
        var pill = SKRect.Create(rail.Left + on * wide + 2, rail.Top + 2, wide - 4, rail.Height - 4);
        using (var back = Ink(White, a * 0.92)) g.DrawRoundRect(pill, pill.Height / 2, pill.Height / 2, back);
        for (int i = 0; i < 3; i++)
        {
            var box = SKRect.Create(rail.Left + i * wide, rail.Top, wide, rail.Height);
            float lit = (float)Math.Clamp(1 - Math.Abs(on - i), 0, 1);
            var name = PowerNames[i];
            PushSmall(g, box.MidX, box.MidY, Do.PowerMode, i);
            Text.Draw(g, name, box.MidX - Math.Min(Text.Width(name, 12, Semi), wide - 10) / 2, box.MidY + 4.3f, 12, Mix(White, new SKColor(30, 32, 38), lit), a * Lerp(0.66 + 0.3 * Hover(Do.PowerMode, i), 1, lit), Semi, wide - 10);
            g.Restore();
            Spot(box, Do.PowerMode, i);
        }
    }

    /// <summary>One switch for when it has to be fast.</summary>
    void BoostRow(SKCanvas g, SKRect at, double a)
    {
        double on = Seen("boost", Boost);
        Push(g, at, Do.Boost);
        Tile(g, at, 22, a, 0.09 + 0.05 * Hover(Do.Boost));
        float cx = at.Left + 31, cy = at.MidY;
        using (var back = Ink(White, a * 0.13)) g.DrawCircle(cx, cy, 17, back);
        Lit(g, SKRect.Create(cx - 17, cy - 17, 34, 34), 17, RubyLit, a * on);
        Icon(g, "bolt", cx, cy + Hop(Do.Boost), 18, White, a);
        float room = at.Width - 59 - 66;
        Text.Draw(g, "Performance mode", at.Left + 59, Base(cy - 16, 17, 13), 13, White, a, Semi, room);
        Turn(g, "boost words", Boost ? "On until you switch it off" : "Full power, no sleep, still wallpaper", a, new SKRect(at.Left + 57, cy, at.Right - 62, cy + 18), (words, k) => Text.Draw(g, words, at.Left + 59, Base(cy + 1, 15, 11.5f), 11.5f, White, k * 0.62, room: room));
        var track = SKRect.Create(at.Right - 56, cy - 11, 40, 22);
        using (var back = Ink(Mix(new SKColor(110, 112, 120), new SKColor(236, 48, 62), on), a * Lerp(0.6, 1, on))) g.DrawRoundRect(track, 11, 11, back);
        using (var knob = Ink(White, a)) g.DrawCircle(Lerp(track.Left + 11, track.Right - 11, on), cy, 9, knob);
        g.Restore();
        Spot(at, Do.Boost);
    }

    // ---- this PC ----

    List<(string Name, double Part, string Text, bool Low)> Meters
    {
        get
        {
            static string Whole(double part) => $"{part * 100:0}%";
            List<(string, double, string, bool)> all = [("Processor", _cpu, Whole(_cpu), false), ("Memory", _memory, Whole(_memory), false)];
            if (More.Gpu != null) all.Add(("Graphics", _gpu, Whole(_gpu), false));
            if (More.Disk != null) all.Add((Ssd ? "SSD" : "Disk", _disk, Whole(_disk), false));
            if (Power.Percent is { } p) all.Add(("Battery", p / 100.0, p + "%" + (PowerWords.Trim() is { Length: > 0 } more ? ", " + more : ""), !Power.PluggedIn));
            return all;
        }
    }

    static readonly SKColor[] MeterHues = [new(109, 179, 255), new(177, 151, 255), new(111, 227, 154), new(255, 183, 107), new(255, 255, 255)];

    void Pc(SKCanvas g, SKRect at, double a, bool tile = true)
    {
        if (tile) Tile(g, at, 22, a, 0.09);
        var all = Meters;
        for (int i = 0; i < all.Count; i++)
        {
            var (name, part, text, low) = all[i];
            float y = at.Top + 12 + i * PcRow + PcRow / 2, from = at.Left + 96, till = at.Right - 156;
            var ink = Mix(MeterHues[i % MeterHues.Length], Red, Seen("full " + name, low ? part <= 0.2 : part > 0.9, 8));
            Text.Draw(g, name, at.Left + 16, y + 4.4f, 12.5f, White, a * 0.62, room: 76);
            using (var rail = Ink(White, a * 0.14)) g.DrawRoundRect(SKRect.Create(from, y - 3, till - from, 6), 3, 3, rail);
            using (var fill = Ink(ink, a)) g.DrawRoundRect(SKRect.Create(from, y - 3, Math.Max(6, (till - from) * (float)Math.Clamp(part, 0, 1)), 6), 3, 3, fill);
            Text.Draw(g, text, at.Right - 16 - Math.Min(Text.Width(text, 12, Semi), 134), y + 4.3f, 12, White, a, Semi, 135);
        }
    }

    (string? Mic, string? Camera) _wasInUse;
    void InUseLine(SKCanvas g, float top, double a)
    {
        if (InUse != default) _wasInUse = InUse;
        float x = L + 4;
        foreach (var (icon, app) in new[] { ("camera", _wasInUse.Camera), ("mic", _wasInUse.Mic) })
        {
            if (app == null) continue;
            Icon(g, icon, x + 8, top + 8, 15, Orange, a);
            x += 22 + Text.Draw(g, app, x + 21, top + 12.2f, 12, White, a * 0.85, Semi, 160) + 22;
        }
    }

    // ---- putting it together ----

    string _drag = "";
    double _dragX, _dragY;
    /// <summary>What is being dragged, or nothing.</summary>
    public string Dragged => _drag;
    static int IdOf(string part) => Array.IndexOf(AllBlocks, part) is >= 0 and var b ? 100 + b : Array.IndexOf(AllKeys, part);
    static string PartOf(int id) => id >= 100 ? AllBlocks[id - 100] : AllKeys[id];

    /// <summary>While the page is put together: a cross at the corner, and all of it can be dragged instead of pressed.</summary>
    void TakeOut(SKCanvas g, string part, SKRect at, double a)
    {
        double edits = Seen("arranging", Arranging);
        if (edits < 0.01) return;
        int id = IdOf(part);
        using (var edge = Line(White, a * edits * (part == _drag ? 0.8 : 0.28 + 0.22 * Hover(Do.Held, id) + 0.3 * Press(Do.Held, id)), 1.2)) g.DrawRoundRect(SKRect.Inflate(at, -0.6f, -0.6f), id < 100 ? KeyRound : LevelRound, id < 100 ? KeyRound : LevelRound, edge);
        if (Arranging) Spot(at, Do.Held, id);
        float cx = at.Left + 7, cy = at.Top + 7;
        PushSmall(g, cx, cy, Do.TakeOut, id);
        g.Scale((float)edits, (float)edits, cx, cy);
        using (var back = Ink(Mix(new(92, 94, 102), Red, Hover(Do.TakeOut, id)), a * edits)) g.DrawCircle(cx, cy, 9, back);
        using (var line = Line(White, a * edits, 2)) g.DrawLine(cx - 3.6f, cy, cx + 3.6f, cy, line);
        g.Restore();
        if (Arranging) Spot(SKRect.Create(cx - 12, cy - 12, 24, 24), Do.TakeOut, id);
    }

    List<(string Part, float X, float W, int Row)> SpareAt()
    {
        var all = new List<(string, float, float, int)>();
        float x = L;
        int row = 0;
        foreach (var part in Spare)
        {
            float w = Text.Width(SpareName(part), 12, SKFontStyleWeight.Normal) + 36;
            if (x + w > R + 1) { x = L; row++; }
            all.Add((part, x, w, row));
            x += w + 6;
        }
        return all;
    }
    string SpareName(string part) => AllBlocks.Contains(part) ? BlockName(part) : KeyOf(part).Name;

    void Spares(SKCanvas g, float top, double a)
    {
        foreach (var p in _spareRail.Drawn.ToArray()) InPlace(g, p, SKRect.Create((float)p.X.X, top + (float)p.Y.X, (float)p.W.X, 30), 15, a, k =>
        {
            var part = (string)p.Key;
            int id = IdOf(part);
            var at = SKRect.Create((float)p.X.X, top + (float)p.Y.X, (float)p.W.X, 30);
            float x = at.Left;
            Push(g, at, Do.PutIn, id);
            using (var back = Ink(White, k * (0.08 + 0.08 * Hover(Do.PutIn, id)))) g.DrawRoundRect(at, 15, 15, back);
            using (var plus = Line(White, k * 0.8, 1.7)) { g.DrawLine(x + 11, at.MidY, x + 20, at.MidY, plus); g.DrawLine(x + 15.5f, at.MidY - 4.5f, x + 15.5f, at.MidY + 4.5f, plus); }
            Text.Draw(g, SpareName(part), x + 25, at.MidY + 4.3f, 12, White, k * 0.9);
            g.Restore();
            Spot(at, Do.PutIn, id);
        });
    }

    public void Take(int id)
    {
        var part = PartOf(id);
        CanPutBack();
        if (id >= 100) Settings.Blocks = [.. Blocks.Where(b => b != part)]; else Settings.Keys = [.. (Settings.Keys ?? [.. UsualKeys]).Where(k => k != part)];
        _fading = true;
    }

    public void Put(int id)
    {
        var part = PartOf(id);
        if (id >= 100) Settings.Blocks = [.. Blocks, part];
        else
        {
            Settings.Keys = [.. (Settings.Keys ?? [.. UsualKeys]), part];
            if (!IsTool(part) && !Blocks.Contains("keys")) Settings.Blocks = [.. Blocks, "keys"];
        }
        _fading = true;
    }

    /// <summary>What the page was like before goes back as it was.</summary>
    void CanPutBack()
    {
        var (blocks, keys) = (Settings.Blocks?.ToList(), Settings.Keys?.ToList());
        CanUndo(Page.Quick, () => (Settings.Blocks, Settings.Keys) = (blocks, keys));
    }
    (List<string> Blocks, List<string> Keys, List<string>? OwnBlocks, List<string>? OwnKeys) _dragWas;

    public void DragStart(int id, double x, double y)
    {
        (_drag, _dragX, _dragY, _fading) = (PartOf(id), x, y, true);
        _dragWas = (Blocks, Keys, Settings.Blocks?.ToList(), Settings.Keys?.ToList());
        // It hangs on the pointer where it was taken.
        bool key = id < 100;
        if (!(key ? _keyRail : _blockRail).All.TryGetValue(_drag, out var p)) { (_grabX, _grabY) = (0, 0); return; }
        double top = key && _blockRail.All.TryGetValue("keys", out var under) ? under.Y.X : 0;
        (_grabX, _grabY) = (x - p.X.X, y - top - p.Y.X);
    }

    /// <summary>What it's dragged over makes room.</summary>
    public void DragTo(double x, double y)
    {
        if (_drag == "") return;
        (_dragX, _dragY) = (x, y);
        _fading = true;
        float top = BlocksTop;
        if (Array.IndexOf(AllKeys, _drag) >= 0)
        {
            foreach (var (names, tall) in Rows_) { if (names[0] == "keys") break; top += tall + Gap; }
            var keys = Keys;
            int from = keys.IndexOf(_drag), to = from;
            for (int i = 0; i < keys.Count; i++) if (KeyAt(i, top).Contains((float)x, (float)y)) to = i;
            if (to == from || from < 0) return;
            keys.RemoveAt(from); keys.Insert(to, _drag);
            // Those this PC doesn't have stay in the list.
            Settings.Keys = [.. keys, .. (Settings.Keys ?? [.. UsualKeys]).Except(keys)];
            return;
        }
        foreach (var (names, tall) in Rows_)
        {
            bool mine = names.Contains(_drag);
            if (y >= top && y < top + tall && names[0] is not ("call" or "use"))
            {
                var all = Blocks;
                int from = all.IndexOf(_drag), to = all.IndexOf(names[0]);
                if (mine || from < 0 || to < 0) return;
                all.RemoveAt(from); all.Insert(to, _drag);
                Settings.Blocks = all;
                return;
            }
            top += tall + Gap;
        }
    }

    public void DragEnd()
    {
        if (_drag == "") return;
        (_drag, _fading) = ("", true);
        if (Blocks.SequenceEqual(_dragWas.Blocks) && Keys.SequenceEqual(_dragWas.Keys)) return;
        var (_, _, blocks, keys) = _dragWas;
        CanUndo(Page.Quick, () => (Settings.Blocks, Settings.Keys) = (blocks, keys));
    }
}

/// <summary>A Wi-Fi network in reach.</summary>
/// <param name="Bars">From 0 to 4.</param>
/// <param name="Known">Windows has its password.</param>
public sealed record Net(string Name, int Bars, bool Locked, bool Known);
