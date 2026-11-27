using System;

namespace ReddeqsUtilitySorcery.Progression
{
    internal enum OdinAwakeningPhase { Waiting, Raven, Odin, Completed }

    // Presentation-independent encounter lifecycle. A world controller must validate
    // positions, proximity, player ownership and safety before advancing each stage.
    internal sealed class OdinAwakeningJourney
    {
        private readonly int requiredApproaches;
        internal OdinAwakeningPhase Phase { get; private set; }
        internal int Approaches { get; private set; }

        internal OdinAwakeningJourney(int requiredApproaches)
        {
            if (requiredApproaches < 1) throw new ArgumentOutOfRangeException(nameof(requiredApproaches));
            this.requiredApproaches = requiredApproaches;
        }

        internal bool TryBegin()
        {
            if (Phase != OdinAwakeningPhase.Waiting) return false;
            Phase = OdinAwakeningPhase.Raven;
            return true;
        }

        internal bool TryApproachRaven()
        {
            if (Phase != OdinAwakeningPhase.Raven) return false;
            Approaches++;
            if (Approaches >= requiredApproaches) Phase = OdinAwakeningPhase.Odin;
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
