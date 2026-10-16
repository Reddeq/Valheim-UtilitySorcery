using System;
using System.IO;
using ReddeqsUtilitySorcery.Creatures;
using UnityEngine;

internal static class TelekineticBindingsChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var state = new TelekineticBindingsState();
        var a = new BindingId(new ZDOID(1, 1), 11); var b = new BindingId(new ZDOID(2, 1), 11);
        check(state.Factor(100) == 1 && !state.HasVfx(100), "unbound player has no speed penalty or foot VFX");
        check(state.Set(a, 90, 103, true, 100) && Math.Abs(state.Factor(100) - 0.1f) < 0.00001f && state.HasVfx(100), "bindings reduce ordinary speed by 90 percent with target VFX");
        check(state.Set(a, 90, 103, true, 100) && Math.Abs(state.Factor(100) - 0.1f) < 0.00001f, "repeated ring state does not stack the same slow");
        check(state.Set(b, 90, 105, true, 100) && Math.Abs(state.Factor(100) - 0.1f) < 0.00001f, "two bears do not multiply slows into 99 percent");
        state.Remove(a);
        check(Math.Abs(state.Factor(100) - 0.1f) < 0.00001f && state.HasVfx(100), "ending one ring preserves the other bear's binding");
        state.Remove(new BindingId(b.Bear, 10));
        check(state.Contains(b, 100), "late cancellation for a previous cast cannot remove a current binding");
        check(state.Factor(105) == 1 && !state.HasVfx(105) && !state.Contains(b, 105), "absolute cast deadline removes stale slow and VFX even without an end packet");
        check(!state.Set(a, 90, 99, true, 100) && !state.Set(a, 90, 141, true, 100), "expired or unbounded bindings cannot be applied");
        foreach (var percent in new[] { -1f, 0f, 100f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            check(!state.Set(a, percent, 103, true, 100), "invalid slow percent is rejected: " + percent);
        state.Clear();
        check(state.Set(a, 50, 103, false, 100) && state.Factor(100) == 0.5f && !state.HasVfx(100), "visual switch does not change gameplay speed factor");
        state.Set(b, 90, 104, true, 100);
        check(Math.Abs(state.Factor(100) - 0.1f) < 0.00001f && state.Factor(104) == 1, "different simultaneous penalties use only the strongest active cast");
        state.Clear();
        check(state.Factor(100) == 1 && !state.HasVfx(100), "death/disconnect/controller shutdown clears all local transient leases");
        var speedWithOtherBonuses = 6 * 1.25f * 0.8f;
        state.Set(a, 90, 103, true, 100);
        check(Math.Abs(speedWithOtherBonuses * state.Factor(100) - 0.6f) < 0.00001f
            && speedWithOtherBonuses * state.Factor(103) == 6, "temporary multiplier preserves other bonuses and restores their exact combined speed");
        var ring = new StoneRingState { Id = 10, Owner = 1, Phase = 1, Began = 100, CastTime = 1, Lifetime = 3,
            Speed = 12, Damage = 35, Center = Vector3.zero, Starts = new[] { Vector3.one }, Ends = new Vector3[1], SlowPercent = 90, SlowVfx = true };
        check(TelekineticBindingsState.Deadline(ring) == 111, "preparation fallback is bounded by existing ACK and native slam timeouts");
        ring.Phase = 2; ring.Launch = 102;
        check(TelekineticBindingsState.Deadline(ring) == 105, "binding covers the short flight without extending beyond projectile lifetime");
        var bytes = ring.Encode().GetArray();
        var decoded = StoneRingState.Decode(new ZPackage(bytes));
        check(decoded.SlowPercent == 90 && decoded.SlowVfx && decoded.Launch == 102 && decoded.Damage == 35,
            "real ZPackage carries authoritative binding settings without changing ring timing or damage");
        var legacy = new byte[bytes.Length - 5]; Array.Copy(bytes, legacy, legacy.Length);
        decoded = StoneRingState.Decode(new ZPackage(legacy));
        check(decoded.SlowPercent == 0 && !decoded.SlowVfx, "saved v1 ring packets without the optional bindings tail remain readable and unbound");
        ring.SlowPercent = float.NaN; var rejected = false;
        try { StoneRingState.Decode(new ZPackage(ring.Encode().GetArray())); } catch (InvalidDataException) { rejected = true; }
        check(rejected, "non-finite network slow values cannot reach player movement");
        var bystander = new TelekineticBindingsState();
        check(bystander.Factor(100) == 1 && !bystander.HasVfx(100), "another player's binding ledger remains completely independent");
        state.Clear(); state.Set(a, 50, 105, false, 100); state.Set(b, 90, 103, true, 100);
        check(state.Factor(103) == 0.5f && !state.HasVfx(103), "expiry of the strongest ring restores a still-active weaker penalty without its expired VFX");
        foreach (var until in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            check(!state.Set(a, 90, until, true, 100), "a non-finite lifetime cannot create permanent bindings");
    }
}
