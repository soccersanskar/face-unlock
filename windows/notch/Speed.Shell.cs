namespace FaceUnlock.Notch;

sealed partial class Shell
{
    CancellationTokenSource? _speedStop;

    /// <summary>Start or Stop. A test only ever begins here.</summary>
    void ActSpeed(int which)
    {
        if (_speedStop != null) { _speedStop.Cancel(); return; }
        var stop = _speedStop = new CancellationTokenSource();
        _view.SpeedNow = new(SpeedStage.Ping);
        _dirty = true;
        Task.Run(async () =>
        {
            // No cache, and nothing is kept between two tests.
            using var web = new HttpClient(new SocketsHttpHandler { UseCookies = false }) { Timeout = TimeSpan.FromSeconds(30) };
            await SpeedTest.Run(web, now => Later(() => { _view.SpeedNow = now; _dirty = true; }), stop.Token);
            Later(() => { _speedStop = null; stop.Dispose(); });
        });
    }
}
