# Wallpapers that move

`notch/walls/walls.json` says for each picture what moves on it, in `"moves"`. A picture without it stays still. Nothing here is stored per frame: everything is worked out from the time, so any moment can be painted on its own and nothing ever has to jump back.

The Windows side is `notch/WallMotion.cs`. The numbers are made by `tools/wall-motion.py`; change them there, not in walls.json.

## Ground rules

- **Places** are `x` from 0 (left) to 1 (right) and `y` from 0 (top) to 1 (bottom) of the whole picture. Pictures are 16 to 10 and are cut to fill the screen: with a screen of `W` by `H` pixels, `u = max(W / 1.6, H)`, and a place is at pixel `((W - 1.6u) / 2 + 1.6u x, (H - u) / 2 + u y)`.
- **Lengths, sizes and speeds** are in heights of the picture (times `u` gives pixels), and per second. Where one is added to `x`, divide it by 1.6.
- `t` is the time in seconds. `frac(a) = a - floor(a)`, `mix(a, b, p) = a + (b - a) p`, `smooth(p) = p² (3 - 2p)` with p kept in 0 to 1. Angles are in radians. "6.28" is that number, not 2 pi.
- **Chance**, the same on both systems, in doubles: `chance(seed, i, k) = frac(sin(12.9898 i + 78.233 k + 37.719 seed) * 43758.5453)`. Below, `c(k)` is short for `chance(seed, i, k)` with `i` the number of the thing, from 0.
- `n` is how many there are (`amount`, for kinds that are counted). `z` says how near a thing is: 0 far, 1 close. `size` is `[smallest, largest]`.
- **window(soft)**: for `area` = `[left, top, right, bottom]`, the product of `smooth(distance from an edge / soft)` for each edge that lies inside the picture (left and top over 0, right and bottom under 1). The distance is in x or y as it is. The other edges don't fade.
- **Order**: first flow, sway and water, then mist, gleam and glow, then everything that flies, each in the order of the list.
- **Laid over** means ordinary mixing. **Added** means that the light is added (colour times strength, at most 255).
- All of it fades in over about 1.5 seconds and out over 0.35. Strengths are multiplied by that, and so is how far flow, sway and water move.
- At most 30 frames a second, and nothing at all while: something covers the screen, a game runs, the PC is on battery, locked or remote, its screen is off, or animations are switched off.

A key that isn't there: `speed`, `strength`, `amount`, `horizon`, `wind`, `shade` and `seed` are 0, `period` is 10, `size` is `[0.01, 0.01]`, `way` is `[1, 0]`, `area` is `[0, 0, 1, 1]`, `colors` is `["#FFFFFF"]`.

## The map: `<id>.move.webp`

320 by 200, lossless. Only pictures with `flow`, `sway` or `water` have one. **These are numbers, not colours: read them without any colour conversion**, and mix between the four nearest.

- Red and green: which way and how fast, `vx = (R - 128) / 127`, `vy = (G - 128) / 127`. Less than 1 from 128 means it stands still.
- Blue: how much of a place is water, `wet = B / 255`. Where `wet` is 0.004 or more, only the water formula counts.

Every place has its own delay, so that a sky doesn't breathe: `late = 0.25 (sin(7.3x + 4.1y) + sin(11.9y - 5.7x + 1.3))`.

### flow: `speed`, `period`
It goes on and on. The picture is read twice, half a round apart:

    p = frac(t / period + late),  q = frac(p + 0.5)
    first  = picture at place + v * (0.5 - p) * speed * period
    second = picture at place + v * (0.5 - q) * speed * period
    shown  = mix(second, first, 1 - |2p - 1|)

### sway: `strength`, `period`
For clouds that are drawn. Flow would show their outlines twice, so these go slowly there and back:

    a = 2 pi (t / period + late)
    along  = strength (sin(a) + 0.25 sin(2a + 0.4 pi))
    beside = 0.35 strength sin(a + 0.5 pi)
    shown  = picture at place - v * along + (vy, -vx) * beside

### water: `strength`, `speed`, `horizon`
`horizon` is the `y` at which the water would end far away. Waves are closer together there.

    d = ln(max(0.012, y - horizon)),  X = 1.6 x,  s = t * speed
    a = strength * wet * min(1, max(0.012, y - horizon) / 0.3)
    dy = a (0.6 sin(40d + 3X + 1.3s) + 0.4 sin(63d - 5X - 1.9s + 0.54 pi))
    dx = 0.8 a sin(23d + 4X + 0.9s + 0.2 pi)
    shown = picture at place + (dx, dy)

## Soft light and mist

### mist: `amount`, `colors[0]`, `area`, `size` (width and height of a cloud), `speed`, `seed`
`N` is smooth noise: `chance(seed, i & 63, j & 63)` at whole numbers, mixed between them with `smooth`.

    X = 1.6 x,  g = t * speed
    m = 0.62 N((X - g) / w, (y + 0.12g) / h) + 0.38 N(2.3 (X - 1.9g) / w + 17, 2.1 (y - 0.2g) / h + 9)
    laid over with amount * smooth((m - 0.3) / 0.45) * window(0.2)

### gleam: `amount`, `area`, `size[0]`, `period`, `way`
A band of light that passes over a car, then a pause as long. `w` is `way` made one long.

    pass = 2 frac(t / period)          nothing from 1 on
    A = 1.6 left wx + top wy,  B = 1.6 right wx + bottom wy
    mid = mix(min(A, B) - size, max(A, B) + size, pass)
    d = (1.6 x wx + y wy - mid) / size  nothing outside -1 to 1
    v = amount (1 - d²)³ window(0.12)
    shown = picture * (1 + v)

It makes what is there lighter, so black stays black. Its colour isn't used.

### glow: `amount`, `at` (`[x, y, radius, colour]`), `speed`, `seed`
A lamp that isn't quite steady. `i` is the number in `at`.

    lit = 0.5 + 0.5 (0.6 sin(speed t (1.1 + 0.6 c(0)) + 6.28 c(1)) + 0.4 sin(speed t (2.3 + 0.9 c(2)) + 6.28 c(3)))
    d = distance / radius              nothing from 1 on
    added: colour * amount * lit * (1 - smooth(d))^1.8

Dark mist needs a little noise in the rounding (Windows uses a 4 by 4 pattern), or it gets steps.

## What flies

The wind for all of them: `gust(t) = 1.4 sin(0.21t) + 1.9 sin(0.083t + 1) + 0.5 sin(0.47t + 2)`.

A **spot** of radius `r` with edge `e`: full up to `e r`, then `1 - smooth((d - e) / (1 - e))`, to the power of 1.8 if `e` is under 0.05.

A thing that comes back is another one each time: `round` counts how often it did, `k = floor(round) mod 9973`, and its new place comes from `chance(seed + 100, i, k)`.

### petals, leaves: `amount`, `colors`, `size`, `speed`, `wind`, `shade`, `shape`, `seed`

    z = ((i + c(0)) / n)^1.25,  size = mix(size0, size1, z^2.2),  blur = (|z - 0.45| / 0.55)^1.6
    fast = speed (0.55 + 1.1z) (0.8 + 0.4 c(1)),  E = 1.16
    y = E frac(c(2) + t fast / E) - 0.08
    sway = 0.012 (1 + z) sin(t (0.5 + 0.5 c(3)) + 6.28 c(4)) + 0.006 sin(t (1.1 + c(5)) + 6.28 c(6))
    x = E frac(c(7) + (wind fast t + 0.02 (0.4 + z) wind gust(t)) / 1.6 / E + sway / E) - 0.08
    turn = 6.28 c(8) + t (0.25 + 0.5 c(9)) (c(10) < 0.5 ? -1 : 1) + 0.5 sin(0.7t + 6.28 c(11))
    over = sin(t (0.6 + 0.9 c(12)) + 6.28 c(13))
    width * (0.3 + 0.7 |over|),  colour number floor(c(14) * colours)
    strength = (0.95 - 0.45 blur) (0.8 + 0.2 |over|) window(0.1)

Blurred by `0.2 blur size`. With `shade`, the strength is also multiplied by `mix(1, min(1, 1.4 L), shade)`, where `L` is the square root of how light the picture is there (averaged over about a 25th of its height). The shapes are `petal`, `maple` and `bamboo`, drawn in `Falling.Shape`: from the colour 35% to white at the tip, to 22% to black at the stalk.

### snow: `amount`, `colors[0]`, `size`, `speed`, `wind`, `seed`

    z = ((i + c(0)) / n)^1.4,  size = mix(size0, size1, z^2.6),  near = smooth((z - 0.45) / 0.55)
    fast = speed (0.5 + 1.2z) (0.8 + 0.4 c(1)),  E = 1.08
    y = E frac(c(2) + t fast / E) - 0.04
    sway = 0.01 (0.6 + z) sin(t (0.35 + 0.45 c(3)) + 6.28 c(4)) + 0.004 sin(t (0.9 + 0.7 c(5)) + 6.28 c(6))
    x = E frac(c(7) + (wind fast t + 0.02 (0.4 + z) wind gust(t)) / 1.6 / E + sway / E) - 0.04
    a spot, r = size / 2 (1.15 + 0.35 near), e = 0.42 (1 - near)
    strength = mix(0.62 + 0.3 c(8), 0.34, near) window(0.1)

### rain: `amount`, `colors[0]`, `size` (thickness), `speed`, `wind`, `strength`, `clip`, `seed`

    z = (i + c(0)) / n,  fast = speed (0.65 + 0.6z),  length = 0.045 fast,  E = 1 + 2 length
    round = t fast / E + c(1)
    y = E frac(round) - length,  x = 1.1 chance(seed + 100, i, k) - 0.05 + wind y / 1.6
    thickness = mix(size0, size1, z²), at least a pixel
    strength = strength (0.5 + 0.5 c(2)) (1 - 0.35z) window(0.1)

A line that leans by `atan(wind)`: clear at the top, 150 of 255 at 0.55, full at 0.92, clear at the bottom. `clip` is a list of shapes, each a list of `[x, y]`: it rains only inside those (the panes of a window).

### ripples: `amount`, `colors[0]`, `area`, `size`, `period`, `horizon`, `seed`

    round = t / (period (0.8 + 0.5 c(0))) + c(1),  p = frac(round)
    x = mix(left, right, chance(seed + 100, i, k)),  y = mix(top, bottom, sqrt(chance(seed + 200, i, k)))
    near = (y - horizon) / (1 - horizon), from 0.05 to 1,  R = mix(size0, size1, near)
    a ring R p^0.55 wide and 0.34 of that high, a line of about 0.05 R
    a second one of 0.6 of the width and 0.2 of the height, at 90 of 255
    strength = 0.5 (1 - p)^1.6 smooth(p / 0.08)

### fireflies: `amount`, `colors`, `area`, `size`, `speed`, `seed`

    z = (i + c(0)) / n,  size = mix(size0, size1, z²),  round = t / (5 + 4 c(1)) + c(2),  p = frac(round)
    way = 6.28 chance(seed + 300, i, k),  far = 6 speed (0.6 + z) (p - 0.5)
    x = mix(left, right, chance(seed + 100, i, k)) + (cos(way) far + 0.012 sin(t (0.7 + 0.5 c(3)) + 6.28 c(4))) / 1.6
    y = mix(top, bottom, chance(seed + 200, i, k)) + 0.5 sin(way) far + 0.012 sin(t (0.9 + 0.5 c(5)) + 6.28 c(6))
    lit = sin(pi p)² (0.82 + 0.18 sin(2.3t + 6.28 c(7))),  r = size / 2,  colour number floor(c(8) * colours)
    added: a spot of 4.2 r, e = 0, strength 0.5 lit
    laid over: a spot of r, e = 0.25, half way to white, strength 0.95 lit

### dust: `amount`, `colors`, `area`, `size`, `speed`, `seed`
`w` and `h` are the width and height of the area.

    z = (i + c(0)) / n,  size = mix(size0, size1, z²),  way = 6.28 c(1),  fast = speed (0.5 + z),  blur = smooth((z - 0.5) / 0.5)
    fx = frac(c(2) + (cos(way) fast t + 0.01 sin(0.23t + 6.28 c(3))) / 1.6 / w),  x = left + w fx
    fy = frac(c(4) + (0.6 sin(way) fast t + 0.008 sin(0.31t + 6.28 c(5))) / h),   y = top + h fy
    added: a spot, r = size / 2 (1.3 + 0.6 blur), e = 0.3 (1 - blur), colour number floor(c(8) * colours)
    strength = mix(0.75, 0.3, blur) (0.55 + 0.45 sin(t (0.4 + 0.8 c(6)) + 6.28 c(7)))
               * smooth(min(fx, 1 - fx) / 0.18) smooth(min(fy, 1 - fy) / 0.18)

### stars: `amount`, `at` (`[x, y, size, colour]`), `colors`, `seed`
The stars that are in the picture, each now lighter, now darker.

    s = sin(t (0.5 + 0.9 c(0)) + 6.28 c(1)) sin(t (0.9 + 1.1 c(2)) + 6.28 c(3))
    s > 0: added, a spot of 1.5 size, e = 0, in its colour, strength amount s^1.4
    else:  laid over, a spot of 0.8 size, e = 0, in black, strength 0.6 amount (-s)

### lanterns: `amount`, `colors`, `area`, `size`, `speed`, `wind`, `seed`

    z = (i + c(0)) / n,  size = mix(size0, size1, z²),  fast = speed (0.6 + 0.8z),  h = bottom - top
    round = c(1) + t fast / h,  y = bottom - h frac(round)
    x = left + (0.06 + 0.88 chance(seed + 100, i, k)) (right - left)
        + (0.5 wind h (frac(round) - 0.5) + 0.007 (1 + z) sin(t (0.22 + 0.15 c(3)) + 6.28 c(4))) / 1.6
    strength = (0.88 + 0.08 sin(2.1t + 6.28 c(5)) + 0.04 sin(5.3t + 6.28 c(6))) (0.7 + 0.3z)
               * smooth((y - top) / 0.16) smooth((bottom - y) / 0.12)
    colour number floor(c(9) * colours)

The lantern and the light around it are drawn in `Lanterns.Lantern`.

### meteor: `colors[0]`, `area` (where it begins), `size`, `period`, `way`, `seed`
One at a time, for 1.1 seconds of each `period`. Here `c(k)` is `chance(seed, K, k)` with `K = floor(round) mod 9973`.

    round = t / period + 0.55,  since = period (frac(round) - 0.75)     only from 0 to 1.1
    p = since / 1.1,  gone = 1.6 mix(size0, size1, c(1)) (1 - (1 - p)^1.6)
    head = (mix(left, right, c(2)) + wx gone / 1.6, mix(top, bottom, c(3)) + wy gone)
    tail = size1 min(1, 0.25 + 1.6p) long, behind the head
    strength = 0.85 smooth(p / 0.2) smooth((1 - p) / 0.55)

## What Windows does to stay cheap

None of this is needed to look the same. Every picture stays under 3% of one core at 2560 by 1440.

- Flow is painted every 3 to 6 frames, whenever it has moved by about a pixel. Where it goes at half the speed or less (in squares of 64 pixels), only every second or fourth time of those: the steps are the same size there.
- What flows is worked out for 8 by 8 pixels at once, waves for 8 by 2.
- Mist and glow are looked at every 4 frames, but painted only when they have changed by three quarters of a step of one colour since the last time, each flat piece of 96 rows by itself, and only as wide as there is any of it.
- What flies slowly is painted every 2 or 3 frames. What is behind the wall beside a window isn't painted at all.
- Only the parts that change are painted.

## A video of their own

`WallFilm` is its path, `Wall` is `"own"`, and `WallMoves` has to be on. A still picture from it (the first in 3 seconds that isn't dark) becomes the ordinary wallpaper, so there is something good whenever it doesn't play. Choosing a picture of their own empties `WallFilm`.
