"""Makes the game's own sound files, Assets/sounds/<group>/<name>.wav (short ones in several takes: <name>_1.wav ...). Needs numpy.

  python make_sounds.py                  the files that are missing
  python make_sounds.py fire stone_step  these again
  python make_sounds.py --all            all of them again (this overwrites recordings of your own that have the same names)

The game only plays the files; what each is, how loud and which files belong to it says Assets/sound_definitions.txt (SOUNDS.md). Here is how each is made: things that are struck ring in
many short notes at once (body), what crumbles is many tiny cracks (cracks), stones and shards are small bodies falling (rubble), wind and steam are noise.
"""
import os
import sys
import wave
import zlib
from concurrent.futures import ProcessPoolExecutor

import numpy as np

RATE = 48000
ASSETS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets")
R = np.random.default_rng(0)  # set anew for each file from its name: the same file comes out each time
ROUND = 0.0  # seconds of a sound that goes round (0: heard once)


# ------------------------------------------------------------------ the tools
def db(x): return 10 ** (x / 20)
def num(secs): return max(1, int(round(secs * RATE)))
def times(n): return np.arange(n) / RATE


def strongest(s):
    """The mean strength of the loudest twentieth of a second."""
    w = min(len(s), RATE // 20); c = np.concatenate([[0], np.cumsum(s * s)]); return float(np.sqrt(np.max(c[w:] - c[:-w]) / w))


def even(s): return s / max(1e-12, strongest(s))


def mix(*parts):
    """(dB, sound[, when it begins]): each first made as strong as the others. In a sound that goes round all are of its length."""
    n = num(ROUND) if ROUND else max(num(p[2] if len(p) > 2 else 0) + len(p[1]) for p in parts); o = np.zeros(n)
    for p in parts:
        s = even(p[1]) * db(p[0]); at = num(p[2]) if len(p) > 2 and p[2] > 0 else 0; m = min(len(s), n - at); o[at:at + m] += s[:m]
    return o


def band(x, low, high, steep=2):
    """What is between two notes (Hz). It goes round, as the Fourier transform does: noise filtered this way has no seam."""
    f = np.fft.rfftfreq(len(x), 1 / RATE); f[0] = 1e-3; return np.fft.irfft(np.fft.rfft(x) / np.sqrt(1 + (low / f) ** (2 * steep)) / np.sqrt(1 + (f / high) ** (2 * steep)), len(x))


def fold(x, k):
    """x played through a body that answers a tap with k. In a sound that goes round the end rings on into the beginning."""
    n = len(x) if ROUND else len(x) + len(k) - 1; m = len(x) if ROUND else 1 << int(np.ceil(np.log2(n)))
    if ROUND and len(k) > m: k = k[:m]
    return np.fft.irfft(np.fft.rfft(x, m) * np.fft.rfft(k, m), m)[:n]


def env(n, attack=.002, hold=0., fade=.2, at=0.):
    t = times(n) - at; return np.where(t < 0, 0, np.where(t < attack, t / max(attack, 1e-6), np.where(t < attack + hold, 1, np.exp(-6.9 * np.maximum(0, t - attack - hold) / fade))))


def slow(n, per, low=0., power=1.):
    """An uneven coming and going, from low to 1, some per seconds long."""
    f = np.fft.rfftfreq(n, 1 / RATE); s = np.fft.irfft(np.fft.rfft(R.normal(size=n)) * np.exp(-(f * per) ** 2) * (f > 0), n); s = (s - s.min()) / max(1e-12, np.ptp(s)); return low + (1 - low) * s ** power


def noise(low, high, secs=None, attack=.002, hold=0., fade=.2, at=0., swell=0., period=3., beat=0., depth=1.):
    n = num(ROUND) if ROUND else num(secs or at + attack + hold + fade); s = band(R.normal(size=n), low, high)
    if not ROUND: s *= env(n, attack, hold, fade, at)
    if swell: s *= slow(n, period, 1 - swell)
    if beat:
        b = max(1, round(beat * ROUND)) / ROUND if ROUND else beat; c = .5 + .5 * np.cos(2 * np.pi * b * times(n)); s *= 1 - depth * (1 - c * c)
    return s


def tone(pitch, to=None, attack=.002, hold=0., fade=.2, at=0., harmonics=1, beat=0., depth=1., swell=0., period=3.):
    n = num(ROUND) if ROUND else num(at + attack + hold + fade); t = times(n)
    if ROUND: ph = 2 * np.pi * max(1, round(pitch * ROUND)) / ROUND * t
    else: u = np.maximum(0, t - at); q = np.log((to or pitch) / pitch) / (attack + hold + fade); ph = 2 * np.pi * pitch * (u if abs(q) < 1e-9 else np.expm1(q * u) / q)
    s = sum(np.sin(h * ph + R.uniform(0, 6.283)) / h for h in range(1, harmonics + 1) if pitch * h < RATE * .45)
    if not ROUND: s = s * env(n, attack, hold, fade, at)
    if swell: s = s * slow(n, period, 1 - swell)
    if beat:
        b = max(1, round(beat * ROUND)) / ROUND if ROUND else beat; c = .5 + .5 * np.cos(2 * np.pi * b * t); s = s * (1 - depth * (1 - c * c))
    return s


def bell(pitch, fade, at=0.):
    """Metal that rings: a few clear notes that do not fit together."""
    n = num(ROUND) if ROUND else num(at + fade); t = times(n) - at; s = np.zeros(n)
    for m, o in enumerate((1, 2.32, 3.86, 5.71, 7.9, 10.4, 13.1)):
        f = pitch * o * R.uniform(.97, 1.03)
        if f < RATE * .45: s += np.sin(2 * np.pi * f * np.maximum(0, t) + R.uniform(0, 6.283)) * (m + 1) ** -.7 * R.uniform(.7, 1.3) * np.exp(-6.9 * np.maximum(0, t) / (fade / (1 + .6 * m))) * (t >= 0) * np.minimum(1, np.maximum(0, t) / .0008)
    return s


def tap(hard):
    """A blow: the harder what strikes, the shorter and the brighter (hard: Hz it reaches up to)."""
    n = num(min(.02, 4 / hard) + .001); t = times(n); w = 1.6 / hard; return np.where(t < w, np.sin(np.pi * np.minimum(1, t / w)) ** 2, 0) + .25 * R.normal(size=n) * np.exp(-t / w * 1.2)


def body(low, high, ring, notes=30, hard=3000, tilt=.5, damp=.6):
    """Something struck: many notes at once between low and high that die away in ring seconds (the lowest; higher ones sooner: damp). Short ones make a knock, not a note."""
    f = np.sort(low * (high / low) ** ((np.arange(notes) + R.uniform(0, 1, notes)) / notes)); r = ring * (low / f) ** damp * R.uniform(.6, 1.4, notes); n = num(ring * 1.6 + .01); t = times(n)
    a = (low / f) ** tilt * R.uniform(.3, 1, notes) * R.choice([-1, 1], notes); s = (a[:, None] * np.sin(2 * np.pi * f[:, None] * t) * np.exp(-6.9 * t / r[:, None])).sum(0)
    x = tap(hard); m = len(s) + len(x); return np.fft.irfft(np.fft.rfft(s, m) * np.fft.rfft(x, m), m)


def cracks(low, high, count, over=None, secs=None, q=1.3, spread=1.2, kinds=14):
    """Many tiny cracks (gravel, snow, splinters, sparks): each a click with hardly a pitch of its own, a few strong and most weak (spread). over: how thick they come in the course of it (an array)."""
    n = num(ROUND) if ROUND else len(over) if over is not None else num(secs); o = np.zeros(n + (0 if ROUND else num(.03))); many = R.poisson(count * (ROUND or 1)); p = None
    if over is not None: p = np.maximum(over, 0); p = p / p.sum()
    at = R.choice(n, many, p=p) if p is not None else R.integers(0, n, many); kind = R.integers(0, kinds, many); a = np.exp(R.normal(0, spread, many)); a = np.minimum(a, np.exp(2.2 * spread)) * R.choice([-1, 1], many)
    for k in range(kinds):
        x = np.zeros(n); np.add.at(x, at[kind == k], a[kind == k]); f = low * (high / low) ** ((k + R.uniform(0, 1)) / kinds); len_ = num(min(.03, 5 * q / f)); t = times(len_)
        c = (np.sin(2 * np.pi * f * t) + 1.4 * even(band(R.normal(size=num(.04)), f / 2, f * 1.6))[:len_]) * np.minimum(1, t * f * 3) * np.exp(-t * np.pi * f / q) * (300 / f) ** .15; y = fold(x, c); m = min(len(y), len(o)); o[:m] += y[:m]
    return o


def drops(low, high, count, grain, over=None, secs=None):
    """Drops and bubbles: these do have a pitch, and it rises a little."""
    n = num(ROUND) if ROUND else len(over) if over is not None else num(secs); o = np.zeros(n); p = None
    if over is not None: p = np.maximum(over, 0); p = p / p.sum()
    for at in (R.choice(n, max(1, round(count * (ROUND or 1))), p=p)):
        g = grain * R.uniform(.5, 1.5); t = times(num(g)); f = low * (high / low) ** R.uniform(0, 1); s = np.sin(2 * np.pi * f * t * (1 + .25 * t / g)) * np.exp(-5 * t / g) * np.minimum(1, t * 2500) * R.uniform(0, 1) ** 2
        if ROUND: o[(at + np.arange(len(t))) % n] += s
        else: m = min(len(t), n - at); o[at:at + m] += s[:m]
    return o


def rubble(piece, count, secs, first=.02, size=.35, slower=1.7):
    """Pieces that fall and lie still: piece(k) makes one, k its size (1: big, 0: small). Fewer and fainter as it goes on."""
    o = np.zeros(num(secs) + num(.6))
    for q in np.sort(R.uniform(0, 1, count)):
        k = R.uniform(0, 1) ** 1.5; s = piece(k); s = s / max(1e-12, np.sqrt((s * s).sum())) * (size + (1 - size) * k) * np.exp(-1.6 * q) * R.uniform(.4, 1); at = num(first + q ** slower * secs); m = min(len(s), len(o) - at); o[at:at + m] += s[:m]
    return o


def boot(heavy=1.):
    """The weight that comes down: more felt than heard."""
    n = num(.09); t = times(n); f = R.uniform(62, 80); return np.sin(2 * np.pi * f * (t + .012 * (1 - np.exp(-t / .012)))) * np.exp(-t / .016) * np.minimum(1, t / .003) * heavy + band(R.normal(size=n), 60, 260) * np.exp(-t / .012) * .5


def press(heel=.05, roll=.09, toe=.07, push=.6):
    """How hard a foot bears on the ground in the course of a step: the heel, then the ball of the foot pushing off."""
    n = num(heel + roll + toe + .06); t = times(n); h = np.exp(-((t - heel * .5) / (heel * .42)) ** 2); b = np.exp(-((t - heel - roll) / (toe * .55)) ** 2); return (h + push * b + .06 * (t < heel + roll + toe)) * R.uniform(.9, 1.1)


# ------------------------------------------------------------------ what things are made of
def stone(k=.5, hard=2600): return body(700 * 2.2 ** (.5 - k), 7500, .014 + .016 * k, 34, hard, .35, .5)
def plank(k=.5, hard=1700): return body(190 * 2 ** (.5 - k), 3600, .06 + .04 * k, 26, hard, .5, .7)
def sheet(k=.5, ring=.35, hard=3500): return body(190 * 2.2 ** (.5 - k), 7000, ring, 46, hard, .45, .55)
def shard(k=.5): return body(2300 * 2 ** (.5 - k) * R.uniform(.8, 1.3), 13000, .07 + .16 * k * R.uniform(.5, 1), 7, 14000, .3, .5)
def lump(k=.5): return body(95 * 2 ** (.5 - k), 900, .035, 14, 700, .8, .4)


def two(make, soft=-7, gap=None):
    """Heel and toe of a hard sole on hard ground."""
    return [(0, make(.7)), (soft + R.uniform(-2, 1), make(.3), gap or R.uniform(.085, .115))]


def step(m):
    w = press(roll=R.uniform(.075, .105), push=R.uniform(.45, .75)); n = len(w)
    if m == "stone": return mix(*two(lambda k: stone(k, 1900)), (-3, boot()), (-13, cracks(1800, 7000, 26, w)), (-17, band(R.normal(size=n), 900, 5000) * w))
    if m == "wood": return mix(*two(lambda k: plank(k, 1900), -7), (-9, boot()), (-19, cracks(900, 4000, 25, w)))
    if m == "metal": return mix(*two(lambda k: sheet(k, .16, 2400), -7), (-8, boot()), (-18, cracks(1500, 6000, 25, w)))
    if m == "soil": return mix((0, boot()), (-3, cracks(350, 2400, 120, w, spread=.9)), (-8, band(R.normal(size=n), 250, 1700) * w), (-15, band(R.normal(size=n), 2500, 7000) * w * slow(n, .02, 0, 2)))
    if m == "sand": return mix((-5, boot()), (0, cracks(800, 4200, 900, w, spread=.7, q=.9)), (-3, band(R.normal(size=n), 400, 2600) * w))
    if m == "snow": k = w * (.15 + slow(n, .012, 0, 1.5)); return mix((-7, boot()), (0, cracks(500, 3000, 420, k, spread=1., q=1.6)), (-7, band(R.normal(size=n), 400, 2200) * k))
    if m == "ice": return mix(*two(lambda k: body(1100, 9000, .02, 28, 3800, .3, .5), -8), (-6, boot()), (-10, cracks(2500, 9000, 22, w)))
    if m == "glass": return mix(*two(lambda k: body(800, 9000, .035, 18, 3200, .4, .5), -9), (-6, boot()))
    if m == "leaves": k = w * slow(n, .015, .05, 2); return mix((-11, boot()), (0, cracks(1500, 8000, 260, k, spread=1., q=.9)), (-5, band(R.normal(size=n), 1800, 8000) * k))
    return mix((0, boot()), (-4, lump(.6)), (-13, band(R.normal(size=n), 300, 1800) * w))  # cloth


def breaks(m):
    d = lambda secs, fade=.35: np.exp(-times(num(secs)) / (secs * fade))
    if m == "stone": return mix((0, stone(1, 5000)), (-2, cracks(900, 7000, 45, d(.05), spread=1.), 0), (-4, lump(.8)), (-2, rubble(lambda k: stone(k, 3500), 22, .32)), (-14, band(R.normal(size=num(.4)), 500, 4000) * d(.4)))
    if m == "wood": return mix((0, plank(.6, 4500)), (0, cracks(700, 6000, 26, d(.07, .5), spread=1.1, q=2)), (-3, plank(.2, 3500), R.uniform(.03, .05)), (-7, rubble(lambda k: body(420, 4200, .03, 12, 3500, .5, .6), 9, .24)))
    if m == "metal": return mix((0, sheet(.8, .5, 5000)), (-4, sheet(.3, .3, 6000), R.uniform(.05, .08)), (-4, lump(1)), (-8, cracks(1800, 8000, 20, d(.05))), (-10, rubble(lambda k: sheet(k * .3, .12, 6000), 5, .25, .06)))
    if m == "soil": k = d(.24, .3); return mix((0, lump(1)), (0, cracks(300, 2600, 230, k, spread=1.)), (-6, band(R.normal(size=len(k)), 200, 1500) * k), (-5, rubble(lambda q: lump(q), 10, .22)))
    if m == "sand": k = np.minimum(1, times(num(.36)) / .012) * d(.36, .33); return mix((-6, lump(1)), (0, cracks(700, 4500, 1600, k, spread=.7, q=.9)), (-3, band(R.normal(size=len(k)), 400, 3200) * k))
    if m == "snow": k = d(.24, .32) * (.2 + slow(num(.24), .014, 0, 1.5)); return mix((-3, lump(1)), (0, cracks(450, 3200, 500, k, spread=1., q=1.5)), (-6, band(R.normal(size=len(k)), 350, 2400) * k))
    if m == "ice": return mix((0, body(900, 10000, .035, 36, 7000, .25, .5)), (-2, cracks(1800, 11000, 60, d(.09), spread=1.1)), (-3, rubble(lambda k: body(1700 * 1.8 ** (.5 - k), 11000, .03 + .03 * k, 9, 9000, .3, .5), 18, .34)))
    if m == "glass": return mix((-1, body(1300, 12000, .05, 30, 12000, .2, .4)), (-2, cracks(2500, 13000, 80, d(.08), spread=1.)), (0, rubble(shard, 38, .55, .008, .25)))
    if m == "leaves": k = d(.24, .35) * slow(num(.24), .014, .1, 2); return mix((0, cracks(1300, 8500, 420, k, spread=1.1, q=1.)), (-4, band(R.normal(size=len(k)), 1500, 8000) * k), (-7, rubble(lambda q: body(900, 5000, .012, 8, 5000, .3, .5), 4, .1)))
    k = np.minimum(1, times(num(.2)) / .02) * d(.2, .3); return mix((0, lump(.7)), (-3, band(R.normal(size=len(k)), 400, 4500) * k * slow(len(k), .006, .2, 1)))  # cloth


def place(m):
    if m == "stone": return mix((0, stone(1, 2600)), (-1, lump(.9)), (-9, stone(.3, 3000), .035), (-13, cracks(1500, 7000, 16, press())))
    if m == "wood": return mix((0, plank(.8, 1900)), (-7, plank(.3, 2200), .04))
    if m == "metal": return mix((0, sheet(.8, .3, 2600)), (-2, lump(1)), (-9, sheet(.4, .18, 3000), .045))
    return mix((0, body(1100, 9000, .05, 20, 3500, .4, .5)), (-6, lump(.4)))  # glass


def hit(m):
    long = lambda secs, f=.3: np.exp(-times(num(secs)) / (secs * f)); thud = tone(82, 40, fade=.35)
    if m == "stone": return mix((0, thud), (-1, stone(1, 5000)), (-1, cracks(400, 5000, 160, long(.4), spread=1.1)), (-2, rubble(lambda k: stone(k, 3500), 45, .8)), (-7, noise(80, 900, fade=.5)))
    if m == "wood": return mix((0, thud), (0, plank(1, 4000)), (0, cracks(500, 5500, 70, long(.25), spread=1.2, q=2)), (-4, rubble(lambda k: plank(k * .6, 3000), 16, .5)))
    if m == "metal": return mix((0, sheet(1, 1.4, 3500)), (-3, body(75, 1500, 1., 20, 1200, .5, .5)), (-1, thud), (-8, noise(80, 1200, fade=.25)), (-9, sheet(.3, .5, 5000), .07))
    if m == "soil": return mix((0, thud), (-2, cracks(200, 1900, 420, long(.5), spread=1.)), (-4, noise(60, 700, fade=.35)), (-5, rubble(lump, 22, .6)))
    return mix((0, thud), (-2, cracks(700, 5500, 2600, long(.9), spread=.7, q=.9)), (-3, noise(60, 700, fade=.3)))  # sand


def crackle(roar, a_second, big):
    """A fire: the flames flutter low, gas hisses out of it now and then, wood cracks, one crack often setting off others."""
    n = num(ROUND); bursts = slow(n, .35, .02, 5) + .06; low = band(R.normal(size=n), 45, 340, 1) * slow(n, .11, .25, 1.3) * slow(n, .9, .45); puff = band(np.tanh(3 * even(band(R.normal(size=n), 18, 60))), 25, 220) * slow(n, .25, .1, 2)
    hiss = band(R.normal(size=n), 900, 6000, 1) * slow(n, .22, .03, 4)
    sparks = cracks(800, 5000, a_second, bursts, spread=1., q=1.3); pops = cracks(260, 1200, big, bursts, spread=.8, q=2.); return mix((roar, low), (roar - 4, puff), (roar - 11, hiss), (0, np.tanh(sparks / np.abs(sparks).max() * 4)), (-3, np.tanh(pops / np.abs(pops).max() * 3)))


def rattle(low, high, a_second, grain=None): return cracks(low, high, a_second, q=1.6, spread=.9)


# ------------------------------------------------------------------ every sound: name -> (seconds it goes round in or 0, how it is made)
N, T, B = noise, tone, bell
SOUNDS = {}
MATERIALS = "stone wood metal soil sand snow ice glass leaves cloth".split()
for _m in MATERIALS: SOUNDS[_m + "_step"] = (0, lambda m=_m: step(m)); SOUNDS[_m + "_break"] = (0, lambda m=_m: breaks(m))
for _m in "stone wood metal glass".split(): SOUNDS[_m + "_place"] = (0, lambda m=_m: place(m))
for _m in "stone wood metal soil sand".split(): SOUNDS[_m + "_hit"] = (0, lambda m=_m: hit(m))


def fall(secs, f=.35): return np.exp(-times(num(secs)) / (secs * f))


SOUNDS.update({
    # doors and things in the hand
    "door_open": (0, lambda: mix((0, plank(.4, 2200)), (-6, body(900, 5000, .04, 14, 6000, .3, .5)), (-9, band(T(290, 420, .05, .12, .16, harmonics=9) * slow(num(.33), .012, .2, 1), 500, 3500), .05))),
    "door_close": (0, lambda: mix((0, plank(1, 1700)), (-3, lump(1)), (-7, body(1100, 6000, .04, 14, 6000, .3, .5), .035))),
    "hatch_open": (0, lambda: mix((0, sheet(.4, .16, 5000)), (-4, sheet(.2, .12, 5000), .07), (-6, N(2500, 9000, at=.1, attack=.02, hold=.08, fade=.35)), (-8, T(85, 120, .1, .5, .3, at=.16, harmonics=8)))),
    "hatch_close": (0, lambda: mix((0, sheet(1, .45, 2600)), (0, lump(1)), (-4, sheet(.2, .12, 5000), .17), (-3, sheet(.25, .14, 5000), .27))),
    "chest_open": (0, lambda: mix((0, plank(.3, 1800)), (-7, band(T(230, 340, .03, .08, .14, harmonics=9) * slow(num(.25), .012, .2, 1), 400, 3000), .02))),
    "switch": (0, lambda: mix((0, body(1500, 9000, .012, 16, 9000, .2, .4)), (-5, body(900, 6000, .012, 14, 6000, .3, .4), .045))),
    "pick_up": (0, lambda: mix((0, T(520, 880, fade=.07)), (-9, N(800, 3000, fade=.03)))),
    "bow": (0, lambda: mix((0, T(190, 140, fade=.16, harmonics=4)), (-4, N(900, 6000, attack=.01, fade=.14)))),
    "splash": (0, lambda: mix((0, N(250, 3500, attack=.015, hold=.05, fade=.5)), (-3, drops(600, 3000, 60, .03, fall(.9)), .06), (-3, T(130, 60, fade=.15)))),
    "swim": (0, lambda: mix((0, N(250, 1500, attack=.12, hold=.05, fade=.35)), (-5, drops(400, 1800, 16, .035, fall(.45, .6)), .1))),
    "put_out": (0, lambda: mix((0, N(2200, 10000, attack=.01, hold=.1, fade=.9)), (-9, N(600, 2500, fade=.4)), (-8, cracks(1500, 7000, 40, fall(.6)), .05))),
    # ships
    "rocket": (6, lambda: mix((0, N(28, 160, swell=.25, period=.7)), (-3, N(130, 700, swell=.3, period=.4)), (-10, N(700, 3800, swell=.35, period=.3)), (-7, rattle(180, 1600, 90)))),
    "jet": (5, lambda: mix((0, N(150, 1300, swell=.15, period=1.1)), (-6, N(1300, 7000)), (-15, T(2350, harmonics=2)), (-18, T(3130)), (-4, N(40, 200)))),
    "thruster": (3, lambda: mix((0, N(900, 7500)), (-5, N(200, 900)), (-19, T(1330)))),
    "ion": (4, lambda: mix((0, T(172, harmonics=5)), (-12, T(1290)), (-18, N(2000, 8000)))),
    "rotor": (4, lambda: mix((0, N(35, 420, beat=11, depth=.92)), (-9, N(400, 2600, beat=11, depth=.8)), (-12, N(200, 1500)))),
    "propeller": (3, lambda: mix((0, T(82, harmonics=14)), (-5, N(150, 1800, beat=82, depth=.6)))),
    "ship_screw": (4, lambda: mix((0, N(30, 220, beat=5, depth=.55)), (-8, N(200, 900, beat=5, depth=.4)), (-10, drops(250, 1100, 25, .04)))),
    "wheels": (4, lambda: mix((0, N(60, 420, swell=.2, period=.8)), (-7, N(400, 2400, swell=.2, period=.5)), (-9, rattle(500, 4000, 40)))),
    "rails": (3, lambda: mix((0, N(50, 500)), (0, B(330, .25, .05)), (0, B(350, .25, .32)), (0, B(330, .25, 1.55)), (0, B(350, .25, 1.82)), (-14, N(1200, 5000, swell=.6, period=1.4)))),
    "skid": (3, lambda: mix((0, T(880, harmonics=5, beat=31, depth=.35)), (-4, T(1107, harmonics=3, beat=23, depth=.4)), (-5, N(700, 4000)))),
    "rush": (7, lambda: mix((0, N(90, 700, swell=.35, period=1.7)), (-7, N(600, 3200, swell=.45, period=1.1)), (-2, N(30, 110, swell=.4, period=.9)))),
    "sonic_boom": (0, lambda: mix((0, T(52, 26, fade=.5)), (0, N(40, 900, fade=.14)), (0, N(40, 900, at=.13, fade=.2)), (-9, N(30, 200, at=.15, fade=1.6)))),
    "decouple": (0, lambda: mix((0, N(200, 6000, fade=.05)), (-2, sheet(1, .6, 5000)), (0, T(80, 45, fade=.25)), (-10, N(1500, 8000, at=.03, fade=.5)))),
    "dock": (0, lambda: mix((0, sheet(1, .9, 2200)), (-1, T(70, 48, fade=.35)), (-2, lump(1)), (-4, sheet(.3, .25, 4500), .32), (-3, sheet(.35, .3, 4500), .44))),
    "undock": (0, lambda: mix((0, sheet(.4, .25, 4500)), (-1, sheet(.9, .6, 2600), .09), (-6, N(2000, 9000, at=.1, attack=.02, hold=.1, fade=.7)), (-3, T(75, at=.09, fade=.25)))),
    "leg": (0, lambda: mix((0, T(105, 150, .1, .6, .15, harmonics=9)), (-9, N(600, 3000, attack=.05, hold=.6, fade=.2)), (2, sheet(.7, .35, 3000), .85), (1, lump(1), .85))),
    "chute_open": (0, lambda: mix((-4, N(400, 5000, attack=.05, hold=.25, fade=.2) * slow(num(.5), .02, .3, 1)), (2, T(75, 38, at=.45, fade=.4)), (2, N(80, 1600, at=.45, fade=.35)), (-7, N(200, 1500, at=.6, beat=9, depth=.8, hold=.5, fade=.8)))),
    "chute_tear": (0, lambda: mix((0, N(900, 8000, attack=.01, hold=.12, fade=.25)), (2, cracks(900, 7000, 130, fall(.5, .5), spread=.8)))),
    # the world
    "explosion": (0, lambda: mix((0, T(78, 24, fade=1.1)), (0, N(30, 700, fade=1.3)), (-1, N(500, 7000, fade=.12)), (-8, N(25, 180, at=.1, attack=.2, fade=3.2)), (-9, rubble(lambda k: lump(k) if k > .4 else stone(k, 2500), 60, 2., .15)))),
    "thunder": (0, lambda: mix((0, N(28, 260, attack=.05, hold=.4, fade=3.5)), (-2, N(25, 170, at=.9, attack=.5, hold=.3, fade=4.2)), (-5, N(30, 300, at=2.3, attack=.3, hold=.2, fade=4)), (-9, N(200, 1400, attack=.02, fade=1.4)), (-9, N(28, 150, at=4, attack=.6, fade=4.5)))),
    "thunder_crack": (0, lambda: mix((0, N(400, 11000, fade=.09)), (1, cracks(700, 9000, 140, fall(.55, .4), spread=1.2)), (0, N(60, 1200, at=.04, fade=.8)))),
    "wind": (13, lambda: mix((0, N(90, 420, swell=.55, period=3.7)), (-5, N(350, 900, swell=.8, period=2.6)), (-13, N(800, 2200, swell=.85, period=1.9)), (-26, T(415, swell=.95, period=4.3)))),
    "rain": (5, lambda: mix((0, N(1200, 9000, swell=.12, period=2.5)), (-3, cracks(1500, 8000, 700, spread=.9, q=1.8)), (-12, N(250, 1200)))),
    "rain_roof": (5, lambda: mix((0, cracks(350, 2600, 330, spread=.9, q=2.5)), (-7, N(300, 2500, swell=.15, period=2.2)))),
    "sand_blowing": (7, lambda: mix((0, N(2500, 9500, swell=.5, period=1.7)), (-9, N(900, 2600, swell=.6, period=2.4)))),
    "sea": (20, lambda: mix((0, N(120, 900, swell=.8, period=6.5)), (-7, N(700, 5000, swell=.95, period=6.5)), (-3, N(60, 250, swell=.6, period=9)))),
    "underwater": (8, lambda: mix((0, N(35, 190, swell=.45, period=3.1)), (-9, drops(220, 900, 4, .09)))),
    "fire": (11, lambda: crackle(-2, 24, 4)),
    "hiss": (4, lambda: mix((0, N(1800, 11000)), (-9, N(500, 2000)))),
    "geyser": (5, lambda: mix((0, N(150, 1500, swell=.3, period=.9)), (-5, N(1500, 8000, swell=.35, period=.6)), (-3, N(35, 160)))),
    "fuse": (3, lambda: mix((0, N(2500, 10000, swell=.5, period=.08)), (-2, cracks(2000, 9000, 120, spread=1.)))),
    # machines at work
    "hum": (2, lambda: mix((0, T(100, harmonics=8)), (-9, T(300)))),
    "generator": (3, lambda: mix((0, T(50, harmonics=16)), (-5, N(120, 900)), (-15, T(427)))),
    "combustion": (4, lambda: mix((0, N(40, 300, beat=13, depth=.8)), (-3, T(26, harmonics=22)), (-10, N(300, 2000, beat=13, depth=.5)))),
    "steam": (4, lambda: mix((0, N(700, 6000)), (-13, T(1510, harmonics=2)), (-7, T(100, harmonics=7)))),
    "pump": (4, lambda: mix((0, T(47, harmonics=10, beat=3, depth=.3)), (-4, N(150, 1100, beat=3, depth=.65)), (-13, N(1000, 3000, beat=3, depth=.7)))),
    "compressor": (4, lambda: mix((0, N(60, 500, beat=7, depth=.85)), (-3, T(58, harmonics=12)), (-10, N(800, 4000, beat=7, depth=.8)))),
    "fan": (4, lambda: mix((0, N(180, 1400)), (-9, T(148, harmonics=4)), (-11, N(1400, 5000)))),
    "furnace": (8, lambda: crackle(3, 9, 3)),
    "grinder": (5, lambda: mix((0, cracks(180, 3000, 130, spread=1., q=2)), (-2, N(70, 500, beat=5, depth=.6)), (-6, T(48, harmonics=9)))),
    "drill": (4, lambda: mix((0, N(90, 900, beat=17, depth=.7)), (-4, cracks(400, 4500, 120, spread=.9)), (-5, T(71, harmonics=12)))),
    "saw": (3, lambda: mix((0, T(212, harmonics=18)), (-4, N(1500, 7500, swell=.3, period=.7)), (-9, N(150, 700)))),
    "workshop": (4, lambda: mix((-6, T(100, harmonics=5)), *((l, sheet(k, .16, 5000), a) for a, k, l in ((.4, .3, 0), (1.3, .1, -2), (2.45, .4, 0), (2.7, .05, -4), (3.6, .3, -1))), (-16, N(900, 5000)))),
    "bubbles": (5, lambda: mix((0, drops(260, 1500, 34, .035)), (-11, T(100, harmonics=5)))),
    "spray": (4, lambda: mix((0, N(2000, 9000, beat=2, depth=.35)), (-6, cracks(1500, 7000, 200, spread=.8)))),
    # the screen
    "click": (0, lambda: mix((0, body(1400, 7000, .012, 12, 6000, .4, .4)), (-8, T(1150, 900, fade=.025)))),
})


def make(name, take):
    """One take of a sound, as the game wants it: -1 to 1."""
    global R, ROUND
    ROUND, how = SOUNDS[name]; R = np.random.default_rng([zlib.crc32(name.encode()), take]); s = np.asarray(how(), float)
    if not ROUND:
        s = band(np.pad(s, (0, num(.4))), 22, 21000, 1)[:len(s) + num(.02)]; top = np.abs(s).max(); last = np.nonzero(np.abs(s) > top * .0008)[0][-1] + 1; s = s[:last]; e = min(len(s) // 4, num(.01)); s[-e:] *= np.linspace(1, 0, e); s[:24] *= np.linspace(0, 1, 24)
    s = even(s) * .126; top = np.abs(s).max(); return s * min(1, .95 / top)


def takes(name): return 1 if SOUNDS[name][0] else 2 if name in ("thunder", "explosion") else 6 if name.endswith("_step") else 4


def write(job):
    name, take, path = job; s = make(name, take); rate = RATE
    f = np.abs(np.fft.rfft(s)) ** 2; top = np.searchsorted(np.cumsum(f), f.sum() * .9985) / len(f) * RATE / 2
    if len(s) > RATE: less = 2 if top < 10500 else 1.5 if top < 15500 else 1  # (long ones without high notes: fewer samples hold it all)
    else: less = 1
    if less > 1: n = int(len(s) / less / 2) * 2; s = np.fft.irfft(np.fft.rfft(s[:int(n * less)])[:n // 2 + 1], n) / less; rate = int(rate / less)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(rate); w.writeframes((np.clip(s, -1, 1) * 32767).round().astype("<i2").tobytes())
    return os.path.getsize(path)


def files(name, group): return [f"sounds/{group}/{name}.wav"] if takes(name) == 1 else [f"sounds/{group}/{name}_{k + 1}.wav" for k in range(takes(name))]


def main(args):
    import json
    with open(os.path.join(ASSETS, "sound_definitions.txt"), encoding="utf-8") as f: defs = json.load(f)["sounds"]
    group = {d["id_name"]: d["group"] for d in defs}; names = [a for a in args if not a.startswith("-")]; strange = [n for n in names if n not in SOUNDS]
    if strange: raise SystemExit(f"no such sound: {', '.join(strange)}")
    jobs = [(n, k, os.path.normpath(os.path.join(ASSETS, p))) for n in SOUNDS if n in group and (not names or n in names) for k, p in enumerate(files(n, group[n]))]
    if not names and "--all" not in args: jobs = [j for j in jobs if not os.path.exists(j[2])]
    with ProcessPoolExecutor(max(1, (os.cpu_count() or 2) // 2)) as pool: size = sum(pool.map(write, jobs))
    print(f"{len(jobs)} files made, {size / 1e6:.1f} MB")


if __name__ == "__main__": main(sys.argv[1:])
