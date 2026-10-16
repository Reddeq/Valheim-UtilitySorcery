using System;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

internal static class TelekinesisChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(TelekinesisIds.Ability == "Telekinesis", "Telekinesis retains the requested case-sensitive ID");
        check(TelekinesisBalance.AtSkill(0, 15, 30) == 15 && TelekinesisBalance.AtSkill(100, 15, 30) == 30
            && TelekinesisBalance.AtSkill(50, 15, 30) == 22.5f, "Telekinesis range endpoints and midpoint");
        check(TelekinesisBalance.AtSkill(0, 5, 1) == 5 && TelekinesisBalance.AtSkill(100, 5, 1) == 1
            && TelekinesisBalance.AtSkill(50, 5, 1) == 3, "Telekinesis Eitr endpoints and midpoint");
        check(TelekinesisBalance.AtSkill(-10, 15, 30) == 15 && TelekinesisBalance.AtSkill(120, 15, 30) == 30
            && TelekinesisBalance.AtSkill(float.NaN, 15, 30) == 15, "Telekinesis clamps invalid skill values");
        check(!TelekinesisBalance.Finite(float.NaN) && !TelekinesisBalance.Finite(float.PositiveInfinity)
            && !TelekinesisBalance.Finite(float.NegativeInfinity), "Telekinesis rejects non-finite values");
        check(TelekinesisBalance.HoldDistance(10, 1, 1, 2, 15) == 9
            && TelekinesisBalance.HoldDistance(10, -1, 1, 2, 15) == 11, "Telekinesis wheel up approaches and down recedes");
        check(TelekinesisBalance.HoldDistance(3, 10, 1, 2, 15) == 2
            && TelekinesisBalance.HoldDistance(14, -10, 1, 2, 15) == 15, "Telekinesis wheel clamps both ends");
        check(TelekinesisBalance.HoldDistance(30, 0, 1, 20, 10) == 10, "Reduced range takes precedence over configured minimum");
        check(TelekinesisBalance.HoldExperience(0.5, 0.1f, 3) == 0.05f
            && TelekinesisBalance.HoldExperience(100000, 0.1f, 3) == 3, "Hold XP preserves fractions and caps a long session");
        check(TelekinesisBalance.TransportMass(140, 400, 0.1f, 1, 0, 1) == 500,
            "Cart cargo replaces the existing native cargo contribution instead of double counting");
        check(TelekinesisBalance.TransportMass(500, 400, 0, 1, 150, 2) == 1200,
            "Ship mass combines hull, full cargo and scaled passengers");

        var light = Acceleration(new Vector3(4, 0, 0), Vector3.zero, 20, 1, 0.02f).x;
        var heavy = Acceleration(new Vector3(4, 0, 0), Vector3.zero, 1000, 1, 0.02f).x;
        var skilled = Acceleration(new Vector3(4, 0, 0), Vector3.zero, 1000, 2, 0.02f).x;
        check(heavy > 0 && heavy < light, "Heavy bodies accelerate more slowly without a mass cutoff");
        check(skilled / heavy > 1.9f && skilled / heavy <= 2f, "Skill 100 approximately doubles heavy-object control");
        check(Acceleration(Vector3.zero, new Vector3(10, 0, 0), 1000, 2, 0.02f).x
            < Acceleration(Vector3.zero, new Vector3(10, 0, 0), 1000, 1, 0.02f).x,
            "Skill also strengthens heavy-object braking");
        check(Acceleration(new Vector3(1000, 1000, 1000), Vector3.zero, 1, 2, 0.02f).magnitude <= 25.001f,
            "Acceleration limit applies to total vector magnitude");
        check(Acceleration(new Vector3(100, 0, 0), new Vector3(30, 0, 0), 20, 1, 0.02f).x < 0,
            "Excess collision speed receives braking rather than additional acceleration");
        check(Acceleration(new Vector3(1, 0, 0), Vector3.zero, 1e20f, 1, 0.02f).x > 0,
            "Very large finite mass retains a nonzero response");

        foreach (var dt in new[] { 0.01f, 0.02f, 0.04f })
        {
            var position = Vector3.zero;
            var velocity = Vector3.zero;
            var destination = new Vector3(10, 2, -3);
            var maxSpeed = 0f;
            for (var i = 0; i < (int)(20 / dt); i++)
            {
                velocity += Acceleration(destination - position, velocity, 50, 1, dt) * dt;
                position += velocity * dt;
                maxSpeed = Math.Max(maxSpeed, velocity.magnitude);
            }
            check((position - destination).magnitude < 0.01f && velocity.magnitude < 0.01f
                && maxSpeed <= 10.001f, "PD converges without runaway speed at fixed dt=" + dt);
        }

        var data = new PlayerSorceryData { version = 2 };
        SorceryProgression.Initiate(data);
        SorceryProgression.Learn(data, ModConstants.BlinkId);
        SorceryProgression.Assign(data, 1, ModConstants.BlinkId);
        var savedBlink = SorceryDataCodec.Serialize(data);
        check(SorceryProgression.FindAbility(data, TelekinesisIds.Ability) == null, "Existing characters do not automatically learn Telekinesis");
        check(SorceryProgression.Learn(data, TelekinesisIds.Ability)
            && !SorceryProgression.Learn(data, TelekinesisIds.Ability), "Explicit Telekinesis learning is idempotent");
        check(SorceryProgression.Selected(data) == ModConstants.BlinkId, "Learning Telekinesis preserves the assigned Blink slot");
        SorceryProgression.Assign(data, 1, TelekinesisIds.Ability);
        var loaded = SorceryDataCodec.Deserialize(SorceryDataCodec.Serialize(data), out _);
        check(SorceryProgression.Selected(loaded) == TelekinesisIds.Ability
            && SorceryProgression.FindAbility(loaded, ModConstants.BlinkId) != null, "Telekinesis learning and assignment survive actual codec round trip");
        loaded = SorceryDataCodec.Deserialize(savedBlink, out _);
        check(SorceryProgression.Selected(loaded) == ModConstants.BlinkId, "Pre-Telekinesis save still loads unchanged");
    }

    private static Vector3 Acceleration(Vector3 error, Vector3 velocity, float mass, float skill, float dt) =>
        TelekinesisPhysicsMath.Acceleration(error, velocity, mass, skill, 20, 0.65f, 12, 7, 10, 25, dt);
}
