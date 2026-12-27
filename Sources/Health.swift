import AppKit
import CoreBluetooth
import IOBluetooth
import IOKit
import SwiftUI

/// How busy the Mac is. Only measured while the page that shows it is open.
struct Health: Equatable {
    /// All in percent. Nil when this Mac doesn't tell.
    var cpu: Int?, gpu: Int?, memory: Int?, disk: Int?
    /// In bytes.
    var free: Int64 = 0
    /// The processor, in Celsius. Nil when it can't be read without rights.
    var degrees: Double?

    static func share(busy: UInt64, all: UInt64) -> Int? { all == 0 ? nil : Int((Double(busy) * 100 / Double(all)).rounded()) }

    /// How many ticks the processor has worked, and how many there were.
    static func ticks() -> (busy: UInt64, all: UInt64)? {
        var i = host_cpu_load_info(), n = mach_msg_type_number_t(MemoryLayout<host_cpu_load_info>.size / MemoryLayout<integer_t>.size)
        let ok = withUnsafeMutablePointer(to: &i) { p in p.withMemoryRebound(to: integer_t.self, capacity: Int(n)) { host_statistics(host, HOST_CPU_LOAD_INFO, $0, &n) } }
        guard ok == KERN_SUCCESS else { return nil }
        let t = i.cpu_ticks, work = UInt64(t.0) + UInt64(t.1) + UInt64(t.3)
        return (work, work + UInt64(t.2))
    }
    /// The same as "Memory Used" in Activity Monitor: what apps hold, what macOS needs, and what's compressed.
    static func memoryUsed() -> Int? {
        var i = vm_statistics64(), n = mach_msg_type_number_t(MemoryLayout<vm_statistics64>.size / MemoryLayout<integer_t>.size)
        let ok = withUnsafeMutablePointer(to: &i) { p in p.withMemoryRebound(to: integer_t.self, capacity: Int(n)) { host_statistics64(host, HOST_VM_INFO64, $0, &n) } }
        guard ok == KERN_SUCCESS else { return nil }
        let app = UInt64(i.internal_page_count) - min(UInt64(i.purgeable_count), UInt64(i.internal_page_count)), pages = app + UInt64(i.wire_count) + UInt64(i.compressor_page_count)
        return share(busy: pages * UInt64(getpagesize()), all: ProcessInfo.processInfo.physicalMemory).map { min(100, $0) }
    }
    static func drive() -> (used: Int, free: Int64)? {
        guard let v = try? URL(fileURLWithPath: NSHomeDirectory()).resourceValues(forKeys: [.volumeTotalCapacityKey, .volumeAvailableCapacityForImportantUsageKey, .volumeAvailableCapacityKey]), let all = v.volumeTotalCapacity, all > 0 else { return nil }
        // The first is what Finder says, with room that macOS can clear. It's 0 where macOS doesn't work that out.
        let free = v.volumeAvailableCapacityForImportantUsage.flatMap { $0 > 0 ? $0 : nil } ?? Int64(v.volumeAvailableCapacity ?? 0)
        return (Int(100 - (Double(free) * 100 / Double(all)).rounded()), free)
    }
    static func graphics() -> Int? {
        var list: io_iterator_t = 0
        guard IOServiceGetMatchingServices(kIOMainPortDefault, IOServiceMatching("IOAccelerator"), &list) == KERN_SUCCESS else { return nil }
        defer { IOObjectRelease(list) }
        var most: Int?
        while case let s = IOIteratorNext(list), s != 0 {
            defer { IOObjectRelease(s) }
            guard let d = IORegistryEntryCreateCFProperty(s, "PerformanceStatistics" as CFString, kCFAllocatorDefault, 0)?.takeRetainedValue() as? [String: Any],
                  let v = (d["Device Utilization %"] ?? d["GPU Activity(%)"]) as? Int else { continue }
            most = max(most ?? 0, min(100, v))
        }
        return most
    }
    // Asking for it anew each time would leak a little.
    private static let host = mach_host_self()
}

/// Something connected by Bluetooth.
struct Gadget: Identifiable, Equatable {
    var id: String, name: String, kind: String
    /// In percent, of the emptier side of a pair. Nil when it doesn't tell.
    var battery: Int?
    var leaving = false

    var symbol: String {
        let n = name.lowercased(), k = kind.lowercased()
        func has(_ w: String...) -> Bool { w.contains { n.contains($0) || k.contains($0) } }
        if n.contains("airpods max") { return "airpodsmax" }
        if n.contains("airpods pro") { return "airpodspro" }
        if n.contains("airpods") { return "airpods" }
        if has("headset", "headphone", "buds", "earphone") { return "headphones" }
        if has("keyboard") { return "keyboard" }
        if n.contains("trackpad") || k.contains("trackpad") { return "rectangle.and.hand.point.up.left" }
        if has("mouse") { return "computermouse" }
        if has("controller", "gamepad") { return "gamecontroller" }
        if has("speaker", "soundbar") { return "hifispeaker" }
        if has("phone") { return "iphone" }
        if has("watch") { return "applewatch" }
        return "dot.radiowaves.left.and.right"
    }

    /// Worn on the head or in the ears.
    var worn: Bool { symbol.hasPrefix("airpods") || symbol == "headphones" }

    /// Whether Bluetooth is on, from the same report.
    static func power(_ d: Data) -> Bool? {
        guard let j = try? JSONSerialization.jsonObject(with: d) as? [String: Any], let one = (j["SPBluetoothDataType"] as? [[String: Any]])?.first, let s = (one["controller_properties"] as? [String: Any])?["controller_state"] as? String else { return nil }
        return s.hasSuffix("on")
    }

    /// Reads what macOS' own system report says about Bluetooth. That needs no permission.
    static func read(_ d: Data, connected: Bool = true) -> [Gadget] {
        guard let j = try? JSONSerialization.jsonObject(with: d) as? [String: Any], let parts = j["SPBluetoothDataType"] as? [[String: Any]] else { return [] }
        return parts.flatMap { $0[connected ? "device_connected" : "device_not_connected"] as? [[String: Any]] ?? [] }.flatMap { one in
            one.compactMap { name, v -> Gadget? in
                guard let v = v as? [String: Any], let address = v["device_address"] as? String else { return nil }
                func percent(_ k: String) -> Int? { (v[k] as? String).flatMap { Int($0.filter(\.isNumber)) } }
                let sides = [percent("device_batteryLevelLeft"), percent("device_batteryLevelRight")].compactMap { $0 }
                return Gadget(id: address, name: name, kind: v["device_minorType"] as? String ?? "", battery: percent("device_batteryLevelMain") ?? percent("device_batteryLevel") ?? sides.min())
            }
        }.sorted { $0.name < $1.name }
    }
}

final class Monitor: NSObject, ObservableObject, CBCentralManagerDelegate {
    @Published private(set) var health = Health()
    @Published private(set) var gadgets: [Gadget] = []
    /// What's known and not connected right now.
    @Published private(set) var paired: [Gadget] = []
    /// Whether Bluetooth is on. Nil until macOS has told.
    @Published private(set) var power: Bool?
    var did: (String, Bool) -> Void = { _, _ in }
    /// Something was connected, or left. Not for what was there already.
    var news: ((Gadget, Bool) -> Void)?
    private var timer: Timer?, last: (busy: UInt64, all: UInt64)?, count = 0, reading = false, still = false
    private var bluetooth: CBCentralManager?, waiting: (() -> Void)?, known = false, after: [() -> Void] = []
    private let queue = DispatchQueue(label: "monitor", qos: .utility)

    func follow(_ on: Bool) {
        timer?.invalidate(); timer = nil
        if !on || still { return }
        last = Health.ticks(); count = 0
        look()
        // The first number comes sooner, because it needs two looks.
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.4) { [weak self] in if self?.timer != nil { self?.look() } }
        timer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in self?.look() }
    }

    private func look() {
        count += 1
        // The report about Bluetooth is a whole program of macOS, so only every half a minute. What's plugged in or connected is heard of anyway.
        if count % 15 == 1 { devices() }
        let warm = Gizmos.shared.isOn("temperature")
        queue.async { [weak self] in
            let t = Health.ticks(), d = Health.drive(), g = Health.graphics(), m = Health.memoryUsed(), c = warm ? Thermometer.read() : nil
            DispatchQueue.main.async {
                guard let self else { return }
                var h = Health(cpu: self.health.cpu, gpu: g, memory: m, disk: d?.used, free: d?.free ?? 0, degrees: c)
                if let t, let l = self.last, t.all > l.all, t.busy >= l.busy { h.cpu = Health.share(busy: t.busy - l.busy, all: t.all - l.all) }
                self.last = t
                if h != self.health { withAnimation(.small) { self.health = h } }
            }
        }
    }

    /// After something was plugged in or left, and once at the start.
    func refresh() { if !still { devices() } }

    private func devices(then: (() -> Void)? = nil) {
        // One that asks while a report is being made gets the next one, which is made after what it did.
        if reading { if let then { after.append(then) }; return }
        reading = true
        queue.async { [weak self] in
            let p = Process(), out = Pipe()
            p.executableURL = URL(fileURLWithPath: "/usr/sbin/system_profiler"); p.arguments = ["-json", "SPBluetoothDataType"]
            p.standardOutput = out; p.standardError = FileHandle.nullDevice
            var list: [Gadget]?, away: [Gadget] = [], power: Bool?
            if (try? p.run()) != nil { let d = out.fileHandleForReading.readDataToEndOfFile(); p.waitUntilExit(); list = Gadget.read(d); away = Gadget.read(d, connected: false); power = Gadget.power(d) }
            DispatchQueue.main.async {
                guard let self else { return }
                self.reading = false
                defer { if !self.after.isEmpty { let l = self.after; self.after = []; self.devices { l.forEach { $0() } } } }
                guard var list, !self.still else { then?(); return }
                var away = away
                if self.power != power { withAnimation(.small) { self.power = power } }
                let before = self.gadgets, first = !self.known
                self.known = true
                for i in list.indices { list[i].leaving = self.gadgets.first { $0.id == list[i].id }?.leaving ?? false }
                for i in away.indices { away[i].leaving = self.paired.first { $0.id == away[i].id }?.leaving ?? false }
                if away != self.paired { withAnimation(.open) { self.paired = away } }
                if list != self.gadgets { withAnimation(.open) { self.gadgets = list } }
                if !first {
                    for g in list where !before.contains(where: { $0.id == g.id }) { self.news?(g, true) }
                    for g in before where !list.contains(where: { $0.id == g.id }) && !g.leaving { self.news?(g, false) }
                }
                then?()
            }
        }
    }

    // MARK: Disconnecting

    /// macOS asks once whether this app may use Bluetooth. That happens here, when it's needed, and never before.
    func disconnect(_ g: Gadget) { allowed { self.leave(g) } }

    /// Asks a known device to come back. That may take a few seconds, so it happens beside everything else.
    func connect(_ g: Gadget) {
        allowed {
            func mark(_ on: Bool) { if let i = self.paired.firstIndex(where: { $0.id == g.id }) { withAnimation(.small) { self.paired[i].leaving = on } } }
            mark(true)
            DispatchQueue.global(qos: .userInitiated).async {
                let ok = IOBluetoothDevice(addressString: g.id)?.openConnection() == kIOReturnSuccess
                DispatchQueue.main.async { self.devices { mark(false); if !ok { self.did("\(g.name) didn't answer", true) } } }
            }
        }
    }

    /// Switches all of Bluetooth on or off.
    func toggleBluetooth(to want: Bool? = nil) {
        allowed {
            let on = want ?? !(self.power ?? Radio.bluetooth ?? true)
            Radio.setBluetooth(on)
            withAnimation(.small) { self.power = on }
            // It takes a moment, and may not work.
            DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) {
                let now = Radio.bluetooth ?? on
                self.did(now == on ? on ? "Bluetooth is on" : "Bluetooth is off" : "Couldn't switch Bluetooth", now != on)
                self.power = now; self.refresh()
            }
        }
    }

    private func allowed(_ go: @escaping () -> Void) {
        guard waiting == nil else { return }
        switch CBCentralManager.authorization {
        case .allowedAlways: go()
        case .notDetermined: waiting = go; bluetooth = CBCentralManager(delegate: self, queue: .main)
        default:
            did("Allow FaceNotch under Bluetooth", true)
            if let u = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Bluetooth") { NSWorkspace.shared.open(u) }
        }
    }
    func centralManagerDidUpdateState(_ c: CBCentralManager) {
        guard c.state != .unknown, let go = waiting else { return }
        waiting = nil; bluetooth = nil
        if CBCentralManager.authorization == .allowedAlways { go() } else { did("macOS didn't allow it", true) }
    }

    private func leave(_ g: Gadget) {
        func mark(_ on: Bool) { if let i = gadgets.firstIndex(where: { $0.id == g.id }) { withAnimation(.small) { gadgets[i].leaving = on } } }
        guard let d = IOBluetoothDevice(addressString: g.id) else { did("Couldn't disconnect it", true); return }
        mark(true)
        d.closeConnection()
        // Some devices say yes and stay, or come straight back.
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.5) { [weak self] in
            guard let self else { return }
            self.devices {
                if self.gadgets.contains(where: { $0.id == g.id }) { mark(false); self.did("\(g.name) stayed connected", true) } else { self.did("\(g.name) disconnected", false) }
            }
        }
    }

    /// For the pictures of the build machine and the preview in the settings.
    func pretend(_ h: Health, _ g: [Gadget], power: Bool? = true, paired: [Gadget] = []) { still = true; self.power = power; timer?.invalidate(); timer = nil; health = h; gadgets = g; self.paired = paired }
}

/// Four small meters next to each other.
struct HealthRow: View {
    @ObservedObject var monitor: Monitor
    var body: some View {
        let h = monitor.health
        VStack(spacing: 8) {
            HStack(spacing: 8) { meter("cpu", h.degrees.map { "Processor " + Weather.shared.degrees($0) } ?? "Processor", h.cpu, "How busy the processor is"); meter("memorychip", "Memory", h.memory, "How much memory is in use") }
            HStack(spacing: 8) { meter("square.stack.3d.up", "Graphics", h.gpu, "How busy the graphics are"); meter("internaldrive", h.free > 0 ? ByteCountFormatter.string(fromByteCount: h.free, countStyle: .file) + " free" : "Drive", h.disk, "How full the drive is") }
        }
    }
    private func meter(_ s: String, _ t: String, _ v: Int?, _ help: String) -> some View {
        Tile {
            VStack(alignment: .leading, spacing: 9) {
                HStack(spacing: 7) {
                    Image(systemName: s).font(.system(size: 13, weight: .medium)).foregroundStyle(Color.dim).frame(width: 18)
                    Text(t).font(Letters.face(12.5, .semibold))
                    Spacer(minLength: 0)
                    Text(v.map { "\($0)%" } ?? "–").font(Letters.face(15, .semibold)).monospacedDigit().rolls(v)
                }.lineLimit(1).minimumScaleFactor(0.75)
                Line(part: Double(v ?? 0) / 100, hot: (v ?? 0) >= 90)
            }
        }.frame(height: 62).help(help)
    }
    private struct Line: View {
        var part: Double, hot: Bool
        @Environment(\.style) private var style
        var body: some View {
            GeometryReader { g in
                ZStack(alignment: .leading) { Capsule().fill(.white.opacity(0.16)); Capsule().fill(hot ? Color.orange : style.tint).frame(width: part <= 0 ? 0 : max(4, g.size.width * min(1, part))) }
                    .animation(.open, value: part)
            }.frame(height: 6)
        }
    }
}

struct GadgetRow: View {
    @ObservedObject var monitor: Monitor
    let g: Gadget
    var body: some View {
        Tile {
            HStack(spacing: 9) {
                Image(systemName: g.symbol).font(.system(size: 14, weight: .medium)).frame(width: 22)
                Text(g.name).font(Letters.face(12.5, .semibold)).lineLimit(1)
                if let b = g.battery { BatteryMark(power: Power(percent: b, charging: false, plugged: false)) }
                Spacer(minLength: 4)
                Button { monitor.disconnect(g) } label: {
                    Text(g.leaving ? "Disconnecting" : "Disconnect").font(Letters.face(11.5, .semibold)).padding(.horizontal, 11).frame(height: 26).background(Capsule().fill(.white.opacity(0.13)))
                }.buttonStyle(Press()).disabled(g.leaving).opacity(g.leaving ? 0.5 : 1).animation(.small, value: g.leaving)
            }
        }.frame(height: 42)
    }
}
