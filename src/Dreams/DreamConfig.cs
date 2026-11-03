using ReddeqsUtilitySorcery.Core;
using BepInEx.Configuration;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamConfig
    {
        // The legacy v1 lifecycle is recovery-only. New runs use DreamRunManager.
        internal static bool RoomCreationEnabled => false;

        internal readonly ConfigEntry<bool> Enabled, Debug, RecipeEnabled;
        internal readonly ConfigEntry<float> Duration, Timeout, Size, Height, Spacing, BaseX, BaseZ;
        internal readonly ConfigEntry<int> Count;
        internal DreamConfig(ConfigFile file)
        {
            const string s = SorceryConfigSections.DreamSystem;
            RecipeEnabled = Core.ConfigBindings.Server(file, s, "PotionRecipeEnabled", false, "Legacy setting retained for compatibility. Dreams v0.1 does not register a potion recipe.");
            Enabled = Core.ConfigBindings.Server(file, s, "Enabled", true, "Allow Dreams v0.1 entry through a bed. Existing disabled settings are preserved. Recovery remains enabled.");
            Debug = Core.ConfigBindings.Server(file, s, "DebugMode", false, "Server-authorized development entry and diagnostics.");
            Duration = Core.ConfigBindings.Server(file, s, "PotionDuration", 180f, new ConfigDescription("Drowsiness seconds.", new AcceptableValueRange<float>(1, 3600)));
            Timeout = Core.ConfigBindings.Server(file, s, "TeleportTimeout", 20f, new ConfigDescription("Transition deadline seconds.", new AcceptableValueRange<float>(10, 120)));
            Count = Core.ConfigBindings.Server(file, s, "InstanceCount", 2, new ConfigDescription("Restart world to apply layout changes.", new AcceptableValueRange<int>(1, 16)));
            Size = Core.ConfigBindings.Server(file, s, "RoomSize", 16f, new ConfigDescription("Room width; restart world.", new AcceptableValueRange<float>(8, 32)));
            Height = Core.ConfigBindings.Server(file, s, "DungeonBaseHeight", 5000f, new ConfigDescription("Reserved interior height; restart world. Check other dungeon mods.", new AcceptableValueRange<float>(4000, 8000)));
            Spacing = Core.ConfigBindings.Server(file, s, "InstanceSpacing", 256f, new ConfigDescription("Legacy recovery spacing. New run assignments use a fixed 1024m grid. Restart world.", new AcceptableValueRange<float>(256, 512)));
            BaseX = Core.ConfigBindings.Server(file, s, "DungeonBaseX", 32f, new ConfigDescription("First slot X; restart world.", new AcceptableValueRange<float>(-4000, 4000)));
            BaseZ = Core.ConfigBindings.Server(file, s, "DungeonBaseZ", 32f, new ConfigDescription("Slot Z; restart world.", new AcceptableValueRange<float>(-4000, 4000)));
        }
        internal Vector3 Position(int index) => new Vector3(BaseX.Value + index * Spacing.Value, Height.Value, BaseZ.Value);
        // v1 recovery keeps its original layout. New assignments have independent,
        // conservative horizontal visibility separation and a bounded 4x4 grid.
        internal Vector3 RunPosition(int index) => new Vector3(BaseX.Value + index % 4 * 1024, Height.Value, BaseZ.Value + index / 4 * 1024);
    }
}
