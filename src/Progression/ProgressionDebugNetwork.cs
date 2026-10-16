using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // Character saves belong to their local owner, not the server's remote Player proxy.
    // Server authorizes a specific debug operation; only its requesting character commits it.
    internal sealed class ProgressionDebugNetwork : MonoBehaviour
    {
        private const string RequestRpc = ModConstants.PluginGuid + ".progression.debug.request";
        private const string ReplyRpc = ModConstants.PluginGuid + ".progression.debug.reply";
        private ModConfig config;
        private ProgressionService service;
        private ManualLogSource logger;
        private ZRoutedRpc router;
        private Player pendingPlayer;
        private ZDOID pendingCharacter;
        private string pendingId, pendingAbility, pendingModifier, pendingSave;
        private DebugProgressionOperation pendingOperation;
        private float deadline;
        private long pendingServer;
        private readonly Dictionary<long, float> nextRequest = new Dictionary<long, float>();
        internal void Initialize(ModConfig config, ProgressionService service, ManualLogSource logger)
        { this.config = config; this.service = service; this.logger = logger; service.DebugNetwork = this; }
        private long Server => ZNet.instance && ZNet.instance.IsServer() ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0;
        private void Update()
        {
            if (config == null) return;
            if (!ZNet.instance || !ZNetScene.instance || ZRoutedRpc.instance == null)
            { router = null; ClearPending(); nextRequest.Clear(); return; }
            if (router != ZRoutedRpc.instance)
            {
                ClearPending(); nextRequest.Clear(); router = ZRoutedRpc.instance;
                router.Register<ZPackage>(RequestRpc, ReceiveRequest);
                router.Register<ZPackage>(ReplyRpc, ReceiveReply);
            }
            if (pendingId != null && (Time.realtimeSinceStartup >= deadline || !service.CanDebug(pendingPlayer)
                || pendingPlayer.GetZDOID() != pendingCharacter || Server != pendingServer))
            {
                var player = pendingPlayer; var operation = pendingOperation; var ability = pendingAbility; var modifier = pendingModifier;
                ClearPending(); service.CompleteDebug(player, operation, ability, modifier, false);
            }
        }
        internal bool Request(Player player, DebugProgressionOperation operation, string ability, string modifier)
        {
            if (router == null || pendingId != null || !service.CanDebug(player) || Server == 0) return false;
            if (ZNet.instance.IsServer())
            { service.CompleteDebug(player, operation, ability, modifier, true); return true; }
            pendingPlayer = player; pendingCharacter = player.GetZDOID(); pendingServer = Server;
            pendingId = Guid.NewGuid().ToString("N"); pendingOperation = operation;
            pendingAbility = ability; pendingModifier = modifier; deadline = Time.realtimeSinceStartup + 10f;
            player.m_customData.TryGetValue(ModConstants.PlayerDataKey, out pendingSave);
            var package = new ZPackage();
            package.Write(pendingId); package.Write(pendingCharacter); package.Write((int)operation);
            package.Write(ability); package.Write(modifier);
            router.InvokeRoutedRPC(pendingServer, RequestRpc, package);
            return true;
        }
        private void ReceiveRequest(long sender, ZPackage package)
        {
            // ZRoutedRpc has no public unregister API; dormant callbacks must tolerate plugin destruction.
            if (!this || !isActiveAndEnabled || !ZNet.instance || !ZNet.instance.IsServer()) return;
            var peer = ZNet.instance.GetPeer(sender);
            if (peer == null || peer.m_server) return;
            // Bound request rate before reading untrusted strings or looking up identifiers.
            if (nextRequest.TryGetValue(sender, out var next) && Time.realtimeSinceStartup < next) return;
            nextRequest[sender] = Time.realtimeSinceStartup + 0.1f;
            try
            {
                if (package.Size() > 1024) return;
                var id = package.ReadString(); var character = package.ReadZDOID();
                var operation = (DebugProgressionOperation)package.ReadInt();
                var ability = package.ReadString(); var modifier = package.ReadString();
                if (id.Length != 32 || character != peer.m_characterID) return;
                var zdo = ZDOMan.instance?.GetZDO(character);
                var allowed = config.DebugMode.Value && Jotunn.ZNetExtension.IsAdmin(ZNet.instance, sender)
                    && zdo != null && zdo.GetOwner() == sender && service.ValidOperation(operation, ability, modifier);
                var reply = new ZPackage(); reply.Write(id); reply.Write(allowed);
                router.InvokeRoutedRPC(sender, ReplyRpc, reply);
            }
            catch (Exception error) { logger.LogWarning("Malformed progression debug request from peer " + sender + ": " + error.Message); }
        }
        private void ReceiveReply(long sender, ZPackage package)
        {
            if (!this || !isActiveAndEnabled || pendingId == null || sender != pendingServer || sender != Server) return;
            try
            {
                if (package.Size() > 128 || package.ReadString() != pendingId) return;
                var allowed = package.ReadBool();
                var player = pendingPlayer; var operation = pendingOperation; var ability = pendingAbility; var modifier = pendingModifier;
                var valid = allowed && Time.realtimeSinceStartup < deadline && service.CanDebug(player)
                    && player.GetZDOID() == pendingCharacter;
                if (valid)
                { player.m_customData.TryGetValue(ModConstants.PlayerDataKey, out var saved); valid = saved == pendingSave; }
                ClearPending(); // Consume before commit: duplicate or delayed replies cannot grant twice.
                service.CompleteDebug(player, operation, ability, modifier, valid);
            }
            catch (Exception error) { logger.LogWarning("Malformed progression debug reply: " + error.Message); ClearPending(); }
        }
        private void ClearPending() { pendingId = null; pendingPlayer = null; pendingSave = null; }
        private void OnDisable() { ClearPending(); nextRequest.Clear(); }
    }
}

