using System;
using ReddeqsUtilitySorcery.Audio;

namespace ReddeqsUtilitySorcery.Creatures
{
    internal static class RunicBearAmbient
    {
        internal const int SampleRate = 24000;
        internal const float DeerPlaybackRate = 0.75f;
        // Resample once at initialization: 25% slower and about five semitones lower.
        // Keep the source recording untouched and create a separately owned bear clip.
        internal static float[] LowerDeer(Pcm16AudioData pcm)
        {
            var frames = pcm.Samples.Length / pcm.Channels;
            var outputFrames = (int)Math.Ceiling(frames / (double)DeerPlaybackRate);
            var result = new float[outputFrames * pcm.Channels];
            for (var frame = 0; frame < outputFrames; frame++)
            {
                var position = frame * (double)DeerPlaybackRate;
                var a = Math.Min(frames - 1, (int)position);
                var b = (a + 1) % frames;
                var blend = (float)(position - a);
                for (var channel = 0; channel < pcm.Channels; channel++)
                    result[frame * pcm.Channels + channel] = pcm.Samples[a * pcm.Channels + channel] * (1 - blend)
                        + pcm.Samples[b * pcm.Channels + channel] * blend;
            }
            return result;
        }
        // Integer cycles over four seconds give a seamless, gently pulsing low hum.
        // Generated once per registry initialization; observers share this mono clip.
        internal static float[] CreateSamples()
        {
            var samples = new float[SampleRate * 4];
            for (var i = 0; i < samples.Length; i++)
            {
                var t = i / (double)SampleRate;
                var pulse = 0.78 + 0.22 * Math.Cos(2 * Math.PI * 0.5 * t);
                samples[i] = (float)(pulse * (0.30 * Math.Sin(2 * Math.PI * 55 * t)
                    + 0.12 * Math.Sin(2 * Math.PI * 82.5 * t) + 0.06 * Math.Sin(2 * Math.PI * 110 * t)));
            }
            return samples;
        }
    }

    // Retain the receipt after cancellation/ownership changes so delayed states cannot
    // restart a closed ring. A late observer reconstructs the hum, not an old impulse.
    internal sealed class RunicBearRingSoundState
    {
        private long latest;
        private bool closed, launched;
        internal bool Observe(long id, int phase, double launch, double now)
        {
            if (id < latest || id == latest && closed) return false;
            if (id > latest)
            {
                latest = id; closed = false;
                launched = phase == 2 && now > launch + 0.5;
            }
            if (phase == 0) { Close(); return false; }
            return true;
        }
        internal bool Launch(int phase, double at, double now)
        {
            if (closed || launched || phase != 2 || now < at) return false;
            launched = true;
            return now <= at + 0.5;
        }
        internal void Close() { closed = true; }
    }
}
