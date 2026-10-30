using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisCollisionRelay : MonoBehaviour
    {
        internal TelekinesisImpactHandler Owner;
        internal Rigidbody Body;
        internal ImpactEffect NativeImpact;
        internal Vector3 PreviousCenter, PreviousVelocity, PreviousAngular;
        internal void Sample(Vector3 pendingImpulse)
        {
            if (!Body) return;
            PreviousCenter = Body.worldCenterOfMass;
            PreviousVelocity = Body.linearVelocity + pendingImpulse;
            PreviousAngular = Body.angularVelocity;
        }
        private void OnCollisionEnter(Collision collision)
        {
            // A native ImpactEffect forwards before its self-damage/destruction instead.
            if (Owner && !NativeImpact) Owner.Collide(this, collision);
        }
        private void OnCollisionExit(Collision collision) { if (Owner) Owner.Separated(this, collision); }
        private void OnCollisionStay(Collision collision)
        {
            // ImpactEffect only forwards Enter. A speculative Enter may become
            // real on Stay; the owner checks only explicitly deferred Quick pairs.
            if (Owner) Owner.ContinueDeferred(this, collision);
        }
    }
}
