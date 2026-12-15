#!/usr/bin/env python3
"""Builds the Hollow House runtime cue set (deterministic, offline).

Everything under Resources/Horror/Audio/{Monsters,Steps,Ambience,Cues} comes from this script:
  * original synthesis (numpy/scipy, fixed seeds) for monster voices, ghost steps, room tone, bells, buzz;
  * edits of CC0 recordings already credited in Audio-Credits.md (Kenney "Impact Sounds" steps already in the
    repo, Kenney "50 RPG sound effects" from OpenGameArt, "wind1" by Luke.RUSTLTD, "Mech stomp step").
Every output is mono, 22.05 kHz, OGG Vorbis q4, true peak <= -1 dBTP (4x oversampled estimate).
It also replaces Audio/chase-drone.wav in place with a 24 s seamless loop (same path, same GUID).

usage: python3 Art/Audio/build_hollow_audio.py <repo-root> <kenney-rpg-OGG-dir>
"""
import os, subprocess, sys, tempfile, uuid
import numpy as np
from scipy import signal
from scipy.io import wavfile

SR = 22050
ROOT = sys.argv[1] if len(sys.argv) > 1 else "."
RPG = sys.argv[2] if len(sys.argv) > 2 else None
OUT = os.path.join(ROOT, "Assets/SneakHouse/Resources/Horror/Audio")
AUD = os.path.join(ROOT, "Assets/SneakHouse/Audio")
TMP = tempfile.mkdtemp(prefix="hh-audio-")
rng = np.random.default_rng(0x4A11)

# ---------------------------------------------------------------- helpers
def t(sec): return np.arange(int(sec * SR)) / SR
def noise(sec): return rng.standard_normal(int(sec * SR))
def sos(kind, f, order=4):
    return signal.butter(order, f, btype=kind, fs=SR, output="sos")
def filt(x, kind, f, order=4): return signal.sosfilt(sos(kind, f, order), x)
def env(n, a, d, curve=3.0):
    """attack/decay envelope over n samples; a,d in seconds."""
    e = np.ones(n)
    na, nd = max(1, int(a * SR)), max(1, int(d * SR))
    e[:na] = np.linspace(0, 1, na) ** 1.5
    if nd < n: e[-nd:] *= np.linspace(1, 0, nd) ** curve
    return e
def expdecay(n, tau): return np.exp(-np.arange(n) / (tau * SR))
def pad(x, sec): return np.concatenate([x, np.zeros(int(sec * SR))])
def mix(*parts):
    n = max(len(p) for p in parts)
    out = np.zeros(n)
    for p in parts: out[:len(p)] += p
    return out
def at(x, sec, total):
    out = np.zeros(int(total * SR)); s = int(sec * SR)
    out[s:s + len(x)] += x[:max(0, len(out) - s)]
    return out
def glottal(f0, sec, jitter=.02, sub=0.0):
    """pulse train with jitter; f0 may be an array (Hz per sample)."""
    n = int(sec * SR)
    f = np.broadcast_to(np.asarray(f0, float), (n,)).copy()
    f *= 1 + jitter * filt(rng.standard_normal(n), "lowpass", 30, 2) * 8
    ph = np.cumsum(f / SR)
    saw = 2 * (ph % 1) - 1
    pulse = np.sign(saw) * np.abs(saw) ** 3
    if sub: pulse += sub * np.sign(np.sin(np.pi * ph))
    return pulse
def formants(x, centres, q=6.0, gains=None):
    out = np.zeros_like(x)
    for i, c in enumerate(centres):
        b, a = signal.iirpeak(c, q, fs=SR)
        out += signal.lfilter(b, a, x) * (gains[i] if gains else 1)
    return out
def bell(f, sec, partials=((.5, .6, 2.2), (1, 1, 1.6), (1.19, .55, 1.1), (1.5, .4, .9), (2.0, .35, .7), (2.76, .25, .45), (3.4, .15, .3))):
    n = int(sec * SR); out = np.zeros(n); tt = np.arange(n) / SR
    for ratio, amp, tau in partials:
        out += amp * np.sin(2 * np.pi * f * ratio * tt + rng.uniform(0, 6)) * np.exp(-tt / tau)
    strike = filt(noise(.03), "bandpass", [1500, 6000]) * env(int(.03 * SR), .001, .028)
    out[:len(strike)] += strike * .4
    return out
def thump(f0=90, sec=.35, drop=.5, click=.3, tau=.07):
    tt = t(sec); f = f0 * (1 - drop * (1 - np.exp(-tt / .04)))
    body = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-tt / tau)
    tick = filt(noise(sec), "bandpass", [700, 3500]) * np.exp(-tt / .006) * click
    return body + tick
def oversampled_peak(x): return np.max(np.abs(signal.resample_poly(x, 4, 1))) + 1e-12
def normalise(x, peak_db=-1.0, fade=.004):
    x = x - np.mean(x)
    f = int(fade * SR)
    if f > 0: x[:f] *= np.linspace(0, 1, f); x[-f:] *= np.linspace(1, 0, f)
    return x * (10 ** (peak_db / 20) / oversampled_peak(x))
def load(path, sr=SR):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-ac", "1", "-ar", str(sr), "-f", "f32le", "-"],
                         capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.float32).astype(float)
def trim(x, thresh_db=-50):
    idx = np.where(np.abs(x) > 10 ** (thresh_db / 20) * np.max(np.abs(x)))[0]
    return x[max(0, idx[0] - 40): idx[-1] + 200] if len(idx) else x
def pitch(x, ratio):
    """resample-based pitch shift (changes duration too, like a tape)."""
    up, down = 100, int(round(100 * ratio))
    return signal.resample_poly(x, up, down)

def true_peak(path):
    err = subprocess.run(["ffmpeg", "-nostats", "-hide_banner", "-i", path, "-af", "apad=whole_dur=1.2,ebur128=peak=true",
                          "-f", "null", "-"], capture_output=True, text=True).stderr
    tail = err[err.rfind("True peak:"):]
    import re
    return float(re.search(r"Peak:\s*(-?[\d.]+|-inf)", tail).group(1).replace("-inf", "-200"))

def meta_for(path):
    m = path + ".meta"
    if not os.path.exists(m):
        with open(m, "w") as fh: fh.write("fileFormatVersion: 2\nguid: " + uuid.uuid4().hex)

def write_ogg(rel, x, loop=False):
    dst = os.path.join(OUT, rel + ".ogg")
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    wav = os.path.join(TMP, "x.wav")
    for _ in range(4):  # Vorbis overshoots on noisy material: re-encode quieter until the file is <= -1 dBTP
        wavfile.write(wav, SR, (np.clip(x, -1, 1) * 32767).astype(np.int16))
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", wav, "-map_metadata", "-1", "-c:a", "libvorbis", "-q:a", "4", dst], check=True)
        tp = true_peak(dst)
        if tp <= -1.0: break
        x = x * 10 ** ((-1.15 - tp) / 20)
    meta_for(dst)
    d = os.path.dirname(dst)
    if not os.path.exists(d + ".meta"):  # folder metas follow the repo's existing folder format
        with open(d + ".meta", "w") as fh:
            fh.write("fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n"
                     "  userData: \n  assetBundleName: \n  assetBundleVariant: \n" % uuid.uuid4().hex)

def seamless(x, xfade):
    """crossfade the tail into the head so the loop point is continuous."""
    n = int(xfade * SR); head, body, tail = x[:n], x[n:-n], x[-n:]
    w = np.linspace(0, 1, n)
    return np.concatenate([tail * (1 - w) + head * w, body]) if len(body) else x

# ---------------------------------------------------------------- monster voices (original synthesis)
def growl(f0a, f0b, sec, vowel, rough=.5, breath=.25, sub=.4):
    f = np.linspace(f0a, f0b, int(sec * SR))
    v = formants(glottal(f, sec, jitter=.03 * rough, sub=sub), vowel, q=5)
    v *= 1 + rough * filt(noise(sec), "lowpass", 35, 2) * 4
    b = filt(noise(sec), "bandpass", [vowel[0] * .8, vowel[-1] * 1.6]) * breath
    return (v / (np.max(np.abs(v)) + 1e-9) + b)
def snort(sec=.28, lo=400, hi=2600):
    x = filt(noise(sec), "bandpass", [lo, hi]); return x * env(len(x), .008, sec * .8, 2)
def clicks(count, sec, f=(2600, 5200), spread=1.0, accel=0.0):
    out = np.zeros(int(sec * SR)); pos = 0.02
    for i in range(count):
        c = filt(noise(.012), "bandpass", [f[0], f[1]]) * expdecay(int(.012 * SR), .0025)
        s = int(pos * SR); out[s:s + len(c)] += c[:max(0, len(out) - s)] * rng.uniform(.6, 1)
        gap = (sec - .06) / count * spread * rng.uniform(.6, 1.4) * (1 - accel * i / count)
        pos += max(.012, gap)
        if pos > sec - .02: break
    return out
def hiss(sec, lo=2500, hi=8000, rise=False):
    x = filt(noise(sec), "bandpass", [lo, min(hi, SR / 2 - 200)])
    e = np.linspace(.1, 1, len(x)) ** 2 if rise else env(len(x), .05, sec * .5)
    return x * e
def cluster(freqs, sec, swell=True, lp=1400):
    tt = t(sec); x = sum(np.sin(2 * np.pi * f * tt + rng.uniform(0, 6)) for f in freqs)
    x += .3 * filt(noise(sec), "bandpass", [freqs[0] * .9, freqs[-1] * 2.5])
    e = np.sin(np.pi * np.clip(tt / sec, 0, 1)) ** (1.5 if swell else .6)
    return filt(x * e, "lowpass", lp, 2)
def gurgle(sec, n=14, lo=110, hi=420):
    out = np.zeros(int(sec * SR))
    for i in range(n):
        d = rng.uniform(.03, .08); f0 = rng.uniform(lo, hi); tt = t(d)
        b = np.sin(2 * np.pi * np.cumsum(f0 * (1 + 1.6 * tt / d)) / SR) * np.sin(np.pi * tt / d) ** 2
        s = int(rng.uniform(0, sec - d) * SR); out[s:s + len(b)] += b * rng.uniform(.4, 1)
    return out + .2 * filt(noise(sec), "lowpass", 300) * env(int(sec * SR), .1, .3)

V_O, V_A, V_U, V_E = [380, 800, 2600], [700, 1150, 2700], [320, 700, 2400], [500, 1750, 2500]
monster = {}
# Warden: heavy keeper. Grunts and a breathy roar. Wind-up: short rising snarl with a jaw-snap onset.
monster["warden-idle-0"] = growl(62, 54, .9, V_O, rough=.4, breath=.35) * env(int(.9 * SR), .08, .45)
monster["warden-idle-1"] = mix(snort(.32, 300, 1500), at(growl(58, 50, .55, V_U, .35, .3) * env(int(.55 * SR), .05, .3), .3, .9))
monster["warden-alert-0"] = growl(70, 96, .6, V_U, .3, .2) * env(int(.6 * SR), .03, .25)
monster["warden-aggro-0"] = growl(85, 120, 1.1, V_A, .9, .45, .6) * env(int(1.1 * SR), .02, .5)
monster["warden-windup-0"] = mix(thump(140, .12, .3, .9, .02), growl(90, 170, .45, V_A, .8, .4) * np.linspace(.4, 1, int(.45 * SR)) ** 2)
monster["warden-lost-0"] = growl(80, 52, .85, V_O, .5, .4) * env(int(.85 * SR), .04, .6)
# Hare: twitchy, keen hearing. Sniffs, ear-flick chitters, a thin shriek; wind-up is a rapid foot drum.
def sniffs(k, sec):
    out = np.zeros(int(sec * SR))
    for i in range(k):
        s = snort(.07, 1500, 6000) * .8; p = int((.03 + i * sec / (k + .5)) * SR); out[p:p + len(s)] += s
    return out
monster["hare-idle-0"] = sniffs(4, .7)
monster["hare-idle-1"] = mix(sniffs(2, .4), at(clicks(5, .35, (3000, 7000)), .45, .9))
monster["hare-alert-0"] = mix(sniffs(5, .55), at(clicks(6, .3, (3500, 8000), accel=.5), .5, .9))
sh = t(.55); monster["hare-aggro-0"] = formants(glottal(900 + 500 * np.sin(np.pi * sh / .55) + 40 * np.sin(2 * np.pi * 23 * sh), .55, .01), [1200, 2600, 3600], q=4) * env(len(sh), .01, .3)
def drum(n, sec, f0=110):
    out = np.zeros(int(sec * SR))
    for i in range(n):
        th = thump(f0 * rng.uniform(.95, 1.05), .09, .3, .5, .018); p = int((.01 + i * (sec - .1) / n) * SR)
        out[p:p + len(th)] += th[:max(0, len(out) - p)] * (.5 + .5 * i / n)
    return out
monster["hare-windup-0"] = drum(7, .45)
monster["hare-lost-0"] = mix(sniffs(3, .6), at(snort(.25, 800, 3000) * .6, .6, .95))
# Glutton: wet, slow, longer wind-up (1.6x). Gurgles, gulp, bellow, deep inhale.
monster["glutton-idle-0"] = gurgle(1.0)
monster["glutton-idle-1"] = mix(gurgle(.6, 8), at(growl(48, 44, .5, V_U, .3, .5) * env(int(.5 * SR), .05, .3), .5, 1.05))
gulp_t = t(.35); monster["glutton-alert-0"] = mix(np.sin(2 * np.pi * np.cumsum(180 - 120 * gulp_t / .35) / SR) * env(len(gulp_t), .01, .2), at(gurgle(.4, 5), .3, .75))
monster["glutton-aggro-0"] = growl(55, 75, 1.2, V_O, .7, .5, .8) * env(int(1.2 * SR), .03, .5)
monster["glutton-windup-0"] = mix(filt(noise(.72), "bandpass", [200, 900]) * np.linspace(.1, 1, int(.72 * SR)) ** 2, at(thump(70, .2, .4, .3, .05), .5, .72))
monster["glutton-lost-0"] = mix(gurgle(.5, 6), at(growl(52, 40, .6, V_O, .4, .5) * env(int(.6 * SR), .05, .5), .3, .9))
# Crawler: chitin clicks and a rattle; wind-up is an accelerating click roll into a hiss.
monster["crawler-idle-0"] = clicks(6, .7, (2200, 5000))
monster["crawler-idle-1"] = clicks(9, .9, (1800, 4200), spread=.7)
monster["crawler-alert-0"] = clicks(12, .6, (2500, 6000), accel=.6)
monster["crawler-aggro-0"] = mix(clicks(22, .8, (2000, 5500), .8, .7), hiss(.8, 3000, 9000) * .35)
monster["crawler-windup-0"] = mix(clicks(10, .45, (3000, 7000), accel=.8), hiss(.45, 3500, 9500, rise=True) * .8)
monster["crawler-lost-0"] = clicks(5, .8, (1500, 3500), spread=1.3)
# Sentry Bull: snorts and hoof scrapes; locks on (alert) with a double snort, wind-up = hoof scrape x3 + snort.
def scrape(sec=.18):
    x = filt(noise(sec), "bandpass", [900, 3200]) * (1 + .8 * np.sign(np.sin(2 * np.pi * 37 * t(sec))))
    return x * env(len(x), .01, sec * .6)
monster["bull-idle-0"] = mix(snort(.4, 250, 1400), at(scrape(.2) * .5, .55, .9))
monster["bull-idle-1"] = mix(thump(75, .25, .3, .7, .05), at(snort(.35, 300, 1200), .3, .8))
monster["bull-alert-0"] = mix(snort(.22, 300, 1700), at(snort(.25, 280, 1500), .28, .65))
monster["bull-aggro-0"] = growl(75, 64, 1.0, V_O, .8, .5, .9) * env(int(1.0 * SR), .02, .45)
monster["bull-windup-0"] = mix(scrape(.12), at(scrape(.12), .15, .45), at(scrape(.12), .29, .45), at(snort(.14, 300, 1600) * .8, .31, .45))
monster["bull-lost-0"] = mix(snort(.45, 250, 1100), at(thump(65, .3, .3, .4, .06), .4, .9))
# Hollow Man: breathy, tonal, no animal vocal. A cold whistle; dissonant swell on aggro; reversed inhale wind-up.
def whistle(fa, fb, sec):
    tt = t(sec); f = np.linspace(fa, fb, len(tt)) * (1 + .004 * np.sin(2 * np.pi * 5 * tt))
    tone = np.sin(2 * np.pi * np.cumsum(f) / SR); air = filt(noise(sec), "bandpass", [fa * .8, fb * 1.4]) * .35
    return (tone * .6 + air) * env(len(tt), .2, sec * .5, 1.5)
monster["hollow-idle-0"] = whistle(520, 470, 1.2)
monster["hollow-idle-1"] = filt(noise(1.1), "bandpass", [250, 1100]) * np.sin(np.pi * t(1.1) / 1.1) ** 2
monster["hollow-alert-0"] = whistle(640, 430, .8)
monster["hollow-aggro-0"] = cluster([196, 207.6, 293.7, 311.1], 1.3, lp=1800)
monster["hollow-windup-0"] = filt(noise(.45), "bandpass", [400, 3000]) * np.linspace(0, 1, int(.45 * SR)) ** 3
monster["hollow-lost-0"] = whistle(480, 300, 1.1)
for name, x in monster.items():
    write_ogg("Monsters/" + name, normalise(pad(x, .04)))

# ---------------------------------------------------------------- steps
steps = {}
# Monster weights: heavy from the CC0 mech stomp (chase-footstep.wav), light/skitter/drag synthesised.
stomp = trim(load(os.path.join(AUD, "chase-footstep.wav")))
for i, r in enumerate([1.0, 1.12, .9]):
    x = filt(pitch(stomp, r * .8), "lowpass", 2600, 2); steps["monster-heavy-%d" % i] = x
for i in range(3):
    steps["monster-light-%d" % i] = mix(thump(rng.uniform(150, 190), .12, .35, .6, .02), filt(noise(.05), "bandpass", [800, 2500]) * expdecay(int(.05 * SR), .01) * .4)
    steps["monster-skitter-%d" % i] = clicks(4 + i, .16, (1600, 4200), spread=.6)
    steps["monster-drag-%d" % i] = filt(noise(.42), "bandpass", [200 + 60 * i, 1400]) * env(int(.42 * SR), .12, .25, 1.5) * (1 + .5 * np.sin(2 * np.pi * (11 + i) * t(.42)))
# Player: Kenney Impact wood (already in repo), Kenney RPG footsteps for porch boards and hollow stair treads,
# Kenney Impact grass (already in repo).
for i in range(3):
    steps["wood-%d" % i] = trim(load(os.path.join(AUD, "Footsteps/wood-%02d.wav" % i)))
    steps["grass-%d" % i] = trim(load(os.path.join(AUD, "Footsteps/grass-%02d.wav" % i)))
if RPG:
    rpg = [trim(load(os.path.join(RPG, "footstep%02d.ogg" % k))) for k in range(10)]
    steps["wood-3"] = pitch(rpg[1], .92)
    for i, k in enumerate([2, 4, 6]): steps["porch-%d" % i] = rpg[k]
    for i, k in enumerate([3, 5, 7]):
        x = pitch(rpg[k], .82)
        res = formants(x, [180, 420], q=3) * .5  # hollow tread resonance
        steps["stair-%d" % i] = filt(x, "lowpass", 3200, 2) + res
# Ghost steps for the haunt: soft, airy, with a reversed-breath tail. Never used by players or monsters.
for i in range(3):
    body = filt(noise(.09), "bandpass", [300, 1600]) * expdecay(int(.09 * SR), .02)
    tail = filt(noise(.5), "bandpass", [600, 2400]) * np.linspace(0, 1, int(.5 * SR)) ** 3 * np.linspace(1, 0, int(.5 * SR)) ** .3 * .35
    shimmer = np.sin(2 * np.pi * (880 + 40 * i) * t(.6)) * expdecay(int(.6 * SR), .2) * .05
    steps["ghost-%d" % i] = mix(body, at(tail, .05, .6), shimmer)
for name, x in steps.items():
    write_ogg("Steps/" + name, normalise(pad(x, .03)))

# ---------------------------------------------------------------- ambience beds
# Interior room tone: brown-ish rumble, faint 55 Hz mains hum with slow beat, sparse wood ticks. 16 s seamless loop.
L = 16.0
brown = np.cumsum(noise(L + 1)); brown = filt(brown - np.convolve(brown, np.ones(2000) / 2000, "same"), "lowpass", 260, 2)
hum = (np.sin(2 * np.pi * 55 * t(L + 1)) + .35 * np.sin(2 * np.pi * 110.4 * t(L + 1))) * (.6 + .4 * np.sin(2 * np.pi * t(L + 1) / 8))
room = brown / np.max(np.abs(brown)) + .05 * hum
for k in range(5):
    tick = filt(noise(.04), "bandpass", [500, 2200]) * expdecay(int(.04 * SR), .008) * rng.uniform(.08, .15)
    p = int(rng.uniform(.5, L) * SR); room[p:p + len(tick)] += tick
write_ogg("Ambience/interior-tone", normalise(seamless(room, 1.0)[:int(L * SR)], -3.0, fade=0), loop=True)
# Exterior: 'wind1' (CC0) trimmed to 16 s, high-passed a touch, seamless crossfade.
wind = load(os.path.join(AUD, "garden-wind.wav"))
wind = filt(wind[int(3 * SR): int(3 * SR) + int((L + 1.5) * SR)], "highpass", 70, 2)
write_ogg("Ambience/exterior-wind", normalise(seamless(wind, 1.5), -3.0, fade=0), loop=True)

# ---------------------------------------------------------------- event cues
cues = {}
cues["ritual-done"] = mix(bell(392, 2.4), at(bell(587.3, 2.0) * .6, .18, 2.4))           # two bright strikes, up a fifth
cues["memorial-bell"] = bell(146.8, 3.2, ((.5, .8, 3.0), (1, 1, 2.4), (1.19, .5, 1.6), (1.5, .45, 1.2), (2.0, .3, .9), (2.76, .2, .5)))
cues["extract-ready"] = mix(bell(659.3, 1.3, ((1, 1, .6), (2.0, .4, .3), (3.0, .2, .2))), at(bell(659.3, 1.3, ((1, 1, .6), (2.0, .4, .3), (3.0, .2, .2))) * .8, .32, 1.7))  # small carriage bell, two taps
buzz_t = t(.7); cues["low-battery"] = filt(np.sign(np.sin(2 * np.pi * 120 * buzz_t)) * (np.sin(2 * np.pi * 9 * buzz_t) > -.2), "bandpass", [300, 2400], 2) * env(len(buzz_t), .01, .3) * .6
if RPG:
    cues["loot-drop"] = trim(load(os.path.join(RPG, "dropLeather.ogg")))
    cues["battery"] = trim(load(os.path.join(RPG, "metalClick.ogg")))
    cues["pills"] = trim(load(os.path.join(RPG, "handleSmallLeather.ogg")))
    door = trim(load(os.path.join(RPG, "doorClose_4.ogg")))
    cues["monster-arrives"] = filt(mix(door, at(thump(60, .5, .4, .2, .12) * .8, .05, .6)), "lowpass", 1800, 2)
for name, x in cues.items():
    write_ogg("Cues/" + name, normalise(pad(x, .05)))

# ---------------------------------------------------------------- chase drone: 120 s -> 24 s seamless loop in place
drone_path = os.path.join(AUD, "chase-drone.wav")
drone = load(drone_path, 22050)
if len(drone) > 40 * 22050:
    seg = drone[int(10 * SR): int(10 * SR) + int(26 * SR)]
    seg = normalise(seamless(seg, 2.0), -1.5, fade=0)
    wavfile.write(drone_path, SR, (np.clip(seg, -1, 1) * 32767).astype(np.int16))
print("built", len(monster), "monster,", len(steps), "step,", len(cues), "cue files; drone", len(load(drone_path)) / SR, "s")
