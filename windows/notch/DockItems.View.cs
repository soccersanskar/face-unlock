using SkiaSharp;

namespace FaceUnlock.Notch;

public sealed partial class NotchView
{
    /// <summary>What the dock last measured, for the previews in the settings.</summary>
    public DockReadings? DockReadings { get; set; }

    /// <summary>The items of the dock that aren't apps.</summary>
    public sealed partial class DockView
    {
        public DockReadings Readings { get; set { if (field != value) { field = value; _dirty = true; } } } = new();
        /// <summary>What has to be measured now: nothing while it's out of sight.</summary>
        public IEnumerable<string> Sampled => !Visible || Gone ? [] : _slots.Where(s => s.Extra != null && !s.Leaves && s != _ghost).Select(s => s.Extra!.Kind);
        /// <summary>Never hides, as a preview in the settings.</summary>
        public bool Stays { get; set; }

        Slot? _ghost;
        int _extras;

        static int Signature(IEnumerable<DockItem>? items)
        {
            var h = new HashCode();
            foreach (var i in DockExtras.Known(items)) h.Add(i);
            return h.ToHashCode();
        }

        static DockApp AppOf(DockItem item) => new(DockExtras.Id(item.Kind), DockExtras.Kinds[DockExtras.Of(item.Kind)].Name, null, true, []);

        /// <summary>The apps from Windows, with the items among them where each was put.</summary>
        List<DockApp> Merged()
        {
            var all = Apps.ToList();
            foreach (var item in DockExtras.Known(Settings.DockItems))
            {
                int after = item.After is { Length: > 0 } a ? all.FindIndex(x => x.Id == a) : -1;
                // "#3" is behind the third app, as the small dock of the settings says it.
                if (item.After is ['#', .. var n] && int.TryParse(n, out int count))
                    for (int i = 0, seen = 0; i < all.Count && after < 0; i++) if (!DockExtras.Is(all[i].Id) && ++seen >= count) after = i;
                int at = item.After == "" ? 0 : after >= 0 ? after + 1 : all.Count > 0 && all[^1].Id == DockApp.Bin ? all.Count - 1 : all.Count;
                all.Insert(at, AppOf(item));
            }
            return all;
        }

        DockItem? ItemOf(string id) => DockExtras.Is(id) ? DockExtras.Known(Settings.DockItems).FirstOrDefault(i => DockExtras.Id(i.Kind) == id) : null;

        /// <summary>Where one that is held at u goes among the others.</summary>
        int Index(List<Slot> others, Slot held, float u)
        {
            int to = others.Count(s => s.Rest + s.Off < u);
            // Nothing can be put before the start button, as Windows' own can't either.
            if (others.Count > 0 && others[0].App.Id == DockApp.Start) to = Math.Max(1, to);
            return held.App.Id == DockApp.Start ? 0 : to;
        }

        /// <summary>One from the library is held over the screen. Near the bar it makes room where it would land.</summary>
        public bool Offer(DockItem item, double x, double y)
        {
            var (u, v) = Turned(x, y);
            if (v < -20 || v > Edge + Tall + 90 || u < _from - 120 || u > _to + 120) { Unoffer(); return false; }
            Wake();
            if (_ghost != null && _ghost.App.Id != DockExtras.Id(item.Kind)) Unoffer();
            if (_ghost == null)
            {
                _ghost = _slots.Find(s => s.App.Id == DockExtras.Id(item.Kind));
                if (_ghost == null) _ghost = new(AppOf(item)) { In = Calm ? 1 : 0, Extra = item, Units = DockExtras.Units(item, Upright) };
                _ghost.Leaves = false;
            }
            var order = _slots.Where(s => s != _ghost).ToList();
            order.Insert(Index(order, _ghost, u), _ghost);
            Ordered(order);
            _dirty = true;
            return true;
        }

        /// <summary>It was taken away again.</summary>
        public void Unoffer()
        {
            if (_ghost == null) return;
            _ghost = null;
            Sync();
        }

        public bool Offering => _ghost != null;

        /// <summary>It was let go: the items as they are now, to be kept. Null when nothing was held over the bar.</summary>
        public List<DockItem>? Land()
        {
            if (_ghost is not { } landed) return null;
            var all = Items(offered: landed.Extra);
            _ghost = null;
            _dirty = true;
            return all;
        }

        /// <summary>The items in the order they are in now, each with what it stands behind.</summary>
        public List<DockItem> Items(string moved = "", bool removed = false, DockItem? offered = null)
        {
            var kept = Order(moved, removed).ToHashSet();
            var row = _slots.Where(s => !s.Leaves && (kept.Contains(s.App.Id) || s.Extra != null && !(removed && s.App.Id == moved))).ToList();
            var whole = _slots.Where(s => !s.Leaves).ToList();
            var all = new List<DockItem>();
            for (int i = 0; i < row.Count; i++)
            {
                if (row[i].Extra is not { } item) continue;
                var mine = ItemOf(row[i].App.Id) ?? offered ?? item;
                // At the end is what only the bin and others like it follow. One before an app that only runs is not.
                bool end = whole.Skip(whole.IndexOf(row[i]) + 1).All(s => s.Extra != null || s.App.Id == DockApp.Bin);
                all.Add(mine with { After = end ? null : i == 0 ? "" : row[i - 1].App.Id });
            }
            return all;
        }

        // ---- how they look ----

        static readonly SKColor Blue = new(0x5A, 0xB0, 0xFF), Violet = new(0xB9, 0x8C, 0xFF), Green = new(0x5B, 0xE0, 0x8A), Amber = new(0xFF, 0xB0, 0x5C);

        /// <summary>One item in its place in the bar, or in the hand.</summary>
        void Extra(SKCanvas g, Slot s, float u, float v, float along, double a)
        {
            float across = Math.Min(Tall - 8, (float)(_s * (Upright ? 1.4 : DockExtras.Scale(s.Extra!.Size))));
            var at = Box(u - along / 2, u + along / 2, v - across / 2, v + across / 2);
            if (_shape.Bare) using (var back = Ink(new SKColor(14, 14, 18), 0.72 * a)) g.DrawRoundRect(SKRect.Inflate(at, 3, 3), 12, 12, back);
            if (s == _ghost)
            {
                // Where it lands.
                using (var back = Ink(Blue, 0.22 * a)) g.DrawRoundRect(SKRect.Inflate(at, 2, 2), 10, 10, back);
                using var line = Line(Blue, a, 1.6);
                line.PathEffect = SKPathEffect.CreateDash([4, 4], 0);
                g.DrawRoundRect(SKRect.Inflate(at, 2, 2), 10, 10, line);
                a *= 0.75;
            }
            else if (_hover == s.App.Id && !Dragging) using (var lit = Ink(White, 0.09 * a)) g.DrawRoundRect(SKRect.Inflate(at, 2, 2), 10, 10, lit);
            PaintExtra(g, s.Extra!, at, Readings, Clock, a * (1 - 0.3 * s.Press), Second);
        }

        /// <summary>Draws one item so that it fills that place. The library of the settings uses it too.</summary>
        public static void PaintExtra(SKCanvas g, DockItem item, SKRect r, DockReadings now, DateTime clock, double a, double second = 0.62)
        {
            if (a < 0.01 || r.Width < 4 || r.Height < 4) return;
            if (item.Colour >= 0)
            {
                // Drawn in white and then given its color, rings and words alike.
                using var tint = new SKPaint { ColorFilter = SKColorFilter.CreateBlendMode(NotchView.ColourFrom(item.Colour), SKBlendMode.Modulate) };
                g.SaveLayer(SKRect.Inflate(r, 4, 4), tint);
                PaintExtra(g, item with { Colour = -1 }, r, now, clock, a, second, true);
                g.Restore();
                return;
            }
            PaintExtra(g, item, r, now, clock, a, second, false);
        }

        static void PaintExtra(SKCanvas g, DockItem item, SKRect r, DockReadings now, DateTime clock, double a, double second, bool plain)
        {
            float w = r.Width, h = r.Height, mx = r.MidX, my = r.MidY;
            int style = Math.Clamp(item.Style, 0, 2);
            // As large as asked for, or as much smaller as the words need.
            float Size(string words, float size, float room, SKFontStyleWeight weight = SKFontStyleWeight.SemiBold)
            {
                size = MathF.Floor(size * 2) / 2;
                float wide = Wide(words, size, weight);
                return wide > room && wide > 0 ? size * room / wide : size;
            }
            void Middle(string words, float x, float y, float size, float room, double faint = 1, SKFontStyleWeight weight = SKFontStyleWeight.SemiBold)
            {
                size = Size(words, size, room, weight);
                Text.Draw(g, words, x - Wide(words, size, weight) / 2, y + size * 0.36f, size, White, a * faint, weight);
            }
            void Ring(SKRect box, double part, SKColor colour)
            {
                float d = Math.Min(box.Width, box.Height), thick = Math.Max(2.2f, d * 0.1f), radius = (d - thick) / 2;
                var round = new SKRect(box.MidX - radius, box.MidY - radius, box.MidX + radius, box.MidY + radius);
                using (var rail = Line(White, 0.18 * a, thick)) g.DrawOval(round, rail);
                if (part <= 0.004) return;
                using var line = Line(plain ? White : colour, a, thick);
                g.DrawArc(round, -90, (float)(360 * Math.Min(part, 0.9999)), false, line);
            }
            void Level(SKRect rail, double part, SKColor colour)
            {
                float round = rail.Height / 2;
                using (var back = Ink(White, 0.18 * a)) g.DrawRoundRect(rail, round, round, back);
                using var fill = Ink(plain ? White : colour, a);
                if (part > 0.004) g.DrawRoundRect(SKRect.Create(rail.Left, rail.Top, Math.Max(rail.Height, rail.Width * (float)Math.Min(1, part)), rail.Height), round, round, fill);
            }
            switch (item.Kind)
            {
                case "cpu" or "memory":
                {
                    double? value = item.Kind == "cpu" ? now.Cpu : now.Memory;
                    string name = item.Kind == "cpu" ? "CPU" : "RAM", number = value is { } p ? Math.Round(p * 100).ToString("0") : "–";
                    var colour = value > 0.9 ? Red : item.Kind == "cpu" ? Blue : Violet;
                    if (style == 0)
                    {
                        Ring(r, value ?? 0, colour);
                        float d = Math.Min(w, h);
                        Middle(number, mx, my - d * 0.11f, Math.Max(d * 0.33f, 11), d * 0.66f);
                        Middle(name, mx, my + d * 0.2f, Math.Max(d * 0.2f, 8.5f), d * 0.7f, second);
                    }
                    else if (style == 1)
                    {
                        float size = Math.Min(h * 0.29f, 13), left = r.Left + 2, right = r.Right - 2;
                        string text = number + "%";
                        float ns = Size(name, size, (right - left) * 0.48f), ts = Size(text, size, (right - left) * 0.48f);
                        Text.Draw(g, name, left, my - h * 0.04f, ns, White, a * second, Semi);
                        Text.Draw(g, text, right - Wide(text, ts, Semi), my - h * 0.04f, ts, White, a, Semi);
                        Level(SKRect.Create(left, my + h * 0.13f, right - left, Math.Clamp(h * 0.11f, 3, 6)), value ?? 0, colour);
                    }
                    else
                    {
                        Middle(number + "%", mx, my - h * 0.1f, h * 0.43f, w - 2, 1, SKFontStyleWeight.Bold);
                        Middle(name, mx, my + h * 0.27f, h * 0.21f, w - 2, second);
                    }
                    break;
                }
                case "net":
                {
                    var (down, unit) = DockExtras.Speed(now.Down);
                    var (up, upUnit) = DockExtras.Speed(now.Up);
                    void Arrow(float x, float y, float size, bool points, SKColor colour)
                    {
                        float s = points ? 1 : -1;
                        using var line = Line(plain ? White : colour, a, Math.Max(1.3f, size * 0.18f));
                        g.DrawLine(x, y - s * size / 2, x, y + s * size / 2, line);
                        g.DrawLine(x - size * 0.34f, y + s * size * 0.14f, x, y + s * size / 2, line);
                        g.DrawLine(x + size * 0.34f, y + s * size * 0.14f, x, y + s * size / 2, line);
                    }
                    if (style == 0)
                    {
                        float size = Math.Min(h * 0.27f, 13);
                        string first = down + " " + unit, other = up + " " + upUnit;
                        float longest = Math.Max(Wide(first, size, Semi), Wide(other, size, Semi)), arrow = size * 0.95f;
                        if (longest + arrow > w - 2) { size *= (w - 2) / (longest + arrow); longest = Math.Max(Wide(first, size, Semi), Wide(other, size, Semi)); arrow = size * 0.95f; }
                        float left = mx - (longest + arrow) / 2;
                        Arrow(left + size * 0.3f, my - h * 0.19f, size * 0.8f, true, Blue);
                        Text.Draw(g, first, left + arrow, my - h * 0.19f + size * 0.36f, size, White, a, Semi);
                        Arrow(left + size * 0.3f, my + h * 0.19f, size * 0.8f, false, Amber);
                        Text.Draw(g, other, left + arrow, my + h * 0.19f + size * 0.36f, size, White, a * 0.82, Semi);
                    }
                    else if (style == 1)
                    {
                        Middle(down, mx, my - h * 0.1f, h * 0.43f, w - 2, 1, SKFontStyleWeight.Bold);
                        float size = Size(unit, h * 0.21f, w - 12);
                        float left = mx - (Wide(unit, size, Semi) + size) / 2;
                        Arrow(left + size * 0.3f, my + h * 0.27f, size * 0.85f, true, Blue);
                        Text.Draw(g, unit, left + size, my + h * 0.27f + size * 0.36f, size, White, a * second, Semi);
                    }
                    else
                    {
                        var all = now.Downs ?? [];
                        double top = Math.Max(64 * 1024, all.Count > 0 ? all.Max() : 0);
                        var graph = new SKRect(r.Left + 2, r.Top + h * 0.06f, r.Right - 2, my + h * 0.1f);
                        if (all.Count > 1)
                        {
                            using var path = new SKPath();
                            for (int i = 0; i < all.Count; i++)
                            {
                                float x = graph.Right - (all.Count - 1 - i) * graph.Width / 29, y = graph.Bottom - (float)(all[i] / top) * graph.Height;
                                if (i == 0) path.MoveTo(x, y); else path.LineTo(x, y);
                            }
                            using (var line = Line(Blue, a, 1.6)) g.DrawPath(path, line);
                            path.LineTo(graph.Right, graph.Bottom);
                            path.LineTo(graph.Right - (all.Count - 1) * graph.Width / 29, graph.Bottom);
                            path.Close();
                            using var under = Ink(Blue, 0.22 * a);
                            g.DrawPath(path, under);
                        }
                        using (var foot = Ink(White, 0.16 * a)) g.DrawRect(SKRect.Create(graph.Left, graph.Bottom, graph.Width, 1), foot);
                        Middle(down + " " + unit, mx, my + h * 0.32f, h * 0.23f, w - 2);
                    }
                    break;
                }
                case "disk":
                {
                    var (free, unit) = DockExtras.Space(now.Free);
                    double used = now.Total > 0 ? 1 - now.Free / (double)now.Total : 0;
                    var colour = used > 0.9 ? Red : Green;
                    if (style == 0)
                    {
                        Ring(r, used, colour);
                        float d = Math.Min(w, h);
                        Middle(free, mx, my - d * 0.08f, d * 0.28f, d * 0.62f);
                        Middle(unit, mx, my + d * 0.2f, d * 0.17f, d * 0.6f, second);
                    }
                    else if (style == 1)
                    {
                        float left = r.Left + 2, right = r.Right - 2;
                        string text = $"{free} {unit} free";
                        float size = Size(text, Math.Min(h * 0.29f, 13), right - left);
                        Text.Draw(g, text, left, my - h * 0.04f, size, White, a, Semi);
                        Level(SKRect.Create(left, my + h * 0.13f, right - left, Math.Clamp(h * 0.11f, 3, 6)), used, colour);
                    }
                    else
                    {
                        Middle(free + " " + unit, mx, my - h * 0.1f, h * 0.36f, w - 2, 1, SKFontStyleWeight.Bold);
                        Middle("free", mx, my + h * 0.27f, h * 0.21f, w - 2, second);
                    }
                    break;
                }
                default:
                {
                    string time = Times.Digits(clock);
                    if (style == 0) Middle(time, mx, my, h * 0.66f, w - 4, 1, SKFontStyleWeight.Bold);
                    else if (style == 1)
                    {
                        var parts = time.Split(':', 2);
                        float size = Math.Min(h * 0.47f, w * 0.72f);
                        Middle(parts[0], mx, my - size * 0.45f, size, w - 2, 1, SKFontStyleWeight.Bold);
                        if (parts.Length > 1) Middle(parts[1], mx, my + size * 0.48f, size, w - 2, 0.7, SKFontStyleWeight.Bold);
                    }
                    else
                    {
                        float radius = Math.Min(w, h) / 2 - 1;
                        using (var face = Ink(White, 0.12 * a)) g.DrawCircle(mx, my, radius, face);
                        using (var rim = Line(White, 0.45 * a, 1.2)) g.DrawCircle(mx, my, radius, rim);
                        for (int i = 0; i < 12; i += 3)
                        {
                            double t = i * Math.PI / 6;
                            using var dot = Ink(White, 0.7 * a);
                            g.DrawCircle(mx + (float)Math.Sin(t) * radius * 0.8f, my - (float)Math.Cos(t) * radius * 0.8f, Math.Max(0.8f, radius * 0.05f), dot);
                        }
                        void Hand(double turn, float length, float thick, SKColor colour)
                        {
                            double t = turn * Math.PI * 2;
                            using var line = Line(colour, a, thick);
                            g.DrawLine(mx, my, mx + (float)Math.Sin(t) * radius * length, my - (float)Math.Cos(t) * radius * length, line);
                        }
                        Hand((clock.Hour % 12 + clock.Minute / 60.0) / 12, 0.5f, Math.Max(1.8f, radius * 0.11f), White);
                        Hand(clock.Minute / 60.0, 0.74f, Math.Max(1.3f, radius * 0.075f), Blue);
                        using var hub = Ink(White, a);
                        g.DrawCircle(mx, my, Math.Max(1.5f, radius * 0.08f), hub);
                    }
                    break;
                }
            }
        }
    }
}
