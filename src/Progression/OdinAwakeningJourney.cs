using System;

namespace ReddeqsUtilitySorcery.Progression
{
    internal enum OdinAwakeningPhase { Waiting, Raven, Odin, Completed }

    // Presentation-independent encounter lifecycle. A world controller must validate
    // positions, proximity, player ownership and safety before advancing each stage.
    internal sealed class OdinAwakeningJourney
    {
        internal OdinAwakeningPhase Phase { get; private set; }
        internal int Approaches { get; private set; }
        internal bool IsActive => Phase == OdinAwakeningPhase.Raven || Phase == OdinAwakeningPhase.Odin;


        internal bool TryBegin()
        {
            if (Phase != OdinAwakeningPhase.Waiting) return false;
            Phase = OdinAwakeningPhase.Raven;
            return true;
        }

        internal bool TryApproachRaven(bool reachedCircle = false)
        {
            if (Phase != OdinAwakeningPhase.Raven) return false;
            Approaches++;
            if (reachedCircle) Phase = OdinAwakeningPhase.Odin;
            return true;
        }

        internal bool TryTouchOdin(Func<bool> commit)
        {
            if (Phase != OdinAwakeningPhase.Odin || commit == null || !commit()) return false;
            Phase = OdinAwakeningPhase.Completed;
            return true;
        }

        internal void Reset()
        {
            if (Phase == OdinAwakeningPhase.Completed) return;
            Approaches = 0;
            Phase = OdinAwakeningPhase.Waiting;
        }
    }
}
