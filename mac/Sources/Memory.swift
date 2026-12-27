import AppKit

/// Gives back what only an open page needs, a while after the last one was closed. The next time it's read again, in the background.
enum Memory {
    private static var turn = 0
    /// Told by whoever closes something. - Parameter busy: Whether something is still open then.
    static func rest(after s: Double = 20, busy: @escaping () -> Bool) {
        turn += 1; let mine = turn
        DispatchQueue.main.asyncAfter(deadline: .now() + s) { if mine == turn, !busy(), !SettingsWindow.shared.isOpen { MainActor.assumeIsolated { drop() } } }
    }
    @MainActor private static func drop() {
        Wallpaper.shared.letGo(); Moving.shared.letGo(); Looks.shared.letGo(); LookPictures.letGo()
        URLCache.shared.removeAllCachedResponses()
        sweep()
    }
    /// What was freed is only the system's again when it's asked for.
    static func sweep(after s: Double = 0) { DispatchQueue.global(qos: .utility).asyncAfter(deadline: .now() + s) { malloc_zone_pressure_relief(nil, 0) } }
    /// The same number that Activity Monitor shows, in megabytes.
    static var used: Double {
        var i = task_vm_info_data_t(), n = mach_msg_type_number_t(MemoryLayout<task_vm_info_data_t>.size / MemoryLayout<natural_t>.size)
        let ok = withUnsafeMutablePointer(to: &i) { $0.withMemoryRebound(to: integer_t.self, capacity: Int(n)) { task_info(mach_task_self_, task_flavor_t(TASK_VM_INFO), $0, &n) } }
        return ok == KERN_SUCCESS ? Double(i.phys_footprint) / 1_048_576 : 0
    }

    /// With --memory: opens everything once and says what it needs, and what's left of it afterwards. For the build machine.
    static func walk(_ notch: NotchController) {
        setvbuf(stdout, nil, _IOLBF, 0)
        func say(_ w: String) { print(String(format: "memory  %@ %.1f MB", w.padding(toLength: 26, withPad: " ", startingAt: 0), used)) }
        var steps: [(Double, () -> Void)] = [(12, { say("at rest") })]
        for p in notch.state.tabs + [.weather, .timer, .health] { steps.append((0.2, { if !notch.state.isOpen { notch.toggle(p) } else { notch.state.go(p) } })); steps.append((2, { say("notch, \(p.rawValue)") })) }
        steps += [(0.2, { notch.close() }), (3, { say("notch closed") }), (24, { say("a while later") })]
        for p in Part.allCases { steps.append((0.2, { SettingsWindow.shared.open(p) })); steps.append((2, { say("settings, \(p.rawValue)") })) }
        steps += [(0.2, { SettingsWindow.shared.window?.close() }), (3, { say("settings closed") }), (24, { say("a while later, too") }), (12, {})]
        for _ in 0..<2 { steps += [(0.2, { SettingsWindow.shared.open(.look) }), (3, { SettingsWindow.shared.window?.close() }), (1, { notch.toggle(.home) }), (1.5, { notch.close() })] }
        steps += [(26, { say("after three times") }), (0.1, { exit(0) })]
        func go(_ i: Int) { guard i < steps.count else { return }; DispatchQueue.main.asyncAfter(deadline: .now() + steps[i].0) { steps[i].1(); go(i + 1) } }
        go(0)
    }
}
