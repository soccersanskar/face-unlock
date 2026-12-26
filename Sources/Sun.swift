import Foundation

/// When the sun comes and goes at a place, worked out on this Mac. Nothing is asked for online.
struct Sun: Equatable {
    enum Turn: String, CaseIterable { case dawn, sunrise, sunset, dusk }

    /// The four moments of the day that is `day` at that place. In the far north and south some of them don't happen every day.
    static func times(_ lat: Double, _ lon: Double, _ day: Date, zone: TimeZone = .current) -> [(turn: Turn, at: Date)] {
        var c = Calendar(identifier: .gregorian); c.timeZone = zone
        let noon = c.startOfDay(for: day).addingTimeInterval(43_200)
        // Dawn and dusk are when it's light enough to see without lamps: the sun is six degrees under the horizon.
        return [(Turn.dawn, -6.0, -1.0), (.sunrise, -0.833, -1), (.sunset, -0.833, 1), (.dusk, -6, 1)].compactMap { turn, low, side in
            var t = noon
            // Each round starts from the time before it, because the sun moves on a little during the day.
            for _ in 0..<4 {
                let (tilt, off) = stands(t)
                let top = (sin(low * .pi / 180) - sin(lat * .pi / 180) * sin(tilt)) / (cos(lat * .pi / 180) * cos(tilt))
                guard abs(top) <= 1 else { return nil }
                // Minutes after midnight, UTC, when the sun is highest there. The nearest one to noon of that place counts.
                let high = 720 - 4 * lon - off, minutes = high + side * acos(top) * 180 / .pi * 4
                let midnight = (noon.timeIntervalSince1970 / 86_400).rounded(.down) * 86_400
                var at = Date(timeIntervalSince1970: midnight + high * 60)
                while at.timeIntervalSince(noon) > 43_200 { at -= 86_400 }
                while at.timeIntervalSince(noon) < -43_200 { at += 86_400 }
                t = at.addingTimeInterval((minutes - high) * 60)
            }
            return (turn, t)
        }
    }

    /// How far the sun stands north or south, and how many minutes a sundial is ahead of a clock. The formulas are those of the American weather service.
    private static func stands(_ d: Date) -> (Double, Double) {
        let t = (d.timeIntervalSince1970 / 86_400 + 2_440_587.5 - 2_451_545) / 36_525, r = Double.pi / 180
        let long = (280.46646 + t * (36_000.76983 + t * 0.0003032)).truncatingRemainder(dividingBy: 360), m = 357.52911 + t * (35_999.05029 - 0.0001537 * t), e = 0.016708634 - t * (0.000042037 + 0.0000001267 * t)
        let centre = sin(m * r) * (1.914602 - t * (0.004817 + 0.000014 * t)) + sin(2 * m * r) * (0.019993 - 0.000101 * t) + sin(3 * m * r) * 0.000289
        let node = (125.04 - 1934.136 * t) * r, seen = (long + centre - 0.00569 - 0.00478 * sin(node)) * r
        let slope = (23 + (26 + (21.448 - t * (46.815 + t * (0.00059 - t * 0.001813))) / 60) / 60 + 0.00256 * cos(node)) * r
        let y = pow(tan(slope / 2), 2), l = long * r
        let off = 4 / r * (y * sin(2 * l) - 2 * e * sin(m * r) + 4 * e * y * sin(m * r) * cos(2 * l) - 0.5 * y * y * sin(4 * l) - 1.25 * e * e * sin(2 * m * r))
        return (asin(sin(slope) * sin(seen)), off)
    }
}
