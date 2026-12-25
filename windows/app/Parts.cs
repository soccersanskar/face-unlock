using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace FaceUnlock;

/// <summary>Black glass with a silver edge, lit from above, like the app icon. Red is only for a real problem.</summary>
static class Ink
{
    public static readonly IBrush White = Brushes.White, Muted = new SolidColorBrush(Color.FromRgb(152, 154, 162)),
        Hairline = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)), Lift = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)),
        Selected = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
        Red = new SolidColorBrush(Color.FromRgb(255, 105, 97));
    public static readonly IBrush
        Paper = Down(Color.FromRgb(19, 19, 22), Color.FromRgb(4, 4, 5)),
        Title = Down(Colors.White, Color.FromRgb(196, 199, 207)),
        Glass = Down(Color.FromRgb(38, 39, 44), Color.FromRgb(21, 21, 24)), GlassLit = Down(Color.FromRgb(50, 51, 57), Color.FromRgb(29, 29, 33)),
        Well = Down(Color.FromRgb(11, 11, 13), Color.FromRgb(20, 20, 23)),
        Edge = Down(Color.FromArgb(120, 196, 199, 207), Color.FromArgb(34, 196, 199, 207)),
        Silver = Down(Colors.White, Color.FromRgb(205, 208, 215)), SilverLit = Down(Colors.White, Color.FromRgb(228, 230, 235)),
        SilverEdge = Down(Colors.White, Color.FromRgb(150, 153, 161));

    /// <summary>A soft change from one colour at the top to another at the bottom.</summary>
    static IBrush Down(Color top, Color bottom) => new LinearGradientBrush
    {
        StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative), GradientStops = { new(top, 0), new(bottom, 1) }
    }.ToImmutable();
}

/// <summary>A button that gives a little under the finger and brightens when pointed at.</summary>
sealed class Press : Button
{
    readonly Stage _stage;
    readonly IBrush _back, _hover;
    readonly bool _gives;
    /// <summary>Never gets the focus by itself, so that Enter can't press it by accident.</summary>
    public bool Risky { get; init; }
    protected override Type StyleKeyOverride => typeof(Button);

    public Press(Stage stage, object content, Action click, IBrush back, IBrush hover, double height, bool gives = true, IBrush? edge = null)
    {
        (_stage, _back, _hover, _gives) = (stage, back, hover, gives);
        (Content, Height, Background) = (content, height, back);
        (BorderThickness, BorderBrush) = (new Thickness(edge == null ? 0 : 1), edge);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = gives ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Center;
        CornerRadius = new CornerRadius(gives ? height / 2 : 0);
        Padding = new Thickness(16, 0);
        Cursor = new Cursor(StandardCursorType.Hand);
        Transitions = [new Avalonia.Animation.BrushTransition { Property = BackgroundProperty, Duration = TimeSpan.FromMilliseconds(140) }];
        // The theme would swap in its own colours.
        foreach (var key in new[] { "ButtonBackgroundPointerOver", "ButtonBackgroundPressed" }) Resources[key] = hover;
        foreach (var key in new[] { "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed", "ButtonBorderBrushDisabled" }) Resources[key] = edge ?? Brushes.Transparent;
        Resources["ButtonBackgroundDisabled"] = back;
        Click += (_, _) => click();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_stage == null) return; // still being made
        if (e.Property == IsPressedProperty && _gives) _stage.Press(this, IsPressed);
        if (e.Property == IsPointerOverProperty) Background = IsPointerOver ? _hover : _back;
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

/// <summary>An on/off switch: white when on, and the knob springs across.</summary>
sealed class Knob : Control
{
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
        g.DrawRectangle(Ink.Well, new Pen(Ink.Edge), track);
        using (g.PushOpacity(on)) g.DrawRectangle(Ink.Silver, null, track);
        double w = 22 + squash, x = 3 + (40 - w) * Math.Clamp(_at.Value, -0.05, 1.05);
        var knob = new RoundedRect(new Rect(x, 3, w, 22), 11);
        g.DrawRectangle(Ink.Silver, null, knob);
        using (g.PushOpacity(on)) g.DrawRectangle(Ink.Glass, null, knob);
    }
}

/// <summary>Shows how far the setup is: the current step is a longer pill.</summary>
sealed class Steps : Control
{
    const int Count = 4;
    readonly Spring _at = new(0), _show = new(0, 0.35, 1, fade: true);
    double _last;
    bool _running;

    public Steps() => (Height, IsHitTestVisible) = (8, false);

    /// <summary>-1 hides it.</summary>
    public void Go(int step)
    {
        if (step >= 0 && _show.Target < 0.5 && _show.Value < 0.05) _at.Snap(step);
        if (step >= 0) _at.Target = step;
        _show.Target = step >= 0 ? 1 : 0;
        if (!_running && TopLevel.GetTopLevel(this) is { } top) { _running = true; _last = -1; Next(top); }
    }

    void Next(TopLevel top) => top.RequestAnimationFrame(t =>
    {
        double dt = _last < 0 ? 0 : t.TotalSeconds - _last;
        _last = t.TotalSeconds;
        _at.Step(dt);
        _show.Step(dt);
        InvalidateVisual();
        if (_at.Moving || _show.Moving) Next(top); else _running = false;
    });

    public override void Render(DrawingContext g)
    {
        if (_show.Part < 0.01) return;
        double Near(int i) => Math.Max(0, 1 - Math.Abs(_at.Value - i));
        double width = Enumerable.Range(0, Count).Sum(i => 6 + 16 * Near(i)) + 7 * (Count - 1), x = (Bounds.Width - width) / 2;
        for (int i = 0; i < Count; i++)
        {
            double w = 6 + 16 * Near(i), light = Math.Max(Near(i), i < _at.Value ? 0.55 : 0.22);
            g.DrawRectangle(new SolidColorBrush(Colors.White, light * _show.Part), null, new RoundedRect(new Rect(x, 1, w, 6), 3));
            x += w + 7;
        }
    }
}

/// <summary>Makes the buttons and lists of the window.</summary>
sealed class Parts(Stage stage)
{
    static TextBlock Label(string text, double size, IBrush ink, FontWeight weight = FontWeight.SemiBold) =>
        new() { Text = text, FontSize = size, FontWeight = weight, Foreground = ink, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    public Press Primary(string text, Action click) => new(stage, Label(text, 15.5, Brushes.Black), click, Ink.Silver, Ink.SilverLit, 50, edge: Ink.SilverEdge);
    public Press Danger(string text, Action click) => new(stage, Label(text, 15.5, Ink.Red), click, Ink.Glass, Ink.GlassLit, 50, edge: Ink.Edge) { Risky = true };
    public Press Quiet(string text, Action click) => new(stage, Label(text, 13.5, Ink.Muted), click, Brushes.Transparent, Ink.Lift, 34) { Padding = new Thickness(4, 0) };

    /// <summary>A box to type in.</summary>
    public static TextBox Box(string hint)
    {
        var box = new TextBox
        {
            PlaceholderText = hint, SelectionBrush = Ink.Selected, Height = 50, FontSize = 15, Foreground = Ink.White, Background = Ink.Well,
            BorderThickness = new Thickness(1), BorderBrush = Ink.Edge, CornerRadius = new CornerRadius(25), Padding = new Thickness(20, 0), VerticalContentAlignment = VerticalAlignment.Center
        };
        foreach (var key in new[] { "TextControlBackgroundFocused", "TextControlBackgroundPointerOver", "TextControlBackgroundDisabled" }) box.Resources[key] = Ink.Well;
        foreach (var key in new[] { "TextControlBorderBrushPointerOver", "TextControlBorderBrushDisabled" }) box.Resources[key] = Ink.Edge;
        box.Resources["TextControlBorderBrushFocused"] = Ink.SilverEdge;
        box.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(1.5);
        return box;
    }

    public static Grid Pair(Control a, Control b)
    {
        var g = new Grid { ColumnDefinitions = new("*,8,*") };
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
        return new Border { Background = Ink.Glass, BorderBrush = Ink.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(16), ClipToBounds = true, Child = list };
    }

    /// <summary>A picture to press, with a line under it. It fills its frame, so its edges may be cut off.</summary>
    public StackPanel Picture(Avalonia.Media.Imaging.Bitmap? picture, string text, double height, Action click)
    {
        var press = new Press(stage, new Border { Height = height, Background = picture == null ? Ink.Well : new ImageBrush(picture) { Stretch = Stretch.UniformToFill }, CornerRadius = new CornerRadius(11) },
            click, Ink.Well, Ink.Well, height + 2, edge: Ink.Edge) { CornerRadius = new CornerRadius(12), Padding = default, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(press, "Picture, " + text);
        var words = Label(text, 11.5, Ink.Muted, FontWeight.Medium);
        words.HorizontalAlignment = HorizontalAlignment.Center;
        return new StackPanel { Spacing = 5, Children = { press, words } };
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
