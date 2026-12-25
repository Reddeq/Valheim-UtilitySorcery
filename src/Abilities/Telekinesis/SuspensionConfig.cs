using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Authored gameplay defaults; not exposed as configuration entries.
    internal sealed class SuspensionConfig
    {
        internal readonly TuningValue<bool> Enabled = new TuningValue<bool>(true);
        internal readonly TuningValue<float> ActivationHoldSeconds = new TuningValue<float>(0.7f);
        internal readonly TuningValue<float> OutOfRangeTimeoutSeconds = new TuningValue<float>(10f);
        internal readonly TuningValue<float> OutOfRangeWarningInterval = new TuningValue<float>(1f);
        internal readonly TuningValue<float> AimToleranceDegrees = new TuningValue<float>(6f);
        internal readonly TuningValue<int> UnlockCost = new TuningValue<int>(5);

        internal SuspensionConfig(ConfigFile file)
        {
        }
    }
}
