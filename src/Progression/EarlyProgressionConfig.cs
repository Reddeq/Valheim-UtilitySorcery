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
        internal const string Antler = "US_EnchantedAntler";
        internal const string Claw = "US_RunicClaw";
        internal const string TelekinesisHide = "US_TelekinesisRuneHide";
        internal const string ClawName = "$us_runic_claw";
        internal const string ClawDescription = "$us_runic_claw_description";
        internal const string TelekinesisHideName = "$us_telekinesis_rune_hide";
        internal const string TelekinesisHideDescription = "$us_telekinesis_rune_hide_description";
        internal const string RuneHide = "US_BlinkRuneHide";
        internal const string Food = "US_RunicVenison";
        internal const string Deer = "US_RunicDeer";
        internal const string Learn = "$us_resource_learn";
        internal const string Missing = "$us_resource_missing";
        internal const string Awakened = "$us_awakened";
        internal const string DeerName = "$us_runic_deer";
        internal const string DeerDescription = "$us_runic_deer_description";
        internal const string AntlerName = "$us_enchanted_antler";
        internal const string AntlerDescription = "$us_enchanted_antler_description";
        internal const string HideName = "$us_blink_rune_hide";
        internal const string HideDescription = "$us_blink_rune_hide_description";
        internal const string FoodName = "$us_runic_venison";
        internal const string FoodDescription = "$us_runic_venison_description";
        internal const string DeerCommandHelp = "$us_deer_command_help";
        internal const string DeerCommandDenied = "$us_deer_command_denied";
        internal const string DeerCommandResult = "$us_deer_command_result";
        internal const string AmbientSound = "runic_deer_ambient";
        internal const string BlinkSound = "runic_deer_blink";
        internal const string AmbientResource = "ReddeqsUtilitySorcery.Assets.runic_deer_ambient.wav";
        internal const string BlinkResource = "ReddeqsUtilitySorcery.Assets.runic_deer_blink.wav";
    }
}
