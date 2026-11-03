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
        internal const int MaximumPower = SorceryProgression.MaximumElementLevel;
        internal static float Skill(Player player, string ability) => skills.GetLevel(player, ability);
        internal static int LearnedLevel(Player player, string ability, string modifier = null) => progression.LearnedLevel(player, ability, modifier);
        internal const int AbilityLimit = SorceryProgression.MaximumElementLevel;
        internal static void Initialize(SorceryPersistence persistence, SkillService skillService, LevelProgressionRules progressionRules)
        { progression = persistence; skills = skillService; }
        internal static int Power(Player player, string ability, string modifier = null) => Math.Max(0, Math.Min(
            modifier == Core.ModifierIds.AirShift ? 0 : MaximumPower,
            progression.Power(player, ability, modifier)));
        internal static AbilityValues Get(Player player, string ability, string modifier = null) =>
            AbilityBalance.Calculate(ability, modifier, Power(player, ability, modifier), skills.GetLevel(player, ability),
                Telekinesis.TelekinesisNetworkManager.Current?.Config.BaseThrowPower.Value ?? 18);
        internal static AbilityValues Offensive(Player player) => AbilityBalance.Offensive(Power(player, Core.AbilityIds.Shift),
            Power(player, Core.AbilityIds.Shift, Core.ModifierIds.OffensiveShift), skills.GetLevel(player, Core.AbilityIds.Shift));
        internal static void Shutdown() { progression = null; skills = null; }
    }
}
