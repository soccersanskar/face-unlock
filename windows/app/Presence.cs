using System.Runtime.InteropServices;

namespace FaceUnlock;

/// <summary>
/// Notices that someone is at a locked PC. Windows doesn't promise that any one of these signs works on the
/// sign-in screen, so it watches several. It only learns that some key is down, and never looks at which one.
/// </summary>
public sealed class Presence : IDisposable
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Spot p);
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(int flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetUserObjectInformationW(IntPtr o, int index, System.Text.StringBuilder text, int bytes, out int needed);
    [StructLayout(LayoutKind.Sequential)] record struct Spot(int X, int Y);

    readonly Func<double> _now;
    readonly CancellationTokenSource _stop = new();
    double _last;
    volatile string _how = "a key or the mouse before the camera started";

    /// <summary>When someone last touched the PC, on the caller's clock.</summary>
    public double Last => Volatile.Read(ref _last);
    public string How => _how;

    public Presence(Func<double> now)
    {
        _now = now;
        _last = now() - Math.Min(Win.SecondsSinceInput(), 1e6);
        new Thread(Poll) { IsBackground = true }.Start();
        new Thread(Listen) { IsBackground = true }.Start();
    }

    void Mark(string how) { _how = how; Volatile.Write(ref _last, _now()); }

    void Poll()
    {
        GetCursorPos(out var at);
        double idle = Win.SecondsSinceInput();
        var clock = DateTime.UtcNow;
        for (int k = 1; k < 255; k++) GetAsyncKeyState(k); // forget what was pressed to lock the PC
        while (!_stop.IsCancellationRequested)
        {
            Thread.Sleep(50);
            FollowScreen();
            bool key = false;
            for (int k = 1; k < 255; k++) key |= GetAsyncKeyState(k) != 0;
            double was = idle;
            idle = Win.SecondsSinceInput();
            var time = DateTime.UtcNow;
            if ((time - clock).TotalSeconds > 5) Mark("the PC waking up");
            else if (key) Mark("a key or button");
            else if (GetCursorPos(out var spot) && spot != at) { at = spot; Mark("the mouse"); }
            else if (idle < was) Mark("some other input");
            clock = time;
        }
    }

    IntPtr _desktop;
    string _name = "";

    // The clock picture and the sign-in screen can be on different desktops, and keys only show on the one in front.
    void FollowScreen()
    {
        var front = OpenInputDesktop(0, false, 0x10000000 /* GENERIC_ALL */);
        if (front == IntPtr.Zero) return;
        var name = new System.Text.StringBuilder(64);
        GetUserObjectInformationW(front, 2 /* UOI_NAME */, name, 128, out _);
        if (name.ToString() == _name || !SetThreadDesktop(front)) { CloseDesktop(front); return; }
        if (_desktop != IntPtr.Zero) CloseDesktop(_desktop);
        (_desktop, _name) = (front, name.ToString());
        Store.Log("in front: " + _name);
    }

    // The add-on sends a character when someone chooses the face option.
    void Listen()
    {
        using var input = Console.OpenStandardInput();
        while (!_stop.IsCancellationRequested && input.ReadByte() >= 0) Mark("the face option");
    }

    public void Dispose() => _stop.Cancel();
}
