"""Makes the notch's own sounds, out of nothing but sums. python3 make.py"""
import math, os, struct, wave

RATE = 44100
HERE = os.path.dirname(os.path.abspath(__file__))

# How each one rings: the overtones as (times the note, how loud, how many times faster it fades), how it starts and how long it rings.
KINDS = {
    "soft": dict(over=[(1, 1, 1), (2, 0.18, 1.8), (3.98, 0.10, 5)], rise=0.006, ring=0.20, low=1),
    "glass": dict(over=[(1, 1, 1), (2.76, 0.22, 2.2), (5.4, 0.08, 4)], rise=0.003, ring=0.26, low=1.5),
    "drop": dict(over=[(1, 1, 1), (2, 0.08, 2)], rise=0.004, ring=0.085, low=0.9, slide=0.55),
    "chime": dict(over=[(1, 1, 1), (2, 0.14, 1.6), (3, 0.06, 2.5)], rise=0.004, ring=0.14, low=1),
}
# Which notes, and when: one comes in, one went well, one went wrong.
TUNES = {
    "": [(659.26, 0, 0.8), (987.77, 0.11, 1)],
    "-good": [(587.33, 0, 0.7), (739.99, 0.10, 0.85), (1174.66, 0.20, 1)],
    "-bad": [(493.88, 0, 1), (369.99, 0.16, 0.9)],
}
# The chime rings three notes, one after the other.
CHIME = [(659.26, 0, 0.8), (830.61, 0.09, 0.9), (987.77, 0.18, 1)]
OWN = {"chime": {"": CHIME, "-good": CHIME, "-bad": [(493.88, 0, 1), (369.99, 0.09, 0.9)]}}


def make(kind, tune):
    k = KINDS[kind]
    notes = OWN.get(kind, TUNES)[tune]
    last = max(at for _, at, _ in notes)
    n = int(RATE * (last + k["ring"] * 5 + 0.05))
    out = [0.0] * n
    for note, at, loud in notes:
        for times, part, faster in k["over"]:
            phase, first = 0.0, int(at * RATE)
            for i in range(first, n):
                t = (i - first) / RATE
                fade = math.exp(-t / k["ring"] * faster)
                if fade < 0.0004:
                    break
                # A drop slides up to its note.
                bend = 1 - k.get("slide", 0) * math.exp(-t / 0.022)
                phase += 2 * math.pi * note * k["low"] * times * bend / RATE
                out[i] += loud * part * fade * (1 - math.exp(-t / k["rise"])) * math.sin(phase)
    # A little of the room, so that it doesn't stop dead.
    for delay, part in ((0.031, 0.16), (0.053, 0.10), (0.079, 0.06)):
        d = int(delay * RATE)
        for i in range(n - 1, d, -1):
            out[i] += out[i - d] * part
    top = max(abs(x) for x in out)
    end = int(0.04 * RATE)
    frames = b"".join(struct.pack("<h", int(32767 * 0.36 * x / top * min(1, (n - i) / end))) for i, x in enumerate(out))
    with wave.open(os.path.join(HERE, kind + tune + ".wav"), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE); w.writeframes(frames)


for kind in KINDS:
    for tune in TUNES:
        make(kind, tune)
