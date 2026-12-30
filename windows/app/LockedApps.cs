using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace FaceUnlock;

/// <summary>Choosing the apps that ask for a face. Anything that would get around a locked app asks first too.</summary>
public sealed partial class SetupWindow
{
    bool _proven;

    /// <summary>Goes on at once while nothing is locked. Otherwise only once this window has seen its owner.</summary>
    void Proven(Action then, Action back)
    {
        if (_proven || _backend.Apps.Apps.Count == 0) then();
        else _ = Prove(() => { _proven = true; then(); }, back);
    }

    async Task Prove(Action then, Action back)
    {
        _stop.Cancel();
        var stop = _stop = new CancellationTokenSource();
        See(SceneMode.Waiting, 0);
        Screen("First, is it you?", "Just look at the camera.", _parts.Primary("Use password", () => { stop.Cancel(); ProveByPassword(then, back); }),
            _parts.Quiet("Cancel", () => { stop.Cancel(); back(); }));
        int mine = _screen;
        var faces = _backend.Faces;
        ScanState? seen;
        try { seen = await FaceCheck.Look(faces, _backend.ModelDir, said => Dispatcher.UIThread.Post(() => { if (mine == _screen) Tell(said); }), stop.Token); }
        catch (OperationCanceledException) { return; }
        catch (Exception e) { _log.Add("problem: " + e.Message); seen = null; }
        if (stop.IsCancellationRequested || mine != _screen) return;
        if (seen == ScanState.Passed) { then(); return; }
        See(SceneMode.Small, 0);
        _scene.Shake();
        Screen(seen == null ? "The camera isn't available" : "That didn't look like you", "Try again, or use your Windows password.",
            _parts.Primary("Try again", () => _ = Prove(then, back)), _parts.Quiet("Use password", () => ProveByPassword(then, back)), _parts.Quiet("Cancel", back));
    }

    void ProveByPassword(Action then, Action back)
    {
        See(SceneMode.Key, _backend.IsOn ? 1 : 0);
        var box = Parts.Box("Windows password");
        box.PasswordChar = '●';
        Press go = null!;
        async void Check()
        {
            var typed = box.Text ?? "";
            box.IsEnabled = go.IsEnabled = false;
            string? problem;
            try { problem = await Task.Run(() => _backend.CheckPassword(typed)); }
            catch (Exception e) { problem = e.Message; }
            box.Text = "";
            box.IsEnabled = go.IsEnabled = true;
            if (problem == null) { then(); return; }
            _scene.Shake();
            _stage.Shake(box);
            Tell(problem, problem: true);
            box.Focus();
        }
        go = _parts.Primary("Continue", Check);
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter && go.IsEnabled) Check(); };
        Screen("Your Windows password", "Not your PIN.", box, go, _parts.Quiet("Cancel", back));
    }

    void LockedApps()
    {
        if (_backend.NoAppLock is { } why) { SeeHome(); Screen("Locked apps", why, _parts.Quiet(Out, Home)); return; }
        Proven(() => AppList(0), Home);
    }

    const int AppsShown = 5;

    void AppList(int from)
    {
        SeeHome();
        var list = _backend.Apps;
        var all = list.Apps.Concat(_backend.RunningApps.Where(a => !list.Has(a.Exe))).ToList();
        if (from >= all.Count) from = 0;
        Control Switch(LockedApp app) => _parts.Switch(app.Name, null, list.Has(app.Exe), async on =>
        {
            await Write(() => Lock(app, on));
            return _backend.Apps.Has(app.Exe);
        });
        var actions = new List<Control>();
        if (all.Count > 0) actions.Add(Parts.Group([.. all.Skip(from).Take(AppsShown).Select(Switch)]));
        var rows = new List<Control> { _parts.Row("Choose another app", () => _ = ChooseApp()), _parts.Row("Ask again: " + AppLockList.Said(list.Away), AskAgain) };
        if (all.Count > AppsShown) rows.Insert(0, _parts.Row("More apps", () => AppList(from + AppsShown)));
        actions.Add(Parts.Group([.. rows]));
        actions.Add(_parts.Quiet(Out, Home));
        Screen("Locked apps", "These only open for your face or your password. It stops someone at your unlocked PC, but it doesn't encrypt anything.", [.. actions]);
    }

    void Lock(LockedApp app, bool on)
    {
        var list = _backend.Apps;
        list.Apps.RemoveAll(a => a.Exe.Equals(app.Exe, StringComparison.OrdinalIgnoreCase));
        if (on) list.Apps.Add(app);
        _backend.Apps = list;
        // Setting this up is the proof: the window stays trusted until it closes.
        _proven = true;
    }

    async Task ChooseApp()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Choose an app to lock",
            FileTypeFilter = [new FilePickerFileType("Apps") { Patterns = ["*.exe"] }]
        });
        if (files.Count == 0 || files[0].TryGetLocalPath() is not { } path) return;
        var exe = Path.GetFileName(path).ToLowerInvariant();
        if (!Desktop.MayLock(exe)) { Say("That one can't be locked", "It's part of Windows or of FaceNotch.", problem: true); return; }
        Try(() => { Lock(new(exe, Desktop.NameOf(path)), true); AppList(0); });
    }

    void AskAgain()
    {
        SeeHome();
        var list = _backend.Apps;
        Screen("Ask again", "A locked app always asks again after your PC was locked or slept.",
            Parts.Group([.. AppLockList.Choices.Select(c => _parts.Choice(AppLockList.Said(c), list.Away == c, () => Try(() => { list.Away = c; _backend.Apps = list; AppList(0); })))]),
            _parts.Quiet("Back", () => AppList(0)));
    }
}
