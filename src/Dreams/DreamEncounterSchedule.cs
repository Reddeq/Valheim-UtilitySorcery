using System;
using System.Linq;
using System.IO;
using System.Runtime.Serialization;

namespace ReddeqsUtilitySorcery.Dreams
{
    [DataContract]
    internal sealed class DreamEncounterSchedule
    {
        [DataMember] public int block, seen, startedFloor;
        [DataMember] public int[] deadlines;

        internal static int Plan(DreamRun run)
        {
            int block = (run.floor - 1) / 10;
            if (run.encounters == null || run.encounters.block != block)
            {
                var eligible = Enumerable.Range(block * 10 + 1, 10).Where(f => !DreamProgression.Milestone(f)).ToList();
                var rng = new DreamRandom(unchecked((ulong)(uint)run.seed ^ (ulong)(uint)block * 0x9E3779B97F4A7C15UL ^ 0x46D7A918BBED013FUL));
                var state = new DreamEncounterSchedule { block = block, startedFloor = run.floor, deadlines = new int[3] };
                // During legacy adoption the previous saved floor is still available.
                // Credit its known encounter without inventing unrecorded history.
                if (run.layout != null && run.layout.floor < run.floor && (run.layout.floor - 1) / 10 == block
                    && run.content?.encounter != null)
                    state.seen |= 1 << (int)run.content.encounter.kind;
                if (block == 0) { state.deadlines[2] = 1; eligible.Remove(1); }
                for (int i = 0; i < 3; i++)
                {
                    if (state.deadlines[i] != 0) continue;
                    int index = rng.Next(eligible.Count); state.deadlines[i] = eligible[index]; eligible.RemoveAt(index);
                }
                run.encounters = state;
            }
            if (DreamProgression.Milestone(run.floor)) return -1;
            var schedule = run.encounters;
            if (run.floor == 1) return 3;
            var missing = Enumerable.Range(0, 3).Where(i => (schedule.seen & (1 << i)) == 0)
                .OrderBy(i => schedule.deadlines[i]).ThenBy(i => i).ToArray();
            int remaining = Enumerable.Range(run.floor, (block + 1) * 10 - run.floor + 1).Count(f => !DreamProgression.Milestone(f));
            if (missing.Length > 0 && (missing.Length >= remaining || schedule.deadlines[missing[0]] <= run.floor))
                return missing[0] + 1;
            return DreamEncounter.Decision(run.seed, run.floor, DreamSpawnPointCatalog.Current);
        }

        internal static void Record(DreamRun run)
        {
            if (run.encounters != null && run.encounters.block == (run.floor - 1) / 10 && run.content?.encounter != null)
                run.encounters.seen |= 1 << (int)run.content.encounter.kind;
        }

        internal static void Validate(DreamRun run)
        {
            var state = run.encounters;
            if (state == null) return; // Historical saves acquire a schedule only for their next new floor.
            if (state.block != (run.floor - 1) / 10 || state.seen < 0 || state.seen > 7
                || state.startedFloor < state.block * 10 + 1 || state.startedFloor > run.floor
                || state.deadlines == null || state.deadlines.Length != 3 || state.deadlines.Distinct().Count() != 3
                || state.deadlines.Any(f => f < state.block * 10 + 1 || f > (state.block + 1) * 10 || DreamProgression.Milestone(f)))
                throw new InvalidDataException("Invalid dream encounter schedule.");
        }
    }
}
