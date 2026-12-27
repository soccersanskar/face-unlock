using System.Runtime.InteropServices;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

// Delete or Backspace takes the widget or the clock under the pointer off the desktop. Widgets never take the keyboard,
// so the two keys are ours only while the pointer is on one that isn't locked and the desktop is in front. Never while
// another program is: there they belong to what is being typed.
sealed partial class Shell
{
    const int DeleteKey = 60, BackKey = 61, DeleteWatch = 61;
    bool _deleteKeys;

    bool DesktopInFront() => GetForegroundWindow() is var front && (front == _hwnd || ClassOf(front) is "Progman" or "WorkerW");

    (WidgetWindow? Widget, bool Clock) Pointed()
    {
        if (settings.WidgetsLocked || _locked || _menu || _view.Typing != null || !DesktopInFront()) return default;
        if (_widgets.Find(d => d.Hovered && !d.Goes) is { } widget) return (widget, false);
        return (null, !MovingDesk && _desks.Exists(PointerOn));
    }

    /// <summary>Takes the two keys, or gives them back. While they're taken it is looked again ten times a second.</summary>
    void ArmDelete()
    {
        var (widget, clock) = Pointed();
        bool want = widget != null || clock;
        if (want == _deleteKeys) return;
        _deleteKeys = want;
        if (want)
        {
            RegisterHotKey(_hwnd, DeleteKey, 0x4000, 0x2E);
            RegisterHotKey(_hwnd, BackKey, 0x4000, 0x08);
            SetTimer(_hwnd, DeleteWatch, 100u, 0);
        }
        else
        {
            UnregisterHotKey(_hwnd, DeleteKey);
            UnregisterHotKey(_hwnd, BackKey);
            KillTimer(_hwnd, DeleteWatch);
        }
    }

    void DeletePressed()
    {
        var (widget, clock) = Pointed();
        if (widget != null) DropWidget(widget.Is.Id, widget.Is.Kind);
        else if (clock) DropDesk();
        ArmDelete();
    }

    /// <summary>A click on the desktop's things is a click on the desktop, which then has the keyboard.</summary>
    void ToDesktop()
    {
        if (!settings.WidgetsLocked) SetForegroundWindow(GetShellWindow());
        ArmDelete();
    }

    [DllImport("user32.dll")] static extern nint GetShellWindow();
}
