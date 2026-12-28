using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>The search panel: pictures of it, and how it behaves.   dotnet run output-folder search</summary>
static class SearchShots
{
    public static int Run(string output)
    {
        int failed = 0;
        void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) failed++; }
        var names = new[] { "Camera", "Calculator", "Discord", "Epic Games Launcher", "File Explorer", "Google Chrome", "Lenovo Vantage", "Microsoft Edge", "Notepad", "NVIDIA App", "OBS Studio", "OneDrive", "Paint", "Photos", "Roblox Studio", "Settings", "Spotify", "Steam", "Terminal", "Visual Studio Code", "Windows PowerShell", "Xbox" };
        SKImage Icon_(string name)
        {
            using var s = SKSurface.Create(new SKImageInfo(96, 96));
            var c = SKColor.FromHsv((uint)name.Sum(x => x * 7) % 360, 65, 85);
            using var p = new SKPaint { Color = c, IsAntialias = true };
            s.Canvas.DrawRoundRect(4, 4, 88, 88, 22, 22, p);
            Text.Draw(s.Canvas, name[..1], 48 - Text.Width(name[..1], 48, SKFontStyleWeight.Bold) / 2, 65, 48, SKColors.White, 1, SKFontStyleWeight.Bold);
            return s.Snapshot();
        }
        var all = names.Select(n => new Found("app", n, "App", "shell:" + n, Icon_(n))).ToList();
        var v = new NotchView.SearchPanel { User = "Sam" };
        v.Reset();
        v.Apps([.. all.Where(a => a.Name is "Settings" or "Roblox Studio" or "OBS Studio" or "Spotify" or "Discord" or "Terminal")], all);

        void Shot(string file, int surface = 1, float scale = 1.5f)
        {
            using var s = SKSurface.Create(new SKImageInfo((int)(700 * scale), (int)(660 * scale)));
            var g = s.Canvas;
            g.Scale(scale);
            using (var back = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(700, 660), [new(40, 60, 110), new(120, 60, 90)], SKShaderTileMode.Clamp) }) g.DrawRect(0, 0, 700, 660, back);
            g.Translate(30, 30);
            using var shape = new SKPath();
            shape.AddRoundRect(SKRect.Create(NotchView.SearchPanel.Wide, NotchView.SearchPanel.High), NotchView.SearchPanel.Round, NotchView.SearchPanel.Round);
            Surfaces.Fill(g, shape, new(surface, new Settings(), shape.Bounds, NotchView.SearchPanel.Round, NotchView.SearchPanel.Round, false, 1, null, default, default, false));
            g.ClipPath(shape, antialias: true);
            v.Draw(g);
            using var image = s.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 90);
            File.WriteAllBytes(Path.Combine(output, file), data.ToArray());
        }

        Shot("search-start.png");
        Check("often opened and then every app", v.Items.Count == 6 + names.Length);
        Check("the first app is under the search box", v.HitTest(60, 140) is { What: PanelDo.Item, Which: 0 });
        v.Move(0, 1); Check("down from the often opened goes to the first section", v.Chosen == 6);
        Check("apps are sorted into sections", v.Parts.Count > 2 && v.Parts.Sum(p => p.Count) == names.Length && v.Parts[0].Name == "Games");
        v.Move(1, 0); v.Move(0, 1); Check("down keeps the column", v.Chosen == 7 + Math.Min(6, v.Parts[0].Count) || v.Parts[0].Count < 3);
        Check("games, browsers and tools are told apart", Searching.Section("Fishstrap", "") == "Games" && Searching.Section("Google Chrome", "") == "Internet" && Searching.Section("Bambu Studio", "") == "Create"
            && Searching.Section("Portal 2", @"shell:AppsFolder\steam://rungameid/620") == "Games" && Searching.Section("Barcode Maker", "") == "More");
        for (int i = 0; i < 16; i++) v.Move(0, 1);
        Shot("search-scrolled.png", 0);
        Check("the last row can be reached", v.Scroll > 0 && v.Chosen >= 6 + names.Length - v.Parts[^1].Count);
        Check("shut down asks twice", v.Ask(PanelDo.Off) && !v.Ask(PanelDo.Off));
        Check("sleep asks once", !v.Ask(PanelDo.Sleep));
        v.Ask(PanelDo.Off); v.Point(600, 570); Shot("search-off.png");

        v.Reset();
        v.Query.Type("s"); v.Changed();
        v.Results([.. Finder.Best(all, "s", new Dictionary<string, int>(), 5), .. Searching.Settings("s"), new("file", "Screenshot 2026-12-26.png", "Pictures", "a"), new("file", "school notes.docx", "Documents", "b"), Searching.Web("s")]);
        Shot("search-typed.png");
        Check("a typed letter finds apps first", v.Picked is { Kind: "app" });
        for (int i = 0; i < 30; i++) v.Move(0, 1);
        Shot("search-typed-end.png");
        Check("the web is the last thing offered", v.Picked is { Kind: "web" });
        Check("settings are found by other words", Searching.Settings("wallpaper").Any(f => f.Name == "Background") && Searching.Settings("uninstall").Any(f => f.Name == "Installed apps"));
        Check("letters that fit nothing find no setting", Searching.Settings("qqqq").Count == 0);
        v.Reset(); v.Query.Type("12*(3+4)"); v.Changed();
        v.Results([new("sum", Finder.Sum("12*(3+4)")!, "Copy", "84"), Searching.Web("12*(3+4)")]);
        Shot("search-sum.png");
        return failed;
    }
}
