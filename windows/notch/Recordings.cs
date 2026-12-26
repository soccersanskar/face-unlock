using System.Runtime.InteropServices;

namespace FaceUnlock.Notch;

/// <summary>The programs that record from a microphone (1) or play something (0) right now, from Windows' own list of audio sessions.</summary>
static class Recordings
{
    public static List<string> Now(int way = 1)
    {
        var found = new List<string>();
        try
        {
            Apps.EachSession(way, session =>
            {
                if (session is Apps.IControl control && control.GetState(out int state) == 0 && state == Apps.Playing
                    && control.GetProcessId(out int process) >= 0 && Sensors.ProgramOf(process) is { } path && !found.Contains(path)) found.Add(path);
                return false;
            });
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { } // a microphone that is pulled out halfway
        return found;
    }
}

/// <summary>The programs that use a camera right now. Windows tells whenever that changes, so nothing has to be asked for.</summary>
static class Cameras
{
    [ComImport, Guid("d0cef145-b3f4-4340-a2e5-7a5080ca05cb"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMonitor { [PreserveSig] int Start(); [PreserveSig] int Stop(); }
    [ComImport, Guid("de5072ee-dbe3-46dc-8a87-b6f631194751"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IHeard { [PreserveSig] int OnActivitiesReport(IReports reports); }
    [ComImport, Guid("683f7a5e-4a19-43cd-b1a9-dbf4ab3f7777"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IReports { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetActivityReport(int i, out IReport report); }
    [ComImport, Guid("3e8c4be1-a8c2-4528-90de-2851bde5fead"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IReport
    {
        [PreserveSig] int GetFriendlyName(nint name, int room, out int length);
        [PreserveSig] int GetSymbolicLink(nint link, int room, out int length);
        [PreserveSig] int GetProcessCount(out int n);
        [PreserveSig] int GetProcessActivity(int i, out IUser user);
    }
    [ComImport, Guid("39dc7f4a-b141-4719-813c-a7f46162a2b8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUser { [PreserveSig] int GetProcessId(out int id); [PreserveSig] int GetStreamingState(out int streams); }
    [DllImport("mfsensorgroup.dll")] static extern int MFCreateSensorActivityMonitor(IHeard heard, out IMonitor monitor);

    [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);

    static volatile int[] _users = [];
    static IMonitor? _monitor;
    static readonly Heard Ear = new();
    static bool _tried;

    [ComVisible(true)]
    sealed class Heard : IHeard
    {
        // Each report has all cameras, as they are now.
        public int OnActivitiesReport(IReports reports)
        {
            try
            {
                var users = new List<int>();
                reports.GetCount(out int cameras);
                for (int i = 0; i < cameras; i++)
                {
                    if (reports.GetActivityReport(i, out var camera) != 0) continue;
                    camera.GetProcessCount(out int n);
                    for (int j = 0; j < n; j++)
                        if (camera.GetProcessActivity(j, out var user) == 0 && user.GetStreamingState(out int streams) == 0 && streams != 0 && user.GetProcessId(out int id) == 0) users.Add(id);
                }
                _users = [.. users];
            }
            catch (Exception e) when (e is COMException or InvalidCastException) { }
            return 0;
        }
    }

    public static IEnumerable<string> Now()
    {
        if (!_tried)
        {
            _tried = true;
            // Older versions of Windows don't have it. They still write the list.
            try { if (MFStartup(0x20070, 0) == 0 && MFCreateSensorActivityMonitor(Ear, out var made) == 0 && made.Start() == 0) { _monitor = made; AppDomain.CurrentDomain.ProcessExit += (_, _) => Stop(); } }
            catch (Exception e) when (e is COMException or InvalidCastException or DllNotFoundException or EntryPointNotFoundException) { }
        }
        return _users.Select(Sensors.ProgramOf).OfType<string>();
    }

    /// <summary>Before the notch closes, so that nothing is told to it any more.</summary>
    static void Stop() { _monitor?.Stop(); _monitor = null; }
}
