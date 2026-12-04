using System;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

internal static class EffectsChecks
{
    private static void CheckTether(Action<bool, string> check)
    {
        var count = TelekinesisTetherMotion.PointCount;
        var motion = new TelekinesisTetherMotion();
        var a = Vector3.zero; var b = new Vector3(10, 0, 0);
        motion.Step(a, b, 0.016f);
        check(motion.Initialized && motion.Point(0) == a && motion.Point(count - 1) == b
            && Math.Abs(motion.Point(count / 2).y) < 0.001f, "Energy tether: capture initializes straight, with pinned endpoints");
        b.y = 4;
        motion.Step(a, b, 1f / 60f);
        var midpoint = motion.Point(count / 2);
        check(motion.Point(0) == a && motion.Point(count - 1) == b
            && midpoint.y < b.y * (count / 2f) / (count - 1),
            "Energy tether: moving endpoint is pinned while the center lags");
        var crossed = false;
        var target = b * ((count / 2) / (float)(count - 1));
        for (var i = 0; i < 240; i++)
        {
            motion.Step(a, b, 1f / 120f);
            if (motion.Point(count / 2).y > target.y + 0.01f) crossed = true;
        }
        check(crossed && (motion.Point(count / 2) - target).magnitude < 0.06f,
            "Energy tether: inertial overshoot settles after movement stops");
        foreach (var dt in new[] { 1f / 144f, 1f / 60f, 1f / 30f, 0.5f })
        {
            motion.Reset(); motion.Step(a, b, dt);
            for (var i = 0; i < 100; i++)
            {
                var end = new Vector3(10, (float)Math.Sin(i * 0.21) * 4f, 2);
                motion.Step(a, end, dt);
            }
            var bounded = true;
            for (var i = 0; i < count; i++)
            {
                var p = motion.Point(i);
                bounded &= TelekinesisTetherMotion.Valid(a, p);
            }
            check(bounded, "Energy tether: finite bounded points at frame dt=" + dt);
        }
        motion.Step(new Vector3(500, 0, 0), new Vector3(510, 0, 0), 0.016f);
        check(Math.Abs(motion.Point(count / 2).y) < 0.001f
            && motion.Point(0).x == 500, "Energy tether: teleport resets the shape");
        motion.Step(a, new Vector3(81, 0, 0), 0.016f);
        check(!motion.Initialized && !TelekinesisTetherMotion.Valid(a, new Vector3(float.NaN, 0, 0)),
            "Energy tether: invalid or distant endpoints hide and reset");
    }

    internal static void Run(Action<bool, string> check)
    {
        CheckTether(check);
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
