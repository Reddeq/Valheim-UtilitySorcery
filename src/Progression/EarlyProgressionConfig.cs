using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Progression
{
    internal sealed class EarlyProgressionConfig
    {
        internal readonly ConfigEntry<bool> ResourceRequirementsEnabled;
        internal readonly ConfigEntry<int> BlinkCost, AirBlinkCost;
        internal readonly ConfigEntry<string> RuneHideStation;
        internal readonly ConfigEntry<float> FoodEitr, FoodHealth, FoodStamina, FoodDuration;
        internal EarlyProgressionConfig(ConfigFile file)
        {
            ResourceRequirementsEnabled = ConfigBindings.Server(file, "Progression", "ResourceRequirementsEnabled", true, "Enable item-based learning. Disabling locks resource unlocks; it never makes them free.");
            BlinkCost = ConfigBindings.Server(file, "Progression", "BlinkRuneHideCost", 1, new ConfigDescription("Rune hides consumed to learn Blink.", new AcceptableValueRange<int>(1, 100)));
            AirBlinkCost = ConfigBindings.Server(file, "Progression", "AirBlinkRuneHideCost", 3, new ConfigDescription("Rune hides consumed to learn Air Blink.", new AcceptableValueRange<int>(1, 100)));
            RuneHideStation = ConfigBindings.Server(file, "Progression", "RuneHideCraftingStation", "piece_workbench", "Crafting station prefab. Restart required.");
            FoodEitr = Food(file, "RunicVenisonEitr", 15, 0, 30);
            FoodHealth = Food(file, "RunicVenisonHealth", 35, 1, 50);
            FoodStamina = Food(file, "RunicVenisonStamina", 12, 1, 30);
            FoodDuration = Food(file, "RunicVenisonDuration", 1200, 60, 3600);
        }
        private static ConfigEntry<float> Food(ConfigFile file, string key, float value, float min, float max) =>
            ConfigBindings.Server(file, "Food", key, value, new ConfigDescription("Native food stat; refreshes the registered food template on reload.", new AcceptableValueRange<float>(min, max)));
    }
    internal static class EarlyProgressionIds
    {
        internal const string AmbientSound = "runic_deer_ambient";
        internal const string BlinkSound = "runic_deer_blink";
        internal const string AmbientResource = "ReddeqsUtilitySorcery.Assets.runic_deer_ambient.wav";
        internal const string BlinkResource = "ReddeqsUtilitySorcery.Assets.runic_deer_blink.wav";
    }
}
