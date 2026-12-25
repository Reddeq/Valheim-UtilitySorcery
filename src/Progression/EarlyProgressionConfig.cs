using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Progression
{
    internal sealed class EarlyProgressionConfig
    {
        internal readonly TuningValue<bool> ResourceRequirementsEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<int> ShiftCost = new TuningValue<int>(1);
        internal readonly TuningValue<int> AirShiftCost = new TuningValue<int>(3);
        internal readonly TuningValue<float> FoodEitr = new TuningValue<float>(25f);
        internal readonly TuningValue<float> FoodHealth = new TuningValue<float>(25f);
        internal readonly TuningValue<float> FoodStamina = new TuningValue<float>(8f);
        internal readonly TuningValue<float> FoodDuration = new TuningValue<float>(1200f);
        internal EarlyProgressionConfig(ConfigFile file) { }
    }
}
