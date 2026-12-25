using System;
using HarmonyLib;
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
        private readonly MonsterAI monster;
        private readonly AnimalAI animal;
        private readonly ShiftEffectsSystem effects;
        private readonly CreatureModifierSystem system;
        private float nextAttempt;
        private long observed;
        private static readonly System.Reflection.FieldInfo AnimalTarget = AccessTools.Field(typeof(AnimalAI), "m_target");

        internal ShiftedCreature(Character creature, ZNetView view, CreatureModifierSystem system, ShiftEffectsSystem effects)
        {
            this.creature = creature; this.view = view; this.system = system; this.effects = effects;
            body = creature.GetComponent<Rigidbody>(); monster = creature.GetBaseAI() as MonsterAI;
            animal = creature.GetBaseAI() as AnimalAI;
            // Old receipts must not replay when an already modified creature loads.
            observed = view.GetZDO().GetLong(SorceryZdoKeys.CreatureModifiers.ShiftTime, 0);
            nextAttempt = Time.time + CreatureModifierRules.RetryInterval;
        }

        public void Dispose() { } // No transient GameObjects or subscriptions.
        public void Tick(long now)
        {
            if (!creature || !view || !view.IsValid() || creature.IsDead()) return;
            var zdo = view.GetZDO();
            if (!CreatureModifierRules.Has(zdo.GetInt(SorceryZdoKeys.CreatureModifiers.Flags, 0), CreatureModifier.Shifted)) return;
            Observe(zdo, now);
            if (!view.IsOwner() || !CreatureModifierRules.Ready(zdo.GetLong(SorceryZdoKeys.CreatureModifiers.ShiftTime, 0), now)
                || Time.time < nextAttempt) return;
            nextAttempt = Time.time + CreatureModifierRules.RetryInterval;
            if (!body || body.isKinematic || !creature.GetCollider() || !creature.IsOnGround() || creature.IsSwimming()
                || creature.IsTeleporting() || creature.InAttack() || creature.IsStaggering()
                || creature.GetComponent<CreatureForceMotion>() || creature.GetComponent<LivingRagdollService>()) return;
            Character target;
            if (monster && monster.IsAlerted() && !monster.IsSleeping())
            {
                target = monster.GetTargetCreature();
                if (!target || !monster.CanSenseTarget(target) || !BaseAI.IsEnemy(creature, target)) return;
            }
            else if (animal && animal.IsAlerted())
            {
                target = AnimalTarget?.GetValue(animal) as Character;
                if (!target || !animal.CanSenseTarget(target)) return;
            }
            else return;
            if (target == creature || target.IsDead() || target.IsTeleporting()) return;
            var origin = creature.transform.position; var threat = target.transform.position;
            var delta = threat - origin; var vertical = delta.y; delta.y = 0;
            // Work in terms of edge-to-edge spacing, not the center distance of
            // a tiny deer versus a troll. Never shift into the target's body.
            var radii = Mathf.Max(0, creature.GetRadius()) + Mathf.Max(0, target.GetRadius());
            var gap = delta.magnitude - radii;
            var choice = CreatureModifierRules.Choose(animal && !monster, gap, vertical);
            if (choice == CreatureShiftDirection.None) return;
            if (delta.sqrMagnitude < 0.01f) { delta = -creature.transform.forward; delta.y = 0; }
            var toward = choice == CreatureShiftDirection.Approach;
            var range = toward ? Mathf.Min(CreatureModifierRules.ShiftRange, gap - 4f) : CreatureModifierRules.ShiftRange;
            // Share the existing capsule/terrain/loaded-area search. Restrict its
            // alternative angles to positions that actually improve spacing.
            if (!CreatureShiftDestination.FindDirectional(creature, origin, toward ? delta : -delta, range, out var destination,
                accept: candidate =>
                {
                    var after = threat - candidate; after.y = 0;
                    return CreatureModifierRules.Improves(choice, gap, after.magnitude - radii);
                }, clearPath: true)) return;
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
