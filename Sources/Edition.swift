/// There are five editions of this app: the whole one, one without anything to do with AI, built with -D NOAI, one with only
/// the notch, built with -D NOTCHONLY, the same without AI, built with both, and one with only face unlock, built with
/// -D FACEONLY. They share their place, name and signature, so each one replaces the others and finds the same settings.
enum Edition {
    #if NOTCHONLY && NOAI
    static let face = false, notch = true, ai = false
    #elseif NOTCHONLY
    static let face = false, notch = true
    /// The AI parts are there, but stay out of sight until someone switches them on.
    static var ai: Bool { Prefs.ai }
    #elseif FACEONLY
    static let face = true, notch = false, ai = false
    #elseif NOAI
    static let face = true, notch = true, ai = false
    #else
    static let face = true, notch = true, ai = true
    #endif
    /// Only the edition with just the notch has a switch for all of the AI parts.
    static let chooses = Updates.edition == "only"
}
