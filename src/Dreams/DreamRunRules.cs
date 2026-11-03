using System;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamRunRules
    {
        internal static void RollbackTransition(DreamRun run)
        {
            var previous=run.previousFloor;
            if(previous==null)return;
            run.floor=previous.floor;run.seed=previous.seed;run.revision=previous.revision;
            run.layout=previous.layout;run.destination=previous.destination;run.region=previous.region;
            run.character=previous.character;run.checkpoint=previous.checkpoint;run.objects=previous.objects;
            run.fragments=previous.fragments;run.floorClaimed=previous.floorClaimed;run.confirmed=previous.confirmed;
            run.previousFloor=null;
        }
        internal static void Advance(DreamRun run, DreamCharacterState character, long checkpoint)
        {
            if (run.state != DreamRunState.Active || checkpoint <= run.checkpoint) throw new InvalidOperationException("Stale dream floor checkpoint.");
            DreamCharacterContext.Validate(character);
            var floor = checked(run.floor + 1); var revision = checked(run.revision + 1);
            run.character = character; run.checkpoint = checkpoint; run.floor = floor; run.revision = revision;
            run.seed = unchecked(run.seed * 1664525 + 1013904223); run.floorClaimed = false;
            run.layout = DreamFloorPlanner.Generate(run.seed,run.floor);
            run.destination = DreamFloorPlanner.Add(run.region,run.layout.spawn);
            run.objects.Clear(); run.character.position = run.destination; run.state = DreamRunState.Entering;
        }
    }
}
