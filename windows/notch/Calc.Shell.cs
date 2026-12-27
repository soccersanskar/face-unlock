namespace FaceUnlock.Notch;

sealed partial class Shell
{
    /// <summary>A click on the calculator's page. It also takes the keyboard, and -1 does only that.</summary>
    void ActCalc(int which)
    {
        if (!_view.CalcLine.Focused) StartTyping(new(Do.Calc, 0), 0, 0);
        if (which == NotchView.CalcRub) _view.CalcKey('\b');
        else if (which >= NotchView.CalcNow) CalcCopy(which);
        else if (which >= 0) _view.CalcKey(NotchView.CalcKeys[which]);
        _dirty = true;
    }

    void CalcCopy(int which)
    {
        if (_view.CalcCopy(which) is not { } text) return;
        if (!_copies.Put(text, _hwnd)) Trouble("Another app holds the clipboard, try again");
        else _view.CalcCopied(which);
    }

    /// <summary>What is typed while the calculator has the keyboard. Ctrl+C copies the answer.</summary>
    void CalcType(char c)
    {
        if (c == 3) CalcCopy(NotchView.CalcNow);
        else _view.CalcKey(c);
        _view.Typed();
        _dirty = true;
    }
}
