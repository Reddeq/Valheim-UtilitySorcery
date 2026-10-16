using BepInEx.Configuration;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamConfig
    {
        // Main builds retain saved-room compatibility and recovery only.
        // Dream development continues on codex/dreams; config must not re-enable it here.
        internal static bool RoomCreationEnabled => false;

        internal readonly ConfigEntry<bool> Enabled, Debug, RecipeEnabled;
        internal readonly ConfigEntry<float> Duration, Timeout, Size, Height, Spacing, BaseX, BaseZ;
        internal readonly ConfigEntry<int> Count;
        internal DreamConfig(ConfigFile file)
        {
            const string s = "Dream System";
            RecipeEnabled = Core.ConfigBindings.Server(file, s, "DreamPotionRecipeEnabled", false, "Enable the saved Dream Potion recipe. Development entry still requires admin and DreamDebugMode. Restart required.");
            Enabled = Core.ConfigBindings.Server(file, s, "DreamSystemEnabled", false, "Allow new dreams in development builds only. Main builds disable new dreams regardless of this setting. Recovery remains enabled.");
            Debug = Core.ConfigBindings.Server(file, s, "DreamDebugMode", false, "Server-authorized development entry and diagnostics.");
            Duration = Core.ConfigBindings.Server(file, s, "DreamPotionDuration", 180f, new ConfigDescription("Drowsiness seconds.", new AcceptableValueRange<float>(1, 3600)));
            Timeout = Core.ConfigBindings.Server(file, s, "DreamTeleportTimeout", 20f, new ConfigDescription("Transition deadline seconds.", new AcceptableValueRange<float>(10, 120)));
            Count = Core.ConfigBindings.Server(file, s, "DreamInstanceCount", 2, new ConfigDescription("Restart world to apply layout changes.", new AcceptableValueRange<int>(1, 16)));
            Size = Core.ConfigBindings.Server(file, s, "DreamRoomSize", 16f, new ConfigDescription("Room width; restart world.", new AcceptableValueRange<float>(8, 32)));
            Height = Core.ConfigBindings.Server(file, s, "DreamDungeonBaseHeight", 5000f, new ConfigDescription("Reserved interior height; restart world. Check other dungeon mods.", new AcceptableValueRange<float>(4000, 8000)));
            Spacing = Core.ConfigBindings.Server(file, s, "DreamInstanceSpacing", 256f, new ConfigDescription("Horizontal spacing; restart world.", new AcceptableValueRange<float>(256, 512)));
            BaseX = Core.ConfigBindings.Server(file, s, "DreamDungeonBaseX", 32f, new ConfigDescription("First slot X; restart world.", new AcceptableValueRange<float>(-4000, 4000)));
            BaseZ = Core.ConfigBindings.Server(file, s, "DreamDungeonBaseZ", 32f, new ConfigDescription("Slot Z; restart world.", new AcceptableValueRange<float>(-4000, 4000)));
        }
        internal Vector3 Position(int index) => new Vector3(BaseX.Value + index * Spacing.Value, Height.Value, BaseZ.Value);
    }
}
