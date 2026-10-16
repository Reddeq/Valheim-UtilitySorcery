using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Progression;

internal static class ProgressionFoundationChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var old = new PlayerSorceryData { version = 2, initiated = true, firstMarkClaimed = true, highestUnlockedMarkTier = 1, activeSlot = 4 };
        old.slots.Add(new AbilitySlotState { id = 4, abilityId = "blink" });
        old.learnedAbilities.Add(new LearnedAbilityState { id = "blink", parameters = new List<AbilityParameterState> {
            new AbilityParameterState { id = "allowAirBlink", enabled = true },
            new AbilityParameterState { id = "disabled_modifier", enabled = false } } });
        var oldJson = SorceryDataCodec.Serialize(old).Replace("\"TranceUnlocked\":false,", "").Replace(",\"TranceUnlocked\":false", "")
            .Replace("\"learnedModifiers\":[],", "").Replace(",\"learnedModifiers\":[]", "");
        var migrated = SorceryDataCodec.Deserialize(oldJson, out _);
        SorceryProgression.MigrateVersionTwo(migrated);
        check(migrated.version == 3 && !migrated.TranceUnlocked, "v2 character defaults to locked trance");
        check(migrated.firstMarkClaimed && migrated.activeSlot == 4 && migrated.slots[0].id == 4
            && SorceryProgression.Selected(migrated) == "blink", "v2 migration preserves claim, selection and stable slot IDs");
        check(SorceryProgression.Parameter(migrated, "blink", "allowAirBlink")
            && SorceryProgression.ModifierLearned(migrated, "blink", "disabled_modifier")
            && !SorceryProgression.Parameter(migrated, "blink", "disabled_modifier"), "migration preserves active and inactive learned modifiers");
        migrated.TranceUnlocked = true;
        var reload = SorceryDataCodec.Copy(migrated);
        SorceryProgression.MigrateVersionTwo(reload);
        check(reload.TranceUnlocked && reload.learnedModifiers.Count == 2, "repeated migration never resets v3 unlocks");
        check(reload.TranceUnlocked && reload.version == 3 && SorceryProgression.Parameter(reload, "blink", "allowAirBlink"), "v3 trance and modifier ownership survive real JSON round-trip");
        check(SorceryProgression.Revoke(reload, "blink") && !SorceryProgression.Revoke(reload, "blink"), "revoke is safe to repeat");
        check(reload.slots[0].abilityId == null && SorceryProgression.Selected(reload) == null
            && !SorceryProgression.Parameter(reload, "blink", "allowAirBlink"), "revoke clears assigned and active ability state");
        check(SorceryProgression.ModifierLearned(reload, "blink", "allowAirBlink"), "ability revoke retains learned modifier ownership");
        check(!SorceryProgression.SetParameter(reload, "blink", "allowAirBlink", true), "revoked ability cannot activate a retained modifier");
        check(SorceryProgression.Learn(reload, "blink") && !SorceryProgression.Parameter(reload, "blink", "allowAirBlink"), "relearning does not reactivate removed configuration");
        check(SorceryProgression.SetParameter(reload, "blink", "allowAirBlink", true)
            && SorceryProgression.RevokeModifier(reload, "blink", "allowAirBlink")
            && !SorceryProgression.Parameter(reload, "blink", "allowAirBlink")
            && !SorceryProgression.SetParameter(reload, "blink", "allowAirBlink", true), "modifier revoke removes ownership and active configuration");
        check(!SorceryProgression.RevokeModifier(reload, "blink", "allowAirBlink"), "modifier revoke duplicate is harmless");
        check(!SorceryProgression.LearnModifier(reload, "missing", "modifier"), "modifier requires learned parent ability");
        var slots = new PlayerSorceryData { version = 3 };
        check(!slots.TranceUnlocked && slots.slots.Count == 0 && slots.learnedAbilities.Count == 0, "fresh character has no automatic rewards");
        check(SorceryProgression.AddSlot(slots) && slots.slots.Count == 1 && !slots.TranceUnlocked, "first debug slot adds exactly one and does not unlock trance");
        SorceryProgression.Learn(slots, "blink");
        while (slots.slots.Count < SorceryProgression.MaximumSlots) check(SorceryProgression.AddSlot(slots), "slot addition below maximum");
        check(!SorceryProgression.AddSlot(slots) && slots.slots.Count == SorceryProgression.MaximumSlots, "slot maximum enforced");
        var last = slots.slots[slots.slots.Count - 1].id;
        SorceryProgression.Assign(slots, last, "blink"); slots.activeSlot = last;
        check(SorceryProgression.RemoveSlot(slots) && slots.slots.TrueForAll(s => s.id != last)
            && SorceryProgression.FindAbility(slots, "blink") != null && SorceryProgression.Selected(slots) == null,
            "removing assigned active slot preserves ability and clears selection");
        while (slots.slots.Count > 0) check(SorceryProgression.RemoveSlot(slots), "slot removal down to zero");
        check(!SorceryProgression.RemoveSlot(slots) && slots.slots.Count == 0, "slots cannot become negative");
        check(SorceryProgression.AddSlot(slots) && slots.slots.Count == 1 && slots.slots[0].id == 1, "zero-slot initiated character can add first slot again");
        var savedSlots = SorceryDataCodec.Copy(slots);
        check(savedSlots.slots.Count == 1 && !savedSlots.TranceUnlocked && SorceryProgression.FindAbility(savedSlots, "blink") != null,
            "slot mutations preserve ability ownership and locked trance through reload");
        check(!SorceryProgression.Assign(savedSlots, 1, "missing"), "direct assignment still rejects unlearned ability");
        check(!old.TranceUnlocked && old.version == 2 && old.slots[0].abilityId == "blink", "migration and mutation do not alter another character snapshot");
        var overflow = SorceryDataCodec.Copy(migrated);
        for (var id = 10; id < 20; id++) overflow.slots.Add(new AbilitySlotState { id = id });
        check(!SorceryProgression.AddSlot(overflow) && overflow.slots.Count == 11, "preexisting slots beyond UI limit are preserved, with no further additions");
    }
}
