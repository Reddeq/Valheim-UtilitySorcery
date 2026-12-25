using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Concentration;

internal static class ConcentrationIntegrationChecks
{
    internal static void Run(Action<bool, string> check)
    {
        using var assembly = AssemblyDefinition.ReadAssembly(typeof(AbilityController).Assembly.Location);
        var types = assembly.MainModule.GetTypes().ToArray();
        check(!types.Any(t => t.FullName.IndexOf(".Dreams.", StringComparison.OrdinalIgnoreCase) >= 0),
            "Integration: standalone assembly contains no dungeon runtime types");
        var forbidden = new[] { "UseEitr", "AddEitr", "GetEitr", "GetMaxEitr", "SetMaxEitr", "RPC_UseEitr" };
        foreach (var type in types)
        {
            var instructions = type.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).ToArray();
            check(!instructions.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "Player" && forbidden.Contains(m.Name)),
                "Integration: shipped type has no vanilla resource calls: " + type.FullName);
            check(!instructions.Any(i => i.Operand is FieldReference f && (f.Name == "m_eitrRate" || f.Name == "m_eitrRegenTimer")),
                "Integration: no vanilla multiplier/timer dependency: " + type.FullName);
        }
        check(!types.Any(t => t.FullName.EndsWith("SorceryPlayerHooks/FoodEitr")), "Integration: vanilla food hook removed");
        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), "ConcentrationPhysics-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            { SaveOnConfigSet = false };
        var tele = new TelekinesisConfig(file);
        check(tele.Range(0) == 22 && tele.Range(100) == 22, "Integration: Telekinesis range follows selected power");
        var physics = types.Single(t => t.Name == "TelekinesisPhysicsController");
        check(!physics.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference m && m.Name == "AtSkill"), "Integration: no hidden skill force multiplier");
        var clock = new DefensiveDodgeClock();
        clock.Begin(AbilityBalance.Calculate("shift", "activeDefensiveShift", 0, 100).AdditionalInvulnerability);
        check(Math.Abs(clock.RemainingImmunity - 0.45f) < 0.0001f, "Integration: zero-level active defense preserves original immunity");
        clock.Begin(0.1f); clock.Tick(0.36f);
        check(clock.Invincible, "Integration: purchased additional immunity survives original deadline");
        clock.Cancel(); check(!clock.Invincible, "Integration: cancellation clears extended immunity");
        foreach (var dt in new[] { 0.02f, 0.1f })
        {
            var pool = new ConcentrationPool(20); pool.Configure(20, 1, 0);
            using (pool.BeginContinuous())
                for (var i = 0; i < (int)Math.Round(2 / dt); i++) { pool.Tick(dt, true, true); pool.TrySpend(dt); }
            check(Math.Abs(pool.Current - 18) < 0.0002f, "Integration: continuous cost uses elapsed time without compensating regen " + dt);
        }
        var sight = types.Single(t => t.Name == "ClairvoyanceSession");
        var sightCalls = sight.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(sightCalls.Any(m => m.Name == "TrySpend") && sightCalls.Any(m => m.Name == "Dispose"),
            "Clairvoyance session pays ongoing concentration and releases continuous lease");
        var sightAbility = types.Single(t => t.Name == "ClairvoyanceAbility");
        check(sightAbility.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference m && m.Name == "BeginContinuous"),
            "Clairvoyance starts continuous resource lease");
        var sightPool = new ConcentrationPool(20); sightPool.Configure(20, 1, 0);
        var sightValues = AbilityBalance.Calculate("clairvoyance", null, 0, 0);
        check(sightPool.TrySpend(sightValues.Cost), "Clairvoyance activation costs 2");
        using (sightPool.BeginContinuous())
            for (int i = 0; i < 10; i++)
            { sightPool.Tick(1f, true, true); sightPool.TrySpend(sightValues.Drain); }
        check(Math.Abs(sightPool.Current - 13f) < 0.0001f, "Clairvoyance holds ten seconds without regeneration");
        sightPool.Tick(1f, false, false);
        check(Math.Abs(sightPool.Current - 14f) < 0.0001f, "Clairvoyance release restores regeneration");
        var transaction = new ConcentrationPool(20); transaction.Configure(20, 1, 0);
        var payment = new ImpulsePayment(); var applied = 0;
        bool Pay() => payment.TryApply(5, () => transaction.Current, amount => transaction.TrySpend(amount), transaction.Refund,
            () => applied++, () => applied--);
        check(Pay() && !Pay() && transaction.Current == 15 && applied == 1, "Integration: independent resource paid once per Impulse receipt");
        var failed = new ImpulsePayment();
        try { failed.TryApply(5, () => transaction.Current, amount => transaction.TrySpend(amount), transaction.Refund,
            () => throw new InvalidOperationException(), () => { }); } catch (InvalidOperationException) { }
        check(transaction.Current == 15 && !failed.Applied, "Integration: failed Impulse refunds own Concentration payment");
        foreach (var skill in new[] { 0f, 50, 100 })
        foreach (var maximum in new[] { 0f, 10, 20, 30, 50 })
        {
            var passive = AbilityBalance.Calculate("shift", "passiveDefensiveShift", 1, skill).Reserve;
            var recall = AbilityBalance.Calculate("telekinesis", "recall", 1, skill).Reserve;
            var suspended = AbilityBalance.Calculate("telekinesis", "suspension", 11, skill);
            var available = DefensiveShiftRules.AvailableMaximum(maximum, passive, true);
            var afterRecall = RecallRules.Reserve(available, recall, true, out var recallAvailable);
            var count = Math.Min(suspended.MaxSuspendedObjects, SuspensionRules.Capacity(afterRecall, suspended.Reserve));
            var remainder = SuspensionRules.AvailableMaximum(afterRecall, suspended.Reserve, count);
            check(remainder >= 0 && remainder <= maximum && (!recallAvailable || Math.Abs(available - afterRecall - recall) < 0.0001f)
                && count <= 3 && count * suspended.Reserve <= afterRecall,
                "Integration: priority reservations and object limit stay within independent capacity " + (skill, maximum));
        }
    }
}
