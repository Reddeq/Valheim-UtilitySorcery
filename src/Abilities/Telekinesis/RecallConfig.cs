using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Authored gameplay defaults; not exposed as configuration entries.
    internal sealed class RecallConfig
    {
        internal readonly TuningValue<bool> Enabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> EnableVfx = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> InventoryQuickThrowRecallEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<float> ReturnDelay = new TuningValue<float>(0.5f);
        internal readonly TuningValue<float> SkillGain = new TuningValue<float>(1f);
        internal readonly TuningValue<float> CatchDistance = new TuningValue<float>(1.5f);
        internal readonly TuningValue<int> UnlockCost = new TuningValue<int>(5);
        internal readonly ConfigEntry<bool> DebugLogging;

        internal RecallConfig(ConfigFile file)
        {
            DebugLogging = ConfigBindings.DebugLogging(file);
        }
    }
}
