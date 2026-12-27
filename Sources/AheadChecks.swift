import Foundation

/// When a heads-up is due, and when it can't ever be.
enum AheadChecks {
    static func run(_ check: (Bool, String) -> Void) {
        let start = Date(timeIntervalSince1970: 1_800_000_000)
        let m = Meeting(title: "A", start: start, end: start.addingTimeInterval(3600), link: nil), sun = [(turn: Sun.Turn.sunset, at: start)]
        func due(_ before: Double, _ told: Set<String> = []) -> Int { Ahead.due([m], sun, start.addingTimeInterval(-before), told: told).count }
        check(due(1801) == 0 && due(1800) == 2 && due(300) == 2 && due(61) == 2 && due(30) == 0, "a heads-up that was in the way for long still comes before the moment")
        let told = Set(Ahead.due([m], sun, start.addingTimeInterval(-1800), told: []).flatMap(\.ids))
        check(due(300, told) == 0, "and only once")

        func ids(_ meetings: Bool, _ connected: Bool, _ signedOut: Bool, _ refused: Bool, _ sun: Bool, _ town: Bool) -> [String] {
            Ahead.blocked(meetings: meetings, connected: connected, signedOut: signedOut, refused: refused, sun: sun, town: town).map(\.id)
        }
        check(ids(true, false, false, false, true, false) == ["calendar", "town"] && ids(true, true, false, false, true, true).isEmpty && ids(false, false, true, true, false, false).isEmpty, "a heads-up without a town or a calendar says so")
        check(ids(true, true, true, false, false, true) == ["google"] && ids(true, false, false, true, false, true) == ["access"], "also when Google or macOS stopped giving the calendar")
    }
}
