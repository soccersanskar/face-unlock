"""Draws the app icon, app/app.ico: black glass with a silver edge, and a white face in a viewfinder. Run it from the project folder.
Each size is drawn on its own, with edges on whole pixels, so the small ones stay sharp."""
import math
from PIL import Image, ImageChops, ImageDraw, ImageFilter

def shade(n, top, bottom, bend=1.0):
    """A soft change from one colour to another, from top to bottom."""
    g = Image.new("RGBA", (1, n))
    for y in range(n):
        t = (y / max(n - 1, 1)) ** bend
        g.putpixel((0, y), tuple(round(a + (b - a) * t) for a, b in zip(top, bottom)))
    return g.resize((n, n))

def draw(n):
    k = 8 if n < 128 else 4                  # drawn larger, then scaled down
    N = n * k
    px = lambda f: max(1, round(f * n)) * k  # a length in whole pixels
    pad = 0 if n < 40 else px(.03)
    def tile(inset):
        m = Image.new("L", (N, N))
        ImageDraw.Draw(m).rounded_rectangle((inset, inset, N - inset - 1, N - inset - 1), max(1, round((N - 2 * pad) * .26) - (inset - pad)), 255)
        return m
    im = Image.new("RGBA", (N, N))
    edge = max(k, round(.016 * N)) if n >= 24 else k
    # The edge catches the light at the top. It keeps the tile visible on a dark taskbar.
    im.paste(shade(N, (188, 191, 198, 255), (74, 76, 82, 255), .7), (0, 0), tile(pad))
    glass = tile(pad + edge)
    im.paste(shade(N, (46, 47, 53, 255), (8, 8, 10, 255), .8), (0, 0), glass)
    if n >= 40:
        # Light from above, resting on the glass.
        glow = Image.new("L", (N, N))
        ImageDraw.Draw(glow).ellipse((N * .06, -N * .62, N * .94, N * .4), fill=26)
        glow = ImageChops.multiply(glow.filter(ImageFilter.GaussianBlur(N * .11)), glass)
        im.paste(Image.new("RGBA", (N, N), (255, 255, 255, 255)), (0, 0), glow)

    ink = Image.new("L", (N, N))
    d = ImageDraw.Draw(ink)
    w = px(.062) if n >= 40 else px(.075)
    # Corner marks, as in a viewfinder. Below 32 pixels they would only blur the face.
    big = n >= 32
    if big:
        m, r, arm = px(.19), px(.13), px(.045)
        for fx in (0, 1):
            for fy in (0, 1):
                c = Image.new("L", (N, N)); q = ImageDraw.Draw(c)
                q.arc((m, m, m + 2 * r, m + 2 * r), 180, 270, 255, w)
                q.rectangle((m + r, m, m + r + arm, m + w - 1), 255)
                q.rectangle((m, m + r, m + w - 1, m + r + arm), 255)
                q.ellipse((m + r + arm - w / 2, m, m + r + arm + w / 2, m + w - 1), 255)
                q.ellipse((m, m + r + arm - w / 2, m + w - 1, m + r + arm + w / 2), 255)
                if fx: c = c.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
                if fy: c = c.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
                ink = ImageChops.lighter(ink, c)
        d = ImageDraw.Draw(ink)
    # Two eyes and a smile.
    ew, eh = px(.075 if big else .125), px(.15 if big else .2)
    ex, ey = px(.36 if big else .27), px(.345 if big else .24)
    for x in (ex, N - ex - ew):
        d.rounded_rectangle((x, ey, x + ew - 1, ey + eh - 1), ew // 2, 255)
    bend = 35 if big else 48
    s, cy, lw = (.17, .485 * N, w) if big else (.30, .46 * N, max(px(.09), round(1.7 * k)))
    d.arc((N / 2 - s * N, cy - s * N, N / 2 + s * N, cy + s * N), bend, 180 - bend, 255, lw)
    for side in (-1, 1):                     # round ends
        a, mid = math.radians(bend), s * N - lw / 2
        x, y = N / 2 + side * mid * math.cos(a), cy + mid * math.sin(a)
        d.ellipse((x - lw / 2, y - lw / 2, x + lw / 2, y + lw / 2), 255)
    if n >= 128:
        # A breath of light around the face.
        soft = ink.filter(ImageFilter.GaussianBlur(N * .022)).point(lambda v: v * .22)
        im.paste(Image.new("RGBA", (N, N), (255, 255, 255, 255)), (0, 0), soft)
    im.paste(shade(N, (255, 255, 255, 255), (206, 210, 218, 255), 1.4), (0, 0), ink)
    return im.resize((n, n), Image.Resampling.BOX)

SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)

if __name__ == "__main__":
    images = [draw(n) for n in SIZES]
    images[-1].save("app/app.ico", sizes=[(n, n) for n in SIZES], append_images=images[:-1])
