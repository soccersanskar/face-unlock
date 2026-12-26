import Foundation

/// How long it takes from the start of the app until the notch is there. It goes into the log, and with --started also to the screen.
enum Launch {
    /// When macOS started this process, which is before any of its code runs.
    private static let began: Date = {
        var i = kinfo_proc(), n = MemoryLayout<kinfo_proc>.stride, name = [CTL_KERN, KERN_PROC, KERN_PROC_PID, getpid()]
        guard sysctl(&name, 4, &i, &n, nil, 0) == 0 else { return Date() }
        let t = i.kp_proc.p_starttime
        return Date(timeIntervalSince1970: Double(t.tv_sec) + Double(t.tv_usec) / 1e6)
    }()
    private static var marks: [(String, Double)] = []

    static func mark(_ what: String) { marks.append((what, Date().timeIntervalSince(began))) }
    static func done() {
        Log.add("Started: " + marks.map { String(format: "%@ %.2f s", $0.0, $0.1) }.joined(separator: ", "))
        guard CommandLine.arguments.contains("--started") else { return }
        for m in marks { print(String(format: "started  %@ %.3f", m.0.padding(toLength: 16, withPad: " ", startingAt: 0), m.1)) }
        fflush(stdout); exit(0)
    }
}
