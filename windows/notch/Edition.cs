namespace FaceUnlock.Notch;

/// <summary>
/// There are three editions of this program: the normal one, one without anything to do with AI (-p:NoAi=true), and one
/// that is only the notch, without face unlock (-p:NotchOnly=true).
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
    public const string Setup = "FaceNotchSetup-NotchOnly.exe";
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
