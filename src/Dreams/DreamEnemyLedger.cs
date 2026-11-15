using System.Linq;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamEnemyLedger
    {
        internal static bool Retire(DreamRun run, int floor, int revision, string enemy, DreamPoint? position = null)
        {
            var target = run.floor == floor && run.revision == revision ? run : run.previousFloor;
            if (target == null || target.floor != floor || target.revision != revision) return false;
            var state = target.content?.enemies?.Find(e => e.id == enemy);
            if (state == null || state.dead || state.wave > 0 && !state.spawned) return false;
            bool wasCompleted = target.content.challenge?.completed == true;
            state.dead = true;
            target.objects.RemoveAll(o => o.enemy == enemy);
            int amount = target.content.challenge?.boss == true ? target.content.challenge.bossFragments ?? 0 : DreamFragments.Roll(target, state);
            var point = position ?? state.position;
            if (!point.Finite || !target.layout.bounds.Contains(point, 0)) point = state.position;
            var loot = DreamEnemyLoot.Roll(target, state, point);
            if (loot != null)
            {
                target.content.enemyDrops ??= new System.Collections.Generic.List<DreamFind>();
                target.content.enemyDrops.Add(loot);
            }
            if (amount > 0)
            {
                if (target.content.fragmentDrops == null) target.content.fragmentDrops = new System.Collections.Generic.List<DreamFind>();
                target.content.fragmentDrops.Add(new DreamFind { id = "drop-" + state.id, prefab = DreamFragments.Prefab,
                    amount = amount, position = point, room = state.room, tier = 1 });
            }
            target.content.challenge?.OnDeath(target.content);
            if (!wasCompleted && target.content.challenge?.completed == true && target.content.challenge.boss)
                DreamBossRewards.RecordVictory(target);
            if (!wasCompleted && target.content.challenge?.completed == true && !target.content.challenge.boss
                && target.content.challenge.waveFragments > 0)
            {
                target.content.fragmentDrops ??= new System.Collections.Generic.List<DreamFind>();
                target.content.fragmentDrops.Add(new DreamFind { id = DreamFragments.WaveRewardId, prefab = DreamFragments.Prefab,
                    amount = target.content.challenge.waveFragments.Value, position = point, room = state.room, tier = 1 });
            }
            return true;
        }
        internal static bool Alive(DreamRun run, string enemy) => run.content?.enemies?.Any(e => e.id == enemy && !e.dead && (e.wave == 0 || e.spawned)) == true;
    }
}
