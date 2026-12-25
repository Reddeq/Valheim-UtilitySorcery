using System;

namespace ReddeqsUtilitySorcery.Audio
{
    internal static class TranceAudioLoop
    {
        internal const float CrossfadeSeconds = 0.6f;
        internal static float[] Normalize(float[] samples)
        {
            if (samples == null) throw new ArgumentNullException(nameof(samples));
            var peak = 0f;
            foreach (var sample in samples)
            {
                if (float.IsNaN(sample) || float.IsInfinity(sample)) throw new ArgumentException("Invalid PCM sample.");
                peak = Math.Max(peak, Math.Abs(sample));
            }
            if (peak <= 0) return samples;
            // Quiet source recordings need headroom normalization before the user's low
            // menu volume is applied. Bound gain to avoid amplifying near-silent noise.
            var gain = Math.Min(8, 0.8f / peak);
            for (var i = 0; i < samples.Length; i++) samples[i] *= gain;
            return samples;
        }
        internal static float[] Prepare(float[] samples, int channels, int rate, float seconds)
        {
            if (samples == null) throw new ArgumentNullException(nameof(samples));
            if (channels < 1 || channels > 2 || rate < 1 || samples.Length % channels != 0
                || float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0)
                throw new ArgumentException("Invalid loop audio format.");
            var frames = samples.Length / channels;
            var overlap = (int)Math.Min(frames / 3, Math.Round(rate * (double)seconds));
            if (overlap < 2) return (float[])samples.Clone();
            var output = new float[(frames - overlap) * channels];
            var body = frames - overlap * 2;
            Array.Copy(samples, overlap * channels, output, 0, body * channels);
            // Rotate the loop to start after the overlapped head. Both ends of the mix
            // then meet their neighboring source samples instead of cutting tail to head.
            for (var i = 0; i < overlap; i++)
            {
                var blend = i / (float)(overlap - 1);
                blend = blend * blend * (3 - 2 * blend);
                for (var channel = 0; channel < channels; channel++)
                    output[(body + i) * channels + channel] =
                        samples[(frames - overlap + i) * channels + channel] * (1 - blend)
                        + samples[i * channels + channel] * blend;
            }
            return output;
        }
    }
}
