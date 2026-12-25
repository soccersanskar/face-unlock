using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FaceUnlock.Notch;

/// <summary>
/// The link with Claude Code. When connected, its settings file has hooks that start this program with --claude for
/// each event. That short run hands the event to the notch through a pipe only this Windows account can open.
/// If the notch isn't there, or doesn't answer, Claude Code carries on and asks in its own window as always.
/// </summary>
static class Claude
{
    const string Exe = "FaceUnlockNotch.exe", Flag = "--claude";
    static string PipeName => "FaceUnlockNotch.Claude." + Environment.UserName;
    const int MaxText = 1500;
    /// <summary>How long a request waits in the notch before it goes back to Claude Code's own window.</summary>
    public const int AskSeconds = 60;

    // ---- the short run ----

    public static int Hook()
    {
        try
        {
            using var input = Console.OpenStandardInput();
            if (JsonNode.Parse(input) is not JsonObject o) return 0;
            string Get(string name) => o[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
            var tool = o["tool_input"] as JsonObject;
            string detail = Get("hook_event_name") switch { "Stop" => Get("last_assistant_message"), "StopFailure" => Get("error"), _ => "" };
            foreach (var key in new[] { "command", "file_path", "notebook_path", "pattern", "url", "query" })
                if (detail == "" && tool?[key] is JsonValue v && v.TryGetValue<string>(out var s)) detail = s;
            string name = Get("hook_event_name");
            if (detail == "" && tool != null && name == "PermissionRequest") detail = tool.ToJsonString(Readable);
            // Marked, so that a cut-off request can't be mistaken for the whole of it.
            if (detail.Length > MaxText) detail = detail[..MaxText] + ClaudeAsk.Cut;
            var cwd = Get("cwd").TrimEnd('/', '\\');
            var e = new ClaudeEvent(Get("session_id"), cwd.Split('/', '\\')[^1], name, Get("tool_name"), detail, Get("notification_type"), DateTime.UtcNow);

            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(300);
            pipe.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(e) + "\n"));
            pipe.Flush();
            if (name != "PermissionRequest") return 0;
            var answer = new StreamReader(pipe).ReadLine();
            if (answer is not ("allow" or "deny")) return 0;
            var decision = new JsonObject { ["behavior"] = answer };
            if (answer == "deny") decision["message"] = "Denied by the user from the notch.";
            var result = new JsonObject { ["hookSpecificOutput"] = new JsonObject { ["hookEventName"] = "PermissionRequest", ["decision"] = decision } };
            using var output = Console.OpenStandardOutput();
            output.Write(Encoding.UTF8.GetBytes(result.ToJsonString()));
        }
        // Whatever goes wrong here must not get in Claude Code's way.
        catch (Exception e) when (e is IOException or TimeoutException or JsonException or UnauthorizedAccessException or InvalidOperationException) { }
        return 0;
    }

    /// <summary>Claude Code's status line. Passes on how much of the plan has been used, and says it in the status line itself.</summary>
    public static int Status()
    {
        try
        {
            using var input = Console.OpenStandardInput();
            var said = new MemoryStream();
            input.CopyTo(said);
            // A status line that was there before still gets its turn, and its words come first.
            using var output = Console.OpenStandardOutput();
            var theirs = Before(SettingsFile) is { } before && before["command"] is JsonValue c && c.TryGetValue<string>(out var command) && !command.Contains(StatusFlag) ? Others(command, said.ToArray()) : "";
            output.Write(Encoding.UTF8.GetBytes(theirs));
            output.Flush();
            said.Position = 0;
            if (JsonNode.Parse(said) is not JsonObject o || o["rate_limits"] is not JsonObject all) return 0;
            var l = ReadLimits(all);
            if (l.Hours == null && l.Week == null) return 0;
            if (theirs.Trim() == "") output.Write(Encoding.UTF8.GetBytes(string.Join("  ", new[] { l.Hours is { } h ? $"5 h {h:0}%" : "", l.Week is { } w ? $"week {w:0}%" : "" }.Where(s => s != ""))));
            output.Flush();
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(200);
            pipe.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new ClaudeEvent("", "", LimitsEvent, "", JsonSerializer.Serialize(l), "", DateTime.UtcNow)) + "\n"));
            pipe.Flush();
        }
        catch (Exception e) when (e is IOException or TimeoutException or JsonException or UnauthorizedAccessException or InvalidOperationException) { }
        return 0;
    }

    /// <summary>Runs someone's own status line the way Claude Code does, in the shell that this was started from. Returns what it says.</summary>
    static string Others(string command, byte[] said)
    {
        try
        {
            var start = new ProcessStartInfo { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            var bash = !OperatingSystem.IsWindows() ? "/bin/sh" : Environment.GetEnvironmentVariable("MSYSTEM") is not { Length: > 0 } ? null
                : (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Where(p => !p.Contains("System32", StringComparison.OrdinalIgnoreCase) && !p.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase)).Select(p => { try { return Path.Combine(p.Trim('"'), "bash.exe"); } catch (ArgumentException) { return ""; } }).FirstOrDefault(File.Exists);
            start.FileName = bash ?? "powershell.exe";
            foreach (var a in bash != null ? ["-c", command] : new[] { "-NoProfile", "-Command", command }) start.ArgumentList.Add(a);
            using var p = Process.Start(start);
            if (p == null) return "";
            var words = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            try { p.StandardInput.BaseStream.Write(said); p.StandardInput.Close(); } catch (IOException) { } // it didn't want to hear it
            if (words.Wait(5000)) return words.Result;
            p.Kill(true);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or AggregateException) { }
        return "";
    }

    /// <summary>Where someone's own status line is kept while the notch's is there.</summary>
    static string BeforeFile(string settings) => Path.Combine(Path.GetDirectoryName(settings)!, "statusline.before-notch.json");
    static JsonObject? Before(string settings)
    {
        try { return File.Exists(BeforeFile(settings)) ? JsonNode.Parse(File.ReadAllText(BeforeFile(settings))) as JsonObject : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public const string LimitsEvent = "Limits";
    static Limits ReadLimits(JsonObject all)
    {
        static double? Number(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;
        (double?, DateTime?) One(string name) => all[name] is JsonObject w ? (Number(w["used_percentage"]), Number(w["resets_at"]) is { } s ? DateTime.UnixEpoch.AddSeconds(s) : null) : (null, null);
        var (h, hr) = One("five_hour");
        var (w, wr) = One("seven_day");
        return new("Claude", h, hr, w, wr);
    }

    /// <summary>Puts the notch in Claude Code's status line, or takes it out. Someone's own status line keeps working, and comes back as it was.
    /// Returns what went wrong, or null.</summary>
    public static string? StatusLine(bool on, string exe, string? path = null) { lock (Changing) return SetStatusLine(on, exe, path); }
    /// <summary>Only one change to Claude Code's settings at a time, or one would undo the other.</summary>
    static readonly object Changing = new();
    static string? SetStatusLine(bool on, string exe, string? path)
    {
        path ??= SettingsFile;
        try
        {
            if (!File.Exists(path) && !on) return null;
            if (on && !Directory.Exists(Path.GetDirectoryName(path))) return "Claude Code isn't on this PC";
            var text = File.Exists(path) ? File.ReadAllText(path) : "{}";
            if (JsonNode.Parse(text.Trim() == "" ? "{}" : text) is not JsonObject all) return "Can't read Claude Code's settings";
            bool ours = (all["statusLine"] as JsonObject)?["command"] is JsonValue v && v.TryGetValue<string>(out var s) && s.Contains(StatusFlag);
            if (!on && !ours) return null;
            if (on)
            {
                // It goes through Git Bash or PowerShell, whichever is there. A path without spaces and with these slashes works in both.
                exe = exe.Replace('\\', '/');
                if (exe.Contains(' ')) return "Can't add it to the status line on this PC";
                var line = new JsonObject { ["type"] = "command" };
                if (!ours)
                {
                    if (all["statusLine"] is JsonObject theirs)
                    {
                        File.WriteAllText(BeforeFile(path), theirs.ToJsonString(Readable) + "\n");
                        line = (JsonObject)theirs.DeepClone(); // how it's laid out stays the same
                    }
                    else File.Delete(BeforeFile(path));
                }
                else line = (JsonObject)all["statusLine"]!.DeepClone();
                line["command"] = exe + " " + StatusFlag;
                all["statusLine"] = line;
            }
            else if (Before(path) is { } before) all["statusLine"] = before.DeepClone();
            else all.Remove("statusLine");
            if (File.Exists(path)) File.Copy(path, path + ".before-notch", true);
            File.WriteAllText(path + ".new", all.ToJsonString(Readable) + "\n");
            File.Move(path + ".new", path, true);
            if (!on) File.Delete(BeforeFile(path));
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException) { return "Can't change Claude Code's settings"; }
    }
    public const string StatusFlag = "--claude-status";

    // ---- the notch's side ----

    /// <param name="ask">Shows a request. Its task ends with allow, deny, or nothing to leave it to Claude Code.</param>
    public static async Task Listen(Action<ClaudeEvent> heard, Func<ClaudeEvent, CancellationToken, Task<string>> ask)
    {
        while (true)
        {
            NamedPipeServerStream pipe;
            try { pipe = new(PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(5000); continue; }
            try { await pipe.WaitForConnectionAsync(); }
            catch (IOException) { pipe.Dispose(); continue; }
            _ = Serve(pipe, heard, ask);
        }
    }

    static async Task Serve(NamedPipeServerStream pipe, Action<ClaudeEvent> heard, Func<ClaudeEvent, CancellationToken, Task<string>> ask)
    {
        try
        {
            using (pipe)
            {
                using var soon = new CancellationTokenSource(3000);
                var reader = new StreamReader(pipe);
                var line = await reader.ReadLineAsync(soon.Token);
                if (line == null || JsonSerializer.Deserialize<ClaudeEvent>(line) is not { } e) return;
                heard(e);
                if (e.Event != "PermissionRequest") return;
                // If it was answered in Claude Code's own window, the other side goes away and the request with it.
                using var gone = new CancellationTokenSource();
                var watching = reader.ReadLineAsync(gone.Token).AsTask().ContinueWith(_ => gone.Cancel(), TaskScheduler.Default);
                var answer = await ask(e, gone.Token);
                if (!gone.IsCancellationRequested)
                {
                    await pipe.WriteAsync(Encoding.UTF8.GetBytes(answer + "\n"));
                    await pipe.FlushAsync();
                    await Task.WhenAny(watching, Task.Delay(2000)); // until it has been read
                }
            }
        }
        catch (Exception e) when (e is IOException or JsonException or OperationCanceledException or ObjectDisposedException) { }
    }

    // ---- connecting ----

    static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly string[] Events = ["SessionStart", "UserPromptSubmit", "PreToolUse", "PermissionRequest", "Notification", "Stop", Failure, "SessionEnd"];
    /// <summary>Claude Code has this one since 2.1.78. For a while a version that didn't know an event left out its whole settings file.</summary>
    const string Failure = "StopFailure";
    static readonly Version FailureSince = new(2, 1, 78);

    /// <summary>False only if this PC has a Claude Code that is too old to tell when it fails. It keeps itself up to date, so that's rare.</summary>
    static bool TellsFailure()
    {
        if (!OperatingSystem.IsWindows()) return true;
        try
        {
            var own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe");
            var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = Environment.SystemDirectory };
            start.Arguments = File.Exists(own) ? $"/d /s /c \"\"{own}\" --version\"" : "/d /c claude --version";
            using var p = Process.Start(start);
            if (p == null) return true;
            p.StandardInput.Close();
            _ = p.StandardError.ReadToEndAsync();
            var said = p.StandardOutput.ReadToEndAsync();
            if (!said.Wait(10000)) { p.Kill(true); return true; }
            return NewEnough(said.Result);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or AggregateException) { return true; }
    }
    public static bool NewEnough(string said) => !Version.TryParse(said.Trim().Split(' ')[0], out var v) || v >= FailureSince;

    public static string SettingsFile => Path.Combine(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude"), "settings.json");

    /// <summary>Adds the hooks to Claude Code's settings, or takes them out again. Everything else in the file stays.
    /// Returns what went wrong, or null.</summary>
    public static string? Connect(bool on, string exe, string? path = null)
    {
        bool failure = on && TellsFailure();
        lock (Changing) return SetHooks(on, exe, path, failure);
    }
    static string? SetHooks(bool on, string exe, string? path, bool failure)
    {
        path ??= SettingsFile;
        try
        {
            if (!File.Exists(path) && !on) return null;
            if (on && !Directory.Exists(Path.GetDirectoryName(path))) return "Claude Code isn't on this PC";
            var text = File.Exists(path) ? File.ReadAllText(path) : "{}";
            if (JsonNode.Parse(text.Trim() == "" ? "{}" : text) is not JsonObject all) return "Can't read Claude Code's settings";
            if (all["hooks"] is not (null or JsonObject)) return "Can't read Claude Code's settings";
            var hooks = all["hooks"] as JsonObject ?? [];
            bool had = Remove(hooks);
            if (!on && !had) return null;
            if (on)
                foreach (var name in failure ? Events : Events.Where(e => e != Failure))
                {
                    var hook = new JsonObject { ["type"] = "command", ["command"] = exe, ["args"] = new JsonArray(Flag) };
                    if (name == "PermissionRequest") hook["timeout"] = AskSeconds + 15; else { hook["async"] = true; hook["timeout"] = 10; }
                    if (hooks[name] is not JsonArray list) hooks[name] = list = [];
                    list.Add((JsonNode)new JsonObject { ["hooks"] = new JsonArray(hook) });
                }
            if (hooks.Count == 0) all.Remove("hooks"); else if (all["hooks"] == null) all["hooks"] = hooks;
            if (File.Exists(path)) File.Copy(path, path + ".before-notch", true);
            File.WriteAllText(path + ".new", all.ToJsonString(Readable) + "\n");
            File.Move(path + ".new", path, true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException) { return "Can't change Claude Code's settings"; }
    }

    /// <summary>Sets the hooks again if an update has moved this program, or listens for more than before.</summary>
    public static void Follow(string exe, string? path = null)
    {
        path ??= SettingsFile;
        try
        {
            var text = File.Exists(path) ? File.ReadAllText(path) : "";
            if (text.Contains(Exe, StringComparison.OrdinalIgnoreCase) && (!text.Contains(exe.Replace(@"\", @"\\"), StringComparison.OrdinalIgnoreCase) || !text.Contains("\"StopFailure\""))) Connect(true, exe, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static bool Remove(JsonObject hooks)
    {
        bool found = false;
        foreach (var (name, value) in hooks.ToArray())
        {
            if (value is not JsonArray groups) continue;
            foreach (var group in groups.ToArray())
            {
                if (group?["hooks"] is not JsonArray list) continue;
                foreach (var h in list.ToArray())
                    if (h?["command"] is JsonValue c && c.TryGetValue<string>(out var s) && s.EndsWith(Exe, StringComparison.OrdinalIgnoreCase)) { list.Remove(h); found = true; }
                if (list.Count == 0 && found) groups.Remove(group);
            }
            if (groups.Count == 0) hooks.Remove(name);
        }
        return found;
    }
}
