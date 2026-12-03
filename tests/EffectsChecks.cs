using System;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

internal static class EffectsChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var origin = new Vector3(100f, 2f, -30f);
        var arrival = new Vector3(112f, 8f, -30f);
        check(ShiftEffectsValidation.Accept(10, 10, origin, origin, origin, 20f),
            "stationary defensive flicker is accepted by the existing owner-validated effects event");
        check(ShiftEffectsValidation.Accept(10, 10, origin, arrival, arrival, 20f),
            "combined Shift effects accept owner and actual ground/air positions");
        check(ShiftEffectsValidation.Accept(10, 10, origin, arrival, origin, 20f),
            "combined Shift effects tolerate character replication preceding teleport");
        check(!ShiftEffectsValidation.Accept(11, 10, origin, arrival, arrival, 20f),
            "combined Shift effects reject a different character owner");
        check(!ShiftEffectsValidation.Accept(10, 10, origin, new Vector3(float.NaN, 0, 0), arrival, 20f),
            "combined Shift effects reject non-finite arrival");
        check(!ShiftEffectsValidation.Accept(10, 10, origin, new Vector3(125f, 2f, -30f), arrival, 20f),
            "combined Shift effects reject pair exceeding Shift range");
        check(!ShiftEffectsValidation.Accept(10, 10, origin, arrival, new Vector3(1000, 0, 0), 20f),
            "combined Shift effects reject positions remote from character ZDO");
        foreach (var height in new[] { 3f, 6f, 9f, 12f, 15f })
        {
            var vertical = origin + Vector3.up * height;
            check(ShiftEffectsValidation.Accept(10, 10, origin, vertical, origin, 55)
                && ShiftEffectsValidation.Accept(10, 10, origin, vertical, vertical, 55),
                "vertical effects accept all progression heights before and after native position replication " + height);
        }
    }
}
