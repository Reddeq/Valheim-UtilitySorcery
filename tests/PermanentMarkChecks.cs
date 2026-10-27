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
        var data = new PlayerSorceryData { version = 3 };
        check(!SorceryProgression.HasPermanentMark(data) && !SorceryProgression.IsMarkVisible(data)
            && SorceryProgression.MarkEitrBonus(data, 20) == 0, "fresh character has no permanent Mark or bonus");
        check(!SorceryProgression.SetMarkVisible(data, true), "visibility cannot grant awakening");
        data.TranceUnlocked = true;
        SorceryProgression.AddSlot(data);
        SorceryProgression.Learn(data, "shift");
        check(!SorceryProgression.HasPermanentMark(data) && SorceryProgression.MarkEitrBonus(data, 20) == 0,
            "debug trance, slots and learned abilities do not manufacture awakening");
        check(SorceryProgression.FirstAwakening(data) && data.slots.Count == 1
            && SorceryProgression.HasPermanentMark(data) && SorceryProgression.IsMarkVisible(data),
            "first potion creates the permanent visible Mark without duplicating a debug slot");
        var fresh = new PlayerSorceryData { version = 3 };
        SorceryProgression.FirstAwakening(fresh);
        check(fresh.learnedAbilities.Count == 0 && fresh.slots.Count == 1,
            "ordinary first awakening does not learn Shift");
        check(!SorceryProgression.FirstAwakening(data), "repeated potion is still rejected");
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
                && SorceryProgression.MarkEitrBonus(data, 20) == 20 && SorceryProgression.Selected(data) == "shift"
                && data.passiveDefensiveShiftCooldownUntil == 1234.5 && data.passiveDefensiveShiftCooldownWorld == 42,
                "hide/show and character reload preserve access, Eitr bonus, selection and cooldown: " + i);
        }
        check(!SorceryProgression.SetMarkVisible(data, true), "repeated visibility request is an idempotent no-op");
        var other = new PlayerSorceryData { version = 3 };
        check(!other.FirstAwakeningCompleted && !SorceryProgression.IsMarkVisible(other),
            "one character's visibility and awakening cannot change another character");
        check(SorceryProgression.MarkEitrBonus(data, 37.5f) == 37.5f,
            "existing configured Mark bonus remains live without item stats");
        foreach (var skill in new[] { 0f, 50f, 100f })
        {
            var reserve = DefensiveShiftRules.Interpolate(skill, 30, 20);
            var total = 20 + SorceryProgression.MarkEitrBonus(data, 20);
            var maximum = DefensiveShiftRules.AvailableMaximum(total, reserve, true);
            check(maximum == 10 + skill / 10, "food plus permanent bonus is reserved once at skill " + skill);
            SorceryProgression.SetMarkVisible(data, false);
            check(DefensiveShiftRules.AvailableMaximum(20 + SorceryProgression.MarkEitrBonus(data, 20), reserve, true) == maximum,
                "hidden Mark does not change passive reserve at skill " + skill);
            var markOnly = SorceryProgression.MarkEitrBonus(data, 20);
            check(DefensiveShiftRules.AvailableMaximum(markOnly, reserve, true) == (skill < 100 ? 20 : 0),
                "insufficient and exact maximum Eitr preserve existing reserve rules at skill " + skill);
        }
    }
}
