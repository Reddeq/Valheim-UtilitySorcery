using BepInEx.Configuration;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamConfig
    {
        internal readonly ConfigEntry<bool> Enabled, Debug;
        internal readonly ConfigEntry<float> Duration, Timeout, Size, Height, Spacing, BaseX, BaseZ;
        internal readonly ConfigEntry<int> Count;
        internal DreamConfig(ConfigFile file)
        {
            const string s = "Dream System";
            Enabled = file.Bind(s, "DreamSystemEnabled", true, "Allow new dreams. Recovery remains enabled.");
            Debug = file.Bind(s, "DreamDebugMode", false, "Server-authorized development entry and diagnostics.");
            Duration = file.Bind(s, "DreamPotionDuration", 180f, new ConfigDescription("Drowsiness seconds.", new AcceptableValueRange<float>(1, 3600)));
            Timeout = file.Bind(s, "DreamTeleportTimeout", 20f, new ConfigDescription("Transition deadline seconds.", new AcceptableValueRange<float>(10, 120)));
            Count = file.Bind(s, "DreamInstanceCount", 2, new ConfigDescription("Restart world to apply layout changes.", new AcceptableValueRange<int>(1, 16)));
            Size = file.Bind(s, "DreamRoomSize", 16f, new ConfigDescription("Room width; restart world.", new AcceptableValueRange<float>(8, 32)));
            Height = file.Bind(s, "DreamDungeonBaseHeight", 5000f, new ConfigDescription("Reserved interior height; restart world. Check other dungeon mods.", new AcceptableValueRange<float>(4000, 8000)));
            Spacing = file.Bind(s, "DreamInstanceSpacing", 256f, new ConfigDescription("Horizontal spacing; restart world.", new AcceptableValueRange<float>(256, 512)));
            BaseX = file.Bind(s, "DreamDungeonBaseX", 32f, new ConfigDescription("First slot X; restart world.", new AcceptableValueRange<float>(-4000, 4000)));
            BaseZ = file.Bind(s, "DreamDungeonBaseZ", 32f, new ConfigDescription("Slot Z; restart world.", new AcceptableValueRange<float>(-4000, 4000)));
        }
        internal Vector3 Position(int index) => new Vector3(BaseX.Value + index * Spacing.Value, Height.Value, BaseZ.Value);
    }
}
