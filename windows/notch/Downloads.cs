namespace FaceUnlock.Notch;

/// <summary>
/// Follows downloads by the unfinished files that browsers keep in the Downloads folder. That shows that something is
/// coming in, and when it's done, but not how large it will be: browsers don't tell that to anyone.
/// </summary>
public sealed class Downloads
{
    static readonly string[] Endings = [".crdownload", ".part", ".partial", ".opdownload", ".download"];
    static bool Unfinished(string name) => Endings.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    Dictionary<string, long>? _before;
    readonly Dictionary<string, DateTime> _coming = [];

    /// <summary>Compares the folder with last time.</summary>
    /// <returns>How many are coming in, and the files that have just been finished.</returns>
    public (int Coming, List<string> Done) Look(IEnumerable<(string Name, long Size)> files, DateTime utc)
    {
        var now = files.GroupBy(f => f.Name).ToDictionary(g => g.Key, g => g.First().Size);
        var done = new List<string>();
        if (_before is { } before)
        {
            bool ended = false;
            foreach (var name in _coming.Keys.ToArray()) if (!now.ContainsKey(name)) { ended = true; _coming.Remove(name); }
            foreach (var (name, size) in now)
                if (Unfinished(name)) { if (!before.TryGetValue(name, out long was) || was != size) _coming[name] = utc; }
                // A finished file is new, or was an empty placeholder until now.
                else if (ended && size > 0 && (!before.TryGetValue(name, out long old) || old == 0)) done.Add(name);
        }
        _before = now;
        // One that hasn't grown for a while was paused or forgotten.
        return (_coming.Values.Count(t => utc - t < TimeSpan.FromSeconds(12)), done);
    }
}
