using System;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    internal static class CreatureSlowRules
    {
        internal const float Range = 12f;
        internal const float Factor = .25f;
        internal const long Duration = 5 * TimeSpan.TicksPerSecond;
        internal const long Cooldown = 10 * TimeSpan.TicksPerSecond;
        internal static bool Ready(long stamp, long now) => now > 0 && (stamp <= 0
            || stamp <= now && now - stamp >= Cooldown);
        internal static bool Active(long stamp, long now) => stamp > 0 && stamp <= now && now - stamp < Duration;
        internal static long Deadline(long stamp, long now) => Active(stamp, now) && stamp <= long.MaxValue - Duration
            ? stamp + Duration : 0;
        // An overlapping cast neither multiplies the penalty nor prolongs
        // an existing binding. Each accepted lease lasts at most five seconds.
        internal static long AcceptDeadline(long existing, long stamp, long now) =>
            existing > now ? existing : Deadline(stamp, now);
    }

    // Only the native AI owner chooses/casts. Every peer reads the same dated
    // target receipt; a delayed observer receives only the remaining duration.
    internal sealed class SlowingCreature : ICreatureModifierRuntime
    {
        private readonly Character creature;
        private readonly ZNetView view;
        private readonly MonsterAI ai;
        private readonly CreatureSlowBindingsService bindings;
        private float nextAttempt;
        private long observed;
        private static readonly int Geometry = LayerMask.GetMask("terrain", "static_solid", "piece", "Default", "vehicle");

        internal SlowingCreature(Character creature, ZNetView view, CreatureSlowBindingsService bindings)
        { this.creature = creature; this.view = view; this.bindings = bindings; ai = creature.GetBaseAI() as MonsterAI; }

        public void Tick(long now)
        {
            if (!bindings.Ready || !creature || !view || !view.IsValid() || creature.IsDead()) return;
            var zdo = view.GetZDO();
            if (!CreatureModifierRules.Has(zdo.GetInt(SorceryZdoKeys.CreatureModifiers.Flags, 0), CreatureModifier.Slowing)) return;
            if (view.IsOwner() && Time.time >= nextAttempt)
            {
                nextAttempt = Time.time + CreatureModifierRules.RetryInterval;
                if (CreatureSlowRules.Ready(zdo.GetLong(SorceryZdoKeys.CreatureModifiers.SlowTime, 0), now)
                    && ai && ai.IsAlerted() && !ai.IsSleeping() && !creature.IsTamed()
                    && !creature.IsTeleporting() && !creature.IsStaggering() && !creature.InAttack())
                {
                    var target = ai.GetTargetCreature() as Player;
                    if (target && !target.IsDead() && !target.IsTeleporting()
                        && !bindings.IsBound(target, now) && BaseAI.IsEnemy(creature, target) && ai.CanSenseTarget(target)
                        && Vector3.Distance(creature.transform.position, target.transform.position) <= CreatureSlowRules.Range
                        && !Physics.Linecast(creature.GetEyePoint(), target.GetCenterPoint(), Geometry, QueryTriggerInteraction.Ignore))
                    {
                        var targetView = target.GetComponent<ZNetView>();
                        if (targetView && targetView.IsValid() && target.GetZDOID() != ZDOID.None)
                        {
                            zdo.Set(SorceryZdoKeys.CreatureModifiers.SlowTarget, target.GetZDOID());
                            zdo.Set(SorceryZdoKeys.CreatureModifiers.SlowTime, now);
                        }
                    }
                }
            }

            var stamp = zdo.GetLong(SorceryZdoKeys.CreatureModifiers.SlowTime, 0);
            if (stamp <= observed || !CreatureSlowRules.Active(stamp, now)) return;
            var id = zdo.GetZDOID(SorceryZdoKeys.CreatureModifiers.SlowTarget);
            if (id == ZDOID.None || !ZNetScene.instance) return;
            var obj = ZNetScene.instance.FindInstance(id);
            var player = obj ? obj.GetComponent<Player>() : null;
            if (!player) return; // It may load on the next scan.
            observed = stamp;
            if (!player.IsDead() && !player.IsTeleporting()) bindings.Apply(player, stamp, now);
        }

        public void Dispose() { }
    }
}
