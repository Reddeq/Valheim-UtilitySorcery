using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // One shared, bounded world-space emitter for ALL shots on this client. No material,
    // texture, GameObject or ParticleSystem is allocated for individual projectiles.
    internal sealed class ImpulseVfx : MonoBehaviour
    {
        private const int MaximumTracked = 256, MaximumVisible = 64;
        private sealed class Flight
        {
            internal Projectile Projectile;
            internal ZNetView View;
            internal Vector3 Previous;
            internal float Deadline, NextPoll, TrailCarry;
            internal bool Active, ShockwaveObserved;
        }
        private static readonly AccessTools.FieldRef<Projectile, bool> DidHit = AccessTools.FieldRefAccess<Projectile, bool>("m_didHit");
        private readonly List<Flight> flights = new List<Flight>();
        private SorceryParticles particles;
        private ParticleSystem emitter;
        private Color color;
        private ManualLogSource log;
        private bool failed;
        internal void Initialize(ManualLogSource logger, Color palette)
        { log = logger; color = palette; particles = new SorceryParticles(logger); }
        internal void Track(Projectile projectile)
        {
            if (!projectile || failed || flights.Count >= MaximumTracked) return;
            foreach (var flight in flights) if (flight.Projectile == projectile) return;
            var view = projectile.GetComponent<ZNetView>();
            // The local owner is registered only AFTER successful payment. Remote
            // creation may precede the receipt's ZDO update, so poll briefly there.
            if (view && view.IsValid() && view.IsOwner() && !view.GetZDO().GetBool(SorceryZdoKeys.Impulse.Applied)) return;
            var tracked = new Flight { Projectile = projectile, View = view, Previous = projectile.transform.position, Deadline = Time.time + 3f };
            if (view && view.IsValid() && view.GetZDO().GetBool(SorceryZdoKeys.Impulse.Applied)) Activate(tracked, tracked.Previous);
            flights.Add(tracked);
        }
        private void Activate(Flight flight, Vector3 position)
        {
            flight.Active = true;
            flight.Previous = position;
            flight.TrailCarry = 0f;
            EnsureEmitter();
            for (var j = 0; j < 6; j++) SorceryParticles.Emit(emitter, position, particles.RandomDirection() * 0.3f, color, 0.16f, 0.075f);
        }
        private void Update()
        {
            if (failed || particles == null) return;
            try { Tick(); }
            catch (Exception error)
            { failed = true; flights.Clear(); log.LogWarning("Impulse VFX disabled after failure: " + error); }
        }
        private void Tick()
        {
            var visible = 0;
            for (var i = flights.Count - 1; i >= 0; i--)
            {
                var flight = flights[i];
                if (!flight.Projectile || DidHit(flight.Projectile))
                { flights.RemoveAt(i); continue; }
                var position = flight.Projectile.transform.position;
                if (!flight.Active)
                {
                    if (Time.time > flight.Deadline) { flights.RemoveAt(i); continue; }
                    if (Time.time < flight.NextPoll) continue;
                    flight.NextPoll = Time.time + 0.1f;
                    // Projectile.Awake can run before ZNetView.Awake. Retain the
                    // bounded pending entry and retry until its original deadline.
                    if (!flight.View) flight.View = flight.Projectile.GetComponent<ZNetView>();
                    if (!flight.View || !flight.View.IsValid()) continue;
                    if (!flight.View.GetZDO().GetBool(SorceryZdoKeys.Impulse.Applied)) continue;
                    Activate(flight, position);
                }
                if (!flight.View || !flight.View.IsValid()) { flights.RemoveAt(i); continue; }
                // Applied can replicate before the cosmetic receipt. Retry briefly using the
                // original timestamp/position, never the moving replica's current position.
                if (!flight.ShockwaveObserved && Time.time <= flight.Deadline)
                    flight.ShockwaveObserved = ShockwaveLaunch.Observe(flight.View.GetZDO(), null, ShockwaveAction.ImpulseProjectile);
                if (++visible <= MaximumVisible)
                {
                    var distance = Vector3.Distance(flight.Previous, position);
                    var count = TrailSamples(distance, ref flight.TrailCarry, out var first);
                    for (var j = 0; j < count; j++)
                        SorceryParticles.Emit(emitter, Vector3.Lerp(flight.Previous, position, (first + j * TrailSpacing) / distance), Vector3.zero, color, 0.14f, 0.035f);
                }
                else flight.TrailCarry = 0f;
                flight.Previous = position;
            }
        }
        internal const float TrailSpacing = 0.18f;
        internal static int TrailSamples(float distance, ref float carry, out float first)
        {
            first = 0f;
            if (!ImpulseRules.Finite(distance) || distance < 0f) { carry = 0f; return 0; }
            if (distance == 0f) return 0;
            var total = (double)carry + distance;
            var steps = Math.Floor(total / TrailSpacing);
            carry = (float)(total % TrailSpacing);
            var count = (int)Math.Min(6d, steps);
            // On a very long frame keep the latest six samples, not a backlog.
            if (count > 0) first = Mathf.Max(0f, distance - carry - (count - 1) * TrailSpacing);
            return count;
        }
        private void EnsureEmitter()
        {
            if (emitter) return;
            emitter = particles.Create(transform, "ImpulseParticles");
            if (emitter) { var main = emitter.main; main.maxParticles = 2048; }
        }
        internal void Shutdown()
        {
            flights.Clear();
            if (emitter) { particles?.Release(emitter); emitter = null; }
            particles?.Dispose(); particles = null;
        }
        private void OnDestroy() => Shutdown();
    }
}
