using System;
using System.Collections.Generic;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Creatures
{
    internal sealed class RunicBearDebug : MonoBehaviour
    {
        private ModConfig config;
        private RunicBearContent content;
        private ZRoutedRpc router;
        private readonly Dictionary<long, float> next = new Dictionary<long, float>();
        private readonly HashSet<string> handled = new HashSet<string>();
        internal void Initialize(ModConfig config, RunicBearContent content) { this.config = config; this.content = content; }
        private long Server => ZNet.instance && ZNet.instance.IsServer() ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0;
        private void Update()
        {
            if (config == null) return;
            if (!ZNet.instance || !ZNetScene.instance || ZRoutedRpc.instance == null) { router = null; next.Clear(); handled.Clear(); return; }
            if (router == ZRoutedRpc.instance) return;
            router = ZRoutedRpc.instance; next.Clear(); handled.Clear();
            router.Register<ZPackage>(SorceryRpcIds.RunicBear.DebugRequest, Receive);
            router.Register<int>(SorceryRpcIds.RunicBear.DebugReply, Reply);
        }
        internal void Run(string[] args)
        {
            var player = Player.m_localPlayer;
            if (!PlayerAuthority.IsLocalOwner(player) || !config.DebugMode.Value || !ZNet.instance
                || !(ZNet.instance.IsServer() || SynchronizationManager.Instance.PlayerIsAdmin) || router == null)
            { Print(SorceryLocalizationKeys.Commands.RunicBearDenied); return; }
            var count = 1;
            if (args.Length < 2 || args.Length > 3 || args[0] != "bear" || args[1] != "spawn" && args[1] != "remove"
                || args.Length == 3 && (args[1] != "spawn" || !int.TryParse(args[2], out count)) || count < 1 || count > 10)
            { Print(SorceryLocalizationKeys.Commands.RunicBearHelp); return; }
            var packet = new ZPackage(); packet.Write(Guid.NewGuid().ToString("N")); packet.Write(args[1]); packet.Write(count);
            if (ZNet.instance.IsServer())
            {
                // Local delivery bypasses RPC deserialization. ZPackage shares its read/write
                // cursor, so the freshly written request must be rewound before Receive reads it.
                packet.SetPos(0);
                Receive(ZNet.GetUID(), packet);
            }
            else router.InvokeRoutedRPC(Server, SorceryRpcIds.RunicBear.DebugRequest, packet);
        }
        private void Receive(long sender, ZPackage packet)
        {
            if (!this || !isActiveAndEnabled || !ZNet.instance || !ZNet.instance.IsServer() || !config.DebugMode.Value || content.Creature == null) return;
            var host = sender == ZNet.GetUID() && !ZNet.instance.IsDedicated();
            var peer = ZNet.instance.GetPeer(sender);
            if (!host && (peer == null || !Jotunn.ZNetExtension.IsAdmin(ZNet.instance, sender))) return;
            var characterId = host ? ZNet.instance.LocalPlayerCharacterID : peer.m_characterID;
            var player = ZDOMan.instance.GetZDO(characterId);
            if (player == null || player.GetOwner() != sender || player.GetBool(ZDOVars.s_dead, false)) return;
            if (next.TryGetValue(sender, out var at) && Time.realtimeSinceStartup < at) return;
            next[sender] = Time.realtimeSinceStartup + 0.5f;
            try
            {
                if (packet.Size() > 160 || handled.Count >= 4096) return;
                var id = packet.ReadString(); var op = packet.ReadString(); var count = packet.ReadInt();
                if (id.Length != 32 || op != "spawn" && op != "remove" || count < 1 || count > 10 || !handled.Add(sender + ":" + id)) return;
                var changed = 0;
                if (op == "spawn")
                {
                    var origin = player.GetPosition();
                    var forward = player.GetRotation() * Vector3.forward;
                    for (var i = 0; i < count; i++)
                    {
                        var seed = origin + Quaternion.Euler(0, (i - count * 0.5f) * 15, 0) * forward * 5;
                        if (!RunicDeerDestination.Find(null, seed, origin, 4, out var position, 1.4f, 3f)) continue;
                        var instance = Instantiate(content.Creature.Prefab, position, player.GetRotation());
                        var view = instance.GetComponent<ZNetView>();
                        if (!view || !view.IsValid()) { Destroy(instance); continue; }
                        view.GetZDO().Set(SorceryZdoKeys.RunicBear.DebugSpawn, true); changed++;
                    }
                }
                else
                {
                    var remove = new List<ZNetView>();
                    foreach (var bear in RunicBearCombat.Instances)
                    {
                        if (!bear || Vector3.Distance(bear.transform.position, player.GetPosition()) > 20) continue;
                        var view = bear.GetComponent<ZNetView>();
                        if (view && view.IsValid() && view.GetZDO().GetBool(SorceryZdoKeys.RunicBear.DebugSpawn, false)) remove.Add(view);
                    }
                    foreach (var view in remove)
                    {
                        view.ClaimOwnership(); view.GetComponent<RunicBearCombat>()?.Shutdown();
                        view.GetComponent<CharacterDrop>()?.SetDropsEnabled(false);
                        view.Destroy(); changed++;
                    }
                }
                if (host) Reply(sender, changed);
                else router.InvokeRoutedRPC(sender, SorceryRpcIds.RunicBear.DebugReply, changed);
            }
            catch (Exception error) { content.Log.LogWarning("Runic Bear debug request failed: " + error); }
        }
        private void Reply(long sender, int count)
        {
            if (!this || sender != Server) return;
            Print(SorceryLocalization.Format(SorceryLocalizationKeys.Commands.RunicBearResult, count));
        }
        private static void Print(string token) { if (Console.instance) Console.instance.Print(SorceryLocalization.Translate(token)); }
    }
}
