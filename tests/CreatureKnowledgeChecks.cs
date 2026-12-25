using System;
using ReddeqsUtilitySorcery.CreatureModifiers;
using ReddeqsUtilitySorcery.Progression;

internal static class CreatureKnowledgeChecks
{
    internal static void Run(Action<bool, string> check)
    {
        int R(float hp, bool passive = false, bool boss = false, bool tamed = false)
            => CreatureKnowledgeRules.Reward(hp, passive, boss, tamed);
        check(R(1) == 1 && R(50) == 1 && R(51) == 2 && R(150) == 2 && R(151) == 3 && R(350) == 3
            && R(351) == 4 && R(750) == 4 && R(751) == 5 && R(100000) == 5,
            "health bands scale all native/modded creatures and cap reward");
        check(R(1000, true) == 2 && R(20, true) == 1 && R(1000, boss: true) == 0
            && R(100, tamed: true) == 0 && R(0) == 0 && R(float.NaN) == 0 && R(float.PositiveInfinity) == 0,
            "passive animals capped, bosses, tamed creatures and invalid health excluded");
        const string id = "b51ebfc51dc144bbad08edc789f6b9f4", second = "b51ebfc51dc144bbad08edc789f6b9f5";
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion, fragments = 10 };
        check(!CreatureKnowledgeRules.Apply(data, id, 3) && data.fragments == 10, "unawakened characters cannot earn Arcane Knowledge");
        data.FirstAwakeningCompleted = true;
        check(!CreatureKnowledgeRules.Apply(data, "bad", 3) && !CreatureKnowledgeRules.Apply(data, id, 6),
            "invalid receipt and impossible award fail closed");
        check(CreatureKnowledgeRules.Apply(data, id, 3) && data.fragments == 13
            && CreatureKnowledgeRules.AlreadyApplied(data, id), "valid receipt commits reward and dedup record together");
        check(!CreatureKnowledgeRules.Apply(data, id, 3) && data.fragments == 13, "repeat cannot pay twice");
        var copy = SorceryDataCodec.Copy(data);
        check(!CreatureKnowledgeRules.Apply(copy, id, 3) && copy.fragments == 13, "receipt survives progression serialization");
        check(CreatureKnowledgeRules.Apply(copy, second, 5) && copy.fragments == 18, "separate creature receives separate reward");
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
