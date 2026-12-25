import math
import os
import random
import struct
import wave

SAMPLE_RATE = 44100


def make_tone_burst(num_samples, freq_start, freq_end, wave_type, attack_ms, decay_ms, release_ms):
    attack_n = max(1, int(SAMPLE_RATE * attack_ms / 1000.0))
    decay_n = max(1, int(SAMPLE_RATE * decay_ms / 1000.0))
    release_n = max(1, int(SAMPLE_RATE * release_ms / 1000.0))

    phase = 0.0
    out = [0.0] * num_samples

    for i in range(num_samples):
        t_total = i / max(1, num_samples - 1)
        freq = freq_start + (freq_end - freq_start) * t_total
        phase = (phase + freq / SAMPLE_RATE) % 1.0

        if wave_type == "square":
            sample = 1.0 if phase < 0.5 else -1.0
        elif wave_type == "pulse":
            sample = 1.0 if phase < 0.25 else -1.0
        elif wave_type == "saw":
            sample = 2.0 * phase - 1.0
        else:  # triangle
            sample = 4.0 * abs(phase - 0.5) - 1.0

        if i < attack_n:
            env = i / attack_n
        elif i < attack_n + decay_n:
            t = (i - attack_n) / decay_n
            env = (1.0 - t) ** 1.6
        elif i < attack_n + decay_n + release_n:
            t = (i - attack_n - decay_n) / release_n
            env = 0.06 * (1.0 - t)
        else:
            env = 0.0

        out[i] = sample * env

    return out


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


def render_task_complete(seed):
    """Brief mechanical latch + rising industrial two-tone chime (~220 ms)."""
    rng = random.Random(seed)
    note1_n = int(SAMPLE_RATE * 0.095)
    note2_n = int(SAMPLE_RATE * 0.145)
    delay_n = int(SAMPLE_RATE * 0.075)
    total_n = delay_n + note2_n

    # Mechanical relay click on attack
    click = make_noise_burst(rng, int(SAMPLE_RATE * 0.025), attack_ms=1.0, decay_ms=18.0, release_ms=5.0, pink_mix=0.2)

    # Rising fifth interval (A4 -> E5) with metallic square/pulse bite
    n1 = make_tone_burst(note1_n, 440.0, 440.0, "pulse", attack_ms=2.0, decay_ms=70.0, release_ms=20.0)
    n2 = make_tone_burst(note2_n, 659.25, 662.0, "square", attack_ms=2.0, decay_ms=110.0, release_ms=30.0)

    mixed = [0.0] * total_n
    for i, s in enumerate(click):
        mixed[i] += s * 0.45
    for i, s in enumerate(n1):
        mixed[i] += s * 0.75
    for i, s in enumerate(n2):
        mixed[i + delay_n] += s * 0.90

    crushed = bitcrush(mixed, bit_depth=7, downsample_hz=14000.0)
    filt = biquad_lowpass(crushed, cutoff_hz=3200.0, resonance_pct=28.0)
    filt = biquad_highpass(filt, cutoff_hz=260.0)

    peak = max((abs(s) for s in filt), default=1.0)
    scale = 0.58 / peak if peak > 1e-6 else 1.0
    return [max(-1.0, min(1.0, s * scale)) for s in filt]


def render_notification(seed):
    """Crisp shutter/terminal telemetry pip (~125 ms)."""
    rng = random.Random(seed)
    dur_n = int(SAMPLE_RATE * 0.125)

    # Micro mechanical shutter snap
    snap = make_noise_burst(rng, int(SAMPLE_RATE * 0.018), attack_ms=0.5, decay_ms=12.0, release_ms=4.0, pink_mix=0.05)

    # Tight high-pitched industrial blip (B5 -> E6 quick pitch-up)
    pip1 = make_tone_burst(int(SAMPLE_RATE * 0.045), 987.77, 987.77, "pulse", attack_ms=1.0, decay_ms=32.0, release_ms=10.0)
    pip2 = make_tone_burst(int(SAMPLE_RATE * 0.085), 1318.51, 1318.51, "triangle", attack_ms=1.0, decay_ms=65.0, release_ms=18.0)
    delay_n = int(SAMPLE_RATE * 0.038)

    mixed = [0.0] * dur_n
    for i, s in enumerate(snap):
        mixed[i] += s * 0.55
    for i, s in enumerate(pip1):
        mixed[i] += s * 0.70
    for i, s in enumerate(pip2):
        if i + delay_n < dur_n:
            mixed[i + delay_n] += s * 0.85

    crushed = bitcrush(mixed, bit_depth=7, downsample_hz=16500.0)
    filt = biquad_lowpass(crushed, cutoff_hz=4400.0, resonance_pct=22.0)
    filt = biquad_highpass(filt, cutoff_hz=420.0)

    peak = max((abs(s) for s in filt), default=1.0)
    scale = 0.52 / peak if peak > 1e-6 else 1.0
    return [max(-1.0, min(1.0, s * scale)) for s in filt]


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
    out_dir = os.path.join("craftory", "assets", "audio", "sfx")
    print(f"Generating industrial UI sound effects into {out_dir}...")

    sfx_generators = {
        "task_complete.wav": (render_task_complete, 7001),
        "notification.wav": (render_notification, 8001),
    }

    for filename, (render_fn, seed) in sfx_generators.items():
        samples = render_fn(seed=seed)
        out_path = os.path.join(out_dir, filename)
        write_wav(out_path, samples)
        print(f"Generated {out_path} ({len(samples)} samples, {len(samples) / SAMPLE_RATE * 1000:.1f} ms)")


if __name__ == "__main__":
    main()
