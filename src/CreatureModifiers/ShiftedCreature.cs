using System;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // Runtime state only. The flag and last successful shift live on the ZDO.
    internal sealed class ShiftedCreature : ICreatureModifierRuntime
    {
        private readonly Character creature;
        private readonly ZNetView view;
        private readonly Rigidbody body;
        private readonly BaseAI ai;
        private readonly ShiftEffectsSystem effects;
        private readonly CreatureModifierSystem system;
        private float nextAttempt;
        private long observed;


        internal ShiftedCreature(Character creature, ZNetView view, CreatureModifierSystem system, ShiftEffectsSystem effects)
        {
            this.creature = creature; this.view = view; this.system = system; this.effects = effects;
            body = creature.GetComponent<Rigidbody>(); ai = creature.GetBaseAI();
            // Old receipts must not replay when an already modified creature loads.
            observed = view.GetZDO().GetLong(SorceryZdoKeys.CreatureModifiers.ShiftTime, 0);
            nextAttempt = Time.time + CreatureModifierRules.RetryInterval;
            system.RegisterRoute(ai, this);
        }

        public void Dispose() => system.UnregisterRoute(ai, this);
        public void Tick(long now)
        {
            if (!creature || !view || !view.IsValid() || creature.IsDead()) return;
            var zdo = view.GetZDO();
            if (!CreatureModifierRules.Has(zdo.GetInt(SorceryZdoKeys.CreatureModifiers.Flags, 0), CreatureModifier.Shifted)) return;
            Observe(zdo, now);
        }

        internal bool CanShiftOnRoute(out long now)
        {
            now = 0;
            if (!ZNet.instance || !creature || !view || !view.IsValid() || !view.IsOwner() || creature.IsDead()
                || !ai || !ai.IsAlerted() || (ai is MonsterAI monster && monster.IsSleeping()) || Time.time < nextAttempt) return false;
            var zdo = view.GetZDO();
            now = ZNet.instance.GetTime().Ticks;
            return CreatureModifierRules.Has(zdo.GetInt(SorceryZdoKeys.CreatureModifiers.Flags, 0), CreatureModifier.Shifted)
                && CreatureModifierRules.Ready(zdo.GetLong(SorceryZdoKeys.CreatureModifiers.ShiftTime, 0), now)
                && body && !body.isKinematic && creature.GetCollider() && creature.IsOnGround() && !creature.IsSwimming()
                && !creature.IsTeleporting() && !creature.InAttack() && !creature.IsStaggering()
                && !creature.GetComponent<CreatureForceMotion>() && !creature.GetComponent<LivingRagdollService>();
        }

        internal void TryShiftAlongPath(Vector3 corner, Vector3 goal, bool finalCorner, float stopDistance, bool run, long now)
        {
            var origin = creature.transform.position;
            if (!CreatureModifierRules.RouteStep(origin, corner, goal, finalCorner, stopDistance, run, out var direction, out var range)) return;
            nextAttempt = Time.time + CreatureModifierRules.RetryInterval;
            // A shorter step along the same segment is permitted. A sideways
            // alternate angle, even if safe, would contradict the native route.
            if (!CreatureShiftDestination.FindDirectional(creature, origin, direction, range, out var destination,
                accept: candidate => CreatureModifierRules.OnRouteSegment(origin, corner, candidate, range),
                clearPath: true, exactDirection: true)) return;
            var zdo = view.GetZDO();
            // Capture before the native transform/cloth reset. The visual is
            // not rendered until the frame completes; discard it on cancellation.
            var prepared = effects.PrepareModifiedCreatureShift(creature, origin, destination);
            var committed = false;
            try
            {
                if (!system.TryMove(creature, view, body, origin, destination)) return;
                if (!view || !view.IsValid() || !view.IsOwner()) return;
                // Publish one successful cast to the persistent view. The stamp is
                // both the migration-safe cooldown and the cosmetic receipt ID.
                zdo.Set(SorceryZdoKeys.CreatureModifiers.ShiftOrigin, origin);
                zdo.Set(SorceryZdoKeys.CreatureModifiers.ShiftDestination, destination);
                zdo.Set(SorceryZdoKeys.CreatureModifiers.ShiftTime, now);
                committed = true;
                observed = now; // Local visual already captured; do not replay its receipt.
                try { creature.ResetCloth(); } catch (Exception error) { system.Warn(error); }
                effects.PlayModifiedCreatureShift(creature, origin, destination, prepared != null);
            }
            finally { if (!committed && prepared) prepared.Cancel(); }
        }

        private void Observe(ZDO zdo, long now)
        {
            var timestamp = zdo.GetLong(SorceryZdoKeys.CreatureModifiers.ShiftTime, 0);
            if (timestamp <= observed || !CreatureModifierRules.Fresh(timestamp, now)) return;
            var origin = zdo.GetVec3(SorceryZdoKeys.CreatureModifiers.ShiftOrigin, Vector3.zero);
            var destination = zdo.GetVec3(SorceryZdoKeys.CreatureModifiers.ShiftDestination, Vector3.zero);
            // The observed network representation can still be at the origin.
            // Validate both endpoints, and do not replay invalid/stale receipts.
            var owner = zdo.GetOwner();
            if (!ShiftEffectsValidation.Accept(owner, owner, origin, destination, zdo.GetPosition(), CreatureModifierRules.ShiftRange)) return;
            observed = timestamp;
            try { effects.PlayModifiedCreatureShift(creature, origin, destination); }
            catch (Exception error) { system.Warn(error); }
        }
    }
}
