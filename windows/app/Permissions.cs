using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Win32;

namespace FaceUnlock;

/// <summary>The face setup asks only for the camera. Everything else is asked for when a feature is switched on.</summary>
public sealed partial class SetupWindow
{
    /// <summary>After the welcome, one thing per screen: the camera switch only if it's off, then which camera only if there are several.</summary>
    void AskFirst()
    {
        if (_backend.CameraAllowed) ChooseThenEnrol(Welcome);
        else CameraPage();
    }

    /// <summary>Asks for the camera, and nothing else. Changes by itself when it was switched on in Windows' settings.</summary>
    void CameraPage()
    {
        See(SceneMode.Demo, 0);
        void On() { _backend.PermissionsSeen = true; ChooseThenEnrol(Welcome); }
        var row = new PermissionRow(_stage, _parts, "Camera", "To unlock with your face", _backend.OpenCameraSettings);
        row.Set(_backend.CameraAllowed, animate: false);
        Screen("Allow the camera", "Face unlock needs it to see you. Pictures are checked on this PC and never uploaded; your face is kept as numbers. Open goes to Windows' Camera settings: switch on Camera access and the one for desktop apps. You can skip and do it later.",
            row, _parts.Primary("Continue", On), _parts.Quiet("Skip", On));
        int mine = _screen;
        var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.7) };
        look.Tick += (_, _) => { if (mine != _screen || !IsVisible) look.Stop(); else row.Set(_backend.CameraAllowed, animate: true); };
        look.Start();
    }
}

/// <summary>What it is, what it's for, and a tick or the button that opens Windows' settings.</summary>
sealed class PermissionRow : Border
{
    readonly Stage _stage;
    readonly SwapText _words;
    readonly Control _tick;
    readonly Press _open;
    readonly string _for;
    bool? _on;

    public PermissionRow(Stage stage, Parts parts, string name, string what, Action open)
    {
        (_stage, _for) = (stage, what);
        Background = Ink.Sheet;
        CornerRadius = new CornerRadius(13);
        Height = 66;
        Padding = new Thickness(14, 0);
        var icon = new Border
        {
            Width = 38, Height = 38, CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center,
            Background = new LinearGradientBrush { StartPoint = new(0.32, 0, RelativeUnit.Relative), EndPoint = new(0.68, 1, RelativeUnit.Relative), GradientStops = { new(Color.FromRgb(0x6D, 0xB3, 0xFF), 0), new(Color.FromRgb(0x2A, 0x6D, 0xF5), 1) } },
            Child = Drawn("M1.8,3.6 L5.3,3.6 L7.1,0.9 L11.5,0.9 L13.3,3.6 L16.8,3.6 A1.8,1.8 0 0 1 18.6,5.4 L18.6,13.8 A1.8,1.8 0 0 1 16.8,15.6 L1.8,15.6 A1.8,1.8 0 0 1 0,13.8 L0,5.4 A1.8,1.8 0 0 1 1.8,3.6 Z M9.3,6 A3.3,3.3 0 1 1 9.29,6 Z", Ink.White, 1.6)
        };
        _words = new SwapText(stage, () => new TextBlock { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1, Children = { new TextBlock { Text = name, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Ink.White }, _words } };
        _tick = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { Drawn("M0,4.2 L3.8,8 L11,0", Green, 2), new TextBlock { Text = "Allowed", FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Green, VerticalAlignment = VerticalAlignment.Center } }
        };
        _open = parts.Small("Open", open);
        _open.HorizontalAlignment = HorizontalAlignment.Right;
        AutomationProperties.SetName(_open, "Open Windows' camera settings");
        var end = new Panel { VerticalAlignment = VerticalAlignment.Center, Children = { _tick, _open } };
        var g = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 14, Children = { icon, text, end } };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(end, 2);
        Child = g;
    }

    static readonly IBrush Green = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromRgb(0x5F, 0xE5, 0x8C)), Amber = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0xB7, 0x6B));

    static Avalonia.Controls.Shapes.Path Drawn(string data, IBrush ink, double wide) => new()
    {
        Data = Geometry.Parse(data), Stroke = ink, StrokeThickness = wide, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };

    public void Set(bool on, bool animate)
    {
        if (_on == on) return;
        _on = on;
        _words.Set(on ? _for : "Switched off in Windows' settings", on ? Ink.Soft : Amber, animate ? 0 : null);
        Control comes = on ? _tick : _open, goes = on ? _open : _tick;
        _open.IsHitTestVisible = _open.Focusable = !on;
        comes.IsVisible = true;
        if (!animate) { goes.IsVisible = false; return; }
        _stage.Arrive(comes, 0.08, 6);
        _stage.Leave(goes, () => { if (_on == on) goes.IsVisible = false; });
    }
}

/// <summary>What this window has to know about it from Windows.</summary>
static class Allowing
{
    /// <summary>
    /// Windows' three switches for it: for the whole PC, for the person's apps, and for desktop apps. Those of the person at the
    /// desktop, even when another administrator approved this app.
    /// </summary>
    public static bool Camera(string? sid)
    {
        const string Store = @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam";
        static bool Denied(RegistryHive hive, string path)
        {
            try { using var all = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64); using var k = all.OpenSubKey(path); return k?.GetValue("Value") is "Deny"; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
        }
        return !Denied(RegistryHive.LocalMachine, Store) && (sid == null || !Denied(RegistryHive.Users, $@"{sid}\{Store}") && !Denied(RegistryHive.Users, $@"{sid}\{Store}\NonPackaged"));
    }

    // Through Explorer, so that it opens for the person and not for the administrator.
    public static void OpenCamera() => System.Diagnostics.Process.Start("explorer.exe", "ms-settings:privacy-webcam")?.Dispose();
}
