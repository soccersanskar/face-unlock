namespace FaceUnlock;

/// <summary>One stop of the walkthrough: what lights up on the home screen, and what is said about it.</summary>
/// <param name="Since">The version it came in. After an update, "See what's new" shows only the stops that are newer than the version before.</param>
public sealed record Stop(string Since, Spot Spot, string Title, string Detail);

public enum Spot { Lock, OnOff, Faces, Visitors, Apps, More }

public static class Tour
{
    /// <summary>In the order in which they are shown. Something new is one more line.</summary>
    public static readonly Stop[] All =
    [
        new("1.0", Spot.Lock, "Try it any time", "This locks your PC. Look at the camera, and it opens again."),
        new("4.1", Spot.Lock, "A lock that springs open", "It watches for you at the lock screen, and turns into a check mark when it's you."),
        new("1.0", Spot.OnOff, "On or off", "Your PIN and password keep working either way."),
        new("1.4", Spot.Faces, "Room for five faces", "Add yours with glasses, or someone else who may open this PC."),
        new("1.8", Spot.Visitors, "Who tried to get in", "When your PC turns a stranger down, their picture waits here. It never leaves this PC."),
        new("3.0", Spot.Lock, "Harder to fool", "Photos and screens held close to the camera get in less often. If you're too close yourself, move back a little."),
        new("4.3", Spot.Apps, "Lock an app", "Pick apps that only open for your face, such as your chats or your mail."),
        new("2.1", Spot.More, "The rest is under More", "Change your password, take this walkthrough again, or see what's new."),
    ];

    /// <summary>What came after a version. Nothing on a first install, which has no version before.</summary>
    public static Stop[] After(string? version) => version == null ? [] : [.. All.Where(s => Version.Parse(s.Since) > Version.Parse(version))];

    /// <summary>What came last.</summary>
    public static Stop[] Newest { get { var last = All.Max(s => Version.Parse(s.Since)); return [.. All.Where(s => Version.Parse(s.Since) == last)]; } }
}
