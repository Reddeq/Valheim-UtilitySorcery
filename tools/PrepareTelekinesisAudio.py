"""Prepare supplied Telekinesis recordings once; never used by the game.
Requires an existing FFmpeg executable and NumPy. Originals are read-only.
"""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import re
import wave
import numpy as np

RATE = 44100

def decode(ffmpeg, source):
    result = subprocess.run([
        ffmpeg, '-hide_banner', '-nostats', '-i', str(source), '-f', 'f32le',
        '-ar', str(RATE), '-ac', '2', '-'], check=True, capture_output=True)
    native = re.search(r'Audio: ([^,]+), (\d+) Hz, (mono|stereo)',
                       result.stderr.decode('utf-8',errors='replace').split('Stream mapping:')[0])
    return (np.frombuffer(result.stdout, dtype='<f4').reshape(-1, 2).copy(),
            dict(codec=native[1], sampleRate=int(native[2]), channels=1 if native[3]=='mono' else 2))

def edges(samples, fade_in=0.003, fade_out=0.005):
    for seconds, reverse in [(fade_in, False), (fade_out, True)]:
        count = min(len(samples) // 2, round(seconds * RATE))
        ramp = np.linspace(0, 1, count)[:, None]
        if reverse:
            samples[-count:] *= ramp[::-1]
        else:
            samples[:count] *= ramp
    return samples

def stats(samples):
    peak = float(np.max(np.abs(samples)))
    return dict(seconds=len(samples)/RATE, frames=len(samples), channels=2,
                sampleRate=RATE, bits=16, peak=peak,
                peakDbFS=20*np.log10(max(peak, 1e-12)),
                rmsDbFS=float(20*np.log10(max(float(np.sqrt(np.mean(samples*samples))), 1e-12))))

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', type=Path, required=True)
    parser.add_argument('--ffmpeg', required=True)
    parser.add_argument('--output', type=Path, default=Path('assets/audio'))
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    # Keep the complete audible tails. Only technical leading/trailing silence is removed.
    selections = [('impulse.mp3', 'impulse.wav', 0.16, 4.12),
                  ('recall.mp3', 'recall.wav', 0.02, 2.70),
                  ('recall_catch.wav', 'recall_catch.wav', 6.50, 6.94),
                  ('telekinezis_loop.mp3', 'telekinesis_loop.wav', 0.08, 36.94)]
    manifest = {'format': 'PCM16 stereo 44100 Hz', 'recordings': [],
                'originals': 'Retained unchanged in the supplied source directory; not embedded.',
                'attribution': {'recall_catch.wav': {
                    'artist': 'Andrew Sung', 'title': 'grabbing props or weapon sounds',
                    'album': 'grabbing sounds', 'comment': 'belongs to Andrew Sung.',
                    'date': '2024', 'genre': 'Sound Clip', 'track': '01',
                    'license': 'No license information supplied; no license inferred.'}}}
    for original, output, start, end in selections:
        source = args.source / original
        original_hash = hashlib.sha256(source.read_bytes()).hexdigest()
        samples, source_format = decode(args.ffmpeg, source)
        decoded_stats = stats(samples)
        decoded_stats.pop('bits')
        decoded_stats['sampleFormat'] = 'float32'
        samples = samples[round(start*RATE):round(end*RATE)].copy()
        edits = '3 ms fade-in, 5 ms fade-out; no normalization, compression or pitch change'
        if output == 'telekinesis_loop.wav':
            # Rotate a short overlap to make both joins contiguous with original samples.
            overlap = round(0.08*RATE)
            blend = np.linspace(0, 1, overlap)[:, None]
            blend = blend*blend*(3-2*blend)
            samples = np.concatenate((samples[overlap:-overlap],
                                      samples[-overlap:]*(1-blend)+samples[:overlap]*blend))
            edits = '80 ms smooth crossfade, rotated seam; no normalization or compression'
        else:
            edges(samples)
        if not np.isfinite(samples).all() or np.max(np.abs(samples)) >= 0.999:
            raise ValueError('Invalid/clipped prepared recording: '+output)
        pcm = np.rint(samples*32768).astype('<i2')
        with wave.open(str(args.output/output), 'wb') as wav:
            wav.setparams((2, 2, RATE, 0, 'NONE', 'not compressed'))
            wav.writeframes(pcm.tobytes())
        prepared = pcm.astype(np.float32)/32768
        info = dict(source=original, sourceSha256=original_hash, sourceFormat=source_format, decodedAt44100=decoded_stats,
                    output=output, sourceIntervalSeconds=[start,end], edits=edits,
                    prepared=stats(prepared), outputSha256=hashlib.sha256((args.output/output).read_bytes()).hexdigest())
        if output == 'telekinesis_loop.wav':
            info['seam'] = dict(maxStep=float(np.max(np.abs(prepared[0]-prepared[-1]))),
                                adjacentStepP99=float(np.quantile(np.abs(np.diff(prepared,axis=0)),0.99)))
        assert hashlib.sha256(source.read_bytes()).hexdigest() == original_hash
        manifest['recordings'].append(info)
        print(output, json.dumps(info['prepared']), info.get('seam',''))
    (args.output/'telekinesis-sfx.json').write_text(json.dumps(manifest, indent=2)+'\n', encoding='utf-8')

if __name__ == '__main__':
    main()
