namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    public static class BlinkSurfacePolicy
    {
        public static bool IsSuitable(bool allowAir, float aimVertical, float originFeetHeight,
            float supportHeight, float contactMargin)
        {
            // With Air Blink, looking upward expresses ascent. Searching back toward
            // the caster must not turn that request into a landing on the same ground.
            // Elevated supports still win over air; contact margin excludes floor jitter.
            return !allowAir || aimVertical <= 0f || supportHeight > originFeetHeight + contactMargin;
        }
    }
}
