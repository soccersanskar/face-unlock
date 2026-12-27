using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>Voice commands: what the notch shows, its page in the settings, and the songs from before.
/// dotnet run -- output-folder talk</summary>
static class TalkShots
{
    const float W = 480;
    static int _failed;
    static void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) _failed++; }

    public static int Run(string to)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(NotchView).TypeHandle);
        var start = new DateTime(2026, 12, 27, 9, 41, 0, DateTimeKind.Local);
        NotchView v = New();
        NotchView New()
        {
            var n = new NotchView { Clock = start, Power = new(82, false, 9000), Volume = (0.6, false) };
            n.Settings.Accent = 0;
            return n;
        }
        using var desk = SKSurface.Create(new SKImageInfo((int)W, 480));
        void Paint(SKCanvas g) { g.Save(); g.Translate(W / 2, 0); v.Draw(g); g.Restore(); }
        void Pass(double seconds) { for (double t = 0; t < seconds; t += 1 / 60.0) { v.Clock = v.Clock.AddSeconds(1 / 60.0); v.Step(1 / 60.0); desk.Canvas.Clear(); Paint(desk.Canvas); } }
        void Shot(string name, float tall)
        {
            using var s = SKSurface.Create(new SKImageInfo((int)(W * 2), (int)(tall * 2)));
            s.Canvas.Clear(new SKColor(120, 132, 156)); s.Canvas.Scale(2); Paint(s.Canvas);
            using var i = s.Snapshot(); using var d = i.Encode(SKEncodedImageFormat.Png, 90);
            File.WriteAllBytes(Path.Combine(to, name + ".png"), d.ToArray());
        }
        bool There(Do what, int which) { for (int y = 0; y < v.Goal.Height + 8; y += 3) for (int x = -232; x < 232; x += 3) if (v.HitTest(x, y) is { } h && h.What == what && h.Which == which) return true; return false; }
        void Show(string name, TalkNow now, double level = 0)
        {
            v = New(); v.Open = true; v.Talk = now; v.TalkLevel = level; v.Go(Page.Talk); Pass(1.5);
            Shot("listen-" + name, (float)v.Goal.Height + 24);
        }

        v.Open = true; v.Go(Page.Home); Pass(1.5); Shot("open-notch-with-microphone", 300);
        Check("the open notch has the microphone", There(Do.Talk, NotchView.TalkToggle));
        v.Settings.Commands = false; Pass(1); Check("and not while voice commands are off", !There(Do.Talk, NotchView.TalkToggle));

        Show("1-listening", new(Talking.Listening));
        Check("listening can be cancelled", There(Do.Talk, NotchView.TalkToggle));
        Check("it keeps moving while it listens", v.Listening && v.Dancing);
        Show("2-hearing", new(Talking.Listening, "what's on my calendar"), 0.8);
        Show("3-done", new(Talking.Done, "set a timer for 5 minutes", "Timer set for 5 minutes", "Show", "page:Timer"));
        Check("a way on can be pressed", There(Do.Talk, NotchView.TalkOpens) && There(Do.Talk, NotchView.TalkToggle));
        Check("it rests once it has answered", !v.Listening && !v.Dancing);
        Show("4-lines", new(Talking.Done, "what's on my calendar today", "3 things today", "Calendar", "page:Calendar") { Lines = ["10:00 AM  Stand up", "1:30 PM  Lunch with Nora", "4:00 PM  Review of the new design with everyone"] });
        Show("5-discord", new(Talking.Done, "call jonathan", "Chat with Jonathan is open, press the call button") { Lines = ["Check that it's the right person"] });
        Show("6-unknown", new(Talking.Failed, "make me a sandwich", "Not a command I know") { Lines = ["Say “what can I say” for the list"] });
        Show("7-no-recognizer", new(Talking.Failed, "", "No English speech recognition on this PC", "Open settings", "ms-settings:speech") { Lines = ["Add it in Windows' settings:", "Time & language, then Speech"] });
        Show("8-muted", new(Talking.Failed, "", "Your microphone is muted", "Unmute", "unmute:"));

        foreach (var row in Settings.Rows.Where(r => r.Group == "Voice"))
            Check(row.Label + " has what it needs", row.Label == "Voice commands" ? row.Choices == null : row.Choices is { Length: 4 });

        // ---- the songs from before ----
        SKImage Sleeve(int hue) { using var s = SKSurface.Create(new SKImageInfo(300, 300)); s.Canvas.Clear(SKColor.FromHsv(hue, 70, 80)); return s.Snapshot(); }
        v = New(); v.Open = true; v.Go(Page.Music);
        foreach (var (title, hue) in new[] { ("Paper Boats", 210), ("Lanterns", 130), ("Glass Garden", 280), ("The Next One", 330) })
        {
            var t = new Track(title, "North Pier", Sleeve(hue), true, TimeSpan.FromSeconds(40), TimeSpan.FromMinutes(3), v.Clock.ToUniversalTime(), true, true, true);
            v.Hear(t, v.Clock.ToUniversalTime()); v.Track = t; Pass(7);
        }
        Pass(1); Shot("played-before-1-open", 400);
        double open = v.Goal.Height;
        Check("Esc has something to put away", v.HeardShows && There(Do.HeardAway, 0));
        v.PutAwayHeard(); Pass(1.5); Shot("played-before-2-closed", 400);
        Check("put away, the page is shorter", !v.HeardShows && v.Goal.Height < open - 40);

        // ---- the settings ----
        using (var b = new SettingsWindow.Bench(2))
        {
            b.S.People = ["Jonathan", "Nora"];
            b.V.ShowInWindow(Settings.Find("Voice commands"));
            b.Settle();
            Check("the switch is on the Notch tab", b.V.WindowPage == "Notch");
            b.Save(Path.Combine(to, "settings-0-notch.png"));
            b.Do_(new(Do.Window, NotchView.WinVoice)); b.Settle();
            Check("which leads to the people and the list", b.V.WindowPage == NotchView.SayPage);
            b.Do_(new(Do.Window, NotchView.WinBack)); b.Settle();
            Check("and back", b.V.WindowPage == "Notch");
            b.V.GoWindow("Voice commands");
            b.V.Texts = [];
            b.Settle();
            Check("the settings have a page for voice commands", b.V.WindowPage == "Voice commands");
            b.Save(Path.Combine(to, "settings-1-voice.png"));
            b.V.WindowWheel(-5); b.Settle(); b.Save(Path.Combine(to, "settings-2-voice.png"));
            b.V.WindowWheel(-100); b.Settle(); b.Save(Path.Combine(to, "settings-3-voice-end.png"));
            foreach (var (text, needs, room) in b.V.Texts.Distinct()) if (needs > room + 0.5) Check($"\"{text}\" fits", false);
            b.V.PersonName.Type("  Sam   Lee ");
            Check("a name can be added", b.V.TakePerson() && b.S.People.Contains("Sam Lee") && b.V.PersonName.Text == "");
            b.V.PersonName.Type("jonathan");
            Check("not twice", !b.V.TakePerson() && b.S.People.Count == 3);
        }

        // Everything the list says can be said.
        var people = new List<string> { "Jonathan" };
        var lost = Phrases.Help_.SelectMany(h => h.Say).Where(s => Phrases.Match(s, people) == null).ToList();
        Check("every phrase in the list is a command " + string.Join(" | ", lost), lost.Count == 0);
        return _failed;
    }
}
