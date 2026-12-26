import Metal
import QuartzCore
import simd

/// Water, flowing clouds and a glint on paint: the picture drawn again by the graphics chip, each point taken from a little beside.
/// The window server can't bend a picture, so this is the only part that the app draws itself, 24 times a second and only while it's seen.
final class Water {
    /// Distances are parts of the picture's width, from its upper left.
    struct Settings: Equatable {
        var strength: Float = 0, speed: Float = 1, horizon: Float = 0.5
        /// How fast it flows where the map says so, and how long until it starts over, unseen.
        var flow: Float = 0, period: Float = 8
        var gleam: Float = 0, area = SIMD4<Float>(0, 0, 1, 1), band: Float = 0.42, every: Float = 22, way = SIMD2<Float>(1, 0.35)
    }
    private struct Uniforms { var a, b, c, d: SIMD4<Float> }

    private static let source = """
    #include <metal_stdlib>
    using namespace metal;
    struct V { float4 position [[position]]; float2 uv; };
    struct U { float4 a, b, c, d; };
    vertex V waterCorner(uint i [[vertex_id]]) {
        float2 p = float2((i << 1) & 2, i & 2);
        V o; o.uv = p; o.position = float4(p.x * 2 - 1, 1 - p.y * 2, 0, 1); return o;
    }
    // In the map, red and green say which way it flows, 128 is nowhere, and blue says where water is.
    fragment float4 waterPoint(V in [[stage_in]], constant U &u [[buffer(0)]], texture2d<float> picture [[texture(0)]], texture2d<float> map [[texture(1)]]) {
        constexpr sampler s(filter::linear, address::mirrored_repeat);
        float t = u.a.x, shape = u.a.y, strength = u.a.z, speed = u.a.w, horizon = u.b.x, flow = u.b.y, period = u.b.z, gleam = u.b.w;
        float2 uv = in.uv;
        float3 m = map.sample(s, uv).rgb;
        float2 way = (m.rg * 255.0 - 128.0) / 127.0 * flow;
        way.y *= shape;
        // Far waves are small and close together.
        float depth = max(uv.y - horizon, 0.0) / max(1.0 - horizon, 0.01), ph = 38.0 * log(depth + 0.05);
        float2 wave = float2(sin(ph + t * 1.7 * speed) + 0.5 * sin(2.3 * ph - t * 2.3 * speed + uv.x * 23.0),
                             0.6 * shape * sin(1.6 * ph + t * 1.3 * speed + uv.x * 37.0)) * strength * m.b;
        float2 p = uv + wave * map.sample(s, uv + wave).b;
        // Two of them, half a turn apart. The one that starts over is not seen just then.
        float one = fract(t / period), two = fract(one + 0.5);
        float4 c = mix(picture.sample(s, p - way * period * (one - 0.5)), picture.sample(s, p - way * period * (two - 0.5)), abs(1.0 - 2.0 * one));
        float go = fract(t / u.d.y) * 4.0;
        if (gleam > 0.0 && go < 1.0) {
            float2 dir = normalize(u.d.zw), q = float2(uv.x, uv.y / shape);
            float2 low = float2(u.c.x, u.c.y / shape), high = float2(u.c.z, u.c.w / shape);
            float first = dot(low, dir), last = dot(high, dir), at = mix(first - u.d.x, last + u.d.x, go);
            float band = 1.0 - smoothstep(0.0, u.d.x * 0.5, abs(dot(q, dir) - at));
            float2 edge = smoothstep(u.c.xy, u.c.xy + 0.08, uv) * (1.0 - smoothstep(u.c.zw - 0.08, u.c.zw, uv));
            c.rgb += band * band * edge.x * edge.y * gleam * (0.03 + c.rgb * 0.7);
        }
        return float4(c.rgb, 1);
    }
    """
    private static let device = MTLCreateSystemDefaultDevice()
    private static let pipeline: MTLRenderPipelineState? = {
        guard let device = Water.device, let l = try? device.makeLibrary(source: Water.source, options: nil) else { return nil }
        let d = MTLRenderPipelineDescriptor()
        d.vertexFunction = l.makeFunction(name: "waterCorner"); d.fragmentFunction = l.makeFunction(name: "waterPoint")
        d.colorAttachments[0].pixelFormat = .bgra8Unorm
        return try? device.makeRenderPipelineState(descriptor: d)
    }()
    static var works: Bool { pipeline != nil }

    /// Lies over the still picture, and is empty until the first frame has been drawn.
    let layer = CAMetalLayer()
    private let commands: MTLCommandQueue, picture: MTLTexture, map: MTLTexture, settings: Settings, shape: Float
    private let queue = DispatchQueue(label: "water", qos: .utility)
    private var timer: DispatchSourceTimer?
    /// Only touched on the queue. It doesn't run while it rests, so it goes on from where it was.
    private var time = 0.0, last = 0.0

    init?(picture i: CGImage, map m: CGImage?, settings: Settings, frame: CGRect, scale: CGFloat) {
        let space = CGColorSpace(name: CGColorSpace.sRGB)!
        // Without a map nothing flows and there's no water. The numbers of a map are taken as they are written.
        guard let device = Self.device, Self.pipeline != nil, let c = device.makeCommandQueue(), let p = Self.texture(device, i, space),
              let t = m.map({ Self.texture(device, $0, $0.colorSpace ?? space) }) ?? Self.nothing(device) else { return nil }
        commands = c; picture = p; map = t; self.settings = settings; shape = Float(i.width) / Float(max(1, i.height))
        layer.device = device; layer.pixelFormat = .bgra8Unorm; layer.framebufferOnly = true; layer.isOpaque = false; layer.colorspace = space; layer.maximumDrawableCount = 2
        layer.frame = frame
        let wide = min(2560, frame.width * scale)
        layer.drawableSize = CGSize(width: max(1, wide.rounded()), height: max(1, (wide * frame.height / max(1, frame.width)).rounded()))
    }
    deinit { timer?.cancel() }

    func run() {
        guard timer == nil else { return }
        let t = DispatchSource.makeTimerSource(queue: queue)
        t.schedule(deadline: .now(), repeating: 1.0 / 24, leeway: .milliseconds(5))
        t.setEventHandler { [weak self] in self?.draw() }
        timer = t; t.resume()
    }
    func hold() {
        timer?.cancel(); timer = nil
        queue.async { [weak self] in self?.last = 0 }
    }
    private func draw() {
        let now = CACurrentMediaTime()
        if last > 0 { time += min(now - last, 0.1) }
        last = now
        guard let pipeline = Self.pipeline, let to = layer.nextDrawable(), let b = commands.makeCommandBuffer() else { return }
        let pass = MTLRenderPassDescriptor()
        pass.colorAttachments[0].texture = to.texture; pass.colorAttachments[0].loadAction = .dontCare; pass.colorAttachments[0].storeAction = .store
        guard let e = b.makeRenderCommandEncoder(descriptor: pass) else { return }
        let s = settings
        // Over an hour a float would get too coarse for the waves.
        var u = Uniforms(a: SIMD4(Float(time.truncatingRemainder(dividingBy: 3600)), shape, s.strength, s.speed), b: SIMD4(s.horizon, s.flow, s.period, s.gleam),
                         c: s.area, d: SIMD4(s.band, s.every, s.way.x, s.way.y))
        e.setRenderPipelineState(pipeline)
        e.setFragmentTexture(picture, index: 0); e.setFragmentTexture(map, index: 1)
        e.setFragmentBytes(&u, length: MemoryLayout<Uniforms>.stride, index: 0)
        e.drawPrimitives(type: .triangle, vertexStart: 0, vertexCount: 3)
        e.endEncoding(); b.present(to); b.commit()
    }

    private static func empty(_ device: MTLDevice, _ w: Int, _ h: Int) -> MTLTexture? {
        device.makeTexture(descriptor: MTLTextureDescriptor.texture2DDescriptor(pixelFormat: .rgba8Unorm, width: w, height: h, mipmapped: false))
    }
    /// The first row is the top one.
    private static func texture(_ device: MTLDevice, _ i: CGImage, _ space: CGColorSpace) -> MTLTexture? {
        let w = i.width, h = i.height
        guard let g = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: w * 4, space: space, bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue), let t = empty(device, w, h) else { return nil }
        g.draw(i, in: CGRect(x: 0, y: 0, width: w, height: h))
        guard let data = g.data else { return nil }
        t.replace(region: MTLRegionMake2D(0, 0, w, h), mipmapLevel: 0, withBytes: data, bytesPerRow: w * 4)
        return t
    }
    private static func nothing(_ device: MTLDevice) -> MTLTexture? {
        guard let t = empty(device, 1, 1) else { return nil }
        let p: [UInt8] = [128, 128, 0, 255]
        t.replace(region: MTLRegionMake2D(0, 0, 1, 1), mipmapLevel: 0, withBytes: p, bytesPerRow: 4)
        return t
    }
}
