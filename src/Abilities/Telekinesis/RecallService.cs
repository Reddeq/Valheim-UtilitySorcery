using System;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class RecallService : IDisposable
    {
        internal static RecallService Current { get; private set; }
        internal readonly RecallConfig Config;
        internal readonly Skills.SkillService Skills;
        internal readonly ManualLogSource Log;
        private readonly SorceryPersistence progression;
        private readonly SorceryAwakeningService awakening;
        private readonly Harmony patches;
        private readonly ConditionalWeakTable<Projectile, Shot> shots = new ConditionalWeakTable<Projectile, Shot>();
        private readonly ConditionalWeakTable<ItemDrop.ItemData, Shot> sourceUnits = new ConditionalWeakTable<ItemDrop.ItemData, Shot>();
        internal bool Ready => patches != null && WeaponProjectileLaunch.Ready;
        internal sealed class Shot
        {
            internal readonly RecallState State = new RecallState();
            internal readonly Guid Id = Guid.NewGuid();
            internal Player Owner;
            internal ItemDrop.ItemData Original;
            internal int Count;
            internal bool RecoveryAwarded;
            internal Vector2i Slot;
            internal InventoryQuickThrowOperation InventoryOperation;
        }
        internal RecallService(RecallConfig config, SorceryPersistence progression, SorceryAwakeningService awakening, Skills.SkillService skills, ManualLogSource log)
        {
            Config = config; Skills = skills; this.progression = progression; this.awakening = awakening; Log = log; Current = this;
            patches = RecallHooks.Install(log);
            config.Enabled.SettingChanged += Changed;
            awakening.Recalculate(Player.m_localPlayer);
        }
        private void Changed(object sender, EventArgs args) => awakening.Recalculate(Player.m_localPlayer);
        internal bool Enabled(Player player) => Ready && Config.Enabled.Value && PlayerAuthority.IsLocalOwner(player)
            && !player.IsDead() && !player.IsTeleporting() && progression.IsAwakened(player)
            && progression.AbilityAssigned(player, AbilityIds.Telekinesis)
            && progression.ModifierEnabled(player, AbilityIds.Telekinesis, ModifierIds.Recall);
        internal void ApplyReserve(Player player, ref float maximum)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            var enabled = Enabled(player);
            maximum = RecallRules.Reserve(maximum, AbilityBalanceRuntime.Get(player, AbilityIds.Telekinesis, ModifierIds.Recall).Reserve, enabled, out var available);
            var zdo = player.GetComponent<ZNetView>().GetZDO();
            var state = !enabled ? 0 : available ? 2 : 1;
            if (zdo.GetInt(SorceryZdoKeys.Recall.Indicator) != state) zdo.Set(SorceryZdoKeys.Recall.Indicator, state);
        }
        internal bool Available(Player player)
        {
            if (!Enabled(player)) return false;
            return player.GetComponent<ZNetView>().GetZDO().GetInt(SorceryZdoKeys.Recall.Indicator) == 2;
        }
        internal void Observe(Projectile projectile, Character owner, HitData hit, ItemDrop.ItemData item, Attack attack)
        {
            if (!projectile || !(owner is Player player) || !Available(player) || shots.TryGetValue(projectile, out _)) return;
            // Recall deliberately has stricter semantics than Impulse. Native respawn
            // must use THIS inventory item and the attack must consume that item.
            if (attack == null || !attack.m_consumeItem || !projectile.m_respawnItemOnHit
                || !ReferenceEquals(projectile.m_spawnItem, item) || item == null || !item.IsWeapon()
                // A null-target native TTL expiry must reach the item-respawn branch,
                // without requiring ground or creating a secondary attack/effect.
                || projectile.m_groundHitOnly || projectile.m_spawnOnHit
                || projectile.m_randomSpawnOnHit != null && projectile.m_randomSpawnOnHit.Count != 0
                || (projectile.m_type & ProjectileType.Harpoon) != 0 || projectile.GetComponent<LineConnect>()
                || ImpulseProjectileClassifier.Classify(projectile, owner, hit, item, attack) != ImpulseRejection.None
                || !player.GetInventory().ContainsItem(item)) return;
            var view = projectile.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner()) return;
            // A shotgun-style mod can create multiple projectiles before consuming
            // one weapon. Only one pending projectile may claim that source unit.
            if (sourceUnits.TryGetValue(item, out var previous) && previous.State.Phase == RecallPhase.Thrown
                && previous.Count == item.m_stack) return;
            var shot = new Shot { Owner = player, Original = item, Count = item.m_stack, Slot = item.m_gridPos };
            shots.Add(projectile, shot);
            sourceUnits.Remove(item); sourceUnits.Add(item, shot);
            projectile.gameObject.AddComponent<RecallWorldTracking>().Initialize(this, shot, projectile);
        }
        internal Shot DropTicket(Projectile projectile, ItemDrop.ItemData source) => projectile
            && shots.TryGetValue(projectile, out var shot) && ReferenceEquals(source, shot.Original) ? shot : null;
        internal bool BeginInventoryReturn(InventoryQuickThrowOperation operation)
        {
            var drop=operation.Drop;
            if(!operation.Recall || !Available(operation.Owner) || !drop || !InventoryQuickThrowRules.Equipment(drop.m_itemData)
                ||drop.m_itemData.m_stack!=1 || operation.State.Phase!=InventoryThrowPhase.ImpactResolved
                ||operation.Owner.GetInventory().ContainsItem(drop.m_itemData) || TelekinesisItemLocks.Locked(drop))return false;
            var view=drop.GetComponent<ZNetView>();
            if(!view || !view.IsValid() || !view.IsOwner() || !drop.GetComponent<ZSyncTransform>() || drop.GetComponent<RecallFlight>())return false;
            var shot=new Shot{Owner=operation.Owner,Original=drop.m_itemData,Count=1,Slot=operation.Slot,InventoryOperation=operation};
            if(!shot.State.MoveTo(RecallPhase.Landed))return false;
            drop.gameObject.AddComponent<RecallWorldTracking>().Initialize(this,shot);
            drop.gameObject.AddComponent<RecallFlight>().Initialize(this,shot);
            return true;
        }
        internal void Dropped(Projectile projectile, ItemDrop.ItemData source, ItemDrop drop)
        {
            if (!projectile || !drop || !shots.TryGetValue(projectile, out var shot) || shot.State.Phase != RecallPhase.Thrown
                || !ReferenceEquals(source, shot.Original) || !Available(shot.Owner)
                || !RecallRules.Removed(shot.Owner.GetInventory().ContainsItem(shot.Original), shot.Count, shot.Original.m_stack)
                || drop.m_itemData.m_stack != 1 || TelekinesisItemLocks.Locked(drop)) return;
            var view = drop.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner() || !drop.GetComponent<ZSyncTransform>()) return;
            if (!shot.State.MoveTo(RecallPhase.Landed)) return;
            if (Config.DebugLogging.Value) Log.LogDebug("Recall tracking throw " + shot.Id + " as item " + view.GetZDO().m_uid);
            drop.gameObject.AddComponent<RecallFlight>().Initialize(this, shot);
            if (shot.State.Phase == RecallPhase.Landed || shot.State.Phase == RecallPhase.Returning)
                drop.gameObject.AddComponent<RecallWorldTracking>().Initialize(this, shot);
        }
        public void Dispose()
        {
            if (Current == this) Current = null;
            RecallWorldTracking.Shutdown();
            RecallItemVfx.Shutdown();
            Config.Enabled.SettingChanged -= Changed;
            foreach (var flight in UnityEngine.Object.FindObjectsByType<RecallFlight>(FindObjectsInactive.Include, FindObjectsSortMode.None)) flight.Cancel();
            try { patches?.UnpatchSelf(); } catch (Exception error) { Log.LogError("Recall hook cleanup failed: " + error); }
            awakening.Recalculate(Player.m_localPlayer);
        }
    }
}
