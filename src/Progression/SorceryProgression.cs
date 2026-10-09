using System;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Progression
{
    public static class SorceryProgression
    {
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
            if (id == ModConstants.BlinkId && data.abilities.blink.allowAirBlink)
                SetParameter(data, id, ModConstants.AllowAirBlinkParameter, true);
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
            return FindAbility(data, abilityId)?.parameters.Find(value => value.id == parameterId)?.enabled == true;
        }
        public static bool SetParameter(PlayerSorceryData data, string abilityId, string parameterId, bool enabled)
        {
            var ability = FindAbility(data, abilityId);
            if (ability == null) return false;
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
            if (data.abilities?.blink == null) throw new FormatException("Incomplete version 1 modifier state.");
            var enabled = data.abilities.blink.allowAirBlink;
            data.slots = new System.Collections.Generic.List<AbilitySlotState>();
            data.learnedAbilities = new System.Collections.Generic.List<LearnedAbilityState>();
            data.abilities = new AbilityModifiers { blink = new BlinkModifierState { allowAirBlink = enabled } };
            data.initiated = false;
            data.firstMarkClaimed = false;
            data.highestUnlockedMarkTier = 0;
            data.activeSlot = 1;
            data.version = 2;
        }
    }
}
