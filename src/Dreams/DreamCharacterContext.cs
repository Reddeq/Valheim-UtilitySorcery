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
        private static readonly AccessTools.FieldRef<Player, float> StaminaTimer = AccessTools.FieldRefAccess<Player, float>("m_staminaRegenTimer");
        private static readonly AccessTools.FieldRef<Player, float> EitrTimer = AccessTools.FieldRefAccess<Player, float>("m_eitrRegenTimer");
        private static readonly AccessTools.FieldRef<Player, float> FoodTimer = AccessTools.FieldRefAccess<Player, float>("m_foodUpdateTimer");
        private static readonly AccessTools.FieldRef<Player, float> FoodRegenTimer = AccessTools.FieldRefAccess<Player, float>("m_foodRegenTimer");
        private static readonly Action<Player, float, bool> SetMaxEitr = AccessTools.MethodDelegate<Action<Player, float, bool>>(AccessTools.Method(typeof(Player), "SetMaxEitr"));
        private static readonly Action<Player> ClearActions = AccessTools.MethodDelegate<Action<Player>>(AccessTools.Method(typeof(Player), "ClearActionQueue"));
        private static readonly Action<Inventory, bool, bool> Changed = AccessTools.MethodDelegate<Action<Inventory, bool, bool>>(AccessTools.Method(typeof(Inventory), "Changed"));
        private static readonly AccessTools.FieldRef<SEMan, List<StatusEffect>> Effects = AccessTools.FieldRefAccess<SEMan, List<StatusEffect>>("m_statusEffects");
        private static readonly AccessTools.FieldRef<SEMan, HashSet<int>> EffectHashes = AccessTools.FieldRefAccess<SEMan, HashSet<int>>("m_statusEffectsHashSet");
        private static readonly Action<StatusEffect> HideEffect = AccessTools.MethodDelegate<Action<StatusEffect>>(AccessTools.Method(typeof(StatusEffect), "RemoveStartEffects"));
        private static readonly Action<StatusEffect> ShowEffect = AccessTools.MethodDelegate<Action<StatusEffect>>(AccessTools.Method(typeof(StatusEffect), "TriggerStartEffects"));
        private static readonly AccessTools.FieldRef<StatusEffect, float> EffectTime = AccessTools.FieldRefAccess<StatusEffect, float>("m_time");

        internal static DreamCharacterContext Current { get; private set; }
        internal readonly Player Player;
        internal readonly Inventory RealInventory;
        internal readonly DreamCharacterState Real;
        internal readonly List<Player.Food> RealFoods;
        private readonly List<StatusEffect> realEffects;
        private readonly HashSet<int> realHashes;
        private IDisposable resource;
        internal bool Switching { get; private set; }
        internal bool DreamItemsInstalled { get; private set; }
        internal static void ForgetDestroyed()
        {
            if (Current == null || Current.Player) return;
            Current.resource?.Dispose(); Current = null;
        }
        internal void ConsumePermit()
        {
            var hash = Core.SorceryPrefabIds.Effects.Dreaming.GetStableHashCode();
            realEffects.RemoveAll(effect => effect.NameHash() == hash); realHashes.Remove(hash);
        }

        private DreamCharacterContext(Player player)
        {
            Player = player;
            Real = Capture(player);
            RealInventory = new Inventory("Dream ordinary projection", null, player.GetInventory().GetWidth(), player.GetInventory().GetHeight());
            Items(RealInventory) = Items(player.GetInventory());
            RealFoods = Foods(player);
            var equipped = RealInventory.GetEquippedItems().ToArray();
            ClearActions(player);
            player.UnequipAllItems();
            // Detached originals retain their native equipped flags for Player.Save.
            foreach (var item in equipped) item.m_equipped = true;
            realEffects = Effects(player.GetSEMan());
            realHashes = EffectHashes(player.GetSEMan());
        }
        internal static DreamCharacterContext Enter(Player player, DreamCharacterState dream)
        {
            if (Current != null || !DreamSaveBoundary.Ready) throw new InvalidOperationException("Dream save boundary unavailable or already active.");
            Validate(dream);
            // Decode before detaching any ordinary data. Missing mod prefabs fail closed.
            var inventory = DecodeInventory(dream.inventory, player.GetInventory());
            var foods = DecodeFoods(dream.foods);
            var context = new DreamCharacterContext(player);
            Current = context;
            try
            {
                context.Switching = true;
                foreach (var effect in context.realEffects) HideEffect(effect);
                Effects(player.GetSEMan()) = new List<StatusEffect>();
                EffectHashes(player.GetSEMan()) = new HashSet<int>();
                Items(player.GetInventory()) = inventory.GetAllItems();
                context.DreamItemsInstalled = true;
                Foods(player) = foods;
                context.resource = ConcentrationService.Current?.BeginDream(player, dream.concentration);
                context.Apply(dream);
                context.RestoreEffects(dream.effects);
                context.Equip();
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
            Switching = true;
            DreamItemsInstalled = false;
            // Keep the projection installed until every ordinary field is restored.
            try
            {
                ClearActions(Player);
                Player.UnequipAllItems();
                Player.GetSEMan().RemoveAllStatusEffects(true);
                Items(Player.GetInventory()) = RealInventory.GetAllItems();
                Foods(Player) = RealFoods;
                Effects(Player.GetSEMan()) = realEffects;
                EffectHashes(Player.GetSEMan()) = realHashes;
                foreach (var effect in realEffects) ShowEffect(effect);
                resource?.Dispose(); resource = null;
                Apply(Real);
                Equip();
                Changed(Player.GetInventory(), false, false);
                Current = null;
            }
            finally { Switching = false; }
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
        }
        private void Equip()
        {
            foreach (var item in Player.GetInventory().GetEquippedItems().ToArray())
            { item.m_equipped = false; Player.EquipItem(item, false); }
        }
        internal static DreamCharacterState Capture(Player player)
        {
            var package = new ZPackage();
            player.GetInventory().Save(package);
            var state = new DreamCharacterState
            {
                inventory = Convert.ToBase64String(package.GetArray()), position = player.transform.position,
                health = player.GetHealth(), maxHealth = player.GetMaxHealth(), stamina = player.GetStamina(), maxStamina = player.GetMaxStamina(),
                eitr = player.GetEitr(), maxEitr = player.GetMaxEitr(), concentration = ConcentrationService.Current?.Amount(player) ?? 0,
                guardianCooldown = player.m_guardianPowerCooldown
            };
            state.staminaTimer = StaminaTimer(player); state.eitrTimer = EitrTimer(player);
            state.foodTimer = FoodTimer(player); state.foodRegenTimer = FoodRegenTimer(player);
            foreach (var food in player.GetFoods()) state.foods.Add(new DreamFood
            { name = food.m_name, time = food.m_time, health = food.m_health, stamina = food.m_stamina, eitr = food.m_eitr });
            foreach (var effect in player.GetSEMan().GetStatusEffects()) state.effects.Add(new DreamEffect
            { name = effect.name, time = EffectTime(effect), duration = effect.m_ttl, fields = DreamEffectState.Capture(effect) });
            return state;
        }
        internal static DreamCharacterState New(Player player, int slot)
        {
            var inventory = new Inventory("Dream starting item", null, player.GetInventory().GetWidth(), player.GetInventory().GetHeight());
            var selected = player.GetInventory().GetItemAt(slot, 0);
            if (selected != null) Items(inventory).Add(selected);
            var package = new ZPackage(); inventory.Save(package);
            return new DreamCharacterState { inventory = Convert.ToBase64String(package.GetArray()),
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
                || state.foods == null || state.effects == null || state.foods.Count > 32 || state.effects.Count > 128 || !state.position.Finite)
                throw new FormatException("Invalid dream character checkpoint.");
            foreach (var value in new[] { state.health, state.maxHealth, state.stamina, state.maxStamina, state.eitr, state.maxEitr, state.concentration, state.guardianCooldown })
                if (!ConcentrationPool.Valid(value)) throw new FormatException("Invalid dream resource.");
            foreach (var timer in new[] { state.staminaTimer, state.eitrTimer, state.foodTimer, state.foodRegenTimer })
                if (!DreamPoint.FiniteValue(timer)) throw new FormatException("Invalid dream resource timer.");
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
