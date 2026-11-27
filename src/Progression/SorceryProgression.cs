using System;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Progression
{
    public static class SorceryProgression
    {
        // Three compact rows fit the existing trance panel with its Mark section.
        public const int MaximumSlots = 3;
        public const int MaximumElementLevel = 100;
        public static long MarkLevel(PlayerSorceryData data) => HasPermanentMark(data) ? 1L + data.capacityUpgrades + data.regenUpgrades : 0;
        public static float MaxConcentration(PlayerSorceryData data) => HasPermanentMark(data) ? 20f + data.capacityUpgrades : 0;
        public static float BaseConcentrationRegen(PlayerSorceryData data) => HasPermanentMark(data) ? 1 + 0.05f * data.regenUpgrades : 0;
        public static int Power(PlayerSorceryData data, string ability, string modifier = null)
        {
            if (modifier == null)
            {
                foreach (var entry in data.learnedAbilities) if (entry.id == ability) return entry.power;
            }
            else foreach (var entry in data.learnedModifiers) if (entry.abilityId == ability && entry.id == modifier) return entry.power;
            return 0;
        }
        public static void MigrateVersionThree(PlayerSorceryData data)
        {
            if (data.version != 3) return;
            // Existing Mark tier is unrelated to purchased Concentration improvements.
            data.capacityUpgrades = data.regenUpgrades = 0;
            data.fragments = data.capacityFragmentsSpent = data.regenFragmentsSpent = 0;
            foreach (var ability in data.learnedAbilities) { ability.level = ability.power = 1; ability.fragmentsSpent = 0; }
            foreach (var modifier in data.learnedModifiers) { modifier.level = modifier.power = 1; modifier.fragmentsSpent = 0; }
            data.version = 4;
        }
        public static void MigrateVersionFour(PlayerSorceryData data)
        {
            if (data.version != 4) return;
            // Subtract only once, after validating the legacy payload. Ownership
            // remains in the learned lists, including newly studied level zero.
            foreach (var ability in data.learnedAbilities) { ability.level--; ability.power--; }
            foreach (var modifier in data.learnedModifiers) { modifier.level--; modifier.power--; }
            data.version = 5;
        }
        public static void MigrateVersionFive(PlayerSorceryData data)
        {
            if (data.version != 5) return;
            // Retain every earned unlock and historical cost. Legacy Telekinesis
            // learned through dust does not prove a confirmed dream boss victory.
            data.DreamAwakeningCompleted = data.FirstAwakeningCompleted
                && data.TranceUnlocked && FindAbility(data, AbilityIds.Shift) != null && data.slots.Count > 0;
            data.version = PlayerSorceryData.CurrentVersion;
        }
        public static bool HasPermanentMark(PlayerSorceryData data) => data?.FirstAwakeningCompleted == true;
        public static bool IsMarkVisible(PlayerSorceryData data) => HasPermanentMark(data) && (data.MarkVisible ?? true);
        public static bool SetMarkVisible(PlayerSorceryData data, bool visible)
        {
            if (!HasPermanentMark(data) || (data.MarkVisible ?? true) == visible) return false;
            data.MarkVisible = visible;
            return true;
        }
        public static bool FirstAwakening(PlayerSorceryData data)
        {
            if (data.FirstAwakeningCompleted) return false;
            if (data.slots.Count == 0 && !AddSlot(data)) return false;
            data.initiated = true;
            data.highestUnlockedMarkTier = Math.Max(1, data.highestUnlockedMarkTier);
            data.TranceUnlocked = true;
            data.FirstAwakeningCompleted = true;
            return true;
        }
        // The encounter is the caller; this transaction knows nothing about its presentation.
        internal static bool AwakenFromOdin(PlayerSorceryData data)
        {
            if (data == null || HasPermanentMark(data) || !FirstAwakening(data)) return false;
            Learn(data, AbilityIds.Shift);
            var first = data.slots.Find(s => s.id == 1);
            if (first != null && first.abilityId == null) Assign(data, 1, AbilityIds.Shift);
            return true;
        }

        // Called only after the server confirms physical entry. Existing characters
        // keep their slots, powers and assignments; the new grant is idempotent.
        internal static bool AwakenInDream(PlayerSorceryData data)
        {
            if (data.DreamAwakeningCompleted) return false;
            FirstAwakening(data);
            data.TranceUnlocked = true;
            if (data.slots.Count == 0) AddSlot(data);
            var learned = Learn(data, AbilityIds.Shift);
            if (learned)
            {
                var first = data.slots.Find(s => s.id == 1);
                if (first != null && first.abilityId == null) Assign(data, 1, AbilityIds.Shift);
            }
            data.DreamAwakeningCompleted = true;
            return true;
        }
        public static void MigrateVersionTwo(PlayerSorceryData data)
        {
            if (data.version != 2) return;
            data.learnedModifiers = new System.Collections.Generic.List<LearnedModifierState>();
            foreach (var ability in data.learnedAbilities)
                foreach (var parameter in ability.parameters)
                    data.learnedModifiers.Add(new LearnedModifierState { abilityId = ability.id, id = parameter.id });
            data.version = 3;
        }
        public static bool ModifierLearned(PlayerSorceryData data, string abilityId, string id) =>
            data.learnedModifiers != null && data.learnedModifiers.Exists(value => value.abilityId == abilityId && value.id == id);
        public static bool LearnModifier(PlayerSorceryData data, string abilityId, string id)
        {
            if (FindAbility(data, abilityId) == null || string.IsNullOrEmpty(id) || ModifierLearned(data, abilityId, id)) return false;
            data.learnedModifiers.Add(new LearnedModifierState { abilityId = abilityId, id = id });
            return true;
        }
        public static bool RevokeModifier(PlayerSorceryData data, string abilityId, string id)
        {
            if (!ModifierLearned(data, abilityId, id)) return false;
            FindAbility(data, abilityId)?.parameters.RemoveAll(value => value.id == id);
            data.learnedModifiers.RemoveAll(value => value.abilityId == abilityId && value.id == id);
            if (abilityId == AbilityIds.Shift && id == ModifierIds.AirShift)
                data.abilities.shift.airShiftEnabled = false;
            return true;
        }
        public static bool Revoke(PlayerSorceryData data, string id)
        {
            if (FindAbility(data, id) == null) return false;
            foreach (var slot in data.slots) if (slot.abilityId == id) slot.abilityId = null;
            data.learnedAbilities.RemoveAll(value => value.id == id);
            if (id == AbilityIds.Shift) data.abilities.shift.airShiftEnabled = false;
            return true;
        }
        public static bool AddSlot(PlayerSorceryData data)
        {
            if (data.slots.Count >= MaximumSlots) return false;
            if (!data.initiated) return Initiate(data);
            var id = 1;
            while (data.slots.Exists(value => value.id == id)) id++;
            data.slots.Add(new AbilitySlotState { id = id });
            return true;
        }
        public static bool RemoveSlot(PlayerSorceryData data)
        {
            if (data.slots.Count == 0) return false;
            var last = data.slots[0];
            foreach (var slot in data.slots) if (slot.id > last.id) last = slot;
            last.abilityId = null;
            data.slots.Remove(last);
            if (data.activeSlot == last.id) data.activeSlot = data.slots.Count == 0 ? 1 : data.slots[0].id;
            return true;
        }
        public static bool Initiate(PlayerSorceryData data)
        {
            if (data.initiated) return true;
            data.slots.Add(new AbilitySlotState { id = 1 });
            data.activeSlot = 1;
            data.highestUnlockedMarkTier = 1;
            data.initiated = true;
            return true;
        }
        public static LearnedAbilityState FindAbility(PlayerSorceryData data, string id) =>
            data.learnedAbilities.Find(value => value.id == id);
        public static bool Learn(PlayerSorceryData data, string id)
        {
            if (!data.initiated || string.IsNullOrEmpty(id) || FindAbility(data, id) != null) return false;
            data.learnedAbilities.Add(new LearnedAbilityState { id = id });
            if (id == AbilityIds.Shift && data.abilities.shift.airShiftEnabled)
            {
                LearnModifier(data, id, ModifierIds.AirShift);
                SetParameter(data, id, ModifierIds.AirShift, true);
            }
            return true;
        }
        public static bool Assign(PlayerSorceryData data, int slotId, string abilityId)
        {
            var slot = data.slots.Find(value => value.id == slotId);
            if (slot == null || (abilityId != null && FindAbility(data, abilityId) == null)) return false;
            slot.abilityId = abilityId;
            return true;
        }
        public static string Selected(PlayerSorceryData data)
        {
            if (!data.initiated) return null;
            var slot = data.slots.Find(value => value.id == data.activeSlot);
            return slot != null && FindAbility(data, slot.abilityId) != null ? slot.abilityId : null;
        }
        public static bool Switch(PlayerSorceryData data)
        {
            var ordered = data.slots.FindAll(slot => FindAbility(data, slot.abilityId) != null);
            ordered.Sort((a, b) => a.id.CompareTo(b.id));
            if (ordered.Count == 0) return false;
            var index = ordered.FindIndex(slot => slot.id == data.activeSlot);
            data.activeSlot = ordered[(index + 1) % ordered.Count].id;
            return true;
        }
        public static bool Parameter(PlayerSorceryData data, string abilityId, string parameterId)
        {
            return ModifierLearned(data, abilityId, parameterId)
                && FindAbility(data, abilityId)?.parameters.Find(value => value.id == parameterId)?.enabled == true;
        }
        public static bool SetParameter(PlayerSorceryData data, string abilityId, string parameterId, bool enabled)
        {
            var ability = FindAbility(data, abilityId);
            if (ability == null || !ModifierLearned(data, abilityId, parameterId)) return false;
            var parameter = ability.parameters.Find(value => value.id == parameterId);
            if (parameter == null)
            {
                parameter = new AbilityParameterState { id = parameterId };
                ability.parameters.Add(parameter);
            }
            parameter.enabled = enabled;
            return true;
        }
        public static void MigrateVersionOne(PlayerSorceryData data)
        {
            // Old testers retain their modifier, but still perform the new initiation and learning.
            if (data.abilities?.shift == null) throw new FormatException("Incomplete version 1 modifier state.");
            var enabled = data.abilities.shift.airShiftEnabled;
            data.slots = new System.Collections.Generic.List<AbilitySlotState>();
            data.learnedAbilities = new System.Collections.Generic.List<LearnedAbilityState>();
            data.abilities = new AbilityModifiers { shift = new ShiftModifierState { airShiftEnabled = enabled } };
            data.initiated = false;
            data.highestUnlockedMarkTier = 0;
            data.activeSlot = 1;
            data.version = 2;
        }
    }
}
