namespace FaceUnlock.Notch;

public enum Doing { Working, Asking, Waiting, Done, Failed }

/// <summary>One session of Claude Code, as told by its hooks, or of Codex, as told by its log.</summary>
public sealed record ClaudeSession(string Id, string Project, Doing Doing, string Line, DateTime At, string Agent = "Claude");

/// <summary>Claude Code wants to do something and asks first.</summary>
public sealed record ClaudeAsk(string Session, string Project, string What, string Detail)
{
    /// <summary>Ends a request that was too long to pass on whole.</summary>
    public const string Cut = "\n… and more, not shown here";
}

/// <summary>What a hook passes on: only what the notch shows, never the whole conversation.</summary>
public sealed record ClaudeEvent(string Session, string Project, string Event, string Tool, string Detail, string Kind, DateTime At, string Agent = "Claude");

/// <summary>Turns the hook events into something to look at. No Windows code in here, so the tests can run it.</summary>
public sealed class ClaudeState
{
    readonly Dictionary<string, ClaudeSession> _all = [];
    /// <summary>The newest first. One that stopped without saying so drops out after a while.</summary>
    public IReadOnlyList<ClaudeSession> Sessions(DateTime utc) =>
        [.. _all.Values.Where(s => utc - s.At < (s.Doing == Doing.Working ? TimeSpan.FromMinutes(15) : TimeSpan.FromHours(3))).OrderByDescending(s => s.At)];

    /// <summary>Returns the session if it has just finished an answer, or had to give up on it.</summary>
    public ClaudeSession? Feed(ClaudeEvent e)
    {
        var old = _all.GetValueOrDefault(e.Session);
        // Hooks run side by side, so an older one can come in late.
        if (old != null && e.At < old.At) return null;
        var (doing, line) = e.Event switch
        {
            "SessionStart" => (Doing.Waiting, "Ready"),
            "UserPromptSubmit" => (Doing.Working, "Thinking"),
            "PreToolUse" => e.Tool is "AskUserQuestion" ? (Doing.Asking, "Has a question for you") : (Doing.Working, Working(e.Tool, e.Detail)),
            "PermissionRequest" => (Doing.Asking, e.Tool is "AskUserQuestion" ? "Has a question for you" : e.Tool is "ExitPlanMode" ? "Has a plan for you to check" : "Needs your OK"),
            "Notification" when e.Kind is "permission_prompt" => (Doing.Asking, "Needs your OK"),
            // This comes a minute after every answer. How that went is still what matters.
            "Notification" when e.Kind is "idle_prompt" && old is { Doing: Doing.Done or Doing.Failed } => (old.Doing, ""),
            "Notification" when e.Kind is "idle_prompt" => (Doing.Waiting, "Waiting for you"),
            "Stop" => (Doing.Done, e.Detail == "" ? "Done" : e.Detail),
            "StopFailure" => (Doing.Failed, Wrong(e.Detail)),
            _ => (Doing.Waiting, "")
        };
        if (e.Event == "SessionEnd") { _all.Remove(e.Session); return null; }
        if (line == "") return null; // some other notification
        var now = _all[e.Session] = new(e.Session, e.Project, doing, line, e.At, e.Agent);
        return e.Event is "Stop" or "StopFailure" ? now : null;
    }

    public void Forget(string agent) { foreach (var s in _all.Values.Where(s => s.Agent == agent).ToArray()) _all.Remove(s.Id); }

    /// <summary>After an answer to a request, until its next event.</summary>
    public void Answered(string session, bool allowed)
    {
        if (_all.TryGetValue(session, out var s)) _all[session] = s with { Doing = Doing.Working, Line = allowed ? "Carrying on" : "Trying something else" };
    }

    static string Short(string path) => path.TrimEnd('/', '\\').Split('/', '\\')[^1];

    /// <summary>What Claude Code calls the reason, in words.</summary>
    static string Wrong(string reason) => reason switch
    {
        "rate_limit" => "Reached the limit of the plan",
        "authentication_failed" or "oauth_org_not_allowed" => "Has to sign in again",
        "account_on_hold" or "billing_error" => "There is a problem with the account",
        "model_not_found" => "Can't find that model",
        "server_error" => "Claude's servers had a problem",
        "max_output_tokens" => "The answer got too long",
        _ => "It stopped because of an error"
    };

    static string Working(string tool, string detail) => tool switch
    {
        "Bash" or "PowerShell" => "Running " + detail,
        "Edit" or "Write" or "MultiEdit" or "NotebookEdit" => "Editing " + Short(detail),
        "Read" => "Reading " + Short(detail),
        "Grep" or "Glob" => "Searching " + detail,
        "WebFetch" or "WebSearch" => "Looking up " + detail,
        "Task" or "Agent" => "Working with a helper",
        _ => "Using " + tool
    };

    public static string Wants(string tool) => tool switch
    {
        "Bash" or "PowerShell" => "wants to run a command",
        "Edit" or "Write" or "MultiEdit" or "NotebookEdit" => "wants to change a file",
        "Read" => "wants to read a file",
        "WebFetch" or "WebSearch" => "wants to go online",
        _ => "wants to use " + tool
    };
}
