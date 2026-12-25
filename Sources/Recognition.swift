import Foundation

/// What enrolment keeps of a face: lists of numbers, never pictures.
struct Templates: Codable, Identifiable {
    var id = UUID()
    var name = ""
    var front: [[Float]] = [], left: [[Float]] = [], right: [[Float]] = [], leftHalf: [[Float]] = [], rightHalf: [[Float]] = []
    /// What this person looked like at the lock screen since setup, the newest last.
    var learned: [[Float]] = []
    var yawFront = 0.0

    /// How far the nose must move during setup, about 25 degrees.
    static let turnNeeded = 0.20
    static let learnBelow = 0.60, learnFrom = 0.40

    static func dot(_ a: [Float], _ b: [Float]) -> Double {
        var s: Float = 0
        for i in 0..<min(a.count, b.count) { s += a[i] * b[i] }
        return Double(s)
    }
    /// What several pictures of one face have in common.
    static func mean(_ l: ArraySlice<[Float]>) -> [Float] {
        guard var sum = l.first else { return [] }
        for v in l.dropFirst() where v.count == sum.count { for i in sum.indices { sum[i] += v[i] } }
        let n = Float(dot(sum, sum)).squareRoot()
        return n < 1e-9 ? sum : sum.map { $0 / n }
    }
    // The average of the three closest, so that one odd sample can't decide alone.
    private static func best(_ set: [[Float]], _ v: [Float]) -> Double {
        let top = set.map { dot($0, v) }.sorted(by: >).prefix(3)
        return top.isEmpty ? -1 : top.reduce(0, +) / Double(top.count)
    }
    func scoreFront(_ v: [Float]) -> Double { Self.best(front, v) }
    func scoreSetup(_ v: [Float]) -> Double { [front, left, right, leftHalf, rightHalf].map { Self.best($0, v) }.max()! }
    func score(_ v: [Float]) -> Double { max(scoreSetup(v), Self.best(learned, v)) }

    /// After someone was let in, keeps the few moments of the same look that matched worst, so that this light or
    /// these glasses match at once next time. They must still resemble the setup, so it can't drift to someone else.
    mutating func learn(_ look: [[Float]]) -> Bool {
        let me = self
        let worst = look.filter { me.score($0) < Self.learnBelow && me.scoreSetup($0) >= Self.learnFrom }.sorted { me.score($0) < me.score($1) }.prefix(3)
        if worst.count < 3 { return false }
        learned += worst
        if learned.count > 24 { learned.removeFirst(learned.count - 24) }
        return true
    }
}

/// What one camera frame showed. The two closures are only called when they are needed.
struct Observation {
    var time: Double
    var face: Face?
    var embed: () -> [Float]
    var live: () -> Double
    var dark = false, small = false, far = false
    /// See Scanner.tooClose.
    var close = false
    /// Where the face is in the mirrored picture, in shares of it.
    var place: CGRect?
}

/// Decides whether a run of frames is an enrolled person and not a picture of one. It only has to look: a few frames
/// in a row that match and look real. The less clear that is, the longer it looks. It never asks for anything.
final class Scanner {
    enum State { case running, passed, rejected, noFace }

    static let matchThreshold = 0.50, timeLimit = 15.0, mismatchLimit = 3.0
    /// How real a face has to look on average over the last so many frames.
    static let quick: [(Int, Double)] = [(3, 3.5), (6, 2), (24, 1)]
    static let careful: [(Int, Double)] = [(6, 5), (12, 4), (30, 3)]
    /// A photo or screen often gives itself away while it's moved into place, and looks fine a second later. After three
    /// frames below this on average, a face has to look clearly real for a while. Real faces hardly ever get that low.
    static let fake = -4.5, fakeFor = 5.0, afterFake = (12, 4.2)
    /// The picture is this many times as wide and as high as the face, at least. Closer than that, the edge of a print or a phone
    /// is outside the picture, and most of the fakes that got through were held like that. A face that close counts only
    /// once it's a little further back. Windows has the same rule.
    static let tooClose = 1.65
    /// So many of the newest pictures are also judged together. Noise and a passing look differ from picture to picture
    /// and the person doesn't, so together they show who it is far better, at no extra time.
    private static let together = 8

    private let faces: [Templates], start: Double, rules: [(Int, Double)]
    private var reals: [Double] = [], clear = 0, judged = false, closeSince = -1.0, missed = 0, sawFace = false, lastSeen = -1.0, mismatchSince = -1.0, matchedSince = -1.0
    /// When a picture last gave itself away. The next look is told, so that a short break doesn't help.
    private(set) var fakeAt: Double
    private var last: Face?, who: Int = 0
    private(set) var state = State.running, stranger = false, doubt = false, lastScore = 0.0, lastLive = 0.0
    private(set) var look: [[Float]] = []
    var person: Templates? { matchedSince >= 0 ? faces[who] : nil }
    /// The right face, but so near for a while that nothing could be judged.
    var tooNear: Bool { state == .running && closeSince >= 0 && lastSeen - closeSince > 0.8 }
    /// A face is in view and being checked.
    var checking: Bool { sawFace && last != nil }

    init(faces: [Templates], start: Double, careful: Bool, fakeAt: Double = -1000) {
        (self.faces, self.start, rules, self.fakeAt) = (faces, start, careful ? Self.careful : Self.quick, fakeAt)
    }

    @discardableResult func feed(_ o: Observation) -> State {
        if state != .running { return state }
        if o.time - start > Self.timeLimit {
            // Only ever too close: nothing was judged, so it isn't a failed try either.
            if matchedSince >= 0, !judged { state = .noFace; return state }
            doubt = matchedSince >= 0
            state = sawFace ? .rejected : .noFace
            return state
        }
        guard let face = o.face else {
            if o.time - lastSeen > 0.5 { restart(); look = []; last = nil }
            if o.time - lastSeen > 1 { mismatchSince = -1 }
            return state
        }
        // A jump in place, size or angle means that another face or a picture was swapped in.
        if let l = last, Self.jumped(l, face, o.time - lastSeen) { restart(); look = [] }
        (last, lastSeen, sawFace) = (face, o.time, true)
        let seen = o.embed()
        look.append(seen)
        if look.count > 90 { look.removeFirst() }
        // Halfway through a look, only the person it started with counts.
        let several = Templates.mean(look.suffix(Self.together)), scores = faces.map { max($0.score(seen), $0.score(several)) }
        if matchedSince < 0 { who = scores.indices.max { scores[$0] < scores[$1] } ?? 0 }
        lastScore = scores[who]
        if lastScore < Self.matchThreshold {
            missed += 1
            if missed >= 3 { restart() }
            if mismatchSince < 0 { mismatchSince = o.time }
            if o.time - mismatchSince >= Self.mismatchLimit { stranger = true; state = .rejected }
            return state
        }
        (missed, mismatchSince) = (0, -1)
        if matchedSince < 0 { matchedSince = o.time }
        reals.append(o.live())
        // How it looks still counts as a sign of a picture, but never for the person.
        if o.close { clear = 0; if closeSince < 0 { closeSince = o.time } } else { clear += 1; judged = true; closeSince = -1 }
        if reals.count > rules.last!.0 { reals.removeFirst() }
        func mean(_ n: Int) -> Double { reals.suffix(n).reduce(0, +) / Double(min(n, reals.count)) }
        func real(_ r: (Int, Double)) -> Bool { min(reals.count, clear) >= r.0 && mean(r.0) >= r.1 }
        lastLive = mean(3)
        // Starting over leaves this alone, so taking the picture away for a moment doesn't help.
        if reals.count >= 3, lastLive < Self.fake { fakeAt = o.time }
        if rules.contains(where: real), o.time - fakeAt >= Self.fakeFor || real(Self.afterFake) { state = .passed }
        return state
    }

    private static func jumped(_ a: Face, _ b: Face, _ dt: Double) -> Bool {
        let w = max(a.box.width, 1), slack = 1 + min(3, max(0, dt / 0.1))
        let move = hypot(a.centre.x - b.centre.x, a.centre.y - b.centre.y) / w, grow = abs(log(max(b.box.width, 1) / w))
        return move > 0.25 * slack || grow > 0.2 * slack || abs(a.yaw - b.yaw) > 0.16 * slack
    }
    private func restart() { reals = []; clear = 0; closeSince = -1; missed = 0; matchedSince = -1 }
}

/// Learns a face: first the natural pose, wherever the camera sits, then a turn to each side in either order.
/// Every reason for waiting has a hint, and the rules relax with time, so it can't stay stuck without saying why.
final class Enroller {
    enum Step { case settle, turn, done }
    static let frontNeeded = 6, sideNeeded = 4, halfWanted = 4
    private static let sameFace = 0.35, fullTurn = Templates.turnNeeded + 0.03

    private var t = Templates(), recent: [(Double, Double)] = [], front: [([Float], Double)] = []
    private var firstSeen = -1.0, lastFace = -1.0, lastSample = -1.0, lastProgress = -1.0, unlikeSince = -1.0, shift = 0.0, reachLeft = 0.0, reachRight = 0.0
    private(set) var step = Step.settle, title = "Look at the camera", hint = "", left = 0.0, right = 0.0
    var result: Templates? { step == .done ? t : nil }
    var centre: Double { step == .settle ? Double(front.count) / Double(Self.frontNeeded) : 1 }
    /// Where the head points: 1 is a full turn to the person's own left, -1 to their right.
    var turn: Double { step == .turn ? max(-1.6, min(1.6, shift / Self.fullTurn)) : 0 }

    func feed(_ o: Observation) {
        if step == .done { return }
        guard let f = o.face else {
            if o.time - lastFace > 0.4 { hint = o.dark ? "It's too dark to see you" : "Move your face into view"; shift = 0 }
            return
        }
        lastFace = o.time
        if firstSeen < 0 { firstSeen = o.time; lastProgress = o.time }
        if step == .settle { settle(o, f) } else { turnTo(o, f) }
        if step == .done { return }
        if o.dark { hint = "A bit more light would help" } else if o.small { hint = "Move a little closer" }
    }

    private func settle(_ o: Observation, _ f: Face) {
        recent.append((o.time, f.yaw))
        recent.removeAll { o.time - $0.0 > 0.5 }
        let waited = o.time - firstSeen, reach = waited < 6 ? 0.35 : 0.5, steady = waited < 3 ? 0.06 : waited < 6 ? 0.12 : 1
        if abs(f.yaw) > reach { hint = "Turn to face the camera"; return }
        let yaws = recent.map(\.1)
        if yaws.max()! - yaws.min()! > steady { hint = "Hold still for a moment"; return }
        hint = ""
        if o.time - lastSample < 0.1 { return }
        lastSample = o.time
        front.append((o.embed(), f.yaw))
        if front.count < Self.frontNeeded { return }
        // The samples are judged against each other, so one bad early frame can't spoil the rest.
        let middle = front.max { a, b in front.reduce(0) { $0 + Templates.dot(a.0, $1.0) } < front.reduce(0) { $0 + Templates.dot(b.0, $1.0) } }!
        let good = front.filter { Templates.dot($0.0, middle.0) >= Self.sameFace && abs($0.1 - middle.1) < 0.12 }
        if good.count < Self.frontNeeded - 1 { front = good; return }
        t.front = good.map(\.0)
        t.yawFront = good.map(\.1).reduce(0, +) / Double(good.count)
        (step, lastProgress, title) = (.turn, o.time, "Slowly turn your head")
    }

    private func startOver(_ now: Double) {
        t = Templates(); (recent, front) = ([], [])
        (reachLeft, reachRight, left, right, shift, unlikeSince) = (0, 0, 0, 0, 0, -1)
        (firstSeen, lastProgress, step, title, hint) = (now, now, .settle, "Look at the camera", "")
    }

    private func turnTo(_ o: Observation, _ f: Face) {
        shift = f.yaw - t.yawFront
        let isLeft = shift > 0, size = abs(shift)
        if isLeft { reachLeft = max(reachLeft, size) } else { reachRight = max(reachRight, size) }
        if o.time - lastSample >= 0.06 {
            if size >= Templates.turnNeeded, size < 0.7, (isLeft ? t.left : t.right).count < Self.sideNeeded {
                let v = o.embed()
                if t.scoreSetup(v) >= Self.sameFace { if isLeft { t.left.append(v) } else { t.right.append(v) }; lastSample = o.time; lastProgress = o.time }
            } else if size >= 0.07, size < Templates.turnNeeded, (isLeft ? t.leftHalf : t.rightHalf).count < Self.halfWanted {
                // Taken on the way, never waited for.
                let v = o.embed()
                if t.scoreSetup(v) >= Self.sameFace { if isLeft { t.leftHalf.append(v) } else { t.rightHalf.append(v) }; lastSample = o.time }
            } else if size < 0.07, o.time - lastSample >= 0.1 {
                // Looking ahead again must show the face it began with. If it doesn't, that was a bad moment to begin:
                // the head was thrown back, or someone else walked by. It starts over by itself.
                lastSample = o.time
                if t.scoreSetup(o.embed()) >= Self.sameFace { unlikeSince = -1 }
                else if unlikeSince < 0 { unlikeSince = o.time }
                else if o.time - unlikeSince > 1 { startOver(o.time); return }
            }
        }
        func fill(_ reach: Double, _ n: Int) -> Double {
            0.8 * max(0, min(1, (reach - 0.03) / (Templates.turnNeeded - 0.03))) + 0.2 * Double(n) / Double(Self.sideNeeded)
        }
        left = max(left, fill(reachLeft, t.left.count)); right = max(right, fill(reachRight, t.right.count))
        let leftDone = t.left.count >= Self.sideNeeded, rightDone = t.right.count >= Self.sideNeeded
        if leftDone && rightDone { (step, title, hint) = (.done, "Face captured", ""); return }
        if leftDone || rightDone { title = "Now the other way" }
        hint = size >= 0.7 ? "Not quite so far" : (isLeft ? leftDone : rightDone) && size > 0.1 ? "Got that side"
            : o.time - lastProgress > 5 ? "Turn a little further" : ""
    }
}
