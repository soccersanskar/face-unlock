using System.Runtime.InteropServices;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// Windows' power mode (the same three as in its Settings), a Lenovo laptop's own mode where there is one, and performance mode.
/// None of them touches a power plan or the registry.
/// Performance mode takes the fastest mode, keeps the PC and its screen awake and holds the moving wallpaper still. All of that
/// ends when it's switched off, when the notch quits, or, after a crash, when it starts again.
/// </summary>
sealed partial class Shell
{
    static readonly Guid[] PowerModes = [new("961cc777-2547-4f9d-8174-7d86181b8a7a"), Guid.Empty, new("ded574b5-45a0-4f42-8737-46345c09c238")];

    [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid mode);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveOverlayScheme(Guid mode);

    static Guid? PowerModeNow()
    {
        try { return PowerGetEffectiveOverlayScheme(out var now) == 0 ? now : null; }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { return null; }
    }

    static bool TrySetPowerMode(Guid mode)
    {
        try { return PowerSetActiveOverlayScheme(mode) == 0; }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { return false; }
    }

    void ReadPowerMode()
    {
        // One between two of ours, as older versions of Windows have it, counts as balanced.
        _view.PowerMode = PowerModeNow() is { } now ? Array.IndexOf(PowerModes, now) is >= 0 and var i ? i : 1 : -1;
    }

    void SetPowerMode(int which)
    {
        if ((uint)which >= (uint)PowerModes.Length) return;
        // Who picks one by hand has finished with performance mode.
        if (_view.Boost) { _view.Boost = false; settings.BoostWas = ""; settings.Save(); StayUp(); }
        bool windows = TrySetPowerMode(PowerModes[which]);
        if (windows) { _view.PowerMode = which; _view.Flash(which); }
        if (!IsLenovo.Value) { if (!windows) Did("Your power plan doesn't allow that"); return; }
        SetLaptopMode(which, (done, _) =>
        {
            if (done && !windows) { _view.PowerMode = which; _view.Flash(which); }
            Did(done ? $"Laptop is on {LaptopModes[which]}" : "Only Windows' power mode changed");
        });
    }

    void SwitchBoost()
    {
        if (_view.Boost) { EndBoost(); Did("Performance mode is off"); }
        else
        {
            if (PowerModeNow() is { } was && TrySetPowerMode(PowerModes[2])) { settings.BoostWas = was.ToString(); settings.Save(); }
            _view.Boost = true;
            _view.Flash(2);
            StayUp();
            Did("Performance mode is on");
            if (IsLenovo.Value) SetLaptopMode(2, (done, was) => { if (done && _view.Boost) { settings.BoostLaptop = was + 1; settings.Save(); } });
        }
        ReadPowerMode();
    }

    /// <summary>Everything goes back to how it was.</summary>
    void EndBoost()
    {
        if (Guid.TryParse(settings.BoostWas, out var was)) TrySetPowerMode(was);
        if (settings.BoostLaptop is >= 1 and <= 3) { SetLaptopMode(settings.BoostLaptop - 1, (_, _) => { }); settings.BoostLaptop = 0; settings.Save(); }
        if (settings.BoostWas != "") { settings.BoostWas = ""; settings.Save(); }
        if (!_view.Boost) return;
        _view.Boost = false;
        StayUp();
    }

    /// <summary>Awake for as long as something asks for it.</summary>
    void StayUp() => SetThreadExecutionState(_view.Awake || _view.Boost || _view.Tape is Taping.On or Taping.Starting ? 0x80000003u : 0x80000000u);
}
