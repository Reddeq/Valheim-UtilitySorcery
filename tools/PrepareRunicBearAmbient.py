"""Bake the bear's lower-pitched ambience; NumPy is an authoring tool only.

Run from the repository root. Preserve the previous 75%-speed duration, then lower
pitch another three semitones using a phase vocoder (no further tempo change).
"""
from pathlib import Path
import wave
import numpy as np

SOURCE = Path('assets/audio/runic_deer_ambient.wav')
OUTPUT = Path('assets/audio/runic_bear_ambient.wav')
PREVIOUS_RATE = 0.75
SEMITONES = -3


def resample(samples, frames):
    positions = np.arange(frames) * (len(samples) / frames)
    return np.stack([np.interp(positions, np.arange(len(samples)), channel)
                     for channel in samples.T], axis=1)


def stretch(samples, rate):
    size, hop = 2048, 256
    window = np.hanning(size)
    padded = np.pad(samples, (size // 2, size // 2 + size))
    frames = np.lib.stride_tricks.sliding_window_view(padded, size)[::hop]
    spectrum = np.fft.rfft(frames * window, axis=1).T
    steps = np.arange(0, spectrum.shape[1] - 1, rate)
    phase = np.angle(spectrum[:, 0])
    advance = 2 * np.pi * hop * np.arange(size // 2 + 1) / size
    result = np.zeros((len(steps) - 1) * hop + size)
    weight = np.zeros_like(result)
    for index, step in enumerate(steps):
        frame = int(step)
        alpha = step - frame
        left, right = spectrum[:, frame], spectrum[:, frame + 1]
        magnitude = (1 - alpha) * np.abs(left) + alpha * np.abs(right)
        segment = np.fft.irfft(magnitude * np.exp(1j * phase), n=size) * window
        offset = index * hop
        result[offset:offset + size] += segment
        weight[offset:offset + size] += window * window
        delta = np.angle(right) - np.angle(left) - advance
        delta -= 2 * np.pi * np.round(delta / (2 * np.pi))
        phase += advance + delta
    result /= np.maximum(weight, 1e-10)
    length = round(len(samples) / rate)
    return result[size // 2:size // 2 + length]


def lower_pitch(samples, ratio):
    # Time compression preserves pitch; resampling restores duration at lower pitch.
    compressed = np.stack([stretch(channel, 1 / ratio) for channel in samples.T], axis=1)
    return resample(compressed, len(samples))


def main():
    with wave.open(str(SOURCE), 'rb') as source:
        channels, width, sample_rate, frames, _, _ = source.getparams()
        if width != 2:
            raise ValueError('Expected the existing PCM16 deer recording')
        original = np.frombuffer(source.readframes(frames), dtype='<i2').reshape(-1, channels) / 32768.0
    current = resample(original, int(np.ceil(frames / PREVIOUS_RATE)))
    ratio = 2 ** (SEMITONES / 12)
    extended = lower_pitch(np.tile(current, (5, 1)), ratio)
    length = len(current)
    overlap = int(sample_rate * 0.04)
    start = 2 * length
    loop = extended[start:start + length].copy()
    # Wrap a short overlap from the next cycle into the beginning, keeping the exact
    # existing frame count and eliminating a hard cut at the repeated WAV boundary.
    fade = np.linspace(0, 1, overlap)[:, None]
    loop[:overlap] = extended[start + length:start + length + overlap] * (1 - fade) + loop[:overlap] * fade
    old_rms = np.sqrt(np.mean(current ** 2))
    loop *= old_rms / max(1e-10, np.sqrt(np.mean(loop ** 2)))
    if not np.isfinite(loop).all() or np.max(np.abs(loop)) >= 1:
        raise ValueError('Invalid/clipping prepared audio')
    pcm = np.round(loop * 32767).astype('<i2')
    with wave.open(str(OUTPUT), 'wb') as destination:
        destination.setparams((channels, 2, sample_rate, length, 'NONE', 'not compressed'))
        destination.writeframes(pcm.tobytes())
    # Verify both the actual duration and independent pitch-shift operation, without Unity.
    tone = np.sin(2 * np.pi * 440 * np.arange(sample_rate * 2) / sample_rate)[:, None]
    shifted = lower_pitch(tone, ratio)[:, 0]
    middle = shifted[sample_rate // 2:sample_rate * 3 // 2]
    peak = np.argmax(abs(np.fft.rfft(middle * np.hanning(len(middle)))))
    assert len(shifted) == len(tone) and abs(peak - 440 * ratio) < 2
    assert len(pcm) == len(current)
    print(f'{OUTPUT}: {length} frames, {length / sample_rate:.6f}s (unchanged), {SEMITONES} extra semitones')
    print(f'Pitch check: 440 Hz -> {peak} Hz; expected {440 * ratio:.2f} Hz; RMS preserved')


if __name__ == '__main__':
    main()
