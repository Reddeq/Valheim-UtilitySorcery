using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal sealed class DefensiveShiftConfig
    {
        internal ConfigEntry<bool> ActiveDefensiveShiftEnabled { get; }
        internal ConfigEntry<float> ActiveDefensiveShiftDistance { get; }

        internal ConfigEntry<int> ActiveDefensiveShiftUnlockCost { get; }
        internal ConfigEntry<bool> PassiveDefensiveShiftEnabled { get; }
        internal ConfigEntry<float> PassiveDefensiveShiftMinDistance { get; }
        internal ConfigEntry<float> PassiveDefensiveShiftMaxDistance { get; }

        internal ConfigEntry<int> PassiveDefensiveShiftUnlockCost { get; }
        internal DefensiveShiftConfig(ConfigFile config)
        {
            ActiveDefensiveShiftEnabled = ConfigBindings.Server(config, SorceryConfigSections.Shift, nameof(ActiveDefensiveShiftEnabled), true, new ConfigDescription("Enable the learned active defensive modifier."));
            ActiveDefensiveShiftDistance = Float(config, nameof(ActiveDefensiveShiftDistance), 3, 0.5f, 10, "Maximum active defensive Shift range in metres. Searches for a safe landing within this range, with +/-1 metre lateral and height tolerance; does not scale with skill.");
            ActiveDefensiveShiftUnlockCost = Cost(config, nameof(ActiveDefensiveShiftUnlockCost));
            PassiveDefensiveShiftEnabled = ConfigBindings.Server(config, SorceryConfigSections.Shift, nameof(PassiveDefensiveShiftEnabled), true, new ConfigDescription("Enable the learned passive defensive modifier."));
            PassiveDefensiveShiftMinDistance = Float(config, nameof(PassiveDefensiveShiftMinDistance), 2, 0.5f, 10, "Preferred minimum passive escape distance in metres; shorter safe escapes are allowed when confined.");
            PassiveDefensiveShiftMaxDistance = Float(config, nameof(PassiveDefensiveShiftMaxDistance), 3, 0.5f, 10, "Maximum passive escape distance, at least the minimum.");
            PassiveDefensiveShiftUnlockCost = Cost(config, nameof(PassiveDefensiveShiftUnlockCost));
        }


        private static ConfigEntry<float> Float(ConfigFile config, string name, float value, float min, float max, string description) =>
            ConfigBindings.Server(config, SorceryConfigSections.Shift, name, value, new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));
        private static ConfigEntry<int> Cost(ConfigFile config, string name) =>
            ConfigBindings.Server(config, SorceryConfigSections.Shift, name, 5, new ConfigDescription("Trembling Dust consumed once to learn this modifier.", new AcceptableValueRange<int>(1, 100)));
    }
}
