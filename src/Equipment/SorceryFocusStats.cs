using System;

namespace ReddeqsUtilitySorcery.Equipment
{
    public readonly struct SorceryFocusStats
    {
        public float MaxEitrBonus { get; }
        public SorceryFocusStats(float maxEitrBonus)
        {
            if (float.IsNaN(maxEitrBonus) || float.IsInfinity(maxEitrBonus) || maxEitrBonus < 0f)
                throw new ArgumentOutOfRangeException(nameof(maxEitrBonus));
            MaxEitrBonus = maxEitrBonus;
        }
    }
}
