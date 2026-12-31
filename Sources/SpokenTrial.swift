// How well the recognizer hears spoken commands, for the build: FaceNotch --hear <folder>. The folder holds sounds and
// "said.tsv", a line for each with its file and the words spoken. The model is fetched first, as the app would.
#if !FACEONLY
import AVFoundation

enum SpokenTrial {
    private static let people = ["Jonathan", "Priya", "Sam"]

    static func run(_ folder: URL) -> Int32 {
        setvbuf(stdout, nil, _IOLBF, 0)
        SpokenModel.folder = folder.appendingPathComponent("model")
        let started = Date()
        SpokenModel.shared.get()
        while SpokenModel.shared.getting != nil, Date().timeIntervalSince(started) < 240 { RunLoop.main.run(until: Date().addingTimeInterval(0.2)) }
        guard SpokenModel.there, SpokenModel.right(SpokenModel.file) else { print("FAILED the model didn't download"); return 1 }
        print("ok     the model came and is the right file, after \(Int(Date().timeIntervalSince(started))) s")
        guard let finder = SileroFinder() else { print("FAILED no speech finder"); return 1 }
        let lines = ((try? String(contentsOf: folder.appendingPathComponent("said.tsv"), encoding: .utf8)) ?? "").split(separator: "\n").map { $0.split(separator: "\t", omittingEmptySubsequences: false).map(String.init) }.filter { $0.count == 2 }
        guard !lines.isEmpty else { print("FAILED nothing to hear"); return 1 }
        let prompt = Transcript.prompt(people: people, apps: ["Safari", "Spotify", "Discord", "Music", "Google Chrome", "System Settings"])
        var bad: Int32 = 0
        for gpu in [true, false] {
            Whisperer.queue.sync { Whisperer.unload() }
            Whisperer.gpu = gpu
            let loading = Date(), wait = DispatchSemaphore(value: 0)
            var loaded = false
            Whisperer.use { loaded = $0; wait.signal() }
            wait.wait()
            guard loaded else { print("FAILED the model didn't load (\(gpu ? "GPU" : "CPU"))"); return 1 }
            print("== \(gpu ? "GPU" : "CPU"): loaded in \(ms(loading)) ms, \(memory()) MB in use")
            var right = 0, commands = 0, wrong = 0, others = 0, quiet = 0, times: [Int] = []
            for l in lines {
                let want = SpokenMatch.match(l[1])
                guard let samples = read(folder.appendingPathComponent(l[0])) else { print("FAILED can't read \(l[0])"); return 1 }
                let listener = Listener(finder, transcribe: { sound, done in
                    let at = Date(), made = Whisperer.queue.sync { Whisperer.transcribe(sound, prompt: prompt) }
                    times.append(ms(at)); done(made)
                }, isCommand: { SpokenMatch.match($0) != nil })
                listener.ready = true
                var down = Resampler(from: samples.rate)
                let step = Int(samples.rate / 50)
                var at = 0
                while at < samples.sound.count && !listener.over { listener.feed(down.add(Array(samples.sound[at..<min(at + step, samples.sound.count)]))); at += step }
                var result: Decoded?
                listener.finish { result = $0 }
                let text = result?.text ?? ""
                var got = text.isEmpty ? nil : SpokenMatch.match(text)
                if let g = got, (result?.sure ?? 0) < g.needed { got = nil }
                if want != nil { commands += 1; if got == want { right += 1 } } else { others += 1; if got == nil { quiet += 1 } }
                if got != nil && got != want { wrong += 1 }
                if got != want { print("\(got == nil ? "miss " : "WRONG")  \(l[0])  said \"\(l[1])\"  heard \"\(text)\" sure \(String(format: "%.2f", result?.sure ?? 0))") }
            }
            times.sort()
            print("commands right \(right)/\(commands), other sounds left alone \(quiet)/\(others), wrong actions \(wrong)")
            if !times.isEmpty { print("transcribe ms: median \(times[times.count / 2]), p90 \(times[times.count * 9 / 10]), most \(times[times.count - 1]); \(memory()) MB in use") }
            if right * 10 < commands * 7 || wrong > 2 { print("FAILED hears too little"); bad = 1 }
            let wait2 = DispatchSemaphore(value: 0)
            Whisperer.done(); Whisperer.queue.async { wait2.signal() }; wait2.wait()
        }
        return bad
    }

    private static func ms(_ since: Date) -> Int { Int(Date().timeIntervalSince(since) * 1000) }
    private static func memory() -> Int {
        var info = mach_task_basic_info(), n = mach_msg_type_number_t(MemoryLayout<mach_task_basic_info>.size / MemoryLayout<natural_t>.size)
        let ok = withUnsafeMutablePointer(to: &info) { $0.withMemoryRebound(to: integer_t.self, capacity: Int(n)) { task_info(mach_task_self_, task_flavor_t(MACH_TASK_BASIC_INFO), $0, &n) } }
        return ok == KERN_SUCCESS ? Int(info.resident_size / 1_048_576) : 0
    }
    private static func read(_ u: URL) -> (sound: [Float], rate: Double)? {
        guard let f = try? AVAudioFile(forReading: u), let b = AVAudioPCMBuffer(pcmFormat: f.processingFormat, frameCapacity: AVAudioFrameCount(f.length)), (try? f.read(into: b)) != nil, let d = b.floatChannelData else { return nil }
        let rate = f.processingFormat.sampleRate
        // A moment of quiet before and after, as with a real microphone.
        let sound = [Float](repeating: 0, count: Int(rate * 0.4)) + Array(UnsafeBufferPointer(start: d[0], count: Int(b.frameLength))) + [Float](repeating: 0, count: Int(rate * 2))
        return (sound, rate)
    }
}
#endif
