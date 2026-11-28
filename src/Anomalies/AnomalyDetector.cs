using System;
using ReddeqsUtilitySorcery.Localization;

namespace ReddeqsUtilitySorcery.Anomalies
{
    internal enum AnomalyDetectorMode { Both = 0, Visual = 1, Audio = 2, Off = 3 }

    internal static class AnomalyDetector
    {
        internal static AnomalyDetectorMode Mode(int value) =>
            value >= 0 && value <= 3 ? (AnomalyDetectorMode)value : AnomalyDetectorMode.Both;
        internal static AnomalyDetectorMode Next(AnomalyDetectorMode mode) => Mode(((int)mode + 1) % 4);
        internal static bool Visual(AnomalyDetectorMode mode) => mode == AnomalyDetectorMode.Both || mode == AnomalyDetectorMode.Visual;
        internal static bool Audio(AnomalyDetectorMode mode) => mode == AnomalyDetectorMode.Both || mode == AnomalyDetectorMode.Audio;
        internal const float Radius = 100f;
        internal static bool Active(AnomalyDetectorMode mode,float distance,bool announced,bool suppressed) =>
            announced && !suppressed && mode!=AnomalyDetectorMode.Off && distance>=0f && distance<=Radius;
        internal static float Interval(float distance)
        {
            float t = Math.Max(0f, Math.Min(1f, distance / Radius));
            return .22f + 2.78f * t * t;
        }
        internal static string Label(AnomalyDetectorMode mode)
        {
            switch (mode)
            {
                case AnomalyDetectorMode.Visual: return SorceryLocalizationKeys.UI.AnomalyDetectorVisual;
                case AnomalyDetectorMode.Audio: return SorceryLocalizationKeys.UI.AnomalyDetectorAudio;
                case AnomalyDetectorMode.Off: return SorceryLocalizationKeys.UI.AnomalyDetectorOff;
                default: return SorceryLocalizationKeys.UI.AnomalyDetectorBoth;
            }
        }
        // Original crystalline single ping. Short enough for the minimum period.
        internal static float[] Ping()
        {
            const int rate = 24000;
            var samples = new float[rate * 16 / 100];
            for (int i = 0; i < samples.Length; i++)
            {
                double t = i / (double)rate;
                double envelope = Math.Min(1, t / .006) * Math.Exp(-25 * t)
                    * Math.Min(1, (samples.Length - 1 - i) / 240.0);
                double phase = 2 * Math.PI * (880 * t - 130 * t * t);
                samples[i] = (float)(envelope * (.65 * Math.Sin(phase)
                    + .18 * Math.Sin(2.01 * phase) * Math.Exp(-18 * t)
                    + .07 * Math.Sin(3.12 * phase) * Math.Exp(-40 * t)));
            }
            return samples;
        }
    }
}
