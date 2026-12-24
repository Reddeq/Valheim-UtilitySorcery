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
        private Player owner;
        private ConcentrationPool grantedPool;
        private Player loading;
        private int state;
        private bool pendingWave;
        private bool removingWet;

        internal WaterWard(SorceryPersistence progression, TelekinesisConfig config)
        {
            this.progression = progression;
            this.config = config;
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
            float cost = assigned ? AbilityBalanceRuntime.Get(player, tele, ModifierIds.WaterWard).Reserve : 0f;
            capacity = Claim(capacity, cost, assigned, enabled, out int result);
            return result;
        }

        internal void AfterConfigure(Player player, ConcentrationPool pool, int grant)
        {
            if (grant != 2 || !ReferenceEquals(owner, player) || !ReferenceEquals(grantedPool, pool))
                pendingWave = false;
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
        }

        internal static bool Protects(int grant, bool local, bool sameManager, bool ready, bool living) =>
            grant == 2 && local && sameManager && ready && living;

        internal static bool Allow(SEMan manager, int hash, ref StatusEffect result)
        {
            var ward = Current;
            if (ward == null || hash != SEMan.s_statusEffectWet || !ward.config.Enabled.Value) return true;
            var player = Player.m_localPlayer;
            if (!player || manager == null || !ReferenceEquals(manager, player.GetSEMan())
                || ReferenceEquals(ward.loading, player) || !PlayerAuthority.IsWorldReady
                || player.IsDead() || player.IsTeleporting()) return true;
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
            if (StateFor(player) != 2 || !PlayerAuthority.IsWorldReady || player.IsDead() || player.IsTeleporting()) return;
            var manager = player.GetSEMan();
            if (manager != null && RemoveExisting(manager)) pendingWave = true;
        }

        internal void FlushWave()
        {
            if (!pendingWave) return;
            pendingWave = false;
            var player = owner;
            if (StateFor(player) != 2 || !PlayerAuthority.IsWorldReady || player.IsDead() || player.IsTeleporting()
                || ShiftVfxSystem.Headless || !progression.IsAwakened(player)) return;
            SpectralShiftVfx.PlayWetWave(player);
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
