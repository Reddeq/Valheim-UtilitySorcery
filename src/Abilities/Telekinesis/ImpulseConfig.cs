using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class ImpulseConfig
    {
        internal readonly ConfigEntry<bool> Enabled, DebugLogging;
        internal readonly ConfigEntry<float> SkillGain;
        internal readonly ConfigEntry<int> UnlockCost;

        private static ConfigEntry<float> Balance(ConfigFile file, string key, float value, float max) =>
            ConfigBindings.Server(file, SorceryConfigSections.Impulse, key, value,
                new ConfigDescription("Native XP per committed enhancement.", new AcceptableValueRange<float>(0, max)));

        internal ImpulseConfig(ConfigFile file)
        {
            var section = SorceryConfigSections.Impulse;
            Enabled = ConfigBindings.Server(file, section, "Enabled", true, "Enable the learned Telekinesis Impulse modifier.");
            SkillGain = Balance(file, "SkillGain", 1, 100);
            UnlockCost = ConfigBindings.Server(file, section, "UnlockCost", 5,
                new ConfigDescription("Weightless Dust consumed to learn Impulse.", new AcceptableValueRange<int>(1, 100)));
            DebugLogging = file.Bind(section, "DebugLogging", false, "Log Impulse classification and transaction failures locally; no player popups.");
        }
    }
}
