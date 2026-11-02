using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using BepInEx.Configuration;
using Mono.Cecil;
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
        var shift = new ModConfig(file);
        var defense = new DefensiveShiftConfig(file);
        var offense = new OffensiveShiftConfig(file);
        var tele = new TelekinesisConfig(file);
        var quick = new QuickThrowConfig(file);
        var impulse = new ImpulseConfig(file);
        var recall = new RecallConfig(file);
        var suspension = new SuspensionConfig(file);
        var provider = new AbilityStatsProvider(null, shift, defense, offense, tele, quick, impulse, recall, suspension);
        AbilityStats Stats(string ability, string modifier = null, float level = 50, float rate = 1) => provider.Calculate(ability, modifier, level, rate);
        float Value(AbilityStats stats, string key) => stats.Rows.Single(row => row.Label == key).Value;
        bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;
        foreach (var level in new[] { 0f, 50f, 100f })
        {
            var t = level / 100;
            foreach (var rate in new[] { 0f, 1f, 2f })
            {
                var stats = Stats(AbilityIds.Shift, level: level, rate: rate);
                check(Value(stats, K.StatsCost) == (20 - 10 * t) * rate && Value(stats, K.StatsRange) == 10 + 10 * t,
                    $"Shift UI current cost/range at skill {level}, world rate {rate}");
                check(!stats.Rows.Any(row => row.Label == K.StatsCooldown), "zero ordinary cooldown is omitted");
                stats = Stats(AbilityIds.Telekinesis, level: level, rate: rate);
                check(Value(stats, K.StatsDrain) == (5 - 4 * t) * rate && Value(stats, K.StatsThrowCost) == (10 - 5 * t) * rate
                    && Value(stats, K.StatsCaptureHoldRange) == 15 + 15 * t && stats.Rows.Single(row => row.Label == K.StatsDrain).Unit == AbilityStatUnit.EitrPerSecond,
                    $"Telekinesis UI continuous drain and throw cost at skill {level}, world rate {rate}");
                stats = Stats(AbilityIds.Telekinesis, ModifierIds.QuickThrow, level, rate);
                check(Value(stats, K.StatsCost) == (20 - 10 * t) * rate && Value(stats, K.StatsThrowPower) == 40 + 40 * t
                    && stats.Rows.Count == 3 && Value(stats, K.StatsSpeedLimit) == 80,
                    $"Quick Throw UI shows only cost and throw speeds at skill {level}, world rate {rate}");
                stats = Stats(AbilityIds.Telekinesis, ModifierIds.Impulse, level, rate);
                check(Value(stats, K.StatsCost) == (10 - 5 * t) * rate && Near(Value(stats, K.StatsSpeedBonus), 50 + 25 * t)
                    && Near(Value(stats, K.StatsDirectDamageBonus), 20 + 30 * t),
                    $"Impulse UI converts actual multipliers to bonuses at skill {level}, world rate {rate}");
                stats = Stats(AbilityIds.Shift, ModifierIds.ActiveDefensiveShift, level, rate);
                check(Value(stats, K.StatsCost) == 10 - 5 * t && stats.Rows.Count == 1,
                    $"active dodge UI ignores world rate at skill {level}, world rate {rate}");
                stats = Stats(AbilityIds.Shift, ModifierIds.PassiveDefensiveShift, level, rate);
                check(Value(stats, K.StatsReserve) == 20 && Value(stats, K.StatsCooldown) == 20 - 10 * t
                    && stats.Rows.Count == 2
                    && !stats.Rows.Any(row => row.Label == K.StatsCost),
                    $"passive Shift UI reservation is neither consumption nor world-scaled at skill {level}, world rate {rate}");
                stats = Stats(AbilityIds.Telekinesis, ModifierIds.Recall, level, rate);
                check(Value(stats, K.StatsReserve) == 10 && Value(stats, K.StatsReturnSpeed) == 25 + 25 * t && stats.Rows.Count == 2,
                    $"Recall UI has current speed and reserve without fictional distance at skill {level}, world rate {rate}");
            }
            var offensive = Stats(AbilityIds.Shift, ModifierIds.OffensiveShift, level);
            check(Value(offensive, K.StatsDamageBonus) == 10 + 15 * t && offensive.Rows.Count == 1,
                "Offensive Shift UI shows only damage bonus");
        }
        check(provider.Get(null, AbilityIds.Shift, null).Rows.Count == 0, "missing player/services do not invent skill zero or values");
        check(Stats(AbilityIds.Shift, ModifierIds.AirShift).Rows.Count == 0 && Stats("unknown").Rows.Count == 0
            && Stats(AbilityIds.Telekinesis, ModifierIds.AirShift).Rows.Count == 0, "no duplicate Air Shift or unsupported stats");
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f })
        {
            check(!Stats(AbilityIds.Shift, rate: invalid).Rows.Any(row => row.Label == K.StatsCost), "invalid world rate omits uncomputable cost");
            check(!Stats(AbilityIds.Telekinesis, ModifierIds.QuickThrow, rate: invalid).Rows.Any(row => row.Label == K.StatsCost), "invalid Quick Throw cost is not shown as zero");
            check(Stats(AbilityIds.Shift, level: invalid).Rows.Count == 0, "invalid skill cannot appear as a real level");
        }
        var missing = new AbilityStatsProvider(null, null, null, null, null, null, null, null, null);
        check(missing.Calculate(AbilityIds.Shift, null, 50, 1).Rows.Count == 0
            && missing.Calculate(AbilityIds.Telekinesis, ModifierIds.Recall, 50, 1).Rows.Count == 0, "missing configuration does not fabricate stats");
        shift.ShiftBaseEitrCost.Value = float.NaN;
        check(float.IsNaN(shift.ShiftBaseEitrCost.Value)
            ? !Stats(AbilityIds.Shift).Rows.Any(row => row.Label == K.StatsCost)
            : Value(Stats(AbilityIds.Shift), K.StatsCost) == shift.ShiftCost(50),
            "Shift UI follows BepInEx-normalized config or omits an unavailable cost");
        shift.ShiftBaseEitrCost.Value = 20;
        offense.DamageBonusAtSkill0.Value = float.NaN;
        check(float.IsNaN(offense.DamageBonusAtSkill0.Value)
            ? !Stats(AbilityIds.Shift, ModifierIds.OffensiveShift).Rows.Any(row => row.Label == K.StatsDamageBonus)
            : Value(Stats(AbilityIds.Shift, ModifierIds.OffensiveShift), K.StatsDamageBonus) == offense.Bonus(50),
            "offensive UI follows BepInEx-normalized config or omits an unavailable bonus");
        offense.DamageBonusAtSkill0.Value = 10;
        var unchanged = Stats(AbilityIds.Shift);
        check(unchanged.SameAs(Stats(AbilityIds.Shift)), "identical snapshots need no UI redraw");
        shift.ShiftMinEitrCost.Value = 6; shift.ShiftMaxDistance.Value = 30; shift.ShiftCooldown.Value = 0.02f;
        var changed = Stats(AbilityIds.Shift);
        check(Value(changed, K.StatsCost) == 13 && Value(changed, K.StatsRange) == 20 && Value(changed, K.StatsCooldown) == 0.02f
            && !unchanged.SameAs(changed), "live Shift endpoints and nonzero cooldown invalidate snapshot");
        check(!changed.SameAs(Stats(AbilityIds.Shift, level: 100)) && !changed.SameAs(Stats(AbilityIds.Shift, rate: 2)),
            "native skill and world rate changes invalidate the displayed data");
        tele.ThrowEitrAtSkill100.Value = 1; tele.RangeAtSkill100.Value = 45; tele.EitrPerSecondAtSkill100.Value = 3;
        check(Value(Stats(AbilityIds.Telekinesis), K.StatsThrowCost) == 5.5f && Value(Stats(AbilityIds.Telekinesis), K.StatsCaptureHoldRange) == 30
            && Value(Stats(AbilityIds.Telekinesis), K.StatsDrain) == 4, "Telekinesis UI reads live throw/hold config");
        defense.ActiveDefensiveShiftEitrCostMaxSkill.Value = 2; defense.PassiveDefensiveShiftEitrReserve.Value = 12;
        defense.PassiveDefensiveShiftMinDistance.Value = 4; defense.PassiveDefensiveShiftMaxDistance.Value = 2;
        check(Value(Stats(AbilityIds.Shift, ModifierIds.ActiveDefensiveShift), K.StatsCost) == 6
            && Value(Stats(AbilityIds.Shift, ModifierIds.PassiveDefensiveShift), K.StatsReserve) == 12,
            "defensive UI shares live cost and reserve");
        offense.DamageBonusAtSkill100.Value = 50; offense.TargetingEnabled.Value = false;
        check(Value(Stats(AbilityIds.Shift, ModifierIds.OffensiveShift), K.StatsDamageBonus) == 30
            && !Stats(AbilityIds.Shift, ModifierIds.OffensiveShift).Rows.Any(row => row.Label == K.StatsBehindDistance),
            "offensive UI reads live bonus and targeting toggle");
        quick.EitrCostAtSkill100.Value = 4; quick.TargetAssistEnabled.Value = false;
        check(Value(Stats(AbilityIds.Telekinesis, ModifierIds.QuickThrow), K.StatsCost) == 12
            && !Stats(AbilityIds.Telekinesis, ModifierIds.QuickThrow).Rows.Any(row => row.Label == K.StatsTargetRange), "Quick Throw live cost/assist config");
        impulse.VelocityAtSkill100.Value = 0; impulse.DamageAtSkill100.Value = 2;
        check(Value(Stats(AbilityIds.Telekinesis, ModifierIds.Impulse), K.StatsSpeedBonus) == -25
            && Near(Value(Stats(AbilityIds.Telekinesis, ModifierIds.Impulse), K.StatsDirectDamageBonus), 60), "configured multipliers below one remain truthful negative bonuses");
        recall.ReturnSpeedAtSkill100.Value = 75; recall.EitrReserve.Value = 8;
        check(Value(Stats(AbilityIds.Telekinesis, ModifierIds.Recall), K.StatsReturnSpeed) == 50
            && Value(Stats(AbilityIds.Telekinesis, ModifierIds.Recall), K.StatsReserve) == 8, "Recall UI uses live speed/reserve");
        foreach (var state in new[] { 0, 1, 2 })
        {
            var label = AbilityStatsProvider.ReserveState(state);
            var stats = provider.Calculate(AbilityIds.Telekinesis, ModifierIds.Recall, 50, 3, label);
            check(stats.Rows.Single(row => row.Label == K.StatsReserve).State == label && Value(stats, K.StatsReserve) == 8,
                "configured reserve remains visible when unlearned/inactive, unavailable or reserved: " + state);
        }
        check(AbilityStatsProvider.ReserveState(0) == K.StatsReserveInactive && AbilityStatsProvider.ReserveState(1) == K.StatsReserveUnavailable
            && AbilityStatsProvider.ReserveState(2) == K.StatsReserveActive, "reservation states match existing gameplay publisher encoding");
        var suspended = Stats(AbilityIds.Telekinesis, ModifierIds.Suspension);
        check(Value(suspended, K.StatsReservePerObject) == 30 && suspended.Rows.Count == 2
            && !suspended.Rows.Any(row => row.Label == K.StatsActiveReserve), "Suspension shows per-object reserve without invented active total");
        suspended = provider.Calculate(AbilityIds.Telekinesis, ModifierIds.Suspension, 50, 2, reserved: 60);
        check(Value(suspended, K.StatsActiveReserve) == 60 && !suspended.Rows.Any(row => row.Label == K.StatsCost), "Suspension actual total is distinct from per-object reserve and spend");
        suspension.EitrReservePerObject.Value = 40;
        check(Value(Stats(AbilityIds.Telekinesis, ModifierIds.Suspension), K.StatsReservePerObject) == 40, "Suspension UI reads live reserve");
        foreach (var culture in new[] { CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo("ru-RU") })
        {
            var text = AbilityStatsFormatting.Number(7.5f, culture);
            check(text == (culture.Name == "ru-RU" ? "7,5" : "7.5"), "stat decimals follow locale: " + culture.Name);
            foreach (var tiny in new[] { 0.02f, 0.000001f, -0.00001f, float.Epsilon })
                check(float.Parse(AbilityStatsFormatting.Number(tiny, culture), culture) != 0, "small nonzero stat survives formatting: " + culture.Name);
            check(AbilityStatsFormatting.Number(15, culture) == "15", "whole stats have no redundant decimals");
            check(AbilityStatsFormatting.Number(50, culture, true) == "+50"
                && AbilityStatsFormatting.Number(-25, culture, true) == "-25"
                && AbilityStatsFormatting.Number(0, culture, true) == "0", "production bonus formatter preserves increase, reduction and zero");
        }
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
        if (root == null) throw new InvalidOperationException("Repository missing");
        foreach (var language in new[] { "English", "Russian" })
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Translations", language, "ui.json")));
            var translations = json.RootElement;
            foreach (var field in typeof(K).GetFields().Where(field => field.Name.StartsWith("Stats", StringComparison.Ordinal)))
                check(translations.TryGetProperty(((string)field.GetRawConstantValue()).TrimStart('$'), out var text) && !string.IsNullOrWhiteSpace(text.GetString()),
                    language + " has stat localization " + field.Name);
            var percent = translations.GetProperty(K.StatsUnitPercent.TrimStart('$')).GetString();
            check(string.Format(percent, "+50") == "+50%", language + " displays a 1.5 multiplier as +50%");
        }
        // Verify the installed game, rather than assuming UseEitr has no other multiplier.
        using var assembly = AssemblyDefinition.ReadAssembly(typeof(Player).Assembly.Location);
        var useEitr = assembly.MainModule.Types.Single(type => type.Name == "Player").Methods.Single(method => method.Name == "UseEitr");
        check(useEitr.Body.Instructions.Any(instruction => instruction.Operand is FieldReference field && field.FullName == "System.Single Game::m_eitrRate"),
            "installed Player.UseEitr applies the world rate");
    }
}
