using BepInEx.Configuration;

namespace ReddeqsUtilitySorcery.Core
{
    // BepInEx's generic range alone can accept NaN; protect startup and sync too.
    internal sealed class FiniteConfigRange : AcceptableValueRange<float>
    {
        private readonly float fallback;
        internal FiniteConfigRange(float min, float max, float fallback) : base(min, max) { this.fallback = fallback; }
        private static bool Finite(object value) => value is float n && !float.IsNaN(n) && !float.IsInfinity(n);
        public override bool IsValid(object value) => Finite(value) && base.IsValid(value);
        public override object Clamp(object value) => Finite(value) ? base.Clamp(value) : fallback;
    }
}
