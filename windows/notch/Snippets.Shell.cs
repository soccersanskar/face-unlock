using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FaceUnlock.Notch;

// The snippets' file, and what a click on one does. They only ever go to the clipboard of this PC.
sealed partial class Shell
{
    static string SnippetFile => Path.Combine(Settings.Folder, "snippets.dat");
    bool _keepSnippets = true;

    /// <summary>Kept encrypted for this Windows account, like pinned copies.</summary>
    void LoadSnippets()
    {
        try
        {
            if (File.Exists(SnippetFile)) _view.ReadSnippets(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(SnippetFile), null, DataProtectionScope.CurrentUser)));
        }
        catch (Exception e) when (e is CryptographicException or JsonException)
        {
            // It's put aside, not written over.
            try { File.Move(SnippetFile, SnippetFile + ".bad", true); }
            catch (Exception m) when (m is IOException or UnauthorizedAccessException) { _keepSnippets = false; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _keepSnippets = false; }
        _view.SnippetsChanged += SaveSnippets;
    }

    void SaveSnippets()
    {
        if (!_keepSnippets) return;
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            File.WriteAllBytes(SnippetFile + ".new", ProtectedData.Protect(Encoding.UTF8.GetBytes(NotchView.WriteSnippets(_view.Snippets)), null, DataProtectionScope.CurrentUser));
            File.Move(SnippetFile + ".new", SnippetFile, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { }
    }

    /// <summary>Keeps what was written, and gives the keyboard back. Without a text there is nothing to do.</summary>
    void SaveWritten()
    {
        if (_view.SnipText.Text.Trim() == "") return;
        // First, as saving empties the fields and nothing would be typed in any more.
        StopTyping();
        if (!_view.SaveSnippet()) Did("It's in Snippets already");
        _dirty = true;
    }

    void ActSnippet(Hot hot)
    {
        int n = hot.Which;
        switch (hot.What)
        {
            case Do.SnipUse:
                if (_view.Snippets.FirstOrDefault(s => s.Id == n) is not { } s || !_copies.Put(s.Text, _hwnd, here: true)) break;
                Close();
                if (settings.PasteOnClick) Paste(); else _view.Say("Copied");
                break;
            case Do.SnipPin: _view.PinSnippet(n); break;
            case Do.SnipForget: _view.TakeSnippet(n); break;
            case Do.SnipNew: _view.EditSnippet(); break;
            case Do.SnipEdit: _view.EditSnippet(n); break;
            case Do.SnipSave: SaveWritten(); break;
            case Do.SnipCancel: StopTyping(); _view.CancelSnippet(); break;
            case Do.SnipFromNote: Keep(_view.NoteText.Text); break;
            case Do.SnipFromClip: if (_view.Clips.FirstOrDefault(c => c.Id == n) is { Picture: null } c) Keep(c.Text); break;
        }
        void Keep(string text) => Did(_view.AddSnippet(text) ? "Saved to Snippets" : "It's in Snippets already");
    }
}
