using System;
using ReddeqsUtilitySorcery.Concentration;

internal static class ConcentrationChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var pool = new ConcentrationPool();
        pool.Configure(20, 1, 0);
        check(pool.Maximum == 20 && pool.BaseRegen == 1 && pool.Current == 0, "Concentration: empty independent base context 20 / 1");
        foreach (var state in new[] { (false, false, 1), (true, false, 2), (false, true, 3), (true, true, 3) })
        {
            var context = new ConcentrationPool(); context.Configure(20, 1.25f, 0);
            context.Tick(2, state.Item1, state.Item2);
            check(context.Current == 2.5f * state.Item3, "Concentration: actual elapsed regeneration, highest rest multiplier " + state);
        }
        pool.Tick(1000, true, true);
        check(pool.Current == 20 && pool.TrySpend(20) && pool.Current == 0, "Concentration: cap and exact-cost payment");
        check(!pool.TrySpend(1) && !pool.TrySpend(-1) && !pool.TrySpend(float.NaN), "Concentration: insufficient and invalid debit leave resource unchanged");
        pool.Refund(20); pool.Configure(30, 1, 20);
        check(pool.Current == 10 && pool.AvailableMaximum == 10, "Concentration: reservations clamp current");
        pool.Configure(30, 1, 0);
        check(pool.Current == 10, "Concentration: freeing capacity creates no current resource");
        using (var use = pool.BeginContinuous())
        {
            pool.Tick(1, true, true); pool.TrySpend(0.5f);
            check(pool.Current == 9.5f, "Concentration: sustained use pauses even resting regeneration");
            using (pool.BeginContinuous()) pool.Tick(1, false, false);
            pool.Tick(1, false, false);
            check(pool.Current == 9.5f, "Concentration: nested continuous contexts remain paused");
        }
        pool.Tick(0.5f, false, false);
        check(pool.Current == 10, "Concentration: regeneration resumes immediately without delay");
        pool.Configure(5, 1, 100);
        check(pool.AvailableMaximum == 0 && pool.Current == 0, "Concentration: no negative available capacity");
        foreach (var amount in new[] { 0f, 0.1f, 19.75f, 100000f })
            check(ConcentrationService.TryRead(ConcentrationService.Encode(amount), out var read) && read == amount,
                "Concentration: current resource save round-trip " + amount);
        foreach (var payload in new[] { "2|10", "1|-1", "1|NaN", "1|Infinity", "junk" })
            check(!ConcentrationService.TryRead(payload, out _), "Concentration: reject unsupported/corrupt resource " + payload);
        var other = new ConcentrationPool(); other.Configure(20, 1, 0);
        check(other.Current == 0, "Concentration: independent player / future context");
    }
}
