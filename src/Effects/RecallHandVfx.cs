using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // Read-only presentation of active Recall operations. One emitter per hand,
    // even when several weapons are outbound/waiting/returning simultaneously.
    internal sealed class RecallHandVfx : IDisposable
    {
        internal static RecallHandVfx Current { get; private set; }
        private const int MaximumHands = 32, MaximumObserved = 128;
        private const float MaximumDistance = 60;
        private sealed class RemoteShot
        {
            internal ZDO Source;
            internal RecallLeaseMarker Marker;
        }
        private sealed class Hand
        {
            internal Player Player;
            internal Transform Anchor;
            internal ParticleSystem System;
            internal float Emission, WrapStarted;
            internal TelekinesisObjectWrap Wrap;
        }
        private readonly SorceryParticles particles;
        private readonly SorceryEffectConfig config;
        private readonly Transform root;
        private readonly Color color;
        private readonly List<RecallService.Shot> local = new List<RecallService.Shot>();
        private readonly Dictionary<Guid, RemoteShot> remote = new Dictionary<Guid, RemoteShot>();
        private readonly Dictionary<Player, Hand> hands = new Dictionary<Player, Hand>();
        private readonly HashSet<Player> wanted = new HashSet<Player>();
        private readonly HashSet<Player> returning = new HashSet<Player>();
        private readonly List<Guid> removedShots = new List<Guid>();
        private readonly List<Player> removedHands = new List<Player>();
        private ZNetScene world;
        private Player character;
        private float nextPoll;
        private bool disposed, failed;

        internal RecallHandVfx(SorceryParticles particles, SorceryEffectConfig config, Transform root, Color color)
        { this.particles = particles; this.config = config; this.root = root; this.color = color; Current = this; }
        internal void RefreshReturn() => nextPoll = 0;
        internal void Observe(ZDO source, RecallLeaseMarker marker)
        {
            if (disposed || failed || !ZNetScene.instance || !Player.m_localPlayer || marker.Owner == ZNet.GetUID()) return;
            try
            {
                SyncWorld();
                if (remote.TryGetValue(marker.Throw, out var old))
                {
                    // An old projectile renewal cannot replace the item that superseded it.
                    if (marker.Kind < old.Marker.Kind) return;
                    if (old.Marker.Kind != marker.Kind && marker.Kind == RecallObjectKind.ReturningItem) RefreshReturn();
                    old.Source = source; old.Marker = marker;
                }
                else if (remote.Count < MaximumObserved)
                {
                    remote.Add(marker.Throw, new RemoteShot { Source = source, Marker = marker });
                    if (marker.Kind == RecallObjectKind.ReturningItem) RefreshReturn();
                }
            }
            catch (Exception error) { Fail(error); }
        }
        internal void Tick()
        {
            if (disposed || failed) return;
            try
            {
                SyncWorld();
                if (!world || !character) return;
                var intensity = config.Particles.Value;
                if (RecallService.Current?.Config.EnableVfx.Value != true || float.IsNaN(intensity) || float.IsInfinity(intensity) || intensity <= 0)
                { ReleaseHands(); return; }
                intensity = Mathf.Min(2, intensity);
                if (Time.unscaledTime >= nextPoll)
                { nextPoll = Time.unscaledTime + 0.05f; Collect(); }
                removedHands.Clear();
                foreach (var pair in hands)
                {
                    var hand = pair.Value;
                    if (!Eligible(hand.Player)) { removedHands.Add(pair.Key); continue; }
                    var equipment = hand.Player.GetVisEquipment();
                    var anchor = equipment ? equipment.m_rightHand : null;
                    if (!anchor || !hand.System) { removedHands.Add(pair.Key); continue; }
                    if (hand.Anchor != anchor)
                    { hand.Anchor = anchor; hand.System.transform.SetParent(anchor, false); hand.System.Clear(); }
                    hand.Emission = Mathf.Min(6, hand.Emission + 32 * intensity * Mathf.Min(Time.deltaTime, 0.05f));
                    while (hand.Emission >= 1) { Emit(hand.System); hand.Emission--; }
                    if (returning.Contains(hand.Player) && config.TelekinesisObjectWrapEnabled.Value)
                    {
                        if (hand.Wrap == null)
                        {
                            hand.Wrap = new TelekinesisObjectWrap(particles, root, color);
                            hand.WrapStarted = Time.time;
                        }
                        var width = config.TelekinesisTetherWidth.Value;
                        if (float.IsNaN(width) || float.IsInfinity(width)) width = 1f;
                        hand.Wrap.HoldRecallHand(anchor, Time.time - hand.WrapStarted, intensity, Mathf.Clamp(width, 0.25f, 2.5f));
                    }
                    else { hand.Wrap?.Dispose(); hand.Wrap = null; }
                }
                foreach (var player in removedHands) { Release(hands[player]); hands.Remove(player); }
            }
            catch (Exception error) { Fail(error); }
        }
        private void Fail(Exception error)
        {
            failed = true; Clear();
            AbilityEffectEvents.Log?.LogWarning("Recall hand particles disabled after presentation failure; gameplay continues: " + error);
        }
        private void Collect()
        {
            wanted.Clear(); returning.Clear();
            RecallWorldTracking.CollectActiveShots(local);
            foreach (var shot in local)
                if (Eligible(shot.Owner))
                {
                    wanted.Add(shot.Owner);
                    if (shot.State.Phase == RecallPhase.Returning) returning.Add(shot.Owner);
                }
            removedShots.Clear();
            foreach (var pair in remote)
            {
                var observed = pair.Value;
                if (!RecallLease.Read(observed.Source, out var marker, false) || marker.Throw != pair.Key)
                { removedShots.Add(pair.Key); continue; }
                var obj = world.FindInstance(marker.Character);
                var player = obj ? obj.GetComponent<Player>() : null;
                if (Eligible(player))
                {
                    wanted.Add(player);
                    if (marker.Kind == RecallObjectKind.ReturningItem) returning.Add(player);
                }
            }
            foreach (var id in removedShots) remote.Remove(id);
            removedHands.Clear();
            foreach (var pair in hands) if (!wanted.Contains(pair.Key)) removedHands.Add(pair.Key);
            foreach (var player in removedHands) { Release(hands[player]); hands.Remove(player); }
            foreach (var player in wanted)
            {
                if (hands.ContainsKey(player) || hands.Count >= MaximumHands) continue;
                var equipment = player.GetVisEquipment(); var anchor = equipment ? equipment.m_rightHand : null;
                if (!anchor) continue;
                var system = particles.Create(root, "RecallRightHandParticles");
                if (!system) continue;
                // The borrowed emitter returns to World space before entering the shared pool.
                var hand = new Hand { Player = player, Anchor = anchor, System = system };
                hands.Add(player, hand);
                var main = system.main; main.simulationSpace = ParticleSystemSimulationSpace.Local;
                system.transform.SetParent(anchor, false);
                for (var i = 0; i < 5; i++) Emit(system);
            }
        }
        private static bool Eligible(Player player)
        {
            if (!player || !Player.m_localPlayer || player.IsDead() || player.IsTeleporting()) return false;
            var camera = Utils.GetMainCamera();
            return camera && (player.transform.position - camera.transform.position).sqrMagnitude <= MaximumDistance * MaximumDistance;
        }
        private void Emit(ParticleSystem system)
        {
            var offset = particles.RandomDirection() * particles.RandomFloat(0.035f, 0.09f);
            var velocity = new Vector3(-offset.z, 0.02f, offset.x) * 1.4f;
            SorceryParticles.Emit(system, offset, velocity, color, particles.RandomFloat(0.25f, 0.4f), particles.RandomFloat(0.025f, 0.045f));
        }
        private void SyncWorld()
        {
            if (ZNetScene.instance && Player.m_localPlayer && ReferenceEquals(world, ZNetScene.instance)
                && ReferenceEquals(character, Player.m_localPlayer)) return;
            Clear(); world = ZNetScene.instance; character = Player.m_localPlayer;
        }
        private void Release(Hand hand)
        {
            hand.Wrap?.Dispose(); hand.Wrap = null;
            if (!hand.System) return;
            var main = hand.System.main; main.simulationSpace = ParticleSystemSimulationSpace.World;
            hand.System.transform.SetParent(root, false);
            particles.Release(hand.System); hand.System = null;
        }
        private void ReleaseHands()
        { foreach (var hand in hands.Values) Release(hand); hands.Clear(); wanted.Clear(); returning.Clear(); nextPoll = 0; }
        private void Clear()
        { ReleaseHands(); remote.Clear(); local.Clear(); removedShots.Clear(); removedHands.Clear(); }
        public void Dispose()
        { if (disposed) return; disposed = true; Clear(); if (Current == this) Current = null; }
    }
}
