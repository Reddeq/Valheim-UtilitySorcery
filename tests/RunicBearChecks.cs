using System;
using System.IO;
using ReddeqsUtilitySorcery.Creatures;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

internal static class RunicBearChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var a = new ZDOID(1, 1); var b = new ZDOID(2, 1);
        var ring = new StoneRingState { Id = 123, Owner = 9, Revision = 2, Phase = 1, Target = a, Center = new Vector3(10, 2, 3),
            Speed = 12, Damage = 35, CastTime = 1, Lifetime = 3, Began = 99, Launch = 101,
            Starts = new[] { new Vector3(10, 3, 6), new Vector3(13, 3, 3) }, Ends = new Vector3[2] };
        check(!ring.TryDamagePlayer(a, 100), "ring cannot damage while waiting for a telegraph acknowledgement");
        check(ring.Acknowledge(a, 100) && !ring.Acknowledge(a, 100.5), "repeated acknowledgement cannot postpone or replay a player's warning window");
        ring.Phase = 2;
        check(!ring.TryDamagePlayer(a, 100.99), "ring cannot hit before the scheduled launch and full warning");
        check(ring.TryDamagePlayer(a, 101) && !ring.TryDamagePlayer(a, 101.01), "six colliders/stones produce only one native damage request per player and cast");
        check(!ring.TryDamagePlayer(b, 101), "a player who has not received the telegraph cannot take unavoidable damage");
        check(ring.Acknowledge(b, 101) && !ring.TryDamagePlayer(b, 101.99) && ring.TryDamagePlayer(b, 102), "late observer gets a full warning and a separate per-player damage budget");
        var c = new ZDOID(3, 1); ring.Acknowledge(c, 100);
        check(!ring.TryDamagePlayer(c, 104.01), "expired projectile cannot damage after its maximum lifetime");
        ring.Phase = 0;
        check(!ring.TryDamagePlayer(c, 102) && !ring.Acknowledge(c, 102), "cancelled ring cannot be revived by a late acknowledgement or collision");
        ring.Phase = 2;
        var decoded = StoneRingState.Decode(new ZPackage(ring.Encode().GetArray()));
        check(decoded.Id == ring.Id && decoded.Owner == 9 && decoded.Revision == 2 && decoded.Target == a
            && decoded.Center == ring.Center && decoded.Starts.Length == 2 && decoded.Speed == 12 && decoded.Damage == 35 && decoded.Launch == 101,
            "real ZPackage roundtrip retains authoritative timeline, target and geometry");
        check(decoded.HitPlayers.Count == 0 && decoded.ReadyPlayers.Count == 0, "damage/ack ledgers are never trusted or replayed from serialized state");
        foreach (var length in new[] { 0, 1, 10, 60 })
        {
            var failed = false;
            try { StoneRingState.Decode(new ZPackage(new byte[length])); }
            catch (Exception e) when (e is EndOfStreamException || e is InvalidDataException) { failed = true; }
            check(failed, "truncated stone state fails safely: " + length);
        }
        var original = ring.Center; ring.Center = new Vector3(float.NaN, 0, 0);
        var rejected = false;
        try { StoneRingState.Decode(new ZPackage(ring.Encode().GetArray())); } catch (InvalidDataException) { rejected = true; }
        check(rejected, "non-finite center cannot create runaway projectiles"); ring.Center = original;
        ring.Stopped = 4; rejected = false;
        try { StoneRingState.Decode(new ZPackage(ring.Encode().GetArray())); } catch (InvalidDataException) { rejected = true; }
        check(rejected, "stop mask cannot address stones outside the bounded volley"); ring.Stopped = 0;
        check(StoneRingRules.Position(new Vector3(6, 0, 0), Vector3.zero, -1, 12) == new Vector3(6, 0, 0), "stone remains at spawn position before launch");
        check(StoneRingRules.Position(new Vector3(6, 0, 0), Vector3.zero, 0.25, 12) == new Vector3(3, 0, 0), "stone follows a straight constant-speed path to the fixed center");
        check(StoneRingRules.Position(new Vector3(6, 0, 0), Vector3.zero, 100, 12) == Vector3.zero, "stone never overshoots the fixed center");
        for (var i = 0; i < 6; i++)
        {
            var v = StoneRingRules.Candidate(Vector3.zero, i, 6, 3, 15);
            check(Math.Abs(new Vector2(v.x, v.z).magnitude - 3) < 0.001f && Math.Abs(v.y - 0.7f) < 0.001f,
                "ring candidate keeps its radius and overhead offset: " + i);
        }
        var progression = new PlayerSorceryData { version = 3, TranceUnlocked = true };
        SorceryProgression.AddSlot(progression);
        check(SorceryProgression.Learn(progression, "telekinesis") && progression.slots.Count == 1
            && SorceryProgression.FindAbility(progression, "shift") == null, "Telekinesis learning has no Shift prerequisite and creates no extra slot");
        var copy = SorceryDataCodec.Copy(progression);
        check(SorceryProgression.FindAbility(copy, "telekinesis") != null, "existing Telekinesis unlock survives save roundtrip");
        var slam = new StoneRingState { Phase = 1, CastTime = 1, Lifetime = 3 };
        slam.Acknowledge(a, 100);
        check(!slam.TryDamagePlayer(a, 102), "receiving the telegraph alone does not release stones before the slam event");
        check(slam.LaunchAfterImpact(102, 101) && slam.Phase == 2 && slam.Launch == 102,
            "a later native ground impact releases stones at the impact timestamp");
        check(slam.TryDamagePlayer(a, 102) && !slam.TryDamagePlayer(a, 102), "slam-coupled volley keeps the one-hit-per-player budget");
        check(!slam.LaunchAfterImpact(103, 101) && slam.Launch == 102, "a repeated animation event cannot launch the volley again");
        var early = new StoneRingState { Phase = 1, CastTime = 1, Lifetime = 3 };
        early.Acknowledge(a, 100);
        check(early.LaunchAfterImpact(100.5, 101) && early.Launch == 101 && !early.TryDamagePlayer(a, 100.9),
            "an early slam event preserves the full configured warning before stone damage");
        var cancelled = new StoneRingState { Phase = 0 };
        check(!cancelled.LaunchAfterImpact(102, 101) && cancelled.Phase == 0, "death/cancellation cannot be undone by a late slam event");
    }
}
