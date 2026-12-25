using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FaceUnlock.Notch;

/// <summary>Someone in the voice channel.</summary>
/// <param name="Picture">Where their picture is, or nothing if they have none.</param>
public sealed record Talker(string Id, string Name, string Picture, bool Muted, bool Deaf, bool Talking);

/// <summary>The voice channel the person is in.</summary>
public sealed record VoiceRoom(string Id, string Name, IReadOnlyList<Talker> People);

/// <summary>What the notch knows of Discord's voice call.</summary>
public sealed record VoiceNow(bool Muted, bool Deaf, VoiceRoom? Room);

/// <summary>What is kept to be let in again: the app's number, and what Discord gave for it.</summary>
public sealed record DiscordPass(string App, string Access, string Refresh, DateTime Till);

/// <param name="Final">Trying again by itself wouldn't help. The person has to do something.</param>
public sealed class DiscordException(string words, bool final, int code = 0) : Exception(words)
{
    public bool Final => final;
    public int Code => code;
}

/// <summary>
/// The Discord app on this computer, over the connection that it has for other apps. Discord only lets an app read and
/// change the voice call for the person who made that app, or once Discord itself has approved it. So everyone who
/// wants this makes an app of their own, which is free. Nothing here sees a password or Discord's own sign-in.
/// </summary>
public sealed class Discord(Func<CancellationToken, Task<Stream?>> door, Action<VoiceNow> told, Action<DiscordPass> keep)
{
    public const string AppsPage = "https://discord.com/developers/applications";
    /// <summary>What has to be written on the app's page. Discord never opens it for this.</summary>
    public const string Redirect = "http://localhost";
    static readonly string[] Scopes = ["rpc", "rpc.voice.read", "rpc.voice.write"];

    // Tests have a pretend Discord here.
    public string Tokens { get; init; } = "https://discord.com/api/oauth2/token";
    static readonly HttpClient Web = new() { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 1_000_000 };

    /// <summary>The number of an app, if that is what the text is.</summary>
    public static string? AppIn(string text) => text.Trim() is { Length: >= 17 and <= 20 } t && t.All(char.IsAsciiDigit) ? t : null;

    /// <summary>Discord's own connection for apps. Null when it isn't running.</summary>
    public static async Task<Stream?> Pipe(CancellationToken stop)
    {
        for (int i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);
            try { await pipe.ConnectAsync(60, stop); return pipe; }
            catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { pipe.Dispose(); }
            catch { pipe.Dispose(); throw; }
        }
        return null;
    }

    Stream? _way;
    readonly SemaphoreSlim _writing = new(1, 1);
    readonly ConcurrentDictionary<string, (TaskCompletionSource<JsonElement> Done, Action<JsonElement>? First)> _asked = new();
    // Only touched where messages are read, so they are never changed at the same time.
    readonly Dictionary<string, Talker> _people = [];
    readonly HashSet<string> _talking = [];
    string? _room;
    string _roomName = "";
    bool _muted, _deaf;
    VoiceNow? _last;

    /// <summary>
    /// Connects, and tells what happens until Discord closes or it's stopped. Without a pass, Discord asks the person first.
    /// </summary>
    /// <returns>False when Discord isn't running.</returns>
    public async Task<bool> Follow(string app, DiscordPass? pass, Action ready, CancellationToken stop)
    {
        using var over = CancellationTokenSource.CreateLinkedTokenSource(stop);
        await using var way = await door(over.Token);
        if (way == null) return false;
        _way = way;
        var hello = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reading = Listen(way, hello, over.Token);
        try
        {
            await Send(0, new { v = 1, client_id = app }, over.Token);
            await First(hello.Task.WaitAsync(TimeSpan.FromSeconds(15), over.Token), reading);
            await First(Enter(app, pass, over.Token), reading);
            ready();
            await reading;
            return true;
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or TimeoutException or HttpRequestException) { throw new DiscordException("Lost the connection to Discord", false); }
        finally
        {
            over.Cancel();
            _way = null;
            foreach (var key in _asked.Keys) if (_asked.TryRemove(key, out var a)) a.Done.TrySetCanceled(CancellationToken.None);
            try { await reading; } catch (Exception) { } // it was told already
        }
    }

    /// <summary>Waits for something, but not longer than the connection lasts. What ended the connection says more than what that broke.</summary>
    static async Task First(Task what, Task reading)
    {
        if (await Task.WhenAny(what, reading) == reading) { _ = what.ContinueWith(t => t.Exception, TaskScheduler.Default); await reading; throw new IOException(); }
        await what;
    }

    async Task Enter(string app, DiscordPass? pass, CancellationToken stop)
    {
        if (pass != null && pass.Till < DateTime.UtcNow.AddMinutes(5)) pass = await Renew(pass, stop);
        if (pass != null)
        {
            try { await Ask("AUTHENTICATE", new { access_token = pass.Access }, stop: stop); }
            catch (DiscordException)
            {
                // It may have been taken back, or just be too old by Discord's own clock.
                pass = await Renew(pass, stop);
                await Ask("AUTHENTICATE", new { access_token = pass.Access }, stop: stop);
            }
        }
        else await Ask("AUTHENTICATE", new { access_token = (await SignIn(app, stop)).Access }, stop: stop);

        // Listening comes before asking for how it is now, so nothing can happen in between unseen.
        await Ask("SUBSCRIBE", new { }, "VOICE_SETTINGS_UPDATE", stop: stop);
        await Ask("SUBSCRIBE", new { }, "VOICE_CHANNEL_SELECT", stop: stop);
        await Ask("GET_VOICE_SETTINGS", new { }, first: Settings, stop: stop);
        await Ask("GET_SELECTED_VOICE_CHANNEL", new { }, first: Enter, stop: stop);
    }

    // ---- being let in ----

    static string Url64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Discord asks the person in its own window. That can take as long as they like, up to five minutes.</summary>
    async Task<DiscordPass> SignIn(string app, CancellationToken stop)
    {
        string proof = Url64(RandomNumberGenerator.GetBytes(48));
        JsonElement said;
        try
        {
            said = await Ask("AUTHORIZE", new { client_id = app, scopes = Scopes, code_challenge = Url64(SHA256.HashData(Encoding.ASCII.GetBytes(proof))), code_challenge_method = "S256" }, seconds: 300, stop: stop);
        }
        catch (DiscordException e) when (!e.Final)
        {
            throw new DiscordException(e.Message.Contains("access_denied") ? "Discord wasn't connected"
                : e.Message.Contains("invalid_scope") ? "That isn't your own app. Make one first"
                : e.Message.Contains("redirect", StringComparison.OrdinalIgnoreCase) ? "Add the redirect http://localhost first"
                : "Discord said no. Check the three steps", true);
        }
        return await Trade(app, stop, ("grant_type", "authorization_code"), ("code", Word(said, "code")), ("code_verifier", proof));
    }

    async Task<DiscordPass> Renew(DiscordPass old, CancellationToken stop) => await Trade(old.App, stop, ("grant_type", "refresh_token"), ("refresh_token", old.Refresh));

    async Task<DiscordPass> Trade(string app, CancellationToken stop, params (string Name, string Value)[] form)
    {
        using var body = new FormUrlEncodedContent(form.Append(("client_id", app)).Select(p => new KeyValuePair<string, string>(p.Item1, p.Item2)));
        using var answer = await Web.PostAsync(Tokens, body, stop);
        var text = await answer.Content.ReadAsStringAsync(stop);
        JsonElement said;
        try { using var all = JsonDocument.Parse(text); said = all.RootElement.Clone(); } catch (JsonException) { said = default; }
        if (answer.IsSuccessStatusCode && Word(said, "access_token") is { Length: > 0 } access)
        {
            var pass = new DiscordPass(app, access, Word(said, "refresh_token"), DateTime.UtcNow.AddSeconds(said.TryGetProperty("expires_in", out var s) && s.TryGetInt32(out int n) ? n : 3600));
            keep(pass);
            return pass;
        }
        throw Word(said, "error") switch
        {
            "invalid_client" or "unauthorized_client" => new DiscordException("Turn on Public Client, then try again", true),
            "invalid_grant" => new DiscordException("Discord has signed the notch out", true),
            _ => new DiscordException("Can't reach Discord right now", (int)answer.StatusCode is >= 400 and < 500 and not 429)
        };
    }

    // ---- what the notch wants ----

    /// <summary>
    /// Discord keeps this only for as long as the notch is connected, so its own shortcut comes first. This is for when that did nothing.
    /// </summary>
    public Task Mute(bool on) => Ask("SET_VOICE_SETTINGS", new { mute = on }, first: Settings);
    public Task Deafen(bool on) => Ask("SET_VOICE_SETTINGS", new { deaf = on }, first: Settings);
    public Task Leave() => Ask("SELECT_VOICE_CHANNEL", new { channel_id = (string?)null });

    // ---- the messages ----

    /// <param name="first">Done with the answer before the next message is looked at.</param>
    async Task<JsonElement> Ask(string what, object with, string? about = null, Action<JsonElement>? first = null, int seconds = 15, CancellationToken stop = default)
    {
        var id = Guid.NewGuid().ToString();
        var done = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _asked[id] = (done, first);
        try
        {
            await Send(1, about == null ? new { cmd = what, args = with, nonce = id } : new { cmd = what, args = with, evt = about, nonce = id }, stop);
            return await done.Task.WaitAsync(TimeSpan.FromSeconds(seconds), stop);
        }
        finally { _asked.TryRemove(id, out _); }
    }

    async Task Send(int kind, object what, CancellationToken stop)
    {
        var way = _way ?? throw new IOException();
        var text = JsonSerializer.SerializeToUtf8Bytes(what);
        var all = new byte[8 + text.Length];
        BitConverter.TryWriteBytes(all, kind);
        BitConverter.TryWriteBytes(all.AsSpan(4), text.Length);
        text.CopyTo(all, 8);
        await _writing.WaitAsync(stop);
        try { await way.WriteAsync(all, stop); await way.FlushAsync(stop); } finally { _writing.Release(); }
    }

    async Task Listen(Stream way, TaskCompletionSource hello, CancellationToken stop)
    {
        await Task.Yield();
        var head = new byte[8];
        while (true)
        {
            try { await way.ReadExactlyAsync(head, stop); } catch (EndOfStreamException) { return; }
            int kind = BitConverter.ToInt32(head), length = BitConverter.ToInt32(head, 4);
            if (length is < 0 or > 16_000_000) throw new IOException();
            var text = new byte[length];
            await way.ReadExactlyAsync(text, stop);
            JsonElement m;
            try { using var all = JsonDocument.Parse(text); m = all.RootElement.Clone(); } catch (JsonException) { continue; }
            if (kind == 3) { await Send(4, m, stop); continue; }
            if (kind == 2)
            {
                int code = Number(m, "code");
                throw code == 4000 ? new DiscordException("Discord doesn't know that ID. Copy it again", true, code) : new DiscordException("Discord closed the connection", false, code);
            }
            if (kind != 1) continue;
            m.TryGetProperty("data", out var data);
            string about = Word(m, "evt");
            if (Word(m, "nonce") is { Length: > 0 } id)
            {
                if (!_asked.TryRemove(id, out var a)) continue;
                if (about == "ERROR") { a.Done.TrySetException(new DiscordException(Word(data, "message"), false, Number(data, "code"))); continue; }
                a.First?.Invoke(data);
                a.Done.TrySetResult(data);
            }
            else if (about == "READY") hello.TrySetResult();
            else Happened(about, data, stop);
        }
    }

    static readonly string[] OfRoom = ["VOICE_STATE_CREATE", "VOICE_STATE_UPDATE", "VOICE_STATE_DELETE", "SPEAKING_START", "SPEAKING_STOP"];

    void Happened(string what, JsonElement data, CancellationToken stop)
    {
        switch (what)
        {
            case "VOICE_SETTINGS_UPDATE": Settings(data); break;
            case "VOICE_CHANNEL_SELECT":
                if (Word(data, "channel_id") == "") Enter(default);
                else _ = Quietly(Ask("GET_SELECTED_VOICE_CHANNEL", new { }, first: Enter, stop: stop));
                break;
            case "VOICE_STATE_CREATE" or "VOICE_STATE_UPDATE" when _room != null: Seat(data); Tell(); break;
            case "VOICE_STATE_DELETE" when data.ValueKind == JsonValueKind.Object && data.TryGetProperty("user", out var gone):
                _people.Remove(Word(gone, "id")); _talking.Remove(Word(gone, "id")); Tell(); break;
            case "SPEAKING_START" when Here(data): _talking.Add(Word(data, "user_id")); Tell(); break;
            case "SPEAKING_STOP" when Here(data): _talking.Remove(Word(data, "user_id")); Tell(); break;
        }
    }
    /// <summary>Someone can still be heard of in the channel that was just left.</summary>
    bool Here(JsonElement data) => _room != null && Word(data, "channel_id") is var at && (at == "" || at == _room);

    static async Task Quietly(Task t) { try { await t; } catch (Exception e) when (e is DiscordException or IOException or ObjectDisposedException or TimeoutException or OperationCanceledException) { } }

    void Settings(JsonElement s)
    {
        if (Flag(s, "mute") is { } m) _muted = m;
        if (Flag(s, "deaf") is { } d) _deaf = d;
        Tell();
    }

    /// <summary>Another channel, or none.</summary>
    void Enter(JsonElement room)
    {
        var id = Word(room, "id");
        if (id != (_room ?? ""))
        {
            // What Discord says about the old one isn't wanted any more.
            if (_room is { } left) foreach (var e in OfRoom) _ = Quietly(Ask("UNSUBSCRIBE", new { channel_id = left }, e));
            _talking.Clear();
            _room = id == "" ? null : id;
            if (_room != null)
            {
                foreach (var e in OfRoom) _ = Quietly(Ask("SUBSCRIBE", new { channel_id = id }, e));
                // Who came while that was being arranged is in this one.
                _ = Quietly(Ask("GET_SELECTED_VOICE_CHANNEL", new { }, first: Enter));
            }
        }
        _people.Clear();
        _roomName = Word(room, "name");
        if (room.ValueKind == JsonValueKind.Object && room.TryGetProperty("voice_states", out var all) && all.ValueKind == JsonValueKind.Array) foreach (var one in all.EnumerateArray()) Seat(one);
        Tell();
    }

    void Seat(JsonElement s)
    {
        if (s.ValueKind != JsonValueKind.Object || !s.TryGetProperty("user", out var user) || Word(user, "id") is not { Length: > 0 } id) return;
        s.TryGetProperty("voice_state", out var v);
        string name = Word(s, "nick"), picture = Word(user, "avatar");
        if (name == "") name = Word(user, "global_name");
        if (name == "") name = Word(user, "username");
        _people[id] = new(id, name, picture.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && picture != "" && id.All(char.IsAsciiDigit) ? $"https://cdn.discordapp.com/avatars/{id}/{picture}.png?size=128" : "",
            Flag(v, "mute") == true || Flag(v, "self_mute") == true || Flag(v, "suppress") == true, Flag(v, "deaf") == true || Flag(v, "self_deaf") == true, false);
    }

    void Tell()
    {
        var now = new VoiceNow(_muted || _deaf, _deaf, _room == null ? null : new(_room, _roomName == "" ? "Voice call" : _roomName, [.. _people.Values.Select(p => p with { Talking = _talking.Contains(p.Id) })]));
        if (_last is { } l && l.Muted == now.Muted && l.Deaf == now.Deaf && l.Room?.Id == now.Room?.Id && l.Room?.Name == now.Room?.Name && (l.Room?.People ?? []).SequenceEqual(now.Room?.People ?? [])) return;
        _last = now;
        told(now);
    }

    static string Word(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    static int Number(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : 0;
    static bool? Flag(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
}
