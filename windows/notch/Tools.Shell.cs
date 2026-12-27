namespace FaceUnlock.Notch;

sealed partial class Shell
{
    void ActTools(Hot hot)
    {
        if (hot.What != Do.Tool || _view.ToolAt(hot.Which) is not { } tool) return;
        StopTyping(back: tool.Page == null);
        if (tool.Act != Do.None) Act(new(tool.Act, 0), 0);
        else if (tool.Page is { } page) _view.Go(page);
        if (tool.Page == Page.Calc) ActCalc(-1);
    }

    /// <summary>Enter runs the first one that is left, and a number the one that carries it. No tool has a digit in its name.</summary>
    bool ToolKey(char c)
    {
        if (c != '\r' && c is < '1' or > '9') return false;
        var found = _view.FoundTools;
        int at = c == '\r' ? 0 : c - '1';
        if (at < found.Count)
            for (int id = 0; _view.ToolAt(id) is { } t; id++)
                if (t.Name == found[at].Name) { ActTools(new(Do.Tool, id)); break; }
        _dirty = true;
        return true;
    }

    /// <summary>Ctrl+Alt+G: the grid, ready to be typed in.</summary>
    void OpenTools()
    {
        if (_view.Open && _view.Page == Page.Tools) { Close(); return; }
        if (!settings.ToolsPage) return;
        Open(Page.Tools, 30);
        StartTyping(new(Do.ToolType, 0), 0, 0);
    }
}
