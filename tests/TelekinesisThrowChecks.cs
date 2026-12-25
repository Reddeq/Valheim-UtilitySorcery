using System;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Input;
using UnityEngine;

internal static class TelekinesisThrowChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(TelekinesisThrowMath.NeedsSweep(true, false), "Ordinary dropped wood must sweep its travelled path");
        check(TelekinesisThrowMath.NeedsSweep(true, true), "Large resource drop cannot bypass creature hit detection");
        check(TelekinesisThrowMath.NeedsSweep(false, false) && !TelekinesisThrowMath.NeedsSweep(false, true),
            "Small bodies retain sweep while logs and transports retain repeated physical contacts");
        check(Near(TelekinesisThrowMath.SweepRadius(new Vector3(0.2f, 1, 0.3f)), 0.2f),
            "Tall wood sweep follows its thickness instead of its full bounding sphere");
        check(Near(TelekinesisThrowMath.SweepRadius(new Vector3(0.01f, 1, 0.3f)), 0.03f),
            "Thin dropped weapons retain a nonzero sweep radius");
        check(Near(TelekinesisThrowMath.SweepRadius(new Vector3(float.NaN, 1, 1)), 0.03f),
            "Invalid collider dimensions cannot produce an invalid physics query");
        var direction = new Vector3(1, 0, 0);
        var gain = TelekinesisThrowMath.ImpulseVelocity(Vector3.zero, direction, 18, 30);
        check(gain.x == 18 && gain.y == 0 && gain.z == 0, "Throw impulse follows aim without lateral stabilization");
        gain = TelekinesisThrowMath.ImpulseVelocity(new Vector3(29, 0, 0), direction, 18, 30);
        check(gain.x == 1, "Throw preserves inherited velocity and caps additional speed");
        gain = TelekinesisThrowMath.ImpulseVelocity(new Vector3(0, 24, 0), direction, 100, 30);
        check(gain.x == 18, "Throw cap includes existing transverse speed");
        gain = TelekinesisThrowMath.ImpulseVelocity(new Vector3(-20, 0, 0), direction, 18, 30);
        check(gain.x == 18, "Throw first counters opposing momentum without resetting it");
        check(TelekinesisThrowMath.ImpulseVelocity(new Vector3(35, 0, 0), direction, 18, 30).sqrMagnitude == 0,
            "Externally overspeed body cannot be accelerated farther beyond cap");
        check(TelekinesisThrowMath.ImpulseVelocity(Vector3.zero, Vector3.zero, 18, 30).sqrMagnitude == 0
            && TelekinesisThrowMath.ImpulseVelocity(new Vector3(float.NaN, 0, 0), direction, 18, 30).sqrMagnitude == 0
            && TelekinesisThrowMath.ImpulseVelocity(Vector3.zero, direction, float.PositiveInfinity, 30).sqrMagnitude == 0,
            "Invalid launch vectors and power are rejected");
        var heavy = 18 * TelekinesisBalance.MassResponse(1000, 20, 0.65f);
        check(heavy > 0 && heavy < 18, "Throw has no heavy mass cutoff but heavy objects gain less velocity");
        check(30 * TelekinesisBalance.MassResponse(1000, 20, 0.65f) > heavy,
            "Throw skill scaling improves heavy launches independently of holding");

        check(Near(Damage(4, 10), 30), "Impact damage combines square-root mass and squared contact speed");
        check(Near(Damage(16, 10) / Damage(4, 10), 2), "Fourfold mass only doubles damage");
        check(Near(Damage(4, 10) / Damage(4, 5), 4), "Doubling contact speed quadruples uncapped damage");
        check(Damage(1000000, 100) == 250 && Damage(float.MaxValue, float.MaxValue) == 250,
            "Very large finite mass and velocity cannot exceed impact cap");
        check(Damage(4, 1.99f) == 0 && Damage(0, 10) == 0 && Damage(float.NaN, 10) == 0
            && Damage(4, float.PositiveInfinity) == 0, "Low-speed and invalid impacts do no damage");
        check(Damage(4, 2) > 0, "Minimum contact speed is inclusive");
        check(TelekinesisThrowMath.Damage(4, 10, 0, 0.5f, 2, 250) == 0,
            "Zero configured multiplier disables bonus damage");
        check(Loss(20, 60) == 10 && Loss(20, 120) == 10, "Stack loss saturates at half a stack");
        check(Loss(20, 20) == 4, "Stack loss uses configured pre-resistance impact strength");
        check(Loss(1, 1) == 1 && Loss(2, 1) == 1, "Any positive hit consumes at least one ordinary item");
        check(Loss(20, 0) == 0 && Loss(20, -1) == 0 && Loss(0, 30) == 0 && Loss(20, float.NaN) == 0,
            "Unconfirmed/invalid damage and empty stacks cannot consume items");
        check(TelekinesisThrowMath.StackLoss(20, 1, 0.05f, 0.05f, 60) == 1,
            "Five percent of twenty does not round up to two from float promotion");
        check(TelekinesisThrowMath.StackLoss(int.MaxValue, 60, 1, 1, 60) == int.MaxValue,
            "Stack consumption cannot overflow at maximum integer size");
        check(TelekinesisThrowMath.StackLoss(20, 30, 0.5f, 0.05f, 60) == 10,
            "Reversed configured stack endpoints resolve conservatively");
        check(Near(Wear(200, 60), 20) && Near(Wear(200, 210), 50) && Near(Wear(200, 1000), 50),
            "Equipment wear uses maximum durability and caps at twenty-five percent");
        check(Wear(200, 0) == 0 && Wear(200, float.NaN) == 0, "No durability loss without confirmed positive damage");
        check(TelekinesisThrowMath.DurabilityLoss(200, 60, 4, 25, 0.1f, 0) == 0
            && TelekinesisThrowMath.DurabilityLoss(200, 1000, 4, 25, 0.1f, 10) == 200,
            "Wear multiplier can disable wear and never removes more than maximum durability");

        var contacts = new TelekinesisContactLedger();
        check(contacts.Enter(10, 1001, 0, 0.25f), "First large-projectile contact is eligible");
        check(!contacts.Enter(10, 1001, 0, 0.25f) && !contacts.Enter(10, 1002, 0, 0.25f),
            "Compound projectile and compound target cannot multiply damage");
        check(contacts.Enter(20, 2001, 0, 0.25f), "Large projectile may strike a different target simultaneously");
        contacts.Exit(1001, 0.1f);
        contacts.Exit(1002, 0.1f);
        check(!contacts.Enter(10, 1003, 1, 0.25f), "One remaining compound contact still prevents a repeated hit");
        contacts.Exit(1001, 1.1f);
        contacts.Exit(1003, 1.1f);
        contacts.Exit(1003, 1.2f);
        check(!contacts.Enter(10, 1001, 1.2f, 0.25f), "Brief contact jitter does not count as a fresh impact");
        contacts.Exit(1001, 1.3f);
        check(contacts.Enter(10, 1001, 1.6f, 0.25f), "All contacts separated long enough permits a new large impact");

        var shared = new InteractionPressLatch();
        check(shared.Consume(true, true, true, true, true, 1, out var first) && first
            && shared.Consume(true, true, true, true, true, 1, out var repeated) && !repeated,
            "Keyboard fallback and native read in either order share one throw");
        check(!shared.Consume(true, false, true, false, false, 2, out _)
            && shared.Consume(true, true, true, true, true, 3, out var next) && next,
            "Polling observes release even if vanilla skips interaction; next press throws");
        var press = new InteractionPressLatch();
        check(!press.Consume(true, false, true, true, true, 1, out var invoke) && !invoke,
            "Vanilla interaction passes through with no active ability session");
        check(press.Consume(true, true, true, true, true, 2, out invoke) && invoke,
            "Active session consumes interaction and invokes once");
        check(press.Consume(true, false, true, true, true, 2, out invoke) && !invoke,
            "Second input read after successful throw cannot invoke twice or interact");
        check(press.Consume(true, false, false, true, true, 3, out invoke) && !invoke,
            "Holding interaction after launch cannot pick up or open a container");
        check(!press.Consume(false, false, false, true, true, 4, out invoke) && !invoke,
            "GUI input is not consumed by the gameplay latch");
        check(press.Consume(true, false, false, true, true, 5, out invoke) && !invoke,
            "Closing GUI during the same press does not cause accidental interaction");
        check(!press.Consume(true, false, true, false, false, 6, out invoke) && !invoke
            && !press.Consume(true, false, true, true, true, 7, out invoke) && !invoke,
            "Key-up restores normal interaction for the next press");
        check(press.Consume(true, true, true, true, true, 8, out invoke) && invoke
            && press.Consume(true, true, false, true, true, 9, out invoke) && !invoke,
            "Failed launch also requires a fresh press before retrying");
        press.Consume(true, true, true, false, false, 10, out invoke);
        check(press.Consume(true, true, true, true, true, 11, out invoke) && invoke,
            "Release and re-press retries a failed launch");
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < 0.0001f;
    private static float Damage(float mass, float speed) => TelekinesisThrowMath.Damage(mass, speed, 0.15f, 0.5f, 2, 250);
    private static int Loss(int count, float damage) => TelekinesisThrowMath.StackLoss(count, damage, 0.05f, 0.5f, 60);
    private static float Wear(float maximum, float damage) => TelekinesisThrowMath.DurabilityLoss(maximum, damage, 4, 25, 0.1f, 1);
}
