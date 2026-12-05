using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Authored gameplay defaults; not exposed as configuration entries.
    internal sealed class ImpulseConfig
    {
        internal readonly TuningValue<bool> Enabled = new TuningValue<bool>(true);
        internal readonly TuningValue<float> SkillGain = new TuningValue<float>(1f);
        internal readonly TuningValue<int> UnlockCost = new TuningValue<int>(5);
        internal readonly ConfigEntry<bool> DebugLogging;

        internal ImpulseConfig(ConfigFile file)
        {
            DebugLogging = ConfigBindings.DebugLogging(file);
        }
    }
}
