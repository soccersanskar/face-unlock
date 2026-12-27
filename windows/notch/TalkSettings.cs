using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The settings' page for voice commands: whom to call, and everything that can be said.</summary>
public sealed partial class NotchView
{
    /// <summary>Do.Window on this page: taking a name out (from WinPerson), the box for a new one, and adding it.</summary>
    public const int WinPerson = 700, WinPersonSeek = 800, WinPersonAdd = 801;
    public const int MostPeople = 40;
    /// <summary>A page without a tab of its own, reached from the Notch tab: the people and everything to say.</summary>
    public const string SayPage = "Voice commands";
    public Editor PersonName { get; } = new(false, 40);

    /// <summary>Adds what was typed. False when there was nothing new.</summary>
    public bool TakePerson()
    {
        var name = string.Join(' ', PersonName.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        PersonName.Clear();
        _fading = true;
        if (name == "" || Settings.People.Count >= MostPeople || Settings.People.Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
        Settings.People = [.. Settings.People, name];
        return true;
    }

    void TalkBlocks(List<Block> all)
    {
        var people = Settings.People.Select((name, i) => Link("person " + name, name, "", "Remove", new(Do.Window, WinPerson + i))).ToList();
        people.Add(new Entry("person new", "Add a name", "", 58, (g, at, a) =>
        {
            var box = SKRect.Create(at.Left + WinIn, at.MidY - 15, at.Width - 2 * WinIn, 30);
            Field(g, box, PersonName, PersonName.Text, "A name, as Discord has it", a, new(Do.Window, WinPersonSeek), 66);
            Knob(g, new SKRect(box.Right - 64, box.Top + 2, box.Right - 2, box.Bottom - 2), "Add", a, new(Do.Window, WinPersonAdd), PersonName.Text.Trim() != "");
        }) { Words = "people names Discord call message" });
        all.Add(new("People you call on Discord", people));

        var say = new List<Entry>();
        foreach (var (title, phrases) in Phrases.Help_)
        {
            var lines = Text.Wrap(string.Join("   ", phrases.Select(p => "“" + p.Replace(' ', ' ') + "”")), 12.5f, WinR - WinL - 2 * WinIn, 8);
            say.Add(new Entry("say " + title, title, "", 36 + lines.Count * 18, (g, at, a) =>
            {
                Write(g, title, at.Left + WinIn, at.Top + 22, 14, a, Semi, at.Width - 2 * WinIn);
                for (int i = 0; i < lines.Count; i++) Write(g, lines[i], at.Left + WinIn, at.Top + 43 + i * 18, 12.5f, a * 0.66, room: at.Width - 2 * WinIn);
            }) { Words = "voice say " + string.Join(' ', phrases) });
        }
        all.Add(new("Things you can say", say));
        all.Add(new("", [new Entry("say limits", "", "", 76, (g, at, a) =>
        {
            var lines = Text.Wrap("Not by voice: shutting down, restarting, signing out and emptying the bin. Apps can't press Discord's call button, switch Night light, or switch airplane mode, so the notch gets you as far as Windows lets it.", 12.5f, at.Width - 2 * WinIn, 4);
            for (int i = 0; i < lines.Count; i++) Write(g, lines[i], at.Left + WinIn, at.Top + 24 + i * 18, 12.5f, a * 0.66, room: at.Width - 2 * WinIn);
        }) { Words = "voice limits" }]));
    }
}
