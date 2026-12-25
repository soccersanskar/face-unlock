using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FaceUnlock;

/// <summary>
/// Tells the face at the top of the sign-in screen what the scan is doing. That face is only for show and runs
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

    public PillLink() => new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();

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
        _line = line;
        _changed.Set();
    }

    void Run()
    {
        try
        {
            // The add-on waits until everyone lets go of these pipes, so the other program must not get them.
            foreach (int which in new[] { -10, -11, -12 }) SetHandleInformation(GetStdHandle(which), 1 /* HANDLE_FLAG_INHERIT */, 0);
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--pill")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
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
        catch (Exception e) { Store.Log("no face on the sign-in screen: " + e.Message); }
    }

    /// <summary>Gives the last word a moment to arrive before this program ends.</summary>
    public void Flush() { for (int i = 0; i < 20 && _told != _line; i++) Thread.Sleep(3); }

    public void Dispose() { _done = true; _changed.Set(); }
}
