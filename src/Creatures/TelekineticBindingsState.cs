using System;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Creatures
{
    internal readonly struct BindingId : IEquatable<BindingId>
    {
        internal readonly ZDOID Bear;
        internal readonly long Cast;
        internal BindingId(ZDOID bear, long cast) { Bear = bear; Cast = cast; }
        public bool Equals(BindingId other) => Bear == other.Bear && Cast == other.Cast;
        public override bool Equals(object other) => other is BindingId id && Equals(id);
        public override int GetHashCode() => unchecked(Bear.GetHashCode() * 397 ^ Cast.GetHashCode());
    }

    // Transient leases, never character save data. Each cast owns only its own entry;
    // simultaneous rings use the strongest penalty, never a product of penalties.
    internal sealed class TelekineticBindingsState
    {
        private readonly struct Lease
        {
            internal readonly float Percent;
            internal readonly double Until;
            internal readonly bool Vfx;
            internal Lease(float percent, double until, bool vfx) { Percent = percent; Until = until; Vfx = vfx; }
        }
        private readonly Dictionary<BindingId, Lease> leases = new Dictionary<BindingId, Lease>();
        internal bool Set(BindingId id, float percent, double until, bool vfx, double now)
        {
            if (id.Cast <= 0 || !StoneRingRules.Finite(percent) || percent <= 0 || percent > 99
                || double.IsNaN(until) || double.IsInfinity(until) || until <= now || until - now > StoneRingRules.MaxPresentationAge) return false;
            leases[id] = new Lease(percent, until, vfx); return true;
        }
        internal bool Contains(BindingId id, double now) => leases.TryGetValue(id, out var lease) && now < lease.Until;
        internal void Remove(BindingId id) => leases.Remove(id);
        internal void Clear() => leases.Clear();
        internal float Factor(double now)
        {
            var percent = 0f;
            foreach (var lease in leases.Values) if (now < lease.Until) percent = Math.Max(percent, lease.Percent);
            return 1f - percent / 100f;
        }
        internal bool HasVfx(double now)
        {
            foreach (var lease in leases.Values) if (now < lease.Until && lease.Vfx) return true;
            return false;
        }
        internal static double Deadline(StoneRingState ring) => ring.Phase == 2 ? ring.Launch + ring.Lifetime
            : ring.Began + 5 + Math.Max(6, ring.CastTime + 2);
    }
}
