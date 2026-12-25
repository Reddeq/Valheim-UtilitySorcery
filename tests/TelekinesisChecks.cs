using System;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

internal static class TelekinesisChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(AbilityIds.Telekinesis == "telekinesis", "Telekinesis uses the canonical lowercase ability ID");
        check(!TelekinesisBalance.Finite(float.NaN) && !TelekinesisBalance.Finite(float.PositiveInfinity)
            && !TelekinesisBalance.Finite(float.NegativeInfinity), "Telekinesis rejects non-finite values");
        check(TelekinesisBalance.HoldDistance(10, 1, 1, 2, 15) == 9
            && TelekinesisBalance.HoldDistance(10, -1, 1, 2, 15) == 11, "Telekinesis wheel up approaches and down recedes");
        check(TelekinesisBalance.HoldDistance(3, 10, 1, 2, 15) == 2
            && TelekinesisBalance.HoldDistance(14, -10, 1, 2, 15) == 15, "Telekinesis wheel clamps both ends");
        check(TelekinesisBalance.HoldDistance(30, 0, 1, 20, 10) == 10, "Reduced range takes precedence over configured minimum");
        float Height(float angle, float gain = 3, float threshold = 20) =>
            TelekinesisBalance.RelativeHoldHeight(-1.25f, 5f, angle, gain, threshold);
        check(Height(0) == -1.25f, "Relative hold keeps the captured height at the initial pitch");
        check(Math.Abs(Height(10) - (-1.25f + 10f * Math.Sin(Math.PI / 18))) < 0.0001f,
            "Relative hold reaches double sensitivity at ten degrees");
        check(Math.Abs(Height(20) - (-1.25f + 15f * Math.Sin(Math.PI / 9))) < 0.0001f,
            "Relative hold reaches triple sensitivity at twenty degrees");
        check(Math.Abs(Height(20) + Height(-20) + 2.5f) < 0.0001f,
            "Relative hold raises and lowers symmetrically");
        check(Height(1) > Height(0) && Height(10) > Height(1) && Height(20) > Height(10)
            && Height(60) > Height(20) && Height(90) == Height(150),
            "Relative hold is monotonic and saturates at vertical");
        check(Math.Abs(Height(20, 1) - (-1.25f + 5f * Math.Sin(Math.PI / 9))) < 0.0001f
            && Math.Abs(Height(10, 3, 10) - (-1.25f + 15f * Math.Sin(Math.PI / 18))) < 0.0001f,
            "Relative hold honors configurable gain and threshold");
        check(TelekinesisBalance.HoldExperience(0.5, 0.1f, 3) == 0.05f
            && TelekinesisBalance.HoldExperience(100000, 0.1f, 3) == 3, "Hold XP preserves fractions and caps a long session");
        check(TelekinesisBalance.TransportMass(140, 400, 0.1f, 1, 0, 1) == 500,
            "Cart cargo replaces the existing native cargo contribution instead of double counting");
        check(TelekinesisBalance.TransportMass(500, 400, 0, 1, 150, 2) == 1200,
            "Ship mass combines hull, full cargo and scaled passengers");

        var light = Acceleration(new Vector3(4, 0, 0), Vector3.zero, 20, 0.02f).x;
        var heavy = Acceleration(new Vector3(4, 0, 0), Vector3.zero, 1000, 0.02f).x;
        check(heavy > 0 && heavy < light, "Heavy bodies accelerate more slowly without a mass cutoff");
        check(Acceleration(new Vector3(1000, 1000, 1000), Vector3.zero, 1, 0.02f).magnitude <= 25.001f,
            "Acceleration limit applies to total vector magnitude");
        check(Acceleration(new Vector3(100, 0, 0), new Vector3(30, 0, 0), 20, 0.02f).x < 0,
            "Excess collision speed receives braking rather than additional acceleration");
        check(Acceleration(new Vector3(1, 0, 0), Vector3.zero, 1e20f, 0.02f).x > 0,
            "Very large finite mass retains a nonzero response");

        foreach (var dt in new[] { 0.01f, 0.02f, 0.04f })
        {
            var position = Vector3.zero;
            var velocity = Vector3.zero;
            var destination = new Vector3(10, 2, -3);
            var maxSpeed = 0f;
            for (var i = 0; i < (int)(20 / dt); i++)
            {
                velocity += Acceleration(destination - position, velocity, 50, dt) * dt;
                position += velocity * dt;
                maxSpeed = Math.Max(maxSpeed, velocity.magnitude);
            }
            check((position - destination).magnitude < 0.01f && velocity.magnitude < 0.01f
                && maxSpeed <= 10.001f, "PD converges without runaway speed at fixed dt=" + dt);
        }

        var data = new PlayerSorceryData { version = 2 };
        SorceryProgression.Initiate(data);
        SorceryProgression.Learn(data, AbilityIds.Shift);
        SorceryProgression.Assign(data, 1, AbilityIds.Shift);
        var savedShift = SorceryDataCodec.Serialize(data);
        check(SorceryProgression.FindAbility(data, AbilityIds.Telekinesis) == null, "Existing characters do not automatically learn Telekinesis");
        check(SorceryProgression.Learn(data, AbilityIds.Telekinesis)
            && !SorceryProgression.Learn(data, AbilityIds.Telekinesis), "Explicit Telekinesis learning is idempotent");
        check(SorceryProgression.Selected(data) == AbilityIds.Shift, "Learning Telekinesis preserves the assigned Shift slot");
        SorceryProgression.Assign(data, 1, AbilityIds.Telekinesis);
        var loaded = SorceryDataCodec.Deserialize(SorceryDataCodec.Serialize(data), out _);
        check(SorceryProgression.Selected(loaded) == AbilityIds.Telekinesis
            && SorceryProgression.FindAbility(loaded, AbilityIds.Shift) != null, "Telekinesis learning and assignment survive actual codec round trip");
        loaded = SorceryDataCodec.Deserialize(savedShift, out _);
        check(SorceryProgression.Selected(loaded) == AbilityIds.Shift, "Pre-Telekinesis save still loads unchanged");
    }

    private static Vector3 Acceleration(Vector3 error, Vector3 velocity, float mass, float dt) =>
        TelekinesisPhysicsMath.Acceleration(error, velocity, mass, 20, 0.65f, 12, 7, 10, 25, dt);
}
