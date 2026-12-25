using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>How every button answers: it grows a little under the pointer, gives way when pressed, and springs back.</summary>
public sealed partial class NotchView
{
    readonly Dictionary<Hot, Spring> _press = [];
    readonly Dictionary<Hot, double> _hops = [];
    Hot _wasPressed;

    /// <summary>What the mouse button is being held on.</summary>
    public Hot Pressed { get; set => field = Same(value); }

    /// <summary>A switch is the same button after it was switched, although it would do the opposite now. So are the arrows beside a choice.</summary>
    Hot Same(Hot h)
    {
        if (h.What is Do.Key or Do.Locate || h == new Hot(Do.Agenda, 0) || h == new Hot(Do.Agenda, 1)) return new(h.What);
        if (h.What != Do.Setting || Settings.Rows[h.Which / 10] is not { Swatches: null } row) return h;
        int all = row.Choices?.Length ?? 2, start = h.Which - h.Which % 10;
        return all > 3 ? new(h.What, start + (h.Which % 10 == (row.Get(Settings) + 1) % all ? 9 : 8)) : all == 2 && row.Choices == null ? new(h.What, start) : h;
    }

    double Hover(Do what, int which = 0) => _hover.GetValueOrDefault(Same(new(what, which)));
    /// <summary>How far it is pressed, from 0 to 1. On its way back it goes a little past where it was.</summary>
    double Press(Do what, int which = 0) => _press.TryGetValue(Same(new(what, which)), out var p) ? p.X : 0;

    void StepButtons(Hot over, double dt)
    {
        over = Same(over);
        if (over.What != Do.None && !_hover.ContainsKey(over)) _hover[over] = 0;
        foreach (var key in _hover.Keys.ToArray())
            if ((_hover[key] = Fade(_hover[key], key == over ? 1 : 0, dt, 18)) == 0 && key != over) _hover.Remove(key);

        if (Pressed != _wasPressed && Pressed.What != Do.None) { _press.TryAdd(Pressed, new(0)); if (!Calm) _hops[Pressed] = 0; }
        _wasPressed = Pressed;
        foreach (var key in _press.Keys.ToArray())
        {
            var p = _press[key];
            double to = key == Pressed ? 1 : 0;
            if (Calm) p = new(to); else if (to > 0) p.Step(to, dt, 1400, 75, 0.004); else p.Step(to, dt, 520, 24, 0.004);
            if (to == 0 && p.Still(0)) _press.Remove(key); else _press[key] = p;
            _fading |= !p.Still(to);
        }
        foreach (var key in _hops.Keys.ToArray()) if ((_hops[key] += dt / 0.38) >= 1) _hops.Remove(key); else _fading = true;
    }

    /// <summary>Makes a button larger under the pointer, and smaller while it's held. A wide one by no more than a few points. Restore the canvas afterwards.</summary>
    void Push(SKCanvas g, SKRect at, Do what, int which = 0)
    {
        g.Save();
        if (Calm) return;
        float side = Math.Max(at.Width, at.Height), s = (1 + Math.Min(0.03f, 4 / side) * (float)Hover(what, which)) * (1 - Math.Min(0.07f, 12 / side) * (float)Press(what, which));
        g.Scale(s, s, at.MidX, at.MidY);
    }

    /// <summary>For a small thing without a plate of its own, where a few points of a hundred wouldn't show.</summary>
    void PushSmall(SKCanvas g, float x, float y, Do what, int which = 0)
    {
        g.Save();
        if (Calm) return;
        float s = (1 + 0.08f * (float)Hover(what, which)) * (1 - 0.14f * (float)Press(what, which));
        g.Scale(s, s, x, y);
    }

    /// <summary>How high the icon of a button is while it hops, once, after it was pressed.</summary>
    float Hop(Do what, int which = 0) => _hops.TryGetValue(Same(new(what, which)), out double t) ? -4.5f * (float)(Math.Sin(Math.PI * t) * (1 - 0.35 * t)) : 0;

    /// <summary>A quiet word that can be clicked. It ends here.</summary>
    void Quietly(SKCanvas g, string text, float right, float baseline, double a, Do what, int which = 0, double dim = 0.6)
    {
        float w = Text.Width(text, 12, Semi);
        PushSmall(g, right - w / 2, baseline - 4, what, which);
        Text.Draw(g, text, right - w, baseline, 12, White, a * Lerp(dim, 1, Hover(what, which)), Semi);
        g.Restore();
        Spot(new SKRect(right - w - 9, baseline - 15, right + 7, baseline + 10), what, which);
    }

    // ---- light and dark ----

    /// <summary>Whether Windows is dark now.</summary>
    public bool Dark { get; set; }
    double _dark = double.NaN;

    void StepDark(double dt) => _dark = double.IsNaN(_dark) || _open < 0.02 ? Dark ? 1 : 0 : Fade(_dark, Dark ? 1 : 0, dt, 9);

    /// <summary>What the button makes of it: a sun while it's dark, a moon while it's light. One turns into the other.</summary>
    void SunOrMoon(SKCanvas g, float x, float y, float size, SKColor colour, double a)
    {
        var area = SKRect.Create(x - size, y - size, 2 * size, 2 * size);
        void One(string icon, double seen, float turned)
        {
            if (seen < 0.01) return;
            Soft(g, seen, 0, 0, area, () => { g.Save(); g.RotateDegrees(turned * (float)(1 - seen), x, y); Icon(g, icon, x, y, size * Lerp(0.55, 1, seen), colour, a * seen); g.Restore(); });
        }
        One("moon", 1 - Ramp(_dark, 0, 0.6), -100);
        One("sun", Ramp(_dark, 0.4, 1), 100);
    }
}
