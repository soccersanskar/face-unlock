using System.Text.Json;

namespace FaceUnlock;

/// <summary>One app that asks for a face before it opens. Exe is its file name, small letters, which stays
/// the same when an update moves it to another folder.</summary>
public sealed record LockedApp(string Exe, string Name);

/// <summary>What is locked, and when it asks again.</summary>
public sealed class AppLockList
{
    /// <summary>Seconds away after which it asks again. Never: only once the app was closed.</summary>
    public const int Never = -1;
    public static readonly int[] Choices = [0, 60, 300, Never];

    public List<LockedApp> Apps { get; set; } = [];
    public int Away { get; set; } = 60;

    public bool Has(string exe) => Apps.Any(a => a.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase));
    public static string Said(int away) => away switch { 0 => "Every time", 60 => "After 1 minute away", 300 => "After 5 minutes away", _ => "Only once it was closed" };

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this);
    public static AppLockList From(byte[] bytes)
    {
        try
        {
            var list = JsonSerializer.Deserialize<AppLockList>(bytes) ?? new();
            list.Apps = [.. (list.Apps ?? []).Where(a => a is { Exe.Length: > 0, Name: not null })];
            return list;
        }
        catch (JsonException) { return new(); }
    }
}

/// <summary>Remembers which locked apps are open to their owner. No Windows code in here, so it can be tested.</summary>
public sealed class AppGate(Func<double> now)
{
    /// <summary>The unlocked apps, each with the time it left the front, or null while it is there.</summary>
    readonly Dictionary<string, double?> _open = new(StringComparer.OrdinalIgnoreCase);
    string? _front;

    public IEnumerable<string> Open => _open.Keys;

    /// <summary>Another app, or nothing, is in front now. True when it has to be asked for.</summary>
    public bool Front(string? exe, AppLockList list)
    {
        if (_front != null && !_front.Equals(exe, StringComparison.OrdinalIgnoreCase) && _open.ContainsKey(_front)) _open[_front] = now();
        _front = exe;
        if (exe == null || !list.Has(exe)) return false;
        if (!_open.TryGetValue(exe, out var left)) return true;
        if (left is { } t && list.Away != AppLockList.Never && now() - t >= list.Away) { _open.Remove(exe); return true; }
        _open[exe] = null;
        return false;
    }

    public void Unlocked(string exe) { _open[exe] = null; _front = exe; }
    public void Closed(string exe) => _open.Remove(exe);
    /// <summary>The PC was locked or went to sleep.</summary>
    public void ForgetAll() { _open.Clear(); _front = null; }
}
