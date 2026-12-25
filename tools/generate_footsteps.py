import math
import os
import random
import struct
import wave

SAMPLE_RATE = 44100


def make_noise_burst(rng, num_samples, attack_ms, decay_ms, release_ms, pink_mix):
    attack_n = max(1, int(SAMPLE_RATE * attack_ms / 1000.0))
    decay_n = max(1, int(SAMPLE_RATE * decay_ms / 1000.0))
    release_n = max(1, int(SAMPLE_RATE * release_ms / 1000.0))

    b0 = b1 = b2 = b3 = b4 = b5 = b6 = 0.0
    out = [0.0] * num_samples

    for i in range(num_samples):
        white = rng.uniform(-1.0, 1.0)
        b0 = 0.99886 * b0 + white * 0.0555179
        b1 = 0.99332 * b1 + white * 0.0750759
        b2 = 0.96900 * b2 + white * 0.1538520
        b3 = 0.86650 * b3 + white * 0.3104856
        b4 = 0.55000 * b4 + white * 0.5329522
        b5 = -0.7616 * b5 - white * 0.0168980
        pink = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362) * 0.16
        b6 = white * 0.115926

        sample = pink * pink_mix + white * (1.0 - pink_mix)

        if i < attack_n:
            env = i / attack_n
        elif i < attack_n + decay_n:
            t = (i - attack_n) / decay_n
            env = (1.0 - t) ** 1.7
        elif i < attack_n + decay_n + release_n:
            t = (i - attack_n - decay_n) / release_n
            env = 0.08 * (1.0 - t)
        else:
            env = 0.0

        out[i] = sample * env

    return out


def bitcrush(samples, bit_depth, downsample_hz):
    steps = float((1 << (bit_depth - 1)) - 1)
    step_inc = downsample_hz / float(SAMPLE_RATE)
    phase = 0.0
    held = 0.0
    out = [0.0] * len(samples)

    for i, s in enumerate(samples):
        phase += step_inc
        if phase >= 1.0 or i == 0:
            phase -= math.floor(phase)
            clamped = max(-1.0, min(1.0, s))
            held = round(clamped * steps) / steps
        out[i] = held

    return out


def biquad_lowpass(samples, cutoff_hz, resonance_pct):
    cutoff_hz = max(120.0, min(SAMPLE_RATE * 0.45, cutoff_hz))
    q = 0.707 + (resonance_pct / 100.0) * 3.5

    w0 = 2.0 * math.pi * cutoff_hz / SAMPLE_RATE
    cos_w0 = math.cos(w0)
    alpha = math.sin(w0) / (2.0 * q)

    b0 = (1.0 - cos_w0) * 0.5
    b1 = 1.0 - cos_w0
    b2 = (1.0 - cos_w0) * 0.5
    a0 = 1.0 + alpha
    a1 = -2.0 * cos_w0
    a2 = 1.0 - alpha

    b0 /= a0
    b1 /= a0
    b2 /= a0
    a1 /= a0
    a2 /= a0

    x1 = x2 = y1 = y2 = 0.0
    out = [0.0] * len(samples)

    for i, x0 in enumerate(samples):
        y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1 = x1, x0
        y2, y1 = y1, y0
        out[i] = y0

    return out


def biquad_highpass(samples, cutoff_hz):
    cutoff_hz = max(40.0, min(SAMPLE_RATE * 0.45, cutoff_hz))
    q = 0.707

    w0 = 2.0 * math.pi * cutoff_hz / SAMPLE_RATE
    cos_w0 = math.cos(w0)
    alpha = math.sin(w0) / (2.0 * q)

    b0 = (1.0 + cos_w0) * 0.5
    b1 = -(1.0 + cos_w0)
    b2 = (1.0 + cos_w0) * 0.5
    a0 = 1.0 + alpha
    a1 = -2.0 * cos_w0
    a2 = 1.0 - alpha

    b0 /= a0
    b1 /= a0
    b2 /= a0
    a1 /= a0
    a2 /= a0

    x1 = x2 = y1 = y2 = 0.0
    out = [0.0] * len(samples)

    for i, x0 in enumerate(samples):
        y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1 = x1, x0
        y2, y1 = y1, y0
        out[i] = y0

    return out


def render_step(
    seed,
    pink_mix,
    attack_ms,
    decay_ms,
    release_ms,
    bit_depth,
    base_downsample_hz,
    base_cutoff_hz,
    resonance_pct,
    heel_toe_delay_ms,
):
    rng = random.Random(seed)

    downsample_hz = base_downsample_hz * rng.uniform(0.92, 1.08)
    cutoff_hz = base_cutoff_hz + rng.uniform(-200.0, 200.0)

    burst_ms = attack_ms + decay_ms + release_ms + 15.0
    burst_n = int(SAMPLE_RATE * burst_ms / 1000.0)
    delay_n = int(SAMPLE_RATE * heel_toe_delay_ms / 1000.0)
    total_n = burst_n + delay_n

    heel_raw = make_noise_burst(rng, burst_n, attack_ms, decay_ms, release_ms, pink_mix)
    heel_crushed = bitcrush(heel_raw, bit_depth, downsample_hz)
    heel_filt = biquad_lowpass(heel_crushed, cutoff_hz - 200.0, resonance_pct)

    toe_raw = make_noise_burst(rng, burst_n, attack_ms * 0.85, decay_ms * 0.8, release_ms, pink_mix)
    toe_crushed = bitcrush(toe_raw, bit_depth, downsample_hz * rng.uniform(0.97, 1.05))
    toe_filt = biquad_lowpass(toe_crushed, cutoff_hz + 220.0, resonance_pct)

    mixed = [0.0] * total_n
    for i in range(burst_n):
        mixed[i] += heel_filt[i] * 1.0
        mixed[i + delay_n] += toe_filt[i] * 0.62

    mixed = biquad_highpass(mixed, 220.0)

    peak = max((abs(s) for s in mixed), default=1.0)
    scale = 0.61 / peak if peak > 1e-6 else 1.0
    return [max(-1.0, min(1.0, s * scale)) for s in mixed]


def render_double_jump(seed):
    rng = random.Random(seed)
    dur_n = int(SAMPLE_RATE * 0.16)
    raw = make_noise_burst(rng, dur_n, attack_ms=6.0, decay_ms=110.0, release_ms=35.0, pink_mix=0.55)
    crushed = bitcrush(raw, bit_depth=6, downsample_hz=9200.0)

    chunk = 256
    out = []
    for start in range(0, dur_n, chunk):
        end = min(dur_n, start + chunk)
        t = start / float(dur_n)
        cutoff = 700.0 + t * 1800.0
        seg = biquad_lowpass(crushed[start:end], cutoff, resonance_pct=24.0)
        out.extend(seg)

    out = biquad_highpass(out, 240.0)

    peak = max((abs(s) for s in out), default=1.0)
    scale = 0.61 / peak if peak > 1e-6 else 1.0
    return [max(-1.0, min(1.0, s * scale)) for s in out]


def render_damage_crash(seed):
    rng = random.Random(seed)
    dur_n = int(SAMPLE_RATE * 0.19)
    raw = make_noise_burst(rng, dur_n, attack_ms=3.0, decay_ms=135.0, release_ms=40.0, pink_mix=0.12)
    crushed = bitcrush(raw, bit_depth=6, downsample_hz=12500.0)
    low = biquad_lowpass(crushed, 4200.0, resonance_pct=30.0)
    high = biquad_highpass(low, 820.0)

    peak = max((abs(s) for s in high), default=1.0)
    scale = 0.40 / peak if peak > 1e-6 else 1.0
    return [max(-1.0, min(1.0, s * scale)) for s in high]


def write_wav(path, samples):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SAMPLE_RATE)
        frames = bytearray()
        for s in samples:
            frames.extend(struct.pack("<h", int(s * 32767.0)))
        wf.writeframes(frames)


def main():
    out_dir = os.path.join("craftory", "assets", "audio", "footsteps")

    presets = {
        "plains": dict(
            pink_mix=1.0,
            attack_ms=10.0,
            decay_ms=85.0,
            release_ms=25.0,
            bit_depth=6,
            base_downsample_hz=7800.0,
            base_cutoff_hz=1350.0,
            resonance_pct=22.0,
            heel_toe_delay_ms=40.0,
            seed_base=1001,
        ),
        "mountains": dict(
            pink_mix=0.25,
            attack_ms=7.0,
            decay_ms=95.0,
            release_ms=30.0,
            bit_depth=6,
            base_downsample_hz=9600.0,
            base_cutoff_hz=1950.0,
            resonance_pct=26.0,
            heel_toe_delay_ms=40.0,
            seed_base=2001,
        ),
        "saltflats": dict(
            pink_mix=0.10,
            attack_ms=5.0,
            decay_ms=68.0,
            release_ms=22.0,
            bit_depth=6,
            base_downsample_hz=10400.0,
            base_cutoff_hz=2300.0,
            resonance_pct=20.0,
            heel_toe_delay_ms=36.0,
            seed_base=3001,
        ),
        "volcanic": dict(
            pink_mix=0.70,
            attack_ms=11.0,
            decay_ms=110.0,
            release_ms=35.0,
            bit_depth=5,
            base_downsample_hz=6200.0,
            base_cutoff_hz=1080.0,
            resonance_pct=28.0,
            heel_toe_delay_ms=44.0,
            seed_base=4001,
        ),
    }

    for biome, cfg in presets.items():
        seed_base = cfg.pop("seed_base")
        for idx in range(1, 5):
            samples = render_step(seed=seed_base + idx * 37, **cfg)
            filename = f"{biome}_step_{idx}.wav"
            out_path = os.path.join(out_dir, filename)
            write_wav(out_path, samples)
            print(f"Generated {out_path} ({len(samples)} samples)")

    dj_path = os.path.join(out_dir, "double_jump.wav")
    dj_samples = render_double_jump(seed=9001)
    write_wav(dj_path, dj_samples)
    print(f"Generated {dj_path} ({len(dj_samples)} samples)")

    dmg_path = os.path.join(out_dir, "damage_hit.wav")
    dmg_samples = render_damage_crash(seed=9501)
    write_wav(dmg_path, dmg_samples)
    print(f"Generated {dmg_path} ({len(dmg_samples)} samples)")


if __name__ == "__main__":
    main()
