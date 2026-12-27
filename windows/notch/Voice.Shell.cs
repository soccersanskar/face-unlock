using System.Diagnostics;
using System.Runtime.InteropServices;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

// The window's part in voice notes: the microphone, which is only open while a note is recorded, and playing them.
sealed partial class Shell
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "PlaySoundW")] static extern bool PlayNote(string? file, nint from, uint how);

    Microphone? _microphone;

    void ActVoice(int which)
    {
        _view.VoiceHush ??= () => PlayNote(null, 0, 0);
        if (which >= NotchView.VoiceDelete)
        {
            if (!_view.TakeMemo(which - NotchView.VoiceDelete)) Trouble("Can't delete it, another app has it open");
        }
        else if (which >= NotchView.VoicePlay)
        {
            int n = which - NotchView.VoicePlay;
            if (n >= _view.Memos.Count || _view.Voicing) return;
            var path = _view.Memos[n].Path;
            if (_view.VoicePlaying == path) _view.HushMemo();
            // From a file, without waiting, and without Windows' own sound when it can't.
            else if (PlayNote(path, 0, 0x20000 | 0x1 | 0x2)) _view.PlayingMemo(path);
        }
        else if (which == NotchView.VoiceFolderOpen)
        {
            try { Directory.CreateDirectory(_view.VoiceFolder); Start(_view.VoiceFolder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MessageBeep(0x30); }
        }
        else if (which == NotchView.VoiceAllow) { Close(); Start("ms-settings:privacy-microphone"); }
        else if (_view.Voicing) StopVoice();
        else StartVoice();
        _dirty = true;
    }

    void StartVoice()
    {
        if (_microphone != null || _locked) return;
        const string Blocked = "Windows blocks the microphone";
        if (Access.SwitchedOff("microphone")) { _view.VoiceEnded(Blocked, true); return; }
        _view.HushMemo();
        var microphone = _microphone = new Microphone(VoiceFile.NewPath(_view.VoiceFolder, DateTime.Now));
        microphone.Started += () => Later(() =>
        {
            if (_microphone != microphone) return;
            _view.VoiceStarted(microphone.File, DateTime.UtcNow, microphone.Level);
            _dirty = true;
        });
        microphone.Ended += wrong => Later(() =>
        {
            if (_microphone != microphone) return;
            _microphone = null;
            bool denied = wrong == Microphone.Denied;
            _view.VoiceEnded(denied ? Blocked : wrong ?? "", denied);
            // It may have been stopped by something else while the notch was closed.
            if (wrong != null && !_view.Open) Trouble(denied ? Blocked : wrong);
            _dirty = true;
        });
        microphone.Start();
    }

    /// <summary>The note is saved. Also when the PC is locked or goes to sleep, or the app is closed.</summary>
    void StopVoice()
    {
        if (_microphone is not { } microphone) return;
        _microphone = null;
        microphone.Stop();
        _view.VoiceEnded();
        _dirty = true;
    }

    void EndVoice()
    {
        StopVoice();
        _view.HushMemo();
        VoiceFile.Purge(_view.VoiceFolder);
    }

    /// <summary>The default microphone, written into one file until it is stopped.</summary>
    sealed class Microphone(string file)
    {
        public const string Denied = "denied";
        const string None = "No microphone found", Failed = "Windows can't record from it", Lost = "The microphone was disconnected";
        /// <summary>An hour is plenty, and it keeps a forgotten one from filling the disk.</summary>
        const double Longest = 3600;

        public string File => file;
        public event Action? Started;
        public event Action<string?>? Ended;

        readonly ManualResetEvent _stop = new(false);
        Thread? _thread;
        float _peak;

        /// <summary>The loudest since this was last asked.</summary>
        public float Level() => Interlocked.Exchange(ref _peak, 0);

        public void Start()
        {
            _thread = new Thread(() =>
            {
                string? wrong;
                try { wrong = Listen(); }
                catch (UnauthorizedAccessException) { wrong = Denied; }
                catch (IOException) { wrong = "Can't save it. Is the disk full?"; }
                catch (Exception) { wrong = Failed; }
                Ended?.Invoke(wrong);
            }) { IsBackground = true, Name = "Voice note" };
            _thread.TrySetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        /// <summary>Waits until the file is complete.</summary>
        public void Stop()
        {
            _stop.Set();
            _thread?.Join(2000);
        }

        unsafe string? Listen()
        {
            object? all = null, client = null, service = null;
            Sound.IDevice? device = null;
            nint format = 0;
            bool started = false;
            VoiceFile.Writer? writer = null;
            try
            {
                all = new Sound.Enumerator();
                if (((Sound.IEnumerator)all).GetDefaultAudioEndpoint(1, 0, out device) != 0) return None;
                int got = device.Activate(typeof(Beat.IAudio).GUID, 23, 0, out client);
                if (got != 0) return got == unchecked((int)0x80070005) ? Denied : Failed;
                var audio = (Beat.IAudio)client;
                if (audio.GetMixFormat(out format) != 0 || format == 0) return Failed;
                int more = *(ushort*)(format + 16);
                if (Beat.Shape.From(new((void*)format, more >= 22 ? 40 : 18)) is not { } shape) return Failed;
                got = audio.Initialize(0, 0, 2_000_000, 0, format, 0);
                if (got != 0) return got == unchecked((int)0x80070005) ? Denied : Failed;
                if (audio.GetService(typeof(Beat.ICapture).GUID, out service) != 0 || service == null) return Failed;
                var capture = (Beat.ICapture)service;
                if (_stop.WaitOne(0)) return null;
                if (audio.Start() != 0) return Failed;
                started = true;
                writer = new(file, shape.Rate);
                Started?.Invoke();

                bool last = false;
                while (!last && writer.Seconds < Longest)
                {
                    last = _stop.WaitOne(20); // one more round, for what was said just before the click
                    for (int i = 0; i < 100; i++)
                    {
                        if (capture.GetNextPacketSize(out uint next) < 0) return Lost;
                        if (next == 0) break;
                        got = capture.GetBuffer(out nint data, out uint frames, out uint flags, 0, 0);
                        if (got < 0) return Lost;
                        if (got != 0 || frames == 0) break;
                        try
                        {
                            bool silent = (flags & 2) != 0 || data == 0;
                            float peak = writer.Add(silent ? default : new ReadOnlySpan<byte>((void*)data, checked((int)frames * shape.Frame)), checked((int)frames), shape.Channels, shape.Bytes, shape.Float);
                            if (peak > _peak) _peak = peak;
                        }
                        finally { got = capture.ReleaseBuffer(frames); }
                        if (got < 0) return Lost;
                    }
                }
                return null;
            }
            finally
            {
                if (started) try { ((Beat.IAudio)client!).Stop(); } catch (Exception) { }
                writer?.Dispose();
                Marshal.FreeCoTaskMem(format);
                foreach (var o in new[] { service, client, device, all }) try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch (Exception) { }
            }
        }
    }
}
