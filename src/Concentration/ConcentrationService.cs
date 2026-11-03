using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Concentration
{
    internal sealed class ConcentrationService : MonoBehaviour
    {
        internal const string SaveKey = SorcerySaveKeys.Concentration;
        private static readonly int Rested = "Rested".GetStableHashCode(), Resting = "Resting".GetStableHashCode();
        internal static ConcentrationService Current { get; private set; }
        private readonly ConditionalWeakTable<Player, State> states = new ConditionalWeakTable<Player, State>();
        private SorceryPersistence persistence;
        private ManualLogSource log;
        private float publishAfter;
        private bool recalculating;
        internal Func<Player, float> Maximum = _ => 20;
        internal Func<Player, float> Regeneration = _ => 1;
        internal Action<Player, ConcentrationPool> RecalculateReservations;
        private sealed class State
        {
            internal ConcentrationPool Pool;
            internal bool Writable;
            internal float ShiftSkill = -1, TelekinesisSkill = -1;
            internal int AbilityLimit, ModifierLimit;
        }
        internal void Initialize(SorceryPersistence persistence, ManualLogSource log)
        {
            this.persistence = persistence; this.log = log; Current = this;
            persistence.Changed += Recalculate;
        }
        internal ConcentrationPool Get(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || !persistence.IsAwakened(player)) return null;
            if (!states.TryGetValue(player, out var state))
            {
                state = new State { Writable = true };
                var value = 0f; // New resources start empty; legacy Eitr is never converted.
                if (player.m_customData.TryGetValue(SaveKey, out var saved) && !TryRead(saved, out value))
                {
                    state.Writable = false;
                    log.LogError("Cannot read Concentration; original character resource data preserved.");
                }
                state.Pool = new ConcentrationPool(state.Writable ? value : 0);
                states.Add(player, state);
                state.Pool.Configure(Maximum(player), Regeneration(player), 0);
                if (state.Writable) Recalculate(player);
            }
            return state.Writable ? state.Pool : null;
        }
        internal static bool TryRead(string saved, out float value)
        {
            value = 0;
            return saved != null && saved.StartsWith("1|", StringComparison.Ordinal)
                && float.TryParse(saved.Substring(2), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && ConcentrationPool.Valid(value);
        }
        internal static string Encode(float value) => ConcentrationPool.Valid(value)
            ? "1|" + value.ToString("R", CultureInfo.InvariantCulture) : throw new ArgumentOutOfRangeException(nameof(value));
        internal float Amount(Player player) => Get(player)?.Current ?? 0;
        internal bool CanSpend(Player player, float amount) => Get(player)?.CanSpend(amount) == true;
        internal bool TrySpend(Player player, float amount) => Get(player)?.TrySpend(amount) == true;
        internal void Refund(Player player, float amount) => Get(player)?.Refund(amount);
        internal IDisposable BeginContinuous(Player player) => Get(player)?.BeginContinuous();
        internal void Recalculate(Player player)
        {
            var pool = Get(player);
            if (pool == null || recalculating) return;
            // Reservations must be computed before clamping; dropping the old reserve
            // temporarily would allow another effect to spend a capacity it does not own.
            recalculating = true;
            try
            {
                RecalculateReservations?.Invoke(player, pool);
                if (RecalculateReservations == null) pool.Configure(Maximum(player), Regeneration(player), 0);
                Publish(player, pool);
            }
            finally { recalculating = false; }
        }
        private void FixedUpdate()
        {
            var player = Player.m_localPlayer;
            if (!PlayerAuthority.IsWorldReady || !PlayerAuthority.IsLocalOwner(player) || player.IsDead() || player.IsTeleporting()) return;
            var pool = Get(player);
            if (pool == null) return;
            var statuses = player.GetSEMan();
            pool.Tick(Time.fixedDeltaTime, statuses.HaveStatusEffect(Rested), statuses.HaveStatusEffect(Resting));
            publishAfter -= Time.fixedDeltaTime;
            if (publishAfter <= 0)
            {
                publishAfter = 0.2f;
                states.TryGetValue(player, out var state);
                var shift = Abilities.AbilityBalanceRuntime.Skill(player, AbilityIds.Shift);
                var tele = Abilities.AbilityBalanceRuntime.Skill(player, AbilityIds.Telekinesis);
                if (state.ShiftSkill != shift || state.TelekinesisSkill != tele
                    || state.AbilityLimit != Abilities.AbilityBalanceRuntime.AbilityLimit || state.ModifierLimit != Abilities.AbilityBalanceRuntime.MaximumPower)
                {
                    state.ShiftSkill = shift; state.TelekinesisSkill = tele;
                    state.AbilityLimit = Abilities.AbilityBalanceRuntime.AbilityLimit; state.ModifierLimit = Abilities.AbilityBalanceRuntime.MaximumPower;
                    Recalculate(player);
                }
                Publish(player, pool);
            }
        }
        private static void Publish(Player player, ConcentrationPool pool)
        {
            var zdo = player.GetComponent<ZNetView>().GetZDO();
            zdo.Set(SorceryZdoKeys.Concentration.Current, pool.Current);
            zdo.Set(SorceryZdoKeys.Concentration.Maximum, pool.Maximum);
            zdo.Set(SorceryZdoKeys.Concentration.Reserved, pool.Reserved);
        }
        internal void Save(Player player)
        {
            persistence?.FlushMigration(player);
            // Character.Save owns the durable flush. Do not save/regenerate remotely.
            var pool = Get(player);
            if (pool != null) player.m_customData[SaveKey] = Encode(pool.Current);
        }
        internal void Forget(Player player) => states.Remove(player);
        private void OnDestroy()
        {
            Save(Player.m_localPlayer);
            if (persistence != null) persistence.Changed -= Recalculate;
            if (Current == this) Current = null;
        }
        [HarmonyPatch(typeof(Player), nameof(Player.Save))]
        private static class CharacterSave
        {
            private static void Prefix(Player __instance) => Current?.Save(__instance);
        }
        [HarmonyPatch(typeof(Player), nameof(Player.Load))]
        private static class CharacterLoad
        {
            private static void Prefix(Player __instance, out State __state)
            {
                __state = null;
                if (Current == null) return;
                Current.states.TryGetValue(__instance, out __state);
                Current.Forget(__instance);
            }
            private static void Postfix(Player __instance) => Current?.Recalculate(__instance);
            private static Exception Finalizer(Player __instance, State __state, Exception __exception)
            {
                if (__exception != null && Current != null)
                {
                    Current.Forget(__instance);
                    if (__state != null) Current.states.Add(__instance, __state);
                }
                return __exception;
            }
        }
    }
}
