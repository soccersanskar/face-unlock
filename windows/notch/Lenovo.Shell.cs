using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace FaceUnlock.Notch;

// A Lenovo gaming laptop keeps a mode of its own beside Windows' (Fn+Q, with the light in the power button). Switching it
// takes an administrator, so the setup made a task for each of the three, which the signed-in user may start and which does that one thing:
// no driver, only the interface Lenovo itself put into Windows. The task ends with 10 plus the mode it found.
sealed partial class Shell
{
    static readonly string[] LaptopModes = ["Quiet", "Balance", "Performance"];
    static readonly Lazy<bool> IsLenovo = new(() =>
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return (k?.GetValue("SystemManufacturer") as string)?.StartsWith("LENOVO", StringComparison.OrdinalIgnoreCase) == true;
    });
    readonly object _laptopTurn = new();

    /// <summary>Switches the laptop's own mode, 0 to 2, and says how that went. Gives back the mode it was in, or -1.</summary>
    void SetLaptopMode(int which, Action<bool, int> then)
    {
        var t = new Thread(() =>
        {
            int result = -1;
            lock (_laptopTurn) result = RunTask($"FaceNotch power {which + 1}");
            bool done = result is >= 10 and < 300;
            // 255 is a mode they made themselves in Lenovo's app. Balance is the nearest to come back to.
            Later(() => then(done, done && result - 10 is >= 1 and <= 3 ? result - 11 : done ? 1 : -1));
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.MTA);
        t.Start();
    }

    /// <summary>What the task ended with, or -1 if it isn't there or didn't run.</summary>
    static int RunTask(string name)
    {
        try
        {
            if (Type.GetTypeFromProgID("Schedule.Service") is not { } type) return -1;
            dynamic service = Activator.CreateInstance(type)!;
            service.Connect();
            dynamic task = service.GetFolder(@"\").GetTask(name);
            task.Run(null);
            var waited = Stopwatch.StartNew();
            Thread.Sleep(300);
            // 4 is running, 2 is waiting to.
            while ((int)task.State is 4 or 2 && waited.Elapsed < TimeSpan.FromSeconds(12)) Thread.Sleep(200);
            return (int)task.State is 4 or 2 ? -1 : (int)task.LastTaskResult;
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return -1; }
    }
}
