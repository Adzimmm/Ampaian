"""Builds Ampaian's sounds with physical modelling (stdlib only).

Each sound is made the way the real thing makes noise: an impulse strikes a set of
damped resonances (metal blades, wood, paper fibres), then a short room reflection.

Usage: python make_sounds.py <project dir>  ->  Assets/sounds/{capture,lift,toss,peg}.wav
  capture: mirrorless camera shutter - front curtain, rear curtain, quick reset
  lift:    a photo card slid off the line (paper)
  toss:    a card crumpled and dropped in a bin
  peg:     a wooden clothes peg clipping back onto the cord
"""
import math
import os
import random
import struct
import sys
import wave

RATE = 48000
rng = random.Random(42)


def buf(sec):
    return [0.0] * int(RATE * sec)


def add(dst, src, at=0.0, gain=1.0):
    s = int(at * RATE)
    if len(dst) < s + len(src):
        dst.extend([0.0] * (s + len(src) - len(dst)))
    for i, v in enumerate(src):
        dst[s + i] += v * gain


class Biquad:
    """RBJ cookbook filter."""

    def __init__(self, kind, f, q=0.707):
        w = 2 * math.pi * f / RATE
        a = math.sin(w) / (2 * q)
        c = math.cos(w)
        if kind == "lp":
            b0, b1, b2 = (1 - c) / 2, 1 - c, (1 - c) / 2
        elif kind == "hp":
            b0, b1, b2 = (1 + c) / 2, -(1 + c), (1 + c) / 2
        else:  # band-pass, constant peak gain
            b0, b1, b2 = a, 0.0, -a
        a0, a1, a2 = 1 + a, -2 * c, 1 - a
        self.b = (b0 / a0, b1 / a0, b2 / a0)
        self.a = (a1 / a0, a2 / a0)
        self.x1 = self.x2 = self.y1 = self.y2 = 0.0

    def run(self, xs):
        b0, b1, b2 = self.b
        a1, a2 = self.a
        out = []
        for x in xs:
            y = b0 * x + b1 * self.x1 + b2 * self.x2 - a1 * self.y1 - a2 * self.y2
            self.x2, self.x1, self.y2, self.y1 = self.x1, x, self.y1, y
            out.append(y)
        return out


def filt(xs, *stages):
    for kind, f, q in stages:
        xs = Biquad(kind, f, q).run(xs)
    return xs


def noise(sec):
    return [rng.uniform(-1, 1) for _ in range(int(RATE * sec))]


def env_exp(xs, tau, attack=0.0005):
    out = []
    for i, x in enumerate(xs):
        t = i / RATE
        out.append(x * min(1.0, t / attack) * math.exp(-t / tau))
    return out


def modes(freq_range, count, decay_range, length, amp=1.0, spread=1.0):
    """Impulse-struck bank of damped sinusoids: how a thin metal or wooden part rings."""
    out = [0.0] * int(RATE * length)
    for _ in range(count):
        f = math.exp(rng.uniform(math.log(freq_range[0]), math.log(freq_range[1])))
        d = rng.uniform(*decay_range)
        a = rng.uniform(0.3, 1.0) * amp / math.sqrt(count) * spread
        ph = rng.uniform(0, 2 * math.pi)
        w = 2 * math.pi * f / RATE
        for i in range(len(out)):
            t = i / RATE
            e = math.exp(-t / d)
            if e < 1e-4:
                break
            out[i] += a * e * math.sin(w * i + ph)
    return out


def room(xs, taps=((0.0061, 0.22), (0.0113, 0.15), (0.0187, 0.10), (0.0293, 0.06), (0.041, 0.035))):
    """A few early reflections, darkened: a small desk-side room, not a dry synth."""
    dark = filt(xs, ("lp", 3500, 0.7))
    out = list(xs) + [0.0] * int(RATE * 0.06)
    for delay, g in taps:
        d = int(delay * RATE)
        for i, v in enumerate(dark):
            out[i + d] += v * g
    return out


def write(path, xs, peak=0.89):
    xs = filt(xs, ("hp", 60, 0.7))
    m = max(1e-9, max(abs(v) for v in xs))
    g = peak / m
    fade = int(RATE * 0.006)
    for i in range(fade):
        xs[-1 - i] *= i / fade
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1.0, min(1.0, v * g)) * 32767)) for v in xs))


# ---------------------------------------------------------------- sounds

def shutter_blade(amp, bright=1.0):
    """One curtain hitting its stop: metallic tick + body thump + a little friction."""
    s = buf(0.06)
    add(s, modes((2200 * bright, 9000 * bright), 18, (0.0012, 0.0045), 0.04, amp))       # thin blades
    add(s, modes((700, 1800), 6, (0.003, 0.008), 0.05, amp * 0.55))                      # shutter frame
    thump = env_exp([math.sin(2 * math.pi * 165 * i / RATE) for i in range(int(RATE * 0.05))], 0.011)
    add(s, thump, 0, amp * 0.55)                                                         # camera body
    tick = env_exp(filt(noise(0.01), ("bp", 6000, 0.8)), 0.0007)
    add(s, tick, 0, amp * 0.9)                                                           # contact
    return s


def capture():
    s = buf(0.28)
    # Pre-roll: electronic first curtain opens with a faint brush.
    pre = env_exp(filt(noise(0.02), ("bp", 3200, 1.2)), 0.004, attack=0.003)
    add(s, pre, 0.0, 0.12)
    add(s, shutter_blade(1.0, 1.0), 0.006)            # "ka-"  front curtain
    add(s, shutter_blade(0.92, 1.08), 0.052)          # "-chak" rear curtain
    # Curtain reset (charge), quieter and duller.
    add(s, shutter_blade(0.34, 0.8), 0.118)
    whirr = filt(noise(0.05), ("bp", 2400, 2.5))
    whirr = [v * math.sin(math.pi * i / len(whirr)) for i, v in enumerate(whirr)]
    add(s, whirr, 0.09, 0.05)
    return room(s)


def paper_grains(length, count, band, amp, shape):
    """Paper is lots of tiny fibre snaps: sparse, short, band-limited crackles."""
    out = buf(length)
    for _ in range(count):
        t = rng.random()
        w = shape(t)
        if w <= 0:
            continue
        g = env_exp(filt(noise(0.006), ("bp", rng.uniform(*band), 1.1)), rng.uniform(0.0004, 0.0016))
        add(out, g, t * length * 0.95, amp * w * rng.uniform(0.4, 1.0))
    return out


def lift():
    s = buf(0.2)
    # Card slides out of the peg: soft papery swish rising then fading.
    sw = filt(noise(0.14), ("bp", 3800, 0.6), ("lp", 7000, 0.7))
    sw = [v * (math.sin(math.pi * i / len(sw)) ** 2) for i, v in enumerate(sw)]
    add(s, sw, 0.0, 0.35)
    add(s, paper_grains(0.12, 26, (2500, 7000), 0.5, lambda t: math.sin(math.pi * t)), 0.005)
    # The peg lets go: small woody tick.
    add(s, modes((1100, 2600), 5, (0.004, 0.012), 0.04, 0.45), 0.0)
    return room(s)


def toss():
    s = buf(0.36)
    # Crumple: dense crackle, louder in the middle.
    add(s, paper_grains(0.2, 120, (1800, 6500), 0.7, lambda t: math.sin(math.pi * min(1, t * 1.2)) ** 0.8), 0.0)
    body = filt(noise(0.2), ("bp", 1500, 0.7))
    body = [v * math.sin(math.pi * i / len(body)) ** 1.5 for i, v in enumerate(body)]
    add(s, body, 0.0, 0.12)
    # Lands in a bin: muffled thud.
    thud = env_exp([math.sin(2 * math.pi * 95 * i / RATE) for i in range(int(RATE * 0.1))], 0.025)
    add(s, filt(thud, ("lp", 400, 0.7)), 0.23, 0.6)
    add(s, modes((300, 900), 5, (0.006, 0.02), 0.06, 0.25), 0.23)
    return room(s)


def peg():
    s = buf(0.16)
    # Spring-loaded wooden peg: jaws open (light), then snap shut on the cord (firm).
    add(s, modes((900, 2800), 9, (0.004, 0.014), 0.05, 0.45), 0.0)
    add(s, modes((700, 2400), 10, (0.006, 0.02), 0.07, 1.0), 0.034)
    knock = env_exp([math.sin(2 * math.pi * 230 * i / RATE) for i in range(int(RATE * 0.04))], 0.008)
    add(s, knock, 0.034, 0.35)
    return room(s)


def main():
    out_dir = os.path.join(sys.argv[1] if len(sys.argv) > 1 else ".", "Assets", "sounds")
    os.makedirs(out_dir, exist_ok=True)
    for old in ("hang.wav",):
        p = os.path.join(out_dir, old)
        if os.path.exists(p):
            os.remove(p)
    write(os.path.join(out_dir, "capture.wav"), capture())
    write(os.path.join(out_dir, "lift.wav"), lift(), peak=0.6)
    write(os.path.join(out_dir, "toss.wav"), toss(), peak=0.7)
    write(os.path.join(out_dir, "peg.wav"), peg(), peak=0.7)
    print("sounds written")


if __name__ == "__main__":
    main()
