"""Judging sounds without ears: a contact sheet of spectrograms, and a list of everything measurably wrong."""
import subprocess
import numpy as np
from PIL import Image, ImageDraw
from scipy.io import wavfile
from synth import SR, ear, loudness

def load(path):
    if path.suffix == ".wav": return wavfile.read(path)[1][:, None] / 32768.
    ch = 1 if "mono" in subprocess.run(["ffprobe", "-v", "error", "-show_entries", "stream=channel_layout", "-of", "csv=p=0", str(path)], capture_output=True, text=True).stdout else 2
    return np.frombuffer(subprocess.run(["ffmpeg", "-v", "error", "-i", str(path), "-f", "f32le", "-"], capture_output=True).stdout, "<f4").reshape(-1, ch).astype(float)

def picture(x, w, h):
    """Time across, 40 Hz to 16 kHz upwards on a musical scale, 70 dB from black to white, the waveform over the bottom."""
    size = 2048; step = max(1, len(x) // w); pad = np.pad(x, (size // 2, size)); win = np.hanning(size)
    frames = np.stack([pad[i * step:i * step + size] * win for i in range(min(w, max(1, len(x) // step)))]); s = np.abs(np.fft.rfft(frames, axis=1))
    edges = np.geomspace(40, 16000, h + 1) * size / SR; bins = [(int(a), max(int(a) + 1, int(np.ceil(b)))) for a, b in zip(edges[:-1], edges[1:])]
    img = np.stack([s[:, a:b].max(1) for a, b in bins], 0)[::-1]; db = np.clip((20 * np.log10(img + 1e-9) - 20 * np.log10(img.max() + 1e-9) + 70) / 70, 0, 1)
    rgb = np.zeros((h, w, 3)); v = db[..., None]; rgb[:, :db.shape[1]] = np.clip(np.concatenate([v * 2.2 - .5, v * 1.8 - .8, np.minimum(v * 2.4, 1.5 - v * 1.1)], 2), 0, 1)
    env = [np.abs(x[i * step:(i + 1) * step]).max() if i * step < len(x) else 0 for i in range(w)]
    for i, e in enumerate(env): k = int(e * h * .3); rgb[h - k:, i] = rgb[h - k:, i] * .35 + np.array([.2, .75, .55]) * .65
    return (rgb * 255).astype(np.uint8)

def report(folder, sheet, shots, loops):
    trouble, cells, total = [], [], 0
    def wrong(name, what): trouble.append(f"{name}: {what}")
    for name in shots:
        takes = [load(folder / f"{name}_{k}.wav")[:, 0] for k in (1, 2, 3)]
        for k, x in enumerate(takes, 1):
            peak = np.abs(x).max(); start = np.argmax(np.abs(x) > peak * .1) / SR
            if peak > .97: wrong(f"{name}_{k}", f"clips ({peak:.2f})")
            if np.convolve((np.abs(np.diff(x)) < 1e-9) & (np.abs(x[1:]) > peak * .98), np.ones(12)).max() >= 12: wrong(f"{name}_{k}", "flat tops")
            if abs(x.mean()) > .002: wrong(f"{name}_{k}", f"DC {x.mean():.4f}")
            if max(abs(x[0]), abs(x[-1])) > .004: wrong(f"{name}_{k}", "starts or ends with a click")
            if peak < .03: wrong(f"{name}_{k}", "nearly silent")
        a, b = takes[0], takes[1]; n = min(len(a), len(b)); same = abs(np.corrcoef(a[:n], b[:n])[0, 1])
        if same > .97: wrong(name, f"takes 1 and 2 are the same ({same:.2f})")
        cells.append((name, takes[0], f"{len(takes[0]) / SR:.2f}s {loudness(takes[0]):.0f}dB pk{np.abs(takes[0]).max():.2f} hit@{start * 1000:.0f}ms"))
    for name in loops:
        x = load(folder / f"{name}.ogg"); peak = np.abs(x).max(); m = x.mean(1)
        jump = np.abs(x[0] - x[-1]).max(); usual = np.percentile(np.abs(np.diff(x, axis=0)), 99.5) + 1e-9
        k = SR // 10; around = np.concatenate([m[-k:], m[:k]]); pieces = [np.sqrt(np.mean(m[i:i + k] ** 2)) for i in range(0, len(m) - k, k)]
        step = abs(20 * np.log10((np.sqrt(np.mean(around[:k] ** 2)) + 1e-6) / (np.sqrt(np.mean(around[k:] ** 2)) + 1e-6))); steps = np.percentile(np.abs(np.diff(20 * np.log10(np.array(pieces) + 1e-6))), 99)
        if peak > .97: wrong(name, f"clips ({peak:.2f})")
        if jump > max(usual * 1.5, .2 * np.sqrt(np.mean(m ** 2))): wrong(name, f"seam: jumps by {jump:.4f}, usual {usual:.4f}")
        if step > max(steps * 1.3, 3): wrong(name, f"seam: level changes by {step:.1f} dB")
        if abs(x.mean()) > .002: wrong(name, f"DC {x.mean():.4f}")
        cells.append((name, m, f"loop {len(x) / SR:.2f}s {10 * np.log10(np.mean(ear(m) ** 2)):.0f}dB pk{peak:.2f} seam{jump / usual:.1f}"))
    total = sum(f.stat().st_size for f in folder.iterdir() if f.suffix in (".wav", ".ogg")) / 1e6
    cols, w, h = 9, 172, 88; rows = (len(cells) + cols - 1) // cols; img = Image.new("RGB", (cols * (w + 6) + 6, rows * (h + 30) + 6), (24, 26, 30)); d = ImageDraw.Draw(img)
    for i, (name, x, text) in enumerate(cells):
        px, py = 6 + i % cols * (w + 6), 6 + i // cols * (h + 30); img.paste(Image.fromarray(picture(x, w, h)), (px, py)); d.text((px, py + h + 1), name, (240, 240, 240)); d.text((px, py + h + 12), text, (150, 160, 170))
    img.save(sheet); print(f"{len(shots) * 3} one-shots, {len(loops)} loops, {total:.1f} MB; {len(trouble)} suspicious"); print("\n".join(trouble))
