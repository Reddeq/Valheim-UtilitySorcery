using System.Linq;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamEnemyLedger
    {
        internal static bool Retire(DreamRun run, int floor, int revision, string enemy)
        {
            var target = run.floor == floor && run.revision == revision ? run : run.previousFloor;
            if (target == null || target.floor != floor || target.revision != revision) return false;
            var state = target.content?.enemies?.Find(e => e.id == enemy);
            if (state == null || state.dead) return false;
            state.dead = true;
            target.objects.RemoveAll(o => o.enemy == enemy);
            return true;
        }
        internal static bool Alive(DreamRun run, string enemy) => run.content?.enemies?.Any(e => e.id == enemy && !e.dead) == true;
    }
}
