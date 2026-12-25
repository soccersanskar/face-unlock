namespace FaceUnlock.Notch;

/// <summary>
/// There are five editions: the full one, one without anything to do with AI (-p:NoAi=true), one that is only the notch,
/// without face unlock (-p:NotchOnly=true), one with both of these, and one that is only face unlock. That one has no notch, so the app itself has this file.
/// </summary>
public static class Edition
{
#if NOAI
    public static bool Ai => false;
#else
    public static bool Ai => true;
#endif
    /// <summary>The setup's name on the page with new versions. Each edition only ever gets its own.</summary>
#if NOTCHONLY
    public static bool Face => false;
#if NOAI
    public const string Setup = "FaceNotchSetup-NotchOnly-NoAI.exe";
#else
    public const string Setup = "FaceNotchSetup-NotchOnly.exe";
#endif
#elif FACEONLY
    public static bool Face => true;
    public const string Setup = "FaceNotchSetup-FaceOnly.exe";
#elif NOAI
    public static bool Face => true;
    public const string Setup = "FaceUnlockSetup-NoAI.exe";
#else
    public static bool Face => true;
    public const string Setup = "FaceUnlockSetup.exe";
#endif
    /// <summary>Whether it offers AI by itself. Only the notch: it's in there, but off, and only the settings tell of it.</summary>
    public static bool OffersAi => Ai && Face;
}
