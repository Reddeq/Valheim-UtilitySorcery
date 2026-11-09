namespace ReddeqsUtilitySorcery.Core
{
    // Persistent content IDs. Protocol, save and localization keys have separate conventions.
    public static class SorceryPrefabIds
    {
        public static class Items
        {
            public const string RunicAntler = "ReddeqUS_RunicAntler";
            public const string TremblingDust = "ReddeqUS_TremblingDust";
            public const string RunicClaw = "ReddeqUS_RunicClaw";
            public const string WeightlessDust = "ReddeqUS_WeightlessDust";
            public const string TremblingNeckTail = "ReddeqUS_TremblingNeckTail";
            public const string SorceryDust = "ReddeqUS_SorceryDust";
            public const string DreamPotion = "ReddeqUS_DreamPotion";
            public const string DreamFragment = "ReddeqUS_DreamFragment";
        }

        public static class Creatures
        {
            public const string RunicDeer = "ReddeqUS_RunicDeer";
            public const string RunicBear = "ReddeqUS_RunicBear";
            public const string RunicBearSleeping = "ReddeqUS_RunicBearSleeping";
        }

        public static class Effects
        {
            public const string Dreaming = "ReddeqUS_SE_Dreaming";
            public const string OffensiveShift = "ReddeqUS_SE_OffensiveShift";
        }

        public static class World
        {
            public const string DreamRoom = "ReddeqUS_DreamRoom";
            // Local geometry/visual templates; not registered as network prefabs.
            public const string DreamTransition = "ReddeqUS_DreamTransition";
            public const string RunicBearStone = "ReddeqUS_RunicBearStone";
            public const string SorcerersMarkVisual = "ReddeqUS_SorcerersMarkVisual";
        }
    }
}
