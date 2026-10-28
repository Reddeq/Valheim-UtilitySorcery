using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class ImpulseConfig
    {
        internal readonly ConfigEntry<bool> Enabled, DebugLogging;
        internal readonly ConfigEntry<float> EitrCost, VelocityMultiplier, DirectDamageMultiplier;
        internal readonly ConfigEntry<int> UnlockCost;

        internal ImpulseConfig(ConfigFile file)
        {
            var section = SorceryConfigSections.Impulse;
            Enabled = ConfigBindings.Server(file, section, "Enabled", true, "Enable the learned Telekinesis Impulse modifier.");
            EitrCost = ConfigBindings.Server(file, section, "EitrCost", 10f,
                new ConfigDescription("Eitr per enhanced projectile, before the world multiplier.", new AcceptableValueRange<float>(0, 1000)));
            VelocityMultiplier = ConfigBindings.Server(file, section, "VelocityMultiplier", 1.75f,
                new ConfigDescription("One-time launch velocity multiplier.", new AcceptableValueRange<float>(0, 10)));
            DirectDamageMultiplier = ConfigBindings.Server(file, section, "DirectDamageMultiplier", 1.5f,
                new ConfigDescription("Direct hit damage multiplier; poison, fire and spirit remain unchanged.", new AcceptableValueRange<float>(0, 10)));
            UnlockCost = ConfigBindings.Server(file, section, "UnlockCost", 5,
                new ConfigDescription("Telekinesis Rune Hides consumed to learn Impulse.", new AcceptableValueRange<int>(1, 100)));
            DebugLogging = file.Bind(section, "DebugLogging", false, "Log Impulse classification and transaction failures locally; no player popups.");
        }
    }
}
