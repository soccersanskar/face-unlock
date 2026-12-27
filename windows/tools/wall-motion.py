# Makes what the moving wallpapers need besides the pictures: a small map of where and which way things flow
# (notch/walls/<id>.move.webp) and the places of the stars, and writes "moves" into notch/walls/walls.json.
# The places of the lamps, flames and stars in five of them were found by the design (wall-places.json).
# See WALL-MOTION.md.   python3 wall-motion.py folder-with-the-full-pictures [folder-for-pictures-of-the-maps]
import json, math, os, sys
import cv2
import numpy as np

here = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'notch', 'walls')
full, look = sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None
W, H = 320, 200

def read(name, w=W, h=H): return cv2.resize(cv2.imread(os.path.join(full, name + '.webp')), (w, h), interpolation=cv2.INTER_AREA)
def poly(*points):
    m = np.zeros((H, W), np.uint8)
    cv2.fillPoly(m, [np.array([(x * W, y * H) for x, y in points], np.int32)], 1)
    return m > 0
def round_(x, y, r, ry=None):
    m = np.zeros((H, W), np.uint8)
    cv2.ellipse(m, (int(x * W), int(y * H)), (max(1, int(r * H)), max(1, int((ry or r) * H))), 0, 0, 360, 1, -1)
    return m > 0
def grow(m, n): return cv2.dilate(m.astype(np.uint8), np.ones((n, n))) > 0
def clean(m, n): return cv2.morphologyEx(m.astype(np.uint8), cv2.MORPH_OPEN, np.ones((n, n))) > 0
def soft(m, far):
    """1 inside, down to 0 at the edge of what may move, over this much of the height. So nothing at rest is ever pulled along."""
    m = cv2.copyMakeBorder(m.astype(np.uint8), 1, 1, 1, 1, cv2.BORDER_REPLICATE)
    d = cv2.distanceTransform(m, cv2.DIST_L2, 5)[1:-1, 1:-1] / H - 1.0 / H
    t = np.clip(d / far, 0, 1)
    return t * t * (3 - 2 * t)
def value(im): return im.max(axis=2).astype(int)
Y, X = np.mgrid[0:H, 0:W]
x, y = (X + .5) / W, (Y + .5) / H
one = np.ones((H, W))

def write(name, vx=None, vy=None, water=None):
    vx, vy = (0 * one if v is None else v for v in (vx, vy))
    water = 0 * one if water is None else water
    red, green, blue = (np.clip(np.round(v), 0, 255).astype(np.uint8) for v in (128 + 127 * vx, 128 + 127 * vy, 255 * water))
    out = cv2.merge([blue, green, red])
    cv2.imwrite(os.path.join(here, name + '.move.webp'), out, [cv2.IMWRITE_WEBP_QUALITY, 101])
    if look:
        im = read(name, 960, 600).astype(float) * .55
        s = cv2.resize(np.hypot(vx, vy), (960, 600)); w = cv2.resize(water.astype(np.float64), (960, 600))
        im[..., 1] += 110 * s; im[..., 0] += 110 * w
        for j in range(5, H, 10):
            for i in range(5, W, 10):
                if math.hypot(vx[j, i], vy[j, i]) > .05: cv2.arrowedLine(im, (i * 3, j * 3), (int(i * 3 + vx[j, i] * 24), int(j * 3 + vy[j, i] * 24)), (0, 255, 255), 1, tipLength=.3)
        cv2.imwrite(os.path.join(look, name + '.jpg'), im)

def maps():
    # Water gate: the clouds, and the lake around the gate.
    gate = poly((.16, .09), (.84, .09), (.82, .25), (.78, .36), (.70, .36), (.70, .47), (.79, .45), (.79, 1), (.70, 1), (.70, .9), (.60, .83), (.60, .54), (.63, .54), (.63, .36), (.37, .36), (.37, .54), (.395, .54), (.395, .83), (.30, 1), (.23, 1), (.225, .45), (.30, .45), (.30, .36), (.22, .36), (.21, .24))
    hills = poly((0, .41), (.1, .42), (.24, .46), (.32, .48), (.38, .54), (.43, .55), (.5, .54), (.62, .55), (.72, .59), (.88, .58), (1, .54), (1, .66), (0, .66))
    sky = (y < .56) & ~gate & ~hills
    lake = (y > .655) & ~gate & ~poly((.42, 1), (.45, .84), (.55, .84), (.59, 1)) & ~poly((0, .64), (.09, .66), (.1, .8), (.15, .95), (.15, 1), (0, 1))
    s = soft(sky, .09)
    write('calm-water-gate', s * .95, s * -.2, soft(lake, .05))
    # Fuji: the lake, and barely the sky.
    s = soft((y < .5) & ~poly((0, .28), (.1, .3), (.25, .36), (.35, .37), (.45, .30), (.53, .25), (.62, .32), (.7, .35), (.85, .37), (1, .37), (1, .6), (0, .6)), .08)
    write('calm-fuji', s * .8, s * 0, soft((y > .485) & ~poly((0, .74), (.1, .76), (.24, .78), (.3, .8), (.5, .77), (.63, .75), (.75, .73), (.88, .7), (1, .72), (1, 1), (0, 1)), .05))
    # Evening temple: the sky between the trees.
    im = read('calm-evening-temple')
    dark = grow(clean(im[..., 2] < 95, 2) & (y > .1) | (im[..., 2] < 70), 3)
    s = soft((y < .55) & ~dark & ~poly((0, 0), (.07, .02), (.1, .2), (.1, .4), (0, .5)) & ~poly((.68, .17), (.8, .17), (.8, .4), (.66, .4)) & ~poly((.82, .1), (1, .1), (1, .5), (.8, .5)) & ~poly((.5, .15), (.65, .15), (.66, .5), (.5, .5)), .09)
    write('calm-evening-temple', s * .85, s * -.35)
    # Above the clouds: they come towards us, slowly far away and faster close by. The sun, the birds and the rock stay.
    birds = [(.34, .14), (.61, .115), (.393, .37), (.407, .405), (.3, .44), (.32, .45), (.36, .44), (.278, .565), (.307, .672), (.742, .47), (.61, .516), (.69, .543), (.64, .597)]
    rest = poly((.47, .4), (.54, .4), (.545, .56), (.62, .61), (.70, .77), (.66, .8), (.56, .87), (.45, .83), (.32, .75), (.41, .6), (.47, .56)) | round_(.355, .3, .07)
    for b in birds: rest |= round_(*b, .035)
    near = np.clip((y - .31) / .6, 0, 1)
    s = soft(~rest, .07) * soft(y < .3, .06) * .35 + soft(~rest & (y > .33), .08) * (.25 + .75 * near)
    side = np.clip((x - .4) / .6, -1, 1) * np.clip((y - .3) / .2, 0, 1)
    write('anime-above-the-clouds', s * np.where(y < .3, .9, .75 * side), s * np.where(y < .3, 0, .45))
    # Snow town: the smoke of the chimneys rises.
    s = np.maximum(soft(poly((.1, -.1), (.24, -.1), (.255, .13), (.31, .24), (.3, .37), (.24, .4), (.195, .41), (.19, .33), (.15, .2), (.09, .06)), .035), np.maximum(
        soft(poly((.295, .36), (.35, .36), (.35, .44), (.315, .47), (.29, .45)), .025), soft(poly((.42, .5), (.49, .47), (.5, .56), (.45, .585), (.425, .58)), .025)))
    lean = np.clip((.42 - y) / .3, 0, 1)
    write('anime-snow-town', s * (-.05 - .35 * lean), s * -.95)
    # Northern lights: the curtains stream up from behind the mountains.
    s = soft(y < np.interp(x[0], [0, .05, .15, .25, .33, .4, .5, .6, .7, .8, .85, .9, .95, 1], [.6, .6, .57, .55, .64, .68, .68, .67, .62, .53, .48, .42, .35, .28])[None, :], .1)
    ax, ay = x - .52, (y - .85) * .625
    far = np.hypot(ax, ay)
    lake = poly((0, .82), (.3, .81), (.45, .83), (.7, .83), (.72, .88), (.8, 1), (0, 1)) & ~poly((.46, .72), (.5, .72), (.5, .9), (.46, .9))
    write('space-northern-lights', s * (ax / far * .5 + .45), s * ay / far * .6, soft(lake, .05))
    # The black holes: what circles them runs along its own streaks.
    for name, (cx, cy), sense in (('space-black-hole', (.62, .43), 1), ('space-blue-hole', (.405, .425), 1)):
        big = cv2.cvtColor(read(name, W * 3, H * 3), cv2.COLOR_BGR2GRAY).astype(np.float32)
        gx, gy = cv2.Sobel(big, cv2.CV_32F, 1, 0), cv2.Sobel(big, cv2.CV_32F, 0, 1)
        jxx, jyy, jxy = (cv2.GaussianBlur(a, (0, 0), 11) for a in (gx * gx, gy * gy, gx * gy))
        turn = .5 * np.arctan2(2 * jxy, jxx - jyy) + math.pi / 2
        ux, uy = cv2.resize(np.cos(turn), (W, H)), cv2.resize(np.sin(turn), (W, H))
        dx, dy = (x - cx) * 1.6, y - cy
        flip = np.sign(ux * -dy + uy * dx) * sense
        flip[flip == 0] = 1
        light = cv2.GaussianBlur(cv2.resize(big, (W, H), interpolation=cv2.INTER_AREA), (0, 0), 2.2)
        s = np.clip((light - 14) / 45, 0, 1)
        # Slower far out, as with everything that circles something heavy.
        s = s * np.clip(.24 / np.maximum(np.hypot(dx, dy), .1), .3, 1)
        # The dark in the middle and its thin ring stay, and so does everything where the streaks cross or bend sharply.
        dark = clean((light < 34) & (np.hypot(dx, dy) < .24), 3)
        vx, vy = (cv2.GaussianBlur(v * s, (0, 0), 2.5) for v in (ux * flip, uy * flip))
        bend = sum(np.hypot(*np.gradient(cv2.GaussianBlur(v, (0, 0), 1.5))) for v in (ux * flip, uy * flip))
        calm = soft(~(dark | (grow(bend > .09, 3) & (np.hypot(dx, dy) < .3))), .045)
        vx, vy = vx * calm, vy * calm
        write(name, vx, vy)
    # Eclipse: the corona streams away from the sun.
    im = cv2.GaussianBlur(cv2.cvtColor(read('space-eclipse'), cv2.COLOR_BGR2GRAY).astype(np.float32), (0, 0), 3)
    dx, dy = (x - .48) * 1.6, y - .463
    far = np.hypot(dx, dy)
    s = np.clip((im - 26) / 40, 0, 1) * np.clip((far - .2) / .06, 0, 1)
    write('space-eclipse', s * dx / far, s * dy / far)
    # Only water.
    write('calm-sakura', water=soft((y > .7) & ~poly((.28, .6), (.72, .6), (.72, .72), (.5, .775), (.28, .74)), .04))
    write('anime-lantern-lake', water=soft((y > .65) & ~poly((.24, 1), (.24, .94), (.3, .92), (.32, .8), (.36, .81), (.37, .86), (.64, .86), (.65, .8), (.69, .81), (.71, .92), (.76, .96), (.76, 1)), .04))
    write('anime-petals', water=soft(poly((.45, .585), (1, .585), (1, .77), (.9, .735), (.73, .69), (.73, .645), (.62, .62), (.53, .62)), .035))
    write('cars-tunnel', water=soft((y > .715) | poly((0, .72), (.22, .65), (.25, .74), (0, 1)) | poly((.8, .67), (1, .71), (1, 1), (.75, .74)), .035) * np.clip((y - .64) / .1, 0, 1))
    # Last train: the pink clouds.
    im = read('anime-last-train').astype(int)
    leaves = grow(clean((im[..., 2] > 130) & (im[..., 0] < 120), 2), 5)
    s = soft((y < np.interp(x[0], [.4, .5, .6, .7, .8, .9, 1], [.33, .42, .42, .41, .33, .32, .2])[None, :]) & (x > .37) & ~leaves & ~round_(.39, .27, .12), .08)
    write('anime-last-train', s * .8, s * -.05)
    # Full moon: the thin clouds beside it.
    left, right = poly((0, .03), (.2, .16), (.39, .27), (.39, .36), (0, .3)), poly((1, 0), (1, .33), (.6, .33), (.62, .24), (.75, .16))
    s = soft(left | right, .07)
    write('anime-full-moon', s * .85, s * .12)
    # Moon stairs, the arch and the pool in the dunes: only the water.
    write('dreams-moon-stairs', water=soft((y > .53) & ~poly((.42, .5), (.58, .5), (.62, .65), (.71, .8), (.79, .9), (.87, 1), (.87, 1.1), (.13, 1.1), (.13, 1), (.21, .9), (.29, .8), (.38, .65)), .04))
    write('dreams-arch', water=soft((y > .63) & ~poly((.395, .5), (.465, .5), (.465, .86), (.395, .86)) & ~poly((.56, .5), (.62, .5), (.62, .83), (.56, .83)), .04))
    write('dreams-quiet-dunes', water=soft(round_(.513, .776, .335, .054), .02))

COLOURS = {'white': '#FFFFFF', 'warm': '#FFD9A8', 'cool': '#BCD4FF'}
def stars(name, most, apart, where=None, sizes=(.004, .012), seen=30):
    """The brightest points of a picture, as [x, y, size, which colour]."""
    w, h = 1920, 1200
    im = read(name, w, h)
    g = im.max(axis=2).astype(np.float32)
    g = cv2.GaussianBlur(g, (0, 0), 1.0)
    d = g - cv2.medianBlur(np.clip(g, 0, 255).astype(np.uint8), 31).astype(np.float32)
    if where is not None: d = np.where(cv2.resize(where.astype(np.uint8), (w, h), interpolation=cv2.INTER_NEAREST) > 0, d, 0)
    top = (d == cv2.dilate(d, np.ones((9, 9)))) & (d > seen)
    ys, xs = np.nonzero(top)
    out = []
    for k in np.argsort(-d[ys, xs]):
        px, py = int(xs[k]), int(ys[k])
        if px < 12 or py < 60 or px > w - 12 or py > h - 60 or any((px - a) ** 2 + (py - b) ** 2 < (apart * h) ** 2 for a, b, *_ in out): continue
        r = 1
        while r < 14 and d[py, min(w - 1, px + r)] + d[py, max(0, px - r)] + d[min(h - 1, py + r), px] + d[max(0, py - r), px] > d[py, px] * 1.6: r += 1
        b_, g_, r_ = (float(v) for v in im[max(0, py - 2):py + 3, max(0, px - 2):px + 3].reshape(-1, 3).mean(axis=0))
        out.append((px, py, r, 2 if b_ > r_ * 1.12 else 1 if r_ > b_ * 1.12 else 0))
        if len(out) == most: break
    return [[round(a / w, 4), round(b / h, 4), round(min(sizes[1], max(sizes[0], r * 2.6 / h)), 4), c] for a, b, r, c in out]

def moves():
    c3 = [COLOURS['white'], COLOURS['warm'], COLOURS['cool']]
    def star(name, most, apart, where=None, **more):
        sizes, seen = more.pop('sizes', (.004, .012)), more.pop('seen', 30)
        return dict(kind='stars', colors=c3, at=stars(name, most, apart, where, sizes, seen), **more)
    pink, pale = ['#FFD3E2', '#F9B4CB', '#FFE6EE'], ['#FFF1F4', '#FBD9E2', '#F6C6D3']
    m = {}
    m['calm-sakura'] = [dict(kind='water', strength=.0035, speed=1, horizon=.62), dict(kind='petals', amount=30, colors=pink, size=[.007, .03], speed=.045, wind=.35, seed=3)]
    m['calm-blossom'] = [dict(kind='petals', amount=14, colors=pale, size=[.014, .06], speed=.04, wind=.6, seed=8)]
    m['calm-water-gate'] = [dict(kind='flow', speed=.0035, period=12), dict(kind='water', strength=.0022, speed=.7, horizon=.6)]
    m['calm-fuji'] = [dict(kind='flow', speed=.0018, period=14), dict(kind='water', strength=.003, speed=.7, horizon=.44)]
    m['calm-bamboo'] = [dict(kind='mist', amount=.13, colors=['#CFE6D6'], area=[-.1, .2, 1.1, .78], size=[.55, .2], speed=.007, seed=2), dict(kind='leaves', shape='bamboo', amount=8, colors=['#A9C46A', '#7FA64A', '#D2CF7C'], size=[.012, .034], speed=.05, wind=.25, seed=5)]
    m['calm-lanterns'] = [dict(kind='mist', amount=.12, colors=['#C9CDBF'], area=[.2, .3, 1.15, .95], size=[.6, .2], speed=.008, seed=4), dict(kind='glow', colors=['#FFB070'], amount=.3, at=[[.175, .41, .2, 0], [.447, .56, .05, 0], [.415, .55, .035, 0]], speed=.8, seed=1)]
    m['calm-first-snow'] = [dict(kind='snow', amount=95, colors=['#FFFFFF'], size=[.0045, .021], speed=.055, wind=.18, seed=1)]
    m['calm-evening-temple'] = [dict(kind='flow', speed=.0032, period=12)]
    m['calm-bonsai'] = [dict(kind='dust', amount=26, colors=['#FFDDAE', '#FFF0D8'], area=[-.05, 0, .62, .85], size=[.0018, .0065], speed=.007, seed=6)]
    m['anime-lantern-lake'] = [dict(kind='water', strength=.0013, speed=.8, horizon=.6), star('anime-lantern-lake', 34, .05, y < np.interp(x[0], [0, .1, .13, .25, .4, .5, .6, .7, .85, .95, 1], [.05, .08, .1, .22, .33, .4, .4, .25, .1, .1, .0])[None, :], amount=.75), dict(kind='lanterns', amount=9, colors=['#FFB45E', '#FFCF8A'], area=[.16, .02, .84, .66], size=[.012, .034], speed=.011, wind=.12, seed=7)]
    m['anime-petals'] = [dict(kind='water', strength=.0024, speed=1, horizon=.52), dict(kind='petals', amount=20, colors=['#FFD9E6', '#FBB9D0', '#FFEFF4'], size=[.009, .034], speed=.05, wind=.5, seed=11)]
    m['anime-full-moon'] = [dict(kind='sway', strength=.009, period=30), star('anime-full-moon', 26, .06, (y < .42) & ~round_(.5, .245, .22), amount=.9, seen=18), dict(kind='glow', colors=['#9CC4FF'], amount=.16, at=[[.499, .245, .36, 0]], speed=.25, seed=2), dict(kind='meteor', colors=['#E4EEFF'], area=[.1, .06, .36, .16], size=[.16, .22], period=48, way=[.9, .42], seed=4)]
    m['anime-rain-street'] = [dict(kind='ripples', amount=16, colors=['#D8ECFF'], area=[.36, .68, .66, .98], size=[.008, .03], period=1.5, horizon=.55, seed=2), dict(kind='rain', amount=52, colors=['#D3E4F5'], size=[.0011, .0024], speed=1.7, wind=.06, strength=.3, seed=3), dict(kind='glow', colors=['#FFB765', '#FF6A4A'], amount=.16, at=[[.195, .1, .16, 0], [.78, .345, .15, 0], [.93, .195, .14, 1], [.157, .2, .13, 1], [.327, .22, .1, 0]], speed=.5, seed=5)]
    m['anime-fireflies'] = [dict(kind='mist', amount=.1, colors=['#8FD8C4'], area=[-.1, .35, 1.1, .85], size=[.6, .2], speed=.006, seed=9), dict(kind='fireflies', amount=17, colors=['#C9FF9A', '#B8FFC8', '#E9FFB0'], area=[.05, .25, .95, .95], size=[.007, .019], speed=.03, seed=4)]
    m['anime-above-the-clouds'] = [dict(kind='sway', strength=.011, period=26), dict(kind='glow', colors=['#FFC97A'], amount=.35, at=[[.502, .455, .11, 0]], speed=.55, seed=3)]
    m['anime-last-train'] = [dict(kind='sway', strength=.010, period=28), dict(kind='leaves', shape='maple', amount=18, colors=['#E8452C', '#C22A34', '#F07A3A'], size=[.014, .042], speed=.055, wind=.4, seed=2)]
    m['anime-snow-town'] = [dict(kind='flow', speed=.0075, period=6), dict(kind='snow', amount=62, colors=['#F4F9FF'], size=[.003, .015], speed=.045, wind=.12, seed=6), dict(kind='glow', colors=['#FFC861'], amount=.2, at=[[.443, .665, .1, 0], [.617, .725, .08, 0]], speed=.6, seed=2)]
    m['anime-late-night'] = [dict(kind='rain', amount=44, colors=['#CFE2FF'], size=[.001, .0022], speed=1.5, wind=.05, strength=.34, seed=5, clip=[[[.517, -.01], [.755, -.01], [.755, .655], [.517, .625]], [[.79, -.01], [.995, -.01], [.995, .69], [.96, .685], [.93, .67], [.79, .66]]])]
    m['space-black-hole'] = [dict(kind='flow', speed=.012, period=7), star('space-black-hole', 46, .06, ~round_(.6, .43, .52, .36), amount=.9)]
    m['space-blue-hole'] = [dict(kind='flow', speed=.012, period=7), star('space-blue-hole', 46, .06, ~round_(.42, .45, .62, .42), amount=.9)]
    m['space-nebula'] = [star('space-nebula', 48, .055, amount=.8), dict(kind='dust', amount=16, colors=['#CFE0FF', '#FFE3F2'], size=[.0015, .005], speed=.006, seed=3)]
    m['space-andromeda'] = [star('space-andromeda', 60, .05, amount=.85, seen=60)]
    m['space-city-lights'] = [star('space-city-lights', 60, .035, y > .36, amount=.55, sizes=(.004, .009))]
    m['space-eclipse'] = [dict(kind='flow', speed=.014, period=8)]
    m['space-orion'] = [star('space-orion', 40, .05, amount=.8, sizes=(.005, .016))]
    m['space-northern-lights'] = [dict(kind='flow', speed=.0036, period=13), dict(kind='water', strength=.0026, speed=.8, horizon=.78), star('space-northern-lights', 26, .07, y < .5, amount=.8, seen=14)]
    m['space-milky-way'] = [star('space-milky-way', 64, .05, y < .72, amount=.85, seen=60), dict(kind='meteor', colors=['#EAF2FF'], area=[.45, .08, .8, .3], size=[.16, .26], period=42, way=[-.85, .5], seed=2)]
    m['cars-tunnel'] = [dict(kind='water', strength=.0022, speed=.9, horizon=.55)]
    m['cars-rainy-night'] = [dict(kind='rain', amount=46, colors=['#C9D9E6'], size=[.001, .0022], speed=1.7, wind=.05, strength=.4, seed=9), dict(kind='ripples', amount=14, colors=['#BFD3E4'], area=[-.02, .6, 1.02, .98], size=[.007, .024], period=1.4, horizon=.35, seed=3)]
    gleam = lambda area, **k: dict(dict(kind='gleam', amount=.6, colors=['#FFFFFF'], area=area, size=[.42, 0], period=22, way=[1, .35], seed=1), **k)
    m['cars-silhouette'] = [gleam([.08, .36, .92, .85], amount=.8)]
    m['cars-white'] = [gleam([.4, .3, 1, .95], amount=.35, way=[1, .5])]
    m['cars-garage'] = [gleam([.1, .3, .88, .88], amount=.55, way=[1, .5])]
    m['cars-tail-light'] = [dict(kind='glow', colors=['#FF2A1C'], amount=.2, at=[[.4, .52, .5, 0], [.62, .45, .45, 0]], speed=.35, seed=1)]
    m['cars-hairpin'] = [star('cars-hairpin', 40, .045, (y > .66) & (y < .8) & (x > .58) | (y < .5), amount=.8, seen=16)]
    m['cars-yellow'] = [gleam([.12, .38, .88, .8], amount=.5)]
    m['cars-side-street'] = [dict(kind='rain', amount=40, colors=['#E6EDF2'], size=[.001, .0022], speed=1.7, wind=-.05, strength=.4, seed=4)]
    # ---- the ones of 4.0 ----
    places = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'wall-places.json')))
    glow = lambda at, colors, amount, speed, seed=1: dict(kind='glow', colors=colors, amount=amount, at=[[*p, 0] if len(p) == 3 else p for p in at], speed=speed, seed=seed)
    lamps = lambda name, radius: [[px, py, radius] for px, py, *_ in places[name]]
    motes = lambda amount, area, colors, seed: dict(kind='dust', amount=amount, colors=colors, area=area, size=[.0018, .006], speed=.007, seed=seed)
    def tint(c): return 2 if int(c[5:7], 16) > int(c[1:3], 16) * 1.12 else 1 if int(c[1:3], 16) > int(c[5:7], 16) * 1.12 else 0
    m['dreams-island-tree'] = [dict(kind='mist', amount=.12, colors=['#C9D6EA'], area=[-.1, .56, 1.1, 1.2], size=[.6, .16], speed=.008, seed=3), dict(kind='stars', colors=c3, at=[[px, py, round(.006 + .004 * k, 4), tint(c)] for px, py, k, c in places['dreams-island-tree']], amount=.75)]
    m['dreams-moon-stairs'] = [dict(kind='water', strength=.0024, speed=.8, horizon=.49)]
    m['dreams-arch'] = [dict(kind='water', strength=.0026, speed=.8, horizon=.56)]
    m['dreams-quiet-dunes'] = [dict(kind='water', strength=.0022, speed=.7, horizon=.6)]
    m['dreams-night-poppies'] = [dict(kind='mist', amount=.17, colors=['#BFD9D2'], area=[-.1, .46, 1.1, 1.05], size=[.6, .2], speed=.009, seed=6)]
    m['library-candles'] = [glow(lamps('library-candles', .12), ['#FFC27A'], .34, 2.6, 3), glow(lamps('library-candles', .5), ['#FF9A4A'], .1, 2.6, 3)]
    m['library-fireside'] = [glow(lamps('library-fireside', .16), ['#FF9A42'], .3, 3.2, 2), glow([[.71, .72, .5]], ['#FF7A2A'], .13, 3.2, 2)]
    m['library-reading-hall'] = [glow(lamps('library-reading-hall', .07), ['#FFCB69'], .26, .9, 4)]
    pane = lambda x0, x1, a, b, c, d: [[x0, a], [x1, b], [x1, c], [x0, d]]
    m['library-rainy-window'] = [dict(kind='rain', amount=170, colors=['#D6E8FF'], size=[.0009, .0017], speed=1.3, wind=0, strength=.34, seed=6, clip=[
        pane(.5203, .5538, .2744, .2669, .3477, .3563), pane(.5556, .5932, .2653, .2542, .3401, .3487), pane(.6086, .6474, .2492, .2376, .33, .3376), pane(.6506, .688, .2366, .2265, .3214, .329),
        pane(.5213, .5541, .3805, .3729, .5815, .5825), pane(.556, .5935, .3719, .3653, .58, .581), pane(.6112, .6481, .3628, .3552, .579, .58), pane(.6515, .6892, .3537, .3467, .5775, .5785),
        pane(.5213, .5541, .585, .584, .6785, .677), pane(.556, .5935, .584, .5835, .681, .68), pane(.6112, .6481, .583, .582, .682, .681), pane(.6515, .6892, .5815, .581, .6845, .6835),
        [[.5213, .2694], [.5538, .2593], [.5575, .2315], [.5733, .2037], [.5512, .1633], [.5339, .1962], [.5244, .2315]], [[.5591, .1558], [.5796, .118], [.6001, .1103], [.6222, .1113], [.6427, .1255], [.6001, .2265]],
        [[.6522, .1345], [.6695, .1608], [.6837, .1962], [.6869, .2239], [.6497, .234], [.6443, .2063], [.6301, .1886]]]), glow(lamps('library-rainy-window', .16), ['#FFD48A'], .14, .6, 2)]
    m['library-snowed-in'] = [dict(kind='snow', amount=300, colors=['#EAF4FF'], size=[.0026, .0085], speed=.034, wind=.12, seed=4, clip=[
        pane(.1933, .2645, .046, .092, .314, .288), [[.1933, .312], [.2665, .335], [.2665, .617], [.2438, .612], [.224, .551], [.1933, .571]], pane(.2996, .3756, .115, .1645, .346, .326), pane(.3007, .3785, .346, .369, .585, .595),
        pane(.6107, .6862, .173, .124, .3376, .3606), pane(.6104, .6843, .375, .355, .605, .605), pane(.717, .7948, .1125, .0635, .3087, .329), pane(.717, .7953, .349, .323, .605, .605)]), glow([[.4917, .44, .2]], ['#FFB057'], .16, .9, 5)]
    m['library-round-library'] = [glow([[.513, .05, .13], [.275, .665, .1], [.32, .665, .07], [.7, .66, .08], [.717, .655, .08], [.93, .555, .13]], ['#FFBE6E'], .18, .7, 3)]
    m['library-old-college'] = [glow([[.838, .385, .18]], ['#FFB057'], .24, 1.1, 4)]
    m['library-globe'] = [motes(26, [.36, .08, .86, .74], ['#FFE2B4', '#FFF1DA'], 5)]
    m['library-overgrown'] = [motes(28, [.22, .12, .78, .82], ['#FFF0CF', '#F2F7E4'], 7)]
    m['nature-mushrooms'] = [motes(18, [.12, .1, .9, .72], ['#E9F6D8', '#FFF4D6'], 4), glow([[.5, .47, .24]], ['#FFF0CC'], .1, .45, 2)]
    m['nature-dandelion'] = [motes(16, [.3, -.05, 1.05, .8], ['#E8F1FF', '#FFFFFF'], 8)]
    m['retro-old-screen'] = [dict(kind='glow', colors=['#FF8A2A', '#3FB4FF'], amount=.17, at=[[.87, .7, .22, 0], [.43, .55, .3, 1], [.145, .45, .16, 1]], speed=.8, seed=6)]
    m['retro-aquarium'] = [motes(34, [-.05, .05, 1.05, .9], ['#CDEEFF', '#FFFFFF'], 3)]
    m['retro-city-drive'] = [star('retro-city-drive', 46, .03, (y < .36) | (y > .47) & (y < .54) & (x < .7), amount=.75, sizes=(.003, .008), seen=26)]
    return m

if look: os.makedirs(look, exist_ok=True)
maps()
path = os.path.join(here, 'walls.json')
all_ = json.load(open(path, encoding='utf-8'))
m = moves()
for p in all_['pictures']:
    p.pop('moves', None)
    if m.get(p['id']): p['moves'] = m[p['id']]
text = json.dumps(all_, indent=1, ensure_ascii=False)
# A layer to a line keeps the file readable.
marks = {}
for p in all_['pictures']:
    if 'moves' in p:
        p['moves'] = [f'@@{len(marks) + i}@@' for i in range(len(m[p['id']]))]
        for i, layer in zip(p['moves'], m[p['id']]): marks[f'"{i}"'] = json.dumps(layer, separators=(', ', ': '))
text = json.dumps(all_, indent=1, ensure_ascii=False)
for k, v in marks.items(): text = text.replace(k, v)
open(path, 'w', encoding='utf-8', newline='\n').write(text + '\n')
