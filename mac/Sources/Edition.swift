/// There are three editions of this app: the whole one, one without anything to do with AI, built with -D NOAI, and one
/// with only the notch, built with -D NOTCHONLY. They share their place, name and signature, so each one replaces the
/// others and finds the same settings.
enum Edition {
    #if NOTCHONLY
    static let face = false
    /// The AI parts are there, but stay out of sight until someone switches them on.
    static var ai: Bool { Prefs.ai }
    #elseif NOAI
    static let face = true, ai = false
    #else
    static let face = true, ai = true
    #endif
}
