using System;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

internal static class EffectsChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var origin = new Vector3(100f, 2f, -30f);
        var arrival = new Vector3(112f, 8f, -30f);
        check(BlinkEffectsValidation.Accept(10, 10, origin, arrival, arrival, 20f),
            "combined Blink effects accept owner and actual ground/air positions");
        check(BlinkEffectsValidation.Accept(10, 10, origin, arrival, origin, 20f),
            "combined Blink effects tolerate character replication preceding teleport");
        check(!BlinkEffectsValidation.Accept(11, 10, origin, arrival, arrival, 20f),
            "combined Blink effects reject a different character owner");
        check(!BlinkEffectsValidation.Accept(10, 10, origin, new Vector3(float.NaN, 0, 0), arrival, 20f),
            "combined Blink effects reject non-finite arrival");
        check(!BlinkEffectsValidation.Accept(10, 10, origin, new Vector3(125f, 2f, -30f), arrival, 20f),
            "combined Blink effects reject pair exceeding Blink range");
        check(!BlinkEffectsValidation.Accept(10, 10, origin, arrival, new Vector3(1000, 0, 0), 20f),
            "combined Blink effects reject positions remote from character ZDO");
    }
}
