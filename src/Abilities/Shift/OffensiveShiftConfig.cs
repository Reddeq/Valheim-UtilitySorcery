using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal sealed class OffensiveShiftConfig
    {
        internal ConfigEntry<bool> Enabled { get; }
        internal ConfigEntry<bool> TargetingEnabled { get; }
        internal ConfigEntry<int> UnlockCost { get; }
        internal ConfigEntry<float> BehindDistance { get; }
        internal ConfigEntry<float> BuffDuration { get; }
        internal ConfigEntry<float> DamageBonusAtSkill0 { get; }
        internal ConfigEntry<float> DamageBonusAtSkill100 { get; }
        internal float Bonus(float skill) => AbilityBalance.Calculate(AbilityIds.Shift, ModifierIds.OffensiveShift, 1, skill).DamageBonusPercent;
        internal OffensiveShiftConfig(ConfigFile file)
        {
            BuffDuration = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftBuffDuration", 3f,
                new ConfigDescription("Seconds to use one melee attack after a successful rear teleport.", new AcceptableValueRange<float>(0.1f, 30)));
            DamageBonusAtSkill0 = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftDamageBonusAtSkill0", 10f,
                new ConfigDescription("Bonus melee damage percent at Shift skill 0.", new AcceptableValueRange<float>(0, 200)));
            DamageBonusAtSkill100 = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftDamageBonusAtSkill100", 25f,
                new ConfigDescription("Bonus melee damage percent at Shift skill 100.", new AcceptableValueRange<float>(0, 200)));
            Enabled = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftEnabled", true, new ConfigDescription("Enable the learned Offensive Shift modifier."));
            TargetingEnabled = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftTargetingEnabled", true, new ConfigDescription("Use the character directly under the crosshair; otherwise use ordinary Shift."));
            UnlockCost = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftUnlockCost", 5,
                new ConfigDescription("Trembling Dust consumed once to learn Offensive Shift.", new AcceptableValueRange<int>(1, 100)));
            BehindDistance = ConfigBindings.Server(file, SorceryConfigSections.Shift, "OffensiveShiftBehindDistance", 1.5f,
                new ConfigDescription("Distance behind the rear collider boundary, not the character centre.", new AcceptableValueRange<float>(0.5f, 4)));
        }
    }
}
