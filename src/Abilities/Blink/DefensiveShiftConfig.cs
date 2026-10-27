using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Blink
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
        internal ConfigEntry<float> PassiveDefensiveShiftCooldown { get; }
        internal ConfigEntry<float> PassiveDefensiveShiftEitrReserveMinSkill { get; }
        internal ConfigEntry<float> PassiveDefensiveShiftEitrReserveMaxSkill { get; }
        internal ConfigEntry<int> PassiveDefensiveShiftUnlockCost { get; }
        internal DefensiveShiftConfig(ConfigFile config)
        {
            ActiveDefensiveShiftEnabled = ConfigBindings.Server(config, "Blink", nameof(ActiveDefensiveShiftEnabled), true, new ConfigDescription("Enable the learned active defensive modifier."));
            ActiveDefensiveShiftDistance = Float(config, nameof(ActiveDefensiveShiftDistance), 3, 0.5f, 10, "Maximum active defensive Shift range in metres. Searches for a safe landing within this range, with +/-1 metre lateral and height tolerance; does not scale with skill.");
            ActiveDefensiveShiftEitrCostMinSkill = Float(config, nameof(ActiveDefensiveShiftEitrCostMinSkill), 10, 0, 1000, "Active dodge Eitr cost at skill 0.");
            ActiveDefensiveShiftEitrCostMaxSkill = Float(config, nameof(ActiveDefensiveShiftEitrCostMaxSkill), 5, 0, 1000, "Active dodge Eitr cost at skill 100.");
            ActiveDefensiveShiftUnlockCost = Cost(config, nameof(ActiveDefensiveShiftUnlockCost));
            PassiveDefensiveShiftEnabled = ConfigBindings.Server(config, "Blink", nameof(PassiveDefensiveShiftEnabled), true, new ConfigDescription("Enable the learned passive defensive modifier."));
            PassiveDefensiveShiftMinDistance = Float(config, nameof(PassiveDefensiveShiftMinDistance), 2, 0.5f, 10, "Minimum passive escape distance in metres.");
            PassiveDefensiveShiftMaxDistance = Float(config, nameof(PassiveDefensiveShiftMaxDistance), 3, 0.5f, 10, "Maximum passive escape distance, at least the minimum.");
            PassiveDefensiveShiftCooldown = Float(config, nameof(PassiveDefensiveShiftCooldown), 15, 0, 600, "Cooldown after a successful passive escape in seconds.");
            PassiveDefensiveShiftEitrReserveMinSkill = Float(config, nameof(PassiveDefensiveShiftEitrReserveMinSkill), 30, 0, 1000, "Maximum Eitr reserved at skill 0.");
            PassiveDefensiveShiftEitrReserveMaxSkill = Float(config, nameof(PassiveDefensiveShiftEitrReserveMaxSkill), 20, 0, 1000, "Maximum Eitr reserved at skill 100.");
            PassiveDefensiveShiftUnlockCost = Cost(config, nameof(PassiveDefensiveShiftUnlockCost));
        }
        private static ConfigEntry<float> Float(ConfigFile config, string name, float value, float min, float max, string description) =>
            ConfigBindings.Server(config, "Blink", name, value, new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));
        private static ConfigEntry<int> Cost(ConfigFile config, string name) =>
            ConfigBindings.Server(config, "Blink", name, 5, new ConfigDescription("Shift Rune Hides consumed once to learn this modifier.", new AcceptableValueRange<int>(1, 100)));
    }
    internal static class DefensiveShiftIds
    {
        internal const string Active = "activeDefensiveShift";
        internal const string Passive = "passiveDefensiveShift";
        internal const string ActiveName = "$us_active_defensive_shift";
        internal const string PassiveName = "$us_passive_defensive_shift";
        internal const string ActiveDescription = "$us_active_defensive_shift_description";
        internal const string PassiveDescription = "$us_passive_defensive_shift_description";
        internal const string EffectsRpc = "reddeq.utility_sorcery.defensive_shift_fx";
        internal const string IndicatorStateKey = "reddeq.utility_sorcery.passive_shift_indicator";
        internal const string CooldownKey = "reddeq.utility_sorcery.defensive_shift_ready";
        internal const string ImmunityUntilKey = "reddeq.utility_sorcery.defensive_shift_immunity_until";
    }
}
