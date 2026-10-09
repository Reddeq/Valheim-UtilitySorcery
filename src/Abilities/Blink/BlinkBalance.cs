using System;

namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    public static class BlinkBalance
    {
        public static float Interpolate(float level, float atZero, float atHundred)
        {
            if (float.IsNaN(level) || float.IsInfinity(level))
                throw new ArgumentOutOfRangeException(nameof(level));
            if (float.IsNaN(atZero) || float.IsInfinity(atZero) || atZero < 0f
                || float.IsNaN(atHundred) || float.IsInfinity(atHundred) || atHundred < 0f)
                throw new ArgumentOutOfRangeException(nameof(atZero));
            var t = Math.Max(0f, Math.Min(100f, level)) / 100f;
            return atZero + (atHundred - atZero) * t;
        }
    }
}
