using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FaceUnlock;

/// <summary>
/// Tells the sign at the top of the sign-in screen what the scan is doing. That sign is only for show and runs
/// as its own program: if it's slow, stuck or gone, the scan and the unlock carry on without noticing.
/// </summary>
public sealed class PillLink : IDisposable
{
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr handle, int mask, int flags);

    readonly AutoResetEvent _changed = new(false);
    volatile string _line = "look";
    volatile bool _done;
    volatile string _told = "";
    volatile bool _open;
    readonly Func<bool> _calm;
    readonly Thread _thread;

    /// <param name="calm">Whether animations are off for the person who locked the PC. Asked on another thread.</param>
    public PillLink(Func<bool>? calm = null)
    {
        _calm = calm ?? (() => false);
        _thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    /// <param name="resting">The camera is off.</param>
    public void Show(Watcher watch, bool resting = false)
    {
        string line = watch.State switch
        {
            WatchState.Passed => "yes",
            WatchState.Paused => "paused\tUse your PIN",
            _ when resting => "sleep",
            _ when watch.Armed == null => "rest",
            _ when watch.Refused => "no\t" + watch.Message,
            _ => watch.Scan == null ? "look" : "scan"
        };
        if (line == _line) return;
        Say(line);
    }

    public void Say(string line)
    {
        _line = line;
        // The last word goes out while the unlock does the rest of its work.
        if (line == "yes" && _open) _thread.Priority = ThreadPriority.AboveNormal;
        _changed.Set();
    }

    void Run()
    {
        try
        {
            // The add-on waits until everyone lets go of these pipes, so the other program must not get them.
            foreach (int which in new[] { -10, -11, -12 }) SetHandleInformation(GetStdHandle(which), 1 /* HANDLE_FLAG_INHERIT */, 0);
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, _calm() ? "--pill --calm" : "--pill")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            // It starts at the same moment as the models load. Those go first.
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            _open = true;
            string sent = "";
            while (!_done)
            {
                var line = _line;
                if (line != sent) { p.StandardInput.WriteLine(sent = line); p.StandardInput.Flush(); _told = sent; }
                _changed.WaitOne(500);
            }
            if (_line != sent) p.StandardInput.WriteLine(_line);
            p.StandardInput.Close();
        }
        catch (Exception e) { Store.Log("no sign on the sign-in screen: " + e.Message); }
    }

    /// <summary>
    /// Lets the last word get out before this program ends. It nearly always has by now. If not, a thousandth of a second
    /// is the most the unlock ever waits, and nothing at all when the sign isn't there yet.
    /// </summary>
    public void Flush()
    {
        long from = Stopwatch.GetTimestamp();
        while (_open && _told != _line && Stopwatch.GetElapsedTime(from).TotalMilliseconds < 1) Thread.Yield();
    }

    public void Dispose() { _done = true; _changed.Set(); }
}
