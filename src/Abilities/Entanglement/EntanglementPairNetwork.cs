using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // A request contains two native IDs and their observed revisions, never
    // item data or a proposed result. A reply is cosmetic/accounting only.
    internal sealed class EntanglementPairNetwork : MonoBehaviour
    {
        private sealed class Pending
        {
            internal Guid Id;
            internal long Server;
            internal float Deadline;
            internal Action<EntanglementWorldResult> Completed;
        }
        private sealed class Receipt
        {
            internal Guid Id;
            internal EntanglementWorldResult Result;
            internal float At;
        }
        private static EntanglementPairNetwork current;
        private ZRoutedRpc router;
        private readonly Dictionary<long, Receipt> receipts = new Dictionary<long, Receipt>();
        private readonly List<long> stale = new List<long>();
        private Pending pending;
        private ManualLogSource log;
        private Func<bool> enabled;
        private float pruneAt;
        private static long Server => !ZNet.instance ? 0 : ZNet.instance.IsServer()
            ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0;
        internal static bool Ready => current && current.isActiveAndEnabled && current.router != null
            && ZNet.instance && ZNetScene.instance && Server != 0;
        internal static bool Busy => current && current.pending != null;
        internal static bool ServerOwns(ZDO zdo) => Ready && zdo != null && zdo.GetOwner() == Server;
        internal void Initialize(ManualLogSource logger, Func<bool> debugEnabled)
        { current = this; log = logger; enabled = debugEnabled; }

        private void Update()
        {
            var next = ZNet.instance && ZNetScene.instance ? ZRoutedRpc.instance : null;
            if (router != next)
            {
                Finish(EntanglementWorldResult.Uncertain);
                receipts.Clear(); router = next;
                if (router != null)
                {
                    router.Register<ZPackage>(SorceryRpcIds.Entanglement.PairRequest, ReceiveRequest);
                    router.Register<ZPackage>(SorceryRpcIds.Entanglement.PairReply, ReceiveReply);
                }
            }
            if (pending != null && Time.realtimeSinceStartup > pending.Deadline)
                Finish(EntanglementWorldResult.Uncertain);
            if (Time.realtimeSinceStartup < pruneAt) return;
            pruneAt = Time.realtimeSinceStartup + 5f;
            stale.Clear();
            foreach (var pair in receipts)
                if (Time.realtimeSinceStartup - pair.Value.At > 120f
                    || !ZNet.instance || pair.Key != ZNet.GetUID() && ZNet.instance.GetPeer(pair.Key) == null)
                    stale.Add(pair.Key);
            foreach (var peer in stale) receipts.Remove(peer);
        }

        internal static bool Request(Player player, ZNetView a, ZNetView b, Action<EntanglementWorldResult> completed)
        {
            if (!Ready || Busy || current.enabled?.Invoke() != true || !PlayerAuthority.IsLocalOwner(player)
                || !a || !b || !a.IsValid() || !b.IsValid() || a == b
                || !ServerOwns(a.GetZDO()) || !ServerOwns(b.GetZDO())) return false;
            var id = Guid.NewGuid();
            var server = Server;
            var packet = new ZPackage();
            packet.Write(id.ToString("N")); packet.Write(a.GetZDO().m_uid); packet.Write((long)a.GetZDO().DataRevision);
            packet.Write(b.GetZDO().m_uid); packet.Write((long)b.GetZDO().DataRevision);
            current.pending = new Pending { Id = id, Server = server,
                Deadline = Time.realtimeSinceStartup + 8f, Completed = completed };
            try
            {
                if (ZNet.instance.IsServer()) { packet.SetPos(0); current.ReceiveRequest(ZNet.GetUID(), packet); }
                else current.router.InvokeRoutedRPC(server, SorceryRpcIds.Entanglement.PairRequest, packet);
            }
            catch (Exception error)
            {
                // A failed send can be ambiguous. Never retry automatically
                // or refund a request which might have committed.
                current.log.LogWarning("[Entanglement] Pair request uncertain: " + error);
                current.Finish(EntanglementWorldResult.Uncertain);
            }
            return true;
        }

        private void ReceiveRequest(long sender, ZPackage packet)
        {
            if (!Ready || !ZNet.instance.IsServer() || sender == 0 || packet.Size() > 256) return;
            Guid id;
            ZDOID a, b;
            long ar, br;
            try
            {
                if (!Guid.TryParseExact(packet.ReadString(), "N", out id) || id == Guid.Empty) return;
                a = packet.ReadZDOID(); ar = packet.ReadLong(); b = packet.ReadZDOID(); br = packet.ReadLong();
            }
            catch { return; }
            if (sender != ZNet.GetUID() && ZNet.instance.GetPeer(sender) == null) return;
            if (receipts.TryGetValue(sender, out var old))
            {
                if (old.Id == id) { Reply(sender, id, old.Result); return; }
                if (Time.realtimeSinceStartup - old.At < .5f) { Reply(sender, id, EntanglementWorldResult.Rejected); return; }
            }
            var result = EntanglementWorldResult.Rejected;
            try
            {
                if (enabled?.Invoke() == true)
                    result = EntanglementWorldPairing.Commit(sender, id, a, ar, b, br, log);
            }
            catch (Exception error)
            {
                log.LogError("[Entanglement] Server request uncertain: " + error);
                result = EntanglementWorldResult.Uncertain;
            }
            receipts[sender] = new Receipt { Id = id, Result = result, At = Time.realtimeSinceStartup };
            Reply(sender, id, result);
        }

        private void Reply(long peer, Guid id, EntanglementWorldResult result)
        {
            var packet = new ZPackage(); packet.Write(id.ToString("N")); packet.Write((int)result);
            if (peer == ZNet.GetUID()) { packet.SetPos(0); ReceiveReply(peer, packet); }
            else router.InvokeRoutedRPC(peer, SorceryRpcIds.Entanglement.PairReply, packet);
        }

        private void ReceiveReply(long sender, ZPackage packet)
        {
            if (pending == null || sender != pending.Server || sender != Server || packet.Size() > 128) return;
            try
            {
                if (!Guid.TryParseExact(packet.ReadString(), "N", out var id) || id != pending.Id) return;
                var result = packet.ReadInt();
                if (result < 0 || result > (int)EntanglementWorldResult.Uncertain) return;
                Finish((EntanglementWorldResult)result);
            }
            catch (Exception error) { log.LogWarning("[Entanglement] Invalid pair reply: " + error.Message); }
        }

        private void Finish(EntanglementWorldResult result)
        {
            var previous = pending; pending = null;
            if (previous == null) return;
            try { previous.Completed?.Invoke(result); }
            catch (Exception error) { log?.LogWarning("[Entanglement] Pair completion callback failed: " + error); }
        }
        private void OnDestroy() { Finish(EntanglementWorldResult.Uncertain); if (current == this) current = null; router = null; }
    }
}
