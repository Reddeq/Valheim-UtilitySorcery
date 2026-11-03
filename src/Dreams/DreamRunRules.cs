using System;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamRunRules
    {
        internal static void ClaimFloor(DreamRun run)
        {
            if (run.state != DreamRunState.Active) throw new InvalidOperationException("Inactive dream floor.");
            if (run.floorClaimed) return;
            var fragments = checked(run.fragments + 1);
            run.floorClaimed = true; run.fragments = fragments;
        }
        internal static void Advance(DreamRun run, DreamCharacterState character, long checkpoint)
        {
            if (run.state != DreamRunState.Active || checkpoint <= run.checkpoint) throw new InvalidOperationException("Stale dream floor checkpoint.");
            DreamCharacterContext.Validate(character);
            var floor = checked(run.floor + 1); var revision = checked(run.revision + 1);
            run.character = character; run.checkpoint = checkpoint; run.floor = floor; run.revision = revision;
            run.seed = unchecked(run.seed * 1664525 + 1013904223); run.floorClaimed = false;
            run.objects.Clear(); run.character.position = run.destination; run.state = DreamRunState.Entering;
        }
    }
}
