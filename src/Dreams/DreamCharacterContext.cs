using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ReddeqsUtilitySorcery.Concentration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Only transient fields are switched. In particular, never call Player.Load here.
    internal sealed class DreamCharacterContext
    {
        private static readonly AccessTools.FieldRef<Inventory, List<ItemDrop.ItemData>> Items = AccessTools.FieldRefAccess<Inventory, List<ItemDrop.ItemData>>("m_inventory");
        private static readonly AccessTools.FieldRef<Player, List<Player.Food>> Foods = AccessTools.FieldRefAccess<Player, List<Player.Food>>("m_foods");
        private static readonly AccessTools.FieldRef<Player, float> Stamina = AccessTools.FieldRefAccess<Player, float>("m_stamina");
        private static readonly AccessTools.FieldRef<Player, float> Eitr = AccessTools.FieldRefAccess<Player, float>("m_eitr");
        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> HiddenLeft = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_hiddenLeftItem");
        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> HiddenRight = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_hiddenRightItem");
        private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> Ammo = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_ammoItem");
        private static readonly Action<Humanoid, VisEquipment, bool> SetupVisuals = AccessTools.MethodDelegate<Action<Humanoid, VisEquipment, bool>>(AccessTools.Method(typeof(Humanoid), "SetupVisEquipment"));
        private static readonly AccessTools.FieldRef<Player, float> StaminaTimer = AccessTools.FieldRefAccess<Player, float>("m_staminaRegenTimer");
        private static readonly AccessTools.FieldRef<Player, float> EitrTimer = AccessTools.FieldRefAccess<Player, float>("m_eitrRegenTimer");
        private static readonly AccessTools.FieldRef<Player, float> FoodTimer = AccessTools.FieldRefAccess<Player, float>("m_foodUpdateTimer");
        private static readonly AccessTools.FieldRef<Player, float> FoodRegenTimer = AccessTools.FieldRefAccess<Player, float>("m_foodRegenTimer");
        private static readonly AccessTools.FieldRef<Player, float> Adrenaline = AccessTools.FieldRefAccess<Player, float>("m_adrenaline");
        private static readonly AccessTools.FieldRef<Player, float> AdrenalineTimer = AccessTools.FieldRefAccess<Player, float>("m_adrenalineDegenTimer");
        private static readonly AccessTools.FieldRef<Player, float> AdrenalinePower = AccessTools.FieldRefAccess<Player, float>("m_adrenalineGuardianPower");
        private static readonly Action<Player, float, bool> SetMaxEitr = AccessTools.MethodDelegate<Action<Player, float, bool>>(AccessTools.Method(typeof(Player), "SetMaxEitr"));
        private static readonly Action<Player> ClearActions = AccessTools.MethodDelegate<Action<Player>>(AccessTools.Method(typeof(Player), "ClearActionQueue"));
        private static readonly Action<Inventory, bool, bool> Changed = AccessTools.MethodDelegate<Action<Inventory, bool, bool>>(AccessTools.Method(typeof(Inventory), "Changed"));
        private static readonly AccessTools.FieldRef<SEMan, List<StatusEffect>> Effects = AccessTools.FieldRefAccess<SEMan, List<StatusEffect>>("m_statusEffects");
        private static readonly AccessTools.FieldRef<SEMan, HashSet<int>> EffectHashes = AccessTools.FieldRefAccess<SEMan, HashSet<int>>("m_statusEffectsHashSet");
        private static readonly Action<StatusEffect> HideEffect = AccessTools.MethodDelegate<Action<StatusEffect>>(AccessTools.Method(typeof(StatusEffect), "RemoveStartEffects"));
        private static readonly Action<StatusEffect> ShowEffect = AccessTools.MethodDelegate<Action<StatusEffect>>(AccessTools.Method(typeof(StatusEffect), "TriggerStartEffects"));
        private static readonly AccessTools.FieldRef<StatusEffect, float> EffectTime = AccessTools.FieldRefAccess<StatusEffect, float>("m_time");

        internal static DreamCharacterContext Current { get; private set; }
        internal readonly string RunId;
        internal readonly Player Player;
        internal readonly Inventory RealInventory;
        internal readonly DreamCharacterState Real;
        internal readonly List<Player.Food> RealFoods;
        private readonly List<StatusEffect> realEffects;
        private readonly HashSet<int> realHashes;
        private readonly List<ItemDrop.ItemData> realItems;
        private readonly ItemDrop.ItemData[] realEquipped;
        private IDisposable resource;
        internal bool Switching { get; private set; }
        internal bool DreamItemsInstalled { get; private set; }
        internal double PassiveCooldown { get; private set; }
        internal static bool IsDreamInventory(Player player) => Current?.DreamItemsInstalled == true && ReferenceEquals(Current.Player, player);
        internal static bool TryGetPassiveCooldown(Player player, out double until)
        { until = IsDreamInventory(player) ? Current.PassiveCooldown : 0; return IsDreamInventory(player); }
        internal static bool TrySetPassiveCooldown(Player player, double until)
        { if (!IsDreamInventory(player)) return false; Current.PassiveCooldown = until; return true; }
        internal static void ForgetDestroyed()
        {
            if (Current == null || Current.Player) return;
            Current.resource?.Dispose(); Current = null;
            DreamGameplayRestrictions.Refresh();
        }
        internal void ConsumePermit()
        {
            var hash = Core.SorceryPrefabIds.Effects.Dreaming.GetStableHashCode();
            realEffects.RemoveAll(effect => effect.NameHash() == hash); realHashes.Remove(hash);
        }

        private DreamCharacterContext(Player player, string runId)
        {
            RunId = runId;
            Player = player;
            Real = Capture(player);
            // Immutable native projection also preserves equipped flags if another
            // mod requests a save from inside an Unequip/Equip callback.
            RealInventory = DecodeInventory(Real.inventory, player.GetInventory());
            realItems = Items(player.GetInventory());
            RealFoods = Foods(player);
            realEquipped = player.GetInventory().GetEquippedItems().ToArray();
            realEffects = Effects(player.GetSEMan());
            realHashes = EffectHashes(player.GetSEMan());
        }
        internal static DreamCharacterContext Enter(Player player, DreamCharacterState dream, string runId)
        {
            if (Current != null || !DreamSaveBoundary.Ready) throw new InvalidOperationException("Dream save boundary unavailable or already active.");
            if (!Guid.TryParseExact(runId, "N", out _)) throw new ArgumentException("Invalid dream run identity.", nameof(runId));
            Validate(dream);
            // Decode before detaching any ordinary data. Missing mod prefabs fail closed.
            var inventory = DecodeInventory(dream.inventory, player.GetInventory());
            DreamItemProvenance.AcceptSnapshot(inventory, runId);
            DreamInventoryPlacement.RecoverHidden(inventory, player.GetInventory());
            var foods = DecodeFoods(dream.foods);
            var context = new DreamCharacterContext(player, runId);
            Current = context;
            try
            {
                context.Switching = true;
                DreamGameplayRestrictions.Refresh();
                ClearActions(player);
                player.UnequipAllItems();
                foreach (var item in context.realEquipped) item.m_equipped = true;
                HiddenLeft(player) = HiddenRight(player) = Ammo(player) = null;
                foreach (var effect in context.realEffects) HideEffect(effect);
                Effects(player.GetSEMan()) = new List<StatusEffect>();
                EffectHashes(player.GetSEMan()) = new HashSet<int>();
                Items(player.GetInventory()) = inventory.GetAllItems();
                context.DreamItemsInstalled = true;
                context.PassiveCooldown = dream.passiveCooldown;
                Foods(player) = foods;
                context.resource = ConcentrationService.Current?.BeginDream(player, dream.concentration);
                context.Apply(dream);
                context.RestoreEffects(dream.effects);
                context.Equip();
                context.RestoreSlots(dream);
                DreamItemBoundary.TagInventory(player.GetInventory());
                Changed(player.GetInventory(), false, false);
                return context;
            }
            catch
            {
                context.Restore();
                throw;
            }
            finally { context.Switching = false; }
        }
        internal void Restore()
        {
            if (Current != this) return;
            var spawning = DreamSpawnScope.Begin(default);
            Switching = true;
            DreamItemsInstalled = false;
            // Keep the projection installed until every ordinary field is restored.
            try
            {
                ClearActions(Player);
                Player.UnequipAllItems();
                HiddenLeft(Player) = HiddenRight(Player) = Ammo(Player) = null;
                Player.GetSEMan().RemoveAllStatusEffects(true);
                Items(Player.GetInventory()) = realItems;
                Foods(Player) = RealFoods;
                Effects(Player.GetSEMan()) = realEffects;
                EffectHashes(Player.GetSEMan()) = realHashes;
                foreach (var effect in realEffects) ShowEffect(effect);
                resource?.Dispose(); resource = null;
                Apply(Real);
                foreach (var item in realEquipped) item.m_equipped = true;
                Equip();
                RestoreSlots(Real);
                Changed(Player.GetInventory(), false, false);
                Current = null;
            }
            finally
            {
                DreamSpawnScope.End(spawning); Switching = false;
                DreamGameplayRestrictions.Refresh();
            }
        }
        private void Apply(DreamCharacterState state)
        {
            Player.SetMaxHealth(state.maxHealth, false);
            Player.SetMaxStamina(state.maxStamina, false);
            SetMaxEitr(Player, state.maxEitr, false);
            Player.SetHealth(state.health);
            Stamina(Player) = state.stamina;
            Eitr(Player) = state.eitr;
            Player.m_guardianPowerCooldown = state.guardianCooldown;
            StaminaTimer(Player) = state.staminaTimer; EitrTimer(Player) = state.eitrTimer;
            FoodTimer(Player) = state.foodTimer; FoodRegenTimer(Player) = state.foodRegenTimer;
            Adrenaline(Player) = state.adrenaline; AdrenalineTimer(Player) = state.adrenalineTimer; AdrenalinePower(Player) = state.adrenalinePower;
            Player.GetComponent<Abilities.Shift.DefensiveShiftController>()?.SwitchCharacterContext(state.passiveCooldown);
            Player.GetComponent<Abilities.AbilityController>()?.RestoreCooldowns(state.cooldowns);
        }
        private void Equip()
        {
            foreach (var item in Player.GetInventory().GetEquippedItems().ToArray())
            { item.m_equipped = false; Player.EquipItem(item, false); }
        }
        private void RestoreSlots(DreamCharacterState state)
        {
            ItemDrop.ItemData Find(DreamSlot slot) => slot.present ? Player.GetInventory().GetItemAt(slot.x, slot.y)
                ?? throw new FormatException("Dream equipment slot is missing.") : null;
            HiddenLeft(Player) = Find(state.hiddenLeft); HiddenRight(Player) = Find(state.hiddenRight); Ammo(Player) = Find(state.ammo);
            SetupVisuals(Player, Player.GetVisEquipment(), false);
        }
        private static DreamSlot Slot(ItemDrop.ItemData item, Inventory inventory)
        {
            if (item == null) return default;
            if (!inventory.ContainsItem(item)) throw new InvalidOperationException("Equipment references an item outside its character inventory.");
            return new DreamSlot { present = true, x = item.m_gridPos.x, y = item.m_gridPos.y };
        }
        internal static DreamSlot AmmoSlot(ItemDrop.ItemData item, Inventory inventory)
        {
            // Humanoid caches its selected ammunition even after that instance is
            // consumed/removed. Native Attack.UseAmmo ignores the stale cache too.
            // Capture is read-only: never serialize it as a foreign equipped item.
            return item != null && inventory.ContainsItem(item) ? Slot(item, inventory) : default;
        }
        internal static DreamCharacterState Capture(Player player)
        {
            if (IsDreamInventory(player)) DreamItemBoundary.TagInventory(player.GetInventory());
            var package = new ZPackage();
            player.GetInventory().Save(package);
            var state = new DreamCharacterState
            {
                inventory = Convert.ToBase64String(package.GetArray()), position = player.transform.position,
                inventoryWidth = player.GetInventory().GetWidth(), inventoryHeight = player.GetInventory().GetHeight(),
                inventoryLootRows = DreamInventoryPlacement.LootRows(player.GetInventory()),
                health = player.GetHealth(), maxHealth = player.GetMaxHealth(), stamina = player.GetStamina(), maxStamina = player.GetMaxStamina(),
                eitr = player.GetEitr(), maxEitr = player.GetMaxEitr(), concentration = ConcentrationService.Current?.Amount(player) ?? 0,
                guardianCooldown = player.m_guardianPowerCooldown
            };
            state.staminaTimer = StaminaTimer(player); state.eitrTimer = EitrTimer(player);
            state.foodTimer = FoodTimer(player); state.foodRegenTimer = FoodRegenTimer(player);
            state.adrenaline = Adrenaline(player); state.adrenalineTimer = AdrenalineTimer(player); state.adrenalinePower = AdrenalinePower(player);
            state.passiveCooldown = player.GetComponent<ZNetView>().GetZDO().GetLong(Core.SorceryZdoKeys.DefensiveShift.Cooldown, 0) / (double)TimeSpan.TicksPerSecond;
            state.cooldowns = player.GetComponent<Abilities.AbilityController>()?.SnapshotCooldowns() ?? new Dictionary<string, float>();
            state.hiddenLeft = Slot(HiddenLeft(player), player.GetInventory()); state.hiddenRight = Slot(HiddenRight(player), player.GetInventory());
            state.ammo = AmmoSlot(Ammo(player), player.GetInventory());
            foreach (var food in player.GetFoods()) state.foods.Add(new DreamFood
            { name = food.m_name, time = food.m_time, health = food.m_health, stamina = food.m_stamina, eitr = food.m_eitr });
            foreach (var effect in player.GetSEMan().GetStatusEffects()) state.effects.Add(new DreamEffect
            { name = effect.name, time = EffectTime(effect), duration = effect.m_ttl, fields = DreamEffectState.Capture(effect) });
            return state;
        }
        internal static DreamCharacterState New(Player player, int slot, bool allowItemTransfer = false)
        {
            var inventory = new Inventory("Dream starting item", null, player.GetInventory().GetWidth(), player.GetInventory().GetHeight());
            var selected = player.GetInventory().GetItemAt(slot, 0);
            if (allowItemTransfer && selected != null) Items(inventory).Add(selected);
            var package = new ZPackage(); inventory.Save(package);
            return new DreamCharacterState { inventory = Convert.ToBase64String(package.GetArray()),
                inventoryWidth = inventory.GetWidth(), inventoryHeight = inventory.GetHeight(),
                inventoryLootRows = DreamInventoryPlacement.LootRows(player.GetInventory()),
                health = player.m_baseHP, maxHealth = player.m_baseHP, stamina = player.m_baseStamina, maxStamina = player.m_baseStamina };
        }
        private static Inventory DecodeInventory(string encoded, Inventory template)
        {
            var result = new Inventory("Dream decoded items", null, template.GetWidth(), template.GetHeight());
            var package = new ZPackage(Convert.FromBase64String(encoded));
            // Validate item count: native Load otherwise silently skips unavailable prefabs.
            var version = package.ReadInt(); var count = package.ReadUShort(); package.SetPos(0);
            if (version != 110) throw new InvalidOperationException("Unsupported native inventory schema.");
            result.Load(package);
            if (result.NrOfItems() != count) throw new InvalidOperationException("A dream item prefab is missing; checkpoint preserved.");
            return result;
        }
        internal static bool VerifyCheckpoint(Player player, DreamCharacterState state)
        {
            Validate(state);
            var inventory = DecodeInventory(state.inventory, player.GetInventory());
            var package = new ZPackage(); inventory.Save(package);
            return Convert.ToBase64String(package.GetArray()) == state.inventory;
        }
        internal void InstallEconomyInventory(DreamCharacterState state)
        {
            if (!DreamItemsInstalled || Switching) throw new InvalidOperationException("Dream inventory is unavailable.");
            var target = Player.GetInventory();
            DreamItemBoundary.TagInventory(target);
            var decoded = DecodeInventory(state.inventory, target);
            DreamItemProvenance.AcceptSnapshot(decoded, RunId);
            DreamInventoryPlacement.RecoverHidden(decoded, target);
            // Preserve live ItemData references (including the equipped upgrade target).
            // Server operations only change stack, quality and durability on old items.
            var items = decoded.GetAllItems().Select(saved =>
            {
                var live = target.GetItemAt(saved.m_gridPos.x, saved.m_gridPos.y);
                if (live == null || live.m_dropPrefab != saved.m_dropPrefab) return saved;
                live.m_stack = saved.m_stack; live.m_quality = saved.m_quality; live.m_durability = saved.m_durability;
                return live;
            }).ToList();
            Items(target) = items;
            DreamItemBoundary.TagInventory(target);
            Changed(target, false, false);
            SetupVisuals(Player, Player.GetVisEquipment(), false);
        }
        private static List<Player.Food> DecodeFoods(List<DreamFood> saved)
        {
            var result = new List<Player.Food>();
            foreach (var food in saved)
            {
                var prefab = ObjectDB.instance.GetItemPrefab(food.name);
                if (!prefab) throw new InvalidOperationException("Missing dream food: " + food.name);
                result.Add(new Player.Food { m_name = food.name, m_item = prefab.GetComponent<ItemDrop>().m_itemData,
                    m_time = food.time, m_health = food.health, m_stamina = food.stamina, m_eitr = food.eitr });
            }
            return result;
        }
        private void RestoreEffects(List<DreamEffect> saved)
        {
            foreach (var state in saved)
            {
                var effect = Player.GetSEMan().AddStatusEffect(state.name.GetStableHashCode());
                if (!effect) throw new InvalidOperationException("Missing dream status effect: " + state.name);
                DreamEffectState.Restore(effect, state.fields);
                effect.m_ttl = state.duration; EffectTime(effect) = state.time;
            }
        }
        internal static void Validate(DreamCharacterState state)
        {
            if (state == null || string.IsNullOrEmpty(state.inventory) || state.inventory.Length > 4 * 1024 * 1024
                || state.foods == null || state.effects == null || state.cooldowns == null || state.cooldowns.Count > 64
                || state.foods.Count > 32 || state.effects.Count > 128 || !state.position.Finite)
                throw new FormatException("Invalid dream character checkpoint.");
            if (state.inventoryWidth < 0 || state.inventoryHeight < 0 || state.inventoryWidth > 32 || state.inventoryHeight > 32
                || (state.inventoryWidth == 0) != (state.inventoryHeight == 0)) throw new FormatException("Invalid dream inventory dimensions.");
            if (state.inventoryLootRows < 0 || state.inventoryLootRows > (state.inventoryHeight == 0 ? 4 : state.inventoryHeight))
                throw new FormatException("Invalid ordinary dream inventory rows.");
            foreach (var value in new[] { state.health, state.maxHealth, state.stamina, state.maxStamina, state.eitr, state.maxEitr, state.concentration, state.guardianCooldown })
                if (!ConcentrationPool.Valid(value)) throw new FormatException("Invalid dream resource.");
            foreach (var timer in new[] { state.staminaTimer, state.eitrTimer, state.foodTimer, state.foodRegenTimer, state.adrenaline, state.adrenalineTimer, state.adrenalinePower })
                if (!DreamPoint.FiniteValue(timer)) throw new FormatException("Invalid dream resource timer.");
            if (double.IsNaN(state.passiveCooldown) || double.IsInfinity(state.passiveCooldown) || state.passiveCooldown < 0)
                throw new FormatException("Invalid dream passive cooldown.");
            foreach (var cooldown in state.cooldowns)
                if (string.IsNullOrEmpty(cooldown.Key) || cooldown.Key.Length > 128 || !ConcentrationPool.Valid(cooldown.Value)) throw new FormatException("Invalid dream ability cooldown.");
            foreach (var slot in new[] { state.hiddenLeft, state.hiddenRight, state.ammo })
                if (slot.present && (slot.x < 0 || slot.y < 0 || slot.x > 255 || slot.y > 255)) throw new FormatException("Invalid dream equipment slot.");
            if (state.health <= 0 || state.maxHealth <= 0 || state.health > state.maxHealth || state.stamina > state.maxStamina || state.eitr > state.maxEitr)
                throw new FormatException("Invalid dream health or capacity.");
            Convert.FromBase64String(state.inventory);
            foreach (var food in state.foods)
                if (food == null || string.IsNullOrEmpty(food.name) || !ConcentrationPool.Valid(food.time) || !ConcentrationPool.Valid(food.health)
                    || !ConcentrationPool.Valid(food.stamina) || !ConcentrationPool.Valid(food.eitr)) throw new FormatException("Invalid dream food.");
            foreach (var effect in state.effects)
            {
                if (effect == null || string.IsNullOrEmpty(effect.name) || !ConcentrationPool.Valid(effect.time) || !ConcentrationPool.Valid(effect.duration)
                    || effect.fields == null || effect.fields.Count > 512)
                    throw new FormatException("Invalid dream effect.");
                foreach (var field in effect.fields)
                    if (field == null || string.IsNullOrEmpty(field.owner) || field.owner.Length > 256 || string.IsNullOrEmpty(field.name)
                        || field.name.Length > 256 || field.value != null && field.value.Length > 16384) throw new FormatException("Invalid dream effect field.");
            }
        }
    }
}
