using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // Read-only presentation: one set of threads per caster, only during return.
    internal sealed class RecallHandVfx : IDisposable
    {
        internal static RecallHandVfx Current { get; private set; }
        private const int MaximumHands = 32, MaximumObserved = 128;
        private const float MaximumDistance = 60;
        private sealed class Hand
        {
            internal Player Player;
            internal TelekinesisObjectWrap Wrap;
            internal float WrapStarted;
            internal bool Failed;
        }
        private readonly SorceryParticles particles;
        private readonly SorceryEffectConfig config;
        private readonly Transform root;
        private readonly Color color;
        private readonly List<RecallService.Shot> local = new List<RecallService.Shot>();
        private readonly Dictionary<Guid, ZDO> remote = new Dictionary<Guid, ZDO>();
        private readonly Dictionary<Player, Hand> hands = new Dictionary<Player, Hand>();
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
            if (disposed || failed || !ZNetScene.instance || !Player.m_localPlayer || marker.Owner == ZNet.GetUID()
                || marker.Kind != RecallObjectKind.ReturningItem) return;
            try
            {
                SyncWorld();
                // Outbound/landed operations never occupy the returning-only cache.
                if (remote.ContainsKey(marker.Throw)) remote[marker.Throw] = source;
                else if (remote.Count < MaximumObserved)
                { remote.Add(marker.Throw, source); RefreshReturn(); }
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
                // Always expire remote leases, even when the player hides the threads.
                if (Time.unscaledTime >= nextPoll)
                { nextPoll = Time.unscaledTime + 0.05f; Collect(); }
                var intensity = config.Particles.Value;
                if (RecallService.Current?.Config.EnableVfx.Value != true || !config.TelekinesisObjectWrapEnabled.Value
                    || float.IsNaN(intensity) || float.IsInfinity(intensity) || intensity <= 0f)
                { ReleaseHands(); return; }
                intensity = Mathf.Min(2f, intensity);
                var width = config.TelekinesisTetherWidth.Value;
                if (float.IsNaN(width) || float.IsInfinity(width)) width = 1f;
                width = Mathf.Clamp(width, 0.25f, 2.5f);

                removedHands.Clear();
                foreach (var pair in hands)
                    if (!returning.Contains(pair.Key) || !Eligible(pair.Key)) removedHands.Add(pair.Key);
                foreach (var player in removedHands) { Release(hands[player]); hands.Remove(player); }

                foreach (var player in returning)
                {
                    if (hands.Count >= MaximumHands) break;
                    if (hands.ContainsKey(player) || !Eligible(player)) continue;
                    hands.Add(player, new Hand { Player = player });
                }
                foreach (var hand in hands.Values)
                {
                    if (hand.Failed) continue;
                    try
                    {
                        var equipment = hand.Player.GetVisEquipment();
                        var anchor = equipment ? equipment.m_rightHand : null;
                        if (!anchor) { Release(hand); continue; }
                        if (hand.Wrap == null)
                        {
                            hand.Wrap = new TelekinesisObjectWrap(particles, root, color);
                            hand.WrapStarted = Time.time;
                        }
                        hand.Wrap.HoldRecallHand(anchor, Time.time - hand.WrapStarted, intensity, width);
                    }
                    catch (Exception error)
                    {
                        hand.Failed = true; Release(hand);
                        AbilityEffectEvents.Log?.LogWarning("Recall hand threads stopped for one caster: " + error);
                    }
                }
            }
            catch (Exception error) { Fail(error); }
        }

        private void Fail(Exception error)
        {
            failed = true; Clear();
            AbilityEffectEvents.Log?.LogWarning("Recall hand presentation disabled after failure; gameplay continues: " + error);
        }
        private void Collect()
        {
            returning.Clear();
            RecallWorldTracking.CollectActiveShots(local);
            foreach (var shot in local)
                if (shot.State.Phase == RecallPhase.Returning && Eligible(shot.Owner)) returning.Add(shot.Owner);
            removedShots.Clear();
            foreach (var pair in remote)
            {
                if (!RecallLease.Read(pair.Value, out var marker, false) || marker.Throw != pair.Key
                    || marker.Kind != RecallObjectKind.ReturningItem)
                { removedShots.Add(pair.Key); continue; }
                var obj = world.FindInstance(marker.Character);
                var player = obj ? obj.GetComponent<Player>() : null;
                if (Eligible(player)) returning.Add(player);
            }
            foreach (var id in removedShots) remote.Remove(id);
        }

        private static bool Eligible(Player player)
        {
            if (!player || !Player.m_localPlayer || player.IsDead() || player.IsTeleporting()) return false;
            var camera = Utils.GetMainCamera();
            return camera && (player.transform.position - camera.transform.position).sqrMagnitude <= MaximumDistance * MaximumDistance;
        }
        private void SyncWorld()
        {
            if (ZNetScene.instance && Player.m_localPlayer && ReferenceEquals(world, ZNetScene.instance)
                && ReferenceEquals(character, Player.m_localPlayer)) return;
            Clear(); world = ZNetScene.instance; character = Player.m_localPlayer;
        }
        private void Release(Hand hand)
        {
            var previous = hand.Wrap; hand.Wrap = null;
            previous?.Dispose();
        }
        private void ReleaseHands()
        { foreach (var hand in hands.Values) Release(hand); hands.Clear(); }
        private void Clear()
        { ReleaseHands(); returning.Clear(); remote.Clear(); local.Clear(); removedShots.Clear(); removedHands.Clear(); nextPoll = 0; }
        public void Dispose()
        { if (disposed) return; disposed = true; Clear(); if (Current == this) Current = null; }
    }
}
