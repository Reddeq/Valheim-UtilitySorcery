using System;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class CreatureForceRules
    {
        internal const float Range = 22, Cooldown = 3, TargetImmunity = 8, MinimumPullDistance = 2;
        internal const float Speed = 16, ReferenceMass = 10;
        internal const float MinimumCostMultiplier = .5f, MaximumCostMultiplier = 4f;
        internal static bool ValidMass(float mass) => TelekinesisBalance.Finite(mass) && mass > 0;
        internal static float CostMultiplier(float mass) => !ValidMass(mass) ? 0f :
            (float)Math.Max(MinimumCostMultiplier, Math.Min(MaximumCostMultiplier, Math.Pow((double)mass / ReferenceMass, .4)));
        // Reference cost already contains the native skill discount. Apply mass exactly once.
        internal static float Cost(float referenceCost, float mass) => referenceCost * CostMultiplier(mass);
        internal static float Distance(bool pull, float mass) => !ValidMass(mass) ? 0f :
            (pull ? 12 : 6) * (float)Math.Min(1, Math.Pow((double)ReferenceMass / mass, .25));
        internal static bool SameMass(float expected, float observed) =>
            ValidMass(expected) && ValidMass(observed) && Math.Abs((double)expected - observed) <= Math.Min(expected, observed) * .0001;
        internal static bool TrainingDummy(string prefab) => prefab == "TrainingDummy" || prefab == "piece_TrainingDummy";
        internal static float PullTravel(float separation, float maximum) =>
            !TelekinesisBalance.Finite(separation) || !TelekinesisBalance.Finite(maximum) ? 0 :
            Math.Max(0, Math.Min(maximum, separation - MinimumPullDistance));
    }
}
