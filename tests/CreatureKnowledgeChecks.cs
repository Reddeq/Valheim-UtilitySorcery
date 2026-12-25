using System;
using ReddeqsUtilitySorcery.CreatureModifiers;
using ReddeqsUtilitySorcery.Progression;

internal static class CreatureKnowledgeChecks
{
    internal static void Run(Action<bool, string> check)
    {
        int R(Heightmap.Biome biome) => CreatureKnowledgeRules.BiomeReward((int)biome);
        check(R(Heightmap.Biome.Meadows) == 1 && R(Heightmap.Biome.BlackForest) == 2
            && R(Heightmap.Biome.Swamp) == 3 && R(Heightmap.Biome.Mountain) == 4
            && R(Heightmap.Biome.Plains) == 5 && R(Heightmap.Biome.Mistlands) == 6
            && R(Heightmap.Biome.AshLands) == 7 && R(Heightmap.Biome.DeepNorth) == 8
            && R(Heightmap.Biome.Ocean) == 5 && CreatureKnowledgeRules.BiomeReward(0) == 1
            && CreatureKnowledgeRules.BiomeReward(int.MaxValue) == 1
            && R(Heightmap.Biome.Meadows | Heightmap.Biome.BlackForest) == 1,
            "native bit-enum biomes map to the requested progression ladder with safe unknown fallback");
        int E(int amount, bool passive = false, bool boss = false, bool tamed = false)
            => CreatureKnowledgeRules.EligibleReward(amount, passive, boss, tamed);
        check(E(6) == 6 && E(8) == 8 && E(8, true) == 2 && E(1, true) == 1
            && E(8, boss: true) == 0 && E(6, tamed: true) == 0
            && E(0) == 0 && E(9) == 0 && E(-1) == 0,
            "planned biome reward is retained, debugging passive animals capped, bosses and tamed excluded");
        const string id = "b51ebfc51dc144bbad08edc789f6b9f4", second = "b51ebfc51dc144bbad08edc789f6b9f5";
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion, fragments = 10 };
        check(!CreatureKnowledgeRules.Apply(data, id, 3) && data.fragments == 10, "unawakened characters cannot earn Arcane Knowledge");
        data.FirstAwakeningCompleted = true;
        check(!CreatureKnowledgeRules.Apply(data, "bad", 3) && !CreatureKnowledgeRules.Apply(data, id, 9)
            && !CreatureKnowledgeRules.ValidGrant(0, id) && CreatureKnowledgeRules.ValidGrant(6, id)
            && CreatureKnowledgeRules.ValidGrant(8, id),
            "network grant validation accepts six/eight and rejects invalid receipt or out-of-range amount");
        check(CreatureKnowledgeRules.Apply(data, id, 3) && data.fragments == 13
            && CreatureKnowledgeRules.AlreadyApplied(data, id), "valid receipt commits reward and dedup record together");
        check(!CreatureKnowledgeRules.Apply(data, id, 3) && data.fragments == 13, "repeat cannot pay twice");
        var copy = SorceryDataCodec.Copy(data);
        check(!CreatureKnowledgeRules.Apply(copy, id, 3) && copy.fragments == 13, "receipt survives progression serialization");
        check(CreatureKnowledgeRules.Apply(copy, second, 6) && copy.fragments == 19,
            "separate creature awards six knowledge");
        string third = Guid.NewGuid().ToString("N");
        check(CreatureKnowledgeRules.Apply(copy, third, 8) && copy.fragments == 27
            && !CreatureKnowledgeRules.Apply(copy, third, 8),
            "maximum biome reward commits once and is deduplicated");
        copy.fragments = long.MaxValue;
        check(!CreatureKnowledgeRules.Apply(copy, Guid.NewGuid().ToString("N"), 1), "balance cannot overflow");
        var old = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion, FirstAwakeningCompleted = true };
        var migrated = SorceryDataCodec.Copy(old);
        check(migrated.creatureKnowledgeReceipts == null && CreatureKnowledgeRules.Apply(migrated, id, 2),
            "existing character save without receipts remains compatible");
        long now = 100 * TimeSpan.TicksPerSecond;
        check(CreatureKnowledgeRules.RecentHit(now - 30 * TimeSpan.TicksPerSecond, now)
            && !CreatureKnowledgeRules.RecentHit(now - 31 * TimeSpan.TicksPerSecond, now)
            && !CreatureKnowledgeRules.RecentHit(now + 1, now) && !CreatureKnowledgeRules.RecentHit(0, now),
            "attribution window supports delayed damage without stale hits");
    }
}
