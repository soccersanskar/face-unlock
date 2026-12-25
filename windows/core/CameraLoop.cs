using System.Diagnostics;
using OpenCvSharp;

namespace FaceUnlock;

public static class CameraLoop
{
    /// <summary>Lets tests use a recorded video in place of a camera.</summary>
    public static Func<CameraChoice, VideoCapture?>? TestSource;

    /// <summary>Opens the camera, or returns null. DirectShow opens faster; Media Foundation is the fallback.</summary>
    public static VideoCapture? Open(CameraChoice c)
    {
        if (TestSource != null) return TestSource(c);
        Environment.SetEnvironmentVariable("OPENCV_VIDEOIO_MSMF_ENABLE_HW_TRANSFORMS", "0");
        var api = c.Backend == "MSMF" ? VideoCaptureAPIs.MSMF : VideoCaptureAPIs.DSHOW;
        try
        {
            var cap = new VideoCapture(c.Index, api);
            if (cap.IsOpened())
            {
                cap.Set(VideoCaptureProperties.FrameWidth, 640);
                cap.Set(VideoCaptureProperties.FrameHeight, 480);
                using var test = new Mat();
                for (int i = 0; i < 20; i++)
                    if (cap.Read(test) && !test.Empty()) return cap;
            }
            cap.Dispose();
        }
        catch (Exception e) when (e is OpenCVException or OpenCvSharpException) { }
        return null;
    }

    public static Observation See(FaceEngine engine, Mat frame, double time, Face? face) =>
        new(time, face, () => engine.Embed(frame, face!), FaceEngine.Brightness(frame) < 35,
            face != null && face.Box.Width < 0.13 * frame.Width, () => engine.Live(frame, face!),
            // About 1.3 metres away with a usual webcam.
            face != null && face.Box.Width < 0.09 * frame.Width,
            face != null && Math.Min(frame.Width / face.Box.Width, frame.Height / face.Box.Height) < Scanner.TooClose);

    /// <param name="gap">Seconds to let pass between looks, to save power while nobody is there.</param>
    /// <summary>Reads frames until onFrame returns false. Returns false if the camera stopped.</summary>
    public static bool Run(VideoCapture cap, FaceEngine engine, Func<Mat, Observation, bool> onFrame, CancellationToken stop, Func<double>? gap = null)
    {
        var clock = Stopwatch.StartNew();
        double lastGood = 0, lastLook = -1;
        using var frame = new Mat();
        while (!stop.IsCancellationRequested)
        {
            if (!cap.Read(frame) || frame.Empty())
            {
                if (clock.Elapsed.TotalSeconds - lastGood > 3) return false;
                Thread.Sleep(20);
                continue;
            }
            // A recorded video would otherwise play as fast as it can be read.
            if (TestSource != null) Thread.Sleep(Math.Max(0, (int)(cap.PosFrames / cap.Fps * 1000 - clock.ElapsedMilliseconds)));
            lastGood = clock.Elapsed.TotalSeconds;
            if (gap != null && lastGood - lastLook < gap()) continue;
            lastLook = lastGood;
            var face = engine.Detect(frame).FirstOrDefault();
            if (!onFrame(frame, See(engine, frame, lastGood, face))) return true;
        }
        return true;
    }
}
