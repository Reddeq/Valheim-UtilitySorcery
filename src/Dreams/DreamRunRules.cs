using System;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamRunRules
    {
        // A resumed character may be far from the floor entrance. Both peers must
        // use the accepted checkpoint, not the initial destination, for entry.
        internal static DreamPoint EntryTarget(DreamRun run) => run.character?.position ?? run.destination;
        internal static bool AtEntry(DreamRun run,DreamPoint position)
        {
            var target=EntryTarget(run);
            var d=DreamFloorPlanner.Sub(position,target);
            return position.Finite && d.x*d.x+d.y*d.y+d.z*d.z<=25;
        }
        internal static bool BlocksRegion(long assignedPlayer,long occupantPlayer,string taggedRun,string allowedRun)
            => !(assignedPlayer!=0 && occupantPlayer==assignedPlayer)
                && (string.IsNullOrEmpty(allowedRun) || taggedRun!=allowedRun);
        internal static void RecoverAfterRestart(DreamRun run)
        {
            if(run.state==DreamRunState.Entering)RollbackTransition(run);
            run.peer=0;
            if(run.state!=DreamRunState.RewardPending && run.state!=DreamRunState.DeathPending)run.state=DreamRunState.Suspended;
        }
        internal static void RollbackTransition(DreamRun run)
        {
            var previous=run.previousFloor;
            if(previous==null)return;
            run.floor=previous.floor;run.seed=previous.seed;run.revision=previous.revision;
            run.layout=previous.layout;run.destination=previous.destination;run.region=previous.region;
            run.content=previous.content;
            run.exploredPassages=previous.exploredPassages;
            run.character=previous.character;run.checkpoint=previous.checkpoint;run.objects=previous.objects;
            run.rewardFragments=previous.rewardFragments;run.confirmed=previous.confirmed;
            run.nextFloorKind=previous.nextFloorKind;
            run.hasFloorOverride=previous.hasFloorOverride;
            run.encounters=previous.encounters;
            run.previousFloor=null;
        }
        internal static void Advance(DreamRun run, DreamCharacterState character, long checkpoint)
        {
            if (run.state != DreamRunState.Active || checkpoint <= run.checkpoint) throw new InvalidOperationException("Stale dream floor checkpoint.");
            if (!Enum.IsDefined(typeof(DreamFloorKind), run.nextFloorKind)) throw new InvalidOperationException("Unknown scheduled dream floor kind.");
            DreamCharacterContext.Validate(character);
            var floor = checked(run.floor + 1); var revision = checked(run.revision + 1);
            run.character = character; run.checkpoint = checkpoint; run.floor = floor; run.revision = revision;
            run.seed = unchecked(run.seed * 1664525 + 1013904223);
            run.layout = DreamProgression.Generate(run.seed, run.floor, run.hasFloorOverride || run.nextFloorKind == DreamFloorKind.Arena ? run.nextFloorKind : (DreamFloorKind?)null,
                DreamEncounterSchedule.Plan(run));
            run.content = DreamLootPlanner.Generate(run.layout);
            DreamEncounterSchedule.Record(run);
            run.exploredPassages = null;
            run.nextFloorKind = DreamFloorKind.Dungeon;
            run.hasFloorOverride = false;
            run.destination = DreamFloorPlanner.Add(run.region,run.layout.spawn);
            run.objects.Clear(); run.character.position = run.destination; run.state = DreamRunState.Entering;
        }
    }
}
