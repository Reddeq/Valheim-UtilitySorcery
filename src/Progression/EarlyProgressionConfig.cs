using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Progression
{
    internal sealed class EarlyProgressionConfig
    {
        internal readonly ConfigEntry<bool> ResourceRequirementsEnabled;
        internal readonly ConfigEntry<int> ShiftCost, AirShiftCost;
        internal readonly ConfigEntry<float> FoodEitr, FoodHealth, FoodStamina, FoodDuration;
        internal EarlyProgressionConfig(ConfigFile file)
        {
            ResourceRequirementsEnabled = ConfigBindings.Server(file, SorceryConfigSections.Progression, "ResourceRequirementsEnabled", true, "Enable item-based learning. Disabling locks resource unlocks; it never makes them free.");
            ShiftCost = ConfigBindings.Server(file, SorceryConfigSections.Progression, "ShiftTremblingDustCost", 1, new ConfigDescription("Trembling Dust consumed to learn Shift.", new AcceptableValueRange<int>(1, 100)));
            AirShiftCost = ConfigBindings.Server(file, SorceryConfigSections.Progression, "AirShiftTremblingDustCost", 3, new ConfigDescription("Trembling Dust consumed to learn Air Shift.", new AcceptableValueRange<int>(1, 100)));
            FoodEitr = Food(file, "TremblingNeckTailEitr", 15, 0, 30);
            FoodHealth = Food(file, "TremblingNeckTailHealth", 35, 1, 50);
            FoodStamina = Food(file, "TremblingNeckTailStamina", 12, 1, 30);
            FoodDuration = Food(file, "TremblingNeckTailDuration", 1200, 60, 3600);
        }
        private static ConfigEntry<float> Food(ConfigFile file, string key, float value, float min, float max) =>
            ConfigBindings.Server(file, SorceryConfigSections.Food, key, value, new ConfigDescription("Native food stat; refreshes the registered food template on reload.", new AcceptableValueRange<float>(min, max)));
    }
}
