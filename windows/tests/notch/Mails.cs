using System.Net;
using System.Net.Sockets;
using System.Text;
using FaceUnlock.Notch;
using MailKit.Security;

/// <summary>Email in the notch: what counts as mail, the inbox watcher against a small stand-in server, and the settings row.</summary>
static class Mails
{
    public static int Run(string output)
    {
        int failed = 0;
        void Check(string what, bool ok) { if (!ok) { failed++; Console.WriteLine("FAILED  " + what); } }

        var web = Mail.FromNotification("Chrome", "Google Chrome", ["Maya Chen", "Friday moved", "See you", "mail.google.com"]);
        Check("Gmail in a browser is mail, only its subject", web is { From: "Gmail", Title: "Maya Chen", Body: "Friday moved" });
        Check("Outlook is mail", Mail.FromNotification("Microsoft.OutlookForWindows_x", "Outlook", ["Sam", "Invoice"]) != null);
        Check("another site is not", Mail.FromNotification("Chrome", "Google Chrome", ["Hi", "there", "web.whatsapp.com"]) == null);
        Check("only providers that take a password", Mail.Provider("a@outlook.com") == null && Mail.Provider("A@GMAIL.COM") != null);
        Check("Google's password", Mail.AppPassword("abcd efgh ijkl mnop") == "abcdefghijklmnop");
        Check("Apple's password", Mail.AppPassword("abcd-efgh-ijkl-mnop") == "abcd-efgh-ijkl-mnop");
        Check("other text is no password", Mail.AppPassword("hello there") == null && Mail.AppPassword("this is a normal line of words") == null && Mail.AppPassword("https://a.b") == null);

        // The inbox, against a server that says just enough of IMAP.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var mails = new List<(string From, string Subject)> { ("Old", "Was there before") };
        _ = Task.Run(async () => { while (true) { var c = await listener.AcceptTcpClientAsync(); _ = Task.Run(() => Serve(c, mails)); } });
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var told = new System.Collections.Concurrent.ConcurrentQueue<(string, string)>();
        using var stop = new CancellationTokenSource();
        bool ready = false;
        var inbox = new Inbox("127.0.0.1", port, SecureSocketOptions.None, "me@gmail.com", "apppassword", (f, s) => told.Enqueue((f, s))) { Ready = () => ready = true };
        var watching = inbox.Watch(stop.Token);
        bool Until(Func<bool> met) { for (int i = 0; i < 300 && !met(); i++) Thread.Sleep(50); return met(); }
        Check("signs in and opens the inbox", Until(() => ready));
        Thread.Sleep(500);
        Check("what was there is no news", told.IsEmpty);
        lock (mails) mails.Add(("Maya Chen", "Shoot at 4"));
        Check("a new mail is told, with sender and subject", Until(() => told.Contains(("Maya Chen", "Shoot at 4"))));
        stop.Cancel();
        Check("stops when told", watching.Wait(10000));
        var wrong = new Inbox("127.0.0.1", port, SecureSocketOptions.None, "me@gmail.com", "wrong", (_, _) => { }).Watch(new CancellationTokenSource(30000).Token);
        Check("a refused password is not tried again", wrong.Wait(15000) && !wrong.Result);

        // The row in the settings: type an address, press Enter.
        using var bench = new SettingsWindow.Bench();
        bench.V.Seek.Text = "Your inbox";
        bench.Jump();
        bench.V.MailName.Focused = true;
        bench.V.MailName.Type("me@gmail.com");
        Check("typing goes to the address", bench.V.WindowTyping == bench.V.MailName);
        bench.Jump();
        bench.Save(Path.Combine(output, "mail-settings.png"));
        Check("Enter asks for the password", bench.V.WindowKey(0x0D, false, false) == new Hot(Do.Mail, 1));
        bench.S.MailAddress = "me@gmail.com";
        bench.S.MailSecret = "x";
        bench.Jump();
        bench.Save(Path.Combine(output, "mail-settings-added.png"));
        Console.WriteLine(failed == 0 ? "all ok" : failed + " failed");
        return failed;
    }

    static void Serve(TcpClient client, List<(string From, string Subject)> mails)
    {
        using var _ = client;
        var stream = client.GetStream();
        var read = new StreamReader(stream, Encoding.ASCII);
        var gate = new object();
        void Say(string line) { lock (gate) { var b = Encoding.ASCII.GetBytes(line + "\r\n"); stream.Write(b); } }
        try
        {
            Say("* OK [CAPABILITY IMAP4rev1 IDLE] ready");
            while (read.ReadLine() is { } line)
            {
                var parts = line.Split(' ');
                string tag = parts[0], what = parts.Length > 1 ? parts[1].ToUpperInvariant() : "";
                int count; lock (mails) count = mails.Count;
                switch (what)
                {
                    case "CAPABILITY": Say("* CAPABILITY IMAP4rev1 IDLE"); break;
                    case "LOGIN": if (!line.Contains("apppassword")) { Say(tag + " NO [AUTHENTICATIONFAILED] no"); continue; } break;
                    case "LIST": case "LSUB": Say("* LIST () \"/\" \"INBOX\""); break;
                    case "EXAMINE": Say($"* {count} EXISTS"); Say("* 0 RECENT"); Say("* FLAGS (\\Seen)"); Say("* OK [UIDVALIDITY 7] ok"); Say($"* OK [UIDNEXT {count + 1}] ok"); Say(tag + " OK [READ-ONLY] done"); continue;
                    case "UID":
                        int from = int.Parse(parts[3].Split(':')[0]);
                        lock (mails)
                            for (int i = Math.Min(from, mails.Count); i <= mails.Count; i++)
                                Say($"* {i} FETCH (UID {i} FLAGS () ENVELOPE (NIL \"{mails[i - 1].Subject}\" ((\"{mails[i - 1].From}\" NIL \"a\" \"example.com\")) NIL NIL NIL NIL NIL NIL NIL))");
                        break;
                    case "IDLE":
                        Say("+ idling");
                        var done = read.ReadLineAsync();
                        int seen = count;
                        while (!done.Wait(100)) { int n; lock (mails) n = mails.Count; if (n != seen) Say($"* {seen = n} EXISTS"); }
                        break;
                    case "LOGOUT": Say("* BYE"); Say(tag + " OK"); return;
                }
                Say(tag + " OK done");
            }
        }
        catch (Exception e) when (e is IOException or AggregateException) { }
    }
}
