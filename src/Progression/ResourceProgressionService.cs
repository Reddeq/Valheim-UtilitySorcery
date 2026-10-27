using ReddeqsUtilitySorcery.Localization;
using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Progression
{
    // Inventory and progression are owned on the same client/main thread. Never send an RPC
    // claiming a paid reward; the actual item removal and grant run as one local transaction.
    internal sealed class ResourceProgressionService
    {
        // Native Changed is private. GetAllItems returns the actual native list (verified IL).
        // Reserve without firing inventory callbacks halfway through the save transaction, then
        // notify once after commit/rollback. This preserves exact stack/item references and slots.
        private static readonly Action<Inventory, bool, bool> InventoryChanged = (Action<Inventory, bool, bool>)Delegate.CreateDelegate(
            typeof(Action<Inventory, bool, bool>), AccessTools.Method(typeof(Inventory), "Changed", new[] { typeof(bool), typeof(bool) }));
        internal sealed class Requirement
        {
            internal string Ability, Modifier, Item;
            internal Func<int> Amount;
            internal Func<PlayerSorceryData, bool> Prerequisite;
        }
        private readonly List<Requirement> requirements = new List<Requirement>();
        private readonly SorceryPersistence persistence;
        private readonly ProgressionService progression;
        private readonly TranceAccessService access;
        private readonly EarlyProgressionConfig config;
        private readonly ManualLogSource log;
        private bool busy;
        private int lastFrame = -1;
        internal ResourceProgressionService(SorceryPersistence persistence, ProgressionService progression,
            TranceAccessService access, EarlyProgressionConfig config, ManualLogSource log)
        {
            this.persistence = persistence; this.progression = progression; this.access = access; this.config = config; this.log = log;
            Register(new Requirement { Ability = ModConstants.BlinkId, Item = SorceryPrefabIds.Items.BlinkRuneHide, Amount = () => config.BlinkCost.Value });
            Register(new Requirement { Ability = Abilities.Telekinesis.TelekinesisIds.Ability,
                Item = SorceryPrefabIds.Items.TelekinesisRuneHide, Amount = () => 1 });
            Register(new Requirement { Ability = ModConstants.BlinkId, Modifier = ModConstants.AllowAirBlinkParameter,
                Item = SorceryPrefabIds.Items.BlinkRuneHide, Amount = () => config.AirBlinkCost.Value,
                Prerequisite = data => SorceryProgression.FindAbility(data, ModConstants.BlinkId) != null });
        }
        internal void Register(Requirement requirement)
        {
            if (requirement == null || string.IsNullOrEmpty(requirement.Item) || requirement.Amount == null
                || requirements.Exists(r => r.Ability == requirement.Ability && r.Modifier == requirement.Modifier))
                throw new ArgumentException("Invalid or duplicate progression requirement.");
            requirements.Add(requirement);
        }
        internal int Cost(string ability, string modifier = null) => config.ResourceRequirementsEnabled.Value
            ? requirements.Find(r => r.Ability == ability && r.Modifier == modifier)?.Amount() ?? 0 : 0;
        internal string ItemName(string ability, string modifier = null) =>
            requirements.Find(r => r.Ability == ability && r.Modifier == modifier)?.Item == SorceryPrefabIds.Items.TelekinesisRuneHide
                ? SorceryLocalizationKeys.Items.TelekinesisRuneHideName : SorceryLocalizationKeys.Items.BlinkRuneHideName;
        // Read-only quote from the same rule used by Purchase; UI never duplicates item IDs or costs.
        internal bool Inspect(Player player, string ability, string modifier, out int required, out int owned, out bool prerequisites)
        {
            var rule = requirements.Find(r => r.Ability == ability && r.Modifier == modifier);
            required = Cost(ability, modifier);
            owned = 0;
            var data = player ? persistence.Snapshot(player) : null;
            prerequisites = data != null && data.TranceUnlocked && (rule?.Prerequisite == null || rule.Prerequisite(data));
            if (rule == null || !player) return false;
            foreach (var item in player.GetInventory().GetAllItems())
                if (item.m_dropPrefab?.name == rule.Item) owned += item.m_stack;
            return config.ResourceRequirementsEnabled.Value && required > 0;
        }
        internal bool Purchase(Player player, string ability, string modifier = null)
        {
            var rule = requirements.Find(r => r.Ability == ability && r.Modifier == modifier);
            if (rule == null || !config.ResourceRequirementsEnabled.Value || !access.CanOpenTrance(player)) return false;
            var data = persistence.Snapshot(player);
            if (data == null || !data.TranceUnlocked || rule.Prerequisite != null && !rule.Prerequisite(data)
                || (modifier == null ? SorceryProgression.FindAbility(data, ability) != null : SorceryProgression.ModifierLearned(data, ability, modifier))) return false;
            return Spend(player, rule.Item, rule.Amount(), () => modifier == null
                ? progression.UnlockAbility(player, ability) : progression.UnlockModifier(player, ability, modifier));
        }
        internal bool Awaken(Player player, ItemDrop.ItemData potion)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady || player.IsDead()
                || potion?.m_dropPrefab?.name != SorceryPrefabIds.Items.SorcerersPotion || !persistence.CanWrite(player)
                || persistence.Snapshot(player).FirstAwakeningCompleted) return false;
            return Spend(player, SorceryPrefabIds.Items.SorcerersPotion, 1,
                () => persistence.Update(player, SorceryProgression.FirstAwakening), potion);
        }
        private bool Spend(Player player, string itemId, int amount, Func<bool> grant, ItemDrop.ItemData exact = null)
        {
            if (busy || lastFrame == Time.frameCount || amount <= 0) return false;
            var inventory = player.GetInventory();
            var available = 0;
            var stacks = new List<KeyValuePair<ItemDrop.ItemData, int>>();
            foreach (var item in inventory.GetAllItems())
            {
                if (item.m_dropPrefab?.name != itemId || exact != null && item != exact) continue;
                var count = Math.Min(item.m_stack, amount - available);
                if (count > 0) { stacks.Add(new KeyValuePair<ItemDrop.ItemData, int>(item, count)); available += count; }
                if (available == amount) break;
            }
            if (available != amount) return false;
            busy = true; lastFrame = Time.frameCount;
            var live = inventory.GetAllItems();
            var previousItems = new List<ItemDrop.ItemData>(live);
            var previousCounts = new Dictionary<ItemDrop.ItemData, int>();
            var committed = false;
            try
            {
                foreach (var stack in stacks)
                {
                    if (!live.Contains(stack.Key) || stack.Key.m_stack < stack.Value) return false;
                    previousCounts.Add(stack.Key, stack.Key.m_stack);
                    stack.Key.m_stack -= stack.Value;
                    if (stack.Key.m_stack == 0) live.Remove(stack.Key);
                }
                committed = grant();
                return committed;
            }
            catch (Exception error) { log.LogError("Resource progression transaction failed: " + error); return false; }
            finally
            {
                if (!committed)
                    foreach (var stack in previousCounts)
                    {
                        stack.Key.m_stack = stack.Value;
                        if (!live.Contains(stack.Key)) live.Insert(Math.Min(previousItems.IndexOf(stack.Key), live.Count), stack.Key);
                    }
                try { if (previousCounts.Count > 0) InventoryChanged(inventory, false, false); }
                catch (Exception error) { log.LogWarning("Inventory refresh after progression transaction failed: " + error); }
                finally { busy = false; }
            }
        }
    }
}
