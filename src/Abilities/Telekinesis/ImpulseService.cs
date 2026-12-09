using System;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class ImpulseService : IDisposable
    {
        internal static ImpulseService Current { get; private set; }
        internal readonly ImpulseConfig Config;
        internal ImpulseVfx Visuals;
        private readonly SorceryPersistence progression;
        private readonly Skills.SkillService skills;
        private readonly ManualLogSource log;
        private readonly Harmony patches;
        internal bool Ready => patches != null && WeaponProjectileLaunch.Ready;
        private bool busy;
        private bool errorLogged;
        private static readonly ConditionalWeakTable<Projectile, ImpulsePayment> Shots = new ConditionalWeakTable<Projectile, ImpulsePayment>();
        private static AccessTools.FieldRef<Projectile, Vector3> Velocity;

        internal ImpulseService(ImpulseConfig config, SorceryPersistence progression, Skills.SkillService skills, ManualLogSource log)
        {
            // Optional API inspection fails in this constructor, not in a poisoned
            // type initializer that could also break shared launch/UI callbacks.
            Velocity = AccessTools.FieldRefAccess<Projectile, Vector3>("m_vel");
            Config = config; this.progression = progression; this.skills = skills; this.log = log; Current = this;
            patches = ImpulsePatchInstaller.Install(log);
        }

        // Physical Telekinesis throws do not depend on the optional native
        // weapon projectile patches being installed.
        internal bool ThrowAvailable(Player player)
            => Config.Enabled.Value && PlayerAuthority.IsLocalOwner(player) && PlayerAuthority.IsWorldReady
                && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene()
                && progression.CanWrite(player) && ImpulseRules.Available(progression.Snapshot(player));

        internal void TryEnhance(Projectile projectile, Character owner, HitData hit, ItemDrop.ItemData item, Attack attack)
        {
            // Network observers never debit Concentration or recalculate shot damage. No
            // RPC accepts arbitrary damage/velocity; the normal native projectile owner acts.
            if (!Ready || busy || !projectile || !Config.Enabled.Value || !(owner is Player player)
                || !PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady || player.IsDead()
                || player.IsTeleporting() || player.InCutscene() || !progression.CanWrite(player)) return;
            var view = projectile.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner() || !projectile.GetComponent<ZSyncTransform>()) return;
            var zdo = view.GetZDO();
            var state = Shots.GetOrCreateValue(projectile);
            if (state.Applied || zdo.GetBool(SorceryZdoKeys.Impulse.Applied)) return;
            var rejection = ImpulseProjectileClassifier.Classify(projectile, owner, hit, item, attack);
            if (rejection != ImpulseRejection.None)
            { if (Config.DebugLogging.Value) log.LogDebug("Impulse rejected: " + rejection); return; }
            if (!ImpulseRules.Available(progression.Snapshot(player))) return;

            // Snapshot configuration once. Hot reload affects only subsequent launches.
            var values = AbilityBalanceRuntime.Get(player, AbilityIds.Telekinesis, ModifierIds.Impulse);
            var cost = values.Cost;
            var speed = 1 + values.VelocityBonusPercent / 100;
            var multiplier = 1 + values.DamageBonusPercent / 100;
            var skillGain = Config.SkillGain.Value;
            var resource = Concentration.ConcentrationService.Current;
            if (!ImpulseRules.ValidBalance(cost, speed, multiplier) || resource?.CanSpend(player, cost) != true) return;
            var originalVelocity = Velocity(projectile);
            var nextVelocity = ImpulseRules.LaunchVelocity(originalVelocity, speed);
            var originalDamage = projectile.m_damage;
            var nextDamage = ImpulseRules.DirectDamage(originalDamage, multiplier);
            var body = projectile.GetComponent<Rigidbody>();
            var moveBody = body && !body.isKinematic;
            var originalBodyVelocity = moveBody ? body.linearVelocity : Vector3.zero;
            var nextBodyVelocity = ImpulseRules.LaunchVelocity(originalBodyVelocity, speed);
            if (!ImpulseProjectileClassifier.Finite(originalVelocity) || !ImpulseProjectileClassifier.Finite(nextVelocity)
                || originalVelocity.sqrMagnitude <= 0 || !ImpulseRules.FiniteDamage(nextDamage)
                || moveBody && !ImpulseProjectileClassifier.Finite(nextBodyVelocity)) return;
            var committed = false;
            busy = true;
            try
            {
                committed = state.TryApply(cost, () => resource.Amount(player), amount => resource.TrySpend(player, amount), amount => resource.Refund(player, amount),
                    () =>
                    {
                        Velocity(projectile) = nextVelocity;
                        projectile.m_damage = nextDamage;
                        if (moveBody) body.linearVelocity = nextBodyVelocity;
                        // Persistent per-projectile receipt prevents repeat payment after
                        // reinitialization. Only this cosmetic bit is added to native sync.
                        zdo.Set(SorceryZdoKeys.Impulse.Applied, true);
                    },
                    () =>
                    {
                        Velocity(projectile) = originalVelocity;
                        projectile.m_damage = originalDamage;
                        if (moveBody) body.linearVelocity = originalBodyVelocity;
                        zdo.Set(SorceryZdoKeys.Impulse.Applied, false);
                    });
            }
            finally
            {
                busy = false;
            }
            if (committed)
            {
                // The existing per-projectile payment receipt guards repeated Setup calls and XP.
                if (skillGain > 0) skills.AddExperience(player, AbilityIds.Telekinesis, skillGain);
                AbilityEffectEvents.Emit(AbilityEffectKind.ImpulseCommitted, player, AbilityIds.Telekinesis,
                    body, Guid.NewGuid());
                ShockwaveLaunch.Publish(view, Guid.NewGuid(), projectile.transform.position, nextVelocity, ShockwaveAction.ImpulseProjectile);
                Visuals?.Track(projectile);
            }
        }

        // Setup can be called again by weapon mods. Preserve the CURRENT flight state,
        // not launch velocity, and never multiply or debit again on such callbacks.
        internal static RepeatSetup CaptureRepeat(Projectile projectile)
        {
            if (!Shots.TryGetValue(projectile, out var state) || !state.Applied) return null;
            var body = projectile.GetComponent<Rigidbody>();
            return new RepeatSetup { Velocity = Velocity(projectile), Damage = projectile.m_damage,
                Body = body, BodyVelocity = body && !body.isKinematic ? body.linearVelocity : Vector3.zero };
        }
        internal static void RestoreRepeat(Projectile projectile, RepeatSetup snapshot)
        {
            if (snapshot == null || !projectile) return;
            Velocity(projectile) = snapshot.Velocity;
            projectile.m_damage = snapshot.Damage;
            if (snapshot.Body && !snapshot.Body.isKinematic) snapshot.Body.linearVelocity = snapshot.BodyVelocity;
        }
        internal sealed class RepeatSetup
        {
            internal Vector3 Velocity, BodyVelocity;
            internal HitData.DamageTypes Damage;
            internal Rigidbody Body;
        }
        internal void Failure(Exception error)
        {
            if (errorLogged && !Config.DebugLogging.Value) return;
            errorLogged = true;
            log.LogError("Impulse enhancement failed; native weapon launch continues: " + error);
        }
        public void Dispose()
        {
            if (Current == this) Current = null;
            try { patches?.UnpatchSelf(); }
            catch (Exception error) { log.LogError("Impulse patch removal failed: " + error); }
            if (Visuals) { Visuals.Shutdown(); UnityEngine.Object.Destroy(Visuals); }
            Visuals = null;
        }
    }
}
