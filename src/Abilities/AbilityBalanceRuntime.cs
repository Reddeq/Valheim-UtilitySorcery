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
        private static LevelProgressionRules rules;
        internal static int MaximumPower => rules?.ModifierLimit.Value ?? 100;
        internal static float Skill(Player player, string ability) => skills.GetLevel(player, ability);
        internal static int AbilityLimit => rules?.AbilityLimit.Value ?? 100;
        internal static void Initialize(SorceryPersistence persistence, SkillService skillService, LevelProgressionRules progressionRules)
        { progression = persistence; skills = skillService; rules = progressionRules; }
        internal static int Power(Player player, string ability, string modifier = null) => Math.Max(1, Math.Min(
            modifier == null ? rules.AbilityLimit.Value : modifier == Core.ModifierIds.AirShift ? 1 : rules.ModifierLimit.Value,
            progression.Power(player, ability, modifier)));
        internal static AbilityValues Get(Player player, string ability, string modifier = null) =>
            AbilityBalance.Calculate(ability, modifier, Power(player, ability, modifier), skills.GetLevel(player, ability));
        internal static AbilityValues Offensive(Player player) => AbilityBalance.Offensive(Power(player, Core.AbilityIds.Shift),
            Power(player, Core.AbilityIds.Shift, Core.ModifierIds.OffensiveShift), skills.GetLevel(player, Core.AbilityIds.Shift));
        internal static void Shutdown() { progression = null; skills = null; rules = null; }
    }
}
