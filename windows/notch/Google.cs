using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FaceUnlock.Notch;

/// <summary>Google no longer lets us in: the person took the permission back, or it ran out.</summary>
public sealed class SignedOutException(string why) : Exception(why);

/// <summary>
/// Signing in with Google, in the person's own browser, to read what is in their calendar. The notch never sees the
/// password, and may only read. This is Google's way for apps on a computer: the browser hands a code back to an address
/// that only exists on this PC, and only who asked for that code can trade it for the permission.
/// </summary>
public sealed class Google(string client, string secret = "")
{
    /// <summary>The least that is enough: reading events, of the person's own calendars.</summary>
    public const string Scope = "https://www.googleapis.com/auth/calendar.events.owned.readonly";

    // Tests have a pretend Google here.
    public string Accounts { get; init; } = "https://accounts.google.com/o/oauth2/v2/auth";
    public string Tokens { get; init; } = "https://oauth2.googleapis.com";
    public string Events { get; init; } = "https://www.googleapis.com/calendar/v3/calendars/primary/events";

    static readonly HttpClient Web = new() { Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = 20_000_000 };

    /// <summary>Which app this is, for Google. Only the builds that are published have it, so without it there is no signing in.</summary>
    public static Google? Ours { get; } = Load();
    static Google? Load()
    {
        using var s = typeof(Google).Assembly.GetManifestResourceStream("google");
        if (s == null) return null;
        using var r = new StreamReader(s);
        return From(r.ReadToEnd());
    }

    /// <summary>The file that Google gives for an app. Whether there is a secret in it depends on when it was made, and Google doesn't count on it being one.</summary>
    public static Google? From(string json)
    {
        try
        {
            using var all = JsonDocument.Parse(json);
            var app = all.RootElement.TryGetProperty("installed", out var inside) ? inside : all.RootElement;
            return Word(app, "client_id") is { Length: > 0 } id ? new(id, Word(app, "client_secret")) : null;
        }
        catch (JsonException) { return null; }
    }

    static string Word(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    static string Url64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Opens the browser and waits until the person is through. Gives what is needed to read from then on, or null if they said no.</summary>
    public async Task<string?> SignIn(Action<string> open, CancellationToken stop)
    {
        string proof = Url64(RandomNumberGenerator.GetBytes(48)), state = Url64(RandomNumberGenerator.GetBytes(24));
        using var door = new TcpListener(IPAddress.Loopback, 0);
        door.Start();
        string back = $"http://127.0.0.1:{((IPEndPoint)door.LocalEndpoint).Port}";
        open(Accounts + "?" + Form(("client_id", client), ("redirect_uri", back), ("response_type", "code"), ("scope", Scope), ("state", state),
            ("code_challenge", Url64(SHA256.HashData(Encoding.ASCII.GetBytes(proof)))), ("code_challenge_method", "S256"), ("access_type", "offline"), ("prompt", "consent")));
        while (true)
        {
            using var caller = await door.AcceptTcpClientAsync(stop);
            Dictionary<string, string> said;
            try { said = await Asked(caller, stop); }
            catch (Exception e) when (e is IOException or SocketException || e is OperationCanceledException && !stop.IsCancellationRequested) { continue; }
            // Browsers also ask for an icon, and another program could knock too. Only an answer to this very question counts.
            if (!said.TryGetValue("state", out var s) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(s), Encoding.UTF8.GetBytes(state))) { await Say(caller, "404 Not Found", "", "", stop); continue; }
            if (!said.TryGetValue("code", out var code)) { await Say(caller, "200 OK", "Not connected", "Nothing was changed. You can close this page.", stop); return null; }
            string? token;
            try { token = await Trade(code, proof, back, stop); }
            catch { await Say(caller, "200 OK", "That didn't work", "Go back to the notch and try again.", stop); throw; }
            if (token == null) await Say(caller, "200 OK", "Not connected", "The box for your calendar wasn't ticked. Go back to the notch to try again.", stop);
            else await Say(caller, "200 OK", "Your calendar is connected", "You can close this page.", stop);
            return token;
        }
    }

    static string Form(params (string Name, string Value)[] all) => string.Join("&", all.Where(p => p.Value != "").Select(p => p.Name + "=" + Uri.EscapeDataString(p.Value)));

    async Task<string?> Trade(string code, string proof, string back, CancellationToken stop)
    {
        using var all = await Post("/token", stop, ("client_id", client), ("client_secret", secret), ("code", code), ("code_verifier", proof), ("grant_type", "authorization_code"), ("redirect_uri", back));
        // In Google's window each permission has a box of its own, which can be left empty.
        if (!Word(all.RootElement, "scope").Split(' ').Contains(Scope)) return null;
        return Word(all.RootElement, "refresh_token") is { Length: > 0 } token ? token : throw new FormatException("Google gave nothing to keep.");
    }

    async Task<JsonDocument> Post(string path, CancellationToken stop, params (string, string)[] form)
    {
        using var body = new StringContent(Form(form), Encoding.UTF8, "application/x-www-form-urlencoded");
        using var answer = await Web.PostAsync(Tokens + path, body, stop);
        var text = await answer.Content.ReadAsStringAsync(stop);
        if (answer.IsSuccessStatusCode) return JsonDocument.Parse(text);
        string why = "";
        try { using var said = JsonDocument.Parse(text); why = Word(said.RootElement, "error"); } catch (JsonException) { }
        if (why == "invalid_grant") throw new SignedOutException(why);
        throw new HttpRequestException(why == "" ? "Google said no." : why, null, answer.StatusCode);
    }

    /// <summary>The first line of what a browser asks, taken apart.</summary>
    static async Task<Dictionary<string, string>> Asked(TcpClient caller, CancellationToken stop)
    {
        using var soon = CancellationTokenSource.CreateLinkedTokenSource(stop);
        soon.CancelAfter(5000);
        var buffer = new byte[16_384];
        int had = 0;
        var from = caller.GetStream();
        while (had < buffer.Length && buffer.AsSpan(0, had).IndexOf("\r\n\r\n"u8) < 0)
        {
            int n = await from.ReadAsync(buffer.AsMemory(had), soon.Token);
            if (n == 0) break;
            had += n;
        }
        var first = Encoding.ASCII.GetString(buffer, 0, had).Split('\r')[0].Split(' ');
        var found = new Dictionary<string, string>();
        if (first.Length < 2 || first[0] != "GET" || first[1].IndexOf('?') is not (>= 0 and var at)) return found;
        foreach (var pair in first[1][(at + 1)..].Split('&'))
            if (pair.IndexOf('=') is > 0 and var i) found[pair[..i]] = Uri.UnescapeDataString(pair[(i + 1)..].Replace('+', ' '));
        return found;
    }

    static async Task Say(TcpClient to, string status, string title, string text, CancellationToken stop)
    {
        string page = title == "" ? "" : $$$"""
            <!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>FaceNotch</title>
            <style>html{height:100%;background:#000;color:#fff;font:17px/1.5 "Segoe UI",system-ui,sans-serif}body{height:100%;margin:0;display:grid;place-content:center;text-align:center}
            div{animation:in .6s cubic-bezier(.2,.8,.2,1)}h1{font-size:34px;font-weight:600;letter-spacing:-.02em;margin:0 0 6px}p{margin:0;color:#999}
            @keyframes in{from{opacity:0;transform:translateY(12px)}}@media(prefers-reduced-motion:reduce){div{animation:none}}</style>
            <div><h1>{{{title}}}</h1><p>{{{text}}}</p></div></html>
            """;
        var body = Encoding.UTF8.GetBytes(page);
        try
        {
            var way = to.GetStream();
            await way.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n"), stop);
            await way.WriteAsync(body, stop);
        }
        catch (Exception e) when (e is IOException or SocketException) { } // the page is only a courtesy
    }

    string _pass = "", _passOf = "";
    DateTime _passTill;

    /// <summary>What is going on or starts within a week. Whole days, and what the person said no to, are left out.</summary>
    public async Task<IReadOnlyList<Meeting>> Read(string token, DateTime utc)
    {
        for (int again = 0; ; again++)
        {
            if (_passOf != token || utc > _passTill)
            {
                using var all = await Post("/token", default, ("client_id", client), ("client_secret", secret), ("refresh_token", token), ("grant_type", "refresh_token"));
                (_pass, _passOf) = (Word(all.RootElement, "access_token"), token);
                _passTill = utc.AddSeconds(all.RootElement.TryGetProperty("expires_in", out var s) && s.TryGetInt32(out int n) ? n - 90 : 600);
            }
            using var ask = new HttpRequestMessage(HttpMethod.Get, Events + "?" + Form(("timeMin", $"{utc:yyyy-MM-dd'T'HH:mm:ss'Z'}"), ("timeMax", $"{utc.AddDays(7):yyyy-MM-dd'T'HH:mm:ss'Z'}"),
                ("singleEvents", "true"), ("orderBy", "startTime"), ("maxResults", "100"), ("fields", "defaultReminders,items(reminders,status,summary,location,description,hangoutLink,start,end,conferenceData/entryPoints,attendees(self,responseStatus))")));
            ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _pass);
            using var answer = await Web.SendAsync(ask);
            if (answer.StatusCode == HttpStatusCode.Unauthorized && again == 0) { _passOf = ""; continue; }
            if (answer.StatusCode == HttpStatusCode.Unauthorized) throw new SignedOutException("Not let in.");
            answer.EnsureSuccessStatusCode();
            return Parse(await answer.Content.ReadAsStringAsync(), utc);
        }
    }

    public static IReadOnlyList<Meeting> Parse(string json, DateTime utc)
    {
        using var all = JsonDocument.Parse(json);
        var found = new List<Meeting>();
        if (!all.RootElement.TryGetProperty("items", out var items)) return found;
        // The person's usual reminders are told once for all events. Mails are Google's to send.
        static IEnumerable<double> Before(JsonElement of, string which) => of.ValueKind == JsonValueKind.Object && of.TryGetProperty(which, out var all) && all.ValueKind == JsonValueKind.Array
            ? all.EnumerateArray().Where(r => Word(r, "method") == "popup" && r.TryGetProperty("minutes", out var m) && m.ValueKind == JsonValueKind.Number).Select(r => r.GetProperty("minutes").GetDouble()) : [];
        foreach (var e in items.EnumerateArray())
        {
            if (Word(e, "status") == "cancelled" || Time(e, "start") is not { } start) continue;
            if (e.TryGetProperty("attendees", out var who) && who.EnumerateArray().Any(a => a.TryGetProperty("self", out var me) && me.ValueKind == JsonValueKind.True && Word(a, "responseStatus") == "declined")) continue;
            var end = Time(e, "end") ?? start.AddMinutes(30);
            if (end <= utc) continue;
            var rooms = new List<string> { Word(e, "hangoutLink") };
            if (e.TryGetProperty("conferenceData", out var call) && call.TryGetProperty("entryPoints", out var ways)) rooms.AddRange(ways.EnumerateArray().Where(w => Word(w, "entryPointType") == "video").Select(w => Word(w, "uri")));
            var title = Word(e, "summary").Trim();
            found.Add(new(title == "" ? "Busy" : title, start, end, Agenda.RoomIn([.. rooms, Word(e, "location"), Word(e, "description")]))
            {
                Ahead = Meeting.Minutes(!e.TryGetProperty("reminders", out var own) ? [] : own.TryGetProperty("useDefault", out var usual) && usual.ValueKind == JsonValueKind.True ? Before(all.RootElement, "defaultReminders") : Before(own, "overrides"))
            });
        }
        return [.. found.OrderBy(m => m.Start).Take(20)];
    }

    /// <summary>Whole days only have a date, and no time.</summary>
    static DateTime? Time(JsonElement e, string which) =>
        e.TryGetProperty(which, out var at) && DateTimeOffset.TryParse(Word(at, "dateTime"), System.Globalization.CultureInfo.InvariantCulture, out var t) ? t.UtcDateTime : null;

    /// <summary>Gives the permission back, so that it's gone from the person's Google account too.</summary>
    public async Task Forget(string token)
    {
        try { using var _ = await Post("/revoke", default, ("token", token)); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or SignedOutException) { }
    }
}
