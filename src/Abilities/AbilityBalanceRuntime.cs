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
        internal const int MaximumPower = 100; // Legacy wire envelope; power is always zero.
        internal static float Skill(Player player, string ability) => skills.GetLevel(player, ability);
        internal static int LearnedLevel(Player player, string ability, string modifier = null) => progression.LearnedLevel(player, ability, modifier) >= 0 ? 0 : -1;
        internal static void Initialize(SorceryPersistence persistence, SkillService skillService)
        { progression = persistence; skills = skillService; }
        internal static bool CreatureForceAvailable(Player player, string modifier) => progression != null
            && progression.IsAwakened(player) && progression.SelectedAbility(player) == Core.AbilityIds.Telekinesis
            && progression.ModifierEnabled(player, Core.AbilityIds.Telekinesis, modifier);
        internal static int Power(Player player, string ability, string modifier = null) => 0; // Retained until wire consumers are simplified.
        internal static AbilityValues Get(Player player, string ability, string modifier = null) =>
            AbilityBalance.Calculate(ability, modifier, Power(player, ability, modifier), skills.GetLevel(player, ability),
                Telekinesis.TelekinesisNetworkManager.Current?.Config.BaseThrowPower.Value ?? 18);
        internal static AbilityValues Offensive(Player player) => AbilityBalance.Offensive(Power(player, Core.AbilityIds.Shift),
            Power(player, Core.AbilityIds.Shift, Core.ModifierIds.OffensiveShift), skills.GetLevel(player, Core.AbilityIds.Shift));
        internal static void Shutdown() { progression = null; skills = null; }
    }
}
