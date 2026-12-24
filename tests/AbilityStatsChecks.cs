using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.UI;
using K = ReddeqsUtilitySorcery.Localization.SorceryLocalizationKeys.UI;

internal static class AbilityStatsChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), "SorceryStats-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            { SaveOnConfigSet = false };
        var shift = new ModConfig(file); var tele = new TelekinesisConfig(file);
        var provider = new AbilityStatsProvider(null, shift, new DefensiveShiftConfig(file), new OffensiveShiftConfig(file),
            tele, new QuickThrowConfig(file), new ImpulseConfig(file), new RecallConfig(file), new SuspensionConfig(file));
        float Value(AbilityStats stats, string key) => stats.Rows.Single(row => row.Label == key).Value;
        bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;
        foreach (var skill in new[] { 0f, 50f, 100f })
        {
            var sight = provider.Calculate(AbilityIds.Clairvoyance, null, skill);
            var expected = AbilityBalance.Calculate(AbilityIds.Clairvoyance, null, 0, skill);
            check(sight.Rows.Count == 2 && Near(Value(sight, K.StatsCost), expected.Cost)
                && Near(Value(sight, K.StatsDrain), expected.Drain),
                "Clairvoyance trance card shows live activation cost and drain only");
            var afterimage = provider.Calculate(AbilityIds.Clairvoyance, ModifierIds.Afterimage, skill);
            var afterimageValues = AbilityBalance.Calculate(AbilityIds.Clairvoyance, ModifierIds.Afterimage, 0, skill);
            check(afterimage.Rows.Count == 1 && Near(Value(afterimage, K.StatsDuration), 10f)
                && afterimage.Rows[0].Unit == AbilityStatUnit.Seconds && afterimageValues.Cost == 0f
                && afterimageValues.Drain == 0f && afterimageValues.Reserve == 0f,
                "Afterimage displays only its fixed free ten-second duration");
        }
        foreach (var skill in new[] { 0f, 50, 100 })
        foreach (var power in new[] { 0, 1, 9, 10, 11, 19, 20, 50, 99, 100 })
        foreach (var ability in new[] { AbilityIds.Shift, AbilityIds.Telekinesis })
        {
            var modifiers = ability == AbilityIds.Shift
                ? new[] { null, ModifierIds.AirShift, ModifierIds.ActiveDefensiveShift, ModifierIds.PassiveDefensiveShift, ModifierIds.OffensiveShift }
                : new[] { null, ModifierIds.QuickThrow, ModifierIds.Impulse, ModifierIds.Recall, ModifierIds.Suspension };
            foreach (var modifier in modifiers)
            {
                var values = modifier == ModifierIds.OffensiveShift ? AbilityBalance.Offensive(2, power, skill)
                    : AbilityBalance.Calculate(ability, modifier, power, skill);
                var stats = provider.Calculate(ability, modifier, skill, power: power, shiftPower: 2, telekinesisPower: 50);
                check(stats.SkillLevel == skill && stats.Rows.Count > 0, "Stats: real skill and power snapshot " + (ability, modifier, skill, power));
                check(!stats.Rows.Any(r => r.Label == K.StatsHeading || r.Label == K.StatsDiscount ||
                    r.Label == K.StatsBaseCost || r.Label == K.StatsBaseDrain || r.Label == K.StatsBaseReserve),
                    "Stats: no diagnostic heading, native-skill discount or base costs in the card");
                if (values.BaseCost > 0)
                    check(Near(Value(stats, modifier == null && ability == AbilityIds.Telekinesis ? K.StatsThrowCost : K.StatsCost), values.Cost),
                        "Stats: only the effective paid cost is displayed");
                if (values.BaseDrain > 0) check(Near(Value(stats, K.StatsDrain), values.Drain), "Stats: continuous cost matches gameplay");
                if (values.BaseReserve > 0) check(Near(Value(stats, modifier == ModifierIds.Suspension ? K.StatsReservePerObject : K.StatsReserve), values.Reserve),
                    "Stats: reservation uses same power and single skill discount as gameplay");
                if (modifier == ModifierIds.Suspension)
                    check(Value(stats, K.StatsMaxSuspended) == values.MaxSuspendedObjects &&
                        !stats.Rows.Any(r => r.Label == K.StatsRange || r.Label == K.StatsActiveReserve),
                        "Stats: Suspension shows capacity but omits duplicate live reserve and range");
                if (ability == AbilityIds.Telekinesis && modifier == null)
                    check(Value(stats, K.StatsCaptureHoldRange) == values.Range &&
                        !stats.Rows.Any(r => r.Label == K.StatsThrowPower || r.Label == K.StatsSpeedLimit ||
                            r.Label == K.StatsControlSpeed || r.Label == K.StatsControlAcceleration),
                        "Stats: Telekinesis omits advanced throw physics diagnostics");
                if (modifier == ModifierIds.QuickThrow)
                    check(stats.Rows.Count == 1 && stats.Rows[0].Label == K.StatsCost,
                        "Stats: Quick Throw only shows effective cost");
                if (modifier == ModifierIds.Recall)
                    check(!stats.Rows.Any(r => r.Label == K.StatsReturnSpeed),
                        "Stats: Recall omits return speed");
                if (modifier == ModifierIds.ActiveDefensiveShift) check(Value(stats, K.StatsAdditionalInvulnerability) == values.AdditionalInvulnerability, "Stats: additional immunity");
                if (modifier == ModifierIds.AirShift) check(Near(Value(stats, K.StatsVerticalShiftHeight), values.VerticalHeight)
                    && stats.Rows.Single(row => row.Label == K.StatsVerticalShiftHeight).Unit == AbilityStatUnit.Metres,
                    "Stats: vertical height uses gameplay balance and metre units");
            }
        }
        foreach (var modifier in new[] { ModifierIds.Push, ModifierIds.Pull })
        {
            var stats = provider.Calculate(AbilityIds.Telekinesis, modifier, 50f);
            var cost = stats.Rows.Single(row => row.Label == K.StatsCost);
            check(stats.Rows.Count == 3 && cost.ValueFormat == K.StatsMassCost
                && Near(cost.Value, modifier == ModifierIds.Push ? 7.2f : 9f)
                && Near(Value(stats, K.StatsRange), 22f) && Near(Value(stats, K.StatsCooldown), 3f)
                && stats.Rows.Where(row => row.Label != K.StatsCost).All(row => row.ValueFormat == null),
                "Stats: creature force adds mass note only to skill-adjusted reference cost");
        }
        check(provider.Calculate(AbilityIds.Telekinesis, ModifierIds.QuickThrow, 50f).Rows.All(row => row.ValueFormat == null),
            "Stats: Quick Throw does not show the creature mass cost note");
        check(provider.Get(null, AbilityIds.Shift, null).Rows.Count == 0, "Stats: no fictional player skill");
        check(provider.Calculate("unknown", null, 0).Rows.Count == 0
            && provider.Calculate(AbilityIds.Telekinesis, ModifierIds.AirShift, 0).Rows.Count == 0, "Stats: unknown definitions omitted");
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, -1f })
            check(provider.Calculate(AbilityIds.Shift, null, invalid).Rows.Count == 0, "Stats: invalid native skill omitted");
        var first = provider.Calculate(AbilityIds.Shift, null, 50);
        check(first.SameAs(provider.Calculate(AbilityIds.Shift, null, 50)), "Stats: identical values keep the same display");
        check(!first.SameAs(provider.Calculate(AbilityIds.Shift, null, 100))
            && first.SameAs(provider.Calculate(AbilityIds.Shift, null, 50, power: 2)), "Stats: skill and selected power update displayed values");
        var air = provider.Calculate(AbilityIds.Shift, ModifierIds.AirShift, 50, power: 0);
        var nextAir = provider.Calculate(AbilityIds.Shift, ModifierIds.AirShift, 50, power: 1);
        check(air.SameAs(nextAir) && Near(Value(air, K.StatsVerticalShiftHeight), 6)
            && Near(Value(nextAir, K.StatsVerticalShiftHeight), 6), "Stats: next Air Shift power previews increased height");
        shift.ShiftCooldown.Value = 0.02f;
        check(!first.SameAs(provider.Calculate(AbilityIds.Shift, null, 50)), "Stats: retained native cooldown config updates UI");
        foreach (var state in new[] { 0, 1, 2 })
        {
            var label = AbilityStatsProvider.ReserveState(state);
            var ward = provider.Calculate(AbilityIds.Telekinesis, ModifierIds.WaterWard, 100, label).Rows;
            check(ward.Count == 1 && ward[0].Label == K.StatsReserve && Near(ward[0].Value, 13.6f)
                && ward[0].Unit == AbilityStatUnit.Concentration && ward[0].State == label,
                "Ward: live reserve state " + state);
            var stats = provider.Calculate(AbilityIds.Telekinesis, ModifierIds.Recall, 50, label);
            check(stats.Rows.Single(row => row.Label == K.StatsReserve).State == label && Near(Value(stats, K.StatsReserve), 7.2f),
                "Stats: reserve availability presentation retains published state " + state);
        }
        var suspended = provider.Calculate(AbilityIds.Telekinesis, ModifierIds.Suspension, 50, reserved: 36);
        check(Near(Value(suspended, K.StatsReservePerObject), 9f)
            && !suspended.Rows.Any(r => r.Label == K.StatsCost || r.Label == K.StatsActiveReserve),
            "Stats: per-object reserve remains, live diagnostics are hidden");
        foreach (var culture in new[] { CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo("ru-RU") })
        {
            check(AbilityStatsFormatting.Number(7.5f, culture) == (culture.Name == "ru-RU" ? "7,5" : "7.5"), "Stats: localized decimals");
            foreach (var value in new[] { 1.05f, 0.02f, 0.000001f, float.Epsilon })
                check(float.Parse(AbilityStatsFormatting.Number(value, culture), culture) != 0, "Stats: precise nonzero numbers");
            check(AbilityStatsFormatting.Number(1.05f, culture) == (culture.Name == "ru-RU" ? "1,05" : "1.05"), "Stats: regeneration improvement not rounded away");
        }
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
        if (root == null) throw new InvalidOperationException("Repository missing");
        foreach (var language in new[] { "English", "Russian" })
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Translations", language, "ui.json")));
            foreach (var field in typeof(K).GetFields().Where(f => f.Name.StartsWith("Stats", StringComparison.Ordinal) || f.Name.StartsWith("Concentration", StringComparison.Ordinal)))
                check(json.RootElement.TryGetProperty(((string)field.GetRawConstantValue()).TrimStart('$'), out var text) && !string.IsNullOrWhiteSpace(text.GetString()),
                    language + " localization " + field.Name);
        }
    }
}
