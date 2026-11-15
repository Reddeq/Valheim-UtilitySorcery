using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamContentAdmission { Reject, Apply, Replay }
    internal static class DreamContentTransactions
    {
        internal static DreamContentAdmission Admit(DreamRun run, int floor, int sequence, long checkpoint, string request)
        {
            if (run.state != DreamRunState.Active || run.floor != floor || run.content?.placed != true) return DreamContentAdmission.Reject;
            if (run.content.operations.Contains(request)) return DreamContentAdmission.Replay;
            return Matches(run, floor, sequence, checkpoint) ? DreamContentAdmission.Apply : DreamContentAdmission.Reject;
        }
        internal static bool Matches(DreamRun run, int floor, int sequence, long checkpoint)
            => run.state == DreamRunState.Active && run.content?.placed == true && run.floor == floor
                && run.content.sequence == sequence && run.content.sequence < DreamFloorContent.OperationLimit(run.content) && checkpoint > run.checkpoint;
        internal static bool Near(DreamRun run, DreamPoint objectPosition, DreamPoint playerPosition)
        {
            var d = DreamFloorPlanner.Sub(DreamFloorPlanner.Add(run.region, objectPosition), playerPosition);
            return d.Finite && d.x * d.x + d.y * d.y + d.z * d.z <= 12.25f;
        }
        internal static Inventory Decode(DreamCharacterState state, string run)
        {
            var inventory = new Inventory("Dream transaction", null, state.inventoryWidth == 0 ? 8 : state.inventoryWidth,
                state.inventoryHeight == 0 ? 4 : state.inventoryHeight);
            var package = new ZPackage(Convert.FromBase64String(state.inventory));
            if (package.ReadInt() != 110) throw new FormatException("Unsupported dream inventory schema.");
            int count = package.ReadUShort(); package.SetPos(0);
            if (count > inventory.GetWidth() * inventory.GetHeight()) throw new FormatException("Dream inventory over capacity.");
            inventory.Load(package);
            if (inventory.NrOfItems() != count) throw new InvalidOperationException("Dream item prefab missing; transaction rejected.");
            var slots = new HashSet<Vector2i>();
            foreach (var item in inventory.GetAllItems())
                if (item.m_gridPos.x < 0 || item.m_gridPos.x >= inventory.GetWidth() || item.m_gridPos.y < 0 || item.m_gridPos.y >= inventory.GetHeight()
                    || !slots.Add(item.m_gridPos) || item.m_stack < 1 || item.m_stack > item.m_shared.m_maxStackSize
                    || item.m_quality < 1 || item.m_quality > item.m_shared.m_maxQuality
                    || !item.m_customData.TryGetValue(DreamItemBoundary.ItemTag, out var tag) || tag != run)
                    throw new FormatException("Invalid or foreign dream transaction item.");
            foreach (var item in inventory.GetAllItems())
                item.m_durability = InventoryDurability(item.m_durability, item.m_shared.m_useDurability);
            DreamItemProvenance.AcceptSnapshot(inventory, run);
            DreamItemBoundary.Bind(inventory, run, state.inventoryLootRows);
            return inventory;
        }
        internal static float InventoryDurability(float value, bool wears)
        {
            // Native wear subtracts past zero before unequipping broken gear.
            // Treat it as broken in the detached transaction, not a foreign item.
            if (!DreamPoint.FiniteValue(value) || value < 0 && !wears)
                throw new FormatException("Invalid dream transaction durability.");
            return Math.Max(0, value);
        }
        internal static bool Grant(Inventory inventory, string run, string prefabName, int amount)
        {
            var prefab = ObjectDB.instance.GetItemPrefab(prefabName);
            var drop = prefab ? prefab.GetComponent<ItemDrop>() : null;
            if (!drop) throw new InvalidOperationException("Missing allowlisted dream item: " + prefabName);
            var item = drop.m_itemData.Clone(); item.m_dropPrefab = prefab;
            return GrantItem(inventory, run, item, amount);
        }
        internal static bool GrantItem(Inventory inventory, string run, ItemDrop.ItemData prototype, int amount)
        {
            if (amount < 1 || prototype?.m_shared == null || prototype.m_shared.m_maxStackSize < 1) throw new InvalidOperationException("Invalid dream item quantity.");
            var item = prototype.Clone(); item.m_stack = Math.Min(amount, item.m_shared.m_maxStackSize); item.m_quality = 1;
            item.m_equipped = false; item.m_durability = item.GetMaxDurability();
            if (!DreamItemProvenance.Establish(item, run, "authorized-reward", true) || !DreamItemProvenance.Complete(item, run))
                throw DreamItemProvenance.Rejected(item, run, "grant", "conflicting-reward-tag");
            if (!inventory.CanAddItem(item, amount)) return false;
            while (amount > 0)
            {
                int size = Math.Min(amount, item.m_shared.m_maxStackSize);
                var stack = item.Clone(); stack.m_stack = size;
                if (!inventory.AddItem(stack)) return false;
                amount -= size;
            }
            return true;
        }
        internal static void SaveInventory(Inventory inventory, DreamCharacterState state)
        { var package = new ZPackage(); inventory.Save(package); state.inventory = Convert.ToBase64String(package.GetArray()); }
        internal static ItemDrop.ItemData Duplicate(Inventory inventory, string prefab)
            => inventory.GetAllItems().Where(i => i.m_dropPrefab && string.Equals(i.m_dropPrefab.name, prefab, StringComparison.Ordinal))
                .OrderBy(i => i.m_quality < i.m_shared.m_maxQuality ? 0 : DreamRepairRules.NeedsRepair(i) ? 1 : 2)
                .ThenByDescending(i => i.m_equipped)
                .ThenBy(i => i.m_gridPos.y).ThenBy(i => i.m_gridPos.x).FirstOrDefault();
        internal static bool Gear(DreamFind find) => find.category == DreamLootCategory.Weapon || find.category == DreamLootCategory.Equipment;
        internal static int Sale(DreamFind find) => find.category == DreamLootCategory.Coins || find.prefab == DreamFragments.Prefab ? 0
            : find.sellPrice > 0 ? find.sellPrice : DreamLootCatalog.Current.SellPrice(find.prefab, find.category, find.tier);
        // Reward selection has no world side effects. The caller validates the
        // exact duplicate, then persists inventory and find consumption together.
        internal static bool Reward(DreamFind find, string operation, ItemDrop.ItemData duplicate, Func<string, int, bool> grant)
        {
            if (operation == "sell") { int price = Sale(find); return price > 0 && grant("Coins", price); }
            if (operation != "loot") return false;
            return duplicate != null ? ImproveDuplicate(duplicate) : grant(find.prefab, find.amount);
        }
        internal static bool ImproveDuplicate(ItemDrop.ItemData item) => item.m_quality < item.m_shared.m_maxQuality
            ? DreamUpgradeRules.UpgradeItem(item) : DreamRepairRules.RepairItem(item);
        internal static bool CanImproveDuplicate(ItemDrop.ItemData item, string run)
            => DreamUpgradeRules.Maintainable(item, run)
                && (item.m_quality < item.m_shared.m_maxQuality || DreamRepairRules.NeedsRepair(item));
        internal static int Coins(Inventory inventory) => inventory.GetAllItems()
            .Where(i => i.m_dropPrefab && i.m_dropPrefab.name == "Coins").Sum(i => i.m_stack);
        internal static bool Pay(Inventory inventory, int price)
        {
            if (price < 1 || Coins(inventory) < price) return false;
            foreach (var coins in inventory.GetAllItems().Where(i => i.m_dropPrefab && i.m_dropPrefab.name == "Coins").ToArray())
            {
                int amount = Math.Min(coins.m_stack, price);
                if (!inventory.RemoveItem(coins, amount)) throw new InvalidOperationException("Dream coin removal failed.");
                price -= amount; if (price == 0) return true;
            }
            throw new InvalidOperationException("Dream currency count changed during detached transaction.");
        }
        internal static bool Apply(DreamRun run, string operation, string target, int x, int y, int quality, DreamCharacterState state, DreamPoint position)
        {
            if (operation == "upgrade" || operation == "repair")
            {
                var npc = run.content.encounter;
                if (npc?.kind != DreamEncounterKind.Craftsman
                    || !Near(run, npc.position, position) || !Near(run, npc.position, state.position)) return false;
                var items = Decode(state, run.id); var item = items.GetItemAt(x, y);
                if (!DreamRepairRules.Eligible(item, run.id, out int technology) || item.m_dropPrefab.name != target
                    || item.m_quality != quality) return false;
                int baseCost = run.content.upgradeBaseCost == 0 ? 8 : run.content.upgradeBaseCost;
                int price;
                if (operation == "repair")
                {
                    if (!DreamRepairRules.NeedsRepair(item)) return false;
                    price = DreamRepairRules.Price(DreamRepairRules.Value(technology, quality, baseCost), item.m_durability, item.GetMaxDurability());
                    if (!Pay(items, price) || !DreamRepairRules.RepairItem(item)) return false;
                }
                else
                {
                    if (!DreamUpgradeRules.CanUpgrade(item, run.id) || quality >= item.m_shared.m_maxQuality) return false;
                    price = DreamUpgradeRules.Price(technology, quality, baseCost);
                    if (!Pay(items, price) || !DreamUpgradeRules.UpgradeItem(item)) return false;
                }
                SaveInventory(items, state); return true;
            }
            if (operation == "buy")
            {
                var npc = run.content.encounter;
                if (npc?.kind != DreamEncounterKind.Merchant || !Near(run, npc.position, position) || !Near(run, npc.position, state.position)) return false;
                var offer = npc.offers.Find(o => o.id == target);
                if (offer == null || offer.sold) return false;
                var items = Decode(state, run.id);
                // Grant checks capacity before payment. Even a partially failed native
                // AddItem only touches this detached candidate, never the live run.
                var owned = Duplicate(items, offer.prefab);
                if (!DreamUpgradeRules.Maintainable(owned, run.id)) owned = null;
                if (Coins(items) < offer.price || (owned != null
                    ? !CanImproveDuplicate(owned, run.id) || !ImproveDuplicate(owned)
                    : !Grant(items, run.id, offer.prefab, offer.amount)) || !Pay(items, offer.price)) return false;
                SaveInventory(items, state); offer.sold = true; return true;
            }
            var find = DreamFloorContent.AllFinds(run.content).FirstOrDefault(f => f.id == target);
            if ((operation != "loot" && operation != "sell") || find == null || find.taken || !Near(run, find.position, position) || !Near(run, find.position, state.position)) return false;
            var inventory = Decode(state, run.id);
            var duplicate = operation == "loot" && Gear(find) ? Duplicate(inventory, find.prefab) : null;
            if (duplicate != null && !CanImproveDuplicate(duplicate, run.id)) return false;
            if (!Reward(find, operation, duplicate, (prefab, amount) => Grant(inventory, run.id, prefab, amount))) return false;
            SaveInventory(inventory, state); find.taken = true;
            return true;
        }
    }
}
