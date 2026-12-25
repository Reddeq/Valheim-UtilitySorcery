using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // Authored gameplay defaults; not exposed as configuration entries.
    internal sealed class DefensiveShiftConfig
    {
        internal readonly TuningValue<bool> ActiveDefensiveShiftEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> PassiveDefensiveShiftEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<float> ActiveDefensiveShiftDistance = new TuningValue<float>(3f);
        internal readonly TuningValue<float> PassiveDefensiveShiftMinDistance = new TuningValue<float>(2f);
        internal readonly TuningValue<float> PassiveDefensiveShiftMaxDistance = new TuningValue<float>(3f);
        internal readonly TuningValue<int> ActiveDefensiveShiftUnlockCost = new TuningValue<int>(5);
        internal readonly TuningValue<int> PassiveDefensiveShiftUnlockCost = new TuningValue<int>(5);

        internal DefensiveShiftConfig(ConfigFile file)
        {
        }
    }
}
