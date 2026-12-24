using System;
using BepInEx.Logging;
using UnityEngine;
using ReddeqsUtilitySorcery.Concentration;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class WaterWard
    {
        internal static WaterWard Current { get; set; }
        private readonly SorceryPersistence progression;
        private readonly TelekinesisConfig config;
        private readonly ManualLogSource log;
        private Player owner;
        private ConcentrationPool grantedPool;
        private Player loading;
        private int state;
        private bool pendingWave;
        private bool removingWet;
        private bool deferredDry;
        private float retryVisualAt, warnVisualAt;

        internal WaterWard(SorceryPersistence progression, TelekinesisConfig config, ManualLogSource log)
        {
            this.progression = progression;
            this.config = config;
            this.log = log;
        }

        internal int StateFor(Player player) => player && ReferenceEquals(owner, player)
            && !ReferenceEquals(loading, player) && PlayerAuthority.IsLocalOwner(player)
            && config.Enabled.Value ? state : 0;

        internal int Apply(Player player, ref float capacity)
        {
            const string tele = AbilityIds.Telekinesis;
            if (Current != this) return 0;
            bool enabled = config.Enabled.Value && progression.ModifierEnabled(player, tele, ModifierIds.WaterWard);
            bool assigned = enabled && progression.AbilityAssigned(player, tele);
            // A selected but unsupported ward is unavailable, not funded.
            if (!WaterWardHooks.Ready) return assigned ? 1 : 0;
            float cost = assigned ? AbilityBalanceRuntime.Get(player, tele, ModifierIds.WaterWard).Reserve : 0f;
            capacity = Claim(capacity, cost, assigned, enabled, out int result);
            return result;
        }

        internal void AfterConfigure(Player player, ConcentrationPool pool, int grant)
        {
            if (grant != 2 || !ReferenceEquals(owner, player) || !ReferenceEquals(grantedPool, pool))
            {
                pendingWave = false;
                deferredDry = false;
            }
            if (!ReferenceEquals(owner, player))
                retryVisualAt = warnVisualAt = 0f;
            owner = player;
            grantedPool = pool;
            state = grant;
            DryExisting(player);
        }

        internal void BeginLoad(Player player)
        {
            if (!ReferenceEquals(player, Player.m_localPlayer)) return;
            loading = player;
            ResetGrant();
        }

        internal void EndLoad(Player player, bool success)
        {
            if (!ReferenceEquals(loading, player)) return;
            loading = null;
            if (success) DryExisting(player);
            else ResetGrant();
        }

        private void ResetGrant()
        {
            owner = null;
            grantedPool = null;
            state = 0;
            pendingWave = false;
            deferredDry = false;
        }

        internal static bool Protects(int grant, bool local, bool sameManager, bool ready, bool living) =>
            grant == 2 && local && sameManager && ready && living;

        internal static bool Allow(SEMan manager, int hash, ref StatusEffect result)
        {
            var ward = Current;
            if (ward == null || !WaterWardHooks.Ready || hash != SEMan.s_statusEffectWet || !ward.config.Enabled.Value) return true;
            var player = Player.m_localPlayer;
            if (!player || manager == null || !ReferenceEquals(manager, player.GetSEMan())
                || ReferenceEquals(ward.loading, player)) return true;
            if (!PlayerAuthority.IsWorldReady || player.IsDead() || player.IsTeleporting())
            {
                // A native Wet application is allowed during transitions. Clear it once
                // the same funded owner becomes eligible again, even if now under cover.
                if (ward.StateFor(player) == 2) ward.deferredDry = true;
                return true;
            }
            var service = ConcentrationService.Current;
            if (!service) return true;
            var pool = service.Get(player);
            if (pool == null) return true;
            // A first Get may calculate the grant; a reused player may already have a pool.
            if (!ReferenceEquals(ward.grantedPool, pool)) service.Recalculate(player);
            if (!ReferenceEquals(ward.grantedPool, pool)
                || !Protects(ward.StateFor(player), ReferenceEquals(player, Player.m_localPlayer),
                    ReferenceEquals(manager, player.GetSEMan()), PlayerAuthority.IsWorldReady,
                    !player.IsDead() && !player.IsTeleporting())) return true;

            // Usually absent: avoid scanning the effect list on every rain/water tick.
            ward.RemoveExisting(manager);
            ward.pendingWave = true;
            result = null;
            return false;
        }

        private bool RemoveExisting(SEMan manager)
        {
            int wet = SEMan.s_statusEffectWet;
            if (removingWet || !manager.HaveStatusEffect(wet)) return false;
            removingWet = true;
            try { return manager.RemoveStatusEffect(wet, quiet: true); }
            finally { removingWet = false; }
        }

        private void DryExisting(Player player)
        {
            if (StateFor(player) != 2 || !WaterWardHooks.Ready) { deferredDry = false; return; }
            if (!PlayerAuthority.IsWorldReady || player.IsDead() || player.IsTeleporting())
            { deferredDry = true; return; }
            var manager = player.GetSEMan();
            deferredDry = manager == null;
            if (manager != null && RemoveExisting(manager)) pendingWave = true;
        }

        internal bool CanRender(Player player) => WaterWardHooks.Ready && StateFor(player) == 2
            && PlayerAuthority.IsWorldReady && !player.IsDead() && !player.IsTeleporting()
            && !ShiftVfxSystem.Headless && progression.ShowWaterWardVisual(player);

        internal void ReportVisualFailure(Exception error)
        {
            var now = Time.unscaledTime;
            retryVisualAt = now + 5f;
            if (now < warnVisualAt) return;
            warnVisualAt = now + 30f;
            log?.LogWarning("Water Ward visual failed; Wet protection remains active: " + error);
        }

        internal void FlushWave()
        {
            if (deferredDry && CanResumeDrying()) DryExisting(owner);
            if (!pendingWave) return;
            pendingWave = false;
            var player = owner;
            if (Time.unscaledTime < retryVisualAt || !CanRender(player) || !progression.IsAwakened(player)) return;
            try
            {
                if (!SpectralShiftVfx.PlayWetWave(player))
                    retryVisualAt = Time.unscaledTime + 1f; // Missing body/shader: no per-frame retries.
            }
            catch (Exception error) { ReportVisualFailure(error); }
        }

        private bool CanResumeDrying()
        {
            if (StateFor(owner) != 2 || !WaterWardHooks.Ready)
            { deferredDry = false; return false; }
            return PlayerAuthority.IsWorldReady && !owner.IsDead() && !owner.IsTeleporting();
        }

        // Same disabled / unavailable / reserved values as the trance reserve status.
        internal static float Claim(float capacity, float cost, bool assigned, bool enabled, out int state)
        {
            bool selected = assigned && enabled;
            float remaining = RecallRules.Reserve(capacity, cost, selected, out bool paid);
            state = !selected ? 0 : paid ? 2 : 1;
            return remaining;
        }
    }
}
