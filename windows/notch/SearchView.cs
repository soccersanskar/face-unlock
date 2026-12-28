using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What was pressed in the search panel.</summary>
public enum PanelDo { None, Item, Box, Settings, Files, Lock, Sleep, Restart, Off }
public readonly record struct PanelHit(PanelDo What, int Which = 0);

public sealed partial class NotchView
{
    /// <summary>
    /// Our own search and start panel: what is often opened and every app, or what fits the letters that were typed.
    /// It knows nothing about Windows; its window is in Search.Shell.cs.
    /// </summary>
    public sealed class SearchPanel
    {
        public const float Wide = 640, High = 600, Round = 24;
        const float BodyTop = 80, FootTop = High - 60, Side = 16;
        const int Across = 6;
        const float CellW = (Wide - 2 * Side) / Across, CellH = 92, RowH = 46, HeadH = 30;

        public Editor Query { get; } = new(false, 200);
        public string User { get; set; } = "";
        /// <summary>Gives the icon of an app or a file once there is one.</summary>
        public Func<Found, SKImage?> Picture { get; set; } = f => f.Icon;

        List<Found> _often = [], _all = [], _hits = [];
        /// <summary>The apps have been listed, even if there are none.</summary>
        public bool Listed { get; set; }
        public IReadOnlyList<Found> Often => _often;
        /// <summary>Everything that can be chosen now, in the order in which it is drawn.</summary>
        public IReadOnlyList<Found> Items => Searching_ ? _hits : [.. _often, .. _all];
        bool Searching_ => Query.Text.Trim() != "";

        public int Chosen { get; private set; }
        public PanelHit Over { get; private set; }
        /// <summary>Restart or shut down was pressed once, and waits for the second press.</summary>
        public PanelDo Asking { get; private set; }

        float _scroll, _room;
        public float Scroll => _scroll;
        readonly List<(SKRect Area, PanelHit Hit)> _spots = [];

        /// <summary>The headings of the grid, each with how many apps are under it.</summary>
        List<(string Name, int Count)> _parts = [];
        public IReadOnlyList<(string Name, int Count)> Parts => _parts;

        /// <summary>Each grid: where it begins among the items and how many it has.</summary>
        IEnumerable<(string Name, int From, int Count)> Grids()
        {
            if (_often.Count > 0) yield return ("Often opened", 0, _often.Count);
            int from = _often.Count;
            foreach (var (name, count) in _parts) { yield return (name, from, count); from += count; }
        }

        public void Apps(List<Found> often, List<Found> all) { _often = often; (_all, _parts) = Searching.Sorted(all); Chosen = Math.Clamp(Chosen, 0, Math.Max(0, Items.Count - 1)); }

        /// <summary>What fits what was typed, best first, each kind together.</summary>
        public void Results(List<Found> hits) { _hits = hits; Chosen = 0; _scroll = 0; }

        /// <summary>The letters have changed.</summary>
        public void Changed() { Asking = PanelDo.None; if (!Searching_) (_hits, Chosen, _scroll) = ([], 0, 0); }

        public void Reset() { Query.Clear(); Query.Focused = true; (_hits, Chosen, _scroll, Over, Asking) = ([], 0, 0, default, PanelDo.None); }

        public Found? Picked => Chosen >= 0 && Chosen < Items.Count ? Items[Chosen] : null;

        public PanelHit HitTest(double x, double y)
        {
            for (int i = _spots.Count - 1; i >= 0; i--) if (_spots[i].Area.Contains((float)x, (float)y)) return _spots[i].Hit;
            return default;
        }

        /// <summary>Whether something else is under the pointer now.</summary>
        public bool Point(double x, double y)
        {
            var hit = HitTest(x, y);
            if (hit == Over) return false;
            Over = hit;
            if (hit.What == PanelDo.Item) Chosen = hit.Which;
            return true;
        }

        public void Wheel(double notches) => _scroll = Math.Clamp(_scroll - (float)notches * 72, 0, _room);

        /// <summary>A press. True when it was only the first of two that restart or shut down need.</summary>
        public bool Ask(PanelDo what)
        {
            if (what is not (PanelDo.Restart or PanelDo.Off)) { Asking = PanelDo.None; return false; }
            if (Asking == what) { Asking = PanelDo.None; return false; }
            Asking = what;
            return true;
        }

        /// <summary>The arrows. In the grid they go by place, in the list up and down.</summary>
        public void Move(int across, int down)
        {
            int n = Items.Count;
            if (n == 0) return;
            if (Searching_) Chosen = Math.Clamp(Chosen + across + down, 0, n - 1);
            else if (across != 0) Chosen = Math.Clamp(Chosen + across, 0, n - 1);
            else Chosen = Below(Chosen, down);
            Show();
        }

        /// <summary>The tile under or over one, across the two grids.</summary>
        int Below(int at, int down)
        {
            var rows = new List<(int From, int Count)>();
            foreach (var (_, from, count) in Grids())
                for (int i = 0; i < count; i += Across) rows.Add((from + i, Math.Min(Across, count - i)));
            int row = rows.FindIndex(r => at >= r.From && at < r.From + r.Count);
            if (row < 0) return 0;
            var to = rows[Math.Clamp(row + down, 0, rows.Count - 1)];
            return to.From + Math.Min(at - rows[row].From, to.Count - 1);
        }

        /// <summary>Scrolls so that the chosen one can be seen.</summary>
        void Show()
        {
            var (from, tall) = PlaceOf(Chosen);
            if (from - _scroll < BodyTop + HeadH) _scroll = Math.Max(0, from - BodyTop - HeadH);
            else if (from + tall - _scroll > FootTop - 6) _scroll = from + tall - FootTop + 6;
            _scroll = Math.Clamp(_scroll, 0, Math.Max(_room, _scroll));
        }

        (float Top, float Tall) PlaceOf(int i)
        {
            if (!Searching_)
            {
                float top = BodyTop;
                foreach (var (_, from, count) in Grids())
                {
                    if (i < from + count) return (top + HeadH + (i - from) / Across * CellH, CellH);
                    top += HeadH + Rows(count) * CellH + 6;
                }
                return (top, CellH);
            }
            float y = BodyTop;
            for (int k = 0; k <= i; k++)
            {
                if (Heading(k) != null) y += HeadH;
                if (k < i) y += RowH;
            }
            return (y, RowH);
        }

        static int Rows(int n) => (n + Across - 1) / Across;

        string? Heading(int i)
        {
            static string Of(string kind) => kind switch { "app" => "Apps", "setting" => "Settings", "file" => "Files", "web" => "Web", _ => "Answer" };
            if (i == 0) return _hits[0].Kind == "sum" ? "Answer" : "Best match";
            if (i == 1) return Of(_hits[1].Kind);
            return Of(_hits[i].Kind) == Of(_hits[i - 1].Kind) ? null : Of(_hits[i].Kind);
        }

        // ---- drawing ----

        static SKColor Accent_ => new(90, 168, 255);

        /// <summary>Draws what is on the plate. The plate itself is up to the window. The canvas is in points, from the panel's corner.</summary>
        public void Draw(SKCanvas g)
        {
            _spots.Clear();
            var box = new SKRect(Side, 16, Wide - Side, 64);
            Tile(g, box, 16, 1, 0.10);
            Icon(g, "find", box.Left + 26, box.MidY, 20, White, 0.75);
            float from = box.Left + 48, room = box.Width - 64;
            float caret = Query.Where(17, 100000).X, slide = Math.Max(0, caret - room);
            g.Save();
            g.ClipRect(new SKRect(from - 2, box.Top, box.Right - 12, box.Bottom));
            if (Query.Text == "") Text.Draw(g, "Search apps, files and settings", from, box.MidY + 6, 17, White, 0.45);
            else Text.Draw(g, Query.Text, from - slide, box.MidY + 6, 17, White, 1);
            using (var bar = Ink(Accent_, 1)) g.DrawRect(from + caret - slide, box.MidY - 11, 1.6f, 22, bar);
            g.Restore();
            _spots.Add((box, new(PanelDo.Box)));

            g.Save();
            var body = new SKRect(0, BodyTop - 4, Wide, FootTop - 4);
            g.ClipRect(body);
            float bottom = Searching_ ? List(g, body) : Grid(g, body);
            g.Restore();
            _room = Math.Max(0, bottom + _scroll - body.Bottom + 4);
            if (_room > 0)
            {
                float tall = body.Height * body.Height / (body.Height + _room);
                using var bar = Ink(White, 0.22);
                g.DrawRoundRect(SKRect.Create(Wide - 8, body.Top + (body.Height - tall) * Math.Min(1, _scroll / _room), 3, tall), 1.5f, 1.5f, bar);
            }
            Foot(g);
        }

        void Spot_(SKRect at, SKRect seen, PanelDo what, int which)
        {
            if (at.IntersectsWith(seen)) _spots.Add((SKRect.Intersect(at, seen), new(what, which)));
        }

        void Head(SKCanvas g, string words, float y) => Text.Draw(g, words, Side + 8, y + 20, 12, White, 0.55, Semi);

        float Grid(SKCanvas g, SKRect seen)
        {
            float y = BodyTop - _scroll;
            if (_often.Count == 0 && _all.Count == 0) { Text.Draw(g, Listed ? "No apps found. Type to search." : "Looking for your apps", Side + 8, y + 24, 13, White, 0.5); return y + 40; }
            foreach (var (name, from, count) in Grids())
            {
                Head(g, name, y);
                y = Tiles(g, seen, from, count, y + HeadH) + 6;
            }
            return y - 6;
        }

        float Tiles(SKCanvas g, SKRect seen, int first, int count, float top)
        {
            var items = Items;
            for (int i = 0; i < count; i++)
            {
                var at = SKRect.Create(Side + i % Across * CellW, top + i / Across * CellH, CellW, CellH);
                if (at.Bottom < seen.Top || at.Top > seen.Bottom) continue;
                var f = items[first + i];
                if (first + i == Chosen) { var lit = at; lit.Inflate(-3, -3); Tile(g, lit, 14, 1, 0.13); }
                Face(g, f, at.MidX, at.Top + 36, 40);
                float wide = Math.Min(Text.Width(f.Name, 11.5f, SKFontStyleWeight.Normal), CellW - 12);
                Text.Draw(g, f.Name, at.MidX - wide / 2, at.Top + 74, 11.5f, White, 0.92, room: CellW - 12);
                Spot_(at, seen, PanelDo.Item, first + i);
            }
            return top + Rows(count) * CellH;
        }

        float List(SKCanvas g, SKRect seen)
        {
            float y = BodyTop - _scroll;
            for (int i = 0; i < _hits.Count; i++)
            {
                if (Heading(i) is { } head) { Head(g, head, y); y += HeadH; }
                var at = SKRect.Create(Side, y, Wide - 2 * Side, RowH - 2);
                y += RowH;
                if (at.Bottom < seen.Top || at.Top > seen.Bottom) continue;
                var f = _hits[i];
                if (i == Chosen) Tile(g, at, 12, 1, 0.13);
                Face(g, f, at.Left + 28, at.MidY, 28);
                string more = i == Chosen ? f.Kind == "sum" ? "Enter copies it" : "Open  \u21B5" : f.More;
                float end = Math.Min(Text.Width(more, 12, SKFontStyleWeight.Normal), 150);
                Text.Draw(g, more, at.Right - 14 - end, at.MidY + 4.3f, 12, White, 0.55, room: 151);
                Text.Draw(g, f.Name, at.Left + 54, at.MidY + 5, 14.5f, White, 0.96, i == Chosen ? Semi : SKFontStyleWeight.Normal, at.Width - 86 - end);
                Spot_(at, seen, PanelDo.Item, i);
            }
            return y;
        }

        /// <summary>The icon of an app or a file, or a sign on a colored tile.</summary>
        void Face(SKCanvas g, Found f, float cx, float cy, float size)
        {
            if (f.Kind is "app" or "file" && Picture(f) is { } icon)
            {
                using var paint = Ink(White, 1);
                float s = size / Math.Max(icon.Width, icon.Height);
                g.DrawImage(icon, SKRect.Create(cx - icon.Width * s / 2, cy - icon.Height * s / 2, icon.Width * s, icon.Height * s), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
                return;
            }
            var (glyph, color) = f.Kind switch
            {
                "setting" => ("gear", new SKColor(110, 116, 132)),
                "web" => ("globe", new SKColor(58, 98, 234)),
                "sum" => ("sum", new SKColor(236, 140, 40)),
                "file" => ("file", new SKColor(70, 120, 190)),
                _ => ("app", new SKColor(84, 92, 110))
            };
            using (var back = Ink(color, 1)) g.DrawRoundRect(SKRect.Create(cx - size / 2, cy - size / 2, size, size), size * 0.28f, size * 0.28f, back);
            Icon(g, glyph, cx, cy, size * 0.62f, White, 1);
        }

        static readonly (PanelDo What, string Name)[] Keys_ = [(PanelDo.Settings, "Settings"), (PanelDo.Files, "Files"), (PanelDo.Lock, "Lock"), (PanelDo.Sleep, "Sleep"), (PanelDo.Restart, "Restart"), (PanelDo.Off, "Shut down")];

        void Foot(SKCanvas g)
        {
            using (var rule = Ink(White, 0.10)) g.DrawRect(Side, FootTop, Wide - 2 * Side, 1, rule);
            float cy = FootTop + 30;
            using (var round = Ink(White, 0.16)) g.DrawCircle(Side + 22, cy, 15, round);
            var letter = User.Length > 0 ? User[..1].ToUpperInvariant() : "";
            Text.Draw(g, letter, Side + 22 - Text.Width(letter, 13, Semi) / 2, cy + 4.7f, 13, White, 1, Semi);
            string words = Asking switch { PanelDo.Restart => "Press again to restart", PanelDo.Off => "Press again to shut down", _ => Over.What switch { PanelDo.Settings or PanelDo.Files or PanelDo.Lock or PanelDo.Sleep or PanelDo.Restart or PanelDo.Off => Keys_.First(k => k.What == Over.What).Name, _ => User } };
            Text.Draw(g, words, Side + 46, cy + 4.7f, 13, White, 0.9, room: 260);
            for (int i = 0; i < Keys_.Length; i++)
            {
                var what = Keys_[i].What;
                float x = Wide - Side - 20 - (Keys_.Length - 1 - i) * 44;
                var at = SKRect.Create(x - 19, cy - 19, 38, 38);
                bool over = Over.What == what, asks = Asking == what;
                if (over || asks) { using var lit = Ink(asks ? new SKColor(255, 69, 58) : White, asks ? 0.9 : 0.14); g.DrawRoundRect(at, 11, 11, lit); }
                Sign_(g, what, x, cy, over || asks ? 1 : 0.8);
                _spots.Add((at, new(what)));
            }
        }

        static void Sign_(SKCanvas g, PanelDo what, float x, float y, double a)
        {
            if (what is PanelDo.Settings or PanelDo.Files or PanelDo.Lock or PanelDo.Sleep)
            {
                Icon(g, what switch { PanelDo.Settings => "gear", PanelDo.Files => "folder", PanelDo.Lock => "lock", _ => "moon" }, x, y, 18, White, a);
                return;
            }
            using var line = Line(White, a, 1.6);
            if (what == PanelDo.Restart)
            {
                g.DrawArc(SKRect.Create(x - 7, y - 7, 14, 14), -40, 290, false, line);
                // The arrow's head, where the circle ends.
                g.DrawLine(x + 5.4f, y - 4.5f, x + 6.2f, y - 9, line);
                g.DrawLine(x + 5.4f, y - 4.5f, x + 1, y - 5.2f, line);
            }
            else
            {
                g.DrawArc(SKRect.Create(x - 7, y - 6.5f, 14, 14), -60, 300, false, line);
                g.DrawLine(x, y - 9, x, y - 1, line);
            }
        }
    }
}
