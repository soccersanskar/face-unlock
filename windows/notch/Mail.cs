using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Mail in the notch, from two places: the notifications of mail apps, and, if the person adds one, their inbox.</summary>
public static class Mail
{
    static readonly SKColor Red = new(234, 67, 53), Blue = new(10, 132, 255), Violet = new(120, 90, 220);

    /// <summary>The servers that still take an app password. Outlook.com doesn't.</summary>
    public static (string Name, string Host, SKColor Colour)? Provider(string address) => address[(address.IndexOf('@') + 1)..].ToLowerInvariant() switch
    {
        "gmail.com" or "googlemail.com" => ("Gmail", "imap.gmail.com", Red),
        "icloud.com" or "me.com" or "mac.com" => ("iCloud Mail", "imap.mail.me.com", Blue),
        "yahoo.com" => ("Yahoo Mail", "imap.mail.yahoo.com", Violet),
        _ => null
    };

    /// <summary>Where an app password is made, and where the mail is read.</summary>
    public static (string Password, string Web) Pages(string address) => Provider(address)?.Name switch
    {
        "iCloud Mail" => ("https://account.apple.com/account/manage", "https://www.icloud.com/mail"),
        "Yahoo Mail" => ("https://login.yahoo.com/account/security", "https://mail.yahoo.com/"),
        _ => ("https://myaccount.google.com/apppasswords", "https://mail.google.com/")
    };

    /// <summary>An app password as copied: 16 small letters, which Google shows in fours, or Apple's four fours with lines between.</summary>
    public static string? AppPassword(string text)
    {
        var bare = string.Concat(text.Trim().Split(' ', '\u00a0'));
        return System.Text.RegularExpressions.Regex.IsMatch(bare, "^([a-z]{16}|[a-z]{4}(-[a-z]{4}){3})$") && text.Trim().Length <= 24 ? bare : null;
    }

    public static Alert Card(string account, SKColor colour, string from, string subject, string open) =>
        new(account, from, subject.Trim() == "" ? "(no subject)" : subject, open, null, "mail", true, "Open", colour);

    /// <summary>A notification that is really a mail: from a mail program, or from web mail in a browser, which names its site in a line of its own.</summary>
    public static (string From, string Title, string Body)? FromNotification(string appId, string app, string[] words)
    {
        string? site = words.FirstOrDefault(w => w is "mail.google.com" or "outlook.live.com" or "outlook.office.com" or "mail.yahoo.com");
        bool program = new[] { "OutlookForWindows", "windowscommunicationsapps", "MICROSOFT.OUTLOOK", "Thunderbird" }.Any(k => appId.Contains(k, StringComparison.OrdinalIgnoreCase));
        if (site == null && !program) return null;
        var said = words.Where(w => w != site).ToArray();
        if (said.Length < 2) return null;
        var from = site switch { "mail.google.com" => "Gmail", "mail.yahoo.com" => "Yahoo Mail", null => app, _ => "Outlook" };
        return (from, said[0], said[1]); // the subject, never the rest of the mail
    }
}

/// <summary>
/// Watches one inbox. It opens it for reading only, so nothing gets marked as read, and asks for nothing but who sent a
/// mail and its subject. It waits on the server's word (IDLE) and doesn't ask over and over.
/// </summary>
public sealed class Inbox(string host, int port, SecureSocketOptions safety, string address, string password, Action<string, string> came)
{
    public Action? Ready;
    /// <summary>The line to the server was lost, or never made. It keeps trying.</summary>
    public Action? Lost;
    /// <summary>How far the inbox has been read, as it was kept: mail that came while the app was off is then still told.</summary>
    public (uint Validity, uint Next) From;
    public Action<uint, uint>? Read;
    /// <summary>Ends when stopped, or when the password is refused: trying again would only get the account locked.</summary>
    public async Task<bool> Watch(CancellationToken stop, Action<ImapClient>? trust = null)
    {
        var (validity, next) = From;
        int wait = 2;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var client = new ImapClient();
                trust?.Invoke(client);
                await client.ConnectAsync(host, port, safety, stop);
                await client.AuthenticateAsync(address, password, stop);
                var box = client.Inbox;
                await box.OpenAsync(FolderAccess.ReadOnly, stop);
                // The first time, what is there already is no news. After a lost line, what came meanwhile is.
                if (validity != box.UidValidity || next == 0) (validity, next) = (box.UidValidity, box.UidNext?.Id ?? 1);
                wait = 2;
                Ready?.Invoke();
                Read?.Invoke(validity, next);
                while (!stop.IsCancellationRequested)
                {
                    // Listened for before looking, so that one that comes while we look isn't left for later.
                    using var done = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    void Arrived(object? sender, EventArgs e) => done.Cancel();
                    box.CountChanged += Arrived;
                    var found = await box.FetchAsync(new UniqueIdRange(new UniqueId(next), UniqueId.MaxValue), MessageSummaryItems.UniqueId | MessageSummaryItems.Envelope | MessageSummaryItems.Flags, stop);
                    // "n:*" also returns the last one when nothing is new.
                    var fresh = found.Where(m => m.UniqueId.Id >= next).OrderBy(m => m.UniqueId.Id).ToList();
                    if (fresh.Count > 0) Read?.Invoke(validity, next = fresh[^1].UniqueId.Id + 1);
                    foreach (var m in fresh.Where(m => m.Flags?.HasFlag(MessageFlags.Seen) != true).TakeLast(3))
                    {
                        var who = m.Envelope.From.Mailboxes.FirstOrDefault();
                        came(string.IsNullOrWhiteSpace(who?.Name) ? who?.Address ?? "Unknown" : who.Name, m.Envelope.Subject ?? "");
                    }
                    try
                    {
                        if (client.Capabilities.HasFlag(ImapCapabilities.Idle)) { done.CancelAfter(TimeSpan.FromMinutes(9)); await client.IdleAsync(done.Token, stop); }
                        else { await Task.Delay(TimeSpan.FromMinutes(2), stop); await client.NoOpAsync(stop); }
                    }
                    finally { box.CountChanged -= Arrived; }
                }
                await client.DisconnectAsync(true, CancellationToken.None);
            }
            catch (MailKit.Security.AuthenticationException) { return false; }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception) { Lost?.Invoke(); try { await Task.Delay(TimeSpan.FromSeconds(wait), stop); } catch (OperationCanceledException) { } wait = Math.Min(wait * 2, 300); }
        }
        return true;
    }
}
