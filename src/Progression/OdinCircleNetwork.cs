using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // Only the location query is networked. No actor state or awakening grant.
    internal sealed class OdinCircleNetwork : MonoBehaviour
    {
        private ZRoutedRpc router;
        private ManualLogSource log;
        private ModConfig config;
        private readonly Dictionary<long, float> next = new Dictionary<long, float>();
        private string pendingId;
        private Player pendingPlayer;
        private ZDOID pendingCharacter;
        private long pendingWorld, pendingServer;
        private float deadline;
        private bool resultReady, resultFound, pendingTest;
        private Vector3 result;
        internal void Initialize(ModConfig settings, ManualLogSource logger) { config = settings; log = logger; }
        private long Server => ZNet.instance && ZNet.instance.IsServer() ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0;
        private void Update()
        {
            if (!ZNet.instance || !ZNetScene.instance || ZRoutedRpc.instance == null)
            { router = null; Cancel(); next.Clear(); return; }
            if (router != ZRoutedRpc.instance)
            {
                Cancel(); next.Clear(); router = ZRoutedRpc.instance;
                router.Register<ZPackage>(SorceryRpcIds.OdinCircle.Request, ReceiveRequest);
                router.Register<ZPackage>(SorceryRpcIds.OdinCircle.Reply, ReceiveReply);
            }
            if ((pendingId != null || resultReady) && (!ValidPending() || Time.realtimeSinceStartup >= deadline))
            { if (pendingTest) log?.LogInfo("[AwakeningPath] Circle request expired or player/world changed."); Cancel(); }
        }
        private bool ValidPending() => PlayerAuthority.IsLocalOwner(pendingPlayer) && PlayerAuthority.IsWorldReady
            && ZNet.instance && pendingWorld == ZNet.instance.GetWorldUID() && Server == pendingServer
            && pendingPlayer.GetZDOID() == pendingCharacter && !pendingPlayer.IsDead();
        internal bool Request(Player player, IReadOnlyList<Vector3> excluded, bool testPath = false)
        {
            if (router == null || pendingId != null || resultReady || !PlayerAuthority.IsLocalOwner(player)
                || !PlayerAuthority.IsWorldReady || Server == 0 || !ZoneSystem.instance) return false;
            pendingTest = testPath;
            pendingPlayer = player; pendingCharacter = player.GetZDOID();
            pendingWorld = ZNet.instance.GetWorldUID(); pendingServer = Server;
            pendingId = Guid.NewGuid().ToString("N"); deadline = Time.realtimeSinceStartup + 10f;
            var packet = new ZPackage();
            packet.Write(pendingId); packet.Write(pendingCharacter); packet.Write(testPath);
            int count = Math.Min(excluded.Count, OdinCircleSelection.MaximumExcluded);
            packet.Write(count);
            for (int i = 0; i < count; i++) packet.Write(excluded[i]);
            if (ZNet.instance.IsServer())
            {
                // Host already owns the actual character and registry. Avoid
                // depending on a self-peer/character ZDO routing entry.
                if (testPath && !config.DebugMode.Value || !testPath
                    && SorceryAwakeningService.Current?.NeedsOdinEncounter(player) != true)
                { Cancel(); return false; }
                resultFound = FindCircle(player.transform.position, excluded, out result, testPath);
                resultReady = true; pendingId = null; deadline = Time.realtimeSinceStartup + 30f;
            }
            else router.InvokeRoutedRPC(pendingServer, SorceryRpcIds.OdinCircle.Request, packet);
            return true;
        }
        internal bool TryTake(Player player, out bool found, out Vector3 circle)
        {
            found = false; circle = default;
            if (!resultReady || player != pendingPlayer || !ValidPending()) return false;
            found = resultFound; circle = result;
            Cancel(); return true;
        }
        internal void Cancel()
        { pendingId = null; pendingPlayer = null; resultReady = resultFound = false; result = default; }
        private void ReceiveRequest(long sender, ZPackage packet)
        {
            if (!this || !isActiveAndEnabled || !ZNet.instance || !ZNet.instance.IsServer() || !ZoneSystem.instance) return;
            bool host = sender == ZNet.GetUID() && !ZNet.instance.IsDedicated();
            var peer = ZNet.instance.GetPeer(sender);
            if (!host && (peer == null || peer.m_server)) return;
            if (next.TryGetValue(sender, out var time) && Time.realtimeSinceStartup < time) return;
            next[sender] = Time.realtimeSinceStartup + 4f;
            try
            {
                if (packet.Size() > 256) return;
                var id = packet.ReadString(); var character = packet.ReadZDOID(); var testPath = packet.ReadBool(); var count = packet.ReadInt();
                if (id.Length != 32 || character != (host ? ZNet.instance.LocalPlayerCharacterID : peer.m_characterID)
                    || count < 0 || count > OdinCircleSelection.MaximumExcluded) return;
                var zdo = ZDOMan.instance?.GetZDO(character);
                if (zdo == null || zdo.GetOwner() != sender || zdo.GetBool(ZDOVars.s_dead, false)
                    ) return;
                bool authorizedTest = testPath && config != null && config.DebugMode.Value
                    && (host || Jotunn.ZNetExtension.IsAdmin(ZNet.instance, sender));
                if (!AllowsQuery(SorceryAwakeningService.IsPublishedAwakened(zdo),
                    SorceryAwakeningService.IsPublishedOdinPending(zdo), testPath, authorizedTest)) return;
                var excluded = new List<Vector3>();
                for (int i = 0; i < count; i++)
                { var p = packet.ReadVector3(); if (!OdinCircleSelection.Finite(p)) return; excluded.Add(p); }
                var found = FindCircle(zdo.GetPosition(), excluded, out var circle, testPath);
                var reply = new ZPackage(); reply.Write(id); reply.Write(found);
                if (found) reply.Write(circle);
                if (host) { reply.SetPos(0); ReceiveReply(sender, reply); }
                else router.InvokeRoutedRPC(sender, SorceryRpcIds.OdinCircle.Reply, reply);
            }
            catch (Exception e) { log?.LogWarning("Private Odin circle query failed: " + e.Message); }
        }
        internal static bool AllowsQuery(bool awakened, bool odinPending, bool testPath, bool authorizedTest) =>
            testPath ? authorizedTest : !awakened || odinPending;

        private bool FindCircle(Vector3 origin, IReadOnlyList<Vector3> excluded, out Vector3 circle, bool testPath)
        {
            circle = default;
            var generator = WorldGenerator.instance;
            if (generator == null || !ZoneSystem.instance) return false;
            // Read each distinct location definition once. All world instances
            // share the metadata; no prefab loading or hash-table API is needed.
            var names = new Dictionary<object, string>();
            var positions = new List<Vector3>();
            int unnamed = 0;
            foreach (var instance in ZoneSystem.instance.GetLocationList())
            {
                var definition = instance.m_location;
                if (definition == null) continue;
                if (!names.TryGetValue(definition, out var name))
                {
                    name = OdinLocationIdentity.Name(definition);
                    names.Add(definition, name);
                }
                if (name == null) unnamed++;
                else if (OdinLocationIdentity.IsStoneCircle(name)) positions.Add(instance.m_position);
            }
            if (testPath) log?.LogInfo("[AwakeningPath] Location metadata: "
                + names.Count + " definitions, " + unnamed + " unnamed instances; sample="
                + string.Join(", ", names.Values.Where(n => n != null).Distinct().Take(12)));
            if (testPath) log?.LogInfo("[AwakeningPath] Registry contains " + positions.Count + " StoneCircle entries; " + positions.Count(p => OdinCircleSelection.Distance(origin, p) <= OdinCircleSelection.MaximumDistance) + " in search radius.");
            var found = OdinCircleSelection.Select(origin, positions, excluded,
                p => generator.GetBiome(p) == Heightmap.Biome.Meadows
                    && OdinCircleSelection.DryRoute(origin, p, ZoneSystem.instance.m_waterLevel, q => generator.GetHeight(q.x, q.z)),
                out circle);
            if (testPath) log?.LogInfo("[AwakeningPath] Circle selection: " + (found ? circle.ToString() : "no eligible dry route"));
            return found;
        }
        private void ReceiveReply(long sender, ZPackage packet)
        {
            if (!this || !isActiveAndEnabled || pendingId == null || resultReady || sender != pendingServer || !ValidPending()
                || Time.realtimeSinceStartup >= deadline) return;
            try
            {
                if (packet.Size() > 128 || packet.ReadString() != pendingId) return;
                bool found = packet.ReadBool();
                var circle = found ? packet.ReadVector3() : default;
                if (found && (!OdinCircleSelection.Finite(circle)
                    || OdinCircleSelection.Distance(pendingPlayer.transform.position, circle) > OdinCircleSelection.MaximumDistance + 50f))
                { Cancel(); return; }
                result = circle; resultFound = found; resultReady = true; pendingId = null;
                deadline = Time.realtimeSinceStartup + 30f;
            }
            catch (Exception e) { log?.LogWarning("Invalid private Odin circle reply: " + e.Message); Cancel(); }
        }
        private void OnDisable() { Cancel(); next.Clear(); }
    }
}
