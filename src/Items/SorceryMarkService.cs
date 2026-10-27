using System;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Skills;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Items
{
    internal sealed class SorceryMarkService
    {
        private const double ProgressCostFraction = 0.10;
        private readonly SorceryPersistence persistence;
        private readonly SkillService skills;
        private readonly ManualLogSource logger;
        private readonly ConditionalWeakTable<Player, Attempt> attempts = new ConditionalWeakTable<Player, Attempt>();
        private sealed class Attempt { internal bool Busy; internal int Frame = -1; }
        internal SorceryMarkService(SorceryPersistence persistence, SkillService skills, ManualLogSource logger)
        { this.persistence = persistence; this.skills = skills; this.logger = logger; }
        // Tier lookup is intentionally explicit: unlocks alone never manufacture undefined tiers.
        private static string PrefabForTier(int tier) => tier == 1 ? SorceryPrefabIds.Items.SorcerersMark : null;
        internal double GetMarkCost(Player player)
        {
            var data = persistence.Snapshot(player);
            if (data == null || !SorceryMarkClaims.HasClaimed(data, data.highestUnlockedMarkTier)) return 0;
            var skill = skills.GetNativeProgress(player);
            return skill == null ? 0 : skills.GetTotalProgress(skill) * ProgressCostFraction;
        }
        internal string CanAcquireMark(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady
                || player.IsDead() || player.IsTeleporting() || player.InCutscene() || player.IsAttached() && !player.IsSitting()
                || !persistence.CanWrite(player)) return SorceryText.Unavailable;
            var data = persistence.Snapshot(player);
            if (!data.initiated) return SorceryText.Unavailable;
            var prefabId = PrefabForTier(data.highestUnlockedMarkTier);
            if (prefabId != null)
                foreach (var owned in player.GetInventory().GetAllItems())
                    if (owned.m_dropPrefab && Utils.GetPrefabName(owned.m_dropPrefab) == prefabId)
                        return SorceryText.MarkAlreadyOwned;
            var prefab = prefabId != null && ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(prefabId) : null;
            if (!prefab || !prefab.GetComponent<ItemDrop>()) return SorceryText.Unavailable;
            if (SorceryMarkClaims.HasClaimed(data, data.highestUnlockedMarkTier) && skills.GetNativeProgress(player) == null) return SorceryText.Unavailable;
            return player.GetInventory().CanAddItem(prefab, 1) ? null : SorceryText.InventoryFull;
        }
        internal string Acquire(Player player, bool confirmReplacement = false, int expectedTier = 0)
        {
            var rejection = CanAcquireMark(player);
            if (rejection != null) return rejection;
            var current = persistence.Snapshot(player);
            var tier = current.highestUnlockedMarkTier;
            if (expectedTier != 0 && tier != expectedTier) return SorceryText.Unavailable;
            var replacement = SorceryMarkClaims.HasClaimed(current, tier);
            if (replacement && !confirmReplacement) return SorceryText.MarkRestoreWarning;
            var attempt = attempts.GetValue(player, _ => new Attempt());
            if (attempt.Busy || attempt.Frame == Time.frameCount) return SorceryText.Unavailable;
            attempt.Busy = true;
            attempt.Frame = Time.frameCount;
            var inventory = player.GetInventory();
            ItemDrop.ItemData item = null;
            global::Skills.Skill skill = null;
            float oldLevel = 0, oldAccumulator = 0;
            var paid = false;
            var committed = false;
            try
            {
                var prefab = ObjectDB.instance.GetItemPrefab(PrefabForTier(tier));
                item = prefab.GetComponent<ItemDrop>().m_itemData.Clone();
                item.m_dropPrefab = prefab;
                item.m_stack = 1;
                item.m_equipped = false;
                // Mark has max stack 1: AddItem keeps this exact instance for safe rollback.
                if (!inventory.CanAddItem(item, 1)) return SorceryText.InventoryFull;
                if (replacement)
                {
                    skill = skills.GetNativeProgress(player);
                    if (skill == null) return SorceryText.Unavailable;
                    oldLevel = skill.m_level;
                    oldAccumulator = skill.m_accumulator;
                    var total = skills.GetTotalProgress(skill);
                    paid = true;
                    skills.SetTotalProgress(skill, total * (1.0 - ProgressCostFraction));
                }
                if (!inventory.AddItem(item) || !inventory.ContainsItem(item)) return SorceryText.InventoryFull;
                if (!persistence.Update(player, state => state.highestUnlockedMarkTier == tier
                    && SorceryMarkClaims.HasClaimed(state, tier) == replacement && SorceryMarkClaims.Record(state, tier)))
                    return SorceryText.Unavailable;
                committed = true;
                return SorceryText.MarkReceived;
            }
            catch (Exception exception)
            {
                logger.LogError("Sorcerer's Mark acquisition failed for local character: " + exception);
                return SorceryText.Unavailable;
            }
            finally
            {
                if (!committed)
                {
                    if (paid) { skill.m_level = oldLevel; skill.m_accumulator = oldAccumulator; }
                    if (item != null && inventory.ContainsItem(item)) inventory.RemoveItem(item);
                }
                attempt.Busy = false;
            }
        }
    }
}
