using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // Experimental local-only operations. Do not expose these through normal
    // ability input until server ownership, persistent transaction recovery
    // and inventory-mod compatibility have been implemented and tested.
    internal static class EntanglementDebugOperations
    {
        internal const float Range = 5f;
        private const float SelectionLifetime = 30f;
        // Standard managed reflection also works in FrameworkChecks without
        // initializing Harmony's Unity/Mono runtime discovery.
        private const BindingFlags NativeMembers = BindingFlags.Instance | BindingFlags.Static
            | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private static MethodInfo FindMethod(Type type, string name, Type[] parameters)
        {
            for (; type != null; type = type.BaseType)
            {
                var method = type.GetMethod(name, NativeMembers, null, parameters, null);
                if (method != null) return method;
            }
            return null;
        }
        private static FieldInfo FindField(Type type, string name)
        {
            for (; type != null; type = type.BaseType)
            {
                var field = type.GetField(name, NativeMembers);
                if (field != null) return field;
            }
            return null;
        }
        private static readonly MethodInfo Peers = FindMethod(typeof(ZNet), "GetPeers", Type.EmptyTypes);
        private static readonly MethodInfo Unequip = FindMethod(typeof(Humanoid), "UnequipItem",
            new[] { typeof(ItemDrop.ItemData), typeof(bool) });
        private static readonly MethodInfo Changed = FindMethod(typeof(Inventory), "Changed",
            new[] { typeof(bool), typeof(bool) });
        private static readonly FieldInfo Items = FindField(typeof(Inventory), "m_inventory");
        private static readonly FieldInfo HiddenLeft = FindField(typeof(Humanoid), "m_hiddenLeftItem");
        private static readonly FieldInfo HiddenRight = FindField(typeof(Humanoid), "m_hiddenRightItem");

        // Deliberately conservative initial catalog: identity and native melee
        // type must both match. This is not a two-item recipe; any pair from
        // the catalog is eligible. Extend against actual vanilla prefab dumps.
        private static readonly HashSet<string> Vanilla = new HashSet<string>(StringComparer.Ordinal)
        {
            "Club", "SwordBronze", "SwordIron", "SwordSilver", "SwordBlackmetal",
            "SwordMistwalker", "THSwordKrom", "MaceBronze", "MaceIron",
            "MaceSilver", "MaceNeedle", "KnifeFlint", "KnifeCopper",
            "KnifeChitin", "KnifeBlackMetal", "AxeStone", "AxeFlint", "AxeBronze",
            "AxeIron", "AxeBlackMetal", "Battleaxe", "BattleaxeCrystal",
            "AtgeirBronze", "AtgeirIron", "AtgeirBlackmetal", "AtgeirHimminAfl",
            "SpearFlint", "SpearBronze", "SpearElderbark", "SpearWolfFang", "SpearCarapace"
        };
        private static Player selector;
        private static ItemDrop selected;
        private static ItemDrop.ItemData selectedData;
        private static float expires;
        private static bool busy;

        internal static bool InventoryContractAvailable => Unequip != null && Changed != null
            && Items != null && Items.FieldType == typeof(List<ItemDrop.ItemData>)
            && HiddenLeft != null && HiddenRight != null;
        internal static bool PeerContractAvailable => Peers != null
            && typeof(ICollection).IsAssignableFrom(Peers.ReturnType);
        internal static bool CanUsePair(Player player, bool allowAttack = false) => PlayerAuthority.IsLocalOwner(player)
            && PlayerAuthority.IsWorldReady && (allowAttack ? AbilityInputState.CanInteract(player) && !player.InDodge() : AbilityInputState.CanCast(player))
            && ZNet.instance && (SoloWorld() || EntanglementVisualNetwork.Available);
        private static bool SoloWorld() => ZNet.instance && ZNet.instance.IsServer() && PeerContractAvailable
            && Peers.Invoke(ZNet.instance, null) is ICollection peers && peers.Count == 0;
        internal static bool Solo(Player player, bool allowAttack = false) => CanUsePair(player, allowAttack) && SoloWorld();

        internal static bool AllowedPrefab(string prefab) => Vanilla.Contains(prefab);

        internal static ItemDrop.ItemData ResolvePrefab(string name)
        {
            if (!AllowedPrefab(name) || !ZNetScene.instance) return null;
            foreach (var prefab in ZNetScene.instance.m_prefabs)
            {
                if (!prefab || !string.Equals(prefab.name, name, StringComparison.Ordinal)) continue;
                var drop = prefab.GetComponent<ItemDrop>();
                if (!drop || drop.m_itemData == null) return null;
                var template = drop.m_itemData.Clone();
                if (template == null || ReferenceEquals(template, drop.m_itemData)) return null;
                template.m_dropPrefab = prefab;
                template.m_stack = 1;
                template.m_equipped = false;
                return template;
            }
            return null;
        }

        internal static bool ValidDrop(Player player, ItemDrop drop, out ZNetView view)
        {
            view = drop ? drop.GetComponent<ZNetView>() : null;
            if (!drop || !view || !view.IsValid() || !view.IsOwner()
                || drop.m_itemData == null || drop.m_itemData.m_stack != 1
                || !drop.m_itemData.m_dropPrefab || !AllowedPrefab(drop.m_itemData.m_dropPrefab.name)
                || TelekinesisItemLocks.Locked(drop)) return false;
            var target = TelekinesisTargets.Resolve(drop.GetComponent<Rigidbody>());
            return target != null && target.CanControl(player)
                && target.DistanceTo(player.transform.position) <= Range
                && TelekinesisPermissions.Allowed(player.GetPlayerID(), player.transform.position,
                    drop.transform.position, TelekinesisNetworkObject.Radius(drop.gameObject));
        }

        internal static bool CanSelectPair(Player player) => Solo(player)
            || CanUsePair(player) && EntanglementPairNetwork.Ready && !EntanglementPairNetwork.Busy;

        internal static bool SelectableDrop(Player player, ItemDrop drop, out ZNetView view)
        {
            if (Solo(player)) return ValidDrop(player, drop, out view);
            view = drop ? drop.GetComponent<ZNetView>() : null;
            if (!drop || !view || !view.IsValid() || !EntanglementPairNetwork.ServerOwns(view.GetZDO())
                || drop.m_itemData == null || drop.m_itemData.m_stack != 1 || !drop.m_itemData.m_dropPrefab
                || !AllowedPrefab(drop.m_itemData.m_dropPrefab.name) || TelekinesisItemLocks.Locked(drop)) return false;
            var target = TelekinesisTargets.Resolve(drop.GetComponent<Rigidbody>());
            return target != null && target.CanRequest(player) && target.DistanceTo(player.transform.position) <= Range
                && TelekinesisPermissions.Allowed(player.GetPlayerID(), player.transform.position,
                    drop.transform.position, TelekinesisNetworkObject.Radius(drop.gameObject));
        }

        private static void ClearSelection()
        {
            selector = null; selected = null; selectedData = null; expires = 0;
        }

        internal static void Run(Player player, string action, ManualLogSource log)
        {
            if (action == "cancel") { ClearSelection(); log.LogInfo("[Entanglement] Selection cancelled."); return; }
            if (player && player.GetComponent<AbilityController>()?.HasSession == true)
            { log.LogWarning("[Entanglement] Finish the active ability session before debug operations."); return; }
            if (busy) { log.LogWarning("[Entanglement] An operation is already in progress."); return; }
            busy = true;
            try
            {
                if (!Solo(player) || !EntanglementItemPreparation.NativeContractAvailable)
                {
                    ClearSelection();
                    log.LogWarning("[Entanglement] Requires a solo local test world, compatible native API and an idle player.");
                    return;
                }
                if (action == "select") Select(player, log);
                else if (action == "swap") { ClearSelection(); Swap(player, log); }
                else if (action == "split") { ClearSelection(); Split(player, log); }
                else if (action == "inspect") Inspect(player, log);
                else log.LogInfo("[Entanglement] Use select twice, swap, split, inspect, or cancel.");
            }
            catch (Exception error)
            {
                ClearSelection();
                log.LogError("[Entanglement] Operation stopped: " + error);
            }
            finally { busy = false; }
        }

        private static void Select(Player player, ManualLogSource log)
        {
            if (selector != player || !selected || Time.unscaledTime > expires
                || !ReferenceEquals(selected.m_itemData, selectedData)
                || !ValidDrop(player, selected, out _)) ClearSelection();
            var targeting = TelekinesisTargeting.Resolve(player, Range, out var target);
            var drop = targeting.Success && target != null ? target.Body.GetComponent<ItemDrop>() : null;
            if (!ValidDrop(player, drop, out _))
            { log.LogInfo("[Entanglement] Aim at a supported, locally owned dropped weapon."); return; }
            if (!selected)
            {
                selector = player; selected = drop; selectedData = drop.m_itemData;
                expires = Time.unscaledTime + SelectionLifetime;
                log.LogInfo("[Entanglement] First form: " + drop.m_itemData.m_dropPrefab.name);
                return;
            }
            if (selected == drop) { log.LogInfo("[Entanglement] Choose a different physical item."); return; }
            var first = selected;
            ClearSelection();
            Combine(player, first, drop, log);
        }

        internal static bool Combine(Player player, ItemDrop first, ItemDrop second, ManualLogSource log)
        {
            if (!Solo(player) || first == second || !ValidDrop(player, first, out var a)
                || !ValidDrop(player, second, out var b)
                || a.GetZDO().m_uid.Equals(b.GetZDO().m_uid)) return false;
            var originalA = first.m_itemData;
            var originalB = second.m_itemData;
            if (!EntanglementItemPreparation.TryPreparePair(originalA, originalB, AllowedPrefab, out var carrier))
            { log.LogInfo("[Entanglement] Incompatible weapon data or already paired."); return false; }
            var receipt = originalB.Clone();
            if (receipt == null || ReferenceEquals(receipt, originalB)) return false;
            receipt.m_stack = 0; receipt.m_equipped = false;
            if (!Solo(player) || !ValidDrop(player, first, out _) || !ValidDrop(player, second, out _)
                || !ReferenceEquals(first.m_itemData, originalA) || !ReferenceEquals(second.m_itemData, originalB)) return false;

            // Reuse the FIRST native world object: no factory or third object.
            // Zero the second before exposing its metadata on the first. Existing
            // TelekinesisItemLocks reject zero-stack pickup and ownership requests.
            // This is a synchronous, solo-only transaction; crash recovery across
            // two independent ZDOs is not yet implemented.
            second.m_itemData = receipt;
            try
            {
                ItemDrop.SaveToZDO(receipt, b.GetZDO());
                first.m_itemData = carrier;
                ItemDrop.SaveToZDO(carrier, a.GetZDO());
            }
            catch (Exception error)
            {
                log.LogError("[Entanglement] Persistence failed; attempting ordered rollback: " + error);
                // Withdraw the paired representation before restoring the second.
                // If withdrawal is ambiguous, never expose an additional weapon.
                first.m_itemData = originalA;
                try { ItemDrop.SaveToZDO(originalA, a.GetZDO()); }
                catch (Exception rollbackError)
                {
                    first.m_itemData = carrier;
                    log.LogError("[Entanglement] Pair withdrawal uncertain; second retained as zero-count receipt. "
                        + "Restore a test-world backup rather than retrying. " + rollbackError);
                    return false;
                }
                second.m_itemData = originalB;
                try { ItemDrop.SaveToZDO(originalB, b.GetZDO()); }
                catch (Exception rollbackError)
                { log.LogError("[Entanglement] Original second form retained in memory; persistence uncertain: " + rollbackError); }
                return false;
            }
            // Both native writes returned. Failure to destroy the zero-count
            // receipt must never restore the consumed weapon or undo the pair.
            try { ZNetScene.instance.Destroy(second.gameObject); }
            catch (Exception error)
            { log.LogError("[Entanglement] Pair saved; zero-count cleanup failed: " + error); }
            log.LogInfo("[Entanglement] Paired " + originalA.m_dropPrefab.name + " + " + originalB.m_dropPrefab.name);
            // The pair is already committed to the first world object.
            // Reuse the established recall transaction for optional delivery;
            // inventory failure must never undo a successful pairing.
            try
            {
                if (RecallTransfer.TryTransfer(player, first, new Vector2i(-1, -1), log, inventoryQuickThrow: true))
                    log.LogInfo("[Entanglement] Paired weapon delivered to inventory.");
                else log.LogInfo("[Entanglement] Automatic inventory delivery unavailable; check the first world item.");
            }
            catch (Exception error)
            { log.LogError("[Entanglement] Pair committed; inventory delivery interrupted: " + error); }
            return true;
        }

        private static bool ExactSlot(Player player, Inventory inventory, List<ItemDrop.ItemData> list,
            ItemDrop.ItemData item, Vector2i slot)
        {
            return ReferenceEquals(player.GetInventory(), inventory)
                && ReferenceEquals(Items.GetValue(inventory), list)
                && ReferenceEquals(inventory.GetAllItems(), list)
                && ReferenceEquals(inventory.GetItemAt(slot.x, slot.y), item)
                && list.FindAll(candidate => ReferenceEquals(candidate, item)).Count == 1;
        }

        private static bool Hidden(Player player, ItemDrop.ItemData item) =>
            ReferenceEquals(HiddenLeft.GetValue(player), item) || ReferenceEquals(HiddenRight.GetValue(player), item);

        internal static void NotifyInventory(Player player, ItemDrop.ItemData item, ManualLogSource log)
        {
            if (!InventoryContractAvailable || !PlayerAuthority.IsLocalOwner(player)) return;
            var inventory = player.GetInventory();
            if (inventory == null || !inventory.ContainsItem(item)) return;
            try { Changed.Invoke(inventory, new object[] { true, true }); }
            catch (Exception error) { log.LogError("[Entanglement] Inactive wear persisted; inventory notification failed: " + error); }
        }

        private static void FlashEquippedWeapon(Player player, ManualLogSource log)
        {
            try
            {
                var gear = player.GetComponentInChildren<VisEquipment>(true);
                var slot = FindField(typeof(VisEquipment), "m_rightItemInstance");
                var instance = gear ? slot?.GetValue(gear) as GameObject : null;
                if (instance) SurfaceGlowSystem.Current?.Begin(instance)?.End(fast: true, flash: true);
            }
            catch (Exception error) { log.LogDebug("[Entanglement] Optional form flash unavailable: " + error.Message); }
        }

        internal static bool Swap(Player player, ManualLogSource log, string expectedToken = null)
        {
            if (!CanUsePair(player) || !InventoryContractAvailable) { log.LogWarning("[Entanglement] Owner or native inventory contract unavailable."); return false; }
            var source = player.RightItem;
            if (source == null || player.LeftItem != null || player.IsEquipActionQueued(source) || Hidden(player, source)
                || (expectedToken != null && !EntanglementItemPreparation.MatchesPairToken(source, expectedToken))
                || !EntanglementItemPreparation.TryPrepareSwap(source, ResolvePrefab, AllowedPrefab, out var next))
            { log.LogInfo("[Entanglement] Equip a paired right-hand weapon with an empty off-hand."); return false; }
            var inventory = player.GetInventory();
            var list = inventory.GetAllItems();
            var slot = source.m_gridPos;
            if (!ExactSlot(player, inventory, list, source, slot)
                || slot.x < 0 || slot.x >= inventory.GetWidth() || slot.y < 0
                || slot.y >= InventoryLayout.NormalRows(inventory)) return false;

            // Native unequip may invoke other mods. Revalidate exact references
            // and take a fresh snapshot after it returns, before the one list write.
            Unequip.Invoke(player, new object[] { source, false });
            if (!CanUsePair(player) || player.IsItemEquiped(source) || source.m_equipped
                || player.RightItem != null || player.LeftItem != null || Hidden(player, source)
                || player.IsEquipActionQueued(source) || !ExactSlot(player, inventory, list, source, slot)
                || (expectedToken != null && !EntanglementItemPreparation.MatchesPairToken(source, expectedToken))
                || !EntanglementItemPreparation.TryPrepareSwap(source, ResolvePrefab, AllowedPrefab, out next))
            {
                TryReequip(player, inventory, source, log);
                return false;
            }
            var index = list.FindIndex(item => ReferenceEquals(item, source));
            if (index < 0) { TryReequip(player, inventory, source, log); return false; }
            // Commit the sole inventory slot in one synchronous write. No
            // AddItem/RemoveItem pair that exposes both forms to callbacks.
            list[index] = next;
            try { Changed.Invoke(inventory, new object[] { true, true }); }
            catch (Exception error)
            {
                // A Changed callback may already have moved the replacement;
                // never reconstruct the old item after the commit.
                log.LogError("[Entanglement] Form committed; native inventory notification failed: " + error);
            }
            TryReequip(player, inventory, next, log);
            if (ReferenceEquals(player.RightItem, next)) FlashEquippedWeapon(player, log);
            else log.LogWarning("[Entanglement] New form committed to inventory but native equip did not complete.");
            log.LogInfo("[Entanglement] Active form: " + next.m_dropPrefab.name);
            return true;
        }

        // Split only into a verified empty normal inventory slot. Both
        // detached results are prepared before the live list is touched.
        // Never drop a fallback object when the inventory is full.
        internal static bool Split(Player player, ManualLogSource log)
        {
            if (!Solo(player) || !InventoryContractAvailable) return false;
            var source = player.RightItem;
            if (source == null || player.LeftItem != null || player.IsEquipActionQueued(source) || Hidden(player, source)
                || !EntanglementItemPreparation.TryPrepareSplit(source, ResolvePrefab, AllowedPrefab, out _, out _))
            { log.LogInfo("[Entanglement] Equip a paired weapon with an empty off-hand."); return false; }
            var inventory = player.GetInventory();
            var list = inventory.GetAllItems();
            var slot = source.m_gridPos;
            if (!ExactSlot(player, inventory, list, source, slot)
                || slot.x < 0 || slot.x >= inventory.GetWidth() || slot.y < 0
                || slot.y >= InventoryLayout.NormalRows(inventory)) return false;
            var free = InventoryQuickThrowRules.InventoryRecoverySlot(inventory, new Vector2i(-1, -1));
            if (free.x < 0) { log.LogInfo("[Entanglement] Split needs one free normal inventory slot; no changes made."); return false; }

            Unequip.Invoke(player, new object[] { source, false });
            if (!Solo(player) || player.IsItemEquiped(source) || source.m_equipped
                || player.RightItem != null || player.LeftItem != null || Hidden(player, source)
                || player.IsEquipActionQueued(source) || !ExactSlot(player, inventory, list, source, slot)
                || free.x >= inventory.GetWidth() || free.y >= InventoryLayout.NormalRows(inventory)
                || inventory.GetItemAt(free.x, free.y) != null
                || !EntanglementItemPreparation.TryPrepareSplit(source, ResolvePrefab, AllowedPrefab, out var first, out var second))
            {
                TryReequip(player, inventory, source, log);
                return false;
            }
            var index = list.FindIndex(item => ReferenceEquals(item, source));
            if (index < 0) { TryReequip(player, inventory, source, log); return false; }
            first.m_gridPos = slot;
            second.m_gridPos = free;
            // Allocate capacity before committing. No callbacks between the
            // two managed list writes; the old pair is no longer present when
            // inventory observers are notified. Never restore after Changed.
            try { if (list.Capacity < list.Count + 1) list.Capacity = list.Count + 1; }
            catch (Exception e) { log.LogError("[Entanglement] Split preparation failed: " + e); TryReequip(player, inventory, source, log); return false; }
            list[index] = first;
            list.Add(second);
            try { Changed.Invoke(inventory, new object[] { true, true }); }
            catch (Exception error) { log.LogError("[Entanglement] Split committed; inventory notification failed: " + error); }
            TryReequip(player, inventory, first, log);
            log.LogInfo("[Entanglement] Split: " + first.m_dropPrefab.name + " + " + second.m_dropPrefab.name);
            return true;
        }

        private static void Inspect(Player player, ManualLogSource log)
        {
            var item = player.RightItem;
            if (item == null || !item.m_dropPrefab || item.m_shared == null)
            { log.LogInfo("[Entanglement] Equip a supported weapon to inspect it."); return; }
            var animator = EntanglementCombatSession.AnimatorFor(player);
            log.LogInfo("[Entanglement] Native melee ready=" + (EntanglementNativeMelee.Current?.Ready == true)
                + "; animator=" + (animator ? animator.name : "(missing)"));
            void Describe(ItemDrop.ItemData weapon)
            {
                var attack = weapon.m_shared.m_attack;
                var timeline = EntanglementAttackTimeline.Resolve(animator, attack);
                log.LogInfo("[Entanglement] prefab=" + weapon.m_dropPrefab.name
                    + "; quality=" + weapon.m_quality + "; wear=" + weapon.m_durability
                    + "; supported=" + EntanglementNativeMelee.Supported(attack)
                    + "; reason=" + (EntanglementNativeMelee.UnsupportedReason(attack) ?? "none")
                    + "; trigger=" + (attack == null ? "(none)" : EntanglementAttackTimeline.Trigger(attack))
                    + "; clip=" + (timeline == null ? "(unresolved)" : timeline.Clip.name));
            }
            Describe(item);
            if (EntanglementItemPreparation.TryPrepareInactive(item, ResolvePrefab, AllowedPrefab, out var inactive, out _))
                Describe(inactive);
            EntanglementAttackTimeline.LogCandidates(animator, log);
        }

        private static void TryReequip(Player player, Inventory inventory, ItemDrop.ItemData item, ManualLogSource log)
        {
            try
            {
                if (CanUsePair(player) && ReferenceEquals(player.GetInventory(), inventory)
                    && inventory.ContainsItem(item) && player.RightItem == null && player.LeftItem == null)
                    player.EquipItem(item, false);
            }
            catch (Exception error) { log.LogError("[Entanglement] Item remains in inventory; equip failed: " + error); }
        }
    }
}
