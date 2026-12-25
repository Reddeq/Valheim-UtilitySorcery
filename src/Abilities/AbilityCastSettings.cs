using System;

namespace ReddeqsUtilitySorcery.Abilities
{
    // Optional policy keeps the original IUtilityAbility API usable by existing abilities.
    public interface IAbilityCastSettings
    {
        AbilityCastSettings GetCastSettings(AbilityContext context);
    }

    public readonly struct AbilityCastSettings
    {
        public float ConcentrationCost { get; }
        public float Cooldown { get; }
        public float SkillGain { get; }
        public AbilityCastSettings(float concentrationCost, float cooldown, float skillGain)
        {
            if (!Valid(concentrationCost) || !Valid(cooldown) || !Valid(skillGain))
                throw new ArgumentOutOfRangeException(nameof(concentrationCost), "Cast settings must be finite and non-negative.");
            ConcentrationCost = concentrationCost;
            Cooldown = cooldown;
            SkillGain = skillGain;
        }
        private static bool Valid(float value) => value >= 0 && !float.IsInfinity(value);
    }
}
