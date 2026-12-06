using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // Native character ownership is the cosmetic transport. A remote
    // replica consists only of the same isolated renderer/animation rig as
    // the local phantom; it never creates an Attack or touches inventory.
    internal sealed class EntanglementVisualNetwork : MonoBehaviour
    {
        private static EntanglementVisualNetwork current;
        private const float Interval = .10f, Range = 60f;
        private const int Maximum = 24;
        private sealed class Replica
        {
            internal EntanglementVisualFrame Frame;
            internal EntanglementPhantomVisual Visual;
            internal long Owner;
            internal float Pose, Merge;
        }
        private readonly Dictionary<Player, Replica> replicas = new Dictionary<Player, Replica>();
        private readonly Dictionary<Player, float> retries = new Dictionary<Player, float>();
        private readonly List<Player> removed = new List<Player>();
        private readonly HashSet<Player> seen = new HashSet<Player>();
        private ManualLogSource log;
        private ZNetScene world;
        private Player local;
        private float nextPoll;
        private float nextPublish;
        private Guid publishing;
        private static long Now => ZNet.instance ? ZNet.instance.GetTime().Ticks : 0;
        internal void Initialize(ManualLogSource logger) { log = logger; current = this; }
        internal static bool Available => current && current.isActiveAndEnabled && ZNet.instance && ZNetScene.instance;

        internal static void Publish(Player player, Guid id, string prefab, string clip, float pose, float merge, float yaw)
        {
            if (!Available || !PlayerAuthority.IsLocalOwner(player)) return;
            try
            {
                var self = current;
                if (self.publishing == id && Time.unscaledTime < self.nextPublish && merge < 1f) return;
                var frame = new EntanglementVisualFrame(id, prefab, clip, Now, pose, merge, yaw);
                if (!frame.Valid) return;
                var zdo = player.GetComponent<ZNetView>().GetZDO();
                bool first = self.publishing != id;
                self.publishing = id; self.nextPublish = Time.unscaledTime + Interval;
                zdo.Set(SorceryZdoKeys.Entanglement.Visual, frame.Encode());
                if (first) ZDOMan.instance?.ForceSendZDO(zdo.m_uid);
            }
            catch (Exception error) { current?.log?.LogDebug("[Entanglement] Cosmetic publish skipped: " + error.Message); }
        }

        internal static void Clear(Player player, Guid id)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            try
            {
                var zdo = player.GetComponent<ZNetView>().GetZDO();
                if (EntanglementVisualFrame.TryDecode(zdo.GetString(SorceryZdoKeys.Entanglement.Visual, ""), out var frame)
                    && frame.Operation == id)
                {
                    zdo.Set(SorceryZdoKeys.Entanglement.Visual, "");
                    ZDOMan.instance?.ForceSendZDO(zdo.m_uid);
                }
                if (current && current.publishing == id) current.publishing = Guid.Empty;
            }
            catch (Exception error) { current?.log?.LogDebug("[Entanglement] Cosmetic clear skipped: " + error.Message); }
        }

        private void Update()
        {
            if (ShiftVfxSystem.Headless) return;
            if (world != ZNetScene.instance || local != Player.m_localPlayer)
            { ReleaseAll(); world = ZNetScene.instance; local = Player.m_localPlayer; }
            if (!world || !local || !ZNet.instance) { ReleaseAll(); return; }
            if (Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + Interval;
                Poll();
            }
            removed.Clear();
            foreach (var pair in replicas)
            {
                var actor = pair.Key; var replica = pair.Value;
                if (!actor || !replica.Visual.Alive || !replica.Frame.Fresh(Now))
                { removed.Add(actor); continue; }
                try
                {
                    replica.Pose = Mathf.MoveTowards(replica.Pose, replica.Frame.Time, Time.unscaledDeltaTime * 6f);
                    replica.Merge = Mathf.MoveTowards(replica.Merge, replica.Frame.Merge, Time.unscaledDeltaTime * 10f);
                    var rotation = Quaternion.Euler(0f, replica.Frame.Yaw, 0f);
                    replica.Visual.Sample(replica.Pose);
                    replica.Visual.Place(actor.transform.position + rotation * Vector3.right * .7f * (1f - replica.Merge), rotation, replica.Merge);
                }
                catch (Exception) { removed.Add(actor); }
            }
            foreach (var actor in removed) Release(actor);
        }

        private void Poll()
        {
            seen.Clear();
            foreach (var actor in Player.GetAllPlayers())
            {
                if (!actor || actor == local || actor.IsDead()
                    || (actor.transform.position - local.transform.position).sqrMagnitude > Range * Range) continue;
                var view = actor.GetComponent<ZNetView>();
                if (!view || !view.IsValid() || view.IsOwner()) continue;
                var zdo = view.GetZDO();
                var owner = zdo.GetOwner();
                if (owner == 0 || !EntanglementVisualFrame.TryDecode(zdo.GetString(SorceryZdoKeys.Entanglement.Visual, ""), out var frame)
                    || !frame.Fresh(Now)) continue;
                seen.Add(actor);
                if (replicas.TryGetValue(actor, out var existing))
                {
                    if (existing.Owner == owner && existing.Frame.Operation == frame.Operation
                        && existing.Frame.Prefab == frame.Prefab && existing.Frame.Clip == frame.Clip)
                    {
                        if (frame.Stamp >= existing.Frame.Stamp && frame.Time >= existing.Frame.Time
                            && frame.Merge >= existing.Frame.Merge) existing.Frame = frame;
                        continue;
                    }
                    Release(actor);
                }
                if (replicas.Count >= Maximum || (retries.TryGetValue(actor, out var retry) && retry > Time.unscaledTime)) continue;
                retries[actor] = Time.unscaledTime + .5f;
                try
                {
                    var item = EntanglementDebugOperations.ResolvePrefab(frame.Prefab);
                    if (item == null) continue;
                    var animator = EntanglementCombatSession.AnimatorFor(actor);
                    var controller = animator ? animator.runtimeAnimatorController : null;
                    if (!controller) continue;
                    AnimationClip clip = null;
                    foreach (var candidate in controller.animationClips)
                        if (candidate && !candidate.legacy && !candidate.isLooping && candidate.name == frame.Clip)
                        { if (clip && clip != candidate) { clip = null; break; } clip = candidate; }
                    if (!clip || frame.Time > clip.length + .01f) continue;
                    var gear = actor.GetComponentInChildren<VisEquipment>(true);
                    var hand = gear ? gear.m_rightHand : null;
                    var model = item.m_dropPrefab.transform.Find("attach");
                    var visual = EntanglementPhantomVisual.Create(actor, animator, hand, model, clip);
                    if (visual == null) continue;
                    replicas.Add(actor, new Replica { Owner = owner, Frame = frame, Visual = visual, Pose = frame.Time, Merge = frame.Merge });
                }
                catch (Exception error) { log?.LogDebug("[Entanglement] Remote cosmetic unavailable: " + error.Message); }
            }
            removed.Clear();
            foreach (var pair in replicas) if (!seen.Contains(pair.Key)) removed.Add(pair.Key);
            foreach (var actor in removed) Release(actor);
            removed.Clear();
            foreach (var pair in retries) if (!seen.Contains(pair.Key)) removed.Add(pair.Key);
            foreach (var actor in removed) retries.Remove(actor);
        }

        private void Release(Player actor)
        {
            if (!replicas.TryGetValue(actor, out var value)) return;
            replicas.Remove(actor);
            value.Visual.Dispose();
        }
        private void ReleaseAll()
        {
            foreach (var value in replicas.Values) value.Visual.Dispose();
            replicas.Clear(); retries.Clear(); seen.Clear(); removed.Clear();
        }
        private void OnDisable() { ReleaseAll(); }
        private void OnDestroy() { ReleaseAll(); if (current == this) current = null; }
    }
}
