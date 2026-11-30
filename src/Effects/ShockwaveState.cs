using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    internal enum ShockwaveAction { ImpulseProjectile, TelekinesisThrow, QuickThrow, CreaturePush, CreaturePull }
    internal enum ShockwaveQuality { Off, Low, High }

    internal readonly struct ShockwaveEvent
    {
        internal readonly Guid Operation;
        internal readonly Vector3 Position, Direction;
        internal readonly ShockwaveAction Action;
        internal readonly float Scale, Intensity;
        internal ShockwaveEvent(Guid operation, Vector3 position, Vector3 direction, ShockwaveAction action, float scale = 1, float intensity = 1)
        { Operation = operation; Position = position; Direction = direction; Action = action; Scale = scale; Intensity = intensity; }
    }

    internal readonly struct ShockwaveProfile
    {
        internal readonly float Duration, Radius, Compression, Strength;
        private ShockwaveProfile(float duration, float radius, float compression, float strength)
        { Duration = duration; Radius = radius; Compression = compression; Strength = strength; }
        internal static ShockwaveProfile For(ShockwaveAction action) => action == ShockwaveAction.ImpulseProjectile
            ? new ShockwaveProfile(0.22f, 1, 0.035f, 0.8f) : action == ShockwaveAction.QuickThrow
            ? new ShockwaveProfile(0.20f, 1.3f, 0.025f, 1.15f) : action == ShockwaveAction.CreaturePush
            ? new ShockwaveProfile(0.42f, 2.8f, 0.035f, 1.5f) : action == ShockwaveAction.CreaturePull
            ? new ShockwaveProfile(0.46f, 2.5f, 0.05f, 1.4f) : new ShockwaveProfile(0.28f, 1.6f, 0.04f, 0.9f);
        internal static bool CreatureForce(ShockwaveAction action) =>
            action == ShockwaveAction.CreaturePush || action == ShockwaveAction.CreaturePull;
        internal float RadiusFactor(ShockwaveAction action, float age) => action == ShockwaveAction.CreaturePull
            ? 1.12f - Expansion(age) * .92f : Expansion(age);
        internal float Travel(ShockwaveAction action, float age, float separation) => CreatureForce(action)
            ? ShockwaveState.Clamp(separation, 0, 5f) * ShockwaveState.Clamp(age / Duration, 0, 1) : 0;
        internal float Expansion(float age)
        {
            var t = ShockwaveState.Clamp(age / Duration, 0, 1);
            return 0.12f + 0.88f * (1 - (1 - t) * (1 - t));
        }
        internal float Gain(float age)
        {
            if (!ShockwaveState.Finite(age) || age < 0 || age >= Duration) return 0;
            var t = age / Duration;
            return (age < Compression ? 0.85f + 0.15f * age / Compression : 1) * (1 - t) * (1 - t) * Strength;
        }
    }

    // Pure admission, replay protection and fixed slot lifetimes, shared by runtime and checks.
    internal sealed class ShockwaveState
    {
        internal const int Capacity = 16;
        internal const double MaximumAge = 0.65;
        internal const float MaximumDistance = 60;
        internal sealed class Slot
        {
            internal bool Active;
            internal ShockwaveEvent Event;
            internal float Started;
        }
        internal readonly Slot[] Slots = new Slot[Capacity];
        private readonly Dictionary<Guid, float> seen = new Dictionary<Guid, float>();
        private readonly List<Guid> expired = new List<Guid>();
        internal ShockwaveState() { for (var i = 0; i < Capacity; i++) Slots[i] = new Slot(); }
        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        internal static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        internal static float Clamp(float value, float min, float max) => Finite(value) ? Math.Max(min, Math.Min(max, value)) : min;
        internal static bool Enabled(bool enabled, ShockwaveQuality quality, float intensity) => enabled
            && (quality == ShockwaveQuality.High || quality == ShockwaveQuality.Low) && Clamp(intensity, 0, 2) > 0;
        internal static ShockwaveQuality Mode(ShockwaveQuality requested, bool supported) => requested == ShockwaveQuality.High
            ? (supported ? ShockwaveQuality.High : ShockwaveQuality.Low) : requested;
        internal static bool Fresh(long timestamp, long now) => timestamp > 0 && now > 0
            && ((double)now - timestamp) / TimeSpan.TicksPerSecond >= -0.1
            && ((double)now - timestamp) / TimeSpan.TicksPerSecond <= MaximumAge;
        internal static bool Valid(ShockwaveEvent message) => message.Operation != Guid.Empty && Finite(message.Position)
            && Finite(message.Direction) && message.Direction.sqrMagnitude > 0.0001f && Finite(message.Direction.sqrMagnitude)
            && message.Action >= ShockwaveAction.ImpulseProjectile && message.Action <= ShockwaveAction.CreaturePull
            && Finite(message.Scale) && message.Scale > 0 && Finite(message.Intensity) && message.Intensity > 0;
        internal int Admit(ShockwaveEvent message, Vector3 camera, float now)
        {
            if (!Valid(message) || !Finite(camera) || !Finite(now)) return -1;
            Tick(now);
            if (seen.ContainsKey(message.Operation)) return -1;
            // Keep every fresh receipt under overflow; never evict one and replay it.
            if (seen.Count >= 1024) return -1;
            seen.Add(message.Operation, now);
            var distance = (message.Position - camera).sqrMagnitude;
            if (!Finite(distance) || distance > MaximumDistance * MaximumDistance) return -1;
            var chosen = -1; var furthest = distance;
            for (var i = 0; i < Capacity; i++)
            {
                if (!Slots[i].Active) { chosen = i; break; }
                var d = (Slots[i].Event.Position - camera).sqrMagnitude;
                if (d > furthest) { furthest = d; chosen = i; }
            }
            if (chosen < 0) return -1;
            Slots[chosen].Event = message; Slots[chosen].Started = now; Slots[chosen].Active = true;
            return chosen;
        }
        internal void Tick(float now)
        {
            for (var i = 0; i < Capacity; i++)
                if (Slots[i].Active && now - Slots[i].Started >= ShockwaveProfile.For(Slots[i].Event.Action).Duration) Slots[i].Active = false;
            expired.Clear();
            foreach (var pair in seen) if (now - pair.Value > 2) expired.Add(pair.Key);
            foreach (var id in expired) seen.Remove(id);
        }
        internal void Cancel() { foreach (var slot in Slots) slot.Active = false; }
        internal void Clear()
        { Cancel(); seen.Clear(); expired.Clear(); }
    }
}
