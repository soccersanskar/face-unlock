using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>The page of the music: dotnet run -- output-folder music</summary>
static class MusicPageTests
{
    const float W = 480;
    static readonly DateTime Start = new(2026, 12, 26, 8, 41, 0, DateTimeKind.Local);

    static SKImage Sleeve(int hue)
    {
        using var s = SKSurface.Create(new SKImageInfo(300, 300));
        using var back = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(300, 300), [SKColor.FromHsv(hue, 70, 90), SKColor.FromHsv((hue + 60) % 360, 80, 40)], SKShaderTileMode.Clamp) };
        s.Canvas.DrawPaint(back);
        using var sun = new SKPaint { Color = SKColors.White.WithAlpha(190), IsAntialias = true };
        s.Canvas.DrawCircle(150, 170, 60, sun);
        return s.Snapshot();
    }

    public static void Run(string to, Action<string, bool> check)
    {
        NotchView v = null!;
        DateTime Utc() => v.Clock.ToUniversalTime();
        // Names only change when they are drawn, so every step is drawn as well.
        using var desk = SKSurface.Create(new SKImageInfo((int)W, 480));
        void Pass(double seconds) { for (double t = 0; t < seconds; t += 1 / 60.0) { v.Clock = v.Clock.AddSeconds(1 / 60.0); v.Step(1 / 60.0); desk.Canvas.Clear(); Paint(desk.Canvas, 0, 0); } }
        void Paint(SKCanvas g, float x, float y) { g.Save(); g.Translate(x + W / 2, y); v.Draw(g); g.Restore(); }
        void Shot(string name, float tall = 480)
        {
            using var s = SKSurface.Create(new SKImageInfo((int)(W * 2), (int)(tall * 2)));
            s.Canvas.Clear(new SKColor(120, 132, 156)); s.Canvas.Scale(2); Paint(s.Canvas, 0, 0);
            Save(s, name);
        }
        void Save(SKSurface s, string name) { using var i = s.Snapshot(); using var d = i.Encode(SKEncodedImageFormat.Png, 90); File.WriteAllBytes(Path.Combine(to, "music-" + name + ".png"), d.ToArray()); }
        bool Rests() { double t = 0; while (v.Moving && t < 5) { v.Step(1 / 60.0); t += 1 / 60.0; } return !v.Moving; }
        bool There(Do what) { for (int y = 50; y < v.Goal.Height; y += 3) for (int x = -220; x < 220; x += 3) if (v.HitTest(x, y).What == what) return true; return false; }
        Track Song(string title, string artist, int hue, bool plays = true, bool? shuffle = true, int? repeat = 1, string player = "Spotify.exe", double length = 243) =>
            new(title, artist, hue < 0 ? null : Sleeve(hue), plays, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(length), Utc(), length > 0, true, true) { Shuffle = shuffle, Repeat = repeat, Player = player };
        NotchView New() { var n = new NotchView { Clock = Start, Power = new(82, false, 9000), Volume = (0.7, false), Weather = new(17, 2, true, "Springfield"), Singers = [new("Spotify.exe"), new("Chrome")] }; n.Settings.Accent = 0; n.Apps = [new(@"C:\Apps\Spotify.exe", "Spotify", 0.45, false, true), new(@"C:\Apps\chrome.exe", "Google Chrome", 0.9, false, false)]; return n; }
        void Play(Track t) { v.Hear(t, Utc()); v.Track = t; }

        // ---- where it is ----
        v = New(); v.Open = true;
        check("the music has a tab right after home", v.TabRow is [Page.Home, Page.Music, Page.Quick, ..] && v.TabRow.Count == NotchView.MostTabs);
        v.Settings.MusicPage = false; v.Go(Page.Music); check("it can be switched off", v.Page == Page.Home && !v.TabRow.Contains(Page.Music) && v.Route().All(s => s.Page != Page.Music));
        v.Settings.MusicPage = true; v.Settings.Music = false; v.Go(Page.Music); check("and goes along with all of the music", v.Page == Page.Home);
        var sorted = new Settings { Made = 8, Tabs = [Page.Tray, Page.Weather, Page.Quick, Page.Calendar, Page.Timer] }; sorted.Renew();
        check("whoever sorted the tabs gets it after home, and no tab is lost", sorted.Tabs is [Page.Music, Page.Tray, Page.Weather, Page.Quick, Page.Calendar, Page.Timer]);
        sorted.Tabs = [Page.Tray, Page.Music]; sorted.Renew(); check("only once", sorted.Tabs is [Page.Tray, Page.Music]);
        var plain = new Settings { Made = 8 }; plain.Renew(); check("and nothing is written down for everyone else", plain.Tabs == null);
        v.Settings = new() { Made = 9, Tabs = [Page.Music, Page.Tray, Page.Weather, Page.Quick, Page.Calendar, Page.Timer] }; check("six have a place, and the last is behind the dots", v.TabRow.Count == 6 && !v.TabRow.Contains(Page.Timer) && v.TabRest.Contains(Page.Timer));

        // ---- nothing plays ----
        v = New(); v.Open = true; v.Go(Page.Music); Pass(1.5); Shot("empty", 260); check("calm while nothing plays", Rests() && !v.Dancing && !There(Do.Play) && !There(Do.Shuffle));

        // ---- what plays ----
        Play(Song("Paper Boats", "The Made-Up Band", 210)); Pass(1.5); Shot("plays", 400);
        check("everything on it can be reached", new[] { Do.Previous, Do.Play, Do.Next, Do.Seek, Do.Shuffle, Do.Repeat, Do.Singer, Do.SongVolume, Do.SongMute, Do.Lyrics }.All(There));
        check("the slider is that of the player", v.SongVolume == 0.45 && NotchView.SongVolumeAt(-400) == 0 && NotchView.SongVolumeAt(400) == 1);
        check("a click on the name leads to the next player, and round", v.NextSinger?.Id == "Chrome" && Next("Chrome") == "Spotify.exe" && Next("") == "Spotify.exe");
        string? Next(string at) { var was = v.Track; v.Track = was! with { Player = at }; var next = v.NextSinger?.Id; v.Track = was; return next; }

        // ---- the songs from before ----
        void Hears(string title, string artist, int hue, double seconds) { Play(Song(title, artist, hue)); Pass(seconds); }
        Hears("Paper Boats", "The Made-Up Band", 210, 6); check("the one that plays isn't one from before", v.HeardBefore.Count == 0);
        Hears("Skipped", "Nobody", 10, 2); check("the last one is", v.HeardBefore is [{ Title: "Paper Boats", Art.Width: 80 }]);
        Hears("A Very Long Walk Beside the Sea", "An Orchestra With a Long Name", 20, 7); check("one that was skipped isn't", v.HeardBefore.Count == 1);
        Hears("Lanterns", "North Pier", 130, 7); Pass(1); Shot("before", 400);
        Hears("Paper Boats", "The Made-Up Band", 210, 7); Hears("Glass Garden", "Mira", 280, 7); check("heard again it moves to the front", v.HeardBefore is [{ Title: "Paper Boats" }, { Title: "Lanterns" }, { Title: "A Very Long Walk Beside the Sea" }]);
        for (int i = 0; i < 14; i++) Hears("Song " + (i + 1), i % 5 == 0 ? "" : "Artist " + i, i % 4 == 0 ? -1 : i * 25, 6);
        check($"no more than twelve ({v.HeardBefore.Count})", v.HeardBefore.Count == 12 && v.HeardBefore[0].Title == "Song 13");
        Pass(1); Shot("many", 400); check("the row can be scrolled", v.ScrollRoom(Page.Music) > 1000); v.Wheel(-4); Pass(1); Shot("scrolled", 400);
        using (var s = SKSurface.Create(new SKImageInfo((int)W * 3, 400 * 2)))
        {
            s.Canvas.Clear(new SKColor(120, 132, 156)); v.Wheel(40); Pass(1); Play(Song("The Next One", "Somebody New", 330));
            for (int f = 0; f < 6; f++) { s.Canvas.Save(); s.Canvas.ClipRect(SKRect.Create(f % 3 * W, f / 3 * 400, W, 398)); Paint(s.Canvas, f % 3 * W, f / 3 * 400); s.Canvas.Restore(); Pass(0.067); }
            Save(s, "next-song");
        }
        bool written = System.Text.Json.JsonSerializer.Serialize(v.Settings).Contains("Song 1"); check("they are not in the settings", !written);

        // ---- more and less than usual ----
        v.Settings.Lyrics = true; v.Sung = [new(60, "The first line of it"), new(90, "The harbor lights are drifting by"), new(99, "And every paper boat will fly"), new(140, "Later")]; Pass(1.5); Shot("lyrics", 480); check("with the words it still fits", v.Goal.Height < 480); v.Settings.Lyrics = false;
        Play(Song("A live stream", "", -1, true, null, null, "Chrome", 0) with { CanNext = false, CanPrevious = false }); Pass(1.5); Shot("stream", 400);
        check("what the player can't do can't be clicked", !There(Do.Shuffle) && !There(Do.Repeat) && !There(Do.Next) && !There(Do.Seek) && There(Do.Play) && v.SongVolume == 0.9);
        v.Singers = [new("308046B0AF4A39CB")]; Play(Song("On its own", "In a browser", 40, false, false, 2, "308046B0AF4A39CB")); Pass(1.5); Shot("paused", 400); check("with one player there is nothing to switch, and the volume is the PC's", !There(Do.Singer) && v.SongApp == null && v.SongVolume == 0.7 && Rests());
        v.Settings.Lyrics = true; v.Sung = null; v.Volume = (0.7, true); Pass(1); check("muted it is at nothing", v.SongVolume == 0); v.Settings.Lyrics = false;
        v.Track = null; v.Hear(null, Utc()); Pass(1.5); Shot("after", 300); check("and when it's over they are still there", v.HeardBefore.Count == 12 && Rests());

        // Its cross puts the row away, until the next song ends.
        double tall = v.Goal.Height; check("the songs from before have a cross", There(Do.HeardAway));
        v.PutAwayHeard(); Pass(0.08); Shot("putting-away", 300); Pass(1); Shot("put-away", 300);
        check($"put away it takes no room ({tall} to {v.Goal.Height})", v.Goal.Height < tall - 60 && !There(Do.HeardAway) && Rests());
        Hears("One more", "Band", 90, 6); Hears("And another", "Band", 100, 1); Pass(1); Shot("back", 400); check("the next song brings it back", There(Do.HeardAway) && v.Goal.Height >= tall);

        // From home to here the cover travels, and comes to rest.
        v = New(); Play(Song("Paper Boats", "The Made-Up Band", 210, false)); v.Open = true; v.Go(Page.Home); Pass(1.5);
        using (var s = SKSurface.Create(new SKImageInfo((int)W * 4, 340 * 2)))
        {
            s.Canvas.Clear(new SKColor(120, 132, 156)); v.Go(Page.Music);
            for (int f = 0; f < 8; f++) { s.Canvas.Save(); s.Canvas.ClipRect(SKRect.Create(f % 4 * W, f / 4 * 340, W, 338)); Paint(s.Canvas, f % 4 * W, f / 4 * 340); s.Canvas.Restore(); Pass(0.05); }
            Save(s, "from-home");
        }
        check("it comes to rest", Rests() && !v.Dancing);
        v.Open = false; Pass(1); v.Open = true; Pass(0.12); Shot("opening", 340); Pass(1);
        v.Calm = true; v.Track = v.Track! with { Playing = true, Shuffle = false, Repeat = 2 }; v.Step(1 / 60.0); Pass(0.3); Shot("calm", 340); Pass(0.3); check($"without animations nothing moves {v.Moving} {v.Dancing}", !v.Moving && !v.Dancing);

        // ---- in every font ----
        v = New(); v.Open = true; Hears("One", "Two", 90, 6); Hears("Paper Boats", "The Made-Up Band", 210, 1); v.Go(Page.Music); v.Settings.Accent = 4;
        int fonts = Text.Families.Length; var wide = new List<string>();
        using (var s = SKSurface.Create(new SKImageInfo((int)W * 3 * 3 / 2, (int)(360 * Math.Ceiling(fonts / 3.0) * 1.5))))
        {
            s.Canvas.Clear(new SKColor(120, 132, 156)); s.Canvas.Scale(1.5f);
            for (int f = 0; f < fonts; f++)
            {
                v.Settings.Font = f; Pass(1.2); Paint(s.Canvas, f % 3 * W, f / 3 * 360);
                if (Text.Width("Start a song or a video, and it shows here.", 12.5f, SKFontStyleWeight.Normal) > 420) wide.Add(Text.Families[f]);
                foreach (var stop in NotchView.Stops.Where(x => x.Page == Page.Music)) if (Text.Width(stop.Text, 12.5f, SKFontStyleWeight.Normal) > 420) wide.Add(Text.Families[f] + " tour");
                if (Text.Width("100", 12, SKFontStyleWeight.SemiBold) > 40) wide.Add(Text.Families[f] + " level");
            }
            Save(s, "fonts");
        }
        v.Settings.Font = 0; Pass(0.5);
        check($"the words have room in all {fonts} fonts {string.Join(", ", wide)}", wide.Count == 0);

        // ---- names ----
        (string Id, string Name)[] names = [("Spotify.exe", "Spotify"), ("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "Spotify"), ("MSEdge", "Edge"), ("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", "Media Player"), ("308046B0AF4A39CB", "Firefox"), (@"C:\Music\player.exe", "Player"), ("Maker.Tunes_1a2b3c!App", "Tunes"), ("9F1C22A04B7D", ""), ("", "")];
        check("players are called by their names " + string.Join(", ", names.Where(n => new Singer(n.Id).Name != n.Name).Select(n => n.Id + "=" + new Singer(n.Id).Name)), names.All(n => new Singer(n.Id).Name == n.Name));
        AppVolume[] apps = [new("", "System sounds", 1, false, false), new(@"C:\Program Files\WindowsApps\Microsoft.ZuneMusic_11.2\Microsoft.Media.Player.exe", "Media Player", 1, false, true), new(@"C:\Edge\msedge.exe", "Microsoft Edge", 1, false, true)];
        check("and find their own volume", new Singer("MSEdge").Among(apps) == apps[2] && new Singer("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic").Among(apps) == apps[1] && new Singer("Spotify.exe").Among(apps) == null && new Singer("").Among(apps) == null && new Singer("MSEdge").Among(null) == null);
    }
}
