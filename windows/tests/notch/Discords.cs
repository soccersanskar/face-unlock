using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FaceUnlock.Notch;

/// <summary>A pretend Discord: it answers on a socket the way the real one is documented to, and its web page trades codes.</summary>
sealed class PretendDiscord : IDisposable
{
    readonly TcpListener _door = new(IPAddress.Loopback, 0);
    readonly HttpListener _web = new();
    public readonly string Tokens;
    NetworkStream? _way;
    readonly SemaphoreSlim _one = new(1, 1);
    public readonly List<string> Heard = [];
    public bool Refuses, NotYours, NotPublic, SignedOut, Unknown;
    public string Good = "pass-1", Form = "", Challenge = "";
    public int Renewed;
    public JsonObject? Room;
    public bool Muted, Deaf;
    /// <summary>Something that happens right before the answer to a question goes out.</summary>
    public Action<string>? Before;

    public PretendDiscord()
    {
        _door.Start();
        using (var free = new TcpListener(IPAddress.Loopback, 0)) { free.Start(); Tokens = $"http://127.0.0.1:{((IPEndPoint)free.LocalEndpoint).Port}/"; }
        _web.Prefixes.Add(Tokens); _web.Start();
        Task.Run(Trade);
        Task.Run(Serve);
    }

    public async Task<Stream?> Knock(CancellationToken stop)
    {
        var c = new TcpClient();
        await c.ConnectAsync((IPEndPoint)_door.LocalEndpoint, stop);
        return c.GetStream();
    }

    async Task Trade()
    {
        while (_web.IsListening)
        {
            HttpListenerContext c;
            try { c = await _web.GetContextAsync(); } catch { return; }
            Form = await new StreamReader(c.Request.InputStream).ReadToEndAsync();
            var q = System.Web.HttpUtility.ParseQueryString(Form);
            string error = NotPublic ? "invalid_client" : SignedOut ? "invalid_grant" : "";
            if (q["grant_type"] == "authorization_code" && Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(q["code_verifier"]!))).TrimEnd('=').Replace('+', '-').Replace('/', '_') != Challenge) error = "invalid_request";
            if (q["grant_type"] == "refresh_token" && error == "") Good = "pass-" + (++Renewed + 1);
            c.Response.StatusCode = error == "" ? 200 : 400;
            c.Response.Close(Encoding.UTF8.GetBytes(error != "" ? $$"""{"error":"{{error}}"}""" : $$"""{"access_token":"{{Good}}","refresh_token":"again-{{Renewed}}","expires_in":604800,"token_type":"Bearer","scope":"rpc rpc.voice.read rpc.voice.write"}"""), false);
        }
    }

    async Task Serve()
    {
        while (true)
        {
            TcpClient c;
            try { c = await _door.AcceptTcpClientAsync(); } catch { return; }
            _way = c.GetStream();
            try { await Answer(_way); } catch (Exception e) when (e is IOException or ObjectDisposedException) { }
            c.Dispose();
        }
    }

    async Task Answer(NetworkStream way)
    {
        var head = new byte[8];
        while (true)
        {
            await way.ReadExactlyAsync(head);
            var text = new byte[BitConverter.ToInt32(head, 4)];
            await way.ReadExactlyAsync(text);
            int kind = BitConverter.ToInt32(head);
            var m = JsonNode.Parse(text)!;
            if (kind == 4) { lock (Heard) Heard.Add("PONG"); continue; }
            if (kind == 0)
            {
                if (Unknown) { await Send(2, """{"code":4000,"message":"Invalid Client ID"}"""); return; }
                // In pieces, as it can come through a pipe.
                await Send(1, """{"cmd":"DISPATCH","evt":"READY","data":{"v":1,"config":{},"user":{"id":"1"}}}""", 5);
                await Send(3, "{}");
                continue;
            }
            string cmd = (string)m["cmd"]!, about = (string?)m["evt"] ?? "", id = (string)m["nonce"]!;
            var args = m["args"]!;
            lock (Heard) Heard.Add((cmd + " " + about + " " + ((string?)args["channel_id"] ?? "")).TrimEnd());
            Before?.Invoke(cmd);
            string? wrong = null; JsonNode? data = new JsonObject();
            switch (cmd)
            {
                case "AUTHORIZE":
                    Challenge = (string)args["code_challenge"]!;
                    if (NotYours) wrong = "OAuth2 Error: invalid_scope: The requested scope is invalid, unknown, or malformed."; else if (Refuses) wrong = "OAuth2 Error: access_denied: The resource owner or authorization server denied the request";
                    else data = new JsonObject { ["code"] = "a-code" };
                    break;
                case "AUTHENTICATE": if ((string)args["access_token"]! != Good) wrong = "Invalid access token"; break;
                case "GET_VOICE_SETTINGS": data = Set(); break;
                case "SET_VOICE_SETTINGS": if (args["mute"] is { } mute) Muted = (bool)mute; if (args["deaf"] is { } deaf) Deaf = (bool)deaf; data = Set(); break;
                case "GET_SELECTED_VOICE_CHANNEL": data = Room?.DeepClone(); break;
                case "SELECT_VOICE_CHANNEL": Room = null; data = null; break;
            }
            await Send(1, new JsonObject { ["cmd"] = cmd, ["nonce"] = id, ["evt"] = wrong != null ? "ERROR" : null, ["data"] = wrong != null ? new JsonObject { ["code"] = 5000, ["message"] = wrong } : data }.ToJsonString());
            if (cmd == "SELECT_VOICE_CHANNEL") await Say("VOICE_CHANNEL_SELECT", """{"channel_id":null,"guild_id":null}""");
        }
    }

    JsonObject Set() => new() { ["mute"] = Muted, ["deaf"] = Deaf, ["mode"] = new JsonObject { ["type"] = "VOICE_ACTIVITY" } };

    async Task Send(int kind, string json, int pieces = 1)
    {
        var text = Encoding.UTF8.GetBytes(json);
        byte[] all = [.. BitConverter.GetBytes(kind), .. BitConverter.GetBytes(text.Length), .. text];
        await _one.WaitAsync();
        try { foreach (var part in all.Chunk((all.Length + pieces - 1) / pieces)) { await _way!.WriteAsync(part); if (pieces > 1) await Task.Delay(10); } } finally { _one.Release(); }
    }
    public Task Say(string what, string data) => Send(1, $$"""{"cmd":"DISPATCH","evt":"{{what}}","data":{{data}}}""");
    public void Quit() => _way?.Close();

    public static JsonObject Person(string id, string name, string? nick = null, bool muted = false, bool deaf = false) => new()
    {
        ["nick"] = nick, ["mute"] = false, ["volume"] = 100,
        ["voice_state"] = new JsonObject { ["mute"] = false, ["deaf"] = false, ["self_mute"] = muted, ["self_deaf"] = deaf, ["suppress"] = false },
        ["user"] = new JsonObject { ["id"] = id, ["username"] = name, ["avatar"] = id == "11" ? "abc123" : null }
    };
    public static JsonObject Channel(string id, string name, params JsonObject[] people) => new() { ["id"] = id, ["name"] = name, ["type"] = 2, ["voice_states"] = new JsonArray([.. people]) };

    public void Dispose() { _door.Stop(); _web.Stop(); _way?.Dispose(); }
}

static class Discords
{
    /// <summary>The connection itself, with everything that can go wrong.</summary>
    public static void Connection(Action<string, bool> check)
    {
        using var d = new PretendDiscord();
        VoiceNow? now = null; DiscordPass? kept = null; int told = 0; bool ready = false;
        Discord Made() => new(d.Knock, v => { now = v; told++; }, k => kept = k) { Tokens = d.Tokens };
        bool Until(Func<bool> so) { for (int i = 0; i < 300; i++) { if (so()) return true; Thread.Sleep(10); } return false; }
        DiscordException? Fails(DiscordPass? with = null) { try { using var s = new CancellationTokenSource(4000); Made().Follow("123456789012345678", with, () => ready = true, s.Token).Wait(); } catch (AggregateException e) { return e.InnerException as DiscordException; } return null; }

        check("a client ID is known by its look", Discord.AppIn(" 123456789012345678\n") == "123456789012345678" && Discord.AppIn("12345") == null && Discord.AppIn("12345678901234567a") == null && Discord.AppIn("some words") == null);
        d.Unknown = true; check("a wrong ID says so", Fails() is { Final: true, Code: 4000 }); d.Unknown = false;
        d.NotYours = true; check("someone else's app says so", Fails() is { Final: true } a && a.Message.Contains("own app")); d.NotYours = false;
        d.Refuses = true; check("no is no", Fails() is { Final: true } b && b.Message == "Discord wasn't connected"); d.Refuses = false;
        d.NotPublic = true; check("Public Client that is still off says so", Fails() is { Final: true } c && c.Message.Contains("Public Client")); d.NotPublic = false;
        check("nothing was kept from any of that", kept == null && !ready);

        d.Room = PretendDiscord.Channel("77", "Study room", PretendDiscord.Person("11", "sam", "Sam"), PretendDiscord.Person("12", "kim", null, muted: true));
        using var stop = new CancellationTokenSource();
        var link = Made(); var run = link.Follow("123456789012345678", null, () => ready = true, stop.Token);
        check("the first time it asks, and keeps what it's given", Until(() => ready) && kept is { App: "123456789012345678", Access: "pass-1", Refresh: "again-0" } && kept.Till > DateTime.UtcNow.AddDays(6) && !d.Form.Contains("secret") && d.Form.Contains("code_verifier="));
        check("it knows the call and who's in it", Until(() => now?.Room is { Name: "Study room", People.Count: 2 }) && now!.Room!.People[0] is { Name: "Sam", Muted: false, Picture: "https://cdn.discordapp.com/avatars/11/abc123.png?size=128" } && now.Room.People[1] is { Name: "kim", Muted: true, Picture: "" });
        check("it answers when Discord asks if it's still there", d.Heard.Contains("PONG"));
        check("it listens to that channel only", Until(() => { lock (d.Heard) return d.Heard.Contains("SUBSCRIBE SPEAKING_START 77"); }));
        d.Say("SPEAKING_START", """{"channel_id":"77","user_id":"11"}""").Wait(); check("it hears who starts talking", Until(() => now!.Room!.People[0].Talking && !now.Room.People[1].Talking));
        int before = told; d.Say("SPEAKING_START", """{"channel_id":"77","user_id":"11"}""").Wait(); d.Say("SPEAKING_STOP", """{"channel_id":"77","user_id":"11"}""").Wait(); check("and who stops, without telling the same twice", Until(() => !now!.Room!.People[0].Talking) && told == before + 1);
        d.Say("VOICE_STATE_CREATE", PretendDiscord.Person("13", "lee").ToJsonString()).Wait(); check("someone comes", Until(() => now!.Room!.People.Count == 3));
        d.Say("VOICE_STATE_UPDATE", PretendDiscord.Person("11", "sam", "Sam", deaf: true).ToJsonString()).Wait(); check("someone deafens, and keeps their place", Until(() => now!.Room!.People[0].Deaf));
        d.Say("VOICE_STATE_DELETE", PretendDiscord.Person("12", "kim").ToJsonString()).Wait(); check("someone leaves", Until(() => now!.Room!.People.Count == 2 && now.Room.People.All(p => p.Id != "12")));
        link.Mute(true).Wait(); check("mute", d.Muted && now!.Muted && !now.Deaf); link.Mute(false).Wait(); check("unmute", !d.Muted && !now!.Muted);
        link.Deafen(true).Wait(); check("who is deafened is muted too, as in Discord", d.Deaf && now!.Deaf && now.Muted); link.Deafen(false).Wait();
        d.Say("VOICE_SETTINGS_UPDATE", """{"mute":true,"deaf":false}""").Wait(); check("muted in Discord itself shows as well", Until(() => now!.Muted));

        d.Room = PretendDiscord.Channel("88", "", PretendDiscord.Person("11", "sam")); d.Say("VOICE_CHANNEL_SELECT", """{"channel_id":"88","guild_id":null}""").Wait();
        check("another channel takes its place", Until(() => now!.Room is { Id: "88", Name: "Voice call", People.Count: 1 }) && Until(() => { lock (d.Heard) return d.Heard.Contains("UNSUBSCRIBE SPEAKING_START 77") && d.Heard.Contains("SUBSCRIBE SPEAKING_START 88"); }));
        d.Say("SPEAKING_START", """{"channel_id":"77","user_id":"11"}""").Wait(); d.Say("SOMETHING_NEW", """{"a":[1,2]}""").Wait(); d.Say("VOICE_STATE_CREATE", "null").Wait(); d.Say("VOICE_STATE_CREATE", PretendDiscord.Person("14", "ana").ToJsonString()).Wait();
        check("what belongs to the old one, or isn't known, does no harm", Until(() => now!.Room!.People.Count == 2) && !now!.Room!.People[0].Talking);
        link.Leave().Wait(); check("leaving the call", Until(() => now!.Room == null) && d.Room == null);
        stop.Cancel(); try { run.Wait(3000); } catch (AggregateException e) { check("it stops when it's told to", e.InnerException is OperationCanceledException); }

        // The next time nobody is asked.
        lock (d.Heard) d.Heard.Clear(); ready = false; using var again = new CancellationTokenSource(); run = Made().Follow(kept!.App, kept, () => ready = true, again.Token);
        check("the next time it just connects", Until(() => ready) && !d.Heard.Contains("AUTHORIZE") && d.Renewed == 0);
        d.Quit(); bool ended = false; try { ended = run.Wait(3000) && run.Result; } catch (AggregateException e) { ended = e.InnerException is DiscordException { Final: false }; } check("Discord closing ends it, and it may try again", ended);
        ready = false; using var third = new CancellationTokenSource(); run = Made().Follow(kept!.App, kept with { Till = DateTime.UtcNow.AddMinutes(-1) }, () => ready = true, third.Token); check("an old pass is renewed", Until(() => ready) && d.Renewed == 1 && kept!.Access == "pass-2"); third.Cancel(); Thread.Sleep(100);
        ready = false; using var fourth = new CancellationTokenSource(); run = Made().Follow(kept!.App, kept with { Access = "stale" }, () => ready = true, fourth.Token); check("so is one that Discord doesn't take any more", Until(() => ready) && d.Renewed == 2); fourth.Cancel(); Thread.Sleep(100);
        d.SignedOut = true; check("taken back in Discord means connecting again", Fails(kept! with { Access = "stale" }) is { Final: true }); d.SignedOut = false;
        var none = new Discord(_ => Task.FromResult<Stream?>(null), _ => { }, _ => { }); check("without Discord there is nothing to do", !none.Follow("1", null, () => { }, default).Result);
    }
}
