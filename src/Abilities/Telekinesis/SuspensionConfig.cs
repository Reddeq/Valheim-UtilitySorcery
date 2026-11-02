using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class SuspensionConfig
    {
        internal readonly ConfigEntry<bool> Enabled;
        internal readonly ConfigEntry<int> UnlockCost;
        internal readonly ConfigEntry<float> EitrReservePerObject, ActivationHoldSeconds,
            OutOfRangeTimeoutSeconds, OutOfRangeWarningInterval, AimToleranceDegrees;

        internal SuspensionConfig(ConfigFile file)
        {
            const string section = SorceryConfigSections.Suspension;
            Enabled = ConfigBindings.Server(file, section, "Enabled", true, "Enable Suspension.");
            UnlockCost = ConfigBindings.Server(file, section, "UnlockCost", 5,
                new ConfigDescription("Weightless Dust required to learn Suspension.", new AcceptableValueRange<int>(1, 100)));
            EitrReservePerObject = Bind(file, "EitrReservePerObject", 30, 1, 1000, "Maximum Eitr reserved per suspended object; applied after other passive reserves.");
            ActivationHoldSeconds = Bind(file, "ActivationHoldSeconds", 0.7f, 0.1f, 5, "Ability key hold duration in seconds.");
            OutOfRangeTimeoutSeconds = Bind(file, "OutOfRangeTimeoutSeconds", 10, 1, 60, "Continuous time outside Telekinesis range before release.");
            OutOfRangeWarningInterval = Bind(file, "OutOfRangeWarningInterval", 1, 1, 60, "Minimum interval between shared range warnings.");
            AimToleranceDegrees = Bind(file, "AimToleranceDegrees", 6, 0, 20, "Selection tolerance around visible object surfaces.");
        }

        private static ConfigEntry<float> Bind(ConfigFile file, string key, float value, float min, float max, string description) =>
            ConfigBindings.Server(file, SorceryConfigSections.Suspension, key, value,
                new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));
    }
}
