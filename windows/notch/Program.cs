using System.Diagnostics;

namespace FaceUnlock.Notch;

static class Program
{
    const string TaskName = "FaceUnlock notch";

    /// <summary>
    /// No arguments: starts, unless it was switched off. This is what Windows runs at sign-in.
    /// --startup: from Windows' list of startup apps, where it ends at once if it runs already. --show: from the Start menu, switches it on again. --restart: waits for the running one to stop first. --claude and --claude-status: a message from Claude Code. --permissions: from the app's setup, only the page that asks for them. --install and --uninstall: for the installer, as administrator.
    /// </summary>
    [STAThread]
    static int Main(string[] args)
    {
        // Whatever the notch or its dock opens takes over this folder, and a program holds the folder it works in. Left at the
        // notch's own, an update couldn't replace it for as long as one of those programs ran.
        try { Environment.CurrentDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        if (args is ["--claude"]) return Edition.Ai ? Claude.Hook() : 0;
        if (args is [Claude.StatusFlag]) return Claude.Status();
        if (args.Contains("--install")) return Install() ? 0 : 1;
        if (args.Contains("--uninstall")) { Claude.Connect(false, ""); Claude.StatusLine(false, ""); Leave(); Shell.PutAllBack(); Startup.List(false); return Schtasks("/delete", "/tn", TaskName, "/f"); }
        bool show = args.Contains("--show");
        var settings = Settings.Load();
        if (args.Contains("--permissions")) return Shell.AskOnly(settings);
        if (show && (!settings.StartWithWindows || Startup.Refused)) { settings.StartWithWindows = true; settings.Save(); Startup.List(true, true); }
        // Windows' own list of startup apps has the same switch.
        else if (settings.StartWithWindows && Startup.Refused) { settings.StartWithWindows = false; settings.Save(); }
        // "Restart" in the menu, and the watcher after a crash: it was running, whatever Windows' sign-in is to do.
        if (!settings.StartWithWindows && !args.Contains("--restart")) { Leave(); return 0; }
        using var only = new Mutex(true, @"Local\FaceUnlockNotch", out bool first);
        if (!first && args.Contains("--restart"))
            try { first = only.WaitOne(8000); } catch (AbandonedMutexException) { first = true; }
        if (!first)
        {
            if (show) Native.PostMessageW(Native.FindWindowW(Shell.ClassName, null), Shell.ShowMessage, 0, 0);
            return 0;
        }
        Startup.Mark("ready");
        // With the dock off nothing else would look for a taskbar that was left away, as after the power failed.
        if (!settings.Dock) Taskbar.Recover();
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { Crash.Note(e.ExceptionObject); Leave(); };
        new Shell(settings).Run(show);
        return 0;
    }

    /// <summary>Windows' own sounds, pop-ups and taskbar are back once the notch is gone.</summary>
    static void Leave() { PointerSwap.GiveBack(); Chime.GiveBack(); Hush.GiveBack(true); Taskbar.Recover(); }

    /// <summary>
    /// A task that runs at sign-in, because Windows holds back ordinary startup apps until the desktop has settled. It runs the
    /// starter, which has the closed notch on screen while .NET is still loading.
    /// It runs as whoever signs in, without administrator rights.
    /// </summary>
    static bool Install()
    {
        var exe = System.Security.SecurityElement.Escape(Path.Combine(AppContext.BaseDirectory, Startup.Starter));
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <Triggers><LogonTrigger><Enabled>true</Enabled></LogonTrigger></Triggers>
              <Principals><Principal id="A"><GroupId>S-1-5-32-545</GroupId><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
                <RestartOnFailure><Interval>PT1M</Interval><Count>3</Count></RestartOnFailure>
              </Settings>
              <Actions Context="A"><Exec><Command>"{exe}"</Command></Exec></Actions>
            </Task>
            """;
        // The app's own folder, because only administrators can change files there.
        var file = Path.Combine(AppContext.BaseDirectory, "notch-task.xml");
        File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
        try { return Schtasks("/create", "/tn", TaskName, "/xml", file, "/f") == 0; }
        finally { File.Delete(file); }
    }

    static int Schtasks(params string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe")) { CreateNoWindow = true, UseShellExecute = false };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        if (p.WaitForExit(15000)) return p.ExitCode;
        p.Kill();
        return -1;
    }
}
