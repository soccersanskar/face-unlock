using System.Buffers.Binary;
using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>Voice notes, the timer's ruler and the row on Home.</summary>
static class VoiceTimersTests
{
    public static void Run(string to, Action<string, bool> check)
    {
        var folder = Path.Combine(to, "voice-notes");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        var clock = new DateTime(2026, 12, 26, 14, 3, 0, DateTimeKind.Local);
        NotchView v = null!;
        using var scratch = SKSurface.Create(new SKImageInfo(520, 440));
        void Paint() { scratch.Canvas.ResetMatrix(); scratch.Canvas.Translate(260, 0); v.Draw(scratch.Canvas); }
        void Pass(double seconds) { for (double t = 0; t < seconds - 1e-9; t += 1 / 60.0) { v.Clock = v.Clock.AddSeconds(1 / 60.0); v.Step(1 / 60.0); Paint(); } }
        void Shot(string name)
        {
            using var s = SKSurface.Create(new SKImageInfo(1000, 820));
            using var back = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(1000, 600), [new(120, 140, 170), new(200, 190, 180)], SKShaderTileMode.Clamp) };
            s.Canvas.DrawPaint(back); s.Canvas.Translate(500, 0); s.Canvas.Scale(2); v.Draw(s.Canvas);
            using var img = s.Snapshot(); using var data = img.Encode(SKEncodedImageFormat.Png, 90);
            File.WriteAllBytes(Path.Combine(to, name + ".png"), data.ToArray());
        }
        NotchView New() => new() { Clock = clock, Power = new(82, false, 9000), VoiceFolder = folder, Settings = new() { Left = Slot.Clock, Middle = Slot.Nothing, Few = false } };

        // ---- the files ----
        // Two channels of 16 bits at 48 kHz, half a second of a full tone on one of them.
        var sound = new byte[24000 * 4];
        for (int i = 0; i < 24000; i++) BinaryPrimitives.WriteInt16LittleEndian(sound.AsSpan(i * 4), (short)(i % 100 < 50 ? 30000 : -30000));
        var first = VoiceFile.NewPath(folder, clock);
        float peak;
        using (var w = new VoiceFile.Writer(first, 48000)) { peak = w.Add(sound, 24000, 2, 2, false); w.Add(default, 24000, 2, 2, false); }
        var wav = File.ReadAllBytes(first);
        check("a voice note is one channel at 24 kHz, a second long", wav.Length == 44 + 48000 && wav.AsSpan(0, 4).SequenceEqual("RIFF"u8) && wav[22] == 1 && BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24)) == 24000 && BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40)) == 48000);
        check("and it tells how loud it was", Math.Abs(peak - 30000 / 65536f) < 0.01);
        check("a second one in the same second gets its own name", VoiceFile.NewPath(folder, clock) != first);
        check("it is listed with its length", VoiceFile.List(folder) is [{ Seconds: 1 }] && VoiceFile.List(folder, first).Count == 0);

        // ---- the page ----
        v = New(); v.Open = true; v.Go(Page.Voice); Pass(1.5); Shot("voice-one");
        check("the page lists what is saved", v.Memos.Count == 1 && v.Shows(Do.Voice, NotchView.VoiceRecord) && v.Can(Do.Voice, NotchView.VoicePlay) && v.Can(Do.Voice, NotchView.VoiceDelete) && v.Can(Do.Voice, NotchView.VoiceFolderOpen) && v.Can(Do.Page, (int)Page.Tools));
        for (int i = 1; i <= 5; i++) { var p = VoiceFile.NewPath(folder, clock.AddMinutes(i)); using (var w = new VoiceFile.Writer(p, 24000)) w.Add(new byte[48000 * 7 * i], 24000 * 7 * i, 1, 2, false); }
        v.ReadMemos(); Pass(1); Shot("voice-many"); check("more than four scroll", v.Memos.Count == 6 && v.ScrollRoom(Page.Voice) == 80 && !v.Can(Do.Voice, NotchView.VoicePlay + 5));
        v.Wheel(-5); Pass(1); check("to the last one", v.Can(Do.Voice, NotchView.VoicePlay + 5) && !v.Can(Do.Voice, NotchView.VoicePlay)); v.Wheel(5); Pass(1);
        bool hushed = false; v.VoiceHush = () => hushed = true;
        v.PlayingMemo(v.Memos[1].Path); Pass(1.5); Shot("voice-plays"); check("a note that plays shows how far it is", v.VoicePlaying == v.Memos[1].Path);
        v.Go(Page.Tools); Pass(0.5); check("leaving the page stops it", v.VoicePlaying == null && hushed);
        v.Go(Page.Voice); Pass(1);
        var gone = v.Memos[0].Path;
        check("a note is deleted", v.TakeMemo(0) && v.Memos.Count == 5 && !File.Exists(gone)); Pass(0.6); Shot("voice-undo");
        check("and undo brings it back", v.Can(Do.Undo, (int)Page.Voice) && v.Undo() && v.Memos.Count == 6 && File.Exists(gone));
        v.TakeMemo(0); Pass(NotchView.UndoFor + 0.5); check("after a while it is gone for good", !Directory.Exists(Path.Combine(folder, ".deleted")) && !File.Exists(gone));

        // ---- recording ----
        float level = 0; int n = 0;
        var live = VoiceFile.NewPath(folder, clock.AddHours(1));
        using var writing = new VoiceFile.Writer(live, 24000);
        v.VoiceStarted(live, v.Clock.ToUniversalTime(), () => level = 0.05f + 0.4f * (float)Math.Abs(Math.Sin(n++ / 9.0)));
        Pass(4.2); Shot("voice-recording");
        check("while recording, the file isn't listed and nothing plays", v.Voicing && v.Memos.Count == 5 && !v.Can(Do.Voice, NotchView.VoicePlay) && v.Can(Do.Voice, NotchView.VoiceRecord) && v.Dancing);
        v.Go(Page.Home); Pass(1); check("it goes on after leaving the page", v.Voicing);
        v.Open = false; Pass(1.5); Shot("voice-closed"); check("and with the notch closed, which keeps showing it", v.Voicing && v.Dancing);
        v.Track = new("Paper Boats", "The Made-Up Band", null, true, TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(200), v.Clock.ToUniversalTime(), true, true, true); Pass(1.5); Shot("voice-with-music"); v.Track = null;
        v.VoiceEnded(); Pass(1.5); check("stopped, the closed notch rests again", !v.Voicing && !v.Dancing);
        v.Open = true; v.Go(Page.Voice); v.VoiceEnded("Windows blocks the microphone", true); Pass(1.5); Shot("voice-blocked"); check("without the permission it leads to Windows' settings", v.Can(Do.Voice, NotchView.VoiceAllow));

        // ---- the ruler ----
        v = New(); v.Open = true; v.Go(Page.Timer); Pass(1.5); Shot("ruler");
        check("the timer page has a ruler", v.Can(Do.Ruler) && v.ScrollRoom(Page.Timer) == 0);
        var at = v.At(Do.Ruler)!.Value;
        double from = v.Timer.Length.TotalMinutes;
        v.RulerHold(at.X); for (int i = 1; i <= 20; i++) { v.RulerDrag(at.X - i * 8); Pass(1 / 60.0); } Shot("ruler-dragged");
        check("dragging it left adds a minute for every mark", v.Timer.Length.TotalMinutes == from + 20 && v.RulerHeld);
        Pass(0.3); v.RulerDrop(); Pass(1.5); check("held still and let go, it stays", v.Timer.Length.TotalMinutes == from + 20 && Math.Abs(v.RulerAt - from - 20) < 0.01 && !v.RulerHeld);
        v.RulerHold(0); for (int i = 1; i <= 6; i++) { v.RulerDrag(-i * 16); Pass(1 / 60.0); } v.RulerDrop(); Pass(2);
        check("flicked, it glides on to a whole minute", v.Timer.Length.TotalMinutes > from + 32 && Math.Abs(v.RulerAt - v.Timer.Length.TotalMinutes) < 0.01);
        v.RulerHold(0); v.RulerDrag(9000); Pass(1 / 60.0); v.RulerDrop(); Pass(1.5); check("not below 1", v.Timer.Length.TotalMinutes == 1);
        v.RulerHold(0); v.RulerDrag(-9000); Pass(0.3); v.RulerDrop(); Pass(1.5); check("nor above 180", v.Timer.Length.TotalMinutes == 180); Shot("ruler-end");
        v.RulerHold(-40); v.RulerDrop(); Pass(1.5); check("a click brings that minute to the middle", v.Timer.Length.TotalMinutes == 175);
        v.Wheel(1); Pass(1); check("the wheel moves it too", Math.Abs(v.RulerAt - 176) < 0.01);
        v.Timer.Start(v.Clock.ToUniversalTime()); Pass(1); Shot("ruler-running"); check("while it counts there is no ruler", !v.Can(Do.Ruler)); v.Timer.Reset(); Pass(1); check("then it rests", !v.Moving);

        // ---- the row on Home ----
        v = New(); v.Open = true; Pass(1.5); double plain = v.Goal.Height;
        check("Home has no row unless asked for", !v.Settings.HomeQuick && !v.Can(Do.Preset) && !v.Can(Do.Remind));
        v.Settings.HomeQuick = true; Pass(1.5); Shot("home-empty");
        check("switched on, it has a to-do field and three timers", v.Goal.Height > plain && v.Shows(Do.Remind) && Enumerable.Range(0, 3).All(i => v.Shows(Do.Preset, NotchView.PresetStarts + i)));
        v.Settings.Reminders = [new("Water the plants", v.Clock.ToUniversalTime().AddHours(5)), new("Call home", v.Clock.ToUniversalTime().AddHours(8))]; Pass(1); Shot("home-todo");
        check("the next to-do can be ticked off", v.Shows(Do.TickOff, 0));
        v.TakeReminder(0); Pass(0.6); Shot("home-ticked"); check("and brought back", v.Settings.Reminders.Count == 1 && v.Can(Do.Undo, (int)Page.Home) && v.Undo() && v.Settings.Reminders.Count == 2);
        v.Remind.Focused = true; v.Remind.Text = "Buy milk"; v.Remind.End(); Pass(1); Shot("home-typing"); check("typing shows when, and adds it", v.Can(Do.AddReminder) && !v.Can(Do.TickOff)); v.Remind.Text = ""; v.Remind.Focused = false;
        v.Track = new("Paper Boats", "The Made-Up Band", null, true, TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(200), v.Clock.ToUniversalTime(), true, true, true); Pass(1.5); Shot("home-music");
        check("and they stay while music plays", v.Can(Do.Remind) && !v.Can(Do.Play));
        v.Timer.Length = TimeSpan.FromMinutes(5); v.Timer.Start(v.Clock.ToUniversalTime()); Pass(1.5); Shot("home-timing"); check("a running timer takes the place of the three", !v.Can(Do.Preset) && v.Can(Do.Page, (int)Page.Timer));
    }
}
