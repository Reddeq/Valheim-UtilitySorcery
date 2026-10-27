using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    public sealed class SorceryPersistence
    {
        private readonly ManualLogSource logger;
        internal event Action<Player> SelectedAbilityChanged;
        internal event Action<Player> Changed;
        private readonly ConditionalWeakTable<Player, CachedProgression> cache = new ConditionalWeakTable<Player, CachedProgression>();
        private sealed class CachedProgression
        {
            internal string Json;
            internal PlayerSorceryData Data;
        }
        public SorceryPersistence(ManualLogSource logger) => this.logger = logger;
        private PlayerSorceryData Read(Player player)
        {
            player.m_customData.TryGetValue(SorcerySaveKeys.Progression, out var json);
            if (cache.TryGetValue(player, out var cached) && cached.Json == json) return cached.Data;
            cache.Remove(player);
            PlayerSorceryData data;
            try
            {
                if (json != null)
                {
                    data = SorceryDataCodec.Deserialize(json, out var repaired);
                    if (repaired) logger.LogWarning("Recovered scalar-only 0.2.0 Sorcery progression; Slot 1 restored.");
                }
                else data = new PlayerSorceryData { version = 3 };
                if (data == null || (data.version != 1 && data.version != 2 && data.version != 3))
                    throw new FormatException("Unsupported progression version.");
                if (data.version == 1) SorceryProgression.MigrateVersionOne(data);
                if (data.version == 2) SorceryProgression.MigrateVersionTwo(data);
                Validate(data);
            }
            catch (Exception exception)
            {
                logger.LogError("Cannot read Utility Sorcery progression; original save preserved: " + exception);
                data = new PlayerSorceryData { version = -1 };
            }
            cache.Add(player, new CachedProgression { Json = json, Data = data });
            return data;
        }
        private static void Validate(PlayerSorceryData data)
        {
            if (double.IsNaN(data.passiveDefensiveShiftCooldownUntil) || double.IsInfinity(data.passiveDefensiveShiftCooldownUntil)
                || data.passiveDefensiveShiftCooldownUntil < 0) throw new FormatException("Invalid defensive Shift cooldown.");
            if (data.slots == null || data.learnedAbilities == null || data.learnedModifiers == null || data.abilities?.shift == null)
                throw new FormatException("Incomplete progression data.");
            var slots = new HashSet<int>();
            foreach (var slot in data.slots)
                if (slot == null || slot.id < 1 || !slots.Add(slot.id)) throw new FormatException("Invalid slots.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var ability in data.learnedAbilities)
            {
                if (ability == null || string.IsNullOrEmpty(ability.id) || !ids.Add(ability.id) || ability.parameters == null)
                    throw new FormatException("Invalid learned abilities.");
                var parameters = new HashSet<string>(StringComparer.Ordinal);
                foreach (var parameter in ability.parameters)
                    if (parameter == null || string.IsNullOrEmpty(parameter.id) || !parameters.Add(parameter.id))
                        throw new FormatException("Invalid ability parameters.");
            }
            var modifiers = new HashSet<string>(StringComparer.Ordinal);
            foreach (var modifier in data.learnedModifiers)
                if (modifier == null || string.IsNullOrEmpty(modifier.abilityId) || string.IsNullOrEmpty(modifier.id)
                    || !modifiers.Add(modifier.abilityId + "\n" + modifier.id)) throw new FormatException("Invalid learned modifiers.");
            if (data.highestUnlockedMarkTier < 0 || (data.initiated && data.highestUnlockedMarkTier < 1))
                throw new FormatException("Invalid initiation state.");
        }
        // Character selection has loaded custom data but intentionally no ZDO.
        // This read-only cosmetic path cannot grant gameplay authority to a preview.
        internal bool TryGetPreviewMark(Player player, out bool visible)
        {
            visible = false;
            if (!player || !FejdStartup.instance || FejdStartup.instance.GetPreviewPlayer() != player) return false;
            var data = Read(player);
            visible = SorceryProgression.IsMarkVisible(data);
            return data.version == 3 && SorceryProgression.HasPermanentMark(data);
        }
        public PlayerSorceryData Snapshot(Player player) => PlayerAuthority.IsLocalOwner(player)
            ? SorceryDataCodec.Copy(Read(player)) : null;
        public bool CanWrite(Player player) => PlayerAuthority.IsLocalOwner(player) && Read(player).version == 3;
        internal bool IsAwakened(Player player) => CanWrite(player) && SorceryProgression.HasPermanentMark(Read(player));
        internal float MarkEitrBonus(Player player, float configuredBonus) => CanWrite(player)
            ? SorceryProgression.MarkEitrBonus(Read(player), configuredBonus) : 0f;
        internal bool IsMarkVisible(Player player) => CanWrite(player) && SorceryProgression.IsMarkVisible(Read(player));
        internal bool IsTranceUnlocked(Player player) => CanWrite(player) && Read(player).TranceUnlocked;
        // Only assembly-owned services can commit state; external/UI callers cannot supply arbitrary reward mutations.
        internal bool Update(Player player, Func<PlayerSorceryData, bool> change)
        {
            if (!CanWrite(player)) return false;
            try
            {
                // Copy before mutation; failed transactions cannot modify the cached or saved state.
                var data = Snapshot(player);
                var previousSelection = SorceryProgression.Selected(data);
                if (!change(data)) return false;
                Validate(data);
                var json = SorceryDataCodec.Serialize(data);
                // Verify the actual saved format before committing, not only the in-memory model.
                Validate(SorceryDataCodec.Deserialize(json, out _));
                player.m_customData[SorcerySaveKeys.Progression] = json;
                cache.Remove(player);
                cache.Add(player, new CachedProgression { Json = json, Data = data });
                if (previousSelection != SorceryProgression.Selected(data)) NotifySelectionChanged(player);
                try { Changed?.Invoke(player); }
                catch (Exception exception) { logger.LogWarning("Progression notification failed: " + exception); }
                return true;
            }
            catch (Exception exception)
            {
                logger.LogError("Cannot save Utility Sorcery progression: " + exception);
                return false;
            }
        }
        private void NotifySelectionChanged(Player player)
        {
            // The save already committed. Cosmetic subscribers cannot turn it into a failed transaction.
            try { SelectedAbilityChanged?.Invoke(player); }
            catch (Exception exception) { logger.LogWarning("Selection visual notification failed: " + exception); }
        }
        public string SelectedAbility(Player player) => CanWrite(player) ? SorceryProgression.Selected(Read(player)) : null;
        public bool AllowsAirShift(Player player) => CanWrite(player)
            && SorceryProgression.Parameter(Read(player), AbilityIds.Shift, ModifierIds.AirShift);
        internal bool ModifierEnabled(Player player, string abilityId, string id) => CanWrite(player)
            && SorceryProgression.Parameter(Read(player), abilityId, id);
        internal bool AbilityAssigned(Player player, string id) => CanWrite(player)
            && Read(player).slots.Exists(slot => slot.abilityId == id);
    }
}
