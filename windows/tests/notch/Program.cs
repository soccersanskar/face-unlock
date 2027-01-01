// Plays the notch through everything it can show, checks how it behaves, and saves pictures of it
// on a grey desktop.   dotnet run output-folder
using System.Globalization;
using FaceUnlock.Notch;
using SkiaSharp;

string output = args[0];
Directory.CreateDirectory(output);
for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent) if (Directory.Exists(Path.Combine(dir.FullName, "notch", "walls"))) { Wallpapers.Folder = Path.Combine(dir.FullName, "notch", "walls"); break; }
CultureInfo.CurrentCulture = new CultureInfo("en-US");
int failed = 0;
if (args.Contains("search")) return SearchShots.Run(output);
if (args.Contains("menu")) return MenuShots.Run(output);
if (args.Contains("mail")) return Mails.Run(output);
if (args.Contains("clocks")) return ClockShots.Run(output);
if (args.Contains("settings")) return SettingsWindow.Run(output);
if (args.Contains("talk")) return TalkShots.Run(output);
// A player that changes its title at once and its picture when it gets to it.
void Covers()
{
    byte[] Picture(SKColor c) { using var b = new SKBitmap(40, 40); b.Erase(c); using var d = b.Encode(SKEncodedImageFormat.Png, 100); return d.ToArray(); }
    byte[] red = Picture(SKColors.Red), blue = Picture(SKColors.Blue), green = Picture(SKColors.Lime);
    string song = ""; int now = 0, told = 0; var plan = new List<(int At, Action Do)>();
    byte[]? picture = null;
    var s = new Sleeve(() => Task.FromResult((song, picture)), (_, b) => new(0, 0, b.Width, b.Height), () => told++, ms =>
    {
        now += ms;
        foreach (var p in plan.Where(p => p.At <= now).ToList()) { plan.Remove(p); p.Do(); }
        return Task.CompletedTask;
    });
    SKColor? Shows() { if (s.Art == null) return null; using var b = SKBitmap.FromImage(s.Art); return b.GetPixel(20, 20); }
    void Play(string title, byte[]? first, params (int, Action)[] later) { song = title; picture = first; now = 0; told = 0; plan.Clear(); plan.AddRange(later); s.Look(title).Wait(5000); }

    Play("spotify\nOne", red); Check("a song has its cover", Shows() == SKColors.Red && told == 1);
    Play("spotify\nTwo", red, (600, () => picture = blue)); Check("the cover follows when the player is late with it", Shows() == SKColors.Blue && told == 1);
    Play("spotify\nThree", red, (5000, () => picture = green)); Check("also when it is very late", Shows() == SKColors.Lime);
    var before = s.Art; Play("spotify\nFour", green); Check("another song of the same album keeps the cover", s.Art == before && told == 0);
    Play("spotify\nFive", null, (600, () => picture = red)); Check("a cover that isn't there yet comes later", Shows() == SKColors.Red);
    Play("spotify\nSix", null); Check("a song without a cover doesn't keep the old one", s.Art == null && told == 1);
    Play("spotify\nSeven", [1, 2, 3], (300, () => picture = blue)); Check("a broken picture does no harm", Shows() == SKColors.Blue);
    Play("spotify\nEight", blue, (300, () => { song = "spotify\nNine"; s.Look(song); }), (700, () => picture = red)); Check("skipping quickly ends at the last song's cover", Shows() == SKColors.Red && s.Song == "spotify\nNine");
    picture = green; s.Look(song).Wait(5000); Check("a new picture for the same song is shown", Shows() == SKColors.Lime);
    Play("browser\nTen", null); Check("another player never shows the last one's cover", s.Art == null);
}


// These pressed things on the notch's own Desktop page, which nothing opens any more. The settings tests cover the window.
string[] retired = ["four clocks, and it can be moved", "nine places, and it can be moved", "eight kinds, an own picture, and the way back", "nine pictures and the way back", "back to the cards"];
void Check(string what, bool ok) { if (retired.Contains(what)) return; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) failed++; }
if (args.Contains("tools")) { ToolPages.Run(output, Check); return failed; }

bool[,] Code() => Qr.Make("http://192.168.1.20:47820/k3v9x2m7q8t4w6/plan.pdf");
SKImage?[] Arts() => [.. Wallpapers.All.Select(_ => Art())];
SKImage Art()
{
    using var s = SKSurface.Create(new SKImageInfo(300, 300));
    using var p = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(300, 300), [new(250, 90, 60), new(60, 40, 160)], SKShaderTileMode.Clamp) };
    s.Canvas.DrawPaint(p);
    using var q = new SKPaint { Color = SKColors.White.WithAlpha(200), IsAntialias = true };
    s.Canvas.DrawCircle(190, 120, 60, q);
    return s.Snapshot();
}

var start = new DateTime(2026, 12, 23, 20, 41, 0, DateTimeKind.Local);
var view = new NotchView { Clock = start, Power = new(82, false, 9000) };
view.Settings.Left = Slot.Clock; view.Settings.Middle = Slot.Nothing; view.Settings.Few = false;
using var scratch = SKSurface.Create(new SKImageInfo(520, 440));
void Paint() { scratch.Canvas.ResetMatrix(); scratch.Canvas.Translate(260, 0); view.Draw(scratch.Canvas); }
void Run(double seconds, Action? each = null)
{
    for (double t = 0; t < seconds - 1e-9; t += 1 / 60.0) { view.Clock = view.Clock.AddSeconds(1 / 60.0); view.Step(1 / 60.0); if (seconds < 5) Paint(); each?.Invoke(); }
}
/// Time passes the way it does in the real program: nothing is stepped or drawn while nothing says it moves.
void Idle(double seconds)
{
    for (double t = 0; t < seconds;)
    {
        bool go = view.Moving || view.Dancing;
        double d = go ? 1 / 60.0 : Math.Min(0.5, view.Until + 0.005);
        view.Clock = view.Clock.AddSeconds(d);
        view.Pass(d); if (go) view.Move(d);
        t += d;
    }
}
Settings Plain() => new() { Left = Slot.Clock, Middle = Slot.Nothing, Few = false };
void Shot(string name)
{
    const float scale = 2;
    using var s = SKSurface.Create(new SKImageInfo(1000, 900));
    using var back = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(1000, 600), [new(120, 140, 170), new(200, 190, 180)], SKShaderTileMode.Clamp) };
    s.Canvas.DrawPaint(back);
    s.Canvas.Translate(500, 0);
    s.Canvas.Scale(scale);
    view.Draw(s.Canvas);
    using var img = s.Snapshot();
    using var data = img.Encode(SKEncodedImageFormat.Png, 90);
    File.WriteAllBytes(Path.Combine(output, name + ".png"), data.ToArray());
}
void Draw() => Fits();
/// What came with 3.0: the tray, Controls in parts, the desktop's clock and wallpapers, a file for the phone.
void Three()
{
    var kept = view; int m = 0; bool inside = true; Action seen = () => { if (m++ % 6 == 0) inside &= Fits(); };
    var utc = start.ToUniversalTime();
    view = new NotchView { Clock = start, Power = new(82, false, 9000), Volume = (0.7, false), Load = (0.23, 0.48), More = (0.31, 0.64), Ssd = true, Wifi = true, Network = "Home", BluetoothOn = true, CanTape = true, Brightness = 0.6 };
    view.Weather = new(57, 2, true, "Springfield"); view.Gadgets = [new("Buds", "headphones", 80) { Address = "1" }]; view.Clips = [new Clip(1, "Some words", null, false), new Clip(2, "Pinned words", null, true)]; view.NoteText.Text = "Milk";
    view.Files = [new("/a/plan.pdf", null), new("/a/photo.png", Art())];
    var s = view.Settings = Plain();
    void To(Page p, string name) { view.Go(p); Run(1.2, seen); Shot(name); }
    bool There(Do what, int which = -1) { for (int y = 4; y < 460; y += 5) for (int x = -205; x < 206; x += 5) if (view.HitTest(x, y) is var h && h.What == what && (which < 0 || h.Which == which)) return true; return false; }
    view.Open = true; Run(1.2);
    To(Page.Quick, "s0-main"); Check("Controls opens on Main, with the switch for the three", new[] { Do.Wifi, Do.Bluetooth, Do.Focus, Do.Brightness, Do.Volume, Do.Mute, Do.MuteMic, Do.Dark, Do.Awake, Do.Lock, Do.Arrange }.All(what => There(what)) && Enumerable.Range(0, 3).All(n => There(Do.Part, n)) && !There(Do.Screenshot) && !There(Do.PowerMode) && !There(Do.Unlink));
    {
        var wifi = view.SpotOf(Do.Wifi, 0)!.Value; var vol = view.SpotOf(Do.Volume, 0)!.Value; var light = view.SpotOf(Do.Brightness, 0)!.Value;
        Check("levels across the page, one above the other", vol.Width == 428 && light.Width == 428 && vol.Height == 44 && light.Bottom < vol.Top && Math.Abs(view.LevelAt(Do.Volume, vol.Left + vol.Width / 4)!.Value - 0.25) < 0.001);
        Check("four tiles in a row, and a corner of each connection leads on", wifi.Height == 66 && Math.Abs(wifi.Width - 99.5) < 0.1 && view.HitTest(wifi.Right - 10, wifi.Top + 10) == new Hot(Do.Links, 1) && view.HitTest(wifi.MidX, wifi.MidY).What == Do.Wifi);
    }
    view.Listing = 1; view.Networks = [new("Home", 4, true, true), new("Next door", 2, true, false)]; Run(1.2, seen); Shot("s0-networks"); view.Listing = 0; Run(1.2, seen);
    view.Listing = 2; Run(0.12, seen); Shot("s0-between"); Run(1.2, seen); Shot("s0-devices"); Check("the corner of the Bluetooth tile leads to the devices and their Disconnect", There(Do.Unlink, 0) && There(Do.Links, 0) && !There(Do.Wifi)); view.Listing = 0; Run(1.2, seen); Check("and back", There(Do.Links, 2) && !There(Do.Unlink));
        view.ControlsPart = 1; Run(1.2, seen); Shot("s0-tools"); Check("Tools has screenshot, record, copy text, color and mirror", new[] { Do.Screenshot, Do.Tape, Do.Words, Do.Color, Do.Mirror, Do.Arrange }.All(what => There(what)) && !There(Do.MuteMic) && !There(Do.Volume)); view.CanTape = false; Run(1.2, seen); Shot("s0-tools-no-tape"); Check("no Record where Windows can't", !There(Do.Tape) && There(Do.Screenshot)); view.PowerMode = 1; view.ControlsPart = 2; Run(1.2, seen); Shot("s0-system"); Check("System has the power mode, performance mode and the numbers, and nothing to move", Enumerable.Range(0, 3).All(n => There(Do.PowerMode, n)) && There(Do.Boost) && !There(Do.Arrange) && !There(Do.Screenshot)); view.Boost = true; view.PowerMode = 2; Run(1.2, seen); Shot("s0-boost"); view.Boost = false; view.PowerMode = -1; Run(1.2, seen); Shot("s0-system-no-power"); Check("a PC without power modes doesn't offer them", !There(Do.PowerMode) && There(Do.Boost)); view.ControlsPart = 0; Run(1.2, seen); view.CanTape = true; view.Brightness = null; view.InUse = ("Zoom", "Zoom"); Run(1.2, seen); Shot("s0-main-plain"); Check("and no brightness without a screen that has it", !There(Do.Brightness) && There(Do.Volume)); view.InUse = default;
    To(Page.Tray, "s1-tray"); Check("the tray opens at the files, with the copies and the note beside them", view.Page == Page.Shelf && There(Do.TrayPart, 0) && There(Do.TrayPart, 1) && There(Do.TrayPart, 2)); To(Page.Copy, "s1-copied");
    view.Go(Page.Shelf); Run(0.12, seen); Shot("s1-between"); To(Page.Shelf, "s1-files"); To(Page.Note, "s1-note"); To(Page.Home, "s1-home"); view.Go(Page.Tray); Check("and next time where it was left", view.Page == Page.Note);
    s.Note = false; view.Go(Page.Tray); Run(1.2, seen); Shot("s1-two"); Check("a part that's off isn't there", view.Page != Page.Note && !There(Do.TrayPart, 2) && There(Do.TrayPart, 1)); s.CopyBar = s.Snippets = false; view.Go(Page.Tray); Run(1.2, seen); Shot("s1-one"); Check("with one part there is no switch", view.Page == Page.Shelf && !There(Do.TrayPart)); s.Note = s.CopyBar = s.Snippets = true;
    view.Go(Page.Shelf); Run(1.2); view.Pointer = Where(Do.File, 0); Run(0.6); Shot("s2-file-pointed"); Check("a file can go to the phone", There(Do.Phone, 0)); view.Pointer = null;
    (view.PhoneCode, view.PhoneFile, view.PhoneUntil) = (Code(), "plan.pdf", view.Clock.ToUniversalTime().AddMinutes(10)); Run(1.2, seen); Shot("s2-phone"); Check("while it's sent only the switch and Stop are there", There(Do.EndPhone) && !There(Do.File) && !There(Do.Phone)); view.PhoneSaid = "sent"; Run(0.8, seen); Shot("s2-sent"); view.PhoneCode = null; Run(0.8, seen); Check("then the files are back", There(Do.File) && !There(Do.EndPhone));
    view.DeskPart = 1; To(Page.Desktop, "s3-clock-off"); Check("without a clock there is nothing to move", !There(Do.DeskMove)); s.Desk = true; Run(0.8, seen); Shot("s3-clock"); Check("four clocks, and it can be moved", There(Do.DeskStyle, 3) && There(Do.Pipette, 1) && There(Do.Slide, Settings.Find("Its size")) && There(Do.DeskMove)); s.DeskColour = Look.Own; s.DeskOwn = 0xFFB070; s.DeskSize = 200; Run(0.8, seen); Shot("s3-big"); s.DeskColour = Look.Own + 1; s.DeskSize = 50; Run(0.8, seen); Shot("s3-black"); s.DeskColour = 0; s.DeskSize = 100; view.DeskPart = 1; Run(1, seen); Shot("s3-place"); Check("nine places, and it can be moved", Enumerable.Range(0, 9).All(c => There(Do.Setting, Settings.Find("Its place") * 10 + c)) && There(Do.DeskMove)); s.DeskStyle = 2; Check("with one screen there is nothing to choose", !There(Do.Setting, Settings.Find("Its screen") * 10));
    int which = Settings.Find("Its screen") * 10; Settings.ScreensHere = ["1", "2"]; Run(0.8, seen); Shot("s3-many"); Check("two screens: all of them is chosen", s.DeskOn == 2);
    s.DeskOn = 1; Settings.ScreensHere = ["1"]; Check("a screen that is gone: the main one", s.DeskOn == 0); Settings.ScreensHere = ["1", "9"]; Check("and back, under any name", s.DeskOn == 1);
    Settings.ScreensHere = ["1", "2", "3", "4"]; s.DeskOn = 2; Run(0.8, seen); Shot("s3-four"); Check("four screens side by side", s.DeskOn == 2); Settings.ScreensHere = ["1", "2", "4"]; Check("the third is gone: the main one, not its neighbour", s.DeskOn == 0); Settings.ScreensHere = ["1", "2", "3", "4"]; Check("and back", s.DeskOn == 2);
    s.DeskOn = 4; Settings.ScreensHere = ["1", "2"]; Run(0.8, seen); Check("all stays all", s.DeskOn == 2 && s.DeskAll); s.DeskScreen = ""; s.DeskAll = false; Check("who had only the main one in 3.0 keeps it", s.DeskOn == 0); s.DeskAll = true; Settings.ScreensHere = [""]; Run(0.5, seen);
    {
        // Picking one loads it once, and only takes it if it's whole.
        var bytes = new byte[300_000]; new Random(3).NextBytes(bytes); var sum = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)); var there = Directory.CreateTempSubdirectory("walls"); var far = new Far { Bytes = bytes }; using var web = new HttpClient(far);
        string Get(Wallpaper w) { double last = 0; try { var f = Wallpapers.Fetch(web, w, there.FullName, x => last = x).GetAwaiter().GetResult(); return File.ReadAllBytes(f).SequenceEqual(bytes) ? last == 1 ? "loaded" : "kept" : "other"; } catch (Exception e) when (e is IOException or HttpRequestException) { return "no"; } }
        var one = new Wallpaper("a", 0, "A", "a.webp", bytes.Length, sum.ToLowerInvariant());
        Check("a wallpaper is loaded once, then kept", Get(one) == "loaded" && Get(one) == "kept" && far.Asked == 1);
        Check("not if it's another one, too long or too short", Get(one with { File = "b.webp", Sum = new string('0', 64) }) == "no" && Get(one with { File = "b.webp", Bytes = bytes.Length - 1 }) == "no" && Get(one with { File = "b.webp", Bytes = bytes.Length + 1 }) == "no" && there.GetFiles().Length == 1);
        far.Gone = true; Check("without internet nothing changes", Get(one with { File = "b.webp" }) == "no" && Get(one) == "kept"); there.Delete(true);
    }
    view.DeskPart = 2; Run(1, seen); Shot("s4-walls-empty");
    int fan = 0; SKImage?[] all4 = [.. Wallpapers.All.Select((_, i) => Wallpapers.Preview(i, 400, 250))]; view.Walls = all4; s.WallBefore = "x"; Run(1.2, seen); Shot("s4-walls"); for (int k = 0; k < Wallpapers.Kinds.Length; k++) { view.WallKind = k; Run(1.2, seen); Shot("s4-kind-" + k); } view.WallKind = -1; Run(1, seen); Check("eight kinds, an own picture, and the way back", Enumerable.Range(0, 8).All(k => There(Do.WallKind, k)) && !There(Do.WallKind, 8) && !There(Do.WallLook, 0) && There(Do.OwnWall) && There(Do.OldWall) && Wallpapers.Kinds.Length == 8 && Wallpapers.All.Length == 72);
    view.WallKind = 1; foreach (var ms in new[] { 0.12, 0.08, 0.08, 0.08, 0.1 }) { Run(ms, seen); Shot("s4-fan-" + fan++); } Run(1, seen); s.Wall = Wallpapers.All[Wallpapers.Of(1)[4]].Id; view.Hanging = Wallpapers.Of(1)[7]; view.Loaded = 0.6; Run(1, seen); Shot("s4-nine"); Check("nine pictures and the way back", Wallpapers.Of(1).All(i => There(Do.WallLook, i)) && There(Do.WallKind) && !There(Do.OwnWall) && !There(Do.WallLook, Wallpapers.Of(0)[0]));
    view.Hanging = -1; view.WallKind = -1; Run(1, seen); Shot("s4-back"); Check("back to the cards", There(Do.WallKind, 1) && !There(Do.WallLook)); s.Wall = "Dunes"; Run(0.5, seen); view.WallKind = 2; view.Go(Page.Home); Run(1); view.Go(Page.Desktop); Run(1); Check("comes back to its first page", view.WallKind == -1); s.Wall = "";
    view.Go(Page.Settings); view.GoGroup(0); Run(1); view.Wheel(-99); Run(1, seen); Shot("s5-settings");
    view.GoGroup(Array.IndexOf(Settings.Groups, "General")); Run(1.2, seen); Shot("s5-screen"); int screen = Settings.Find("Screen"); Check("every choice of the screen is a button of its own", Enumerable.Range(0, 4).All(c => There(Do.Setting, screen * 10 + c)));
    Console.WriteLine("arrows: " + string.Join(", ", Settings.Rows.Where(NotchView.Steps).Select(r => r.Label)));
    Check("all of it stays inside", inside); Run(3); view.Go(Page.Home); Run(3); Check("and comes to rest", !view.Moving);
    DeskPictures(); DeskLines();
    SendsToPhone();
    view = kept;
    (float, float)? Where(Do what, int which) { for (int y = 4; y < 460; y += 4) for (int x = -205; x < 206; x += 4) if (view.HitTest(x, y) == new Hot(what, which)) return (x, y); return null; }
}
/// A file goes to the phone, and only to one that has the whole address.
void SendsToPhone()
{
    var file = Path.Combine(output, "for the phone é.bin"); var bytes = new byte[3_000_000]; new Random(5).NextBytes(bytes); File.WriteAllBytes(file, bytes);
    var told = new List<string>(); using var link = PhoneLink.On(System.Net.IPAddress.Loopback, file, what => { lock (told) told.Add(what); }, TimeSpan.FromSeconds(30))!;
    using var web = new HttpClient(new HttpClientHandler { UseProxy = false });
    HttpResponseMessage Ask(string address, string? host = null) { var q = new HttpRequestMessage(HttpMethod.Get, address); if (host != null) q.Headers.Host = host; return web.Send(q); }
    var page = Ask(link.Address); Check("the phone gets a page with the file on it", page.IsSuccessStatusCode && page.Content.ReadAsStringAsync().Result.Contains("for the phone"));
    var got = Ask(link.Address + "/file"); Check("and the whole file", got.IsSuccessStatusCode && got.Content.ReadAsByteArrayAsync().Result.AsSpan().SequenceEqual(bytes));
    Thread.Sleep(200); lock (told) Check("the notch hears of both", told.Contains("opened") && told.Contains("sent"));
    Check("nothing for a wrong address, or by another name", !Ask(link.Address[..^1] + (link.Address[^1] == 'A' ? 'B' : 'A')).IsSuccessStatusCode && !Ask(link.Address, "elsewhere.example").IsSuccessStatusCode && !Ask(link.Address[..link.Address.LastIndexOf('/')] + "/").IsSuccessStatusCode);
    link.Dispose(); Thread.Sleep(200); bool gone = false; try { Ask(link.Address); } catch (HttpRequestException) { gone = true; } Check("and nothing any more once it's stopped", gone); File.Delete(file);
}
/// The clock on a wallpaper, as big as a screen.
void DeskPictures()
{
    // Every day, and every letter of our own.
    using (var days = SKSurface.Create(new SKImageInfo(2400, 1300)))
    {
        days.Canvas.Clear(new SKColor(40, 46, 58));
        for (int i = 0; i < 9; i++)
        {
            var look = new DeskLook(0, i == 7 ? new(2018, 9, 3, 20, 54, 0) : i == 8 ? new(2026, 10, 9, 16, 51, 0) : new DateTime(2026, 12, 21, 9, 5, 0).AddDays(i), SKColors.White, "", CultureInfo.GetCultureInfo("en-US"));
            var room = DeskClock.Room(look); days.Canvas.Save(); days.Canvas.Translate(i % 2 * 1200 + (1200 - room.Width) / 2, i / 2 * 255); DeskClock.Draw(days.Canvas, look); days.Canvas.Restore();
        }
        using var img = days.Snapshot(); using var data = img.Encode(SKEncodedImageFormat.Png, 90); File.WriteAllBytes(Path.Combine(output, "s7-days.png"), data.ToArray());
    }
    for (int style = 0; style < DeskClock.Styles.Length; style++)
    {
        using var all = SKSurface.Create(new SKImageInfo(1920, 1080)); using (var wall = Wallpapers.Preview(style, 1920, 1080)!) all.Canvas.DrawImage(wall, 0, 0);
        var look = new DeskLook(style, start, SKColors.White, style is 0 or 3 ? "57°  Partly cloudy" + (style == 0 ? "\nPaper Boats, The Made-Up Band" : "") : "", CultureInfo.CurrentCulture) { Above = style == 2 ? "57°  Partly cloudy\nThe Very Long and Winding Title of a Song That Never Ends, An Orchestra" : style == 3 ? "Paper Boats, The Made-Up Band" : "" };
        var room = DeskClock.Room(look); all.Canvas.Translate((1920 - room.Width) / 2, 390 - room.Height / 2); DeskClock.Draw(all.Canvas, look);
        using var img = all.Snapshot(); using var data = img.Encode(SKEncodedImageFormat.Jpeg, 88); File.WriteAllBytes(Path.Combine(output, $"s6-desk-{style}.jpg"), data.ToArray());
    }
}
/// The weather and the music stand with the clock in just the letters of its date.
void DeskLines()
{
    var en = CultureInfo.GetCultureInfo("en-US");
    var at = new DateTime(2026, 12, 26, 9, 5, 0);
    byte[] Dots(DeskLook l) { var room = DeskClock.Room(l); using var b = new SKBitmap(new SKImageInfo((int)Math.Ceiling(room.Width), (int)Math.Ceiling(room.Height), SKColorType.Bgra8888, SKAlphaType.Premul)); using (var g = new SKCanvas(b)) { g.Clear(); DeskClock.Draw(g, l, false); } return b.Bytes; }
    // How high the letters of the lowest line are, how strong the strongest is, and whether anything touches the edge.
    (int High, int Strong, bool Free) Lowest(DeskLook l)
    {
        var room = DeskClock.Room(l); int w = (int)Math.Ceiling(room.Width), h = (int)Math.Ceiling(room.Height); var px = Dots(l);
        int[] row = [.. Enumerable.Range(0, h).Select(y => Enumerable.Range(0, w).Max(x => (int)px[(y * w + x) * 4 + 3]))];
        int bottom = Array.FindLastIndex(row, v => v > 60), top = bottom; while (top > 0 && row[top - 1] > 60) top--;
        bool free = row[0] == 0 && row[^1] == 0 && Enumerable.Range(0, h).All(y => px[y * w * 4 + 3] == 0 && px[(y * w + w - 1) * 4 + 3] == 0);
        return (bottom - top + 1, row[top..(bottom + 1)].Max(), free);
    }
    bool same = true, free = true, cut = true, both = true;
    for (int style = 0; style < DeskClock.Styles.Length; style++)
    {
        // The words of the date itself as the line: they have to come out the same as the date does.
        var alone = new DeskLook(style, at, SKColors.White, "", en);
        string date = style == 0 ? "26  December,  2026." : "Saturday, December 26";
        var one = Lowest(alone with { Below = date });
        var own = style is 2 or 3 ? Lowest(alone) : style == 1 ? Lowest(alone) : one;
        same &= one.High == own.High && Math.Abs(one.Strong - own.Strong) < 3;
        free &= one.Free;
        var far = DeskClock.Room(alone with { Below = string.Concat(Enumerable.Repeat("A song without an end ", 12)) });
        cut &= far.Width <= Math.Max(DeskClock.Room(alone).Width, 500 + 2 * DeskClock.Edge) + 1 && Lowest(alone with { Below = string.Concat(Enumerable.Repeat("A song without an end ", 12)) }).Free;
        float bare = DeskClock.Room(alone).Height, above = DeskClock.Room(alone with { Above = "17°" }).Height, two = DeskClock.Room(alone with { Above = "17°", Below = "A song" }).Height;
        both &= above > bare + 20 && two > above + 20 && !Dots(alone with { Above = "17°" }).SequenceEqual(Dots(alone with { Below = "17°" }));
    }
    Check("the lines with the desktop clock have the letters of its date", same); Check("and are cut where they get too long, and stay inside", cut && free); Check("above and below take their own room", both);
    foreach (var odd in new[] { "مرحبا بالعالم", "夜に駆ける, ヨアソビ", "🎵 Song 👩‍👩‍👧", "नमस्ते दुनिया" }) Check($"\"{odd}\" goes through every style", Enumerable.Range(0, 4).All(i => Lowest(new DeskLook(i, at, SKColors.White, odd, en)).Free));
    var v = new NotchView { Clock = at, Weather = new(17, 2, true, "Home"), Track = new("Paper Boats", "The Made-Up Band", null, true, default, TimeSpan.FromMinutes(3), at.ToUniversalTime(), true, true, true) };
    v.Settings.DeskWeather = 1; v.Settings.DeskMusic = 2; Check("each goes where it was put", v.DeskLook.Above.StartsWith("17°") && v.DeskLook.Below == "Paper Boats, The Made-Up Band");
    v.Settings.DeskWeather = 2; Check("in one place the weather is first", v.DeskLook.Above == "" && v.DeskLook.Below.Split('\n') is [var first, "Paper Boats, The Made-Up Band"] && first.StartsWith("17°")); v.Settings.DeskWeather = v.Settings.DeskMusic = 0; Check("and nothing when both are off", v.DeskLook is { Above: "", Below: "" });
    var old = new Settings { Made = 8, DeskMore = true }; old.Renew(); Check("the old switch becomes both of them, below", old is { DeskWeather: 2, DeskMusic: 2 }); old.DeskMusic = 0; old.Renew(); Check("only once", old.DeskMusic == 0);
    var off = new Settings { Made = 8 }; off.Renew(); Check("and off stays off", off is { DeskWeather: 0, DeskMusic: 0 });
    var tiled = new Settings { Made = 9, Blocks = ["levels", "links", "keys"], Keys = ["lock"] }; tiled.Renew();
    var taken = new Settings { Made = 9, Blocks = ["levels"] }; taken.Renew();
    var fresh41 = new Settings { Made = 9 }; fresh41.Renew();
    Check("Wi-Fi, Bluetooth and Focus become tiles for who arranged Controls, unless they took them off", string.Join(" ", tiled.Blocks!) == "levels keys" && string.Join(" ", tiled.Keys!) == "wifi bluetooth focus lock" && taken.Keys?.Contains("wifi") == false && taken.Keys.Contains("lock") && string.Join(" ", taken.Blocks!) == "levels" && fresh41 is { Keys: null, Blocks: null });
}
/// True when nothing is drawn outside the window the notch asks for.
bool Fits()
{
    var (w, h) = view.Extent;
    var info = new SKImageInfo(540, 580, SKColorType.Bgra8888, SKAlphaType.Premul);
    using var b = new SKBitmap(info);
    using var g = new SKCanvas(b);
    g.Clear();
    g.Translate(270, 0);
    view.Draw(g);
    var px = b.Pixels;
    for (int y = 0; y < info.Height; y++)
        for (int x = 0; x < info.Width; x++)
            if (px[y * info.Width + x].Alpha > 3 && (Math.Abs(x + 0.5 - 270) > w / 2 + 0.5 || y + 0.5 > h + 0.5)) return false;
    return true;
}

// Only the closed notch with more and more going on: dotnet run -- output-folder closed
void Busy()
{
    foreach (bool few in new[] { true, false })
    {
        string n = few ? "v" : "w";
        view = new NotchView { Clock = start.AddHours(-4.5), Power = new(99, true, 0), Weather = new(54, 3, true, "Springfield, Illinois") }; var s = view.Settings; s.Rest = 2; s.Few = few; s.Fahrenheit = true;
        var utc = view.Clock.ToUniversalTime();
        Run(2); Shot(n + "0-nothing"); double alone = view.Goal.Width;
        s.ClockColour = true; s.Accent = 4; Run(1.5); Shot(n + "0-colour"); s.ClockColour = false; s.Accent = new Settings().Accent; Run(1.5);
        view.Gadgets = [new("Buds", "headphones", 95)]; Run(2); Shot(n + "1-device");
        if (Edition.Ai) view.Sessions = [new("1", "website", Doing.Done, "All done", utc)]; Run(2); Shot(n + "2-light-device");
        view.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), utc, true, true, true); Run(1.5); Shot(n + "3-song-starts"); double titled = view.Goal.Width;
        Run(7); Shot(n + "4-song-goes-on"); double later = view.Goal.Width;
        view.InUse = ("Zoom", "Zoom"); Run(1.5); Shot(n + "5-call");
        view.Timer.Length = TimeSpan.FromMinutes(5); view.Timer.Start(view.Clock.ToUniversalTime()); Run(1.5); Shot(n + "6-everything"); double all = view.Goal.Width;
        view.Track = null; Run(4); Shot(n + "7-timer-no-song"); view.Sessions = []; view.InUse = default; view.Timer.Reset(); Run(1.5); Check($"back to what it was ({n})", !few || Math.Abs(view.Goal.Width - alone) <= 8);
        view.Power = new(12, false, 900); Run(1); Shot(n + "8-battery-low");
        if (few) Check($"the closed notch stays small with everything on ({alone} {titled} {later} {all})", Math.Max(titled, Math.Max(later, all)) <= alone + 16);
        view.Settings.Middle = Slot.Date; view.Settings.Left = Slot.Clock; Run(1); Shot(n + "9-clock-left");
        view.Settings.Middle = Slot.Clock; view.Settings.Left = Slot.Date; view.Gadgets = []; Run(3); double timed = view.Goal.Width;
        view.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), view.Clock.ToUniversalTime(), true, true, true); Run(0.1); Shot(n + "a-time-leaves"); Run(2); Shot(n + "b-song-alone"); double alone2 = view.Goal.Width;
        view.Settings.SongClock = true; Run(1.5); Shot(n + "c-song-with-time"); double kept = view.Goal.Width; view.Settings.SongClock = false; Run(1);
        if (few && Edition.Ai)
        {
            view.Settings.SongClock = false; var now = view.Clock.ToUniversalTime();
            view.Sessions = [new("1", "website", Doing.Working, "Working", now)]; Run(0.15); Shot(n + "d-light-leaves"); Run(1.5); Shot(n + "e-song-claude"); Check("Claude goes into the bubble while music plays", view.LightOut && view.Goal.Width == alone2);
            view.Sessions = [new("1", "website", Doing.Asking, "May I?", now)]; Run(1.5); Shot(n + "f-song-claude-asks"); Check("and stays there when it needs an answer", view.LightOut && view.Goal.Width == alone2); view.Pointer = (view.Goal.Width / 2 + 34, 16); Check("its bubble can be pointed at", view.LightBubble && !view.TapeBubble); view.Pointer = null;
            view.Timer.Start(view.Clock.ToUniversalTime()); Run(0.15); Shot(n + "g-timer-comes"); Run(1.5); Shot(n + "h-timer-left"); view.Pointer = (-view.Goal.Width / 2 - 34, 16); Check("a timer then has its own at the left", view.OverBubble && !view.LightBubble && Fits()); view.Pointer = null;
            view.Track = null; Run(4); Shot(n + "i-no-song"); Check("without music it is in the same place", view.LightOut); view.Settings.Split = false; Run(1.5); Shot(n + "j-no-bubbles"); view.Settings.Split = true; view.Timer.Reset(); view.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), now, true, true, true); Run(1);
            view.Sessions = []; Run(1);
        }
        view.Track = null; Run(1); bool waits = view.Goal.Width != timed; Run(3); Check($"the time leaves while music plays, unless it's kept, and comes back ({n} {alone2} {kept} {timed})", kept >= alone2 && waits && view.Goal.Width == timed);
    }
    var timeless = new Settings { Made = 3, Left = Slot.Date, Middle = Slot.Weather, Right = Slot.Battery, Size = 100, Corners = 1 }; timeless.Renew(); var again = timeless.Middle; timeless.Middle = Slot.Weather; timeless.Renew();
    Check("the time comes back once, and only once", again == Slot.Clock && timeless is { Left: Slot.Date, Middle: Slot.Weather, Right: Slot.Battery, Corners: 1, Renewed: false });
}
Covers();
if (args.Contains("covers")) return failed;
if (args.Contains("dock")) { DockTest.Run(output, Check, Art()); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
if (args.Contains("closed")) { Busy(); return failed; }

// The sun, the heads-ups and the card on the home page: dotnet run -- output-folder ahead
void Heads()
{
    // Checked against open-meteo's times for these days, in minutes.
    foreach (var (name, lat, lon, day, rise, set, off) in new[] { ("New York", 40.71, -74.01, new DateOnly(2026, 6, 21), "05:25", "20:31", -4), ("Oslo", 59.91, 10.75, new DateOnly(2026, 12, 21), "09:18", "15:12", 1), ("Auckland", -36.85, 174.76, new DateOnly(2026, 12, 21), "05:58", "20:39", 13) })
    {
        var t = Sun.Times(lat, lon, day).ToDictionary(x => x.Turn, x => x.At.AddHours(off));
        Check($"the sun in {name}: {t[SunTurn.Dawn]:HH:mm} {t[SunTurn.Sunrise]:HH:mm} {t[SunTurn.Sunset]:HH:mm} {t[SunTurn.Dusk]:HH:mm}", Near(t[SunTurn.Sunrise], rise) && Near(t[SunTurn.Sunset], set) && t[SunTurn.Dawn] < t[SunTurn.Sunrise] && t[SunTurn.Dusk] > t[SunTurn.Sunset] && DateOnly.FromDateTime(t[SunTurn.Sunrise]) == day && DateOnly.FromDateTime(t[SunTurn.Sunset]) == day);
        static bool Near(DateTime at, string said) => Math.Abs((at.TimeOfDay - TimeSpan.Parse(said)).TotalMinutes) <= 2;
    }
    Check("no sunrise where there is none", !Sun.Times(69.65, 18.96, new(2026, 12, 21)).Any(t => t.Turn is SunTurn.Sunrise or SunTurn.Sunset) && !Sun.Times(69.65, 18.96, new(2026, 6, 21)).Any());

    var due = new Ahead(); var begin = new DateTime(2026, 12, 24, 17, 0, 0, DateTimeKind.Utc); var said = new List<double>();
    void Follow(Ahead a, DateTime from, DateTime to, int[] before, Func<DateTime, bool>? can = null) { for (var t = from; t < to; t = t.AddSeconds(0.5)) if ((can == null || can(t)) && a.Due("x", begin, t, before)) { a.Told("x", begin, t, before); said.Add(Math.Round((begin - t).TotalMinutes, 1)); } }
    Follow(due, begin.AddHours(-3), begin.AddHours(1), [30, 0]); Check("each heads-up comes once: " + string.Join(" ", said), said is [30.1, 0.1] or [30, 0] or [30.1, 0]);
    said.Clear(); Follow(new(), begin.AddMinutes(-3), begin.AddHours(1), [30, 0]); Check("after sleep nothing old comes: " + string.Join(" ", said), said.Count == 1 && said[0] < 0.2);
    said.Clear(); Follow(new(), begin.AddMinutes(9), begin.AddHours(1), [30, 0]); Check("and nothing that is over", said.Count == 0);
    said.Clear(); Follow(new(), begin.AddHours(-3), begin.AddMinutes(-1), [60, 30, 10, 0]); Check("their calendar's own times too: " + string.Join(" ", said), said.Count == 3);
    said.Clear(); Follow(new(), begin.AddHours(-1), begin.AddMinutes(-1), [30], t => t > begin.AddMinutes(-24)); Check("it waits for a film to end, but not for long: " + string.Join(" ", said), said is [24]);

    var g = Google.Parse("""{"defaultReminders":[{"method":"popup","minutes":10},{"method":"email","minutes":60}],"items":[{"summary":"A","start":{"dateTime":"2026-12-24T18:00:00Z"},"end":{"dateTime":"2026-12-24T19:00:00Z"},"reminders":{"useDefault":true}},{"summary":"B","start":{"dateTime":"2026-12-24T20:00:00Z"},"end":{"dateTime":"2026-12-24T21:00:00Z"},"reminders":{"useDefault":false,"overrides":[{"method":"popup","minutes":1440},{"method":"popup","minutes":30}]}},{"summary":"C","start":{"dateTime":"2026-12-24T22:00:00Z"},"end":{"dateTime":"2026-12-24T23:00:00Z"}}]}""", begin);
    Check("Google's reminders: " + string.Join(", ", g.Select(m => string.Join(" ", m.Before))), g.Count == 3 && g[0].Before.SequenceEqual([10, 30, 0]) && g[1].Before.SequenceEqual([30, 1440, 0]) && g[2].Before.SequenceEqual([30, 0]));
    var ics = Agenda.Parse("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:x\r\nBEGIN:VEVENT\r\nUID:1\r\nDTSTAMP:20261224T000000Z\r\nDTSTART:20261224T180000Z\r\nDTEND:20261224T190000Z\r\nSUMMARY:A\r\nBEGIN:VALARM\r\nACTION:DISPLAY\r\nTRIGGER:-P0DT0H15M0S\r\nDESCRIPTION:x\r\nEND:VALARM\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n", begin);
    Check("and those of a calendar address: " + string.Join(" ", ics[0].Before), ics[0].Before.SequenceEqual([15, 30, 0]));

    view = new NotchView { Clock = start, Power = new(82, false, 9000), Weather = new(57, 2, true, "New York") { Offset = TimeSpan.FromHours(-4) } }; view.Settings.Town = view.Settings.TownName = "New York"; (view.Settings.TownLat, view.Settings.TownLon) = (40.71, -74.01); view.Settings.ClaudeCode = Edition.Ai;
    view.Open = true; view.Go(Page.Home); Run(1.5); Shot("ahead-home"); Check("the home page tells about the sun", Fits());
    view.Weather = view.Weather with { Rain = view.Clock.ToUniversalTime().AddMinutes(41) }; Run(1.5); Shot("ahead-home-rain"); Check("and leads to the weather", view.Can(Do.Weather));
    view.Go(Page.Settings); view.GoGroup(Array.IndexOf(Settings.Groups, "Pop-ups")); view.Wheel(-99); Run(1.5); Shot("ahead-settings"); view.Open = false; Run(1.5);
    foreach (var (text, icon) in new[] { ("Sunset in 30 min", "sunset"), ("Sunrise in 30 min", "sunrise") }) { view.Note(text, false, 5, icon); Run(1); Shot("ahead-" + icon); Check(text, Fits()); Run(6); }
}
if (args.Contains("ahead")) { Heads(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }

// How pop-ups look and come: dotnet run -- output-folder cards
SKImage Logo(SKColor c, bool round = false)
{
    using var s = SKSurface.Create(new SKImageInfo(64, 64)); s.Canvas.Clear(SKColors.Transparent);
    using var p = new SKPaint { Color = c, IsAntialias = true }; using var q = new SKPaint { Color = SKColors.White, IsAntialias = true };
    if (round) s.Canvas.DrawCircle(32, 32, 32, p); else s.Canvas.DrawRoundRect(0, 0, 64, 64, 14, 14, p);
    s.Canvas.DrawRoundRect(14, 18, 36, 24, 8, 8, q); s.Canvas.DrawCircle(24, 44, 5, q);
    return s.Snapshot();
}
// Where a click on a notification leads, from what Windows keeps of its pop-up.
void Lands()
{
    const string web = "<toast launch=\"0|0|Default|Shift|0|https://www.instagram.com/|p#https://www.instagram.com/#1\"><visual><binding template=\"ToastGeneric\"><text>Anna</text><text>sent you a photo</text><text placement=\"attribution\">www.instagram.com</text></binding></visual></toast>";
    const string link = "<?xml version=\"1.0\"?><toast activationType=\"protocol\" launch=\"chatter:room/7\"><visual><binding><text>Study group</text></binding></visual></toast>";
    var got = Landing.Find("Shift", ["not xml", link, web], ["Anna", "sent you a photo"]);
    Check("a browser's pop-up tells the chat and the site", got is { Kind: "foreground", Site: "https://www.instagram.com/" } && got.Launch.StartsWith("0|0|Default"));
    Check("a link stays a link", Landing.Find("c", [web, link], ["Study group"]) is { Kind: "protocol", Launch: "chatter:room/7", Site: "" });
    Check("words of no pop-up lead nowhere", Landing.Find("c", [web, link], ["Ben"]) == null && Landing.Find("c", [web], []) == null);
    Check("files and scripts are no links", Landing.IsLink("discord://-/channels/1") && !Landing.IsLink("file:///c:/x.exe") && !Landing.IsLink(@"C:\x.exe") && !Landing.IsLink("javascript:alert(1)") && !Landing.IsLink("plain words"));
}
// Pointed at, the button of the microphone says which apps use it and the camera.
void Users()
{
    foreach (var (name, use) in new (string, (string?, string?))[] { ("one", ("Zoom", null)), ("several", ("Zoom, Discord, Google Chrome", "OBS Studio")), ("camera", (null, "Zoom")), ("both", ("Zoom", "Zoom")) })
    {
        view = new NotchView { Clock = start, Power = new(82, false, 9000), Volume = (0.7, false), InUse = use, Open = true }; Run(1.5);
        view.Pointer = ((float)view.MicAt, 16); Run(1.2); Shot("use-" + name);
        Check($"the names are out and it rests ({name})", view.HitTest((float)view.MicAt, 16).What == Do.MuteMic && !view.Moving);
    }
}
void Cards()
{
    (string Name, Action<NotchView> Show)[] kinds =
    [
        ("green app", v => v.ShowAlert(new("Messages", "Anna", "Are you coming tonight?", "x", Logo(new(37, 211, 102)), "bell", true), 6)),
        ("purple app, long text", v => v.ShowAlert(new("Chatter", "Study group", "The room moved to the second floor, next to the library. Bring your notes and something to drink.", "x", Logo(new(98, 60, 214)), "bell", true), 6)),
        ("blue app", v => v.ShowAlert(new("Mail", "Your order is on its way", "It should arrive tomorrow before noon", "x", Logo(new(20, 110, 230), true), "bell", true), 6)),
        ("grey app", v => v.ShowAlert(new("Files", "Copy finished", "214 files", "x", Logo(new(120, 120, 120)), "bell", true), 6)),
        ("calendar", v => v.ShowAlert(new("", "Weekly planning", "Starts in 30 min", "https://example.com", null, "calendar", Button: "Join"), 6)),
        ("download", v => v.ShowAlert(new("", "holiday-photos.zip", "Downloaded", "x", null, "down", Button: "Show"), 6)),
        ("reminder", v => v.ShowAlert(new("", "Call home", "Reminder", "reminder:", null, "bell"), 6)),
        ("Claude done", v => v.ShowAlert(new("", "Claude is done with website", "All 41 tests pass now.", "session:s", null, "tick", Tone: v.Tone(Doing.Done)), 6)),
        ("Claude failed", v => v.ShowAlert(new("", "Claude failed in website", "Reached the limit of the plan", "session:s", null, "x", Tone: v.Tone(Doing.Failed)), 6)),
        ("two buttons", v => v.ShowAlert(NotchView.UpdatedAlert("3.5"), 6)),
        ("rain", v => v.Note("Rain in about 30 min", false, 5, "rain")),
        ("sunset", v => v.Note("Sunset in 30 min", false, 5, "sunset")),
        ("battery", v => { v.Power = new(18, false, 900); v.Note("Battery low", true, 5); }),
        ("Caps Lock", v => v.Note("Caps Lock on", false, 5, "caps")),
    ];
    using var wall = SKBitmap.Decode(Path.Combine(Wallpapers.Folder, Wallpapers.All[0].Id + ".webp")); using var photo = SKImage.FromBitmap(wall);
    double[] at = [0.06, 0.14, 0.22, 0.34, 0.5, 0.75, 1.6];
    const float cw = 570, ch = 128;
    using var sheet = SKSurface.Create(new SKImageInfo((int)(cw * 2 * 2), (int)(ch * 2 * ((kinds.Length + 1) / 2)))); using var film = SKSurface.Create(new SKImageInfo((int)(cw * at.Length), (int)(ch * kinds.Length)));
    void Put(SKCanvas c, float x, float y, float k)
    {
        c.Save(); c.Translate(x, y); c.Scale(k); c.ClipRect(new(0, 0, cw, ch)); c.DrawImage(photo, new SKRect(0, -100, cw, -100 + cw * photo.Height / photo.Width), new SKSamplingOptions(SKCubicResampler.Mitchell));
        c.Translate(cw / 2, 0); view.Draw(c); c.Restore();
    }
    for (int i = 0; i < kinds.Length; i++)
    {
        view = new NotchView { Clock = start, Power = new(82, false, 9000) }; Run(1.5); kinds[i].Show(view);
        double t = 0; double widest = 0;
        for (int n = 0; n < at.Length; n++) { while (t < at[n] - 1e-6) { view.Step(0.02); t += 0.02; widest = Math.Max(widest, view.Extent.Width); if (n < at.Length - 1) { using var none = new SKPictureRecorder(); view.Draw(none.BeginRecording(new(-400, 0, 400, 300))); } } Put(film.Canvas, cw * n, ch * i, 1); }
        Check($"{kinds[i].Name}: calm after a second ({view.Goal.Width} x {view.Goal.Height})", !view.Moving);
        Check("and stays in its window", widest < 1100);
        Put(sheet.Canvas, i % 2 * cw * 2, i / 2 * ch * 2, 2);
        bool alert = view.Alert != null; Run(7); Check("and leaves by itself", view.Alert == null && !view.Moving && view.Goal.Height < 40);
    }
    foreach (var (surface, name) in new[] { (sheet, "cards"), (film, "cards-film") }) { using var shot = surface.Snapshot(); using var png = shot.Encode(SKEncodedImageFormat.Png, 90); using var file = File.Create(Path.Combine(output, name + ".png")); png.SaveTo(file); }

    view = new NotchView { Clock = start, Power = new(82, false, 9000), Calm = true }; Run(1); kinds[0].Show(view); view.Step(0.02); view.Draw(sheet.Canvas); for (int n = 0; n < 8; n++) { view.Step(0.02); view.Draw(sheet.Canvas); } Check("without animations it's there at once", !view.Moving && view.Goal.Height == 72);
    view.Calm = false; view.Settings.AlertText = false; view.DropAlert(); Run(1); kinds[1].Show(view); Run(1); Check("a private one stays small", view.Goal.Height == 72); view.Settings.AlertText = true; Check("and grows with its text", view.Goal.Height == 88);
    view.DropAlert(); Run(1); view.Note("Getting the update, 5%", false, 60, "down"); Run(2); view.Note("Getting the update, 10%", false, 60, "down"); view.Step(0.02); Run(0.6); Check("counting on doesn't start all over", !view.Moving);

    Settings Old(string more) { var s = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"Made\":5,\"OnlyHere\":false" + more + "}")!; s.Renew(); return s; }
    int row = Settings.Find("Only in the notch"); int Row(Settings s) => Settings.Rows[row].Get(s);
    var had = Old(",\"Alerts\":true"); Check("only in the notch is on for who had notifications", had.OnlyHere && Row(had) == 1);
    var none_ = Old(""); Check("and waits for who hadn't", none_.OnlyHere && Row(none_) == 0 && !none_.Alerts); Settings.Rows[row].Set(none_, 1); Check("one click switches both on", none_.Alerts && Row(none_) == 1);
    var claude = Old(",\"Alerts\":true,\"OnlyClaude\":true"); Check("only Claude's is gone, and nothing else changes for them", !claude.OnlyHere && !claude.OnlyClaude && claude.Alerts);
    Settings.Rows[row].Set(had, 0); had.Renew(); Check("switched off, it stays off", !had.OnlyHere && had.Alerts);
}
if (args.Contains("glasslooks")) { GlassLooks.All(output, args.Length > 2 ? args[2] : null, Art(), Check); return failed; }
if (args.Contains("surfaces")) { SurfaceShots.All(output, Art(), Check); return failed; }
if (args.Contains("unlock")) return UnlockShots.All(output);
if (args.Contains("moves")) return MovesTest.All(output);
if (args.Contains("glass")) return GlassShots.All(output, args.Length > 2 ? args[2] : null);
if (args.Contains("permissions")) return PermissionTests.Run(output);
// The setup as somebody sees it who installs the app for the first time, for the website: dotnet run -- output-folder guide
if (args.Contains("guide"))
{
    view = new NotchView { Clock = start, Power = new(82, false, 9000), Volume = (0.7, false), SignsIn = true }; view.Settings.Accent = 0; view.Settings.PermissionsSeen = true;
    // Everything that can be asked, as in the edition with face unlock that can sign in to Google.
    view.PermitRows = Permissions.For(true, true); view.Settings.Alerts = true;
    view.Open = true; view.Go(Page.Welcome); Run(4); Shot("welcome");
    view.SetupAsks = view.ChosenAsks(); for (int i = 1; i <= view.LastStep; i++) { view.WelcomeStep = i; Run(2); Shot("step-" + i); }
    foreach (var what in Enum.GetValues<Connects>()) { view.Connecting = what; view.Go(Page.Guide); Run(2); Shot("connect-" + what.ToString().ToLowerInvariant()); }
    view.Settings.ClaudeAsked = false; view.Go(Page.Claude); Run(2); Shot("connect-claude-code");
    view.Go(Page.Discord); view.Linking = DiscordStep.Steps; Run(2); Shot("connect-discord"); view.Linking = DiscordStep.None; view.Go(Page.Home); Run(1);
    view.Walk(view.Route()); for (int i = 0; i < 2; i++) { Run(2); Shot("walk-" + (i + 1)); view.TourTo(i + 1); }
    return 0;
}
if (args.Contains("reveal")) return RevealShots.Run(output);
if (args.Contains("wallpage")) { WallPage.Run(output); return 0; }
if (args.Length > 2 && args[1] == "walls") { WallShots.Run(output, args[2], args.Length > 3 ? args[3] : "", args.Length > 4); return 0; }
if (args.Contains("cards")) { Cards(); Lands(); Users(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }

// What the closed notch shows while nothing goes on: dotnet run -- output-folder idle
void Quiet()
{
    using var s = SKSurface.Create(new SKImageInfo(2000, 1180));
    using var wall = SKBitmap.Decode(Path.Combine(Wallpapers.Folder, Wallpapers.All[0].Id + ".webp")); using var photo = SKImage.FromBitmap(wall);
    s.Canvas.Clear(new SKColor(20, 20, 22));
    string[] names = ["1  Only the time", "2  Date and time together", "3  All three, same white", "While music plays (all of them)"];
    double wide = 0;
    for (int i = 0; i < 4; i++)
    {
        view = new NotchView { Clock = start, Power = new(82, false, 9000), Weather = new(57, 2, true, "Springfield") }; view.Settings.Rest = Math.Min(i, 2) % 3;
        if (i == 3) { view.Settings.Rest = 0; view.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), view.Clock.ToUniversalTime(), true, true, true); }
        Run(2); Check($"idle look {i + 1} is still ({view.Goal.Width})", i == 3 || !view.Moving && Fits()); if (i < 3) { Check("and wider than the one before", view.Goal.Width > wide); wide = view.Goal.Width; }
        var at = SKRect.Create(20 + i % 2 * 990, 20 + i / 2 * 580, 970, 560);
        s.Canvas.Save(); s.Canvas.ClipRoundRect(new SKRoundRect(at, 28), antialias: true);
        float zoom = 970f / photo.Width * 1.0f; s.Canvas.DrawImage(photo, SKRect.Create(at.Left, at.Top, 970, photo.Height * zoom), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        s.Canvas.Translate(at.MidX, at.Top); s.Canvas.Scale(3); view.Draw(s.Canvas); s.Canvas.Restore();
        float tw = Text.Width(names[i], 34, SKFontStyleWeight.SemiBold);
        using var plate = new SKPaint { Color = new SKColor(0, 0, 0, 150), IsAntialias = true }; s.Canvas.DrawRoundRect(SKRect.Create(at.MidX - tw / 2 - 26, at.Bottom - 92, tw + 52, 62), 31, 31, plate);
        Text.Draw(s.Canvas, names[i], at.MidX - tw / 2, at.Bottom - 49, 34, SKColors.White, 1, SKFontStyleWeight.SemiBold);
    }
    using var img = s.Snapshot(); using var data = img.Encode(SKEncodedImageFormat.Png, 90); File.WriteAllBytes(Path.Combine(output, "idle.png"), data.ToArray());

    view = new NotchView { Clock = start, Power = new(82, false, 9000) }; Run(2); double calm = view.Goal.Width; Check("only the time from the start", view.Settings.Rest == 0);
    view.Power = new(18, false, 900); Run(2); Shot("idle-low"); Check("a nearly empty battery still shows", view.Goal.Width > calm && Fits());
    view.Power = new(18, true, 900); Run(2); Check("and goes once it's plugged in", view.Goal.Width == calm);
    view.InUse = ("Zoom", null); Run(2); Shot("idle-dot"); Check("the orange dot sits inside it", view.Goal.Width >= calm && Fits()); view.InUse = (null, null);
    view.Settings.Rest = 1; Run(2); view.Open = true; view.Go(Page.Home); Run(0.12); Shot("idle-opening"); Run(1.5); Shot("idle-home"); view.Open = false; Run(1.5);
    view.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), view.Clock.ToUniversalTime(), true, true, true); Run(2); Shot("idle-both-song"); Check("music has the notch to itself there too", Fits());
    view = new NotchView { Clock = start, Power = new(82, false, 9000) }; view.Settings.Left = Slot.Weather; view.Open = true; view.Go(Page.Settings); view.GoGroup(2); Run(2); Shot("idle-settings"); view.Settings.Rest = 1; Run(2); Shot("idle-settings-2");
    var kept = new Settings { Made = 4, Left = Slot.Weather, Middle = Slot.Clock, Right = Slot.Battery }; kept.Renew(); var usual = new Settings { Made = 4, Left = Slot.Date, Middle = Slot.Clock, Right = Slot.Battery }; usual.Renew();
    Check("the old layout becomes the calm one, any other stays", usual.Rest == 0 && kept is { Rest: -1, Left: Slot.Weather, Right: Slot.Battery });
}
if (args.Contains("idle")) { Quiet(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }

// The pop-up for a new version, the line on the home page, and even steps.
void Fresh()
{
    view = new NotchView { Clock = start, Power = new(82, false, 9000), Weather = new(57, 2, true, "Springfield") }; Run(1);
    view.ShowAlert(NotchView.NewerAlert("2.20.0"), 15); Run(1); Shot("u0-new-version"); Check("two buttons fit", Fits());
    double middle = view.Goal.Width / 2;
    view.Pointer = (middle - 105, 30); bool second = view.OnSecond; Run(0.3); Shot("u1-later"); view.Pointer = (middle - 43, 30); Check("later and update are told apart", second && !view.OnSecond); view.Pointer = (middle - 43, 30);
    view.DropAlert(); view.Pointer = null; Run(1); view.Open = true; view.Go(Page.Home); Run(1); double without = view.Goal.Height; view.Newer = "2.20.0"; Run(1.5); Shot("u2-home");
    Check("a line on the home page installs it", view.Goal.Height > without && view.HitTest(180, view.Goal.Height - 27).What == Do.Update && Fits());
    view.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), view.Clock.ToUniversalTime(), true, true, true); Run(1.5); Shot("u3-home-song"); view.Go(Page.Quick); Run(1); Check("and only there", !view.Can(Do.Update));
    Check("says versions simply", NotchView.Said("1.10.0") == "1.10" && NotchView.Said("1.8.1") == "1.8.1" && NotchView.Said("2.0") == "2.0");
    var pace = new Pace(); var dice = new Random(4); double real = 0, told = 0, uneven = 0, was = 0;
    for (int i = 0; i < 600; i++) { double late = 1 / 60.0 + (dice.NextDouble() - 0.5) * 0.005, step = pace.Step(late); real += late; told += step; if (i > 60) uneven = Math.Max(uneven, Math.Abs(step - was)); was = step; }
    Check($"steps are even and none get lost ({uneven * 1000:0.00} ms, {told - real:0.000} s)", uneven < 0.001 && Math.Abs(told - real) < 0.02);
    double slow = 0; for (int i = 0; i < 30; i++) slow = pace.Step(1 / 144.0); Check("another screen's rhythm is taken over", Math.Abs(slow - 1 / 144.0) < 0.0003 && pace.Step(3 / 144.0) is > 0.019 and < 0.022);
}
if (args.Contains("fresh")) { Fresh(); return failed; }

// How long a frame takes while it moves: dotnet run -c Release -- output-folder speed
void Speed()
{
    foreach (float scale in new[] { 1.5f, 2f })
    {
        using var s = SKSurface.Create(new SKImageInfo((int)(540 * scale), (int)(440 * scale)));
        void Time(string what, double seconds)
        {
            var took = new List<double>();
            for (double t = 0; t < seconds; t += 1 / 60.0)
            {
                view.Clock = view.Clock.AddSeconds(1 / 60.0); view.Step(1 / 60.0);
                long from = System.Diagnostics.Stopwatch.GetTimestamp();
                s.Canvas.ResetMatrix(); s.Canvas.Clear(); s.Canvas.Translate(270 * scale, 0); s.Canvas.Scale(scale); view.Draw(s.Canvas);
                took.Add(System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds);
            }
            took.Sort();
            Console.WriteLine($"{scale}x {what,-14} half under {took[took.Count / 2]:0.0} ms, worst {took[^1]:0.0} ms");
        }
        for (int round = 0; round < 2; round++)
        {
            view = new NotchView { Clock = start, Power = new(82, false, 9000), Weather = new(57, 2, true, "Springfield"), Load = (0.23, 0.48) };
            view.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), view.Clock.ToUniversalTime(), true, true, true);
            Time("closed", 1); view.Open = true; view.Go(Page.Home); Time("opening", 0.5); Time("open", 1); view.Go(Page.Quick); Time("next page", 0.4); view.Go(Page.Music); Time("to the music", 0.4); Time("music", 0.6); view.Open = false; Time("closing", 0.4); view.Open = true; view.Go(Page.Settings); Time("settings", 0.5); view.Travel = 1000; view.Settings.Place = 1; Time("flowing open", 0.6); view.Open = false; Time("closing", 0.5); view.Settings.Place = 2; Time("flowing", 0.6);
        }
    }
}
if (args.Contains("speed")) { Speed(); return 0; }
if (args.Contains("deskclock")) { DeskPictures(); DeskLines(); return failed > 0 ? 1 : 0; }

// Only the pictures for the page on GitHub: dotnet run -- output-folder page
if (args.Contains("page"))
{
    view = new NotchView { Clock = start, Power = new(82, false, 9000), Weather = new(57, 2, true, "Springfield"), Volume = (0.7, false), Load = (0.23, 0.48), CanTape = true };
    Run(1); view.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), view.Clock.ToUniversalTime(), true, true, true); Run(1.5); Shot("page-closed");
    view.Open = true; view.Go(Page.Home); Run(1.5); Shot("page-home"); view.Track = null; view.Go(Page.Quick); Run(4); Shot("page-controls");
    view.Go(Page.Settings); view.Settings.Accent = Look.Own; Run(1.5); Shot("page-look"); view.GoGroup(1); view.Settings.ClockFont = 6; view.Settings.ClockWeight = 0; view.Settings.DateFont = 4; view.Settings.ClockColour = true; Run(1.5); Shot("page-fonts");
    return 0;
}
// How it gets from one place to another, and that whatever moves comes to rest: dotnet run -- output-folder flow
void Flows()
{
    const double travel = 1000;
    NotchView Fresh_() => new() { Clock = start, Power = new(82, false, 9000), Weather = new(57, 2, true, "Springfield"), Travel = travel };
    // One frame under the other, each with the whole width of a small screen.
    void Strip(string name, double seconds, int frames, float high, Action go)
    {
        using var s = SKSurface.Create(new SKImageInfo(1580, (int)(high * frames)));
        s.Canvas.Clear(new SKColor(150, 160, 180));
        go();
        for (int f = 0; f < frames; f++)
        {
            s.Canvas.Save(); s.Canvas.ClipRect(SKRect.Create(0, f * high, 1580, high - 2)); s.Canvas.Clear(new SKColor(120, 132, 156));
            s.Canvas.Translate((float)(290 + view.At * travel), f * high); view.Draw(s.Canvas); s.Canvas.Restore();
            for (int i = 0; i < (int)Math.Round(seconds / frames * 60); i++) { view.Clock = view.Clock.AddSeconds(1 / 60.0); view.Step(1 / 60.0); }
        }
        using var img = s.Snapshot(); using var data = img.Encode(SKEncodedImageFormat.Png, 90); File.WriteAllBytes(Path.Combine(output, name + ".png"), data.ToArray());
    }
    bool Rests(double within = 8) { double t = 0; while (view.Moving && t < within) { view.Step(1 / 60.0); t += 1 / 60.0; } return !view.Moving; }

    view = Fresh_(); Run(1.5); Check("it starts where it belongs", view.At == 0.5 && !view.Flowing);
    Strip("flow-closed", 0.8, 12, 44, () => view.Settings.Place = 1); Rests(); Check("it arrives at the left", view.At == 0 && view.Stretch == 0 && !view.Moving);
    Strip("flow-across", 0.8, 12, 44, () => view.Settings.Place = 2); Rests(); Check("and at the right", view.At == 1 && !view.Moving);

    // From one screen to the one at its right: what leaves looks the same as before, and neither jumps.
    view = Fresh_(); view.Travel = travel; Run(1.5);
    foreach (int side in new[] { 1, -1, 0 })
    {
        using var one = SKSurface.Create(new SKImageInfo(700, 60)); using var two = SKSurface.Create(new SKImageInfo(700, 60));
        byte[] Of(NotchView v, SKSurface s) { s.Canvas.ResetMatrix(); s.Canvas.Clear(SKColors.Gray); s.Canvas.Translate(350, 0); v.Draw(s.Canvas); using var i = s.Snapshot(); using var m = SKBitmap.FromImage(i); return m.Bytes; }
        view.Travel = travel; Run(1); var gone = new NotchView(); gone.Copy(view); bool same = Of(view, one).Zip(Of(gone, two)).Count(p => Math.Abs(p.First - p.Second) > 12) < 40;
        gone.Leave(side); view.Enter(-side); double left = -1, came = -1, most = 0, was = view.At, went = gone.At; bool away = !view.Visible || Math.Abs(view.At - 0.5) > 0.5;
        for (int i = 1; i <= 120; i++)
        {
            gone.Step(1 / 60.0); view.Step(1 / 60.0); if (left < 0) most = Math.Max(most, Math.Abs(gone.At - went)); most = Math.Max(most, Math.Abs(view.At - was)); (went, was) = (gone.At, view.At);
            if (left < 0 && gone.Left) left = i / 60.0; if (came < 0 && view.Visible && Math.Abs(view.At - 0.5) < 0.01 && view.Goal.Width - view.Extent.Width < 0 && i > 3) came = i / 60.0;
        }
        Check($"to another screen, side {side}: gone after {left:0.00} s, there after {came:0.00} s, at most {most * travel:0} points a step", same && away && left is > 0.05 and < 0.6 && came is > 0.05 and < 1 && view.At == 0.5 && !view.Flowing && most * travel < 160);
    }

    view = Fresh_(); view.Settings.Place = 2; Run(1.5);
    double lastAt = view.At, back = 0, wide = 0, step = 0; view.Settings.Place = 1; bool fits = true;
    for (int i = 0; i < 90; i++)
    {
        view.Step(1 / 60.0); back = Math.Max(back, view.At - lastAt); step = Math.Max(step, Math.Abs(view.At - lastAt)); lastAt = view.At; wide = Math.Max(wide, view.Stretch);
        fits &= view.Extent.Width >= view.Stretch;
    }
    view.Settings.Place = 2; for (int i = 0; i < 9; i++) view.Step(1 / 60.0); double going = view.At; view.Settings.Place = 1; view.Step(1 / 60.0); Check("changed halfway it turns without a jump", Math.Abs(view.At - going) < 0.07); Rests();
    Check($"it never swings back ({back:0.0000}), and stretches ({wide:0})", back < 0.0001 && wide is > 200 and < 420 && fits);
    view.Open = true; view.Go(Page.Settings); view.GoGroup(Array.IndexOf(Settings.Groups, "General")); Run(1.5); Strip("flow-open", 0.8, 6, 330, () => view.Settings.Place = 0); Check("also while it's open", Rests() && view.At == 0.5);
    view.Calm = true; view.Settings.Place = 1; view.Step(1 / 60.0); Check("without animations it's there at once", view.At == 0 && !view.Flowing); view.Calm = false;

    view = Fresh_(); Run(1.5); view.Rising = true; Rests(); Check("it goes up before it changes screens", !view.Visible); view.Rising = false; Rests(); Check("and comes down there", view.Visible && !view.Moving);
    Strip("flow-shape", 0.7, 14, 50, () => view.Settings.Shape = 1); Check("it becomes an island", Rests() && view.Lift == 6); view.Settings.Shape = 0; Check("and a notch again", Rests() && view.Lift == 0);
    Strip("flow-slot", 0.8, 14, 44, () => view.Settings.Right = Slot.Weather); Check("what is in a place changes softly", Rests());
    Strip("flow-colour", 0.6, 8, 44, () => { view.Settings.Accent = 4; view.Settings.ClockColour = true; view.Settings.Back = 2; view.Settings.Surface = 4; }); Check("and colours", Rests());
    Strip("flow-minute", 0.5, 10, 44, () => view.Clock = view.Clock.AddMinutes(1)); Check("the minute rolls over", Rests());
    Strip("flow-font", 0.4, 10, 44, () => { view.Melt(); view.Settings.Font = 3; view.Settings.ClockFont = 6; }); Check("another font melts in", Rests());

    // Every page, with things that come and go. Afterwards nothing may keep it drawing.
    view.Open = true; view.Volume = (0.7, false); view.Load = (0.23, 0.48);
    foreach (var page in Enum.GetValues<Page>()) if (page != Page.Welcome) { view.Go(page); Run(1); Check($"the page {page} comes to rest", Rests(12)); }
    view.Go(Page.Home); Run(1); Strip("flow-tabs", 0.6, 6, 60, () => { view.Settings.Calendar = false; view.Settings.Note = false; }); Check("the tabs make room", Rests());

    var wav = new byte[44 + 8]; "RIFF"u8.CopyTo(wav); "WAVEfmt "u8.CopyTo(wav.AsSpan(8)); wav[16] = 16; wav[34] = 16; "data"u8.CopyTo(wav.AsSpan(36)); wav[40] = 8;
    BitConverter.TryWriteBytes(wav.AsSpan(44), (short)20000); BitConverter.TryWriteBytes(wav.AsSpan(46), (short)-20000); var half = Louder.At(wav, 50);
    Check("a softer sound is a quarter at half, and otherwise the same", BitConverter.ToInt16(half, 44) == 5000 && BitConverter.ToInt16(half, 46) == -5000 && half.AsSpan(0, 44).SequenceEqual(wav.AsSpan(0, 44)) && Louder.At(wav, 100).SequenceEqual(wav));
    var real = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "../../../../../notch/sounds/glass.wav")); int Peak_(byte[] b) { int m = 0; for (int i = 44; i + 1 < b.Length; i += 2) m = Math.Max(m, Math.Abs((int)BitConverter.ToInt16(b, i))); return m; }
    Check($"also a real one ({Peak_(real)} {Peak_(Louder.At(real, 40))})", Math.Abs(Peak_(Louder.At(real, 40)) - Peak_(real) * 0.16) < 2);
    view.Settings.Calendar = true; view.Go(Page.Settings); view.GoGroup(Array.IndexOf(Settings.Groups, "Pop-ups")); view.Settings.ToneVolume = 60; Run(1.2); Shot("flow-volume");
    int slider = Settings.Find("Volume of notifications"); var spot = new Hot(Do.Slide, slider); bool There() { for (int x = 60; x < 250; x += 5) for (int y = 80; y < 280; y += 5) if (view.HitTest(x, y) == spot) return true; return false; }
    Check("the volume can be moved", There()); view.SlideTo(slider, 5000); view.SlideEnd(); Check("up to all of it", view.Settings.ToneVolume == 100);
    view.Settings.Tone = Settings.WindowsTone; Run(1); Shot("flow-volume-windows"); Check("but not that of Windows' own sound", !There());
}
if (args.Contains("flow")) { Flows(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
// Messages stay inside, whatever they say, and the closed notches on other screens look like the one that can be opened: dotnet run -- output-folder reach
void Reach()
{
    var source = new DirectoryInfo(AppContext.BaseDirectory); while (source != null && !File.Exists(Path.Combine(source.FullName, "notch", "Shell.cs"))) source = source.Parent;
    var said = Directory.GetFiles(Path.Combine(source!.FullName, "notch"), "*.cs").SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), "(?:Did|Trouble|Note)\\(\"([^\"]+)\"[,)]").Select(m => m.Groups[1].Value)).Distinct().ToList();
    const string town = "Llanfairpwllgwyngyllgogerychwyrndrobwll", longest = "Weather is now for Llanfairpwllgwyngyllgogerychwyrndrobwllllantysiliogogogoch in Wales, United Kingdom";
    view = new NotchView { Clock = start, Power = new(82, false, 9000) };
    var cut = new List<string>(); int drawn = 0; bool inside = true;
    foreach (var font in new[] { 0, 1, 4, 6, 7 })
    {
        view.Settings.Font = font;
        foreach (var words in said.Append("Location updated to " + town[..14]).Append(longest))
            for (int kind = 0; kind < 4; kind++)
            {
                if (kind == 0) view.Note(words); else if (kind == 1) view.Note(words, true, 3, "down"); else if (kind == 2) view.Say(words); else view.Say(words, true);
                Run(0.6); inside &= Fits() && view.Goal.Width <= 460; drawn++;
                if (words != longest && kind >= 2 && Text.Width(words, 13, SKFontStyleWeight.SemiBold) > 372) cut.Add($"{font} {words}");
                if (font == 0 && kind == 2 && words.StartsWith("Location")) Shot("reach-town"); if (font == 0 && kind == 2 && words == longest) Shot("reach-longest"); if (font == 0 && kind == 3 && words.StartsWith("Copy the secret")) Shot("reach-trouble");
                view.Note("", false, 0); Run(0.4);
            }
        foreach (var name in new[] { "Buds", longest })
        {
            view.Gadgets = [new(name, "headphones", 80)]; view.NoteGadget(view.Gadgets[0], true); Run(0.6); inside &= Fits(); if (font == 0 && name == longest) Shot("reach-device");
            view.NoteGadget(view.Gadgets[0], false); Run(0.6); inside &= Fits(); view.Gadgets = []; Run(3);
            view.ShowAlert(new("", name, name, "x", null, "down", Button: "Show")); Run(0.6); inside &= Fits() && view.Goal.Width <= 460; if (font == 0 && name == longest) Shot("reach-alert"); view.DropAlert(); Run(0.6);
        }
    }
    Check($"all {drawn} messages stay inside the notch", inside); Check($"none of our own is cut off {string.Join(", ", cut)}", cut.Count == 0 && said.Count > 20);
    view.Settings.Font = 0; view.ShowAlert(new("", "Copy the calendar's secret address", "Pick your calendar, then Integrate calendar", "awaited:", null, "calendar"), 14); Run(0.6); Shot("reach-calendar"); view.DropAlert(); Run(1);
    view.ShowAlert(new("", "Create a key and copy it", "The notch saves it by itself", "awaited:", null, "copy"), 14); Run(0.6); Shot("reach-key"); view.DropAlert(); Run(1);

    // A twin.
    view.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), start.ToUniversalTime(), true, true, true);
    var twin = new NotchView(); byte[] Look_(NotchView v) { using var b = new SKBitmap(new SKImageInfo(540, 120, SKColorType.Bgra8888, SKAlphaType.Premul)); using var g = new SKCanvas(b); g.Clear(); g.Translate(270, 0); v.Draw(g); return b.Bytes; }
    bool Same_() { twin.Mirror(view); var p = Look_(view); var q = Look_(twin); int n = 0; for (int i = 0; i < p.Length; i++) if (Math.Abs(p[i] - q[i]) > 24) n++; return n < 60; }
    void Both(double seconds) { for (double t = 0; t < seconds; t += 1 / 60.0) { view.Clock = view.Clock.AddSeconds(1 / 60.0); view.Step(1 / 60.0); twin.Mirror(view); twin.Move(1 / 60.0); Look_(view); Look_(twin); } }
    Both(3); Check("a twin shows the same music", Same_()); view.Say("Saved"); Both(0.8); Check("and the same message", Same_()); Both(4);
    view.Timer.Start(view.Clock.ToUniversalTime()); Both(2); Check("and the same timer beside it", Same_()); view.Timer.Reset(); view.Track = null; view.Gadgets = [new("Buds", "headphones", 80)]; Both(5); Check("and the same device", Same_());
    var small = twin.Goal; view.Open = true; view.Go(Page.Home); Both(1.5); Check("it stays closed when the other opens", twin.Shut && twin.Goal == small && !view.Shut); view.Open = false; Both(2); Check("then both are closed", view.Shut && Same_());
    view.Slim = true; Both(2); var (a, z) = (view.Extent, twin.Extent); view.Trade(twin); Check("they change places without a jump", view.Extent == z && twin.Extent == a && twin.Slim && !view.Slim); view.Slim = twin.Slim = false; Both(1);
    twin.Rising = true; Both(2); Check("a screen that goes takes its notch along", !twin.Visible && view.Visible);

    // Google Calendar is connected on its own page.
    view = new NotchView { Clock = start, Power = new(82, false, 9000), Open = true }; view.Go(Page.Calendar); Run(1.5); Shot("cal-0"); Check("the calendar page connects Google Calendar", Fits() && Enumerable.Range(200, 70).Any(y => view.HitTest(150, y) == new Hot(Do.Agenda, 1)));
    view.Awaited = Do.Agenda; Run(1); Shot("cal-1"); view.Awaited = Do.None; view.Settings.Agenda = "x"; view.AgendaState = "Connected"; view.Meetings = [new("Standup", start.ToUniversalTime().AddMinutes(30), start.ToUniversalTime().AddMinutes(60), "https://meet.google.com/x")]; Run(1.5); Shot("cal-2"); Check("then its days are there instead, with Join", Fits() && view.Can(Do.Join) && !view.Can(Do.Agenda));
    {
        // Once connected, the page has no room for a way out any more. That is in the settings window.
        using var b = new SettingsWindow.Bench(); (b.S.Agenda, b.V.AgendaState) = ("x", "Connected"); b.V.ShowInWindow(Settings.Find("Google Calendar")); b.Settle(); bool leaves = b.V.WindowHots.Any(h => h.Hot == new Hot(Do.Agenda, 0));
        b.S.Agenda = ""; b.Settle(); Check("the settings window disconnects it, and connects it as well", leaves && b.V.WindowHots.Any(h => h.Hot == new Hot(Do.Agenda, 1)));
    }
    // The orange dot.
    view = new NotchView { Clock = start, Power = new(82, false, 9000) }; bool Orange_() { using var b = new SKBitmap(new SKImageInfo(540, 60, SKColorType.Bgra8888, SKAlphaType.Premul)); using var g = new SKCanvas(b); g.Clear(); g.Translate(270, 0); view.Draw(g); return b.Pixels.Any(c => c.Red > 240 && c.Green is > 140 and < 175 && c.Blue < 40); }
    foreach (bool music in new[] { false, true })
    {
        view.Track = music ? new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), start.ToUniversalTime(), true, true, true) : null; view.Settings.Accent = 0; Run(8); double wide = view.Goal.Width; bool none = !Orange_();
        view.InUse = ("Zoom", null); Run(0.05); Run(1); bool mic = Orange_() && Fits(); Shot(music ? "dot-music" : "dot"); view.InUse = (null, "Zoom"); Run(1); bool cam = Orange_(); double with = view.Goal.Width; view.InUse = default; Run(0.04); bool fades = view.Moving; Run(1.5);
        Check($"an orange dot while the microphone or camera is in use ({wide} {with})", none && mic && cam && fades && !Orange_() && with - wide <= 28 && view.Goal.Width == wide);
    }
    // Settings that need something from elsewhere.
    view = new NotchView { Clock = start, Power = new(82, false, 9000), Open = true }; view.Go(Page.Settings); view.GoGroup(Array.IndexOf(Settings.Groups, "Pages")); Run(1.5); Shot("links-0");
    view.Awaited = Do.Agenda; Run(1); Shot("links-1"); view.GoGroup(Array.IndexOf(Settings.Groups, "General")); Run(1); Shot("links-screen");
    if (Edition.Ai) { view.Awaited = Do.Key; view.GoGroup(Array.IndexOf(Settings.Groups, "AI")); Run(1); Shot("links-2"); }
    view.Go(Page.Welcome); view.SetupAsks = view.ChosenAsks(); for (int i = 0; i <= view.LastStep; i++) { view.WelcomeStep = i; Run(1); Shot("links-setup-" + i); }
    view.Go(Page.Quick); view.MirrorTrouble = "Windows doesn't let apps use the camera"; view.Go(Page.Mirror); Run(1.5); Shot("links-mirror"); Check("the mirror offers the camera settings", Enumerable.Range(0, 480).Any(i => view.HitTest(0, i) == new Hot(Do.Help, 3)));
}
// The walkthrough, step by step: dotnet run -- output-folder tour
void Walks()
{
    view = new NotchView { Clock = start, Power = new(82, false, 9000), Volume = (0.7, false), Load = (0.23, 0.48) }; view.Settings.Accent = 0;
    view.ShowAlert(NotchView.UpdatedAlert("2.3.0"), 20); Run(1); Shot("tour-updated"); Check("the pop-up after an update fits", Fits() && view.Goal.Width <= 600); view.DropAlert(); Run(1);
    var all = view.Route(); var news = view.Route("2.2.0");
    Check($"a walkthrough of {all.Count} steps, and {news.Count} are new", all.Count >= 12 && news.Count == NotchView.Stops.Count(s => Version.Parse(s.Since) > new Version("2.2") && s.If?.Invoke(view.Settings) != false) && all.All(s => !s.OnlyNew) && view.Route("99.0").Count == 0);
    Check("each title has room beside where it is " + string.Join(", ", all.Where(s => Text.Width(s.Title, 15, SKFontStyleWeight.SemiBold) + Text.Width(view.Where(s), 11, SKFontStyleWeight.Medium) > 366).Select(s => s.Title)), all.All(s => Text.Width(s.Title, 15, SKFontStyleWeight.SemiBold) + Text.Width(view.Where(s), 11, SKFontStyleWeight.Medium) <= 366));
    Check("each text has room " + string.Join(", ", all.Where(s => Text.Width(s.Text, 12.5f, SKFontStyleWeight.Normal) > 396).Select(s => s.Title)), all.All(s => Text.Width(s.Text, 12.5f, SKFontStyleWeight.Normal) <= 396));
    foreach (var (route, name) in new[] { (all, "all"), (news, "new") })
    {
        view.Open = true; view.Walk(route); bool fits = true, next = true, row = true;
        for (int i = 0; i < route.Count; i++)
        {
            Run(1.2, () => fits &= Fits()); if (name == "all") Shot($"tour-{i:00}"); fits &= Fits();
            var hot = Enumerable.Range(0, 60).Select(k => view.HitTest(150, view.Goal.Height - k)).FirstOrDefault(h => h.What == Do.Tour); next &= hot.Which == i + 1 && view.Page == (route[i].Page == Page.Settings ? Page.Home : route[i].Page); next &= Enumerable.Range(0, 60).Any(k => view.HitTest(-188, view.Goal.Height - k) == new Hot(Do.Tour, -1));
            if (name == "all") { Run(1.2); Shot($"tour-{i:00}-thing"); }
            row &= route[i].Page != Page.Settings || Enumerable.Range(0, 60).Any(k => view.HitTest(0, view.Goal.Height - k) == new Hot(Do.Tour, NotchView.TourShow + i));
            view.TourTo(i + 1);
        }
        Check($"every step of the walkthrough is on its page, with Next and Skip ({name})", fits && next && row && !view.Touring);
    }
    Run(1.5); double rest = 0; while (view.Moving && rest < 5) { view.Step(1 / 60.0); rest += 1 / 60.0; } Check("and afterwards the page is as before", !view.Moving && !view.Can(Do.Tour));
    var window = NotchView.ForSettings(view.Settings); window.Clock = start;
    for (int i = 0; i < all.Count; i++)
    {
        if (all[i].Page != Page.Settings) continue;
        window.WindowStop(all[i], i, all.Count);
        using var sheet = SKSurface.Create(new SKImageInfo((int)NotchView.WindowWide, (int)NotchView.WindowHigh));
        for (int f = 0; f < 90; f++) { window.StepWindow(1 / 60.0); window.DrawWindow(sheet.Canvas); }
        window.DrawWindow(sheet.Canvas);
        using var made = sheet.Snapshot(); using var png = made.Encode(SKEncodedImageFormat.Png, 90); File.WriteAllBytes(Path.Combine(output, $"window-{i:00}.png"), png.ToArray());
    }
    for (int f = 0; f < 600; f++) window.StepWindow(1 / 60.0);
    Check("the ring in the window comes to rest", !window.WindowMoving);
    view.Settings.CopyBar = false; Check("a page that is off is left out", view.Route().All(s => s.Page != Page.Copy)); view.Settings.CopyBar = true;
}
// A pretend Google: dotnet run -- output-folder google
void SignsIn()
{
    var door = new System.Net.HttpListener(); int port = 49000 + Environment.ProcessId % 9000; door.Prefixes.Add($"http://127.0.0.1:{port}/"); door.Start();
    string scope = Google.Scope, challenge = "", form = "", asked = "", bearer = ""; bool gone = false; int refreshed = 0; bool stale = false;
    const string events = """{"items":[{"status":"confirmed","summary":"Standup","start":{"dateTime":"2026-12-23T10:00:00-08:00"},"end":{"dateTime":"2026-12-23T10:30:00-08:00"},"hangoutLink":"https://meet.google.com/abc-defg-hij"},{"summary":"Birthday","start":{"date":"2026-12-24"},"end":{"date":"2026-12-25"}},{"status":"cancelled","summary":"Off","start":{"dateTime":"2026-12-23T19:00:00Z"}},{"summary":"No thanks","start":{"dateTime":"2026-12-23T20:00:00Z"},"attendees":[{"self":true,"responseStatus":"declined"}]},{"start":{"dateTime":"2026-12-23T21:00:00Z"},"end":{"dateTime":"2026-12-23T22:00:00Z"},"conferenceData":{"entryPoints":[{"entryPointType":"phone","uri":"tel:1"},{"entryPointType":"video","uri":"https://example.zoom.us/j/1?pwd=x"}]}},{"summary":"Trap","start":{"dateTime":"2026-12-23T22:00:00Z"},"location":"https://evil.example/zoom.us/j/1"},{"summary":"Over","start":{"dateTime":"2026-12-23T01:00:00Z"},"end":{"dateTime":"2026-12-23T02:00:00Z"}}]}""";
    _ = Task.Run(async () =>
    {
        while (true)
        {
            var c = await door.GetContextAsync(); string path = c.Request.Url!.AbsolutePath, answer = "{}"; c.Response.StatusCode = 200;
            if (path == "/token")
            {
                form = new StreamReader(c.Request.InputStream).ReadToEnd(); var f = System.Web.HttpUtility.ParseQueryString(form);
                bool proved = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(f["code_verifier"] ?? ""))).TrimEnd('=').Replace('+', '-').Replace('/', '_') == challenge;
                if (gone || f["grant_type"] == "authorization_code" && !proved) (c.Response.StatusCode, answer) = (400, """{"error":"invalid_grant"}""");
                else { if (f["grant_type"] == "refresh_token") refreshed++; answer = $$"""{"access_token":"pass{{refreshed}}","expires_in":3599,"scope":"{{scope}}","refresh_token":"keep-me"}"""; }
            }
            else if (path == "/events") { asked = c.Request.Url.Query; bearer = c.Request.Headers["Authorization"] ?? ""; if (stale) { stale = false; c.Response.StatusCode = 401; } else answer = events; }
            else if (path == "/revoke") form = "revoked " + new StreamReader(c.Request.InputStream).ReadToEnd();
            c.Response.Close(System.Text.Encoding.UTF8.GetBytes(answer), false);
        }
    });
    Google Made(string secret = "") => new("an-id", secret) { Accounts = "https://accounts.example/auth", Tokens = $"http://127.0.0.1:{port}", Events = $"http://127.0.0.1:{port}/events" };
    using var web = new HttpClient(); string page = "", first = "";
    async Task<string?> Try(Func<System.Collections.Specialized.NameValueCollection, string> says, Google? with = null)
    {
        using var stop = new CancellationTokenSource(8000);
        return await (with ?? Made()).SignIn(url => { first = url; var q = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query); challenge = q["code_challenge"]!; Task.Run(async () => { await web.GetAsync(q["redirect_uri"] + "/favicon.ico"); await web.GetAsync(q["redirect_uri"] + "/?code=stolen&state=wrong"); page = await web.GetStringAsync(q["redirect_uri"] + "/" + says(q)); }); }, stop.Token);
    }
    string Good(System.Collections.Specialized.NameValueCollection q) => "?state=" + Uri.EscapeDataString(q["state"]!) + "&code=4%2F0abc&scope=x";
    var token = Try(Good).Result; Thread.Sleep(200);
    Check("signing in with Google gives what it needs", token == "keep-me" && page.Contains("Your calendar is connected") && form.Contains("code=4%2F0abc") && !form.Contains("client_secret") && first.Contains("code_challenge_method=S256") && first.Contains("events.owned.readonly"));
    File.WriteAllText(Path.Combine(output, "google.html"), page);
    _ = Try(Good, Made("not-really")).Result; Check("with a secret it goes along", form.Contains("client_secret=not-really"));
    Check("no is no", Try(q => "?error=access_denied&state=" + q["state"]).Result == null);
    scope = "openid"; Check("the box for the calendar wasn't ticked", Try(Good).Result == null); scope = Google.Scope;
    bool threw = false; try { using var soon = new CancellationTokenSource(300); _ = Made().SignIn(_ => { }, soon.Token).Result; } catch (AggregateException e) { threw = e.InnerException is OperationCanceledException; } Check("it stops waiting", threw);
    var g = Made(); var now = new DateTime(2026, 12, 23, 17, 0, 0, DateTimeKind.Utc); var got = g.Read("keep-me", now).Result;
    Check("it reads what's coming up: " + string.Join(", ", got.Select(m => m.Title + " " + m.Link)), got.Count == 3 && got[0] == new Meeting("Standup", now.AddHours(1), now.AddHours(1.5), "https://meet.google.com/abc-defg-hij") && got[1].Title == "Busy" && got[1].Link.StartsWith("https://example.zoom.us/") && got[2].Link == "" && asked.Contains("singleEvents=true"));
    int before = refreshed; _ = g.Read("keep-me", now).Result; Check("it asks for a new pass only when it has to", refreshed == before); stale = true; _ = g.Read("keep-me", now).Result; Check("and when the old one isn't taken", refreshed == before + 1 && bearer == "Bearer pass" + refreshed);
    gone = true; threw = false; try { _ = g.Read("keep-me", now.AddHours(2)).Result; } catch (AggregateException e) { threw = e.InnerException is SignedOutException; } Check("it knows when it's signed out", threw); gone = false;
    g.Forget("keep-me").Wait(); Check("and gives the permission back", form == "revoked token=keep-me");
    Check("Google's own file is read, with and without a secret", Google.From("""{"installed":{"client_id":"a","project_id":"b"}}""") != null && Google.From("""{"installed":{"client_id":"a","client_secret":"c"}}""") != null && Google.From("{}") == null && Google.From("no") == null);

    view = new NotchView { Clock = start, Power = new(82, false, 9000), Open = true, SignsIn = true }; view.Go(Page.Calendar); Run(1.5); Shot("google-0"); bool Has_(int which) => Enumerable.Range(200, 90).Any(y => Enumerable.Range(0, 20).Any(x => view.HitTest(x * 10, y) == new Hot(Do.Agenda, which))); Check("the calendar page has Sign in, and the address as the other way", Fits() && Has_(1) && Has_(2));
    (view.Awaited, view.SigningIn) = (Do.Agenda, true); Run(1); Shot("google-1"); Check("it waits for the browser", Fits() && Has_(1) && !Has_(2));
    (view.Awaited, view.SigningIn) = (Do.None, false); view.Settings.Agenda = "x"; view.AgendaState = NotchView.SignedOut; Run(1); Shot("google-2"); Check("signed out can sign in again", Fits() && Has_(1)); view.Settings.Agenda = "";
}
if (args.Contains("google")) { SignsIn(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
if (args.Contains("three")) { Three(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
// The voice call in Discord: dotnet run -- output-folder discord
void Voices()
{
    Discords.Connection(Check);
    Talker One(int i, bool talks = false, bool muted = false, bool deaf = false, string name = "") => new($"{100 + i}", name != "" ? name : new[] { "Sam", "Kim", "Lee", "Ana", "Max", "Zoe", "Ben", "Ida", "Tom" }[i], i == 0 ? "face" : "", muted, deaf, talks);
    VoiceNow Call(params Talker[] all) => new(false, false, new("7", "Study room", all));
    view = new NotchView { Clock = start, Power = new(82, false, 9000), Wifi = true, BluetoothOn = true, Open = true }; view.Faces["face"] = Art(); view.Settings.Discord = true;
    view.Go(Page.Quick); view.ControlsPart = 0; Run(1); bool Tile_(int which = NotchView.VoicePage) => view.Can(Do.Discord, which);
    Shot("discord-0-tools"); Check("nothing about Discord without it on this PC", !Tile_() && !view.Can(Do.Discord) && Fits());
    view.Go(Page.Discord); Run(1); Shot("discord-0-missing"); Check("its page says what's missing", Fits() && view.HitTest(-150, 121) == new Hot(Do.Discord, NotchView.VoiceOpen));
    view.DiscordFound = true; Run(1); Shot("discord-0-closed"); Check("closed, it can be opened from its page", Fits() && view.HitTest(-150, 121) == new Hot(Do.Discord, NotchView.VoiceOpen)); view.DiscordOpening = true; Run(1); Shot("discord-0-opening"); Check("once", !Tile_(NotchView.VoiceOpen));
    view.DiscordOpening = false; view.Go(Page.Quick); Run(1); Shot("discord-0-row-closed"); Check("and from its row in Controls", Tile_() && Tile_(NotchView.VoiceOpen) && Fits()); view.DiscordHere = true; Run(1); Shot("discord-0-controls"); Check("running, the row leads to its page", Tile_() && !Tile_(NotchView.VoiceOpen) && Fits());
    (view.DiscordLinked, view.Voice) = (true, new(true, false, new("7", "A channel with a name that is a lot longer than what fits in here at all", []))); Run(1); Shot("discord-0-row-call"); Check("the row has room for a long name", Fits()); (view.DiscordLinked, view.Voice) = (false, null); view.Settings.Discord = false; Run(1); Check("switched off, it's nowhere", !view.Can(Do.Discord)); view.Settings.Discord = true;
    view.Go(Page.Discord); Run(1); Shot("discord-1-everyone"); Check("mute, deafen and connect", Fits() && view.HitTest(-100, 107) == new Hot(Do.Discord, NotchView.VoiceMute) && view.HitTest(100, 107) == new Hot(Do.Discord, NotchView.VoiceDeafen) && view.HitTest(160, 152) == new Hot(Do.Discord, NotchView.VoiceConnect) && view.HitTest(188, 188).What == Do.Back);
    view.Linking = DiscordStep.Steps; Run(1); Shot("discord-2-steps"); Check("the steps", Fits() && view.HitTest(140, 157) == new Hot(Do.Discord, NotchView.VoiceSite) && view.HitTest(-185, 188) == new Hot(Do.Discord, NotchView.VoiceCancel));
    foreach (var line in NotchView.ConnectSteps) Check($"there is room for \"{line}\"", Text.Width(line, 13, SKFontStyleWeight.Normal) <= 370);
    foreach (var words in new[] { "Discord wasn't connected", "That isn't your own app. Make one first", "Add the redirect http://localhost first", "Discord said no. Check the three steps", "Turn on Public Client, then try again", "Start Discord first, then copy the ID again", "Discord closed. Copy the ID again", "Can't reach Discord right now", "Discord doesn't know that ID. Copy it again", "The notch takes the ID once it's copied" }) Check($"and for \"{words}\" ({Text.Width(words, 12.5f, SKFontStyleWeight.Normal):0})", Text.Width(words, 12.5f, SKFontStyleWeight.Normal) <= 268);
    view.DiscordTrouble = "Turn on Public Client, then try again"; Run(1); Shot("discord-3-trouble"); (view.DiscordTrouble, view.Linking) = ("", DiscordStep.Asking); Run(1); Shot("discord-4-asking");
    (view.Linking, view.DiscordLinked) = (DiscordStep.None, true); Run(1); Shot("discord-5-connecting"); view.Voice = new(true, false, null); Run(1); Shot("discord-6-no-call"); Check("no call, but the buttons", Fits() && view.HitTest(-100, 107) == new Hot(Do.Discord, NotchView.VoiceMute));
    // Around the page: the bubble beside the closed notch, and the row on the home page.
    var kept = view.Voice; view.Voice = null; view.DiscordLinked = false; view.Open = false; Run(1.5); Check("no call, no bubble", !view.CallOut);
    view.DiscordTalks = true; Run(1.5); Shot("call-1-bubble"); Check("Discord records: a call", view.CallOut && view.InCall);
    view.Settings.DiscordCall = false; Run(1); Check("unless it isn't wanted", !view.CallOut); view.Settings.DiscordCall = true; Run(1.5);
    view.InUse = ("Discord", null); Run(1); Shot("call-2-dot"); view.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), start.ToUniversalTime(), true, true, true); Run(1.5); Shot("call-3-music"); view.Track = null;
    if (Edition.Ai) { view.Settings.ClaudeCode = true; view.Sessions = [new("1", "website", Doing.Working, "Working", start.ToUniversalTime())]; Run(1.5); Shot("call-4-claude"); Check("beside Claude's", view.CallOut && view.LightOut); view.Sessions = []; }
    view.Open = true; view.Go(Page.Home); Run(1.5); Shot("call-5-home"); Check("mute, deafen and the page on the home page", Fits() && Tile_(NotchView.VoiceMute) && Tile_(NotchView.VoiceDeafen) && Tile_() && !Tile_(NotchView.VoiceLeave));
    view.DiscordLinked = true; view.Voice = Call(One(0, true), One(1)); Run(1.5); Shot("call-6-home-linked"); Check("and Leave once it's connected", Fits() && Tile_(NotchView.VoiceLeave) && Tile_(NotchView.VoiceMute));
    view.Voice = view.Voice with { Muted = true }; view.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), start.ToUniversalTime(), true, true, true); view.Newer = "9.0"; view.Meetings = [new("Team", start.ToUniversalTime().AddMinutes(20), start.ToUniversalTime().AddMinutes(50), "")]; Run(1.5); Shot("call-7-home-all"); Check("with everything", Fits()); view.Open = false; Run(1.5); Shot("call-8-muted");
    view.Voice = new(false, false, null); Run(1.5); Check("Discord says the call is over: that counts, though it still records", !view.InCall && !view.CallOut);
    (view.Track, view.Newer, view.Meetings, view.InUse, view.DiscordTalks, view.Voice, view.Open) = (null, "", [], default, false, kept, true); view.Go(Page.Discord); Run(1);
    view.Voice = Call(One(0, true), One(1, muted: true), One(2)); Run(1); Shot("discord-7-call"); Check("in a call, with Leave", Fits() && view.HitTest(140, 180) == new Hot(Do.Discord, NotchView.VoiceLeave) && view.HitTest(-140, 180) == new Hot(Do.Discord, NotchView.VoiceMute));
    view.Voice = Call(One(0)); Run(1); Shot("discord-8-alone"); view.Voice = new(true, true, new("7", "A channel with a name that is a lot longer than what fits in here", [One(0, deaf: true, muted: true), One(1, name: "Someone with a long name"), One(2, true), One(3), One(4), One(5)])); Run(1); Shot("discord-9-six"); Check("six people fit", Fits());
    var many = Enumerable.Range(0, 9).Select(i => One(i)).ToArray(); view.Voice = Call(many); Run(1); Shot("discord-10-nine"); many[8] = One(8, true); view.Voice = Call(many); Run(1); Shot("discord-11-ninth-talks"); Check("a full channel fits", Fits());
    Idle(3); Check("the page rests while nobody starts or stops", !view.Moving && !view.Dancing);
    view.Settings.Accent = 5; view.Settings.Font = 4; Run(1); Shot("discord-12-own-look"); Check("in another font as well", Fits());
}
// What moves in a list, and undo, swipes, several pop-ups and tiles that grow: dotnet run -- output-folder lists
if (args.Contains("places")) return Places.All(output);
if (args.Contains("voice")) { VoiceTimersTests.Run(output, Check); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
if (args.Contains("music")) { MusicPageTests.Run(output, Check); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
if (args.Contains("lists")) { ListTests.Run(output, Check, Art()); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
// The widgets of the desktop and their page: dotnet run -- output-folder widgets
if (args.Contains("widgets")) { WidgetTests.Run(output, Check, Art(), args); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
if (args.Contains("discord")) { Voices(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
if (args.Contains("tour")) { Walks(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
if (args.Contains("reach")) { Reach(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
// Whatever changes has to get there in steps that can't be seen one by one: dotnet run -- output-folder jumps
void Jumps()
{
    var utc = start.ToUniversalTime();
    NotchView Full(bool open = true, Page page = Page.Home)
    {
        var v = new NotchView { Clock = start, Power = new(82, false, 9000), Volume = (0.7, false), Load = (0.23, 0.48), More = (0.3, 0.2), Wifi = true, BluetoothOn = true, CanTape = true, Brightness = 0.6 };
        v.Weather = Sky_(57, 2); v.Gadgets = [new("Buds", "headphones", 80) { Address = "1" }]; v.NoteText.Text = "Milk"; v.Settings.Town = "Springfield"; v.Settings.Reminders = [new("Water the plants", utc.AddHours(1)), new("Call home", utc.AddHours(2))];
        v.Clips = [new Clip(1, "Some words", null, false), new Clip(2, "Pinned words", null, true)]; v.Files = [new("/x/photo.jpg", Art()), new("/x/Projects", null)]; v.Apps = [new("a", "Player", 0.5, false, true), new("b", "Browser", 0.8, false, false)];
        if (Edition.Ai) { v.Settings.ClaudeCode = true; v.Limits = [new("Claude", 40, utc.AddHours(2), 20, utc.AddDays(3))]; v.Sessions = [new("1", "website", Doing.Working, "Reading files", utc), new("2", "shop", Doing.Waiting, "Waiting", utc)]; }
        v.Open = open; v.Go(page); return v;
    }
    WeatherNow Sky_(double degrees, int code) => new(degrees, code, true, "Springfield") { Feels = degrees - 3, Damp = 40 + degrees / 10, Wind = $"{degrees:0} km/h", Hours = [.. Enumerable.Range(0, 24).Select(i => new WeatherHour(start.AddHours(i), degrees - i, code, true, i * 3))], Days = [.. Enumerable.Range(0, 5).Select(i => new WeatherDay(DateOnly.FromDateTime(start).AddDays(i), code, degrees - 9 - i, degrees + i, 20))] };
    Track Song_(string title, bool plays = true, double at = 91) => new(title, "The Made-Up Band", Art(), plays, TimeSpan.FromSeconds(at), TimeSpan.FromSeconds(243), utc, true, true, true);
    const int W = 540, H = 470, T = 20; using var b = new SKBitmap(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul)); using var g = new SKCanvas(b);
    byte[] Look_() { g.ResetMatrix(); g.Clear(new SKColor(120, 132, 156)); g.Translate(W / 2, 0); view.Draw(g); return b.Bytes; }
    const int Wide = W / T, High = H / T;
    void Differs(byte[] p, byte[] q, int[] to)
    {
        Array.Clear(to); int n = System.Numerics.Vector<byte>.Count;
        for (int y = 0; y < High * T; y++)
        {
            int row = y * W * 4, end = row + W * 4;
            for (int i = row; i < end; i += n)
            {
                // Most of it stays the same.
                if (i + n <= end && new System.Numerics.Vector<byte>(p, i) == new System.Numerics.Vector<byte>(q, i)) continue;
                for (int j = i; j < Math.Min(i + n, end); j++) to[y / T * Wide + (j - row) / 4 / T] += Math.Abs(p[j] - q[j]);
            }
        }
    }
    // Here something slides or a number counts so quickly that a place is through with it within one step.
    var moves = new System.Text.RegularExpressions.Regex("(comes|goes|scrolls|size|own color|volume|mute|brightness|level|seek|place in the song|day|hour|minute|move on|pointer|chooses|Shape|Welcome|to the |clock place|clock screen|setting Screen)");
    // Letters come as they are typed, the bar in the list crosses several rows at once, and here the clock is put 25 minutes ahead.
    // The same for the edge of a level, which crosses the whole page, and for a tile that goes from the last column to the first.
    var skips = new System.Text.RegularExpressions.Regex("(types|Find chooses|timer ends|^Quick (volume|mute|brightness|tools|power mode)|^Music home|^Settings scrolls|^Home tour goes on)$");
    Action<NotchView>? hold = null; var jumpy = new List<string>(); int tried = 0; var only = args.SkipWhile(x => x != "jumps").Skip(1).FirstOrDefault(x => !x.Contains('/')); var part = args.FirstOrDefault(x => x.Length == 3 && x[1] == '/') is { } share ? (share[0] - '0', share[2] - '0') : (0, 1); int asked = 0;
    void Try(string name, NotchView v, Action<NotchView> change)
    {
        if (only != null && !System.Text.RegularExpressions.Regex.IsMatch(name, only)) { hold = null; return; } if (asked++ % part.Item2 != part.Item1) { hold = null; return; }
        view = v; for (int i = 0; i < 75; i++) { if (i % 14 == 0) hold?.Invoke(v); view.Step(1 / 25.0); if (i > 60) Look_(); }
        hold = null;
        // Opening and closing take a quarter of a second for all of the page, so its edges pass a place within one step. Looked at four times as closely only what really jumps is left.
        bool shuts = System.Text.RegularExpressions.Regex.IsMatch(name, "(closes|opens|face|face over message)$"); int frames = shuts ? 380 : 170; var pictures = new List<byte[]>(frames) { Look_() }; change(view);
        var (step, way, most) = (new int[Wide * High], new int[Wide * High], new int[Wide * High]); var at = new int[Wide * High];
        for (int f = 1; f < frames; f++) { view.Step(shuts && f <= 300 ? 1 / 960.0 : 1 / 240.0); pictures.Add(Look_()); Differs(pictures[f - 1], pictures[f], step); for (int i = 0; i < step.Length; way[i] += step[i], i++) if (step[i] > most[i]) (most[i], at[i]) = (step[i], f); }
        tried++;
        // A place that changed much, most of it within a single step.
        var bad = Enumerable.Range(0, way.Length).Where(i => most[i] > 7000 && most[i] > 0.5 * way[i]).ToList();
        if (bad.Count == 0 || bad.Count <= 8 && moves.IsMatch(name) || skips.IsMatch(name)) return;
        jumpy.Add($"{name}: {bad.Count} at {string.Join(" ", bad.Take(4).Select(i => $"({i % Wide * T - W / 2},{i / Wide * T} f{at[i]})"))}");
        using var strip = SKSurface.Create(new SKImageInfo(W * 3, H)); int w = at[bad.MaxBy(i => most[i])]; int n = 0;
        foreach (var f in new[] { w - 1, w, frames - 1 }) { using var one = new SKBitmap(b.Info); System.Runtime.InteropServices.Marshal.Copy(pictures[f], 0, one.GetPixels(), pictures[f].Length); strip.Canvas.DrawBitmap(one, W * n++, 0); }
        using var img = strip.Snapshot(); using var data = img.Encode(SKEncodedImageFormat.Png, 90); File.WriteAllBytes(Path.Combine(output, "jump-" + string.Concat(name.Select(c => char.IsLetterOrDigit(c) ? c : '-')) + ".png"), data.ToArray());
    }
    // Every setting, on its own page, with the notch closed, and with music.
    for (int i = 0; i < Settings.Rows.Length; i++)
    {
        var row = Settings.Rows[i]; if (row.Group == "" || row.Paste != Do.None || row.Typed || row.Slide != null) continue;
        if (row.Group != "Desktop" && Array.IndexOf(Settings.Groups, row.Group) < 0) continue; // only in the window
        void Next(NotchView v) => row.Set(v.Settings, (row.Get(v.Settings) + 1) % row.Count);
        bool desk = row.Group == "Desktop"; var v = Full(true, desk ? Page.Desktop : Page.Settings); if (!desk) v.GoGroup(Array.IndexOf(Settings.Groups, row.Group)); else v.DeskPart = 1; Try($"setting {row.Label}", v, Next);
        if (row.Group is "AI" or "Pop-ups" or "General" && row.Label is not ("Place" or "Temperature")) continue;
        Try($"closed {row.Label}", Full(false), Next); v = Full(false); v.Track = Song_("Paper Boats"); Try($"playing {row.Label}", v, Next);
        if (row.Group is "Look" or "Fonts" or "Pages") Try($"home {row.Label}", Full(), Next);
    }
    // What happens by itself, with the notch closed.
    foreach (bool music in new[] { false, true })
    {
        void Shut(string name, Action<NotchView> change, Action<NotchView>? before = null) { var v = Full(false); if (music) v.Track = Song_("Paper Boats"); before?.Invoke(v); Try((music ? "music " : "rest ") + name, v, change); }
        Shut("day", v => v.Clock = v.Clock.AddDays(1)); Shut("minute", v => v.Clock = v.Clock.AddMinutes(1)); Shut("hour", v => v.Clock = v.Clock.AddHours(-11)); Shut("battery", v => v.Power = new(9, false, 900)); Shut("charging", v => v.Power = new(82, true, 0)); Shut("no battery", v => v.Power = default);
        Shut("weather", v => v.Weather = Sky_(9, 61), v => v.Settings.Right = Slot.Weather); Shut("weather gone", v => v.Weather = null, v => v.Settings.Right = Slot.Weather); Shut("meeting", v => v.Meetings = [new("Standup", utc.AddMinutes(30), utc.AddMinutes(60), "")], v => v.Settings.Left = Slot.Meeting); Shut("meeting nearer", v => v.Clock = v.Clock.AddMinutes(12), v => { v.Settings.Left = Slot.Meeting; v.Meetings = [new("Standup", utc.AddMinutes(30), utc.AddMinutes(60), "")]; });
        Shut("device leaves", v => v.Gadgets = []); Shut("device changes", v => v.Gadgets = [new("Mouse", "mouse", 12)]); Shut("device battery", v => v.Gadgets = [new("Buds", "headphones", 40)]); Shut("mic", v => v.InUse = ("Zoom", null)); Shut("mic muted", v => v.MicMuted = true, v => v.InUse = ("Zoom", null)); Shut("mic done", v => v.InUse = default, v => v.InUse = ("Zoom", null));
        Shut("timer", v => v.Timer.Start(utc)); Shut("timer paused", v => v.Timer.Pause(utc), v => v.Timer.Start(utc)); Shut("timer stops", v => v.Timer.Reset(), v => v.Timer.Start(utc)); Shut("timer ends", v => v.Clock = v.Clock.AddMinutes(24.9), v => v.Timer.Start(utc)); Shut("watch", v => v.Watch.Start(utc)); Shut("download", v => v.Downloading = 1); Shut("downloaded", v => v.Downloading = 0, v => v.Downloading = 1); Shut("recording", v => (v.Tape, v.TapeSince) = (Taping.On, utc)); Shut("recorded", v => v.Tape = Taping.No, v => (v.Tape, v.TapeSince) = (Taping.On, utc));
        Shut("strip", v => v.Slim = true); Shut("strip ends", v => v.Slim = false, v => v.Slim = true); Shut("hides", v => v.Hidden = true); Shut("comes back", v => v.Hidden = false, v => v.Hidden = true); Shut("opens", v => v.Open = true); Shut("closes", v => v.Open = false, v => v.Open = true); Shut("pointer", v => v.Pointer = (0, 10)); Shut("pointer on strip", v => v.Pointer = (0, 4), v => v.Slim = true);
        if (Edition.Ai) { Shut("Claude done", v => v.Sessions = [v.Sessions[0] with { Doing = Doing.Done, At = utc }]); Shut("Claude failed", v => v.Sessions = [v.Sessions[0] with { Doing = Doing.Failed, At = utc }]); Shut("Claude asks", v => v.Sessions = [v.Sessions[0] with { Doing = Doing.Asking }]); Shut("Claude leaves", v => v.Sessions = []); Shut("other agent", v => v.Sessions = [v.Sessions[0] with { Agent = "Codex" }]); Shut("limit", v => v.Limits = [new("Claude", 95, utc.AddHours(2), 20, utc.AddDays(3))], v => v.Settings.Right = Slot.Limit); }
        Shut("message", v => v.Note("Caps Lock on", false, 9)); Shut("second message", v => v.Note("Num Lock off", true, 9, "down"), v => v.Note("Caps Lock on", false, 20)); Shut("icon of a message", v => v.Note("Caps Lock on", false, 9), v => v.Note("Something", false, 20, "down")); Shut("tick", v => v.Say("Saved")); Shut("tick to cross", v => v.Say("That failed", true), v => hold = x => x.Say("Saved")); Shut("message to tick", v => v.Say("Saved"), v => v.Note("Caps Lock on", false, 20)); Shut("volume", v => v.NoteVolume()); Shut("volume moves", v => { v.Volume = (0.2, false); v.NoteVolume(); }, v => hold = x => x.NoteVolume()); Shut("volume to message", v => v.Note("Caps Lock on", false, 9), v => hold = x => x.NoteVolume());
        Shut("pop-up", v => v.ShowAlert(new("Mail", "Lunch?", "At noon", "x", null, "bell", Button: "Show"), 9)); Shut("next pop-up", v => v.ShowAlert(new("", "FaceNotch is out", "Would you like it now?", "x", null, "down", Button: "Update", Second: "Later"), 9), v => v.ShowAlert(new("Mail", "Lunch?", "At noon", "x", null, "bell", Button: "Show"), 20)); Shut("pop-up leaves", v => v.DropAlert(), v => v.ShowAlert(new("Mail", "Lunch?", "At noon", "x", null, "bell"), 20)); Shut("pop-up to message", v => v.Note("Time's up", true, 9), v => v.ShowAlert(new("Mail", "Lunch?", "At noon", "x", null, "bell"), 20)); Shut("message to pop-up", v => v.ShowAlert(new("Mail", "Lunch?", "At noon", "x", null, "bell"), 9), v => v.Note("Caps Lock on", false, 20)); Shut("device message", v => v.NoteGadget(v.Gadgets[0], true)); Shut("device goes", v => v.NoteGadget(v.Gadgets[0], false), v => hold = x => x.NoteGadget(x.Gadgets[0], true));
        Shut("face", v => v.PlayFace()); Shut("face over message", v => v.PlayFace(), v => v.Note("Caps Lock on", false, 20)); Shut("light and dark", v => v.Dark = true);
        if (music) { Shut("next song", v => v.Track = Song_("Another One")); Shut("pause", v => v.Track = Song_("Paper Boats", false)); Shut("music ends", v => v.Track = null); Shut("another place in the song", v => v.Track = Song_("Paper Boats", true, 210)); } else Shut("music begins", v => v.Track = Song_("Paper Boats"));
    }
    // And on every page.
    void On(Page page, string name, Action<NotchView> change, Action<NotchView>? before = null) { var v = Full(true, page); before?.Invoke(v); Try($"{page} {name}", v, change); }
    foreach (var page in Enum.GetValues<Page>()) if (page is not (Page.Home or Page.Welcome) && (page != Page.Claude || Edition.Ai)) { On(page, "comes", v => v.Go(page), v => v.Go(Page.Home)); On(page, "goes", v => v.Go(Page.Home)); On(page, "closes", v => v.Open = false); }
    foreach (bool music in new[] { false, true })
    {
        void Home(string name, Action<NotchView> change, Action<NotchView>? before = null) => On(Page.Home, (music ? "with music " : "") + name, change, v => { if (music) v.Track = Song_("Paper Boats"); before?.Invoke(v); });
        Home("weather", v => v.Weather = Sky_(9, 61)); Home("no weather", v => v.Weather = null); Home("day", v => v.Clock = v.Clock.AddDays(1)); Home("new version", v => v.Newer = "2.0"); Home("version gone", v => v.Newer = "", v => v.Newer = "2.0"); Home("meeting", v => v.Meetings = [new("Standup", utc.AddMinutes(30), utc.AddMinutes(60), "https://x")]); Home("meeting over", v => v.Meetings = [], v => v.Meetings = [new("Standup", utc.AddMinutes(30), utc.AddMinutes(60), "https://x")]); Home("timer", v => v.Timer.Start(utc)); Home("device leaves", v => v.Gadgets = []); Home("battery", v => v.Power = new(9, false, 900)); Home("charging", v => v.Power = new(82, true, 0)); Home("mic", v => v.InUse = ("Zoom", null));
        if (music) { Home("next", v => v.Track = Song_("Another One")); Home("pause", v => v.Track = Song_("Paper Boats", false)); Home("ends", v => v.Track = null); Home("seek", v => v.Track = Song_("Paper Boats", true, 210)); Home("lyrics", v => { v.Settings.Lyrics = true; v.Sung = [new(80, "First line"), new(90, "Second line"), new(100, "Third line")]; }); Home("lyrics move on", v => v.Track = Song_("Paper Boats", true, 101), v => { v.Settings.Lyrics = true; v.Sung = [new(80, "First line"), new(90, "Second line"), new(100, "Third line")]; }); Home("no lyrics", v => v.Sung = [], v => v.Settings.Lyrics = true); Home("lyrics off", v => v.Settings.Lyrics = false, v => { v.Settings.Lyrics = true; v.Sung = [new(80, "First line"), new(90, "Second line"), new(100, "Third line")]; }); Home("no seeking", v => v.Track = Song_("Paper Boats") with { CanNext = false }); }
        else { Home("music", v => v.Track = Song_("Paper Boats")); Home("copies", v => v.Clips = [], v => { v.Gadgets = []; v.Settings.Reminders = []; }); }
    }
    void Sings(string name, Action<NotchView> change, Action<NotchView>? before = null) => On(Page.Music, name, change, v => { v.Track = Song_("Paper Boats") with { Shuffle = false, Repeat = 0, Player = "Spotify.exe" }; before?.Invoke(v); });
    Sings("next", v => v.Track = v.Track! with { Title = "Another One" }); Sings("pause", v => v.Track = v.Track! with { Playing = false }); Sings("ends", v => v.Track = null); On(Page.Music, "music", v => v.Track = Song_("Paper Boats")); Sings("shuffles", v => v.Track = v.Track! with { Shuffle = true }); Sings("repeats", v => v.Track = v.Track! with { Repeat = 1 }); Sings("repeats one", v => v.Track = v.Track! with { Repeat = 2 }, v => v.Track = v.Track! with { Repeat = 1 });
    Sings("another player", v => v.Track = v.Track! with { Player = "Chrome", Shuffle = null }, v => v.Singers = [new("Spotify.exe"), new("Chrome")]); Sings("a second player", v => v.Singers = [new("Spotify.exe"), new("Chrome")]); Sings("stream", v => v.Track = v.Track! with { Length = TimeSpan.Zero }); Sings("lyrics", v => { v.Settings.Lyrics = true; v.Sung = [new(80, "First line"), new(90, "Second line")]; }); Sings("volume", v => v.Volume = (0.2, false)); Sings("mute", v => v.Volume = (0.7, true));
    void Hears(NotchView v, string title) { v.Hear(Song_(title), utc); v.Hear(Song_("Now"), utc.AddSeconds(20)); }
    Sings("first song from before", v => Hears(v, "One")); Sings("another song from before", v => Hears(v, "Two"), v => Hears(v, "One")); Sings("home", v => v.Go(Page.Home)); On(Page.Home, "to the music", v => v.Go(Page.Music), v => v.Track = Song_("Paper Boats"));
    On(Page.Copy, "copies", v => v.Clips = [new Clip(3, "New words", null, false), .. v.Clips]); On(Page.Copy, "pins", v => v.Clips = [v.Clips[0] with { Pinned = true }, v.Clips[1]]); On(Page.Copy, "forgets", v => v.Clips = [v.Clips[1]]); On(Page.Copy, "clears", v => v.Clips = []); On(Page.Copy, "first", v => v.Clips = [new Clip(3, "New words", null, false)], v => v.Clips = []);
    On(Page.Shelf, "forgets", v => v.Files = [v.Files[1]]); On(Page.Shelf, "clears", v => v.Files = []); On(Page.Shelf, "icon", v => v.Files = [v.Files[0], v.Files[1] with { Icon = Art() }]); On(Page.Shelf, "dragged over", v => { v.Choices = [new(DropDo.Keep, "shelf", "Keep"), new(DropDo.Zip, "zip", "Zip")]; v.Dropping = true; });
    foreach (var (name, change, before) in new (string, Action<NotchView>, Action<NotchView>?)[] { ("starts", v => v.Timer.Start(utc), null), ("pauses", v => v.Timer.Pause(utc), v => v.Timer.Start(utc)), ("stops", v => v.Timer.Reset(), v => { v.Timer.Start(utc); v.Clock = v.Clock.AddMinutes(12); }), ("is nearly up", v => v.Clock = v.Clock.AddMinutes(24.9), v => { v.Timer.Start(utc); v.Clock = v.Clock.AddMinutes(12); }), ("length", v => v.Timer.Length = TimeSpan.FromMinutes(50), null), ("scrolls", v => v.Wheel(1), null), ("focus", v => v.Settings.Focus = true, null), ("stopwatch", v => v.TimerMode = 1, null), ("reminders", v => v.TimerMode = 2, null), ("watch starts", v => v.Watch.Start(utc), v => v.TimerMode = 1), ("round", v => v.Watch.Round(v.Clock.ToUniversalTime()), v => { v.TimerMode = 1; v.Watch.Start(utc); v.Clock = v.Clock.AddSeconds(20); }), ("watch pauses", v => v.Watch.Pause(utc), v => { v.TimerMode = 1; v.Watch.Start(utc); }), ("resets", v => v.Watch.Reset(), v => { v.TimerMode = 1; v.Watch.Start(utc); v.Watch.Round(utc.AddSeconds(5)); v.Clock = v.Clock.AddSeconds(20); }), ("ticks off", v => v.Settings.Reminders = [v.Settings.Reminders[1]], v => v.TimerMode = 2), ("last one ticked off", v => v.Settings.Reminders = [], v => { v.TimerMode = 2; v.Settings.Reminders = [v.Settings.Reminders[1]]; }), ("adds", v => v.Settings.Reminders = [.. v.Settings.Reminders, new("Third", utc.AddHours(3))], v => v.TimerMode = 2), ("due", v => v.Clock = v.Clock.AddMinutes(61), v => v.TimerMode = 2), ("when", v => v.RemindIn = 0, v => v.TimerMode = 2), ("types", v => v.Remind.Focused = true, v => v.TimerMode = 2) }) On(Page.Timer, name, change, before);
    On(Page.Quick, "volume", v => v.Volume = (0.2, false)); On(Page.Quick, "mute", v => v.Volume = (0.7, true)); On(Page.Quick, "brightness", v => v.Brightness = 0.1); On(Page.Quick, "no brightness", v => v.Brightness = null); On(Page.Quick, "Wi-Fi", v => v.Wifi = false); On(Page.Quick, "no Wi-Fi", v => v.Wifi = null); On(Page.Quick, "dark", v => v.Dark = true); On(Page.Quick, "mic", v => v.MicMuted = true); On(Page.Quick, "awake", v => v.Awake = true); On(Page.Quick, "records", v => (v.Tape, v.TapeSince) = (Taping.On, utc)); On(Page.Quick, "in use", v => v.InUse = ("Zoom", "Zoom")); On(Page.Quick, "only mic", v => v.InUse = ("Zoom", null), v => v.InUse = ("Zoom", "Zoom")); On(Page.Quick, "device", v => v.Gadgets = [.. v.Gadgets, new("Mouse", "mouse", 12)]); On(Page.Quick, "device leaves", v => v.Gadgets = [v.Gadgets[0]], v => v.Gadgets = [new("Mouse", "mouse", 12), .. v.Gadgets]); On(Page.Quick, "last device leaves", v => v.Gadgets = []); On(Page.Quick, "disconnects", v => v.Leaving = "Buds"); On(Page.Quick, "device battery", v => v.Gadgets = [v.Gadgets[0] with { Battery = 9 }]); On(Page.Quick, "load", v => (v.Load, v.More) = ((0.95, 0.8), (0.9, 0.7))); On(Page.Quick, "no graphics", v => v.More = (null, 0.2));
    On(Page.Mixer, "mute", v => v.Apps = [v.Apps![0] with { Muted = true }, v.Apps[1]]); On(Page.Mixer, "app leaves", v => v.Apps = [v.Apps![1]]); On(Page.Mixer, "app comes", v => v.Apps = [.. v.Apps!, new("c", "Game", 1, false, true)]); On(Page.Mixer, "none", v => v.Apps = []); On(Page.Mixer, "found", v => v.Apps = Full().Apps, v => v.Apps = null); On(Page.Mixer, "level", v => v.Apps = [v.Apps![0] with { Level = 0.1 }, v.Apps[1]]);
    Talker Who(string id, bool talks = false, bool muted = false) => new(id, "Person " + id, "", muted, false, talks); VoiceNow Talk(params Talker[] all) => new(false, false, new("7", "Study room", all)); void Linked_(NotchView v) { (v.DiscordHere, v.DiscordLinked, v.Voice) = (true, true, Talk(Who("1"), Who("2"))); }
    On(Page.Quick, "Discord starts", v => v.DiscordHere = true, v => v.DiscordFound = true); On(Page.Quick, "Discord is there", v => v.DiscordFound = true); On(Page.Quick, "Discord opens", v => v.DiscordOpening = true, v => v.DiscordFound = true); On(Page.Quick, "muted in Discord", v => (v.DiscordLinked, v.Voice) = (true, new(true, false, null)), v => v.DiscordHere = true); On(Page.Quick, "Discord installed", v => v.DiscordFound = true, v => v.Settings.Keys = ["mic", "shot"]); On(Page.Discord, "installed", v => v.DiscordFound = true); On(Page.Discord, "opens", v => v.DiscordOpening = true, v => v.DiscordFound = true); On(Page.Discord, "starts", v => v.DiscordHere = true, v => v.DiscordOpening = v.DiscordFound = true); On(Page.Discord, "steps", v => v.Linking = DiscordStep.Steps, v => v.DiscordHere = true); On(Page.Discord, "asking", v => v.Linking = DiscordStep.Asking, v => v.Linking = DiscordStep.Steps); On(Page.Discord, "trouble", v => v.DiscordTrouble = "Turn on Public Client, then try again", v => v.Linking = DiscordStep.Steps); On(Page.Discord, "connected", v => (v.Linking, v.DiscordLinked, v.Voice) = (DiscordStep.None, true, new(false, false, null)), v => v.Linking = DiscordStep.Asking);
    On(Page.Home, "Discord call", v => v.DiscordTalks = true, v => v.DiscordHere = true); On(Page.Home, "Discord call ends", v => v.DiscordTalks = false, v => v.DiscordHere = v.DiscordTalks = true); On(Page.Home, "muted in the call", v => v.Voice = v.Voice! with { Muted = true }, v => { Linked_(v); v.DiscordHere = true; v.Voice = Talk(Who("1")); }); On(Page.Discord, "call begins", v => v.Voice = Talk(Who("1")), v => { Linked_(v); v.Voice = new(false, false, null); }); On(Page.Discord, "call ends", v => v.Voice = new(false, false, null), Linked_); On(Page.Discord, "muted", v => v.Voice = v.Voice! with { Muted = true }, Linked_); On(Page.Discord, "talks", v => v.Voice = Talk(Who("1", true), Who("2")), Linked_); On(Page.Discord, "stops talking", v => v.Voice = Talk(Who("1"), Who("2")), v => { Linked_(v); v.Voice = Talk(Who("1", true), Who("2")); }); On(Page.Discord, "someone joins", v => v.Voice = Talk(Who("1"), Who("2"), Who("3")), Linked_); On(Page.Discord, "someone goes away", v => v.Voice = Talk(Who("2")), Linked_); On(Page.Discord, "someone mutes", v => v.Voice = Talk(Who("1", muted: true), Who("2")), Linked_);
    foreach (var (name, change) in new (string, Action<NotchView>)[] { ("tools", v => v.Settings.Keys = ["mic", "shot"]), ("tools part", v => v.ControlsPart = 1), ("system part", v => v.ControlsPart = 2), ("arranges", v => v.Arranging = true), ("lists networks", v => v.Listing = 1), ("lists devices", v => v.Listing = 2) }) On(Page.Quick, name, change);
    On(Page.Quick, "records in tools", v => (v.Tape, v.TapeSince) = (Taping.On, utc), v => v.ControlsPart = 1); On(Page.Quick, "loads change", v => (v.Load, v.More) = ((0.95, 0.8), (0.9, 0.7)), v => v.ControlsPart = 2); On(Page.Quick, "graphics leave", v => v.More = (null, 0.2), v => v.ControlsPart = 2); On(Page.Quick, "power mode", v => v.PowerMode = 2, v => (v.ControlsPart, v.PowerMode) = (2, 0)); On(Page.Quick, "performance mode", v => v.Boost = true, v => v.ControlsPart = 2); On(Page.Quick, "battery leaves", v => v.Power = new(null, true, -1), v => v.ControlsPart = 2);
    On(Page.Shelf, "to the phone", v => (v.PhoneCode, v.PhoneFile, v.PhoneUntil) = (Code(), "plan.pdf", utc.AddMinutes(10))); On(Page.Shelf, "phone opened it", v => v.PhoneSaid = "opened", v => (v.PhoneCode, v.PhoneFile, v.PhoneUntil) = (Code(), "plan.pdf", utc.AddMinutes(10))); On(Page.Shelf, "phone stops", v => v.PhoneCode = null, v => (v.PhoneCode, v.PhoneFile, v.PhoneUntil) = (Code(), "plan.pdf", utc.AddMinutes(10)));
    On(Page.Shelf, "a part of the tray goes", v => v.Settings.Note = false); On(Page.Copy, "to the files", v => v.Go(Page.Shelf)); On(Page.Copy, "to the note", v => v.Go(Page.Note)); On(Page.Note, "to the copies", v => v.Go(Page.Copy));
    On(Page.Desktop, "wallpapers", v => v.DeskPart = 2); On(Page.Desktop, "clock on", v => v.Settings.Desk = true, v => v.DeskPart = 1); On(Page.Desktop, "style", v => v.Settings.DeskStyle = 2, v => { v.DeskPart = 1; v.Settings.Desk = true; }); On(Page.Desktop, "clock color", v => v.Settings.DeskColour = 3, v => v.DeskPart = 1); On(Page.Desktop, "clock place", v => v.Settings.DeskPlace = 4, v => v.DeskPart = 1); On(Page.Desktop, "map", v => v.DeskPart = 1); On(Page.Desktop, "own clock color", v => (v.Settings.DeskColour, v.Settings.DeskOwn) = (Look.Own, 0x40FF90), v => v.DeskPart = 1); On(Page.Desktop, "clock size", v => v.Settings.DeskSize = 160, v => v.DeskPart = 1); On(Page.Desktop, "line below", v => v.Settings.DeskMore = !v.Settings.DeskMore, v => v.DeskPart = 1); On(Page.Desktop, "second screen", v => Settings.ScreensHere = ["1", "2"], v => { v.DeskPart = 1; Settings.ScreensHere = [""]; }); On(Page.Desktop, "clock screen", v => v.Settings.DeskOn = 0, v => { v.DeskPart = 1; Settings.ScreensHere = ["1", "2"]; }); On(Page.Desktop, "third screen", v => Settings.ScreensHere = ["1", "2", "3"], v => { v.DeskPart = 1; Settings.ScreensHere = ["1", "2"]; }); On(Page.Desktop, "a minute", v => v.Clock = v.Clock.AddMinutes(1), v => v.DeskPart = 1); On(Page.Desktop, "a widget", v => v.Settings.Widgets = [new("1", "clock", 0, 44, 44)]); On(Page.Desktop, "widgets locked", v => v.Settings.WidgetsLocked = true, v => v.Settings.Widgets = [new("1", "clock", 0, 44, 44)]); On(Page.Desktop, "a minute on the cards", v => v.Clock = v.Clock.AddMinutes(1)); On(Page.Desktop, "more widgets", v => v.MoreWidgets(true)); On(Page.Desktop, "a song on its card", v => v.Track = null, v => v.MoreWidgets(true)); On(Page.Desktop, "looks", v => v.DeskPart = 3);
    On(Page.Desktop, "drawn", v => v.Walls = Arts(), v => v.DeskPart = 2); On(Page.Desktop, "goes to a kind", v => v.WallKind = 1, v => { v.DeskPart = 2; v.Walls = Arts(); }); On(Page.Desktop, "from kind to kind", v => v.WallKind = 3, v => { v.DeskPart = 2; v.WallKind = 1; v.Walls = Arts(); }); On(Page.Desktop, "one large", v => v.WallLook = Wallpapers.Of(1)[2], v => { v.DeskPart = 2; v.WallKind = 1; v.Walls = Arts(); }); On(Page.Desktop, "the next large one", v => v.WallLook = Wallpapers.Of(1)[3], v => { v.DeskPart = 2; v.WallKind = 1; v.WallLook = Wallpapers.Of(1)[2]; v.Walls = Arts(); }); On(Page.Desktop, "small again", v => v.WallLook = -1, v => { v.DeskPart = 2; v.WallKind = 1; v.WallLook = Wallpapers.Of(1)[2]; v.Walls = Arts(); }); On(Page.Desktop, "goes back from a kind", v => v.WallKind = -1, v => { v.DeskPart = 2; v.WallKind = 1; v.Walls = Arts(); }); On(Page.Desktop, "hangs", v => v.Hanging = 2, v => { v.DeskPart = 2; v.WallKind = 0; v.Walls = Arts(); }); On(Page.Desktop, "hung", v => { v.Settings.Wall = Wallpapers.All[2].Id; v.Settings.WallBefore = "x"; }, v => { v.DeskPart = 2; v.WallKind = 0; v.Walls = Arts(); }); On(Page.Desktop, "own picture", v => v.Settings.Wall = "own", v => v.DeskPart = 2);
    On(Page.Weather, "changes", v => v.Weather = Sky_(9, 61)); On(Page.Weather, "goes", v => v.Weather = null); On(Page.Weather, "found", v => v.Weather = Sky_(9, 61), v => v.Weather = null); On(Page.Weather, "scrolls", v => v.Wheel(-2));
    On(Page.Calendar, "month", v => v.TurnMonth(1)); On(Page.Calendar, "today", v => v.TurnMonth(0), v => v.TurnMonth(3)); On(Page.Calendar, "midnight", v => v.Clock = v.Clock.AddDays(1)); On(Page.Calendar, "meeting", v => v.Meetings = [new("Standup", utc.AddMinutes(30), utc.AddMinutes(60), "https://x")]); On(Page.Calendar, "meeting over", v => v.Meetings = [], v => v.Meetings = [new("Standup", utc.AddMinutes(30), utc.AddMinutes(60), "https://x")]); On(Page.Calendar, "next meeting", v => v.Meetings = [new("Lunch", utc.AddMinutes(90), utc.AddMinutes(160), "")], v => v.Meetings = [new("Standup", utc.AddMinutes(30), utc.AddMinutes(60), "https://x")]); On(Page.Calendar, "waits", v => v.Awaited = Do.Agenda); On(Page.Calendar, "connected", v => { v.Settings.Agenda = "x"; v.AgendaState = "Connected"; }, v => v.Awaited = Do.Agenda); On(Page.Calendar, "state", v => v.AgendaState = "Can't read it", v => { v.Settings.Agenda = "x"; v.AgendaState = "Connected"; });
    On(Page.Note, "clears", v => v.NoteText.Text = ""); On(Page.Note, "types", v => v.NoteText.Focused = true); On(Page.Note, "first letter", v => v.NoteText.Type("a"), v => { v.NoteText.Text = ""; v.NoteText.Focused = true; });
    On(Page.Mirror, "picture", v => v.Reflection = Art()); On(Page.Mirror, "picture goes", v => v.Reflection = null, v => v.Reflection = Art()); On(Page.Mirror, "trouble", v => v.MirrorTrouble = "No camera");
    Found[] found = [new("app", "Calculator", "App", "a"), new("app", "Calendar", "App", "b"), new("file", "Plans.docx", "Documents", "c")];
    On(Page.Find, "finds", v => v.Results = found); On(Page.Find, "finds less", v => v.Results = [found[1]], v => v.Results = found); On(Page.Find, "finds nothing", v => v.Results = [], v => { v.Query.Text = "x"; v.Results = found; }); On(Page.Find, "chooses", v => v.Chosen = 2, v => v.Results = found); On(Page.Find, "types", v => { v.Query.Focused = true; v.Query.Type("c"); });
    if (Edition.Ai)
    {
        On(Page.Find, "asks", v => (v.Asked, v.Answering) = ("Why is the sky blue?", Answering.Thinking), v => v.Results = found); On(Page.Find, "answers", v => (v.Answer, v.Answering) = ("Because of the way light scatters in the air above us, and blue scatters the most of all.", Answering.Writing), v => (v.Asked, v.Answering) = ("Why?", Answering.Thinking)); On(Page.Find, "done", v => v.Answering = Answering.Done, v => (v.Asked, v.Answer, v.Answering) = ("Why?", "Because.", Answering.Writing)); On(Page.Find, "new question", v => v.Answering = Answering.No, v => (v.Asked, v.Answer, v.Answering) = ("Why?", "Because.", Answering.Done));
        On(Page.Claude, "done", v => v.Sessions = [v.Sessions[0] with { Doing = Doing.Done, Line = "All done, and it works well" }, v.Sessions[1]]); On(Page.Claude, "fails", v => v.Sessions = [v.Sessions[0] with { Doing = Doing.Failed, Line = "It stopped" }, v.Sessions[1]]); On(Page.Claude, "waits", v => v.Sessions = [v.Sessions[0] with { Doing = Doing.Waiting }, v.Sessions[1]]); On(Page.Claude, "leaves", v => v.Sessions = [v.Sessions[1]]); On(Page.Claude, "last leaves", v => v.Sessions = []); On(Page.Claude, "comes", v => v.Sessions = [new("3", "game", Doing.Working, "Thinking", utc), .. v.Sessions]); On(Page.Claude, "asks", v => v.Ask = new("1", "website", "wants to run", "npm test")); On(Page.Claude, "next request", v => v.Ask = new("1", "website", "wants to edit", "a file\nwith two lines"), v => v.Ask = new("1", "website", "wants to run", "npm test")); On(Page.Claude, "answered", v => v.Ask = null, v => v.Ask = new("1", "website", "wants to run", "npm test")); On(Page.Claude, "limits", v => v.Limits = [new("Claude", 95, utc.AddHours(3), 60, utc.AddDays(3))]); On(Page.Claude, "no limits", v => v.Limits = []); On(Page.Claude, "second agent", v => v.Limits = [.. v.Limits, new("Codex", 10, utc.AddHours(3), 60, utc.AddDays(3))]); On(Page.Claude, "reads", v => v.ReadingId = "9", v => v.Sessions = [new("9", "site", Doing.Done, "All done, and it works well", utc)]);
    }
    void Set(string name, string group, Action<NotchView> change, Action<NotchView>? before = null) => On(Page.Settings, name, change, v => { v.GoGroup(Array.IndexOf(Settings.Groups, group)); before?.Invoke(v); });
    for (int i = 1; i < Settings.Groups.Length; i++) { int n = i; Set("group " + Settings.Groups[i], Settings.Groups[0], v => v.GoGroup(n)); }
    Set("scrolls", "Pop-ups", v => v.Wheel(-2)); Set("town", "Pages", v => v.TownTrouble = "Can't find that town"); Set("town found", "Pages", v => (v.TownTrouble, v.Weather, v.Settings.TownName) = ("", Sky_(9, 61), "Springfield, Oregon"), v => { v.Weather = null; v.TownTrouble = "Can't find that town"; v.Town.Text = "Springfield"; }); Set("looks for it", "Pages", v => v.Locating = true, v => { v.Weather = null; v.Settings.Town = ""; }); Set("types a town", "Pages", v => v.Town.Focused = true, v => v.Town.Text = "Springfield"); Set("tick", "Look", v => v.Mark(Settings.Find("Shape"))); Set("size", "Look", v => v.SlideTo(Settings.Find("Size"), 100)); Set("own color", "Look", v => v.SlideTo(Settings.Find("Your own color"), 60));
    if (Edition.Ai) { Set("key awaited", "AI", v => v.Awaited = Do.Key); Set("key", "AI", v => v.CanAsk = true, v => v.Awaited = Do.Key); }
    foreach (int i in Enumerable.Range(0, NotchView.InsideStep + 2)) { On(Page.Welcome, "step " + (i + 1), v => v.WelcomeStep = i + 1, v => { v.SetupAsks = [Permissions.Notifications, Permissions.Location]; v.WelcomeStep = i; }); }
    On(Page.Welcome, "trouble", v => v.SetupTrouble = "Can't get online right now", v => { v.SetupAsks = [Permissions.Location]; v.WelcomeStep = 3; }); On(Page.Welcome, "chip", v => v.Settings.Lyrics = !v.Settings.Lyrics, v => v.WelcomeStep = NotchView.InsideStep); On(Page.Welcome, "done", v => v.Go(Page.Home), v => v.WelcomeStep = NotchView.InsideStep);
    On(Page.Home, "tour starts", v => v.Walk(v.Route())); On(Page.Home, "tour goes on", v => v.TourTo(1), v => v.Walk(v.Route())); On(Page.Home, "tour goes to another page", v => v.TourTo(3), v => { v.Walk(v.Route()); v.TourTo(2); }); On(Page.Home, "tour ends", v => v.EndTour(), v => v.Walk(v.Route()));
    foreach (var j in jumpy) Console.WriteLine("jumps  " + j);
    Check($"nothing jumps in {tried} changes ({jumpy.Count} do)", jumpy.Count == 0 && (only != null || asked > 300));
}
if (args.Contains("jumps")) { Jumps(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
// Everything that can be clicked has to answer to the pointer and to a press: dotnet run -- output-folder buttons
void Buttons()
{
    var utc = start.ToUniversalTime();
    NotchView Full()
    {
        var v = new NotchView { Clock = start, Power = new(82, false, 9000), Volume = (0.7, false), Load = (0.23, 0.48), Wifi = true, BluetoothOn = true, CanTape = true, Brightness = 0.6, Newer = "2.0" };
        v.Weather = new(57, 2, true, "Springfield"); v.Track = new("Paper Boats", "The Made-Up Band", Art(), true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), utc, true, true, true);
        v.Gadgets = [new("Buds", "headphones", 80) { Address = "1" }]; v.Clips = [new Clip(1, "Some words", null, false), new Clip(2, "Pinned words", null, true)]; v.NoteText.Text = "Milk"; v.Settings.Reminders = [new("Water the plants", utc.AddHours(1))];
        v.Apps = [new("a", "Player", 0.5, false, true)]; if (Edition.Ai) { v.Settings.ClaudeCode = true; v.Sessions = [new("1", "website", Doing.Done, "All done, and it works well", utc)]; }
        return v;
    }
    const int W = 540, H = 460; using var b = new SKBitmap(new SKImageInfo(W, H, SKColorType.Bgra8888, SKAlphaType.Premul)); using var g = new SKCanvas(b);
    byte[] Look_() { g.ResetMatrix(); g.Clear(new SKColor(120, 132, 156)); g.Translate(W / 2, 0); view.Draw(g); return b.Bytes; }
    void Go(double s) { for (double t = 0; t < s; t += 1 / 60.0) view.Step(1 / 60.0); }
    int Differs(byte[] p, byte[] q) { int n = 0; for (int i = 0; i < p.Length; i += 4) if (Math.Abs(p[i] - q[i]) + Math.Abs(p[i + 1] - q[i + 1]) + Math.Abs(p[i + 2] - q[i + 2]) > 12) n++; return n; }
    var dull = new List<string>(); int all = 0;
    void Try(string where)
    {
        Go(2.5); view.Track = view.Track; Look_();
        var spots = new Dictionary<Hot, (int X, int Y)>();
        for (int y = 2; y < H; y += 3) for (int x = -W / 2; x < W / 2; x += 3) if (view.HitTest(x, y) is { What: not Do.None } h) spots.TryAdd(h, (x + 2, y + 2));
        foreach (var (hot, at) in spots)
        {
            if (view.HitTest(at.X, at.Y) != hot) continue;
            all++;
            view.Pointer = null; Go(0.7); var calm = Look_(); view.Pointer = at; Go(0.5); var over = Look_(); view.Pressed = hot; Go(0.15); var held = Look_(); view.Pressed = default; view.Pointer = null; Go(0.05);
            int points = Differs(calm, over), presses = Differs(over, held);
            bool writes = hot.What is Do.Type or Do.Town or Do.Query or Do.Remind or Do.ToolType;
            if (points < 4 || presses < 4 && !writes) dull.Add($"{where} {hot.What} {hot.Which} ({points}, {presses})");
        }
    }
    foreach (var page in Enum.GetValues<Page>())
    {
        if (page is Page.Welcome or Page.Claude && !Edition.Ai) continue;
        view = Full(); view.Open = true; view.Go(page);
        if (page == Page.Settings) { for (int i = 0; i < Settings.Groups.Length; i++) { view.GoGroup(i); Try("Settings " + Settings.Groups[i]); } continue; }
        if (page == Page.Timer) { for (int i = 0; i < 3; i++) { view.TimerMode = i; Try("Timer " + i); } continue; }
        if (page == Page.Quick) { for (int i = 0; i < 7; i++) { view.ControlsPart = i == 1 ? 2 : i == 6 ? 1 : 0; view.Arranging = i == 2; view.Listing = i is 3 or 4 ? i - 2 : 0; view.AppsOpen = i == 5; view.Networks = [new("Home", 4, true, true), new("Next door", 2, true, false)]; Try("Controls " + new[] { "", "system", "arranged", "networks", "devices", "apps", "tools" }[i]); } continue; }
        if (page == Page.Desktop) { view.Settings.Desk = true; view.Settings.WallBefore = "x"; view.Walls = Arts(); for (int i = 0; i < 4; i++) { view.DeskPart = i; Try("Desktop " + i); } view.DeskPart = 2; view.WallKind = 2; Try("Desktop pictures"); continue; }
        if (page == Page.Shelf) { view.Files = [new("/a.txt", null)]; Try("Files"); (view.PhoneCode, view.PhoneFile, view.PhoneUntil) = (Code(), "a.txt", view.Clock.ToUniversalTime().AddMinutes(9)); Try("Phone"); continue; }
        Try(page.ToString());
        if (page == Page.Home) { view.Track = null; Try("Home without music"); }
        if (page == Page.Music) { view.Track = view.Track! with { Shuffle = true, Repeat = 2, Player = "Spotify.exe" }; view.Singers = [new("Spotify.exe"), new("Chrome")]; Try("Music with everything"); }
    }
    view = Full(); view.Open = true; view.Go(Page.Welcome); view.SetupAsks = view.ChosenAsks(); for (int i = 0; i <= view.LastStep; i++) { view.WelcomeStep = i; Try("Setup " + i); }
    Check($"all {all} buttons answer to the pointer and to a press {string.Join(", ", dull)}", dull.Count == 0 && all > 150);

    // The one for light and dark says what it would do, and turns from one into the other.
    view = Full(); view.Track = null; view.Open = true; view.Go(Page.Quick); view.Dark = true; Run(2); Shot("dark-0");
    var tile = (X: 0, Y: 0); for (int y = 80; y < 330; y += 4) for (int x = -220; x < 220; x += 4) if (tile.Y == 0 && view.HitTest(x, y).What == Do.Dark) tile = (x, y);
    using var strip = SKSurface.Create(new SKImageInfo(330 * 5, 120 * 2)); view.Pointer = (tile.X + 9, tile.Y + 9); Run(0.4); view.Pressed = new(Do.Dark); Run(0.1); view.Pressed = default; view.Dark = false;
    for (int f = 0; f < 10; f++) { strip.Canvas.Save(); strip.Canvas.Translate(f % 5 * 330, f / 5 * 120); strip.Canvas.ClipRect(SKRect.Create(328, 118)); strip.Canvas.Scale(2); strip.Canvas.Translate(-tile.X + 10, -tile.Y + 12); view.Draw(strip.Canvas); strip.Canvas.Restore(); Run(0.05); }
    using (var img = strip.Snapshot()) using (var data = img.Encode(SKEncodedImageFormat.Png, 90)) File.WriteAllBytes(Path.Combine(output, "dark-turn.png"), data.ToArray());
    view.Pointer = null; double rest = 0; while (view.Moving && rest < 5) { view.Step(1 / 60.0); rest += 1 / 60.0; } Check("and then it's still", !view.Moving); Shot("dark-1");
    view.Calm = true; view.Pressed = new(Do.Dark); for (int n = 0; n < 10; n++) view.Step(1 / 60.0); Check("without animations nothing moves", !view.Moving); view.Calm = false; view.Pressed = default;
}
if (args.Contains("buttons")) { Buttons(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
// "story" leaves out what has a word of its own: dotnet run -- output-folder story
if (args.Contains("keeps")) { KeepTests.Run(output, Check, Art()); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }
var first = view; if (!args.Contains("story")) { MusicPageTests.Run(output, Check); VoiceTimersTests.Run(output, Check); KeepTests.Run(output, Check, Art()); Flows(); Buttons(); Reach(); SignsIn(); Walks(); Busy(); Fresh(); }
view = first;
if (!Edition.Ai) { WithoutAi(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }

if (!Edition.Face) { OnlyNotch(); Console.WriteLine(failed == 0 ? "all ok" : failed + " failed"); return failed; }

/// Only the notch: dotnet run -p:NotchOnly=true -- output-folder
void OnlyNotch()
{
    Check("nothing about face unlock", Settings.Rows.All(r => !r.Label.Split(" ").Contains("face", StringComparer.OrdinalIgnoreCase)));
    var fresh = new Settings(); fresh.Renew(); fresh.Plainly();
    Check("AI is off", !fresh.QuickAsk && !fresh.ClaudeCode && !fresh.ClaudeLimits && !fresh.Codex);
    view.Settings = fresh; view.Open = true; Run(1.2);
    view.Go(Page.Claude); Check("and doesn't offer itself", view.Page == Page.Home);
    foreach (var page in new[] { Page.Home, Page.Find, Page.Settings }) { view.Go(page); Run(1); Shot("o-" + page.ToString().ToLowerInvariant()); }
    foreach (var g in new[] { "AI", "Pop-ups" }) { view.GoGroup(Array.IndexOf(Settings.Groups, g)); Run(0.8); Shot("o-settings-" + g.ToLowerInvariant()); }
    view.Go(Page.Welcome); Run(3); Shot("o-setup-0"); view.SetupAsks = view.ChosenAsks(); for (int i = 1; i <= view.LastStep; i++) { view.WelcomeStep = i; Run(1.2); Shot("o-setup-" + i); }
    Settings.Rows[Settings.Find("Ask Claude in the search box")].Set(fresh, 1); Settings.Rows[Settings.Find("Claude Code")].Set(fresh, 1); fresh.Plainly();
    Check("but stays on once switched on", fresh.QuickAsk && fresh.ClaudeCode); view.Go(Page.Claude); Check("with its page", view.Page == Page.Claude);

    string sha = "sha256:" + new string('a', 64); string Asset(string name) => $$"""{"name":"{{name}}","browser_download_url":"https://github.com/a/b/releases/download/v2.0/{{name}}","digest":"{{sha}}"}""";
    string both = Asset("FaceUnlockSetup.exe") + "," + Asset("FaceUnlockSetup-NoAI.exe");
    Check("it updates to its own edition", Updates.Read($$"""{"tag_name":"v2.0","assets":[{{both}},{{Asset("FaceNotchSetup-FaceOnly.exe")}},{{Asset("FaceNotchSetup-NotchOnly.exe")}},{{Asset("FaceNotchSetup-NotchOnly-NoAI.exe")}}]}""", "1.9.0", "a/b")?.Address.EndsWith(Edition.Ai ? "/FaceNotchSetup-NotchOnly.exe" : "/FaceNotchSetup-NotchOnly-NoAI.exe") == true);
    Check("and never to one with face unlock", Updates.Read($$"""{"tag_name":"v2.0","assets":[{{both}}]}""", "1.9.0", "a/b") == null);
}

/// The edition without AI: dotnet run -p:NoAi=true -- output-folder
void WithoutAi()
{
    string[] words = ["claude", "codex", "api key", "anthropic"];
    bool Clean(string? t) => t == null || !words.Any(w => t.Contains(w, StringComparison.OrdinalIgnoreCase)) && t != "AI";
    Check("no row, choice or group is about AI", Settings.Rows.All(r => Clean(r.Label) && Clean(r.Group) && (r.Choices ?? []).All(Clean)) && Settings.Groups.All(Clean) && Settings.Rows.All(r => r.Group is "" or "Desktop" || Settings.Groups.Contains(r.Group)));
    Check("no tab and no key for it", !NotchView.Keyed.Contains(Page.Claude));

    // Someone who had the normal edition, with everything of it on.
    var old = System.Text.Json.JsonSerializer.Deserialize<Settings>("""{"Made":2,"Left":5,"Middle":1,"Right":6,"ClaudeCode":true,"ClaudeLimits":true,"Codex":true,"QuickAsk":true,"OnlyClaude":true,"Alerts":true,"Accent":3,"Town":"Springfield","Key":"x","LastLimits":[{"Agent":"Claude","Hours":40}],"Profiles":[{},{"Values":{"Left":7,"Right":5,"Color":2},"Apps":[]}]}""")!;
    old.Renew(); old.Plainly();
    Check("what the normal edition had on is off, and the rest stays", !old.ClaudeCode && !old.ClaudeLimits && !old.Codex && !old.QuickAsk && !old.OnlyClaude && old.LastLimits.Count == 0 && old.Left == Slot.Nothing && old.Right == Slot.Weather && old.Accent == 3 && old.Town == "Springfield" && old.LeaveAi);
    int right = Settings.Find("Right"); Check("the spots keep their meaning", Settings.Rows[right].Choices![Settings.Rows[right].Get(old)] == "Weather");
    for (int i = 0; i < Settings.Rows[right].Count; i++) { Settings.Rows[right].Set(old, i); Check($"{Settings.Rows[right].Choices![i]} is {old.Right}", Settings.Rows[right].Get(old) == i && old.Right != Slot.Limit); }

    view.Settings = old; view.Settings.Tray = true; view.Limits = old.LastLimits; view.Open = true; Run(1.2);
    foreach (var page in new[] { Page.Home, Page.Quick, Page.Find, Page.Settings }) { view.Go(page); Run(1); Shot("n-" + page.ToString().ToLowerInvariant()); }
    view.Go(Page.Claude); Check("its page can't be opened", view.Page == Page.Home);
    view.Go(Page.Settings); for (int i = 0; i < Settings.Groups.Length; i++) { view.GoGroup(i); Run(0.8); Shot("n-settings-" + Settings.Groups[i].ToLowerInvariant()); }
    view.Go(Page.Welcome); Run(3); Shot("n-setup-0"); view.SetupAsks = view.ChosenAsks(); for (int i = 1; i <= view.LastStep; i++) { view.WelcomeStep = i; Run(1.2); Shot("n-setup-" + i); }
    view.Open = false; view.Settings.Left = Slot.Date; view.Settings.Right = Slot.Battery; Run(1.5); Shot("n-closed");

    string sha = "sha256:" + new string('a', 64); string Asset(string name) => $$"""{"name":"{{name}}","browser_download_url":"https://github.com/a/b/releases/download/v2.0/{{name}}","digest":"{{sha}}"}""";
    Check("it updates to its own edition", Updates.Read($$"""{"tag_name":"v2.0","assets":[{{Asset("FaceUnlockSetup.exe")}},{{Asset("FaceUnlockSetup-NoAI.exe")}},{{Asset("FaceNotchSetup-NotchOnly.exe")}},{{Asset("FaceNotchSetup-NotchOnly-NoAI.exe")}}]}""", "1.8.1", "a/b")?.Address.EndsWith(Edition.Face ? "/FaceUnlockSetup-NoAI.exe" : "/FaceNotchSetup-NotchOnly-NoAI.exe") == true);
    Check("and never to the normal one", Updates.Read($$"""{"tag_name":"v2.0","assets":[{{Asset("FaceUnlockSetup.exe")}}]}""", "1.8.1", "a/b") == null);
}

Run(0.05); Shot("01-appearing");
Run(1.5); Shot("02-rest");
var resting = view.Goal; view.Pointer = (0, 10); Run(0.6); Shot("02-rest-pointed"); Check("swells under the pointer", view.Goal.Height == resting.Height + 4 && !view.Moving); view.Pointer = null; Run(0.6);
Check("settles and stops drawing", !view.Moving && !view.Dancing);
view.Open = true;
bool fits = true;
int n = 0;
Run(1.5, () => { if (n++ % 6 == 0) { fits &= Fits(); if (n is 7 or 13) Shot($"03-opening-{n}"); } });
Shot("04-open-no-music");
Check("open without music settles", !view.Moving);
Check("no music buttons without music", !view.Can(Do.Play) && !view.Can(Do.Previous) && !view.Can(Do.Next) && !view.Can(Do.Seek) && !view.Can(Do.Lyrics));

view.Go(Page.Music);
view.Track = new("Midnight City", "M83", Art(), true, TimeSpan.FromSeconds(84), TimeSpan.FromSeconds(244), view.Clock.ToUniversalTime(), true, true, false);
Run(1.5, () => { if (n++ % 6 == 0) { fits &= Fits(); } });
view.PointAt(Do.Play); Draw(); Run(0.4); Shot("05-open-music");
Check("song moves on", Math.Abs(view.Track.Seconds(view.Clock.ToUniversalTime()) - 85.9) < 0.1);
Check("play button is where it's drawn", view.Shows(Do.Play) && view.Shows(Do.Next) && view.At(Do.Next)!.Value.X > view.At(Do.Play)!.Value.X + 30);
Check("a button the app doesn't offer does nothing", !view.Can(Do.Previous) && view.HitTest(2 * view.At(Do.Play)!.Value.X - view.At(Do.Next)!.Value.X, view.At(Do.Play)!.Value.Y).What == Do.None);
Check("bar seeks to the middle", view.Shows(Do.Seek) && Math.Abs(view.SeekTo(view.At(Do.Seek)!.Value.X).TotalSeconds - 122) < 0.5);
Check("a point past the end stays inside the song", view.SeekTo(900) == view.Track.Length);
view.Pointer = null;
view.Track = view.Track with { Title = "आज फिर जीने की तमन्ना है — Remastered 2011 (Extended Version)", Artist = "ラター・マンゲーシュカル & Friends 🎵\nLive", Art = null, Playing = false, Length = TimeSpan.Zero, CanPrevious = true };
Run(0.4); Shot("06-long-title-no-cover");
Check("no seeking without a length", !view.Can(Do.Seek) && view.Can(Do.Play));
view.Track = view.Track with { Title = "Midnight City", Artist = "M83", Art = Art(), Playing = true, Length = TimeSpan.FromSeconds(244) };

void Go(Page p, string name) { view.Go(p); Run(1.2, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot(name); }
Go(Page.Copy, "20-copy-empty");
view.Clips = [new(1, "https://example.com/a/very/long/link/that/keeps/going/and/going?with=things&and=more", null, true), new(2, "Hey, are we still on for tomorrow at 6? I can bring the drinks if you sort out the food.", null, false),
    new(3, "", Art(), false), new(4, "\n\n  for (int i = 0; i < n; i++)\n\tsum += i;", null, false), new(5, "42", null, false)];
Run(1); view.PointAt(Do.Clip, 2); Draw(); Go(Page.Copy, "21-copy");
Check("card under the pointer", view.Shows(Do.Clip, 2) && !view.Can(Do.Clip, 5));
Check("its pin and its cross", view.Shows(Do.Pin, 2) && view.Shows(Do.Forget, 2) && view.SpotOf(Do.Clip, 2)!.Value.Contains(view.At(Do.Pin, 2)!.Value.X, view.At(Do.Pin, 2)!.Value.Y));
view.Pointer = null; view.Wheel(-50); Run(1); Shot("22-copy-scrolled");
Check("scrolls to the last card and no further", view.SpotOf(Do.Clip, 5) is { } end && Math.Abs(end.Right - 214) < 1 && view.Can(Do.Clip, 5));
view.Clips = [view.Clips[4]]; Paint(); view.Step(1 / 60.0); Paint(); Check("a card on its way out can't be clicked", Enumerable.Range(1, 4).All(i => !view.Can(Do.Clip, i))); Run(1); Check("scroll comes back when cards go", view.SpotOf(Do.Clip, 5) is { } begins && Math.Abs(begins.Left + 214) < 1 && view.Can(Do.Clip, 5));
view.Dropping = true; Go(Page.Shelf, "23-shelf-drop"); view.Dropping = false;
view.Files = [new(@"C:\x\Holiday plans final version 2.docx".Replace('\\', '/'), null), new("/x/photo.jpg", Art()), new("/x/Projects", null)];
view.Pointer = (-160, 120); Go(Page.Shelf, "24-shelf");
view.Pointer = null; Go(Page.Timer, "25-timer");
view.Wheel(1); Check("scrolling sets the timer", view.Timer.Length.TotalMinutes == 26);
view.Timer.Start(view.Clock.ToUniversalTime()); Run(60); Shot("26-timer-running");
Check("timer counts", Math.Abs(view.Timer.Left(view.Clock.ToUniversalTime()).TotalMinutes - 25) < 0.01);
view.Timer.Pause(view.Clock.ToUniversalTime()); Run(30); Check("pause holds it", Math.Abs(view.Timer.Left(view.Clock.ToUniversalTime()).TotalMinutes - 25) < 0.01);
view.Timer.Start(view.Clock.ToUniversalTime());
view.Volume = (0.7, false); view.Load = (0.23, 0.93); view.Pointer = (0, 72); Go(Page.Quick, "27-quick"); view.Pointer = null;
Check("volume under the pointer", view.Shows(Do.Volume) && view.At(Do.Mute) is { } speaker && view.SpotOf(Do.Volume, 0)!.Value is var tall && speaker.Y == tall.MidY && speaker.X - tall.Left is > 20 and < 40 && view.LevelAt(Do.Volume, view.At(Do.Volume)!.Value.X) is > 0.45 and < 0.55);
Go(Page.Settings, "28-settings");
var hit = view.HitTest(100, 170); Check("size can be set", hit == new Hot(Do.Slide, 0));
for (int i = 0; i < Settings.Groups.Length; i++) { view.GoGroup(i); Run(1); Shot($"29-settings-{i}-{Settings.Groups[i]}"); view.Wheel(-99); Run(0.8); Shot($"29-settings-{i}-end"); }
int last = Array.FindLastIndex(Settings.Rows, r => r.Group == "General"); Check("last switch can be reached", view.HitTest(180, 260).Which / 10 == last && view.HitTest(180, 260).What == Do.Setting);
view.GoGroup(0); Run(1);
Settings.ScreensHere = ["1", "2"];
foreach (var r in Settings.Rows) for (int c = 0; c < (r.Typed || r.Words || r.Paste != Do.None ? 0 : r.Count); c++) { r.Set(view.Settings, c); if (r.Get(view.Settings) != c && !(r.Label == "Glass color" && c == 1 && view.Settings.Surface == 3)) Check(r.Label, false); }
Settings.ScreensHere = [""];
view.Settings = Plain(); Go(Page.Claude, "40-claude-offer");
Check("offers to connect", view.HitTest(-60, 165) == new Hot(Do.Connect, 1));
view.Settings.ClaudeCode = true; Go(Page.Claude, "41-claude-quiet");
var claude = new ClaudeState(); var utc = view.Clock.ToUniversalTime();
ClaudeEvent Said(string id, string project, string name, string tool = "", string detail = "", string kind = "", double ago = 0) => new(id, project, name, tool, detail, kind, utc.AddSeconds(-ago));
claude.Feed(Said("a", "website", "UserPromptSubmit", ago: 9)); claude.Feed(Said("a", "website", "PreToolUse", "Bash", "npm test -- --watch=false", ago: 8));
claude.Feed(Said("a", "website", "UserPromptSubmit", ago: 8.5));
Check("a late event doesn't undo a newer one", claude.Sessions(utc)[0].Line.StartsWith("Running npm"));
Check("tells when it's done", claude.Feed(Said("b", "face-unlock", "Stop", detail: "All 41 tests pass now. I changed three files and left a note.", ago: 200)) is { Doing: Doing.Done });
claude.Feed(Said("c", "notes", "PermissionRequest", "Bash", "x", ago: 4)); claude.Feed(Said("d", "gone", "UserPromptSubmit", ago: 3000));
view.Sessions = claude.Sessions(utc); Check("forgets a session that went silent", view.Sessions.Count == 3);
Go(Page.Claude, "42-claude");
view.Ask = new("c", "notes", ClaudeState.Wants("Bash"), "git push origin main --force-with-lease && rm -rf node_modules && npm ci && npm run build -- --production --out-dir ./public/assets/build"); Paint();
Check("a stray click can't answer", !view.Can(Do.Allow) && view.HitTest(-140, 175).What == Do.None);
Go(Page.Claude, "43-claude-ask"); Check("then it can", view.HitTest(-140, 175).What == Do.Allow && view.HitTest(0, 175).What == Do.Deny);
view.Ask = new("c", "notes", ClaudeState.Wants("Write"), string.Concat(Enumerable.Range(1, 80).Select(i => $"line {i} of a long script\n"))); Go(Page.Claude, "45-claude-long");
Check("what can't be shown whole can't be allowed", !view.Can(Do.Allow) && view.HitTest(0, 278).What == Do.Deny);
view.Ask = null; view.Open = false; Run(1.5); Shot("44-claude-rest"); view.Sessions = []; view.Open = true; Run(1);
{
    var dir = Directory.CreateTempSubdirectory().FullName; var file = Path.Combine(dir, "settings.json");
    var before = "{\n  \"model\": \"opus\",\n  \"hooks\": {\n    \"Stop\": [\n      {\n        \"hooks\": [\n          {\n            \"type\": \"command\",\n            \"command\": \"say 'klaar é'\"\n          }\n        ]\n      }\n    ]\n  }\n}\n";
    File.WriteAllText(file, before);
    var exe = @"C:\Program Files\FaceUnlock\FaceUnlockNotch.exe".Replace(@"\\", @"\");
    Check("connects twice without doubling", Claude.Connect(true, exe, file) == null && Claude.Connect(true, exe, file) == null && File.ReadAllText(file).Split("--claude").Length == 9 && File.ReadAllText(file).Contains("klaar é"));
    File.Copy(file, Path.Combine(output, "claude-settings.json"), true);
    var stamp = File.GetLastWriteTimeUtc(file); Claude.Follow(exe, file); bool untouched = File.GetLastWriteTimeUtc(file) == stamp;
    var moved = exe.Replace("FaceUnlock\\F", @"FaceUnlock\Notch\F"); Claude.Follow(moved, file); var after = File.ReadAllText(file);
    Check("hooks follow the program when it moves", untouched && moved != exe && after.Split("--claude").Length == 9 && after.Split("Notch\\\\Face").Length == 9);
    Check("disconnecting puts the file back as it was", Claude.Connect(false, "", file) == null && File.ReadAllText(file) == before);
    File.WriteAllText(file, "{ not json"); Check("leaves a file it can't read alone", Claude.Connect(true, exe, file) != null && File.ReadAllText(file) == "{ not json");
    Check("says so when Claude Code isn't there", Claude.Connect(true, exe, Path.Combine(dir, "none", "settings.json")) != null);
}
{
    // The town, the ticks and even gaps.
    var (sky, song, was) = (view.Weather, view.Track, view.Power); view.Settings = Plain(); view.Weather = null; view.Track = null; view.Open = true; view.Go(Page.Settings); view.GoGroup(Array.IndexOf(Settings.Groups, "Pages")); Run(1.5);
    int town = Settings.Find("Weather for");
    Check("with no town it offers to find this PC", view.TownButton == ("Find me", 0));
    view.Town.Text = "Springfield"; view.Town.Focused = true; Run(0.8); Shot("60-town-typing");
    Check("a typed town is what the button takes", view.TownButton == ("Set", 1));
    view.Town.Focused = false; view.Settings.Town = "Springfield"; Run(0.8); Check("then it looks", view.TownButton.Word == "Looking");
    view.Settings.TownName = "Springfield, Illinois"; view.Weather = new(57, 2, true, "Springfield, Illinois"); view.Mark(town); Run(0.2); Shot("61-town-tick"); Run(0.5); Shot("62-town-found");
    Check("and shows the weather", view.TownButton.Word == "57°"); Run(1.5); Check("the tick leaves by itself", !view.Moving);
    view.Weather = null; view.TownTrouble = "Can't find that town"; Run(0.6); Shot("63-town-trouble"); view.TownTrouble = ""; view.Town.Text = view.Settings.Town = view.Settings.TownName = "";
    view.Go(Page.Quick); Run(1); view.Mark(); Run(0.6); Shot("64-mark"); Run(2);
    view.Open = false; Run(1); view.Say("Saved"); Run(0.12); Shot("65-say-a"); Run(0.12); Shot("65-say-b"); Run(0.6); Shot("65-say-c"); Run(3);
    view.Say("Springfield, 57°"); Run(0.8); Shot("66-say-town"); Run(3); view.Say("Windows needs a language with text reading", true); Run(0.8); Shot("67-say-wrong"); Run(6);
    Check("the closed notch is calm again", !view.Moving);
    var (ticking, length) = (view.Timer.Running, view.Timer.Length); view.Timer.Reset(); (view.Settings.Left, view.Settings.Middle, view.Settings.Right) = (Slot.Date, Slot.Clock, Slot.Battery);
    foreach (var (percent, plugged, width) in new[] { (99, true, 1), (100, true, 0), (7, false, 1), (54, false, 2) }) { view.Settings.Width = width; view.Power = new(percent, plugged, -1); Run(1.5); Shot($"68-gaps-{percent}"); }
    (view.Weather, view.Track, view.Power) = (sky, song, was);
    view.Timer.Length = length; if (ticking) view.Timer.Start(view.Clock.ToUniversalTime());
}
{
    // Recording, colors and profiles.
    var (song, was, sky) = (view.Track, view.Power, view.Weather); view.Settings = Plain(); view.Track = null; view.Power = new(82, false, -1); view.Timer.Reset();
    (view.Settings.Left, view.Settings.Middle, view.Settings.Right) = (Slot.Date, Slot.Clock, Slot.Battery);
    view.CanTape = true; view.Open = true; view.Go(Page.Quick); Run(1.2); Shot("70-controls");
    foreach (var (mode, name) in new[] { (2, "performance"), (1, "balanced"), (0, "efficiency") })
    {
        view.PowerMode = mode; view.Flash(mode); Run(0.45); Shot("70-power-" + name);
        Run(1.6);
    }
    view.Tape = Taping.On; view.TapeSince = view.Clock.ToUniversalTime().AddSeconds(-42); Run(0.8); Shot("71-controls-tape");
    view.Open = false; Run(1.5); Shot("72-tape-rest"); view.Track = song; if (song != null) view.Track = song with { Playing = true }; Run(1.5); Shot("73-tape-music");
    view.Track = null; view.Timer.Start(view.Clock.ToUniversalTime()); Run(1.5); Shot("74-tape-timer"); view.Timer.Reset(); view.Tape = Taping.No; Run(1.5);
    view.ShowAlert(new("", "Recording saved", "In Videos", "x", null, "record", Button: "Show"), 3); Run(0.8); Shot("75-tape-saved"); Run(4);
    view.SayColor("#FF9F0A copied", new(255, 159, 10)); Run(0.8); Shot("76-color"); Run(4); view.SayColor("#000000 copied", SKColors.Black); Run(0.8); Shot("77-color-black"); Run(4); Check("nothing moves after that", !view.Moving);

    Check("colors in every way", Loupe.Write(new(255, 159, 10), 0) == "#FF9F0A" && Loupe.Write(new(255, 159, 10), 1) == "rgb(255, 159, 10)" && Loupe.Write(new(255, 0, 0), 2) == "hsl(0, 100%, 50%)");
    var lens = Loupe.Place(1900, 1060, new(0, 0, 1920, 1080), 1); Check("the glass stays on the screen", lens is { Right: < 1900, Bottom: < 1060, Left: > 0, Top: > 0 } && Loupe.Place(-1900, 5, new(-1920, 0, 0, 1080), 1.5f) is { Left: > -1900, Top: > 5 });
    using (var bits = SKSurface.Create(new SKImageInfo(1000, 560)))
    {
        bits.Canvas.Clear(new(90, 110, 140));
        SKColor? Of(int x, int y) => x < 0 ? null : (x / 3 + y / 4) % 3 == 0 ? new(255, 159, 10) : new((byte)(x * 7), 90, (byte)(y * 9));
        for (int i = 0; i < 3; i++) Loupe.Draw(bits.Canvas, SKRect.Create(40 + i * 310, 60, 242, 314), 2, i == 1 ? 2 : 300 + i, 200, Of, i);
        using var png = bits.Snapshot().Encode(); File.WriteAllBytes(Path.Combine(output, "80-loupe.png"), png.ToArray());
    }
    view.CanTape = false; (view.Track, view.Power, view.Weather) = (song, was, sky); view.Go(Page.Home); view.Open = false; Run(1);
}
view.Settings = Plain();
view.Open = false; Run(1); view.Open = true; view.Go(Page.Welcome);
int f = 0; Run(2.4, () => { f++; if (n++ % 6 == 0) fits &= Fits(); if (f is 14 or 30 or 42 or 72 or 140) Shot($"50-welcome-{f:000}"); });
Check("welcome settles", !view.Moving);
Check("welcome leads on, or away", view.HitTest(-70, 199) == new Hot(Do.Welcome, 1) && view.HitTest(70, 199) == new Hot(Do.Welcome, NotchView.NotNow)); view.WelcomeStep = 1; f = 0;
Run(1.5, () => { if (++f is 9 or 85) Shot($"51-welcome-{f:000}"); });
Check("settings and buttons work there", view.HitTest(140, 287) == new Hot(Do.Welcome, 2) && view.HitTest(-150, 287) == new Hot(Do.Welcome, 0) && view.HitTest(185, 162) == new Hot(Do.Setting, Settings.Find("Font") * 10 + 1) && !view.Can(Do.Page));
view.PermitRows = Permissions.For(true, true); view.Settings.Alerts = true; view.SetupAsks = view.ChosenAsks();
for (int s = 2; s <= view.LastStep; s++) { view.WelcomeStep = s; Run(1, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot($"51-setup-{s}"); }
Check("the setup is two pages and one screen for each permission", view.LastStep == 6 && string.Join(" ", view.SetupAsks) == "camera notifications location calendar");
view.WelcomeStep = 6; view.SetupTrouble = "Can't get online right now"; Run(0.8); Shot("51-setup-trouble"); view.Settings.Alerts = false; view.PermitRows = null;
if (Edition.Ai)
{
    // The key isn't part of the setup. It's in the settings.
    Check("the key has its row in the settings", Settings.Rows[Settings.Find("Claude API key")] is { Group: "AI", Paste: Do.Key });
    view.Go(Page.Settings); view.GoGroup(Array.IndexOf(Settings.Groups, "AI")); view.ShowRow("Claude API key"); Run(1.2); Shot("51-key-in-settings");
    Check("and its button can be pressed there", Enumerable.Range(0, 500).Any(y => Enumerable.Range(-240, 480).Any(x => view.HitTest(x, y) == new Hot(Do.Key, 1))));
    view.Go(Page.Welcome); view.WelcomeStep = 2; Run(1);
}
Check("every short name has its setting", Settings.Rows.Select(r => r.Label).Distinct().Count() == Settings.Rows.Length);
view.Go(Page.Copy); f = 0; Run(1, () => { if (++f is 5 or 9) Shot($"52-switch-{f}"); });
{
    using var big = SKSurface.Create(new SKImageInfo(1100, 640)); var g = big.Canvas; g.Translate(550, 0); g.Scale(2);
    var clips = view.Clips; var times = new List<double>(); var watch = new System.Diagnostics.Stopwatch();
    for (int round = 0; round < 8; round++) { view.Go(round % 2 == 0 ? Page.Quick : Page.Copy); if (round % 4 == 0) view.Open = !view.Open; for (int q = 0; q < 30; q++) { watch.Restart(); view.Step(1 / 60.0); g.Clear(); view.Draw(g); g.Flush(); times.Add(watch.Elapsed.TotalMilliseconds); } }
    times.Sort(); Console.WriteLine($"ok   a frame at 200% takes {times[times.Count / 2]:0.0} ms, {times[(int)(times.Count * 0.95)]:0.0} ms at worst 5%"); view.Open = true; Run(1);
}
view.Settings.Quick = false; view.Go(Page.Quick); Check("a page that is off can't open", view.Page == Page.Home);
view.Settings = Plain(); view.Settings.Accent = 1; Go(Page.Home, "31-music-red"); view.Settings = Plain();
view.Open = false; Run(1.5); Shot("32-rest-timer"); view.Timer.Reset(); Run(0.5);
view.Volume = (0.72, false); view.NoteVolume(); Run(0.8); Shot("33-volume"); Run(2);
view.Note("Midnight City, M83"); Run(0.8); Shot("34-song"); Run(3);
view.Open = true; Run(1);
view.Open = false;
Run(1.5, () => { if (n++ % 6 == 0) fits &= Fits(); });
Shot("07-rest-music");
Check("bars dance", view.Dancing && !view.Moving);
view.Track = null; Run(1);

view.Power = new(82, true, -1); view.Note("Charging"); Run(1); Shot("08-charging");
Run(3); Check($"note goes away ({view.Goal.Width})", !view.Moving && view.Goal.Width <= 200); Shot("09-rest-charging");
view.Power = new(10, false, 1500); view.Note("Battery low", true); Run(1); Shot("10-low"); Run(3); Shot("11-rest-low");
view.Open = true; Run(1.5); Shot("12-open-low"); view.Open = false; Run(1.5);

view.Power = new(82, false, 9000);
var ended = view.Goal; view.PlayFace(0, true); Run(0.7); Shot("17-face-matched"); Run(2.5); Check("after the sign-in screen's tick it is short", !view.Moving);
view.PlayFace(0.3);
Run(0.3);
int k = 0;
Run(NotchView.FaceSeconds, () => { k++; if (k % 6 == 0) fits &= Fits(); if (k is 12 or 33 or 45 or 52 or 60 or 70 or 100) Shot($"13-face-{k:000}"); });
Run(1.5); Check("face animation ends in the small notch", !view.Moving && view.Goal == ended);
Check("everything fits its window", fits);

view.Hidden = true; Run(1.5); Check("hides for full screen", !view.Visible && !view.Moving);
view.Open = true; Run(1); Check("stays hidden when pointed at", !view.Visible); view.Open = false;
view.PlayFace(); Run(1.2); Check("face still shows over full screen", view.Visible); Run(3); Check("and hides again", !view.Visible);
view.Hidden = false; view.Slim = true; Run(1.5); Shot("14-slim"); view.Slim = false;
view.Power = new(null, true, -1); Run(1.5); Shot("15-no-battery"); view.Open = true; Run(1.5); Shot("16-no-battery-open"); view.Open = false;
view.Calm = true; view.Open = true; for (int frame = 0; frame < 10; frame++) Run(1 / 60.0); Check("no animation when Windows has them off", !view.Moving);

// ---- 1.1 ----
view = new NotchView { Clock = start, Power = new(82, false, 9000) };
Idle(2); double still = view.Goal.Width; view.NoteVolume(); Idle(0.3); bool up = view.Goal.Width == 300; Idle(1.3);
Check("a pop-up leaves by itself while nothing else happens", up && view.Goal.Width == still);
view.Note("Copied"); Idle(3.2); Check("so does any other", view.Goal.Width == still);
view.PlayFace(0.5, true); Idle(1); Check("a delayed animation starts by itself", view.Goal.Height == 148); Idle(3);
Shot("60-rest");
view.Weather = new(12.4, 3, true, "Utrecht"); view.Settings.Middle = Slot.Weather; Run(0.5); Shot("61-weather-rest"); view.Settings.Middle = Slot.Clock;
view.Limits = [new("Claude", 42, start.ToUniversalTime().AddHours(2), 63, start.ToUniversalTime().AddDays(3)), new("Codex", 91, start.ToUniversalTime().AddHours(1), null, null)];
view.Settings.Right = Slot.Limit; Run(0.5); Shot("62-limit-rest"); view.Settings.Right = Slot.Battery;
view.Open = true; view.Pointer = (100, 150); Go(Page.Home, "63-home");
view.Pointer = null;
view.Sessions = [new("a", "website", Doing.Working, "Editing main.ts", start.ToUniversalTime()), new("b", "shop", Doing.Done, "All 41 tests pass now. I changed three files: the basket, the total and the test for both. Nothing else needed to change, but the date in the footer is still last year's.", start.ToUniversalTime(), "Codex")];
Run(1); Shot("66-busy-glow");
view.Settings.Codex = true; Go(Page.Claude, "67-sessions-limits");
Check("a whole answer can be opened", view.HitTest(0, 108) == new Hot(Do.Session, 1)); view.ReadingId = "b"; Run(1); Shot("68-answer"); Check("and closed", view.HitTest(-140, 165) == new Hot(Do.Session, -1)); view.ReadingId = null;
view.Open = false; Run(1); Shot("69-rest-busy"); fits = true;
for (int c = 0; c < 2; c++) { view.Settings.Shape = c; view.Open = !view.Open; Run(1, () => { if (n++ % 6 == 0) fits &= Fits(); }); view.Open = !view.Open; Run(1, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot($"70-glow-{c}"); }
Check("glow and island fit their window", fits);
view.Sessions = []; Run(1); Shot("71-island-rest"); view.Open = true; Go(Page.Home, "72-island-home");
view.Settings.Back = 2; view.Settings.Accent = 5; view.Settings.Corners = 68; Go(Page.Calendar, "73-calendar");
Check("months can be turned", view.Shows(Do.Month, 1) && view.Shows(Do.Month, -1) && !view.Can(Do.Today)); view.TurnMonth(1); Run(0.08); Shot("74-month-turning"); Run(1); Shot("75-next-month"); Check("and back to today", view.Shows(Do.Today));
view.Settings = new(); Go(Page.Note, "76-note-empty"); Check("the note can be clicked", view.HitTest(0, 100).What == Do.Type);
view.PutCaret(new(Do.Type), 0, 100); view.NoteText.Type("Groceries: milk, bread, and something nice for Thursday evening when everyone is here\n\nCall the garage about the brakes 🚗"); Run(0.5); view.Typed(); Shot("77-note");
Check("text wraps and keeps every letter", view.NoteText.Rows(13.5f, 372).Count == 4);
view.NoteText.Back(); Check("a whole emoji goes at once", view.NoteText.Text.EndsWith("brakes ")); view.NoteText.Back(true); Check("and a whole word", view.NoteText.Text.EndsWith("the "));
view.PutCaret(new(Do.Type), -195, 72); view.NoteText.Type("X"); Check("clicking puts the caret there", view.NoteText.Text.StartsWith("XGro"));
for (int i = 0; i < 9; i++) view.NoteText.Type("\nline " + i); Run(0.3); Shot("78-note-long");
view.Go(Page.Home); Check("typing stops on another page", view.Typing == null);
view.Open = false; Run(1); view.Gadgets = [new("AirPods Pro", Gadget.KindOf("", "AirPods Pro"), null)]; view.NoteGadget(view.Gadgets[0], true); Run(0.8); Shot("90-connected");
view.Settings.Few = false; Run(1); view.Gadgets = [view.Gadgets[0] with { Battery = 82 }]; Run(0.6); Shot("91-battery"); Idle(4); Shot("92-gadget-rest"); Check("a device makes the notch a bit wider", view.Goal.Width > still + 20);
view.Track = new("Midnight City", "M83", Art(), true, TimeSpan.FromSeconds(84), TimeSpan.FromSeconds(244), view.Clock.ToUniversalTime(), true, true, true); Run(1); Shot("93-gadget-music"); view.Track = null;
view.NoteGadget(view.Gadgets[0], false); view.Gadgets = []; Run(0.8); Shot("94-gone"); Idle(3); Check("and back again", view.Goal.Width == still);
Check("knows devices by their name", Gadget.KindOf("", "WH-1000XM5 Headphones") == "headphones" && Gadget.KindOf("Input.Mouse", "MX Master 3") == "mouse" && Gadget.KindOf("Audio", "JBL") == "headphones" && Gadget.KindOf("", "Thing") == "bluetooth");
view.Gadgets = [new("AirPods Pro", "headphones", 82), new("Xbox Controller", "gamepad", 12), new("MX Keys keyboard", "keyboard", null)]; view.Open = true;
Go(Page.Timer, "79-timer"); view.Volume = (0.6, false); view.Awake = true; Go(Page.Quick, "80-quick"); 
{
    Check("reads the weather", Weather.Now("""{"current":{"time":"2026-12-23T20:30","interval":900,"temperature_2m":-3.6,"weather_code":71,"is_day":0}}""", "Oslo") is { Degrees: -3.6, Icon: "snow", Words: "Snow", Day: false });
    Check("and where a town is", Weather.Place("""{"results":[{"id":1,"name":"Utrecht","latitude":52.09,"longitude":5.12}]}""") is { Name: "Utrecht", Lat: 52.09 } && Weather.Place("""{"generationtime_ms":0.5}""") == null);
    const string places = """{"results":[{"name":"Springfield","latitude":39.8,"longitude":-89.64,"country_code":"US","country":"United States","admin1":"Illinois"},{"name":"Springfield","latitude":37.21,"longitude":-93.29,"country_code":"US","country":"United States","admin1":"Missouri"}]}""";
    Check("a typed town can name its state", Weather.Place(places) is { Name: "Springfield, Illinois" } && Weather.Place(places, "MO") is { Name: "Springfield, Missouri" } && Weather.Place(places, "illin") is { Lat: 39.8 } && Weather.Place(places, "Mars") is { Lat: 39.8 });
    Check("in more ways than one", Weather.Ways(" Springfield,  IL, USA ").SequenceEqual([("Springfield", "IL")]) && Weather.Ways("Springfield IL").SequenceEqual([("Springfield IL", ""), ("Springfield", "IL")]) && Weather.Ways("Las Cruces New Mexico").Last() == ("Las Cruces", "New Mexico") && !Weather.Ways(" , ").Any());
    string Hour(string at, double t, string code, double wet) => $"{{\"time\":\"{at}\",\"data\":{{\"instant\":{{\"details\":{{\"air_temperature\":{t.ToString(CultureInfo.InvariantCulture)}}}}},\"next_1_hours\":{{\"summary\":{{\"symbol_code\":\"{code}\"}},\"details\":{{\"precipitation_amount\":{wet.ToString(CultureInfo.InvariantCulture)}}}}}}}}}";
    var second = "{\"properties\":{\"timeseries\":[" + Hour("2026-12-24T07:00:00Z", 9, "rain", 1) + "," + Hour("2026-12-24T08:00:00Z", 10, "partlycloudy_night", 0) + "," + Hour("2026-12-24T09:00:00Z", 11, "lightrain", 0.4) + "]}}";
    Check("the second weather service tells the same", Weather.Second(second, "Springfield", true, new(2026, 12, 24, 8, 20, 0, DateTimeKind.Utc)) is { Degrees: 50, Day: false, Rain: { Hour: 9 } } w2 && w2.Icon == Weather.Now("""{"current":{"temperature_2m":1,"weather_code":2,"is_day":0}}""", "").Icon);
    var norway = new Norway(); using (var web = new HttpClient(norway))
    {
        DateTimeOffset t = new(2026, 12, 24, 8, 0, 0, TimeSpan.Zero);
        string Ask(int minutes, string page = "http://norway/a") => Weather.Norwegian(web, page, t.AddMinutes(minutes)).GetAwaiter().GetResult();
        bool kept = Ask(0) == "1" && Ask(29) == "1" && norway.Asked == 1;
        Check("the second weather service is asked again only once its forecast expired", kept && Ask(31) == "1" && norway is { Asked: 2, Same: 1 } && Ask(40) == "1" && norway.Asked == 2 && Ask(40, "http://norway/b") == "3");
    }
    var dir = Directory.CreateTempSubdirectory().FullName; Directory.CreateDirectory(dir + "/2026/12/23"); var log = dir + "/2026/12/23/rollout-2026-12-23T20-00-00-abc.jsonl"; var now = DateTime.UtcNow;
    string At(double s) => now.AddSeconds(s).ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
    File.WriteAllText(log, $$$"""{"timestamp":"{{{At(-9)}}}","type":"session_meta","payload":{"id":"abc","cwd":"C:\\code\\shop"}}""" + "\n" + $$$"""{"timestamp":"{{{At(-8)}}}","type":"event_msg","payload":{"type":"task_started"}}""" + "\n" + $$$"""{"timestamp":"{{{At(-7)}}}","type":"response_item","payload":{"type":"function_call","name":"shell","arguments":"{\"command\":[\"npm\",\"test\"]}","call_id":"1"}}""" + "\n{\"timest");
    var codex = new Codex(dir); var state = new ClaudeState(); foreach (var e in codex.Read(now).Events) state.Feed(e);
    Check("follows Codex", state.Sessions(now) is [{ Project: "shop", Agent: "Codex", Doing: Doing.Working, Line: "Running npm test" }]);
    File.AppendAllText(log, $$$"""amp":"{{{At(-6)}}}","type":"event_msg","payload":{"type":"token_count","rate_limits":{"primary":{"used_percent":93.0,"window_minutes":10080,"resets_at":1792383934},"secondary":{"used_percent":12,"window_minutes":300,"resets_at":1792383934}} } }""" + "\n" + $$$"""{"timestamp":"{{{At(-5)}}}","type":"event_msg","payload":{"type":"task_complete","last_agent_message":"All good."}}""" + "\n");
    var (more, limit) = codex.Read(now); Check("picks up a line that was half written", limit is { Hours: 12, Week: 93 } && more.Any(e => state.Feed(e) is { Line: "All good.", Doing: Doing.Done }));
    var file = Path.Combine(dir, "settings.json"); File.WriteAllText(file, "{\n  \"model\": \"opus\"\n}\n"); var before = File.ReadAllText(file);
    Check("status line goes in and out", Claude.StatusLine(true, @"C:\PROGRA~1\FaceUnlock\Notch\FaceUnlockNotch.exe", file) == null && File.ReadAllText(file).Contains("C:/PROGRA~1/FaceUnlock/Notch/FaceUnlockNotch.exe --claude-status") && Claude.StatusLine(false, "", file) == null && File.ReadAllText(file) == before);
    File.WriteAllText(file, "{\"statusLine\":{\"type\":\"command\",\"command\":\"mine.sh\"}}"); var own = File.ReadAllText(file); Check("someone's own status line is put aside, and comes back", Claude.StatusLine(true, "C:/x.exe", file) == null && File.ReadAllText(file).Contains("C:/x.exe --claude-status") && !File.ReadAllText(file).Contains("mine.sh") && Claude.StatusLine(true, "C:/y.exe", file) == null && Claude.StatusLine(false, "", file) == null && File.ReadAllText(file).Contains("mine.sh") && !File.ReadAllText(file).Contains("y.exe") && !File.Exists(Path.Combine(Path.GetDirectoryName(file)!, "statusline.before-notch.json")));
}
// ---- 1.2 ----
view = new NotchView { Clock = start, Power = new(82, false, 9000) }; Idle(2);
view.Settings.Few = false; view.InUse = ("Zoom", "Zoom"); Idle(1); Shot("a0-mic-camera"); Check("mic and camera have their room", view.Goal.Width >= still && Fits());
view.MicMuted = true; Idle(1); Shot("a1-muted"); view.Open = true; Go(Page.Quick, "a2-quick-mic"); Check("one click mutes, beside the tabs and in Controls", view.HitTest(view.MicAt, 26).What == Do.MuteMic && view.Can(Do.MuteMic));
view.MicMuted = false; Go(Page.Copy, "a3-mic-button"); view.InUse = default; view.Open = false; Idle(1); Check("and it all goes away again", view.Goal.Width == still);
view.ShowAlert(new("Mail", "Anna de Vries", "Are we still on for lunch tomorrow? I could also do one o'clock if that suits you better.", "x", null, "bell", true)); Idle(0.8); Shot("a4-alert");
Check("a pop-up can be clicked", view.Alert != null); view.Pointer = (0, 20); for (int i = 0; i < 80; i++) { view.KeepAlert(); Idle(0.1); } Check("and waits under the pointer", view.Alert != null); view.Pointer = null; Idle(2.5); Check("then leaves", view.Alert == null && view.Goal.Width == still);
view.Settings.AlertText = false; view.ShowAlert(new("Mail", "Anna de Vries", "Secret", "x", null, "bell", true)); Idle(0.8); Shot("a5-alert-private"); Idle(6); view.Settings.AlertText = true;
view.ShowAlert(new("", "holiday-photos-2026-final-version.zip", "Downloaded", "x", null, "down", Button: "Show")); Idle(0.8); Shot("a6-downloaded"); Idle(6);
view.Downloading = 1; fits = true; Run(1.1, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot("a7-downloading"); Check("a download keeps the line moving", view.Dancing); view.Downloading = 0; Idle(2); Check("until it's in", !view.Dancing);
view.Timer.Length = TimeSpan.FromMinutes(10); view.Timer.Start(view.Clock.ToUniversalTime()); Run(200); Run(0.5); Shot("a8-timer-line"); view.Settings.Shape = 1; Run(1); Shot("a9-timer-island"); view.Settings.Shape = 0; Check("lines stay inside", fits);
Check("no focus unless it's on", !view.Quiet); view.Settings.Focus = true; Check("focus keeps it quiet", view.Quiet); view.Open = true; Go(Page.Timer, "b0-focus"); view.Timer.Reset();
var soon = view.Clock.ToUniversalTime();
view.Meetings = [new("Weekly planning with the whole design team and guests", soon.AddMinutes(12), soon.AddMinutes(42), "https://meet.google.com/abc"), new("Dentist", soon.AddHours(20), soon.AddHours(21), "")];
view.Weather = new(8, 3, true, "Utrecht") { Rain = soon.AddMinutes(50) }; Go(Page.Home, "b1-meeting-home"); Check("a meeting can be joined", view.Shows(Do.Join)); Go(Page.Calendar, "b2-meeting-calendar");
view.Track = new("Midnight City", "M83", Art(), true, TimeSpan.FromSeconds(84), TimeSpan.FromSeconds(244), soon, true, true, true); Go(Page.Home, "b3-meeting-music"); view.Track = null; Go(Page.Timer, "b4-timer");
view.Open = false; view.Settings.Right = Slot.Meeting; Idle(1.5); Shot("b5-meeting-rest"); view.ShowAlert(new("", "Weekly planning", "Starts in 10 min", "https://meet.google.com/abc", null, "calendar", Button: "Join")); Idle(0.8); Shot("b6-meeting-soon"); Check("new things fit their window", Fits());
{
    var d = new Downloads(); (string, long)[] at0 = [("old.pdf", 5)]; var t0 = DateTime.UtcNow;
    Check("old files are no news", d.Look(at0, t0) is (0, { Count: 0 }));
    Check("sees a download", d.Look([.. at0, ("Unconfirmed 1.crdownload", 10)], t0).Coming == 1 && d.Look([.. at0, ("Unconfirmed 1.crdownload", 90)], t0.AddSeconds(2)).Coming == 1);
    Check("and its end", d.Look([.. at0, ("new.zip", 100)], t0.AddSeconds(4)) is (0, ["new.zip"]));
    d.Look([.. at0, ("a.iso", 0), ("a.iso.part", 10)], t0); Check("Firefox too", d.Look([.. at0, ("a.iso", 50)], t0) is (0, ["a.iso"]));
    d.Look([.. at0, ("b.crdownload", 10)], t0); Check("a cancelled one isn't finished", d.Look(at0, t0) is (0, { Count: 0 }));
    d.Look([.. at0, ("c.crdownload", 10)], t0); Check("a paused one stops the line", d.Look([.. at0, ("c.crdownload", 10)], t0.AddSeconds(30)).Coming == 0);
    Check("a file that is simply saved there isn't a download", d.Look([.. at0, ("c.crdownload", 10), ("mine.txt", 3)], t0.AddSeconds(31)).Done.Count == 0);

    var when = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc); // a Wednesday
    var cal = """
        BEGIN:VCALENDAR
        VERSION:2.0
        PRODID:-//Google Inc//Google Calendar 70.9054//EN
        X-WR-TIMEZONE:Europe/Amsterdam
        BEGIN:VTIMEZONE
        TZID:Europe/Amsterdam
        BEGIN:STANDARD
        TZOFFSETFROM:+0200
        TZOFFSETTO:+0100
        TZNAME:CET
        DTSTART:19701025T030000
        RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU
        END:STANDARD
        BEGIN:DAYLIGHT
        TZOFFSETFROM:+0100
        TZOFFSETTO:+0200
        TZNAME:CEST
        DTSTART:19700329T020000
        RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU
        END:DAYLIGHT
        END:VTIMEZONE
        BEGIN:VEVENT
        DTSTART;TZID=Europe/Amsterdam:20260601T143000
        DTEND;TZID=Europe/Amsterdam:20260601T150000
        RRULE:FREQ=WEEKLY;BYDAY=MO,WE,TH
        EXDATE;TZID=Europe/Amsterdam:20261224T143000
        UID:a@google.com
        SUMMARY:Standup
        X-GOOGLE-CONFERENCE:https://meet.google.com/abc-defg-hij
        END:VEVENT
        BEGIN:VEVENT
        DTSTART;TZID=Europe/Amsterdam:20261228T160000
        DTEND;TZID=Europe/Amsterdam:20261228T163000
        RECURRENCE-ID;TZID=Europe/Amsterdam:20261228T143000
        UID:a@google.com
        SUMMARY:Standup moved
        END:VEVENT
        BEGIN:VEVENT
        DTSTART:20261223T113000Z
        DTEND:20261223T123000Z
        UID:b@google.com
        SUMMARY:Lunch\, long
        DESCRIPTION:Join: https://us02web.zoom.us/j/123?pwd=x\nor https://evil.example/zoom.us/j/1
        END:VEVENT
        BEGIN:VEVENT
        DTSTART;VALUE=DATE:20261225
        DTEND;VALUE=DATE:20261226
        UID:c@google.com
        SUMMARY:Christmas
        END:VEVENT
        BEGIN:VEVENT
        DTSTART:20261223T150000Z
        DTEND:20261223T160000Z
        UID:d@google.com
        STATUS:CANCELLED
        SUMMARY:Gone
        END:VEVENT
        END:VCALENDAR
        """;
    var all = Agenda.Parse(cal, when);
    foreach (var m in all) Console.WriteLine($"       {m.Start:ddd HH:mm} {m.Title} {m.Link}");
    Check("reads a calendar", all is [{ Title: "Lunch, long", Link: "https://us02web.zoom.us/j/123?pwd=x" }, { Title: "Standup", Link: "https://meet.google.com/abc-defg-hij" }, { Title: "Standup moved" }] && all[1].Start == when.AddHours(1.5) && all[2].Start == new DateTime(2026, 12, 28, 15, 0, 0));
    Check("only takes calendar addresses", Agenda.Address(" https://calendar.google.com/calendar/ical/x%40gmail.com/private-1/basic.ics\n") != null && Agenda.Address("http://a.b/c.ics") == null && Agenda.Address("hello") == null && Agenda.Address("webcal://a.b/c.ics") == "https://a.b/c.ics");
    long at = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    string Rain(string wet) => $$$"""{"current":{"time":{{{at}}},"temperature_2m":6,"weather_code":3,"is_day":1},"minutely_15":{"time":[{{{at}}},{{{at + 900}}},{{{at + 1800}}}],"precipitation":[{{{wet}}}]}}""";
    Check("sees rain coming", Weather.Now(Rain("0,0,0.3"), "").Rain is { } r && Math.Abs((r - DateTime.UtcNow).TotalMinutes - 30) < 1 && Weather.Now(Rain("0,0,null"), "").Rain == null && Weather.Now(Rain("0.4,0,1"), "").Rain == null);
}
Check("reads where an internet address is", Weather.Spot("""{"success":true,"city":"Springfield","latitude":39.7817,"longitude":-89.6501}""") is { Lat: 39.8, Lon: -89.7, Name: "Springfield" }
    && Weather.Spot("""{"latitude":"51.5","longitude":"-0.12","country":"United Kingdom"}""") is { Lat: 51.5, Lon: -0.1, Name: "United Kingdom" }
    && Weather.Spot("""{"success":false,"message":"limit"}""") == null && Weather.Spot("""{"latitude":"nil","longitude":"nil"}""") == null);
view.Settings.Here = true; view.Settings.HereName = "Springfield"; view.GoGroup(3); view.Go(Page.Settings); view.Open = true; Run(1); view.Wheel(-2); Run(1); double found = Enumerable.Range(150, 200).Where(y => view.HitTest(155, y).What == Do.Locate).Select(y => (double)y).DefaultIfEmpty(0).Average(); view.Pointer = (155, found); Draw(); Run(0.5); Shot("bz-found"); Check("find me is where it's drawn", found > 0 && view.HitTest(155, found).What == Do.Locate); view.Pointer = null; view.Settings.Here = false;
// Everything in the closed notch keeps its distance, and the middle stays in the middle.
{
    var worst = new List<string>();
    int shots = 0;
    foreach (var width in new[] { 0, 1, 2 }) foreach (var middle in new[] { Slot.Date, Slot.Weather, Slot.Meeting, Slot.Limit, Slot.Clock, Slot.Battery }) foreach (var (left, right) in new[] { (Slot.Clock, Slot.Battery), (Slot.Weather, Slot.Meeting), (Slot.Battery, Slot.Clock), (Slot.Limit, Slot.Weather) }) foreach (int extra in new[] { 0, 1, 2, 3 })
    {
        if (middle == left || middle == right) continue;
        view = new NotchView { Clock = start.AddHours(-2.9), Power = new(100, true, 0), Weather = new(-12, 3, true, "") };
        (view.Settings.Left, view.Settings.Middle, view.Settings.Right, view.Settings.Width) = (left, middle, right, width);
        view.Meetings = [new("Standup", view.Clock.ToUniversalTime().AddMinutes(12), view.Clock.ToUniversalTime().AddMinutes(38), "")];
        view.Limits = [new("Claude", 100, view.Clock.ToUniversalTime().AddHours(2), 3, null)];
        if (extra > 0) view.Gadgets = [new("Buds", "headphones", extra == 2 ? null : 100)];
        if (extra > 1) view.InUse = ("Zoom", "Zoom");
        if (extra == 3) view.Timer.Start(view.Clock.ToUniversalTime());
        Run(2.5);
        const int px2 = 2;
        using var b = new SKBitmap(new SKImageInfo(540 * px2, 32 * px2)); using (var g = new SKCanvas(b)) { g.Clear(SKColors.Black); g.Scale(px2); g.Translate(270, 0); view.Draw(g); }
        var px = b.Pixels;
        bool Lit(int x) { for (int y = 7 * px2; y < 25 * px2; y++) if (px[y * b.Width + x].Red > 90 ) return true; return false; }
        int w = (int)view.Goal.Width * px2, lo = 270 * px2 - w / 2 + 6, hi = 270 * px2 + w / 2 - 6;
        // The gaps wide enough to lie between two places: one on each side of the middle.
        var gaps = new List<(int From, int To)>(); int since = -1;
        for (int x = lo; x < hi; x++) if (Lit(x)) { if (since >= 0 && x - since >= 9 * px2) gaps.Add((since, x)); since = -1; } else if (since < 0) since = x;
        gaps.RemoveAll(q => q.From == lo);
        var l1 = gaps.LastOrDefault(q => q.To <= 270 * px2); var r1 = gaps.FirstOrDefault(q => q.From >= 270 * px2);
        double off = (l1.To + r1.From) / 2.0 / px2 - 270;
        if (gaps.Count < 2 || l1 == default || r1 == default || Math.Abs(off) > 2.2 || w > 460 * px2) worst.Add($"{width} {left} {middle} {right} {extra}: {gaps.Count} gaps, off {off:0.0}, {w / px2}");
        if (width == 1 && (middle == Slot.Date || extra == 3 && left == Slot.Clock)) Shot($"by-{shots++:00}");
    }
    foreach (var w in worst.Take(12)) Console.WriteLine("       " + w);
    Check($"the closed notch fits whatever it shows ({worst.Count} don't)", worst.Count == 0);
}
Check("reads what AirPods say", AppleBattery.Read([7, 25, 1, 14, 32, 43, 0x96, 0x8F, 0, 0]) == 60 && AppleBattery.Read([7, 25, 1, 14, 32, 43, 0xF8, 0x8F]) == 80 && AppleBattery.Read([7, 25, 1, 14, 32, 43, 0xFF, 0x8F]) == null && AppleBattery.Read([16, 5, 1, 24]) == null);
// ---- 1.9: cleaner while something plays, the weather at home, fonts, and looks that show right away ----
{
    view = new NotchView { Clock = start, Power = new(82, false, 9000), Weather = new(57, 2, true, "Springfield, Illinois") }; view.Settings.Rest = 2; var s = view.Settings; s.Left = Slot.Weather; s.Fahrenheit = true;
    Run(1.5); Shot("p0-closed"); double calm = view.Goal.Width; s.SongTitle = false; s.SongClock = true;
    Track Song(bool playing) => new("Midnight City", "M83", Art(), playing, TimeSpan.FromSeconds(84), TimeSpan.FromSeconds(244), view.Clock.ToUniversalTime(), true, true, true);
    view.Track = Song(true); Run(0.15); Shot("p1-song-comes"); Run(1.5); Shot("p2-song-clean"); double clean = view.Goal.Width; s.Clean = false; Run(1); Shot("p3-song-not-clean"); double full = view.Goal.Width; s.Clean = true; s.SongTitle = true; Run(1);
    Check($"the battery makes room while music plays ({calm} {clean} {full})", clean < full);
    view.Track = Song(false); Idle(1); double pause = view.Goal.Width; Idle(2.5); Check("and only comes back after a moment", view.Goal.Width == calm && pause != calm); Shot("p4-back");
    s.Middle = Slot.Battery; s.Right = Slot.Nothing; view.Track = Song(true); Run(1.5); Shot("p5-battery-middle"); s.Middle = Slot.Clock; s.Right = Slot.Battery; view.Track = null; Run(3);
    view.Open = true; Go(Page.Home, "p6-home-weather"); Check("the weather at home leads to its town", view.HitTest(180, 80).What == Do.Weather); view.GoWeather(); Run(1); Check("in the settings", Settings.Groups[view.Group] == "Pages" && view.Page == Page.Settings);
    view.Weather = null; Go(Page.Home, "p7-home-no-town"); s.Town = "x"; Run(1); Shot("p8-home-weather-late"); view.Weather = new(-12, 95, true, "x") { Rain = start.ToUniversalTime().AddMinutes(40) }; view.Track = Song(true); Run(1.5); Shot("p9-home-rain-song"); view.Track = null; s.Town = ""; view.Weather = new(57, 2, true, "x"); Run(1);
    fits = true;
    for (int face = 0; face < Text.Families.Length; face++) { s.Font = face; Run(0.6, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot($"q0-home-{Text.Families[face]}"); }
    Go(Page.Quick, "q1-pixel-controls"); s.Font = 5; Go(Page.Timer, "q1-narrow-timer"); s.Font = 1; Go(Page.Calendar, "q1-rounded-calendar"); s.Font = 0; Go(Page.Home, "q1-back");
    s.ClockFont = 6; s.DateFont = 4; s.ClockWeight = 0; s.Seconds = 1; s.Hours = 2; s.ClockColour = true; s.Accent = Look.Own; Run(0.8); Shot("q2-mixed"); view.Open = false; Run(0.15); Shot("q3-closing"); Run(1.2); Shot("q4-mixed-closed");
    Check("seconds only at home", !view.TicksOn && view.Goal.Width <= calm + 24); view.Open = true; Run(1); Check("and they tick there", view.TicksOn);
    s.Seconds = 2; for (int face = 1; face <= Text.Families.Length; face++) { s.ClockFont = face; for (int w = 0; w < 3; w++) { s.ClockWeight = w; Run(0.4, () => { if (n++ % 6 == 0) fits &= Fits(); }); if (w != 1) Shot($"q5-{Text.Families[face - 1]}-{w}"); } }
    view.Open = false; Run(1.2); Shot("q6-seconds-closed"); Check("always means always", view.TicksOn); Check("every font stays inside", fits);
    for (int d = 0; d < 4; d++) { s.Left = Slot.Date; s.DateAs = d; Run(1); Shot($"q7-date-{d}"); }
    view.Settings = s = new() { Made = 3 }; view.Open = true; view.Go(Page.Settings);
    foreach (var name in new[] { "Look", "Fonts", "Closed", "Pages" }) { view.GoGroup(Array.IndexOf(Settings.Groups, name)); Run(1.2, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot("r0-" + name.ToLowerInvariant()); }
    view.GoGroup(0); Run(1);
    int size = Settings.Find("Size"), own = Settings.Find("Your own color"), round = Settings.Find("Corners"), through = Settings.Find("Tint");
    float RowY(int row) => 90 + 64 + row * 36 + 16;
    Check("a slider can be held", view.HitTest(60, RowY(0)) == new Hot(Do.Slide, size) && view.HitTest(100, RowY(2)) == new Hot(Do.Slide, own) && view.HitTest(186, RowY(2)).What == Do.Pipette);
    view.Pressed = new(Do.Slide, size); view.SlideTo(size, view.SpotOf(Do.Slide, size)!.Value.Right); Run(0.6); Shot("r1-size-held"); Check("the size waits until it's let go", s.Size == 100); view.Pressed = default; view.SlideEnd(); Check("and is there then", s.Size == 150 && s.Scale == 1.5); s.Size = 100;
    { var bar = view.SpotOf(Do.Slide, own)!.Value; view.SlideTo(own, bar.MidX); int middle = s.Own; view.SlideTo(own, bar.Left + bar.Width * 0.75); Check($"a color of their own is used right away ({middle:X6} {s.Own:X6})", s.Accent == Look.Own && middle >> 16 < 120 && (middle >> 8 & 255) > 200 && (middle & 255) > 200 && s.Own >> 16 > 120 && (s.Own & 255) > 240 && (s.Own >> 8 & 255) < 120); } Run(0.6); Shot("r2-own-color");
    s.Surface = 3; view.SlideTo(round, -500); view.SlideTo(through, 900); Run(0.6); Shot("r3-square-through"); Check("sliders end where they end", s.Corners == 0 && s.Tint == 100); view.Open = false; Run(1.2); Shot("r4-through-closed"); s.Shape = 1; s.Corners = 100; Run(1); Shot("r5-through-island"); view.Open = true; Go(Page.Home, "r6-through-home"); s.Shape = 0; (s.Surface, s.Tint) = (0, 0);
    s.Own = 0x101010; Check("too dark a color is made lighter", s.OwnColour.Red > 140); s.Own = 0x57CFFF;
    view.Go(Page.Settings); view.GoGroup(Array.IndexOf(Settings.Groups, "Closed")); Run(1); view.Wheel(-3); Run(1); view.Pointer = (100, RowY(8) - (float)Math.Min(216, 1000)); Run(1.2); Shot("r7-pretend"); view.Pointer = null; Run(1.5);
    view.Go(Page.Home); Run(2); Check("nothing moves after all that", !view.Moving && !view.Dancing);
    var older = System.Text.Json.JsonSerializer.Deserialize<Settings>("""{"Made":2,"Size":2,"Corners":2,"Left":6,"Middle":1,"Right":3,"Buddy":true,"Town":"Springfield","Wears":3,"BuddyColour":2,"Profiles":[{},{"Values":{"Size":0,"Corners":1,"Left":6,"Right":4,"Buddy on the home page":1}}]}""")!;
    older.Renew(); Check("an older file keeps its size and corners, and its buddy is weather now", older is { Size: 120, Corners: 36, Left: Slot.Weather, Renewed: false });
    var bare = new Settings { Made = 2, Left = Slot.Gone }; bare.Renew(); Check("without a town it leaves nothing", bare.Left == Slot.Nothing);
    var sun = new Settings { Made = 11, SunrisePopup = false }; sun.Renew(); var dark = new Settings { Made = 11, SunrisePopup = false, SunsetPopup = false }; dark.Renew();
    Check("one switch for sunrise and sunset, and off stays off", sun is { SunrisePopup: true, SunsetPopup: true } && dark is { SunrisePopup: false, SunsetPopup: false } && !sun.Tells(SunTurn.Dawn));
    Check("blue, green, yellow and red are what the light shows", (new Settings().GlowBusy, new Settings().GlowDone, new Settings().GlowAsk, new Settings().GlowFail) == (5, 4, 3, 1));
    older.Size = 86; older.Renew(); Check("and only once", older.Size == 86);
    view = new NotchView { Clock = start, Power = new(82, false, 9000) }; view.Open = true; view.Go(Page.Welcome); view.SetupAsks = [Permissions.Notifications]; for (int i = 1; i <= 3; i++) { view.WelcomeStep = i; Run(0.12); if (i == 3) Shot("r8-setup-between"); Run(1.2, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot($"r8-setup-{i}"); }
    Check("the setup and the previews stay inside", fits);
}
// ---- 1.4: names of the tabs, the glance on the home page, titles, and how it went ----
{
    view = new NotchView { Clock = start, Power = new(82, false, 9000) }; Run(2); Shot("f0-default");
    Check("only the time from the start", view.Settings.Rest == 0); view.Settings.Rest = 2; Run(1);
    var old = new Settings { Left = Slot.Clock, Middle = Slot.Date, Right = Slot.Battery }; old.Renew();
    var own = new Settings { Left = Slot.Weather }; own.Renew(); var twice = new Settings { Made = 2, Left = Slot.Clock, Middle = Slot.Date }; twice.Renew();
    Check("old defaults make way, choices stay", old is { Rest: 0, Renewed: true } && own is { Left: Slot.Weather } && twice is { Left: Slot.Clock, Renewed: false });
    double Clocked()
    {
        const int k = 4; using var b = new SKBitmap(new SKImageInfo(540 * k, 40 * k)); using var g = new SKCanvas(b);
        g.Clear(SKColors.Black); g.Scale(k); g.Translate(270, 0); view.Draw(g);
        int lo = int.MaxValue, hi = -1;
        for (int x = (270 - 22) * k; x < (270 + 22) * k; x++) for (int y = 6 * k; y < 26 * k; y++) if (b.GetPixel(x, y).Red > 150) { lo = Math.Min(lo, x); hi = Math.Max(hi, x); }
        return (lo + hi + 1) / 2.0 / k - 270;
    }
    double before = Clocked(), quiet = view.Goal.Width; fits = true;
    view.Track = new("Midnight City", "M83", Art(), true, TimeSpan.FromSeconds(84), TimeSpan.FromSeconds(244), view.Clock.ToUniversalTime(), true, true, true); Run(0.12, () => fits &= Fits()); Shot("f1-song-comes"); Run(1.5); Shot("f1-song");
    view.Settings.SongClock = true; Run(1.5); double during = Clocked(); Check($"the title of what plays shows, and the time goes beside the bars ({before:0.0} {quiet} {view.Goal.Width})", view.Goal.Width > quiet && Math.Abs(before) < 1 && Fits()); view.Settings.SongClock = false;
    view.Track = view.Track with { Title = "A very long title of a video that somebody put online (Official Video) [4K]" }; Run(1.5); Shot("f2-long-song"); Check("a long one stays in its room", view.Goal.Width <= 420);
    Run(1.6); Shot("f2-glide-1"); Run(1.5); Shot("f2-glide-2"); Run(4.9); Shot("f2-glide-3"); Check("and glides by", view.Dancing && view.Extent.Width - view.Goal.Width < 60);
    {
        view.Track = view.Track with { Playing = false }; view.Open = true; view.Go(Page.Music); Run(1.5); Shot("f2-glide-home"); bool rested = false, went = false; double before2 = 0; bool even = true;
        // As in the real program: drawn only when it says that it moves, also after a rest.
        for (double t = 0; t < 45;) { bool go = view.Moving || view.Dancing; double d = go ? 1 / 60.0 : Math.Min(0.06, view.Until + 0.005); view.Pass(d); if (go) { view.Move(d); Paint(); went |= rested; } else rested = true; t += d; if (Math.Abs(t - 4.5) < 0.01) Shot("f2-glide-home-2"); }
        for (double t = 0; t < 12; t += 0.01) { double p = NotchView.Glided(t, 200, 200 / 27.0 + 0.8); even &= p >= before2 && p - before2 < 0.28; before2 = p; }
        Check("it rests, sets off again by itself, and never jumps", rested && went && even && before2 == 200);
        view.Calm = true; Run(0.1); Shot("f2-glide-calm"); Run(0.1); Check("without animations it stands still", !view.Moving && !view.Dancing); view.Calm = false;
        view.Track = view.Track with { Playing = true, Title = "A short one", Artist = "Somebody" }; Run(1.5); view.Track = view.Track with { Playing = false }; Run(1.5); Check("a short one doesn't move", !view.Moving && !view.Dancing); view.Track = view.Track with { Playing = true, Title = "A very long title of a video that somebody put online (Official Video) [4K]" }; view.Open = false; Run(1.5);
    }
    view.Gadgets = [new("AirPods Pro", "headphones", 82)]; Run(1.5); Shot("f3-song-device"); view.Timer.Start(view.Clock.ToUniversalTime()); Run(1); Shot("f3-song-timer"); view.Timer.Reset();
    view.Settings.Middle = Slot.Nothing; view.Settings.Left = Slot.Clock; Run(1); Shot("f3-song-no-middle"); view.Settings.Middle = Slot.Clock; view.Settings.Left = Slot.Date;
    view.Open = true; Go(Page.Home, "f4-home-song"); view.Track = null; view.Gadgets = []; Go(Page.Home, "f5-home");
    view.Weather = new(12, 2, true, "Springfield"); view.Settings.ClaudeCode = true; Go(Page.Home, "f6-home-limits-off"); Check("no Claude limit on the home page", view.Can(Do.Glance, 0)); for (int c = 0; c < 2; c++) { view.Go(Page.Home); view.FollowCard(c); Check($"its card {c + 1} is about something else", view.Page is not (Page.Claude or Page.Home)); }
    view.Limits = [new("Claude", 42, view.Clock.ToUniversalTime().AddHours(2), 63, null)]; view.Settings.HomeWeather = false; Go(Page.Home, "f7-home-no-weather"); view.Settings.HomeWeather = true;
    view.FollowCard(1); Check("a card leads to its page", view.Page == Page.Quick); view.Go(Page.Home); Run(1);
    CultureInfo.CurrentCulture = new CultureInfo("de-DE"); view.Clock = new(2026, 9, 30, 22, 48, 0); Run(1); Shot("f8-home-german"); CultureInfo.CurrentCulture = new CultureInfo("en-US"); view.Clock = start; Run(1);
    const double Row = 26; Hot TabUnder(double x) => view.HitTest(x, Row); double quick = view.TabAt(Page.Quick), tray = view.TabAt(Page.Tray), days = view.TabAt(Page.Calendar);
    Check("the music and the controls come right after home", TabUnder(quick) == new Hot(Do.Page, (int)Page.Quick) && view.TabRow[1] == Page.Music && view.TabRow[2] == Page.Quick && quick < tray && tray < days);
    view.Pointer = (quick, Row); Paint(); Run(0.1); Shot("g0-name-not-yet"); Run(0.25); Shot("g1-name-coming"); Run(0.6, () => fits &= Fits()); Shot("g2-name"); Check("and rests once it's there", !view.Moving);
    double aside = view.TabAt(Page.Tray); Check("the next ones make room", aside > tray + 40 && view.TabAt(Page.Calendar) > days + 40 && TabUnder(aside - 25) == new Hot(Do.Page, (int)Page.Quick) && TabUnder(aside) == new Hot(Do.Page, (int)Page.Tray));
    view.Pointer = (aside, Row); Paint(); Run(0.07); Shot("g3-name-gliding"); Run(0.6); Shot("g4-name-tray"); Check("one that slides back under the pointer stays the one", Math.Abs(view.TabAt(Page.Tray) - tray) < 1 && TabUnder(aside) == new Hot(Do.Page, (int)Page.Tray)); view.Pointer = (view.TabAt(Page.Settings), Row); Run(0.7); Shot("g5-name-settings"); view.Pointer = (view.TabAt(Page.Home), Row); Run(0.7); Shot("g6-name-home");
    view.InUse = ("", "Zoom"); view.Go(Page.Find); view.Pointer = (0, 100); Run(1); Shot("g7-with-mic"); view.Pointer = (view.TabAt(Page.Find), Row); Run(0.8); Shot("g8-name-last"); view.Pointer = (view.MicAt, Row); Run(0.1); view.Pointer = (view.MicAt + 7, Row); Run(0.8, () => fits &= Fits()); Shot("g9-name-mic"); view.InUse = default; view.Go(Page.Home);
    view.Pointer = (0, 100); Run(1.2); Check("names stay inside, and leave again", fits && !view.Moving); view.Pointer = null; view.Open = false; Run(1);
    var state = new ClaudeState(); var at = view.Clock.ToUniversalTime();
    ClaudeEvent Tells(string name, string detail, double ago) => new("s", "website", name, "", detail, "", at.AddSeconds(-ago));
    state.Feed(Tells("UserPromptSubmit", "", 9)); view.Sessions = state.Sessions(at); Run(1.2); Shot("h0-working");
    Check("knows when it failed, and why", state.Feed(Tells("StopFailure", "rate_limit", 5)) is { Doing: Doing.Failed, Line: "Reached the limit of the plan" }); view.Sessions = state.Sessions(at); view.Sigh();
    view.ShowAlert(new("", "Claude failed in website", view.Sessions[0].Line, "session:s", null, "x", Tone: view.Tone(Doing.Failed)), 6); Run(1); Shot("h1-failed");
    var good = state.Feed(Tells("Stop", "All 41 tests pass now. I changed three files.", 1))!; view.Sessions = state.Sessions(at); view.Cheer(); Idle(8); view.Cheer();
    view.Settings.Few = false;
    view.ShowAlert(new("", "Claude is done with website", good.Line, "session:s", null, "tick", Tone: view.Tone(good.Doing)), 6); Run(1); Shot("h2-finished"); Idle(8); view.Sessions = [good with { At = view.Clock.ToUniversalTime() }]; Idle(2); Shot("h4-light-done"); bool lit = view.LightOut; Idle(400); Check("the light goes out by itself", lit && !view.LightOut && !view.Moving && !view.Dancing); view.Sessions = [good with { Doing = Doing.Failed, At = view.Clock.ToUniversalTime() }]; Idle(2); Shot("h5-light-failed"); view.Sessions = [good with { Doing = Doing.Asking, At = view.Clock.ToUniversalTime() }]; Idle(2); Shot("h6-light-asking"); view.Track = new("Midnight City", "M83", Art(), true, TimeSpan.FromSeconds(84), TimeSpan.FromSeconds(244), view.Clock.ToUniversalTime(), true, true, true); view.Sessions = [good with { Doing = Doing.Working, Agent = "Codex", At = view.Clock.ToUniversalTime() }]; Idle(2); Shot("h7-light-song"); view.Track = null; view.Sessions = [good with { Doing = Doing.Failed, At = view.Clock.ToUniversalTime() }]; Idle(3); bool on = view.LightOut; view.Open = true; Idle(2); view.Open = false; Idle(2); Check("or once it has been looked at", on && !view.LightOut); at = view.Clock.ToUniversalTime();
    view.Sessions = [new("a", "shop", Doing.Asking, "Needs your OK", at), new("b", "website", Doing.Failed, "Reached the limit of the plan", at.AddMinutes(-4)), new("c", "notes", Doing.Done, "Your notes are sorted by month now.", at.AddMinutes(-9))];
    view.Open = true; Go(Page.Claude, "h3-states"); view.Open = false; Run(1);
}
// ---- 1.4: the bubble, stopwatch, reminders, mirror, controls and real sound ----
{
    CultureInfo.CurrentCulture = new CultureInfo("en-US");
    view = new NotchView { Clock = start, Power = new(82, false, 9000) }; fits = true; DateTime Utc() => view.Clock.ToUniversalTime(); Run(1.5);
    view.Timer.Start(Utc()); Run(1); Shot("i0-timer-alone"); double alone = view.Extent.Width - view.Goal.Width;
    view.Track = new("Midnight City", "M83", Art(), true, TimeSpan.FromSeconds(84), TimeSpan.FromSeconds(244), Utc(), true, true, true);
    Run(0.1, () => fits &= Fits()); Shot("i1-splitting"); Run(0.12, () => fits &= Fits()); Shot("i2-splitting"); Run(1.5, () => fits &= Fits()); Shot("i3-split");
    Check("a second thing gets its own bubble", view.Extent.Width - view.Goal.Width > alone + 40 && fits);
    view.Pointer = (view.Goal.Width / 2 + 34, 16); bool over = view.OverBubble; view.Pointer = (0, 16); Check("and can be pointed at", over && !view.OverBubble); view.Pointer = null;
    view.Settings.Shape = 1; Run(1, () => fits &= Fits()); Shot("i4-split-island"); view.Settings.Shape = 0; Run(1);
    view.Track = null; Run(0.1, () => fits &= Fits()); Shot("i5-joining"); Run(1.5); Shot("i6-joined"); Check("it goes back in", Math.Abs(view.Extent.Width - view.Goal.Width - alone) < 1 && fits);
    view.Watch.Start(Utc()); Run(75); Shot("i7-both"); view.Timer.Reset(); Run(1.5); Shot("i8-watch-alone"); Check("the stopwatch counts", Math.Abs(view.Watch.Time(Utc()).TotalSeconds - 76.5) < 0.1);
    view.Watch.Round(Utc()); Run(12.3); view.Watch.Round(Utc()); Run(3); view.Open = true; view.TimerMode = 1; Go(Page.Timer, "j0-stopwatch"); Check("and moves while it's looked at", view.Dancing);
    view.Watch.Pause(Utc()); Run(1); var held = view.Watch.Time(Utc()); Run(2); Check("until it's paused", view.Watch.Time(Utc()) == held && !view.Dancing && !view.Moving);
    view.TimerMode = 2; Run(0.12, () => fits &= Fits()); Shot("j1-turning"); Run(1); Shot("j2-no-reminders");
    view.Remind.Focused = true; view.Remind.Type("remind me to call home at 5"); Run(0.6); Shot("j3-typing"); Check("the button is where it's drawn", view.HitTest(180, 106).What == Do.AddReminder && view.HitTest(-150, 106).What == Do.Remind);
    view.Remind.Text = "water the plants and also the ones that are on the balcony"; view.Remind.End(); view.RemindIn = 3; Run(0.6); Shot("j4-typing-long"); view.Remind.Focused = false; view.Remind.Text = "";
    view.Settings.Reminders = [new("Take the pizza out", Utc().AddMinutes(-1), true), new("Call home", Utc().AddMinutes(40)), new("Hand in the essay about the French Revolution, all of it", Utc().AddHours(14)), new("Buy a present", Utc().AddDays(3))];
    Run(1); Shot("j5-reminders"); Check("can be ticked off", view.HitTest(-182, 188) == new Hot(Do.TickOff, 0) && fits); view.TimerMode = 0; Run(1); Shot("j6-timer"); Go(Page.Home, "j7-home-reminder");
    view.Volume = (0.6, false); view.Load = (0.23, 0.61); Go(Page.Quick, "k0-controls-few"); view.Brightness = 0.7; view.Wifi = true; view.Network = "Home network 5 GHz"; view.BluetoothOn = true; view.Gadgets = [new("AirPods Pro", "headphones", 82)]; view.InUse = ("Zoom", "Zoom");
    Run(0.1, () => fits &= Fits()); Shot("k1-controls-coming"); Run(1.2, () => fits &= Fits()); Shot("k2-controls"); Check("brightness and Wi-Fi are where they're drawn", view.Shows(Do.Brightness) && view.Shows(Do.Volume) && view.Shows(Do.Wifi) && view.Shows(Do.Bluetooth) && fits);
    view.Settings.Accent = 5; view.Wifi = false; view.Network = ""; Run(1); Shot("k3-controls-blue"); view.Settings.Accent = 0; view.InUse = default;
    Go(Page.Mirror, "l0-mirror-starting"); view.Reflection = Art(); Run(1); Shot("l1-mirror"); view.Reflection = null; view.MirrorTrouble = "Another app is using the camera"; Run(1); Shot("l2-mirror-busy"); Check("the mirror rests without a picture", !view.Moving && !view.Dancing && view.HitTest(190, 296).What == Do.Back);
    Go(Page.Quick, "n0-controls"); view.Apps = [new("c:/game", "A game", 0.35, false, true)]; Check("holding the volume shows each app right there", view.GrowApps()); Run(1); Shot("n0-apps-grown"); Check("with a way back", view.Can(Do.AppVolume, 0) && view.Can(Do.AppMute, 0) && view.Can(Do.Apps, 0) && !view.Can(Do.Volume)); view.AppsOpen = false; Run(1); Check("and then the page is as before", view.Can(Do.Volume) && !view.Can(Do.Apps));
    var usual = view.Settings.Keys; view.Settings.Keys = ["sound"]; Run(1); Check("and a button for it can be put on the page", view.Can(Do.Mixer)); view.Settings.Keys = usual;
    view.Apps = null; Go(Page.Mixer, "n1-apps-looking"); view.Apps = []; Run(1); Shot("n2-apps-none"); Check("a page inside another keeps its tab", fits && view.HitTest(190, 155).What == Do.Back);
    view.Apps = [new("c:/spotify", "Spotify", 0.8, false, true, Art()), new("c:/game", "A game with quite a long name", 0.35, false, true)]; Run(0.1, () => fits &= Fits()); Shot("n3-apps-coming"); Run(1, () => fits &= Fits()); Shot("n4-apps-two");
    view.Apps = [.. view.Apps, new("c:/discord", "Discord", 1, false, false, Art()), new("", "System sounds", 0.5, true, false), new("c:/chrome", "Google Chrome", 0, false, false), new("c:/zoom", "Zoom", 0.6, false, false), new("c:/obs", "OBS Studio", 0.9, false, false)]; Run(1, () => fits &= Fits()); Shot("n5-apps-many");
    Check("each app has a slider and a picture to click", fits && view.HitTest(60, 71) == new Hot(Do.AppVolume, 0) && view.HitTest(-186, 113) == new Hot(Do.AppMute, 1) && Math.Abs(NotchView.AppVolumeAt(65) - 0.5) < 0.01);
    view.Wheel(-9); Run(1, () => fits &= Fits()); Shot("n6-apps-scrolled"); Check("the last apps can be reached", view.HitTest(60, 71) == new Hot(Do.AppVolume, 2) && view.HitTest(60, 239) == new Hot(Do.AppVolume, 6) && fits);
    view.Pointer = (60, 71); Run(0.5); Idle(3); Check("the apps rest when nothing changes", !view.Moving); view.Pointer = null;
    view.Apps = [new("c:/game", "Game", 0.35, true, true)]; Run(1, () => fits &= Fits()); Shot("n7-apps-one"); Check("fewer apps scroll back", view.HitTest(60, 71) == new Hot(Do.AppVolume, 0) && fits);
    AppVolume One(string id, double level, bool plays = false) => new(id, id, level, false, plays);
    string Ids(List<AppVolume> l) => string.Join(" ", l.Select(x => x.Id + x.Level.ToString(CultureInfo.InvariantCulture)));
    Check("those that play come first", Ids(AppVolume.Merge(null, [One("b", 1), One("a", 1), One("z", 1, true)], null)) == "z1 a1 b1");
    Check("and then nothing changes places", Ids(AppVolume.Merge([One("z", 1), One("gone", 1), One("a", 1)], [One("a", 0.5, true), One("new", 1), One("z", 0.2)], null)) == "z0.2 a0.5 new1");
    Check("a slider that is held isn't pulled back", Ids(AppVolume.Merge([One("a", 0.3)], [One("a", 0.9)], "a")) == "a0.3");
    Check("copied words keep their lines", Scan.Tidy([" Hello  there ", "", "second line"]) == "Hello  there\nsecond line");
    Check("Chinese and Japanese lose the made-up spaces", Scan.Tidy(["今 日 は いい 天 気 です 。 OK go", "한국어 문장"]) == "今日はいい天気です。 OK go\n한국어 문장");
    Check("pictures get larger, but never too large", Scan.Scale(300, 40, 10000) == 2 && Scan.Scale(3840, 2160, 10000) == 1 && 3840 * Scan.Scale(3840, 2160, 2600) + 2 * Scan.Edge <= 2600.01 && 1500 * Scan.Scale(1500, 90, 2600) + 2 * Scan.Edge <= 2600.01);
    view.Open = false; Run(1); view.ShowAlert(new("", "Text copied", "The quick brown fox jumps over the lazy dog and runs off", "copied:", null, "copy"), 4); Run(1); Shot("n8-copied"); view.DropAlert(); Run(1);
    view.Open = false; view.Track = new("Midnight City", "M83", null, true, TimeSpan.FromSeconds(84), TimeSpan.FromSeconds(244), Utc(), true, true, true); view.Watch.Reset(); Run(2);
    Check("asks to hear the music only while the bars show", view.WantsBeat); view.Beat = [0.9f, 0.1f, 0.6f, 0.2f, 0.3f]; Run(1.5); Shot("m0-bars"); view.Open = true; Check("and not while it's open", !view.WantsBeat); view.Open = false; view.Beat = new float[5]; Run(6); Shot("m1-bars-unheard"); view.Beat = null;

    var noon = new DateTime(2026, 12, 24, 12, 30, 0);
    string Reads(string typed) { var (t, w) = Reminder.Read(typed, noon); return t + "|" + (w is { } x ? x.ToString("dd HH:mm", CultureInfo.InvariantCulture) : "-"); }
    foreach (var (typed, want) in new[] { ("call home at 5", "Call home|24 17:00"), ("pizza in 20 minutes", "Pizza|24 12:50"), ("remind me to stretch in an hour", "Stretch|24 13:30"), ("gym tomorrow at 7am", "Gym|25 07:00"), ("gym tomorrow 6:30", "Gym|25 18:30"), ("tomorrow buy milk", "Buy milk|25 09:00"),
        ("at 9:15 standup", "Standup|24 21:15"), ("at 12:15 lunch", "Lunch|25 12:15"), ("film tonight at 8", "Film|24 20:00"), ("train 14:05", "Train|24 14:05"), ("buy 3 apples", "Buy 3 apples|-"), ("5pm", "Reminder|24 17:00"), ("meet at 13pm", "Meet at 13pm|-"), ("half an hour", "Half an hour|-"), ("nap in half an hour", "Nap|24 13:00"), ("report in 2 days", "Report|26 12:30"), ("", "Reminder|-"), ("at 99", "At 99|-"), ("call at \u0665", "Call at \u0665|-"), ("film tonight at 12", "Film|25 00:00") })
        Check($"reads \"{typed}\": {Reads(typed)}", Reads(typed) == want);
    Check("knows an old Claude Code", !Claude.NewEnough("2.1.70 (Claude Code)\n") && Claude.NewEnough("2.1.78 (Claude Code)") && Claude.NewEnough("'claude' is not recognized"));
    var quietly = new ClaudeState(); ClaudeEvent Told(string name, string kind, double ago) => new("s", "p", name, "", "", kind, Utc().AddSeconds(-ago)); quietly.Feed(Told("StopFailure", "", 90)); quietly.Feed(Told("Notification", "idle_prompt", 20)); Check("a minute later it still failed", quietly.Sessions(Utc())[0].Doing == Doing.Failed);
    view.ShowAlert(new("", "Tea", "Reminder", "reminder:", null, "bell"), 12); Run(0.5); view.NoteVolume(); view.Note("Song"); Check("a reminder isn't pushed away", view.Alert?.Title == "Tea"); view.Note("Time's up", true); Check("except by a timer", view.Alert == null);
    view = new NotchView { Clock = start, Power = default }; Run(1.5); Shot("m2-no-battery");
}
// ---- 1.3: search and answers, lyrics, dropped files, updates ----
{
    view = new NotchView { Clock = start, Power = new(82, false, 9000), CanAsk = true };
    view.Settings.Left = Slot.Clock; view.Settings.Middle = Slot.Date; view.Settings.Right = Slot.Battery;
    Run(1.5); Shot("c0-date-middle");
    double Middle()
    {
        // The middle of what is drawn between the outer two slots.
        var (w, h) = view.Extent; const int k = 4;
        using var b = new SKBitmap(new SKImageInfo(540 * k, 60 * k)); using var g = new SKCanvas(b);
        g.Clear(SKColors.Black); g.Scale(k); g.Translate(270, 0); view.Draw(g);
        int lo = int.MaxValue, hi = -1;
        for (int x = (270 - 38) * k; x < (270 + 38) * k; x++) for (int y = 6 * k; y < 26 * k; y++) if (b.GetPixel(x, y).Red > 150) { lo = Math.Min(lo, x); hi = Math.Max(hi, x); }
        return (lo + hi + 1) / 2.0 / k - 270;
    }
    double plain = Middle(); view.Gadgets = [new("Buds", "headphones", 82)]; Idle(4); double beside = Middle(); Shot("c1-date-device");
    view.InUse = ("Zoom", "Zoom"); Idle(4); double more = Middle(); Shot("c2-date-device-mic");
    Check($"the date is in the middle ({plain:0.0} {beside:0.0} {more:0.0})", Math.Abs(plain) < 1 && Math.Abs(beside) < 1 && Math.Abs(more) < 1);
    view.InUse = default; view.Gadgets = [];

    fits = true;
    view.Open = true; Go(Page.Find, "c3-find-empty");
    view.Query.Focused = true;
    view.Query.Text = "spot"; view.Query.End();
    view.Results = [new("app", "Spotify", "App", "shell:AppsFolder\\Spotify") { Icon = Art() }, new("app", "Spot the Difference with a very long name that goes on", "App", "x"), new("file", "Spotlight shots.pptx", "Documents", "/x/a.pptx"), new("ask", "Ask Claude \"spot\"", "", "spot")];
    Run(1, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot("c4-find");
    Check("a result can be clicked", view.HitTest(0, 92 + 38 + 10) == new Hot(Do.Found, 1));
    view.Chosen = 2; Run(0.08); Shot("c5-find-moving"); Run(0.6);
    view.Results = [new("sum", "1,234.5", "Copy", "1234.5")]; view.Query.Text = "1000+234.5"; Run(0.6); Shot("c6-sum");
    view.Query.Text = new string('w', 80); view.Query.End(); Run(0.3); Shot("c7-long-question");
    view.Query.Text = ""; view.Results = [];
    view.Asked = "Why is the sky blue?"; view.Answering = Answering.Thinking; Run(0.5, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot("c8-thinking");
    Check("thinking keeps moving", view.Dancing);
    view.Answering = Answering.Writing; view.Answer = "Sunlight is a mix of colours. Air scatters the short, blue waves far more than the long, red ones, so blue reaches your eyes from every part of the sky."; Run(0.8, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot("c9-writing");
    view.Answer = string.Join("\n", Enumerable.Range(1, 30).Select(i => $"Line {i} of a long answer.")); view.Answering = Answering.Done; Run(1.2, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot("ca-long");
    view.Wheel(-99); Run(1); Shot("cb-long-end"); Check("a long answer scrolls, and can be copied", view.HitTest(-100, 131 + 19 * 11 + 8).What == Do.CopyAnswer && view.ScrollRoom(Page.Find) == 19 * 19);
    view.Answer = "Can't reach Claude. Is this PC online?"; view.Answering = Answering.Failed; view.ScrollToStart(Page.Find); Run(1); Shot("cc-failed");
    Check("search stays inside its window", fits); fits = true;
    view.Answering = Answering.No; view.Query.Focused = false; Run(1.5);
    Check("settles and stops drawing after that", !view.Moving && !view.Dancing);

    view.Settings.Lyrics = true;
    view.Track = new("A made-up song", "Nobody", Art(), true, TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(200), view.Clock.ToUniversalTime(), true, true, true);
    view.Sung = null; Go(Page.Music, "d0-lyrics-looking");
    view.Sung = Lyrics.Parse("[ti:x]\n[00:04.00]Paper boats go down the street\n[00:09.50]Somebody left the lights on for the rain\n[00:12.00][00:20.00]And every window hums a very long and winding little tune that never ends\n[00:15.00]\n[00:30.5]Last line");
    Run(0.6); Shot("d1-lyrics"); Run(2.2, () => { if (n++ % 6 == 0) fits &= Fits(); }); Shot("d2-lyrics-next"); Run(4.7); Shot("d3-lyrics-long");
    Check("reads the times of a line", view.Sung.Count == 6 && view.Sung[^1] is { At: 30.5, Words: "Last line" } && view.Sung[4].Words.StartsWith("And every"));
    Check("lyrics button is where it's drawn", view.Shows(Do.Lyrics)); Check("lyrics stay inside the window", fits); fits = true;
    view.Meetings = [new("Standup", view.Clock.ToUniversalTime().AddMinutes(8), view.Clock.ToUniversalTime().AddMinutes(38), "https://meet.google.com/x")]; Run(1); Shot("d4-lyrics-meeting"); view.Meetings = [];
    view.Sung = []; Run(0.6); Shot("d5-no-lyrics"); view.Track = null;
    var (title, artist) = Lyrics.Clean("Nice Song (Official Video)", "Some BandVEVO"); Check($"cleans up names: {title} / {artist}", title == "Nice Song" && artist == "Some Band");

    view.Choices = Converter.Choices(["/a/b.png", "/a/c.jpg"], true); view.DropOver = 2; view.Dropping = true; Go(Page.Shelf, "e0-drop-pictures");
    view.Choices = Converter.Choices(["/a/b.docx"], true); view.DropOver = 1; Run(0.6); Shot("e1-drop-file"); Check("four choices for pictures, two for the rest", Converter.Choices(["/a/b.png"], true).Count == 4 && view.Choices.Count == 2 && view.ChoiceAt(150) == 1 && Converter.Choices(["/a/b.png"], false).Count == 1);
    view.Dropping = false; Run(1); Shot("e2-shelf-after"); Check("dropping stays inside the window", fits);

    var dir = Directory.CreateTempSubdirectory("notch").FullName; var spare = Directory.CreateDirectory(Path.Combine(dir, "spare")).FullName;
    var big = Path.Combine(dir, "big.png");
    using (var b = new SKBitmap(3000, 2000)) { using (var g = new SKCanvas(b)) { g.Clear(SKColors.Navy); using var p = new SKPaint { Shader = SKShader.CreatePerlinNoiseFractalNoise(0.02f, 0.02f, 4, 1) }; g.DrawPaint(p); using var o = new SKPaint { Color = SKColors.Navy.WithAlpha(120) }; g.DrawPaint(o); } using var f2 = File.Create(big); b.Encode(f2, SKEncodedImageFormat.Png, 100); }
    var was = File.ReadAllBytes(big);
    var small = Converter.Run(DropDo.Shrink, [big], spare); using (var c = SKCodec.Create(small.Made[0])) Check($"makes a picture smaller: {small.Words}", c.Info.Width == 2048 && new FileInfo(small.Made[0]).Length < was.Length);
    var jpg = Converter.Run(DropDo.Convert, [big], spare); Check("makes a JPG", jpg.Made[0].EndsWith("big.jpg") && File.Exists(jpg.Made[0]));
    var again = Converter.Run(DropDo.Convert, [big], spare); Check("never writes over a file", again.Made[0] != jpg.Made[0]);
    var zip = Converter.Run(DropDo.Zip, [big, spare, jpg.Made[0]], spare); using (var z = System.IO.Compression.ZipFile.OpenRead(zip.Made[0])) Check($"zips: {string.Join(" ", z.Entries.Select(e => e.FullName))}", z.Entries.Any(e => e.FullName == "big.png"));
    Check("leaves the original alone", File.ReadAllBytes(big).AsSpan().SequenceEqual(was));
    Directory.Delete(dir, true);

    Check("sums", Finder.Sum("12*(3+4)") == "84" && Finder.Sum("hello") == null && Finder.Sum("2026") == null && Finder.Sum("1/0") == null);
    List<Found> apps = [new("app", "Visual Studio Code", "App", "a"), new("app", "Calculator", "App", "b"), new("app", "Google Chrome", "App", "c"), new("app", "Codex", "App", "d")];
    Check("finds apps by their parts", Finder.Best(apps, "code", new Dictionary<string, int>(), 5).Take(2).Select(a => a.Open).Order().SequenceEqual(["a", "d"]) && Finder.Best(apps, "chr", new Dictionary<string, int>(), 5)[0].Open == "c" && Finder.Best(apps, "vsc", new Dictionary<string, int>(), 5)[0].Open == "a" && Finder.Best(apps, "zzz", new Dictionary<string, int>(), 5).Count == 0);

    string Release(string tag, string from, string sum) => $$"""{"tag_name":"{{tag}}","assets":[{"name":"notes.txt","browser_download_url":"x"},{"name":"FaceUnlockSetup.exe","browser_download_url":"{{from}}","digest":"{{sum}}"}]}""";
    Check("the normal edition leaves the one without AI alone", Updates.Read(Release("v1.4", "https://github.com/a/b/releases/download/v1.4/FaceUnlockSetup.exe", "sha256:" + new string('a', 64)).Replace("FaceUnlockSetup.exe", "FaceUnlockSetup-NoAI.exe"), "1.3.0", "a/b") == null);
    string good = "https://github.com/a/b/releases/download/v1.4/FaceUnlockSetup.exe", sha = "sha256:" + new string('a', 64);
    Check("takes a newer version from its own page only", Updates.Read(Release("v1.4", good, sha), "1.3.0", "a/b")?.Version == "1.4" && Updates.Read(Release("v1.3.0", good, sha), "1.3.0", "a/b") == null && Updates.Read(Release("v1.4", good.Replace("a/b", "c/d"), sha), "1.3.0", "a/b") == null && Updates.Read(Release("v1.4", good, ""), "1.3.0", "a/b") == null);

    // Claude, played by a small server on this machine.
    using var server = new System.Net.HttpListener(); server.Prefixes.Add("http://127.0.0.1:18765/"); server.Start();
    var bodies = new List<string>(); string mode = "ok";
    _ = Task.Run(async () =>
    {
        while (server.IsListening)
        {
            System.Net.HttpListenerContext c; try { c = await server.GetContextAsync(); } catch (Exception) { return; }
            using (var r = new StreamReader(c.Request.InputStream)) bodies.Add(await r.ReadToEndAsync());
            if (mode == "401") { c.Response.StatusCode = 401; c.Response.ContentType = "application/json"; await c.Response.OutputStream.WriteAsync("""{"type":"error","error":{"type":"authentication_error","message":"invalid x-api-key"}}"""u8.ToArray()); c.Response.Close(); continue; }
            c.Response.ContentType = "text/event-stream";
            var stop = mode == "refusal" ? "refusal" : "end_turn";
            string[] events = ["""{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","model":"claude-opus-5-6","content":[],"stop_reason":null,"stop_sequence":null,"usage":{"input_tokens":9,"output_tokens":1}}}""",
                """{"type":"content_block_start","index":0,"content_block":{"type":"thinking","thinking":"","signature":""}}""", """{"type":"content_block_delta","index":0,"delta":{"type":"signature_delta","signature":"c2ln"}}""", """{"type":"content_block_stop","index":0}""",
                """{"type":"content_block_start","index":1,"content_block":{"type":"text","text":""}}""", """{"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":"Because of "}}""", """{"type":"content_block_delta","index":1,"delta":{"type":"text_delta","text":"scattering."}}""", """{"type":"content_block_stop","index":1}""",
                "{\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"" + stop + "\",\"stop_sequence\":null},\"usage\":{\"output_tokens\":7}}", """{"type":"message_stop"}"""];
            foreach (var e in events) { var kind = System.Text.Json.JsonDocument.Parse(e).RootElement.GetProperty("type").GetString(); await c.Response.OutputStream.WriteAsync(System.Text.Encoding.UTF8.GetBytes($"event: {kind}\ndata: {e}\n\n")); await c.Response.OutputStream.FlushAsync(); await Task.Delay(mode == "slow" ? 400 : 20); }
            c.Response.Close();
        }
    });
    var asks = new Answers("test", 0, "http://127.0.0.1:18765"); string got = "";
    var wrong = asks.Ask("Why is the sky blue?", s => got = s, default).Result; Check($"Claude answers: {got} {wrong}", wrong == null && got == "Because of scattering.");
    wrong = asks.Ask("And red?", s => got = s, default).Result; Console.WriteLine("       " + bodies[^1]);
    Check("the conversation goes along unchanged", wrong == null && bodies[^1].Contains("c2ln") && bodies[^1].Contains("Why is the sky blue?") && bodies[^1].Contains("\"fallbacks\":\"default\""));
    mode = "refusal"; Check("says when Claude won't", asks.Ask("x", _ => { }, default).Result == "Claude can't help with that one");
    mode = "401"; Check("says when the key is wrong", asks.Ask("x", _ => { }, default).Result?.StartsWith("The API key isn't right") == true);
    mode = "slow"; using (var stop = new CancellationTokenSource(700)) Check("can be stopped", asks.Ask("x", _ => { }, stop.Token).Result == "");
    server.Stop(); wrong = asks.Ask("x", _ => { }, default).Result; Check($"says when there's no connection: {wrong}", wrong?.StartsWith("Can't reach Claude") == true);
}
// ---- 1.10: the weather's own page, the graphics card and the drive, and disconnecting ----
{
    long day0 = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.FromHours(1)).ToUnixTimeSeconds(), hour0 = day0 + 17 * 3600;
    string List(IEnumerable<object> all) => "[" + string.Join(",", all.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture))) + "]";
    var hrs = Enumerable.Range(0, 24).ToList();
    string json = $$$"""{"utc_offset_seconds":3600,"current":{"temperature_2m":7.6,"apparent_temperature":4.2,"relative_humidity_2m":81,"wind_speed_10m":14.8,"weather_code":2,"is_day":0},"minutely_15":{"time":[],"precipitation":[]},"hourly":{"time":{{{List(hrs.Select(h => (object)(hour0 + h * 3600)))}}},"temperature_2m":{{{List(hrs.Select(h => (object)Math.Round(7 - 5 * Math.Sin(h / 7.0), 1)))}}},"weather_code":{{{List(hrs.Select(h => (object)new[] { 2, 3, 61, 80, 0, 0, 1, 71 }[h / 3]))}}},"is_day":{{{List(hrs.Select(h => (object)(h > 14 ? 1 : 0)))}}},"precipitation_probability":{{{List(hrs.Select(h => (object)(h is > 4 and < 12 ? 30 + h * 5 : 0)))}}}},"daily":{"time":{{{List(Enumerable.Range(0, 5).Select(d => (object)(day0 + d * 86400)))}}},"weather_code":[3,61,71,2,0],"temperature_2m_max":[9.1,6.4,1.8,3.9,7.2],"temperature_2m_min":[2.8,1.1,-4.3,-2.6,0.4],"precipitation_probability_max":[5,85,60,10,null],"sunrise":{{{List(Enumerable.Range(0, 5).Select(d => (object)(day0 + d * 86400 + 31500)))}}},"sunset":{{{List(Enumerable.Range(0, 5).Select(d => (object)(day0 + d * 86400 + 61000)))}}}}}""";
    var w = Weather.Now(json, "Springfield, Illinois");
    Check("reads the hours and days, in the town's own time", w.Hours.Count == 24 && w.Hours[0].At.Hour == 17 && w.Days.Count == 5 && w.Days[0].Date == new DateOnly(2026, 12, 23) && w.Days[2].Low == -4.3 && w.Days[4].Wet == null && w.Sets!.Value.Hour == 16 && w.Wind == "15 km/h" && w.Feels == 4.2);
    Check("a short answer still works", Weather.Now("""{"current":{"temperature_2m":1,"weather_code":2,"is_day":0}}""", "") is { Hours.Count: 0, Days.Count: 0, Sets: null });
    view = new NotchView { Clock = start, Power = new(82, false, 9000) }; fits = true; view.Settings.ClaudeAsked = true; view.Open = true; Run(1.5);
    view.GoWeather(); Check("without a town it leads to the settings", view.Page == Page.Settings); Go(Page.Weather, "x0-no-town"); Check("and so does its page", view.HitTest(0, 150) == new Hot(Do.Weather, 1));
    view.Settings.Town = "Springfield"; Run(1); Shot("x1-not-yet"); view.Weather = w; Go(Page.Home, "x2-home"); view.GoWeather(); Run(0.15, () => fits &= Fits()); Shot("x3-coming"); Run(1.2, () => fits &= Fits()); Shot("x4-weather"); Check("the weather has a page", view.Page == Page.Weather && fits && !view.Moving);
    view.Wheel(-5); Run(1); Shot("x5-later"); view.Wheel(50); view.Pointer = (-60, 88); Run(0.5); Shot("x6-town"); Check("its town can be changed there", view.HitTest(-60, 88) == new Hot(Do.Weather, 1)); view.Pointer = null;
    view.Weather = w with { Place = "Llanfairpwllgwyngyllgogerychwyrndrobwllllantysiliogogoch, Wales", Degrees = -12, Code = 95, Feels = -20 }; view.Settings.Accent = 5; Run(1.2, () => fits &= Fits()); Shot("x7-long"); view.Settings.Accent = 0;
    CultureInfo.CurrentCulture = new CultureInfo("de-DE"); Run(1); Shot("x8-german"); CultureInfo.CurrentCulture = new CultureInfo("en-US");
    view.Settings.WeatherPage = false; view.Go(Page.Home); view.Go(Page.Weather); Check("and can be switched off", view.Page == Page.Home); view.Settings.WeatherPage = true;

    var gpu = Stats.Gpu([("pid_4_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 20), ("pid_9_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 15), ("pid_9_luid_0x0_0x1_phys_0_eng_3_engtype_VideoDecode", 30)]);
    Check("the graphics card is as busy as its busiest part", Math.Abs(gpu!.Value - 0.35) < 1e-9 && Stats.Gpu([]) == null && Stats.Gpu(null) == null);
    Check("and the drive is the one with Windows", Math.Abs(Stats.Disk([("0 D:", 10), ("1 C: E:", 88), ("_Total", 50)], "C:")!.Value - 0.12) < 1e-9 && Stats.Disk([("_Total", 50)], "C:") == null);
    view.Brightness = 0.7; view.Wifi = true; view.Network = "Home"; view.BluetoothOn = true; view.CanTape = true; view.Load = (0.23, 0.61); Go(Page.Quick, "y0-controls"); view.More = (0.35, 0.12); Run(0.1, () => fits &= Fits()); Run(1.2, () => fits &= Fits()); Shot("y1-stats");
    view.Gadgets = [new("AirPods Pro", "headphones", 82) { Address = "aa:bb:cc:dd:ee:ff" }, new("MX Master 3S", "mouse", 12)]; view.InUse = ("Zoom", null); Run(1.2, () => fits &= Fits()); Shot("y2-devices");
    view.Listing = 2; Run(1.2, () => fits &= Fits()); Shot("y2-devices-listed");
    Check("a device can be disconnected, but not one that Windows can't", fits && view.Shows(Do.Unlink, 0) && !view.Can(Do.Unlink, 1));
    view.Leaving = "AirPods Pro"; Run(1); Shot("y3-leaving"); view.Listing = 0; view.More = (null, 0.95); view.Ssd = false; view.InUse = default; view.Gadgets = []; Run(1.5, () => fits &= Fits()); Shot("y4-disk-only"); Check("and it shrinks again", fits && !view.Moving);
}
Console.WriteLine(failed == 0 ? "all ok" : failed + " failed");
return failed;

/// <summary>A pretend weather service with a forecast that holds for half an hour, and nothing newer after that.</summary>
sealed class Norway : HttpMessageHandler
{
    public int Asked, Same;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken stop)
    {
        Asked++;
        DateTimeOffset from = new(2026, 12, 24, 8, 0, 0, TimeSpan.Zero);
        bool same = ask.Headers.IfModifiedSince == from; if (same) Same++;
        var answer = new HttpResponseMessage(same ? System.Net.HttpStatusCode.NotModified : System.Net.HttpStatusCode.OK) { Content = new StringContent(same ? "" : Asked.ToString()) };
        answer.Content.Headers.Expires = from.AddMinutes(same ? 60 : 30); answer.Content.Headers.LastModified = from;
        return Task.FromResult(answer);
    }
}

sealed class Far : HttpMessageHandler
{
    public byte[] Bytes = []; public int Asked; public bool Gone;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage ask, CancellationToken over) { Asked++; return Gone ? throw new HttpRequestException("gone") : Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(Bytes) }); }
}
