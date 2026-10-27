namespace ReddeqsUtilitySorcery.Core
{
    // Persistent content IDs. Protocol, save and localization keys have separate conventions.
    public static class SorceryPrefabIds
    {
        public static class Items
        {
            public const string RunicAntler = "ReddeqUS_RunicAntler";
            public const string ShiftRuneHide = "ReddeqUS_ShiftRuneHide";
            public const string RunicClaw = "ReddeqUS_RunicClaw";
            public const string TelekinesisRuneHide = "ReddeqUS_TelekinesisRuneHide";
            public const string RunicVenison = "ReddeqUS_RunicVenison";
            public const string SorcerersPotion = "ReddeqUS_SorcerersPotion";
            public const string DreamPotion = "ReddeqUS_DreamPotion";
            public const string SorcerersMark = "ReddeqUS_SorcerersMark";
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
        }

        public static class World
        {
            public const string DreamRoom = "ReddeqUS_DreamRoom";
            // Local visual templates; neither is registered as a network prefab.
            public const string RunicBearStone = "ReddeqUS_RunicBearStone";
            public const string SorcerersMarkVisual = "ReddeqUS_SorcerersMarkVisual";
        }
    }
}