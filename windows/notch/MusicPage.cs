using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>A program that plays something, or could go on with it.</summary>
/// <param name="Id">What Windows calls it.</param>
public sealed record Singer(string Id)
{
    static readonly (string Part, string Name)[] Known =
    [
        ("spotify", "Spotify"), ("msedge", "Edge"), ("chrome", "Chrome"), ("firefox", "Firefox"), ("308046B0AF4A39CB", "Firefox"), ("brave", "Brave"), ("opera", "Opera"), ("vivaldi", "Vivaldi"), ("applemusic", "Apple Music"), ("itunes", "iTunes"),
        ("zunemusic", "Media Player"), ("zunevideo", "Films & TV"), ("microsoft.media.player", "Media Player"), ("vlc", "VLC"), ("foobar", "foobar2000"), ("musicbee", "MusicBee"), ("tidal", "TIDAL"), ("deezer", "Deezer"), ("aimp", "AIMP"), ("winamp", "Winamp")
    ];

    /// <summary>What people call it, or nothing where Windows only has a number for it.</summary>
    public string Name
    {
        get
        {
            foreach (var (part, name) in Known) if (Id.Contains(part, StringComparison.OrdinalIgnoreCase)) return name;
            // "C:\Music\Player.exe", "Maker.Player_8wekyb3d8bbwe!App" or only "Player".
            var own = Id.Split('!')[0].Split('\\', '/')[^1];
            if (own.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) own = own[..^4]; else own = own.Split('_')[0].Split('.')[^1];
            return own.Length is 0 or > 24 || own.All(char.IsAsciiHexDigit) && own.Any(char.IsAsciiDigit) ? "" : char.ToUpperInvariant(own[0]) + own[1..];
        }
    }

    /// <summary>Its own slider among those of the apps, so that only the music gets quieter.</summary>
    public AppVolume? Among(IReadOnlyList<AppVolume>? apps)
    {
        if (apps == null || Id == "") return null;
        var package = Id.Contains('_') ? Id.Split('_')[0] : "";
        return apps.FirstOrDefault(a =>
        {
            if (a.Id == "") return false;
            var file = a.Id.Split('\\', '/')[^1];
            if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) file = file[..^4];
            return file.Length > 2 && Id.Contains(file, StringComparison.OrdinalIgnoreCase) || package != "" && a.Id.Contains(package + "_", StringComparison.OrdinalIgnoreCase) || a.Name != "" && a.Name == Name;
        });
    }
}

/// <summary>A song from before, with a small picture. Only kept while the notch runs.</summary>
public sealed record Heard(string Title, string Artist, SKImage? Art);

/// <summary>The page for what plays: large, with everything the player lets others do, and the songs from before.</summary>
public sealed partial class NotchView
{
    // ---- what to show ----

    /// <summary>Everything that could play. With more than one, the name of the player leads to the next.</summary>
    public IReadOnlyList<Singer> Singers { get; set; } = [];
    /// <summary>The songs from before, the last one first. They are never written down anywhere.</summary>
    public IReadOnlyList<Heard> HeardBefore => _songs;
    readonly List<Heard> _songs = [];
    const int MostHeard = 12;
    /// <summary>Put away with its cross. The next song that ends brings it back.</summary>
    bool _heardAway;
    public void PutAwayHeard() => (_heardAway, _fading) = (true, true);
    public bool HeardShows => _songs.Count > 0 && !_heardAway;
    /// <summary>One that was skipped right away doesn't count, and neither does a title whose artist is still on its way.</summary>
    const double HeardAfter = 5;

    (string Title, string Artist)? _ear;
    DateTime? _earSince;
    SKImage? _earOf, _earArt;

    /// <summary>Remembers the last song once another one begins.</summary>
    public void Hear(Track? t, DateTime utc)
    {
        if (!Settings.Music || !Settings.MusicPage) { _songs.Clear(); (_ear, _earSince, _earOf, _earArt) = (null, null, null, null); return; }
        (string, string)? now = t is { Title: not "" } ? (t.Title, t.Artist) : null;
        if (now != _ear)
        {
            if (_ear is { } was && _earSince is { } since && (utc - since).TotalSeconds >= HeardAfter)
            {
                _songs.RemoveAll(h => (h.Title, h.Artist) == was);
                _songs.Insert(0, new(was.Title, was.Artist, _earArt));
                if (_songs.Count > MostHeard) _songs.RemoveAt(MostHeard);
                (_fading, _heardAway) = (true, false);
            }
            (_ear, _earSince) = (now, null);
        }
        if (t is { Playing: true }) _earSince ??= utc;
        if (t == null || t.Art == _earOf) return;
        (_earOf, _earArt) = (t.Art, t.Art is { } art ? Little(art) : null);
    }

    /// <summary>The large picture would take a hundred times the memory.</summary>
    static SKImage Little(SKImage art)
    {
        const int side = 80;
        using var s = SKSurface.Create(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Premul));
        float cut = Math.Min(art.Width, art.Height);
        s.Canvas.DrawImage(art, SKRect.Create((art.Width - cut) / 2, (art.Height - cut) / 2, cut, cut), new SKRect(0, 0, side, side), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null);
        return s.Snapshot();
    }

    Singer Singing_ => new(Music?.Player ?? "");
    /// <summary>The one after this, for a click on the name.</summary>
    public Singer? NextSinger => Singers.Count < 2 ? null : Singers[(Singers.ToList().FindIndex(s => s.Id == Music?.Player) + 1) % Singers.Count];
    /// <summary>The app whose volume the slider is. Without one it's the volume of the PC.</summary>
    public AppVolume? SongApp => Singing_.Among(Apps);
    double SongLevel => SongApp is { } app ? app.Muted ? 0 : app.Level : Volume.Muted ? 0 : Volume.Level;
    public double SongVolume => SongLevel;

    // ---- where it all is ----

    const float BigCover = 124, NamesFrom = L + BigCover + 18, HeardTall = 52, HeardWide = 184, FaceTall = 210, QuietTall = 132;
    static readonly SKRect LongBar = new(L, PageTop + 142, R, PageTop + 147), LoudBar = new(L + 34, PageTop + 185.5f, R - 88, PageTop + 190.5f);
    public static double SongVolumeAt(double x) => Math.Clamp((x - LoudBar.Left) / LoudBar.Width, 0, 1);
    bool Lengthy => Music is { Length.Ticks: > 0 };
    /// <summary>A live stream has no line to show, so what is below moves up.</summary>
    float LineRoom => Lengthy ? 0 : 38;
    double HeardFrom => PageTop + (Music == null ? QuietTall : FaceTall - LineRoom + (Sings ? LyricsRoom : 0));
    double MusicHeight => HeardFrom + (_songs.Count > 0 && !_heardAway ? 24 + HeardTall + 20 : Music == null ? 6 : 14);

    /// <summary>How far the page of the music is there, and how far the cover is on its place there.</summary>
    double _onMusic;
    void StepMusicPage(bool settled, double dt)
    {
        double to = Page == Page.Music && Music != null ? 1 : 0;
        _onMusic = settled ? to : Fade(_onMusic, to, dt, 14);
    }

    // ---- drawing ----

    void MusicFace(SKCanvas g, double a)
    {
        if (Music is { } t) Playing_(g, t, a); else NoSong(g, a);
        double before = Seen("heard there", !_heardAway);
        if (_songs.Count > 0 && before > 0.01) Before(g, a * before);
    }

    void NoSong(SKCanvas g, double a)
    {
        using (var back = Ink(White, a * 0.09)) g.DrawCircle(0, PageTop + 34, 28, back);
        Icon(g, "music", -0.5f, PageTop + 34, 27, White, a * 0.85);
        const string title = "Nothing is playing", more = "Start a song or a video, and it shows here.";
        Text.Draw(g, title, -Text.Width(title, 15, Semi) / 2, Base(PageTop + 74, 20, 15), 15, White, a, Semi);
        Text.Draw(g, more, -Text.Width(more, 12.5f, SKFontStyleWeight.Normal) / 2, Base(PageTop + 95, 17, 12.5f), 12.5f, White, a * 0.6);
    }

    void Playing_(SKCanvas g, Track t, double a)
    {
        // The cover itself is drawn with the closed notch's, because it grows out of that.
        const float x = NamesFrom, mid = (NamesFrom + R) / 2;
        var names = new SKRect(x - 4, PageTop, R, PageTop + 50);
        Turn(g, "page song", t.Title == "" ? "Playing" : t.Title, a, names, (text, k) => Glide(g, "page title", text, x, Base(PageTop + 3, 24, 19), 19, k, R - x, Semi));
        Turn(g, "page artist", t.Artist, a, names, (text, k) => Glide(g, "page artist", text, x, Base(PageTop + 28, 17, 13.5f), 13.5f, k, R - x, SKFontStyleWeight.Normal, Mix(CoverTint, White, 0.35)));
        SingerChip(g, x, (float)Ease("chip at", PageTop + (t.Artist == "" ? 36 : 51)), a);

        float y = PageTop + 103;
        if (t.Shuffle is { } mixed) Toggled(g, "shuffle", mid - 119, y, Do.Shuffle, mixed, a); else Dimmed(g, "shuffle", mid - 119, y, a);
        Transport(g, t, mid, y, 57, 1.12f, a);
        if (t.Repeat is { } again) Toggled(g, again == 2 ? "repeat1" : "repeat", mid + 119, y, Do.Repeat, again > 0, a); else Dimmed(g, "repeat", mid + 119, y, a);

        double lengthy = Seen("page line", Lengthy);
        if (Lengthy) SeekLine(g, t, LongBar, a * lengthy);
        Lowered(g, -Ease("page line room", LineRoom), () =>
        {
            Loud(g, a);
            LyricsButton(g, SKRect.Create(R - 32, LoudBar.MidY - 16, 32, 32), a);
            Lowered(g, PageTop + FaceTall - 216, () => Singing(g, a * Ramp(_sings, 0.3, 1)));
        });
    }

    /// <summary>A round button that stays lit while it's on.</summary>
    void Toggled(SKCanvas g, string icon, float x, float y, Do what, bool on, double a)
    {
        double hover = Hover(what), lit = Seen("lit " + what, on);
        PushSmall(g, x, y, what);
        using (var back = Ink(White, a * Math.Max(0.2 * lit, 0.12 * hover))) g.DrawCircle(x, y, 16, back);
        Morph(g, "sign " + what, icon, x, y, 18.5f, White, a * Lerp(0.6 + 0.3 * hover, 1, lit));
        g.Restore();
        Spot(SKRect.Create(x - 18, y - 19, 36, 38), what);
    }

    /// <summary>What the player doesn't let others do is still in its place, so that nothing moves from one player to the next.</summary>
    static void Dimmed(SKCanvas g, string icon, float x, float y, double a) => Icon(g, icon, x, y, 18.5f, White, a * 0.22);

    /// <summary>The name of the player. When there are several, a click goes on to the next one.</summary>
    void SingerChip(SKCanvas g, float x, float y, double a)
    {
        var name = Singing_.Name;
        bool several = NextSinger != null;
        if (name == "") { if (!several) return; name = "Player"; }
        double more = Seen("chip more", several), hover = several ? Hover(Do.Singer) : 0;
        float words = Text.Width(name, 11.5f, Semi), wide = (float)Ease("chip wide", words + 20 + (several ? 18 : 0));
        var at = SKRect.Create(x, y, wide, 22);
        Push(g, at, Do.Singer);
        using (var back = Ink(White, a * (0.11 + 0.09 * hover))) g.DrawRoundRect(at, 11, 11, back);
        g.Save();
        g.ClipRoundRect(new SKRoundRect(at, 11), SKClipOperation.Intersect, true);
        Turn(g, "chip name", name, a, at, (text, k) => Text.Draw(g, text, at.Left + 10, Base(at.Top, 22, 11.5f), 11.5f, White, k * 0.85, Semi));
        if (more > 0.01) Icon(g, "swap", at.Right - 15, at.MidY, 13, White, a * more * (0.6 + 0.4 * hover));
        g.Restore();
        g.Restore();
        if (several) Spot(SKRect.Create(at.Left, at.Top - 2, at.Width, 26), Do.Singer);
    }

    void Loud(SKCanvas g, double a)
    {
        double level = SongLevel, hover = Hover(Do.SongMute);
        bool silent = level < 0.005;
        float x = L + 14, y = LoudBar.MidY;
        PushSmall(g, x, y, Do.SongMute);
        using (var back = Ink(White, a * 0.12 * hover)) g.DrawCircle(x, y, 15, back);
        Morph(g, "page speaker", silent ? "muted" : "speaker", x, y, 19, White, a * (0.7 + 0.3 * hover));
        g.Restore();
        Spot(SKRect.Create(x - 16, y - 16, 32, 32), Do.SongMute);
        Slider(g, LoudBar, Ease("page volume", level, 22), a, Hover(Do.SongVolume) + 0.7 * Press(Do.SongVolume));
        Spot(new SKRect(LoudBar.Left - 3, y - 14, LoudBar.Right + 4, y + 14), Do.SongVolume);
        var said = silent ? "Off" : $"{level * 100:0}";
        Word(g, "page level", said, a, new SKRect(LoudBar.Right + 4, y - 12, R - 38, y + 12), words => R - 46 - Text.Width(words, 12, Semi), y + 4.3f, 12, White, 0.75, Semi);
    }

    /// <summary>A row of the songs from before. They only tell, as no player lets others go back to one of them.</summary>
    void Before(SKCanvas g, double a)
    {
        Lowered(g, Ease("heard from", HeardFrom), () =>
        {
            Text.Draw(g, "Played before", L + 2, Base(0, 16, 12), 12, White, a * 0.6, Semi);
            float cx = R - 10, cy = 9;
            double hover = Hover(Do.HeardAway);
            PushSmall(g, cx, cy, Do.HeardAway);
            using (var back = Ink(White, a * 0.14 * hover)) g.DrawCircle(cx, cy, 10, back);
            using (var line = Line(White, a * (0.55 + 0.45 * hover), 1.6f))
            {
                g.DrawLine(cx - 3.5f, cy - 3.5f, cx + 3.5f, cy + 3.5f, line);
                g.DrawLine(cx + 3.5f, cy - 3.5f, cx - 3.5f, cy + 3.5f, line);
            }
            g.Restore();
            if (!_heardAway) Spot(SKRect.Create(cx - 14, cy - 12, 28, 24), Do.HeardAway);
            float scroll = (float)_scroll[(int)Page.Music];
            var row = new SKRect(L, 24, R, 24 + HeardTall);
            // Where there is more, it fades out.
            float room = (float)ScrollRoom(Page.Music), start = Math.Clamp(scroll / 20, 0, 1), end = Math.Clamp((room - scroll) / 20, 0, 1);
            bool more = start > 0 || end > 0;
            g.Save();
            g.ClipRect(row);
            if (more) g.SaveLayer(row, null);
            for (int i = 0; i < _songs.Count; i++)
            {
                var h = _songs[i];
                var key = h.Title + "\n" + h.Artist;
                double there = Come("heard", key);
                var at = SKRect.Create((float)Ease("heard at " + key, L + i * (HeardWide + Gap)) - scroll, 24, HeardWide, HeardTall);
                if (at.Right <= L || at.Left >= R) continue;
                Arrive(g, Page.Music, i + 2, p => Song_(g, h, at, a * p * there));
            }
            if (more)
            {
                using (var edge = SKShader.CreateLinearGradient(new(L, 0), new(R, 0), [White.WithAlpha((byte)(255 * (1 - start))), White, White, White.WithAlpha((byte)(255 * (1 - end)))], [0, 0.08f, 0.88f, 1], SKShaderTileMode.Clamp))
                using (var mask = new SKPaint { Shader = edge, BlendMode = SKBlendMode.DstIn }) g.DrawRect(row, mask);
                g.Restore();
            }
            g.Restore();
        });
    }

    static void Song_(SKCanvas g, Heard h, SKRect at, double a)
    {
        if (a < 0.01) return;
        using (var back = Ink(White, a * 0.08)) g.DrawRoundRect(at, 16, 16, back);
        using var small = new SKRoundRect(SKRect.Create(at.Left + 7, at.Top + 7, 38, 38), 10);
        if (h.Art is { } art)
        {
            using var paint = Ink(White, a);
            g.Save();
            g.ClipRoundRect(small, SKClipOperation.Intersect, true);
            g.DrawImage(art, small.Rect, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
            g.Restore();
        }
        else
        {
            using (var plain = Ink(White, a * 0.1)) g.DrawRoundRect(small, plain);
            Icon(g, "music", small.Rect.MidX - 0.5f, small.Rect.MidY, 19, White, a * 0.7);
        }
        float x = at.Left + 54, room = at.Right - x - 10;
        bool two = h.Artist != "";
        Text.Draw(g, h.Title, x, two ? Base(at.Top + 9, 17, 12.5f) : Base(at.Top, HeardTall, 12.5f), 12.5f, White, a * 0.95, Semi, room);
        if (two) Text.Draw(g, h.Artist, x, Base(at.Top + 26, 16, 11.5f), 11.5f, White, a * 0.6, room: room);
    }
}
