using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    public readonly struct AbilityVisualReactionFrame
    {
        public float Weight { get; }
        public Color ActiveColor { get; }
        internal AbilityVisualReactionFrame(float weight, Color color) { Weight = weight; ActiveColor = color; }
    }

    // Per-player cosmetic timeline. No coroutine, material, networking or gameplay state.
    public sealed class AbilityVisualReactionState
    {
        public const float AttackDuration = 0.1f;
        public const float ReleaseDuration = 0.2f;
        private sealed class Entry
        {
            internal Color Color;
            internal float Start, From, End, ReleaseStart, ReleaseWeight, ReleaseLength;
            internal bool Releasing;
            internal long Order;
        }
        private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly List<string> expired = new List<string>();
        private long order;
        private Color colorFrom, colorTo;
        private float colorStart;
        private bool hasColor;

        // Null duration explicitly means held until Stop; finite duration includes release.
        public void Start(string abilityId, Color color, float now, float? duration = null)
        {
            if (string.IsNullOrWhiteSpace(abilityId)) throw new ArgumentException("Stable ability ID is required.", nameof(abilityId));
            if (!Finite(now) || (duration.HasValue && (!Finite(duration.Value) || duration.Value <= 0f))
                || !Finite(color.r) || !Finite(color.g) || !Finite(color.b) || !Finite(color.a))
                throw new ArgumentOutOfRangeException(nameof(duration), "Reaction time, duration and colour must be finite.");
            var previous = Sample(now);
            var weight = entries.TryGetValue(abilityId, out var existing) ? Weight(existing, now) : previous.Weight;
            entries[abilityId] = new Entry { Color = color, Start = now, From = weight,
                End = duration.HasValue ? now + duration.Value : float.PositiveInfinity, Order = ++order };
        }

        public void Stop(string abilityId, float now)
        {
            if (abilityId == null || !entries.TryGetValue(abilityId, out var entry) || entry.Releasing) return;
            entry.ReleaseWeight = Weight(entry, now);
            entry.ReleaseStart = now;
            entry.End = Math.Min(entry.End, now + ReleaseDuration);
            entry.ReleaseLength = Math.Max(0f, entry.End - now);
            entry.Releasing = true;
        }

        public AbilityVisualReactionFrame Sample(float now)
        {
            expired.Clear();
            Entry latest = null;
            var weight = 0f;
            foreach (var pair in entries)
            {
                if (pair.Value.End <= now) { expired.Add(pair.Key); continue; }
                weight = Math.Max(weight, Weight(pair.Value, now));
                if (latest == null || pair.Value.Order > latest.Order) latest = pair.Value;
            }
            foreach (var id in expired) entries.Remove(id);
            var current = Color.Lerp(colorFrom, colorTo, Smooth((now - colorStart) / AttackDuration));
            if (latest != null && (!hasColor || !latest.Color.Equals(colorTo)))
            {
                colorFrom = hasColor ? current : latest.Color;
                colorTo = latest.Color;
                colorStart = now;
                hasColor = true;
                current = colorFrom;
            }
            return new AbilityVisualReactionFrame(weight, current);
        }

        public void Clear()
        {
            entries.Clear();
            expired.Clear();
            order = 0;
            hasColor = false;
            colorFrom = colorTo = default;
            colorStart = 0f;
        }

        private static float Weight(Entry entry, float now)
        {
            if (entry.Releasing)
                return entry.ReleaseLength > 0f
                    ? entry.ReleaseWeight * (1f - Smooth((now - entry.ReleaseStart) / entry.ReleaseLength)) : 0f;
            var attack = entry.From + (1f - entry.From) * Smooth((now - entry.Start) / AttackDuration);
            var release = float.IsPositiveInfinity(entry.End) ? 1f : Smooth((entry.End - now) / ReleaseDuration);
            return Math.Min(attack, release);
        }
        private static float Smooth(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return t * t * (3f - 2f * t);
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
