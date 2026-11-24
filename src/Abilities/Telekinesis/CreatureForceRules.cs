using System;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class CreatureForceRules
    {
        internal const float Range = 22, Cooldown = 3, TargetImmunity = 8, MinimumPullDistance = 2;
        internal const float Speed = 16, ReferenceMass = 10;
        internal static float Distance(bool pull, float mass) =>
            !TelekinesisBalance.Finite(mass) || mass <= 0 ? 0 :
            (pull ? 12 : 6) * (float)Math.Min(1, Math.Sqrt(ReferenceMass / mass));
        internal static float PullTravel(float separation, float maximum) =>
            !TelekinesisBalance.Finite(separation) || !TelekinesisBalance.Finite(maximum) ? 0 :
            Math.Max(0, Math.Min(maximum, separation - MinimumPullDistance));
    }
}
