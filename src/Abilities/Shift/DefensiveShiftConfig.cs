using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal sealed class DefensiveShiftConfig
    {
        internal ConfigEntry<bool> ActiveDefensiveShiftEnabled { get; }
        internal ConfigEntry<float> ActiveDefensiveShiftDistance { get; }
        internal ConfigEntry<float> ActiveDefensiveShiftEitrCostMinSkill { get; }
        internal ConfigEntry<float> ActiveDefensiveShiftEitrCostMaxSkill { get; }
        internal ConfigEntry<int> ActiveDefensiveShiftUnlockCost { get; }
        internal ConfigEntry<bool> PassiveDefensiveShiftEnabled { get; }
        internal ConfigEntry<float> PassiveDefensiveShiftMinDistance { get; }
        internal ConfigEntry<float> PassiveDefensiveShiftMaxDistance { get; }
        internal ConfigEntry<float> PassiveDefensiveShiftCooldownMinSkill { get; }
        internal ConfigEntry<float> PassiveDefensiveShiftCooldownMaxSkill { get; }
        internal ConfigEntry<float> PassiveDefensiveShiftEitrReserve { get; }
        internal ConfigEntry<int> PassiveDefensiveShiftUnlockCost { get; }
        internal DefensiveShiftConfig(ConfigFile config)
        {
            ActiveDefensiveShiftEnabled = ConfigBindings.Server(config, SorceryConfigSections.Shift, nameof(ActiveDefensiveShiftEnabled), true, new ConfigDescription("Enable the learned active defensive modifier."));
            ActiveDefensiveShiftDistance = Float(config, nameof(ActiveDefensiveShiftDistance), 3, 0.5f, 10, "Maximum active defensive Shift range in metres. Searches for a safe landing within this range, with +/-1 metre lateral and height tolerance; does not scale with skill.");
            ActiveDefensiveShiftEitrCostMinSkill = Float(config, nameof(ActiveDefensiveShiftEitrCostMinSkill), 10, 0, 1000, "Active dodge Eitr cost at skill 0.");
            ActiveDefensiveShiftEitrCostMaxSkill = Float(config, nameof(ActiveDefensiveShiftEitrCostMaxSkill), 5, 0, 1000, "Active dodge Eitr cost at skill 100.");
            ActiveDefensiveShiftUnlockCost = Cost(config, nameof(ActiveDefensiveShiftUnlockCost));
            PassiveDefensiveShiftEnabled = ConfigBindings.Server(config, SorceryConfigSections.Shift, nameof(PassiveDefensiveShiftEnabled), true, new ConfigDescription("Enable the learned passive defensive modifier."));
            PassiveDefensiveShiftMinDistance = Float(config, nameof(PassiveDefensiveShiftMinDistance), 2, 0.5f, 10, "Minimum passive escape distance in metres.");
            PassiveDefensiveShiftMaxDistance = Float(config, nameof(PassiveDefensiveShiftMaxDistance), 3, 0.5f, 10, "Maximum passive escape distance, at least the minimum.");
            // New keys deliberately replace the old skill-dependent reserve and fixed cooldown.
            // Existing character data and saved cooldown deadlines remain compatible.
            PassiveDefensiveShiftCooldownMinSkill = Float(config, nameof(PassiveDefensiveShiftCooldownMinSkill), 20, 0, 600, "Passive escape cooldown in seconds at Shift skill 0; captured on activation.");
            PassiveDefensiveShiftCooldownMaxSkill = Float(config, nameof(PassiveDefensiveShiftCooldownMaxSkill), 10, 0, 600, "Passive escape cooldown in seconds at Shift skill 100.");
            PassiveDefensiveShiftEitrReserve = Float(config, nameof(PassiveDefensiveShiftEitrReserve), 20, 0, 1000, "Maximum Eitr reserved regardless of skill level.");
            PassiveDefensiveShiftUnlockCost = Cost(config, nameof(PassiveDefensiveShiftUnlockCost));
        }
        internal float ActiveCost(float skill) => DefensiveShiftRules.Interpolate(skill,
            ActiveDefensiveShiftEitrCostMinSkill.Value, ActiveDefensiveShiftEitrCostMaxSkill.Value);

        internal float PassiveCooldown(float skill) => DefensiveShiftRules.Interpolate(skill,
            PassiveDefensiveShiftCooldownMinSkill.Value, PassiveDefensiveShiftCooldownMaxSkill.Value);

        private static ConfigEntry<float> Float(ConfigFile config, string name, float value, float min, float max, string description) =>
            ConfigBindings.Server(config, SorceryConfigSections.Shift, name, value, new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));
        private static ConfigEntry<int> Cost(ConfigFile config, string name) =>
            ConfigBindings.Server(config, SorceryConfigSections.Shift, name, 5, new ConfigDescription("Trembling Dust consumed once to learn this modifier.", new AcceptableValueRange<int>(1, 100)));
    }
}
