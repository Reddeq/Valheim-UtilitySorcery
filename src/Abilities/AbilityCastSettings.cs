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
        public float EitrCost { get; }
        public float Cooldown { get; }
        public float SkillGain { get; }
        public AbilityCastSettings(float eitrCost, float cooldown, float skillGain)
        {
            if (!Valid(eitrCost) || !Valid(cooldown) || !Valid(skillGain))
                throw new ArgumentOutOfRangeException(nameof(eitrCost), "Cast settings must be finite and non-negative.");
            EitrCost = eitrCost;
            Cooldown = cooldown;
            SkillGain = skillGain;
        }
        private static bool Valid(float value) => value >= 0 && !float.IsInfinity(value);
    }
}
