using System;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Abilities.Shift;

internal static class PermanentMarkChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var assembly = typeof(SorceryProgression).Assembly;
        check(assembly.GetType("ReddeqsUtilitySorcery.Items.SorcerersMark") == null
            && assembly.GetType("ReddeqsUtilitySorcery.Equipment.SorceryFocusSlot") == null
            && assembly.GetType("ReddeqsUtilitySorcery.Equipment.AzuEpiBridge") == null,
            "compiled mod contains no Mark item, Focus slot or AzuEPI integration");
        var plugin = assembly.GetType("ReddeqsUtilitySorcery.Plugin", true);
        var hasAzuDependency = false;
        foreach (var attribute in plugin.GetCustomAttributesData())
            foreach (var argument in attribute.ConstructorArguments)
                if (argument.Value is string value && value == "Azumatt.AzuExtendedPlayerInventory") hasAzuDependency = true;
        check(!hasAzuDependency, "compiled plugin declares no AzuEPI dependency");
        var reset = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.AwakenFromOdin(reset);
        SorceryProgression.Learn(reset, "shift");
        SorceryProgression.LearnModifier(reset, "shift", "airShift");
        SorceryProgression.AddSlot(reset);
        reset.fragments = 200; reset.capacityUpgrades = 5; reset.regenUpgrades = 3;
        reset.capacityFragmentsSpent = 50; reset.regenFragmentsSpent = 60; reset.slotFragmentsSpent = 50;
        reset.anomaliesCompleted = 4; reset.lastAnomalyReceipt = "old";
        reset.pendingAnomalyOffer = new AnomalyOfferState { receipt = "old" };
        reset.passiveDefensiveShiftCooldownUntil = 100;
        reset.MarkVisible = false; reset.anomalyDetectorMode = 2;
        check(SorceryProgression.ResetAwakening(reset), "debug reset accepts a current character save");
        reset = SorceryDataCodec.Copy(reset);
        SorceryPersistence.Validate(reset);
        check(!reset.initiated && !reset.FirstAwakeningCompleted && !reset.TranceUnlocked
            && reset.highestUnlockedMarkTier == 0 && reset.learnedAbilities.Count == 0
            && reset.learnedModifiers.Count == 0 && reset.slots.Count == 0
            && reset.fragments == 0 && reset.capacityUpgrades == 0 && reset.regenUpgrades == 0
            && reset.capacityFragmentsSpent == 0 && reset.regenFragmentsSpent == 0 && reset.slotFragmentsSpent == 0
            && reset.anomaliesCompleted == 0 && reset.lastAnomalyReceipt == null && reset.pendingAnomalyOffer == null
            && reset.passiveDefensiveShiftCooldownUntil == 0 && reset.MarkVisible == false
            && reset.anomalyDetectorMode == 2, "reset clears all earned progression and preserves presentation preferences");
        check(SorceryProgression.AwakenFromOdin(reset) && reset.slots.Count == 1
            && reset.learnedAbilities.Count == 1 && SorceryProgression.Selected(reset) == "clairvoyance",
            "reset character can awaken again with only the initial gift");
        var chosen = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        check(SorceryProgression.AwakenFromOdin(chosen)
            && SorceryProgression.HasPermanentMark(chosen) && chosen.TranceUnlocked
            && chosen.slots.Count == 1 && SorceryProgression.Selected(chosen) == "clairvoyance"
            && SorceryProgression.FindAbility(chosen, "shift") == null
            && SorceryProgression.MaxConcentration(chosen) == 20,
            "Odin independently grants permanent Mark, trance and initial Clairvoyance");
        chosen = SorceryDataCodec.Copy(chosen);
        check(!SorceryProgression.AwakenFromOdin(chosen) && chosen.slots.Count == 1
            && chosen.learnedAbilities.Count == 1 && chosen.TranceUnlocked,
            "Odin grant survives serialization and cannot be repeated");
        var legacyAwakened = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.FirstAwakening(legacyAwakened);
        SorceryProgression.Learn(legacyAwakened, "shift");
        SorceryProgression.Assign(legacyAwakened, 1, "shift");
        check(SorceryProgression.GrantClairvoyance(legacyAwakened)
            && !SorceryProgression.GrantClairvoyance(legacyAwakened)
            && SorceryProgression.Selected(legacyAwakened) == "shift"
            && legacyAwakened.slots.Count == 1
            && SorceryProgression.FindAbility(legacyAwakened, "clairvoyance") != null,
            "legacy debug replay grants Clairvoyance once without replacing learned abilities or assigned slot");
        var journey = new OdinAwakeningJourney();
        check(!journey.TryTouchOdin(() => true) && !journey.TryApproachRaven() && !journey.TryArriveAtCircle(),
            "awakening cannot complete before the guiding raven appears");
        check(journey.TryBegin() && !journey.TryBegin() && journey.TryApproachRaven()
            && journey.TryApproachRaven() && journey.Phase == OdinAwakeningPhase.Raven
            && journey.TryApproachRaven() && journey.Phase == OdinAwakeningPhase.Raven
            && journey.TryArriveAtCircle() && journey.Phase == OdinAwakeningPhase.Odin
            && !journey.TryArriveAtCircle() && !journey.TryApproachRaven(),
            "ordinary approaches never reveal Odin until the circle is reached");
        check(!journey.TryTouchOdin(() => false) && journey.Phase == OdinAwakeningPhase.Odin,
            "failed save does not consume Odin encounter");
        check(journey.TryTouchOdin(() => true) && !journey.TryTouchOdin(() => true)
            && journey.Phase == OdinAwakeningPhase.Completed,
            "successful touch completes the encounter exactly once");
        var interrupted = new OdinAwakeningJourney();
        interrupted.TryBegin(); interrupted.TryApproachRaven(); interrupted.Reset();
        check(interrupted.Phase == OdinAwakeningPhase.Waiting && interrupted.Approaches == 0
            && interrupted.TryBegin(), "interrupted encounters can restart");
        var data = new PlayerSorceryData { version = 3 };
        check(!SorceryProgression.HasPermanentMark(data) && !SorceryProgression.IsMarkVisible(data), "fresh character has no permanent Mark or bonus");
        check(!SorceryProgression.SetMarkVisible(data, true), "visibility cannot grant awakening");
        data.TranceUnlocked = true;
        SorceryProgression.AddSlot(data);
        SorceryProgression.Learn(data, "shift");
        check(!SorceryProgression.HasPermanentMark(data),
            "debug trance, slots and learned abilities do not manufacture awakening");
        check(SorceryProgression.FirstAwakening(data) && data.slots.Count == 1
            && SorceryProgression.HasPermanentMark(data) && SorceryProgression.IsMarkVisible(data),
            "first awakening creates the permanent visible Mark without duplicating a debug slot");
        var fresh = new PlayerSorceryData { version = 3 };
        SorceryProgression.FirstAwakening(fresh);
        check(fresh.learnedAbilities.Count == 0 && fresh.slots.Count == 1,
            "ordinary first awakening does not learn Shift");
        check(!SorceryProgression.FirstAwakening(data), "repeated awakening is still rejected");
        var visibleJson = SorceryDataCodec.Serialize(data);
        var withoutVisibility = visibleJson.Replace("\"MarkVisible\":null,", "").Replace(",\"MarkVisible\":null", "");
        check(!withoutVisibility.Contains("MarkVisible")
            && SorceryProgression.IsMarkVisible(SorceryDataCodec.Deserialize(withoutVisibility, out _)),
            "absent visibility field defaults to visible through the real JSON serializer");
        SorceryProgression.Assign(data, 1, "shift");
        data.passiveDefensiveShiftCooldownUntil = 1234.5;
        data.passiveDefensiveShiftCooldownWorld = 42;
        for (var i = 0; i < 6; i++)
        {
            var visible = i % 2 != 0;
            check(SorceryProgression.SetMarkVisible(data, visible), "visibility change accepted: " + i);
            data = SorceryDataCodec.Copy(data);
            check(SorceryProgression.IsMarkVisible(data) == visible && data.FirstAwakeningCompleted
                && SorceryProgression.MaxConcentration(data) == 20 && SorceryProgression.Selected(data) == "shift"
                && data.passiveDefensiveShiftCooldownUntil == 1234.5 && data.passiveDefensiveShiftCooldownWorld == 42,
                "hide/show and character reload preserve access, Concentration capacity, selection and cooldown: " + i);
        }
        check(!SorceryProgression.SetMarkVisible(data, true), "repeated visibility request is an idempotent no-op");
        var other = new PlayerSorceryData { version = 3 };
        check(!other.FirstAwakeningCompleted && !SorceryProgression.IsMarkVisible(other),
            "one character's visibility and awakening cannot change another character");
        foreach (var skill in new[] { 0f, 50f, 100f })
        {
            const float reserve = 20;
            var total = SorceryProgression.MaxConcentration(data);
            var maximum = DefensiveShiftRules.AvailableMaximum(total, reserve, true);
            check(maximum == 0, "permanent Concentration capacity is reserved once at skill " + skill);
            SorceryProgression.SetMarkVisible(data, false);
            check(DefensiveShiftRules.AvailableMaximum(SorceryProgression.MaxConcentration(data), reserve, true) == maximum,
                "hidden Mark does not change passive reserve at skill " + skill);
            var markOnly = SorceryProgression.MaxConcentration(data);
            check(DefensiveShiftRules.AvailableMaximum(markOnly, reserve, true) == 0,
                "insufficient and exact maximum Concentration preserve existing reserve rules at skill " + skill);
        }
    }
}
