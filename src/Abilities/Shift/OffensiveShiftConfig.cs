using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // Authored gameplay defaults; not exposed as configuration entries.
    internal sealed class OffensiveShiftConfig
    {
        internal readonly TuningValue<bool> Enabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> TargetingEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> AutoAttack = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> AttackMagnetism = new TuningValue<bool>(true);
        internal readonly TuningValue<float> BuffDuration = new TuningValue<float>(3f);
        internal readonly TuningValue<float> BehindDistance = new TuningValue<float>(0.6f);
        internal readonly TuningValue<float> AimHoldSeconds = new TuningValue<float>(0.25f);
        internal readonly TuningValue<float> AimAssistAngle = new TuningValue<float>(1.5f);
        internal readonly TuningValue<int> UnlockCost = new TuningValue<int>(5);

        internal OffensiveShiftConfig(ConfigFile file)
        {
        }
    }
}
