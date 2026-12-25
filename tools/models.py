"""Gets the five face models, checks that they are exactly the ones we know, turns them into Core ML
and writes down what OpenCV, which the Windows app uses, makes of a few pictures.

    python tools/models.py <output folder>
"""
import hashlib, json, os, sys, time, urllib.error, urllib.request
import coremltools as ct, cv2, numpy as np, onnx, onnxruntime as ort
from coremltools.converters.mil import Builder as mb
from onnx import numpy_helper as nh

HF = "https://huggingface.co/"
HEADS = [f"{a}_{b}" for a in ("cls", "obj", "bbox", "kps") for b in (8, 16, 32)]
MODELS = {
    "yunet": (HF + "opencv/face_detection_yunet/resolve/main/face_detection_yunet_2023mar.onnx", "8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4", (1, 3, 640, 640), HEADS),
    "sface": (HF + "opencv/face_recognition_sface/resolve/main/face_recognition_sface_2021dec.onnx", "0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79", (1, 3, 112, 112), ["v"]),
    "minifasnet": (HF + "garciafido/minifasnet-v2-anti-spoofing-onnx/resolve/main/minifasnet_v2.onnx", "d7b3cd9ba8a7ceb13baa8c4720902e27ca3112eff52f926c08804af6b6eecc7b", (1, 3, 80, 80), ["v"]),
    "minifasnet_se": ("https://github.com/yakhyo/face-anti-spoofing/releases/download/weights/MiniFASNetV1SE.onnx", "ebab7f90c7833fbccd46d3a555410e78d969db5438e169b6524be444862b3676", (1, 3, 80, 80), ["v"]),
    "minifas_se": ("https://raw.githubusercontent.com/facenox/face-antispoof-onnx/main/models/best/98.20/best_model.onnx", "af2381b88f38769222ed93379e12444e2a50814575de1c46170de570c55a42b6", (1, 3, 128, 128), ["v"]),
}
# SFace is nine tenths of the app. With numbers half as long, scores between 1200 faces moved by 0.004 or less for 99.9 % of all
# pairs, 0.01 at most, and it recognised exactly as many people. Eight bits moved them by up to 0.11, so that's too short.
SMALL = ct.precision.FLOAT16
out = sys.argv[1]
os.makedirs(out, exist_ok=True)


def fetch(n):
    path = f"{out}/{n}.onnx"
    if not os.path.exists(path):
        for wait in (5, 20, 45, 0):
            try:
                urllib.request.urlretrieve(MODELS[n][0], path)
                break
            except urllib.error.HTTPError as e:
                # Too many people asked at once.
                if e.code != 429 or not wait:
                    raise
                time.sleep(wait)
    if hashlib.sha256(open(path, "rb").read()).hexdigest() != MODELS[n][1]:
        sys.exit(f"{n} isn't the file we know")
    return path


def convert(n):
    """Core ML's own converter no longer reads ONNX, so this goes through the few kinds of layers there are."""
    src, (_, _, shape, outs) = fetch(n), MODELS[n]
    m=onnx.load(src); ini={i.name for i in m.graph.initializer}
    keep=[i for i in m.graph.input if i.name not in ini]
    del m.graph.input[:]; m.graph.input.extend(keep)
    for k,d in enumerate(shape): m.graph.input[0].type.tensor_type.shape.dim[k].dim_value=d
    o=ort.SessionOptions(); o.graph_optimization_level=ort.GraphOptimizationLevel.ORT_ENABLE_BASIC
    o.optimized_model_filepath=f'{out}/{n}.opt.onnx'; ort.InferenceSession(m.SerializeToString(),o)
    m=onnx.load(f'{out}/{n}.opt.onnx'); g=m.graph
    C={i.name:nh.to_array(i) for i in g.initializer}
    @mb.program(input_specs=[mb.TensorSpec(shape=shape)],opset_version=ct.target.macOS14)
    def prog(input):
        E={g.input[0].name:input}
        def v(k): return E[k] if k in E else C[k]
        for x in g.node:
            a={t.name:onnx.helper.get_attribute_value(t) for t in x.attribute}; t=x.op_type; i=list(x.input); res=x.output[0]
            if t=='Constant': C[res]=nh.to_array(a['value']); continue
            def pads(k=2):
                p=a.get('pads',[0]*2*k); return [p[0],p[2],p[1],p[3]]
            if t=='Conv':
                kw=dict(bias=C[i[2]].astype(np.float32)) if len(i)>2 and i[2] else {}
                r=mb.conv(x=v(i[0]),weight=C[i[1]].astype(np.float32),strides=a.get('strides',[1,1]),dilations=a.get('dilations',[1,1]),groups=a.get('group',1),pad_type='custom',pad=pads(),**kw)
            elif t=='BatchNormalization':
                p=v(i[0]); two=len(p.shape)==2
                if two: p=mb.expand_dims(x=p,axes=[2,3])
                s,b,mu,va=[C[k].astype(np.float32) for k in i[1:5]]
                r=mb.batch_norm(x=p,mean=mu,variance=va,gamma=s,beta=b,epsilon=a.get('epsilon',1e-5))
                if two: r=mb.squeeze(x=r,axes=[2,3])
            elif t=='PRelu':
                s=C[i[1]].astype(np.float32).reshape(-1); p=v(i[0]); c=p.shape[1]
                if s.size==1: s=np.repeat(s,c)
                two=len(p.shape)==2
                if two: p=mb.expand_dims(x=p,axes=[2,3])
                r=mb.prelu(x=p,alpha=s)
                if two: r=mb.squeeze(x=r,axes=[2,3])
            elif t=='Relu': r=mb.relu(x=v(i[0]))
            elif t=='Sigmoid': r=mb.sigmoid(x=v(i[0]))
            elif t in('Add','Sub','Mul'): 
                f=lambda k: E[k] if k in E else C[k].astype(np.float32)
                r=getattr(mb,t.lower())(x=f(i[0]),y=f(i[1]))
            elif t=='MaxPool': r=mb.max_pool(x=v(i[0]),kernel_sizes=a['kernel_shape'],strides=a.get('strides',[1,1]),pad_type='custom',pad=pads(),ceil_mode=False)
            elif t in('GlobalAveragePool',): r=mb.reduce_mean(x=v(i[0]),axes=[2,3],keep_dims=True)
            elif t=='ReduceMean': r=mb.reduce_mean(x=v(i[0]),axes=a.get('axes') or [int(q) for q in C[i[1]]],keep_dims=bool(a.get('keepdims',1)))
            elif t=='Transpose': r=mb.transpose(x=v(i[0]),perm=a['perm'])
            elif t=='Reshape':
                sh=[int(q) for q in C[i[1]]]; p=v(i[0]); sh=[p.shape[k] if q==0 else q for k,q in enumerate(sh)]
                r=mb.reshape(x=p,shape=sh)
            elif t=='Flatten': p=v(i[0]); r=mb.reshape(x=p,shape=[p.shape[0],-1])
            elif t=='Concat': r=mb.concat(values=[v(k) for k in i],axis=a['axis'])
            elif t=='MatMul': r=mb.linear(x=v(i[0]),weight=C[i[1]].astype(np.float32).T)
            elif t=='Gemm':
                w=C[i[1]].astype(np.float32); w=w if a.get('transB',0) else w.T
                assert a.get('alpha',1)==1 and a.get('beta',1)==1
                r=mb.linear(x=v(i[0]),weight=w,bias=C[i[2]].astype(np.float32).reshape(-1))
            elif t=='Resize':
                assert a.get('mode') in(b'nearest','nearest'); r=mb.upsample_nearest_neighbor(x=v(i[0]),scale_factor_height=2.0,scale_factor_width=2.0)
            elif t in('Dropout','Identity'): r=v(i[0])
            else: raise Exception(t)
            E[res]=r
        rs=[]
        for k,q in zip(outs,g.output): rs.append(mb.identity(x=E[q.name],name='out_'+k))
        return tuple(rs)
    ct.convert(prog, convert_to="mlprogram", minimum_deployment_target=ct.target.macOS14, compute_precision=SMALL if n == "sface" else ct.precision.FLOAT32).save(f"{out}/{n}.mlpackage")
    os.remove(f"{out}/{n}.opt.onnx")


REFERENCE = np.array([[38.2946, 51.6963], [73.5318, 51.5014], [56.0252, 71.7366], [41.5493, 92.3655], [70.7299, 92.2041]])


def windows(m):
    """The same steps as Engine.cs of the Windows app."""
    H, W = m.shape[:2]
    k = min(1, 640 / W)
    small = cv2.resize(m, None, fx=k, fy=k, interpolation=cv2.INTER_AREA) if k < 1 else m
    light = lambda i: float(np.dot(cv2.mean(i)[:3], (0.114, 0.587, 0.299)))

    def clear(i, b):
        i = cv2.GaussianBlur(i, (0, 0), 1)
        return cv2.convertScaleAbs(i, alpha=min(6, 110 / max(1, b))) if b < 85 else i

    detector = cv2.FaceDetectorYN.create(f"{out}/yunet.onnx", "", (small.shape[1], small.shape[0]), 0.8, 0.3, 50)
    found = detector.detect(small)[1]
    if found is None and light(small) < 85:
        found = detector.detect(clear(small, light(small)))[1]
    f = max(found, key=lambda r: r[2] * r[3]) / k
    x, y, w, h = [float(v) for v in f[:4]]
    p = f[4:14].reshape(5, 2).astype(float)
    a0, r0 = p.mean(0), REFERENCE.mean(0)
    q, r = p - a0, REFERENCE - r0
    s = (q ** 2).sum()
    a, b = (q * r).sum() / s, (q[:, 0] * r[:, 1] - q[:, 1] * r[:, 0]).sum() / s
    t = np.array([[a, -b, r0[0] - a * a0[0] + b * a0[1]], [b, a, r0[1] - b * a0[0] - a * a0[1]]])

    def run(n, crop, size, swap, scale):
        net = ort.InferenceSession(f"{out}/{n}.onnx")
        return net.run(None, {net.get_inputs()[0].name: cv2.dnn.blobFromImage(crop, scale, (size, size), (0, 0, 0), swap, False)})[0][0]

    part = m[max(0, int(y)):int(y) + int(h) + 1, max(0, int(x)):int(x) + int(w) + 1]
    mean = light(part)
    rough = cv2.filter2D(cv2.cvtColor(part, cv2.COLOR_BGR2GRAY), cv2.CV_16S, np.float32([[1, -2, 1], [-2, 4, -2], [1, -2, 1]]))
    if mean < 85 or np.median(np.abs(rough[::2])) / (6 * 0.6745) > 5:
        m = clear(m, mean)
    v = run("sface", cv2.warpAffine(m, t, (112, 112)), 112, True, 1)
    cx, cy = x + w / 2, y + h / 2

    def around(n, times):
        s = min(times, (H - 1) / h, (W - 1) / w)
        w2, h2 = w * s, h * s
        x2, y2 = int(max(0, min(cx - w2 / 2, W - 1 - w2))), int(max(0, min(cy - h2 / 2, H - 1 - h2)))
        c = run(n, cv2.resize(m[y2:y2 + int(h2) + 1, x2:x2 + int(w2) + 1], (80, 80)), 80, False, 1).astype(float)
        return np.clip(c[1] - np.log(np.exp(c[0]) + np.exp(c[2])), -6, 6)

    side = max(2, int(max(w, h) * 1.5))
    x3, y3 = int(cx - side / 2), int(cy - side / 2)
    l, u, r3, d = max(0, x3), max(0, y3), min(W, x3 + side), min(H, y3 + side)
    sq = cv2.copyMakeBorder(m[u:d, l:r3], u - y3, max(0, y3 + side - d), l - x3, max(0, x3 + side - r3), cv2.BORDER_REFLECT_101)
    e = run("minifas_se", cv2.resize(sq, (128, 128), interpolation=cv2.INTER_LANCZOS4 if side < 128 else cv2.INTER_AREA), 128, True, 1 / 255).astype(float)
    live = 0.4 * around("minifasnet", 2.7) + 0.65 * around("minifasnet_se", 4) + 0.45 * np.clip(e[0] - e[1], -6, 6)
    if mean < 85:
        live = min(live + 0.7, 9)
    return {"box": [x, y, w, h], "points": p.tolist(), "embed": (v / np.linalg.norm(v)).tolist(), "live": float(live)}


for name in MODELS:
    convert(name)
from skimage import data  # a public domain portrait by NASA

photo = cv2.cvtColor(data.astronaut(), cv2.COLOR_RGB2BGR)
large = np.full((720, 1280, 3), 120, np.uint8)
large[:, 280:1000] = cv2.warpAffine(cv2.resize(photo, (720, 720), interpolation=cv2.INTER_CUBIC), cv2.getRotationMatrix2D((360, 360), 12, 1), (720, 720), borderValue=(120, 120, 120))
for name, m in {"photo": photo, "photo2": large, "dim": (large * 0.25).astype(np.uint8)}.items():
    cv2.imwrite(f"{out}/{name}.png", m)
    want = windows(m)
    json.dump(want, open(f"{out}/{name}.json", "w"))
    print(name, "live %.2f" % want["live"], [round(v) for v in want["box"]])
