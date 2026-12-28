using OpenCvSharp;

namespace FaceUnlock;

/// <summary>One look at who is in front of the camera, with the same rules as the lock screen.</summary>
static class FaceCheck
{
    /// <summary>Passed, Rejected (someone else, or it couldn't tell) or NoFace. Null when there is no camera.
    /// The camera is on only while this runs.</summary>
    public static Task<ScanState?> Look(IReadOnlyList<Templates> faces, string models, Action<string> say, CancellationToken stop) => Task.Run<ScanState?>(() =>
    {
        using var engine = new FaceEngine(models);
        var saved = Cameras.Find(faces[0].Camera);
        using var cap = CameraLoop.Open(saved)
            ?? CameraLoop.Open(saved with { Backend = saved.Backend == "MSMF" ? "DSHOW" : "MSMF" });
        if (cap == null) return null;
        Scanner? scan = null;
        string said = "";
        CameraLoop.Run(cap, engine, (_, o) =>
        {
            scan ??= new Scanner(faces, o.Time);
            scan.Feed(o);
            if (scan.Message != said) say(said = scan.Message);
            return scan.State == ScanState.Running;
        }, stop);
        return stop.IsCancellationRequested ? ScanState.NoFace : scan?.State is null or ScanState.Running ? null : scan.State;
    }, stop);
}
