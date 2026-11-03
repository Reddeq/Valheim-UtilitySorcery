using System;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Skills;

namespace ReddeqsUtilitySorcery.Abilities
{
    // Shared owner-side lookup. Remote physics uses server-validated snapshots;
    // it must never read another character's local progression.
    internal static class AbilityBalanceRuntime
    {
        private static SorceryPersistence progression;
        private static SkillService skills;
        internal static int MaximumPower = 100; // Temporary technical limit; configured by progression rules.
        internal static void Initialize(SorceryPersistence persistence, SkillService skillService)
        { progression = persistence; skills = skillService; }
        internal static int Power(Player player, string ability, string modifier = null) => Math.Max(1, Math.Min(MaximumPower, progression.Power(player, ability, modifier)));
        internal static AbilityValues Get(Player player, string ability, string modifier = null) =>
            AbilityBalance.Calculate(ability, modifier, Power(player, ability, modifier), skills.GetLevel(player, ability));
        internal static AbilityValues Offensive(Player player) => AbilityBalance.Offensive(Power(player, Core.AbilityIds.Shift),
            Power(player, Core.AbilityIds.Shift, Core.ModifierIds.OffensiveShift), skills.GetLevel(player, Core.AbilityIds.Shift));
        internal static void Shutdown() { progression = null; skills = null; }
    }
}
