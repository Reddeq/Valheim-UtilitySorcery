using System;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;

internal static class TelekinesisNetworkChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var positions = new[] { Vector3.zero, new Vector3(1, .5f, 0), new Vector3(-1, 0, 0) };
        var rotations = new[] { Quaternion.identity, Quaternion.identity, Quaternion.identity };
        var frame = new LivingRagdollFrame(1, new Vector3(10, 2, -3), positions, rotations);
        check(frame.Valid(), "Living ragdoll valid bounded pose");
        var packet = new ZPackage();
        frame.Write(packet); packet.SetPos(0);
        var decoded = LivingRagdollFrame.Read(packet);
        check(decoded != null && decoded.Sequence == 1 && decoded.Positions.Length == 3
            && Near(decoded.Root.x, 10) && Near(decoded.Positions[1].y, .5f)
            && Near(decoded.Rotations[2].w, 1), "Living ragdoll pose packet round trip");
        var incompleteHeader = new ZPackage();
        incompleteHeader.Write(1); incompleteHeader.SetPos(0);
        check(LivingRagdollFrame.Read(incompleteHeader) == null, "Living ragdoll rejects truncated fixed header without throwing");
        var oversized = new ZPackage();
        oversized.Write(1); oversized.Write(Vector3.zero); oversized.Write(LivingRagdollRules.MaxLimbs + 1); oversized.SetPos(0);
        check(LivingRagdollFrame.Read(oversized) == null, "Living ragdoll refuses oversized pose before allocation");
        var truncated = new ZPackage();
        truncated.Write(1); truncated.Write(Vector3.zero); truncated.Write(3); truncated.SetPos(0);
        check(LivingRagdollFrame.Read(truncated) == null, "Living ragdoll rejects truncated payload");
        positions[0] = new Vector3(10, 0, 0);
        check(!frame.Valid() && frame.Valid(12) && !frame.Valid(100), "Living ragdoll rejects out-of-profile limb offset, supports bounded large rigs");
        var softFrame = new LivingRagdollFrame(1, Vector3.zero, new[] { Vector3.zero },
            new[] { Quaternion.identity }, .2f);
        check(!softFrame.Valid() && softFrame.Valid(6f,true),
            "Single-body frames require explicit profile permission");
        var softPacket = new ZPackage(); softFrame.Write(softPacket); softPacket.SetPos(0);
        var softDecoded = LivingRagdollFrame.Read(softPacket,6f,true);
        check(softDecoded != null && Math.Abs(softDecoded.Squash-.2f)<.001f,
            "Soft body pose round trip includes visual squash");
        check(!new LivingRagdollFrame(1, Vector3.zero, new[] { Vector3.zero },
            new[] { Quaternion.identity }, .9f).Valid(6f,true), "Excessive squash rejected");
        check(LivingRagdollRules.MaxProfileOffset==42f && LivingRagdollRules.MaxStandardProfileOffset==18f
            && LivingRagdollRules.ProfileOffset(30.55f,true)>36f
            && LivingRagdollRules.ProfileOffset(30.55f,false)==18f,
            "Wire envelope allows long axial rigs while actual profiles retain their own limits");
        positions[0] = Vector3.zero; rotations[0] = new Quaternion(float.NaN, 0, 0, 1);
        check(!frame.Valid(), "Living ragdoll rejects nonfinite rotation");
        var state = new TelekinesisNetworkState();
        check(state.Phase == TelekinesisPhase.Requesting && !state.Finished, "Network reservation starts without a physics grant");
        check(!state.AcceptImpact(1) && !state.Transition(TelekinesisPhase.Launched), "Unconfirmed capture cannot launch or deal damage");
        check(state.Transition(TelekinesisPhase.Held), "Prepared owner transfer grants holding");
        check(!state.Transition(TelekinesisPhase.Held) && !state.Transition(TelekinesisPhase.Requesting), "Duplicate grant and late request cannot restart holding");
        check(!state.AcceptImpact(1), "Ordinary holding cannot produce projectile damage");
        check(state.Transition(TelekinesisPhase.Launching), "Launch authorization occurs once");
        check(!state.Transition(TelekinesisPhase.Launching) && !state.AcceptImpact(1), "Duplicate launch cannot authorize a second throw or premature impact");
        check(state.Transition(TelekinesisPhase.Launched), "Actual owner confirms projectile launch");
        check(state.AcceptImpact(1) && !state.AcceptImpact(1), "Repeated collision message applies at most once");
        check(state.AcceptImpact(3) && !state.AcceptImpact(2), "Out-of-order impact cannot replay an older collision");
        check(!state.AcceptImpact(0) && !state.AcceptImpact(-1) && !state.AcceptImpact(int.MaxValue), "Invalid or unbounded collision numbers rejected");
        check(state.AcceptImpact(256) && !state.AcceptImpact(257), "Projectile impact count has a finite limit");
        check(state.Transition(TelekinesisPhase.Settling) && !state.AcceptImpact(256), "Item settlement cannot authorize another impact");
        check(state.Transition(TelekinesisPhase.Released) && state.Finished, "Receipt releases the session");
        foreach (TelekinesisPhase phase in Enum.GetValues(typeof(TelekinesisPhase)))
            check(!state.Transition(phase), "Released session cannot be resurrected as " + phase);

        for (var stop = 0; stop <= (int)TelekinesisPhase.Settling; stop++)
        {
            var cancelled = new TelekinesisNetworkState();
            for (var phase = 1; phase <= stop; phase++) cancelled.Transition((TelekinesisPhase)phase);
            check(cancelled.Transition(TelekinesisPhase.Released) && !cancelled.AcceptImpact(1),
                "Disconnect/cancel safely ends " + (TelekinesisPhase)stop);
        }
        var order = new TelekinesisRequestOrder();
        check(!order.Accept(10, 0) && !order.Accept(10, -10), "Acquire requires a positive request sequence");
        check(order.Accept(10, 1) && !order.Accept(10, 1), "Duplicate acquire cannot allocate another reservation");
        check(order.Accept(20, 1), "Request sequence is independent for each peer");
        check(order.Accept(10, 5) && !order.Accept(10, 4) && !order.Accept(10, 1), "Delayed request cannot restore a finished reservation");

        var book = new TelekinesisReservationBook();
        check(book.Reserve(10, "object-a", "session-a"), "First player reserves free object");
        check(!book.Reserve(20, "object-a", "session-b"), "Second player cannot capture the same object");
        check(!book.Reserve(10, "object-b", "session-b"), "One player cannot reserve two objects simultaneously");
        check(book.Reserve(20, "object-b", "session-b"), "Independent players can hold different objects");
        book.Release(10, "object-a", "old-session");
        check(!book.Reserve(30, "object-a", "session-c"), "Late release from a different session cannot unlock an object");
        book.Release(10, "object-a", "session-a");
        check(book.Reserve(30, "object-a", "session-c") && book.Reserve(10, "object-c", "session-d"),
            "Completion frees both object and original player for reuse");
        book.Release(10, "object-a", "session-a");
        check(!book.Reserve(40, "object-a", "session-e") && !book.Reserve(10, "object-d", "session-e"),
            "Repeated old release cannot affect new reservations");
        check(!book.Reserve(40, "", "session-e") && !book.Reserve(40, "object-d", null), "Empty reservation identities rejected");

        check(!TelekinesisNetworkState.TransferReady(10, 20, 101, 100), "Fresh item data without ownership cannot grant physics");
        check(!TelekinesisNetworkState.TransferReady(20, 20, 99, 100), "New owner with stale item data must wait for native replication");
        check(TelekinesisNetworkState.TransferReady(20, 20, 100, 100), "Exact acknowledged native revision completes transfer");
        check(TelekinesisNetworkState.TransferReady(20, 20, 101, 100), "Newer native revision can complete transfer");
        check(!TelekinesisNetworkState.Expired(18, 10, 8) && TelekinesisNetworkState.Expired(18.001, 10, 8), "Lease timeout has a stable exact boundary");
        check(!TelekinesisNetworkState.Expired(100, 99, 8), "Fresh heartbeat extends a lease");
        check(!TelekinesisNetworkState.ValidScalar(float.NaN, 0, 100)
            && !TelekinesisNetworkState.ValidScalar(float.PositiveInfinity, 0, 100)
            && !TelekinesisNetworkState.ValidScalar(float.NegativeInfinity, 0, 100), "Nonfinite RPC values rejected");
        check(TelekinesisNetworkState.ValidScalar(0, 0, 100) && TelekinesisNetworkState.ValidScalar(100, 0, 100)
            && !TelekinesisNetworkState.ValidScalar(-1, 0, 100) && !TelekinesisNetworkState.ValidScalar(101, 0, 100), "Skill RPC values use inclusive native limits");
        check(!TelekinesisNetworkState.ValidScalar(9, 10, 20), "Accumulated resource/time reports cannot move backwards");

        var from = new Vector3(-10, 3, 0); var to = new Vector3(10, 7, 0);
        var closest = TelekinesisPhysicsMath.ClosestXZ(from, to, Vector3.zero);
        check(Near(closest.x, 0) && Near(closest.y, 5), "Ward crossing detected even when both endpoints are outside");
        closest = TelekinesisPhysicsMath.ClosestXZ(from, to, new Vector3(0, 999, 4));
        check(Near(closest.x, 0) && Near(closest.z, 0), "Ward path uses horizontal distance independently of altitude");
        check(Near(TelekinesisPhysicsMath.ClosestXZ(from, to, new Vector3(-20, 0, 0)).x, -10)
            && Near(TelekinesisPhysicsMath.ClosestXZ(from, to, new Vector3(20, 0, 0)).x, 10), "Ward check clamps to actual travelled segment");
        check(Near(TelekinesisPhysicsMath.ClosestXZ(from, from, Vector3.zero).x, -10), "Stationary capture still checks current ward location");
        check(Near(TelekinesisPhysicsMath.ClosestXZ(from, from + Vector3.up * 10, Vector3.zero).x, -10), "Vertical travel cannot escape horizontal ward coverage");
    }

    private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < 0.0001f;
}
