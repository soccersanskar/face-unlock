using System.Text.Json;
using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>Snippets, the bar for volume and brightness, and a folder of pictures: dotnet run -- output-folder keeps</summary>
static class KeepTests
{
    public static void Run(string output, Action<string, bool> check, SKImage art)
    {
        Snippets(output, check);
        Bar(output, check);
        Slides(output, check, art);
    }

    static void Save(SKSurface s, string file) { using var i = s.Snapshot(); using var d = i.Encode(SKEncodedImageFormat.Png, 90); File.WriteAllBytes(file, d.ToArray()); }

    static SKSurface Desk(int w, int h)
    {
        var s = SKSurface.Create(new SKImageInfo(w, h));
        using var back = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(w, h), [new(120, 140, 170), new(200, 190, 180)], SKShaderTileMode.Clamp) };
        s.Canvas.DrawPaint(back);
        return s;
    }

    static void Snippets(string output, Action<string, bool> check)
    {
        var v = new NotchView { Clock = new(2026, 12, 26, 9, 41, 0, DateTimeKind.Local), Power = new(82, false, 9000) };
        v.Settings.Left = Slot.Clock;
        using var scratch = SKSurface.Create(new SKImageInfo(520, 440));
        void Run(double seconds) { for (double t = 0; t < seconds; t += 1 / 60.0) { v.Step(1 / 60.0); scratch.Canvas.ResetMatrix(); scratch.Canvas.Translate(260, 0); v.Draw(scratch.Canvas); } }
        void Shot(string name)
        {
            using var s = Desk(1000, 640);
            s.Canvas.Translate(500, 0);
            s.Canvas.Scale(2);
            v.Draw(s.Canvas);
            Save(s, Path.Combine(output, name + ".png"));
        }
        bool There(Do what, int which = -1) { for (int y = 4; y < 460; y += 4) for (int x = -205; x < 214; x += 4) if (v.HitTest(x, y) is var h && h.What == what && (which < 0 || h.Which == which)) return true; return false; }
        int changes = 0;
        v.SnippetsChanged += () => changes++;
        v.Open = true;
        v.Go(Page.Snippets);
        Run(1.2);
        Shot("k1-none");
        check("snippets are a part of the Tray", v.Page == Page.Snippets && There(Do.TrayPart, 3) && There(Do.TrayPart, 0) && There(Do.SnipNew));

        v.EditSnippet();
        Run(1);
        Shot("k2-new-empty");
        check("a new one has a name and a text to type in", There(Do.SnipName) && There(Do.SnipText) && There(Do.SnipSave) && There(Do.SnipCancel));
        check("without text there is nothing to save", !v.SaveSnippet() && v.SnipEditing);
        v.PutCaret(new(Do.SnipName), 0, 0); v.Typing!.Type("Address");
        v.PutCaret(new(Do.SnipText), -200, 0); v.Typing!.Type("12 Harbour Lane\nSpringfield, 40021");
        Run(0.6);
        Shot("k3-new-typed");
        check("it's saved with its name", v.SaveSnippet() && !v.SnipEditing && v.Snippets is [{ Name: "Address", Pinned: false }] && changes == 1 && v.Typing == null);
        check("or just added", v.AddSnippet("Thank you, I'll get back to you by Friday.") && v.AddSnippet("https://example.org/meet/room-42", " Meeting room "));
        check("never twice, and never nothing", !v.AddSnippet("Thank you, I'll get back to you by Friday.") && !v.AddSnippet("  \n "));
        Run(1.2);
        v.Pointer = (-140, 160);
        Run(0.6);
        Shot("k4-cards");
        int address = v.Snippets.Single(s => s.Name == "Address").Id;
        check("a card can be pasted, pinned, changed and removed", new[] { Do.SnipUse, Do.SnipPin, Do.SnipEdit, Do.SnipForget }.All(w => There(w)));
        v.Pointer = null;
        v.PinSnippet(address);
        Run(1.2);
        Shot("k5-pinned");
        check("pinned ones go to the front", v.Snippets[0].Id == address && v.Snippets[0].Pinned);
        v.AddSnippet("Newest one");
        check("new ones come after them", v.Snippets[1].Text == "Newest one");

        v.TakeSnippet(address);
        Run(0.8);
        Shot("k6-deleted");
        check("a deleted one can be brought back", v.Snippets.All(s => s.Id != address) && There(Do.Undo) && v.Undo() && v.Snippets[0].Id == address);

        v.EditSnippet(address);
        check("changing one starts with what it has", v.SnipName.Text == "Address" && v.SnipText.Text.StartsWith("12 Harbour"));
        v.SnipText.Clear(); v.SnipText.Type("Elsewhere 1");
        v.SaveSnippet();
        check("and keeps its place and pin", v.Snippets[0] is { Text: "Elsewhere 1", Pinned: true } && v.Snippets.Count == 4);

        var back = new NotchView();
        back.ReadSnippets(NotchView.WriteSnippets(v.Snippets));
        check("what is written down is read again", back.Snippets.Select(s => (s.Name, s.Text, s.Pinned)).SequenceEqual(v.Snippets.Select(s => (s.Name, s.Text, s.Pinned))));
        bool threw = false;
        try { back.ReadSnippets("{broken"); } catch (JsonException) { threw = true; }
        check("a broken file is told apart", threw && back.Snippets.Count == 4);

        v.Clips = [new Clip(1, "Some copied words that go on for a while", null, false), new Clip(2, "Pinned words", null, true)];
        v.Go(Page.Copy);
        v.Pointer = (-140, 150);
        Run(1.2);
        Shot("k7-copied");
        check("a copy can be saved as a snippet", There(Do.SnipFromClip, 1) && There(Do.Pin, 1));
        check("also from its menu", v.RowMenu(-140, 150) is { } menu && menu.Any(m => m.Does == new Hot(Do.SnipFromClip, 1)));
        v.Pointer = null;
        v.NoteText.Text = "Milk, bread, apples";
        v.Go(Page.Note);
        Run(1.2);
        Shot("k8-note");
        check("and so can the note", There(Do.SnipFromNote) && There(Do.CopyNote) && There(Do.ClearNote));
        v.Settings.Snippets = false;
        v.Go(Page.Snippets);
        Run(1.2);
        check("switched off, nothing of it is there", v.Page != Page.Snippets && !There(Do.SnipFromNote) && !There(Do.TrayPart, 3));
    }

    static void Bar(string output, Action<string, bool> check)
    {
        check("volume stays in the notch unless chosen", new Settings().LevelBar == 0);
        var bar = new LevelBar();
        check("there is no bar before a change", bar.Gone);
        bar.Show(false, 0.6);
        bar.Step(0.05);
        check("it comes in", bar.Seen is > 0 and < 1 && Math.Abs(bar.Filled - 0.6) < 1e-9);
        for (int i = 0; i < 40; i++) bar.Step(1 / 60.0);
        check("and is all there", bar.Seen == 1 && !bar.Gone);
        var v = new NotchView();
        using var s = Desk(520, 460);
        void At(float x, bool brightness, double level, bool muted, bool left)
        {
            var one = new LevelBar();
            one.Show(brightness, level, muted);
            for (int i = 0; i < 30; i++) one.Step(1 / 60.0);
            s.Canvas.Save();
            s.Canvas.Translate(x, 30);
            s.Canvas.Scale(2);
            v.DrawLevelBar(s.Canvas, one, left);
            s.Canvas.Restore();
        }
        At(30, false, 0.6, false, true);
        At(150, false, 0.6, true, true);
        At(270, false, 1, false, false);
        At(390, true, 0.35, false, false);
        Save(s, Path.Combine(output, "k9-bars.png"));
        for (int i = 0; i < 300; i++) bar.Step(1 / 60.0);
        check("then it fades away", bar.Gone && bar.Seen == 0);
        bar.Show(true, 2);
        check("a level is never past full", bar.Level == 1);
        bar.Step(0.1); bar.Hide();
        check("over a full screen it's gone at once", bar.Gone);
    }

    static void Slides(string output, Action<string, bool> check, SKImage art)
    {
        check("one file is still one file", Slideshow.Read(@"C:\a\b.jpg") == (@"C:\a\b.jpg", 0) && Slideshow.Read("") == ("", 0));
        check("a folder is told with its interval", Slideshow.Read(Slideshow.Keep(@"C:\Pictures", 600)) == (@"C:\Pictures", 600));
        var folder = Directory.CreateTempSubdirectory("slides").FullName;
        foreach (var name in new[] { "b.png", "a.jpg", "c.PNG", "notes.txt" }) File.WriteAllText(Path.Combine(folder, name), "");
        var all = Slideshow.Pictures(folder);
        check("only pictures, by name", all.Select(Path.GetFileName).SequenceEqual(["a.jpg", "b.png", "c.PNG"]));
        check("a folder that isn't there is empty", Slideshow.Pictures(folder + "-gone").Count == 0);
        var t = new Slideshow();
        string Next() { var f = t.Next(all)!; t.Showed(f); return Path.GetFileName(f); }
        check("one after the other, and round again", Next() == "a.jpg" && Next() == "b.png" && Next() == "c.PNG" && Next() == "a.jpg");
        all.RemoveAt(0);
        check("also when one is gone", Next() == "b.png");
        check("the first one is due at once", t.Due(100, false, 10));
        check("then after the interval", !t.Due(105, true, 10) && t.Due(110.1, true, 10));
        check("the time stands still while it isn't seen", !t.Due(111, true, 10) && !t.Due(500, false, 10) && !t.Due(501, true, 10) && t.Due(510, true, 10));
        Directory.Delete(folder, true);

        var v = new NotchView { Clock = new(2026, 12, 26, 9, 41, 0, DateTimeKind.Local) };
        using var s = Desk(760, 380);
        s.Canvas.Scale(2);
        var w = new Widget("p", "photo", 0, 0, 0, More: Slideshow.Keep("/nowhere"));
        foreach (var (x, picture) in new (float, SKImage?)[] { (10, null), (196, art) })
        {
            s.Canvas.Save();
            s.Canvas.Translate(x, 10);
            v.DrawWidgetPlate(s.Canvas, w, NotchView.WidgetSize(0), SKRect.Create(x, 10, 170, 170), null);
            v.DrawWidget(s.Canvas, w, v.Clock, picture);
            s.Canvas.Restore();
        }
        Save(s, Path.Combine(output, "k10-photo.png"));
    }
}
