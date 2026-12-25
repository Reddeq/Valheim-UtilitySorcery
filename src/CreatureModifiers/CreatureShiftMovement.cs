using System;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // The same native contact/synchronization sequence used by player Shift and
    // the old deer. Resolve private accessors lazily, outside plugin startup.
    internal sealed class CreatureShiftMovement
    {
        private readonly AccessTools.FieldRef<Character, float> altitude = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");
        private readonly AccessTools.FieldRef<Character, float> groundTouch = AccessTools.FieldRefAccess<Character, float>("m_lastGroundTouch");
        private readonly AccessTools.FieldRef<Character, Rigidbody> groundBody = AccessTools.FieldRefAccess<Character, Rigidbody>("m_lastGroundBody");
        private readonly AccessTools.FieldRef<Character, Rigidbody> attachBody = AccessTools.FieldRefAccess<Character, Rigidbody>("m_lastAttachBody");
        private readonly AccessTools.FieldRef<Character, Collider> groundCollider = AccessTools.FieldRefAccess<Character, Collider>("m_lastGroundCollider");
        private readonly AccessTools.FieldRef<Character, Vector3> moveDirection = AccessTools.FieldRefAccess<Character, Vector3>("m_moveDir");
        private readonly Action<Character> resetContact = (Action<Character>)Delegate.CreateDelegate(typeof(Action<Character>), AccessTools.Method(typeof(Character), "ResetGroundContact"));
        private readonly Action<Character> resetLiquid = (Action<Character>)Delegate.CreateDelegate(typeof(Action<Character>), AccessTools.Method(typeof(Character), "InvalidateCachedLiquidDepth"));

        internal bool TryMove(Character creature, ZNetView view, Rigidbody body, Vector3 origin, Vector3 destination)
        {
            var sync = creature.GetComponent<ZSyncTransform>();
            if (!sync || !view || !view.IsValid() || !view.IsOwner() || !body || body.isKinematic
                || creature.IsDead() || creature.InAttack() || creature.IsStaggering() || !creature.IsOnGround()
                || groundBody(creature) || attachBody(creature) || !ZNetScene.instance || !ZNetScene.instance.IsAreaReady(destination)) return false;
            sync.SyncNow();
            if (!view.IsValid() || !view.IsOwner() || (creature.transform.position - origin).sqrMagnitude > 0.001f) return false;
            var oldAltitude = altitude(creature); var oldTouch = groundTouch(creature);
            var oldGround = groundBody(creature); var oldAttach = attachBody(creature); var oldCollider = groundCollider(creature);
            var oldVelocity = body.linearVelocity; var oldAngular = body.angularVelocity; var oldMove = moveDirection(creature);
            try
            {
                resetContact(creature); resetLiquid(creature); groundTouch(creature) = 1f;
                groundBody(creature) = null; attachBody(creature) = null; groundCollider(creature) = null;
                creature.StopMovement(); body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
                body.position = destination; creature.transform.position = destination; altitude(creature) = destination.y;
                body.WakeUp(); Physics.SyncTransforms(); sync.SyncNow();
                return true;
            }
            catch (Exception executionError)
            {
                try
                {
                    // Do not write to a remote representation after ownership loss.
                    if (view && view.IsValid() && view.IsOwner())
                    {
                        body.position = origin; creature.transform.position = origin;
                        body.linearVelocity = oldVelocity; body.angularVelocity = oldAngular; moveDirection(creature) = oldMove;
                        altitude(creature) = oldAltitude; groundTouch(creature) = oldTouch;
                        groundBody(creature) = oldGround; attachBody(creature) = oldAttach; groundCollider(creature) = oldCollider;
                        resetLiquid(creature); Physics.SyncTransforms(); sync.SyncNow();
                    }
                }
                catch (Exception rollbackError) { throw new AggregateException("Creature Shift and rollback failed", executionError, rollbackError); }
                throw;
            }
        }
    }
}
