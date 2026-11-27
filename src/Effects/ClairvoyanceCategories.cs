using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Localization;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    [Flags]
    internal enum PerceptionCategory
    {
        None = 0, Food = 1, Alchemy = 2, Crops = 4, Materials = 8,
        Minerals = 16, Special = 32, Friendly = 64, Hostile = 128
    }

    internal static class ClairvoyanceCategories
    {
        internal const int All = 255;
        internal const int Default = All & ~(int)PerceptionCategory.Materials;
        internal static int Mask(int? saved) => (saved ?? Default) & All;
        internal static bool Includes(int mask, PerceptionCategory category) => (mask & (int)category) != 0;
        internal static readonly PerceptionCategory[] Ordered = {
            PerceptionCategory.Food, PerceptionCategory.Alchemy, PerceptionCategory.Crops,
            PerceptionCategory.Materials, PerceptionCategory.Minerals, PerceptionCategory.Special,
            PerceptionCategory.Friendly, PerceptionCategory.Hostile
        };
        private static readonly Dictionary<string, PerceptionCategory> Prefabs = new Dictionary<string, PerceptionCategory>(StringComparer.OrdinalIgnoreCase);
        static ClairvoyanceCategories()
        {
            Register(PerceptionCategory.Food, "RaspberryBush", "BlueberryBush", "CloudberryBush",
                "Pickable_Mushroom", "Pickable_Mushroom_blue", "Pickable_Mushroom_yellow", "Pickable_Mushroom_JotunPuffs",
                "Pickable_Mushroom_Magecap", "Pickable_Vineberry", "Vineberry", "VineberryBush", "Pickable_Fiddlehead",
                "Pickable_SmokePuff", "Pickable_SmokePuff_Mushroom", "Pickable_AshlandsMushroom", "Pickable_DeepNorthMushroom");
            Register(PerceptionCategory.Alchemy, "Pickable_Thistle", "Pickable_Dandelion");
            Register(PerceptionCategory.Crops, "Pickable_Carrot", "Pickable_SeedCarrot", "Pickable_Turnip", "Pickable_SeedTurnip",
                "Pickable_Onion", "Pickable_SeedOnion", "Pickable_Barley", "Pickable_Barley_Wild", "Pickable_Flax",
                "Pickable_Flax_Wild", "Pickable_Oat", "Pickable_Oat_Wild", "Pickable_SeedOat",
                "Pickable_JotunPuffs", "Pickable_Magecap", "Pickable_Fiddlehead_Cultivated");
            Register(PerceptionCategory.Materials, "Pickable_Branch", "Pickable_Branch_Snow", "Pickable_Stone",
                "Pickable_Stone_Snow", "Pickable_Flint", "Pickable_Wood");
            Register(PerceptionCategory.Minerals, "MineRock_Copper", "rock4_copper", "MineRock_Tin", "Pickable_Tin",
                "MineRock_Iron", "Pickable_BogIronOre", "MineRock_Obsidian", "Pickable_Obsidian", "MineRock_Meteorite",
                "FlametalRock", "FlametalRock_Destructible", "rock4_copper_frac", "rock4_copper_mine",
                "MineRock_Gold", "Goldvein", "giant_skull", "giant_ribs");
            Register(PerceptionCategory.Special, "Beehive", "Pickable_DragonEgg", "Pickable_SurtlingCore",
                "Pickable_BlackCoreStand", "Pickable_Charredskull", "Pickable_RoyalJelly", "Pickable_Tar",
                "Leviathan", "LeviathanBarnacle", "Pickable_DvergrNeedle", "Pickable_Sap", "Pickable_Fish",
                "Pickable_Sulfur", "Pickable_Eitr", "Pickable_BoneFragments", "Pickable_Guck", "GuckSack", "GuckSack_small");
        }
        // Extension point for known modded resource prefabs. No heuristic for
        // unidentified objects: chests, ordinary rocks and hidden treasure are excluded.
        internal static void Register(PerceptionCategory category, params string[] names)
        {
            foreach (var name in names) if (!string.IsNullOrEmpty(name)) Prefabs[name] = category;
        }
        internal static PerceptionCategory Classify(string prefab)
        {
            if (string.IsNullOrEmpty(prefab)) return PerceptionCategory.None;
            if (prefab.EndsWith("(Clone)", StringComparison.Ordinal)) prefab = prefab.Substring(0, prefab.Length - 7).TrimEnd();
            // The constructed hive is not a resource, even if a mod registers it.
            if (string.Equals(prefab, "piece_beehive", StringComparison.OrdinalIgnoreCase)) return PerceptionCategory.None;
            return Prefabs.TryGetValue(prefab, out var category) ? category : PerceptionCategory.None;
        }
        internal static string Label(PerceptionCategory category)
        {
            switch (category)
            {
                case PerceptionCategory.Food: return SorceryLocalizationKeys.UI.PerceptionFood;
                case PerceptionCategory.Alchemy: return SorceryLocalizationKeys.UI.PerceptionAlchemy;
                case PerceptionCategory.Crops: return SorceryLocalizationKeys.UI.PerceptionCrops;
                case PerceptionCategory.Materials: return SorceryLocalizationKeys.UI.PerceptionMaterials;
                case PerceptionCategory.Minerals: return SorceryLocalizationKeys.UI.PerceptionMinerals;
                case PerceptionCategory.Special: return SorceryLocalizationKeys.UI.PerceptionSpecial;
                case PerceptionCategory.Friendly: return SorceryLocalizationKeys.UI.PerceptionFriendly;
                case PerceptionCategory.Hostile: return SorceryLocalizationKeys.UI.PerceptionHostile;
                default: return "";
            }
        }
        internal static Color Tint(PerceptionCategory category)
        {
            switch (category)
            {
                case PerceptionCategory.Food: return new Color32(255,210,120,255);
                case PerceptionCategory.Alchemy: return new Color32(197,138,255,255);
                case PerceptionCategory.Crops: return new Color32(245,167,107,255);
                case PerceptionCategory.Materials: return new Color32(197,203,212,255);
                case PerceptionCategory.Minerals: return new Color32(98,201,255,255);
                case PerceptionCategory.Special: return new Color32(245,140,203,255);
                case PerceptionCategory.Friendly: return new Color32(114,220,160,255);
                case PerceptionCategory.Hostile: return new Color32(239,98,98,255);
                default: return Color.clear;
            }
        }
        // Multiply existing config values as well, so upgraded installations
        // do not retain the old excessively bright rendering.
        internal static float Opacity(float configured, bool creature) =>
            Math.Max(0f, Math.Min(1f, configured)) * (creature ? .43f : .52f);
    }
}
