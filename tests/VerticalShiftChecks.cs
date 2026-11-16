using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

internal static class VerticalShiftChecks
{
    internal static void Run(Action<bool, string> check)
    {
        bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;
        foreach (var enabled in new[] { false, true })
        foreach (var held in new[] { false, true })
            check(VerticalShiftRules.Enabled(enabled, held) == (enabled && held),
                "Vertical Shift: requires enabled Air Shift and held Sneak " + (enabled, held));
        foreach (var sample in new[] { (0, 3f), (25, 6f), (50, 9f), (75, 12f), (100, 15f) })
        foreach (var skill in new[] { 0f, 50, 100 })
            check(Near(AbilityBalance.Calculate(AbilityIds.Shift, ModifierIds.AirShift, sample.Item1, skill).VerticalHeight, sample.Item2),
                "Vertical Shift: requested height is independent of Sorcery skill " + (sample, skill));
        foreach (var power in new[] { -1, 101 })
        {
            var rejected = false;
            try { AbilityBalance.Calculate(AbilityIds.Shift, ModifierIds.AirShift, power, 0); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            check(rejected, "Vertical Shift: invalid modifier power rejected " + power);
        }
        check(VerticalShiftRules.SafeHeight(15, null, 0.02f, 0.4f) == 15,
            "Vertical Shift: open sky needs no support and allows full height");
        check(Near(VerticalShiftRules.SafeHeight(15, 4, 0.02f, 0.4f), 3.98f),
            "Vertical Shift: ceiling limits travel to first capsule hit minus skin");
        check(VerticalShiftRules.SafeHeight(3, 10, 0.02f, 0.4f) == 3,
            "Vertical Shift: distant obstruction cannot extend purchased height");
        check(VerticalShiftRules.SafeHeight(3, 3, 0.02f, 0.4f) < 3,
            "Vertical Shift: obstruction exactly at destination keeps contact margin");
        foreach (var distance in new[] { 0f, 0.01f, 0.5f, 1.01f })
            check(VerticalShiftRules.SafeHeight(15, distance, 0.02f, 0.4f) == 0,
                "Vertical Shift: blocked or sub-metre travel cancels instead of crossing ceiling " + distance);
        check(VerticalShiftRules.SafeHeight(15, 1.02f, 0.02f, 0.4f) >= 1,
            "Vertical Shift: minimum useful ascent accepted");
        check(VerticalShiftRules.SafeHeight(15, 1.1f, 0.02f, 1.2f) == 0,
            "Vertical Shift: scaled capsule minimum displacement is respected");
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, -1f, 0f })
            check(VerticalShiftRules.SafeHeight(invalid, null, 0.02f, 0.4f) == 0,
                "Vertical Shift: invalid requested height rejected " + invalid);
        foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, -1f })
            check(VerticalShiftRules.SafeHeight(3, invalid, 0.02f, 0.4f) == 0
                && VerticalShiftRules.SafeHeight(3, null, invalid, 0.4f) == 0
                && VerticalShiftRules.SafeHeight(3, null, 0.02f, invalid) == 0,
                "Vertical Shift: invalid collision geometry rejected " + invalid);
        foreach (var sample in new[] { (0f, 15f, 15f), (100f, 70f, 100f), (100f, 115f, 115f), (15f, 15f, 15f) })
            check(VerticalShiftRules.FallAltitude(sample.Item1, sample.Item2) == sample.Item3,
                "Vertical Shift: fall apex cannot be lowered by repeated ascent " + sample);

        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), "VerticalShift-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            { SaveOnConfigSet = false };
        var rules = new LevelProgressionRules(file);
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.FirstAwakening(data); SorceryProgression.Learn(data, AbilityIds.Shift);
        data.fragments = 100000;
        check(!rules.Quote(data, UpgradeKind.Modifier, AbilityIds.Shift, ModifierIds.AirShift).CanPurchase
            && !SorceryProgression.Parameter(data, AbilityIds.Shift, ModifierIds.AirShift),
            "Vertical Shift: unlearned modifier grants neither upgrades nor air mode");
        SorceryProgression.LearnModifier(data, AbilityIds.Shift, ModifierIds.AirShift);
        check(!SorceryProgression.Parameter(data, AbilityIds.Shift, ModifierIds.AirShift),
            "Vertical Shift: learned but disabled modifier does not enable air mode");
        SorceryProgression.SetParameter(data, AbilityIds.Shift, ModifierIds.AirShift, true);
        data = SorceryDataCodec.Copy(data); SorceryPersistence.Validate(data);
        var mod = data.learnedModifiers.Single();
        check(mod.level == 0 && mod.power == 0 && SorceryProgression.Parameter(data, AbilityIds.Shift, ModifierIds.AirShift),
            "Vertical Shift: old owned-zero save loads enabled without migration or free levels");
        var balance = data.fragments;
        for (var level = 0; level < 100; level++)
        {
            var quote = rules.Quote(data, UpgradeKind.Modifier, AbilityIds.Shift, ModifierIds.AirShift);
            check(quote.Level == level && quote.Limit == 100 && quote.CanPurchase && quote.Cost == level + 1
                && rules.Purchase(data, UpgradeKind.Modifier, AbilityIds.Shift, ModifierIds.AirShift, level)
                && mod.level == level + 1 && mod.power == (level == 0 ? 1 : 0) && data.fragments == balance - quote.Cost,
                "Vertical Shift: target-level price and selected-power policy preserved at level " + level);
            if (level == 0)
                check(rules.SelectPower(data, AbilityIds.Shift, ModifierIds.AirShift, 0),
                    "Vertical Shift: maximum power follows the first upgrade; a deliberately lower choice stays selected thereafter");
            balance = data.fragments;
        }
        check(mod.fragmentsSpent == Enumerable.Range(1, 100).Sum() && rules.SelectPower(data, AbilityIds.Shift, ModifierIds.AirShift, 100),
            "Vertical Shift: same fragment economy and full purchased power available");
        data = SorceryDataCodec.Copy(data); SorceryPersistence.Validate(data);
        check(SorceryProgression.Power(data, AbilityIds.Shift, ModifierIds.AirShift) == 100
            && SorceryProgression.Parameter(data, AbilityIds.Shift, ModifierIds.AirShift),
            "Vertical Shift: upgraded power and activation survive native save codec");
        var before = SorceryDataCodec.Serialize(data);
        check(rules.Quote(data, UpgradeKind.Modifier, AbilityIds.Shift, ModifierIds.AirShift).AtLimit
            && !rules.Purchase(data, UpgradeKind.Modifier, AbilityIds.Shift, ModifierIds.AirShift, 100)
            && !rules.SelectPower(data, AbilityIds.Shift, ModifierIds.AirShift, 101)
            && SorceryDataCodec.Serialize(data) == before, "Vertical Shift: level and power 101 reject without spending");
        check(rules.SelectPower(data, AbilityIds.Shift, ModifierIds.AirShift, 0),
            "Vertical Shift: selected power can return to zero while keeping purchased levels");

        // Check integration with real game/mod assemblies without pretending to run Unity physics.
        using var game = AssemblyDefinition.ReadAssembly(typeof(Player).Assembly.Location);
        var nativeControls = game.MainModule.Types.Single(t => t.Name == "PlayerController").Methods
            .Single(m => m.Name == "FixedUpdate").Body.Instructions;
        foreach (var name in new[] { "Crouch", "JoyCrouch" })
            check(nativeControls.Any(i => Equals(i.Operand, name) && i.Next?.Operand is MethodReference m
                && m.DeclaringType.Name == "ZInput" && m.Name == "GetButton"),
                "Vertical Shift: held native Sneak action verified against installed Valheim " + name);
        using var assembly = AssemblyDefinition.ReadAssembly(typeof(AbilityController).Assembly.Location);
        var types = assembly.MainModule.GetTypes().ToArray();
        var resolver = types.Single(t => t.Name == "ShiftTargetResolver").Methods.Single(m => m.Name == "ResolveVertical");
        var calls = resolver.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(!calls.Any(m => m.Name.Contains("Camera") || m.Name == "Surface" || m.Name == "GetEyePoint")
            && calls.Any(m => m.Name == "UpwardObstruction") && calls.Any(m => m.Name == "Validate"),
            "Vertical Shift: resolver uses capsule path and shared destination validation without camera or support search");
        var validator = types.Single(t => t.Name == "ShiftDestinationValidator");
        check(validator.Methods.Single(m => m.Name == "UpwardObstruction").Body.Instructions
            .Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "Physics" && m.Name == "CapsuleCastAll"),
            "Vertical Shift: full path uses real Unity capsule sweep");
        var validateCalls = validator.Methods.Single(m => m.Name == "Validate").Body.Instructions
            .Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(new[] { "Inside", "IsAreaReady", "OverlapCapsule" }.All(name => validateCalls.Any(m => m.Name == name)),
            "Vertical Shift: shared validation retains Dreams, loaded-area and final capsule checks");
        var teleport = types.Single(t => t.Name == "ShiftTeleport").Methods.Single(m => m.Name == "Execute");
        var teleportCalls = teleport.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(!teleportCalls.Any(m => m.Name == "TeleportTo") && teleportCalls.Count(m => m.Name == "SyncNow") >= 2
            && teleportCalls.Any(m => m.Name == "FallAltitude")
            && teleportCalls.Any(m => m.Name == "set_linearVelocity"),
            "Vertical Shift: instant native synchronization and fall policy retain velocity rollback");
        var stop = teleport.Body.Instructions.Single(i => i.Operand is MethodReference m && m.Name == "StopMovement");
        var skipStop = stop.Previous.Previous;
        check((skipStop.OpCode.Code == Mono.Cecil.Cil.Code.Brtrue || skipStop.OpCode.Code == Mono.Cecil.Cil.Code.Brtrue_S)
            && skipStop.Operand is Mono.Cecil.Cil.Instruction afterStop && afterStop.Offset > stop.Offset
            && skipStop.Previous.Operand is ParameterDefinition flag && flag.Name == "preserveFallState",
            "Vertical Shift: preserving fall state bypasses native velocity reset; ordinary Shift retains it");
    }
}
