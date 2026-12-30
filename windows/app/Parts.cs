using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace FaceUnlock;

/// <summary>White on the dark landscape, without edges or shine of its own. Red is only for a real problem.</summary>
static class Ink
{
    public static readonly IBrush White = Brushes.White, Paper = Of(255, 238, 239, 242), Night = Of(255, 8, 9, 12), Red = Of(255, 255, 122, 114),
        Soft = Of(205, 255, 255, 255), Muted = Of(160, 255, 255, 255), Hairline = Of(22, 255, 255, 255), Lift = Of(20, 255, 255, 255), Selected = Of(80, 255, 255, 255),
        Sheet = Of(26, 255, 255, 255), SheetLit = Of(44, 255, 255, 255), Field = Of(34, 255, 255, 255), Track = Of(60, 255, 255, 255);
    static IBrush Of(byte a, byte r, byte g, byte b) => new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromArgb(a, r, g, b));
}

/// <summary>A button that grows and brightens a little when pointed at, and gives way under the finger.</summary>
sealed class Press : Button
{
    readonly Stage _stage;
    readonly Color _back, _hover;
    /// <summary>Something else that lights up with it, such as the shine over a picture.</summary>
    public Action<double>? Shine { get; init; }
    /// <summary>Never gets the focus by itself, so that Enter can't press it by accident.</summary>
    public bool Risky { get; init; }
    protected override Type StyleKeyOverride => typeof(Button);

    public Press(Stage stage, object content, Action click, IBrush back, IBrush hover, double height, bool gives = true, IBrush? edge = null)
    {
        (_stage, _back, _hover) = (stage, Of(back), Of(hover));
        (Content, Height, Background) = (content, height, back);
        (BorderThickness, BorderBrush) = (new Thickness(edge == null ? 0 : 1), edge);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = gives ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Center;
        CornerRadius = new CornerRadius(gives ? 13 : 10);
        Padding = new Thickness(16, 0);
        Cursor = new Cursor(StandardCursorType.Hand);
        // The theme would swap in its own colours.
        foreach (var key in new[] { "ButtonBackgroundPointerOver", "ButtonBackgroundPressed" }) Resources[key] = back;
        foreach (var key in new[] { "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed", "ButtonBorderBrushDisabled" }) Resources[key] = edge ?? Brushes.Transparent;
        Resources["ButtonBackgroundDisabled"] = back;
        // The theme has a movement of its own for a pressed button.
        (RenderTransform, Transitions) = (new MatrixTransform(Matrix.Identity), []);
        Click += (_, _) => click();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_stage == null) return; // still being made
        if (e.Property == IsPressedProperty || e.Property == IsPointerOverProperty) _stage.Touch(this, IsPointerOver, IsPressed);
    }

    static Color Of(IBrush b) => ((ISolidColorBrush)b).Color;

    /// <summary>0 is as it is, 1 is under the pointer.</summary>
    public void Lit(double much)
    {
        byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * much);
        // Seen through as in the lighter one, so that a clear button doesn't pass through grey.
        var from = _back.A == 0 ? new Color(0, _hover.R, _hover.G, _hover.B) : _back;
        var now = new Color(Mix(from.A, _hover.A), Mix(from.R, _hover.R), Mix(from.G, _hover.G), Mix(from.B, _hover.B));
        if (Background is ISolidColorBrush { Color: var c } && c == now) return;
        IBrush brush = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(now);
        // The theme takes the colours for these two states from here.
        (Resources["ButtonBackgroundPointerOver"], Resources["ButtonBackgroundPressed"], Background) = (brush, brush, brush);
        Shine?.Invoke(much);
    }
}

/// <summary>Words that change by passing the old ones out and the new ones in.</summary>
sealed class SwapText : Panel
{
    readonly Stage _stage;
    readonly TextBlock[] _blocks;
    int _front;
    string _text = "";

    public SwapText(Stage stage, Func<TextBlock> make)
    {
        _stage = stage;
        _blocks = [make(), make()];
        foreach (var b in _blocks) { b.VerticalAlignment = VerticalAlignment.Top; Children.Add(b); }
    }

    public string Text => _text;

    /// <param name="delay">Null changes the words at once, for when the whole control is on its way in.</param>
    public void Set(string text, IBrush ink, double? delay = 0)
    {
        var front = _blocks[_front];
        if (text == _text) { front.Foreground = ink; return; }
        _text = text;
        if (delay is not { } wait) { (front.Text, front.Foreground) = (text, ink); _blocks[1 - _front].Text = ""; return; }
        var old = front;
        _front = 1 - _front;
        front = _blocks[_front];
        _stage.Leave(old, () => { if (old != _blocks[_front]) old.Text = ""; });
        (front.Text, front.Foreground) = (text, ink);
        _stage.Arrive(front, wait + 0.07, 8);
    }
}

/// <summary>An on/off switch: green when on, and the knob springs across.</summary>
sealed class Knob : Control
{
    static readonly IBrush On_ = new SolidColorBrush(Color.FromRgb(52, 199, 89));
    readonly Spring _at = new(0, 0.32, 0.78);
    double _last;
    bool _running;

    public Knob() => (Width, Height, VerticalAlignment) = (46, 28, VerticalAlignment.Center);

    public bool On => _at.Target > 0.5;
    public void Set(bool on, bool animate)
    {
        if (!animate) { _at.Snap(on ? 1 : 0); InvalidateVisual(); return; }
        _at.Target = on ? 1 : 0;
        if (!_running && TopLevel.GetTopLevel(this) is { } top) { _running = true; _last = -1; Next(top); }
    }

    void Next(TopLevel top) => top.RequestAnimationFrame(t =>
    {
        if (_last >= 0) _at.Step(t.TotalSeconds - _last);
        _last = t.TotalSeconds;
        InvalidateVisual();
        if (_at.Moving) Next(top); else _running = false;
    });

    public override void Render(DrawingContext g)
    {
        double on = _at.Part, squash = Math.Min(Math.Abs(_at.Speed) * 0.5, 4);
        var track = new RoundedRect(new Rect(0.5, 0.5, 45, 27), 13.5);
        g.DrawRectangle(Ink.Track, null, track);
        using (g.PushOpacity(on)) g.DrawRectangle(On_, null, track);
        double w = 22 + squash, x = 3 + (40 - w) * Math.Clamp(_at.Value, -0.05, 1.05);
        var knob = new RoundedRect(new Rect(x, 3, w, 22), 11);
        g.DrawRectangle(Ink.White, null, knob);
    }
}

/// <summary>Makes the buttons and lists of the window.</summary>
sealed class Parts(Stage stage)
{
    static TextBlock Label(string text, double size, IBrush ink, FontWeight weight = FontWeight.SemiBold) =>
        new() { Text = text, FontSize = size, FontWeight = weight, Foreground = ink, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    public Press Primary(string text, Action click) => new(stage, Label(text, 15.5, Brushes.Black), click, Ink.Paper, Ink.White, 52);
    public Press Danger(string text, Action click) => new(stage, Label(text, 15.5, Ink.Red), click, Ink.Sheet, Ink.SheetLit, 52) { Risky = true };
    public Press Quiet(string text, Action click) => new(stage, Label(text, 13.5, Ink.Muted), click, Brushes.Transparent, Ink.Lift, 36) { Padding = new Thickness(10, 0), Margin = new Thickness(-10, 0), HorizontalAlignment = HorizontalAlignment.Left };

    /// <summary>A box to type in.</summary>
    public static TextBox Box(string hint)
    {
        var box = new TextBox
        {
            PlaceholderText = hint, SelectionBrush = Ink.Selected, Height = 52, FontSize = 15.5, Foreground = Ink.White, Background = Ink.Field,
            BorderThickness = new Thickness(1.5), BorderBrush = Brushes.Transparent, CornerRadius = new CornerRadius(13), Padding = new Thickness(16, 0), VerticalContentAlignment = VerticalAlignment.Center
        };
        foreach (var key in new[] { "TextControlBackgroundFocused", "TextControlBackgroundPointerOver", "TextControlBackgroundDisabled" }) box.Resources[key] = Ink.Field;
        foreach (var key in new[] { "TextControlBorderBrushPointerOver", "TextControlBorderBrushDisabled" }) box.Resources[key] = Brushes.Transparent;
        box.Resources["TextControlBorderBrushFocused"] = Ink.White;
        box.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(1.5);
        return box;
    }

    public static Grid Pair(Control a, Control b)
    {
        var g = new Grid { ColumnDefinitions = new("Auto,*,Auto") };
        Grid.SetColumn(b, 2);
        g.Children.AddRange([a, b]);
        return g;
    }

    /// <summary>A rounded panel of rows with hairlines between them.</summary>
    public static Border Group(params Control[] rows)
    {
        var list = new StackPanel();
        foreach (var r in rows)
        {
            if (list.Children.Count > 0) list.Children.Add(new Border { Height = 1, Background = Ink.Hairline, Margin = new Thickness(16, 0, 0, 0) });
            list.Children.Add(r);
        }
        return new Border { Background = Ink.Sheet, CornerRadius = new CornerRadius(13), ClipToBounds = true, Child = list };
    }

    /// <summary>A picture to press, with a line under it. It fills its frame, so its edges may be cut off.</summary>
    public StackPanel Picture(Avalonia.Media.Imaging.Bitmap? picture, string text, double height, Action click)
    {
        var shot = new Border { Height = height, Background = picture == null ? Ink.Sheet : new ImageBrush(picture) { Stretch = Stretch.UniformToFill }, CornerRadius = new CornerRadius(11) };
        // The picture covers the button, so the light goes over it.
        var light = new Border { Background = Ink.White, Opacity = 0, CornerRadius = new CornerRadius(11), IsHitTestVisible = false };
        var press = new Press(stage, new Panel { Children = { shot, light } }, click, Ink.Sheet, Ink.SheetLit, height + 2, edge: Ink.Hairline) { Shine = much => light.Opacity = 0.14 * much, CornerRadius = new CornerRadius(12), Padding = default, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(press, "Picture, " + text);
        var words = Label(text, 11.5, Ink.Muted, FontWeight.Medium);
        words.HorizontalAlignment = HorizontalAlignment.Center;
        return new StackPanel { Spacing = 5, Children = { press, words } };
    }

    public Press Small(string text, Action click) => new(stage, Label(text, 13, Brushes.Black), click, Ink.Paper, Ink.White, 32) { Padding = new Thickness(14, 0), CornerRadius = new CornerRadius(10) };

    /// <summary>The line under a walkthrough: a way out, how far it is, and on to the next.</summary>
    public (Grid Line, Press Skip, SwapText Count, SwapText NextWord, Press Next) Steps(Action skip, Action next)
    {
        SwapText Words(double size, FontWeight weight, IBrush ink) => new(stage, () => { var t = Label("", size, ink, weight); t.HorizontalAlignment = HorizontalAlignment.Center; return t; }) { VerticalAlignment = VerticalAlignment.Center };
        SwapText count = Words(13, FontWeight.Medium, Ink.Muted), word = Words(13, FontWeight.SemiBold, Brushes.Black);
        var go = Small("", next);
        go.Content = word;
        go.MinWidth = 72;
        var g = new Grid { ColumnDefinitions = new("*,Auto,*"), MinHeight = 36 };
        Grid.SetColumn(count, 1);
        Grid.SetColumn(go, 2);
        go.HorizontalAlignment = HorizontalAlignment.Right;
        var away = Quiet("Skip", skip);
        g.Children.AddRange([away, count, go]);
        return (g, away, count, word, go);
    }

    /// <summary>One line that asks something, with a quiet answer and a clear one.</summary>
    public Border Offer(string text, string no, Action onNo, string yes, Action onYes)
    {
        var small = Small(yes, onYes);
        var quiet = new Press(stage, Label(no, 13, Ink.Muted), onNo, Brushes.Transparent, Ink.Lift, 32) { Padding = new Thickness(12, 0), CornerRadius = new CornerRadius(10) };
        var g = new Grid { ColumnDefinitions = new("*,Auto,Auto"), ColumnSpacing = 4, Margin = new Thickness(16, 0, 9, 0) };
        Grid.SetColumn(quiet, 1);
        Grid.SetColumn(small, 2);
        g.Children.AddRange([Label(text, 14.5, Ink.White, FontWeight.Medium), quiet, small]);
        return new Border { Height = 50, Background = Ink.Sheet, CornerRadius = new CornerRadius(13), Child = g };
    }

    /// <summary>The small cross at the top right of the panel.</summary>
    public Press Close(Action click)
    {
        var cross = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M0,0 L9,9 M9,0 L0,9"), Stroke = Ink.Muted, StrokeThickness = 1.6, StrokeLineCap = PenLineCap.Round };
        var b = new Press(stage, cross, click, Brushes.Transparent, Ink.Lift, 28)
        {
            Width = 28, CornerRadius = new CornerRadius(14), Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 14, 26, 0), Focusable = false
        };
        AutomationProperties.SetName(b, "Close");
        return b;
    }

    public Press Choice(string text, bool chosen, Action click)
    {
        var tick = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M0,4.2 L3.8,8 L11,0"), Stroke = Ink.White, StrokeThickness = 2, StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center, Opacity = chosen ? 1 : 0
        };
        var row = Line(text, null, tick, click, 44);
        AutomationProperties.SetName(row, chosen ? $"{text}, chosen" : text);
        return row;
    }

    public Press Row(string text, Action click)
    {
        var arrow = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M0,0 L4.5,4.5 L0,9"), Stroke = Ink.Muted, StrokeThickness = 1.8, StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7
        };
        return Line(text, null, arrow, click, 46);
    }

    /// <param name="flip">Changes the setting, and says what it is afterwards.</param>
    public Press Switch(string text, string? detail, bool on, Func<bool, bool> flip)
    {
        var knob = new Knob();
        knob.Set(on, false);
        Press row = null!;
        void Name() => AutomationProperties.SetName(row, $"{text}, {(knob.On ? "on" : "off")}");
        row = Line(text, detail, knob, () => { knob.Set(flip(!knob.On), true); Name(); }, detail == null ? 48 : 58);
        Name();
        return row;
    }

    /// <summary>A switch for a change that takes Windows a moment: the knob moves at once, and goes back if the
    /// change didn't stick. It can't be flipped again until then.</summary>
    /// <param name="flip">Changes the setting, and says what it is afterwards.</param>
    public Press Switch(string text, string? detail, bool on, Func<bool, Task<bool>> flip)
    {
        var knob = new Knob();
        knob.Set(on, false);
        Press row = null!;
        bool busy = false;
        void Set(bool to) { knob.Set(to, true); AutomationProperties.SetName(row, $"{text}, {(to ? "on" : "off")}"); }
        row = Line(text, detail, knob, Flip, detail == null ? 48 : 58);
        AutomationProperties.SetName(row, $"{text}, {(on ? "on" : "off")}");
        async void Flip()
        {
            if (busy) return;
            busy = true;
            bool to = !knob.On;
            Set(to);
            try { bool now = await flip(to); if (now != knob.On) Set(now); }
            finally { busy = false; }
        }
        return row;
    }

    Press Line(string text, string? detail, Control end, Action click, double height)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        words.Children.Add(Label(text, 14.5, Ink.White, FontWeight.Medium));
        if (detail != null) words.Children.Add(Label(detail, 12, Ink.Muted, FontWeight.Normal));
        var g = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12 };
        Grid.SetColumn(end, 1);
        g.Children.AddRange([words, end]);
        return new Press(stage, g, click, Brushes.Transparent, Ink.Lift, height, gives: false);
    }
}
