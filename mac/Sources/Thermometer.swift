import Foundation

/// How warm the chip is. Apple silicon tells without any rights, through calls that aren't public.
/// Where it doesn't, or a macOS takes them away, nothing is shown.
enum Thermometer {
    private typealias Create = @convention(c) (CFAllocator?) -> Unmanaged<AnyObject>?
    private typealias Match = @convention(c) (AnyObject, CFDictionary) -> Int32
    private typealias Services = @convention(c) (AnyObject) -> Unmanaged<CFArray>?
    private typealias Property = @convention(c) (AnyObject, CFString) -> Unmanaged<AnyObject>?
    private typealias Event = @convention(c) (AnyObject, Int64, Int32, Int64) -> Unmanaged<AnyObject>?
    private typealias Value = @convention(c) (AnyObject, Int32) -> Double

    private static let library = dlopen("/System/Library/Frameworks/IOKit.framework/IOKit", RTLD_LAZY)
    private static func find<T>(_ name: String, _ type: T.Type) -> T? {
        guard let library, let s = dlsym(library, name) else { return nil }
        return unsafeBitCast(s, to: T.self)
    }
    /// Made once: the sensors of the vendor's page, of the kind for temperature.
    private static let client: AnyObject? = {
        guard let make = find("IOHIDEventSystemClientCreate", Create.self), let match = find("IOHIDEventSystemClientSetMatching", Match.self), let c = make(kCFAllocatorDefault)?.takeRetainedValue() else { return nil }
        _ = match(c, ["PrimaryUsagePage": 0xff00, "PrimaryUsage": 5] as CFDictionary)
        return c
    }()

    /// The mean of the sensors on the processor, in Celsius.
    static func read() -> Double? {
        guard let client, let list = find("IOHIDEventSystemClientCopyServices", Services.self), let property = find("IOHIDServiceClientCopyProperty", Property.self),
              let event = find("IOHIDServiceClientCopyEvent", Event.self), let value = find("IOHIDEventGetFloatValue", Value.self),
              let services = list(client)?.takeRetainedValue() else { return nil }
        var sum = 0.0, n = 0
        for s in (services as NSArray) as [AnyObject] {
            guard let name = property(s, "Product" as CFString)?.takeRetainedValue() as? String, name.contains("tdie") || name.contains("ACC MTR Temp"),
                  let e = event(s, 15, 0, 0)?.takeRetainedValue() else { continue }
            let t = value(e, 15 << 16)
            if t > 5, t < 130 { sum += t; n += 1 }
        }
        return n == 0 ? nil : sum / Double(n)
    }
}
