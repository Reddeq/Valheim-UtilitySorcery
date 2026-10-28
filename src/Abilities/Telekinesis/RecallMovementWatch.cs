using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Observe actual physics progress rather than assuming MovePosition was applied.
    public sealed class RecallMovementWatch
    {
        private bool observed;
        private Vector3 previous;
        private float stalled;
        public bool NeedsCorrection(Vector3 position, float deltaTime)
        {
            if (!observed) { observed = true; previous = position; return false; }
            stalled = Vector3.Distance(position, previous) < 0.001f ? stalled + deltaTime : 0;
            previous = position;
            if (stalled < 0.25f) return false;
            stalled = 0;
            return true;
        }
    }
}
