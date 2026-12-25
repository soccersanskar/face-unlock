using System.Text;
using System.Text.Json.Nodes;

namespace FaceUnlock.Notch;

/// <summary>
/// Follows Codex by reading the log it writes for each session, as it grows. It only reads. Codex doesn't write down
/// that it is waiting for an answer, so requests can't be shown or answered here.
/// </summary>
public sealed class Codex(string? folder = null)
{
    public static string Folder => Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex"), "sessions");

    readonly string _folder = folder ?? Folder;
    sealed class Log { public long At; public string Id = "", Project = ""; public byte[] Rest = []; public bool Skip; }
    readonly Dictionary<string, Log> _logs = [];
    DateTime _scan;
    const int Most = 400_000;

    /// <summary>Reads what is new. Returns the events, and the limits if they were mentioned.</summary>
    public (List<ClaudeEvent> Events, Limits? Limits) Read(DateTime utc)
    {
        var events = new List<ClaudeEvent>();
        Limits? limits = null;
        try
        {
            if (utc - _scan > TimeSpan.FromSeconds(12) && Directory.Exists(_folder))
            {
                _scan = utc;
                foreach (var f in new DirectoryInfo(_folder).EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories))
                    if (utc - f.LastWriteTimeUtc < TimeSpan.FromMinutes(20)) _logs.TryAdd(f.FullName, new());
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var (path, log) in _logs.ToArray())
        {
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (log.At == 0)
                {
                    // The first line says which session it is. A long log is then picked up near its end.
                    using var first = new StreamReader(file, Encoding.UTF8, false, 4096, true);
                    if (first.ReadLine() is not { } line || JsonNode.Parse(line)?["payload"] is not JsonObject meta) continue;
                    log.Id = "codex " + (Say(meta["id"]) ?? Say(meta["session_id"]) ?? path);
                    log.Project = (Say(meta["cwd"]) ?? "").TrimEnd('/', '\\').Split('/', '\\')[^1];
                    // Helpers that a session starts have a log too. The session itself says enough.
                    log.Skip = meta["parent_thread_id"] is JsonValue;
                    log.At = Math.Max(0, file.Length - Most);
                    if (log.At > 0) log.Rest = [0]; // begins inside a line, which can't be read
                }
                if (log.Skip || file.Length <= log.At) continue;
                file.Position = log.At;
                var more = new byte[Math.Min(file.Length - log.At, 4 * Most)];
                int n = file.Read(more);
                log.At += n;
                byte[] all = [.. log.Rest, .. more.AsSpan(0, n)];
                int end = Array.LastIndexOf(all, (byte)'\n') + 1;
                log.Rest = all[end..];
                foreach (var line in Encoding.UTF8.GetString(all, 0, end).Split('\n')) One(log, line, events, ref limits);
            }
            catch (FileNotFoundException) { _logs.Remove(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
        }
        return (events, limits);
    }

    static string? Say(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    static double? Number(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;

    static void One(Log log, string line, List<ClaudeEvent> events, ref Limits? limits)
    {
        JsonNode? o;
        try { o = JsonNode.Parse(line); } catch (System.Text.Json.JsonException) { return; }
        if (o is not JsonObject || o["payload"] is not JsonObject p) return;
        var at = DateTime.TryParse(Say(o["timestamp"]), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : DateTime.UtcNow;
        void Add(string name, string tool = "", string detail = "") =>
            events.Add(new(log.Id, log.Project, name, tool, detail.Length > 1500 ? detail[..1500] + "…" : detail, "", at, "Codex"));
        switch (Say(o["type"]), Say(p["type"]))
        {
            case ("event_msg", "task_started"): Add("UserPromptSubmit"); break;
            case ("event_msg", "task_complete"): Add("Stop", detail: Say(p["last_agent_message"]) ?? ""); break;
            case ("event_msg", "turn_aborted"): Add("Notification"); events[^1] = events[^1] with { Kind = "idle_prompt" }; break;
            case ("event_msg", "token_count"):
                if (p["rate_limits"] is not JsonObject r) break;
                double? hours = null, week = null;
                DateTime? hoursAt = null, weekAt = null;
                foreach (var name in new[] { "primary", "secondary" })
                {
                    // Which of the two is the week differs, so it goes by how long they are.
                    if (r[name] is not JsonObject w || Number(w["used_percent"]) is not { } used) continue;
                    DateTime? reset = Number(w["resets_at"]) is { } s ? DateTime.UnixEpoch.AddSeconds(s) : null;
                    if (Number(w["window_minutes"]) > 1440) (week, weekAt) = (used, reset); else (hours, hoursAt) = (used, reset);
                }
                if (hours != null || week != null) limits = new("Codex", hours, hoursAt, week, weekAt);
                break;
            case ("response_item", "function_call" or "custom_tool_call"): Add("PreToolUse", "Bash", Command(p)); break;
        }
    }

    /// <summary>What a tool call runs, as far as it can be told.</summary>
    static string Command(JsonObject p)
    {
        var raw = Say(p["arguments"]) ?? Say(p["input"]) ?? "";
        try
        {
            if (JsonNode.Parse(raw) is JsonObject a)
                foreach (var key in new[] { "command", "cmd" })
                    if (a[key] is JsonArray parts) return string.Join(' ', parts.Select(Say)); else if (Say(a[key]) is { } s) return s;
        }
        catch (System.Text.Json.JsonException) { }
        return Say(p["name"]) ?? "a tool";
    }
}
