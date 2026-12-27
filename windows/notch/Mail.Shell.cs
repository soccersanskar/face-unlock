namespace FaceUnlock.Notch;

/// <summary>The inbox, if the person added one: watched while email cards are on. See <see cref="Inbox"/>.</summary>
sealed partial class Shell
{
    CancellationTokenSource? _mailStop;
    (bool On, string Address, string Secret) _mailFor;
    string _mailPending = "";
    readonly List<(string From, string Subject, double At)> _mailTold = [];

    /// <summary>A mail can come twice, from the inbox and as a notification of a mail app. It's told once.</summary>
    bool MailNew(string from, string subject)
    {
        _mailTold.RemoveAll(m => Now - m.At > 120);
        if (_mailTold.Any(m => m.From == from && (m.Subject.StartsWith(subject) || subject.StartsWith(m.Subject)))) return false;
        _mailTold.Add((from, subject, Now));
        return true;
    }

    /// <summary>Starts or stops watching as the settings say. Cheap when nothing changed.</summary>
    void FollowMail()
    {
        var now = (settings.MailCards, settings.MailAddress, settings.MailSecret);
        if (now == _mailFor) return;
        _mailFor = now;
        _mailStop?.Cancel();
        _mailStop = null;
        if (!settings.MailCards || Mail.Provider(settings.MailAddress) is not { } from || Secret.Open(settings.MailSecret) is not { } password) return;
        var stop = _mailStop = new();
        var address = settings.MailAddress;
        var web = Mail.Pages(address).Web;
        var inbox = new Inbox(from.Host, 993, MailKit.Security.SecureSocketOptions.SslOnConnect, address, password, (who, subject) => Later(() =>
        {
            if (_mailStop != stop || !MailNew(who, subject)) return;
            if (Show(Mail.Card(from.Name, from.Colour, who, subject, web), 6)) Chime.Came(settings.Tone);
        }));
        inbox.Ready = () => Later(() => { if (_mailStop == stop && _view.MailState != "") (_view.MailState, _dirty) = ("", true); });
        _ = Task.Run(async () =>
        {
            if (!await inbox.Watch(stop.Token))
                Later(() => { if (_mailStop == stop) { (_view.MailState, _dirty) = ("That password didn't work. Remove it and try again", true); Trouble("Your email didn't let FaceNotch in"); } });
        });
    }

    /// <summary>The button beside the address: 1 goes for a password, 0 takes the inbox away.</summary>
    void MailPress(int which, string typed)
    {
        _view.MailState = "";
        if (which == 0)
        {
            settings.MailAddress = settings.MailSecret = "";
            settings.Save();
            FollowMail();
            Did("Email removed", Row("Your inbox"));
            return;
        }
        if (typed == "" && _view.Awaited == Do.Mail) typed = _mailPending;
        if (!typed.Contains('@') || Mail.Provider(typed) == null)
        {
            var say = typed.Contains('@') ? "Only Gmail, iCloud and Yahoo take a password. Other mail shows from its app" : "Type your email address first";
            _view.MailState = say;
            Trouble(say);
            return;
        }
        _mailPending = typed;
        Await(Do.Mail);
    }

    void SetMail(string password, string copied)
    {
        if (password == "" || Mail.Provider(_mailPending) == null) return;
        Unlist(copied.Trim());
        (settings.MailAddress, settings.MailSecret, settings.MailCards) = (_mailPending, Secret.Close(password), true);
        settings.Save();
        FollowMail();
        Did("Email added", Row("Your inbox"));
    }
}
