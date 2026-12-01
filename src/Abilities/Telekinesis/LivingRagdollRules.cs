using System;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class LivingRagdollRules
    {
        internal const float Duration = 1.5f, RecoveryDuration = .6f, SoftVisualOffset = .65f, StoppedVisualOffset = .35f;
        internal const float MaxRecoveryDuration = 1f;
        internal static float KnockdownSeconds(bool frostTroll) => frostTroll ? 2.3f : Duration;
        internal const float MaxStandardProfileOffset = 18f, MaxSerpentExtent = 36f, MaxProfileOffset = 42f;
        // The large axial rigs need a larger wire/pose envelope, not a
        // larger drift scale for their central body or for unrelated NPCs.
        internal static float ProfileOffset(float extent, bool serpentine)
        {
            float standard=6f*SizeScale(extent);
            if (!serpentine || !TelekinesisBalance.Finite(extent) || extent<0 || extent>MaxSerpentExtent)
                return standard;
            return Math.Max(standard, Math.Min(MaxProfileOffset, extent+6f));
        }
        internal static float SizeScale(float extent) =>
            !TelekinesisBalance.Finite(extent) ? 1f : Math.Max(1f, Math.Min(3f, extent / 2.5f));
        internal static float RecoverySeconds(float scale) =>
            !TelekinesisBalance.Finite(scale) ? RecoveryDuration
            : Math.Max(RecoveryDuration, Math.Min(MaxRecoveryDuration, RecoveryDuration + (scale - 1f) * .2f));
        internal static float RecoveryWeight(float elapsed, float duration = RecoveryDuration)
        {
            if (!TelekinesisBalance.Finite(elapsed) || !TelekinesisBalance.Finite(duration) || duration <= 0) return 0;
            var t = Math.Max(0, Math.Min(1, elapsed / duration));
            return t * t * (3 - 2 * t);
        }
        // Winged profiles alone track the vertical axis of the physical core.
        internal static float WingedVerticalStep(float gap, float dt) =>
            !TelekinesisBalance.Finite(gap) || !TelekinesisBalance.Finite(dt) || dt <= 0 ? 0f
            : Math.Max(-18f * dt, Math.Min(18f * dt, gap));
        internal static float WingedVerticalCorrection(float gap) =>
            !TelekinesisBalance.Finite(gap) ? 0f : Math.Max(-.6f, Math.Min(.6f, gap)) - gap;
        // Ghosts use native ground movement, not the combined flight sweep.
        // Permit natural local collapse while bounding runaway vertical drift.
        internal static float GhostVerticalCorrection(float gap) =>
            !TelekinesisBalance.Finite(gap) ? 0f : Math.Max(-1.2f, Math.Min(1.2f, gap)) - gap;
        // Approximate buoyancy relative to the live swimmer's depth.
        // Gravity cancellation plus a soft spring and damping, bounded.
        internal static float AxialLaunchFactor(float distance, float extent)
        {
            if (!TelekinesisBalance.Finite(distance) || !TelekinesisBalance.Finite(extent) || extent <= 0f)
                return 1f;
            return 1f - .65f * Math.Max(0f, Math.Min(1f, distance / Math.Max(1f, extent)));
        }
        internal static float SwimmingLift(float gap, float verticalSpeed, float gravityY, float support = 1f)
        {
            if (!TelekinesisBalance.Finite(gap) || !TelekinesisBalance.Finite(verticalSpeed)
                || !TelekinesisBalance.Finite(gravityY) || !TelekinesisBalance.Finite(support)) return 0f;
            support = Math.Max(0f, Math.Min(1f, support));
            return Math.Max(-8f, Math.Min(26f, -gravityY + (gap * 12f - verticalSpeed * 4f) * support));
        }
        internal const float PullAcceleration = 80f;
        internal const float MaxGroundLift = .35f;
        internal static bool WalkableGround(float rise, float horizontal, float fromNormalY, float toNormalY) =>
            TelekinesisBalance.Finite(rise) && TelekinesisBalance.Finite(horizontal)
            && TelekinesisBalance.Finite(fromNormalY) && TelekinesisBalance.Finite(toNormalY)
            && horizontal >= 0 && fromNormalY >= .65f && toNormalY >= .65f
            && Math.Abs(rise) <= Math.Min(.5f, horizontal * 1.15f + .06f);
        internal static float PullStep(float separation, float remaining, float fixedDeltaTime) =>
            !TelekinesisBalance.Finite(fixedDeltaTime) || fixedDeltaTime <= 0 ? 0
            : Math.Min(CreatureForceRules.PullTravel(separation, remaining),
                CreatureForceRules.Speed * fixedDeltaTime);
        internal static float DriftCorrection(float distance, bool stopped, float scale = 1f) =>
            !TelekinesisBalance.Finite(distance) || distance <= 0 ? 0
            : Math.Max(0, distance - (stopped ? StoppedVisualOffset : SoftVisualOffset) * scale);
        internal static string Prefab(string name)
        {
            switch (name)
            {
                case "Greyling": return "Greyling_ragdoll";
                case "Greydwarf": return "Greydwarf_ragdoll";
                case "Greydwarf_Elite": return "Greydwarf_elite_ragdoll";
                case "Greydwarf_Shaman": return "Greydwarf_Shaman_ragdoll";
                default: return null;
            }
        }
        internal const float FrameInterval = 1f / 15f, FrameTimeout = .55f, SessionTimeout = 4f, ObserverRange = 80f;
        internal const int MaxLimbs = 64, MaxFrames = 64;
        internal const int MaxOwnerRigs = 16, MaxOwnerBodies = 256,
            MaxObserverRigs = 32, MaxObserverBodies = 512,
            MaxServerRigs = 128, MaxServerBodies = 2048;
        internal static bool FitsBudget(int rigs, int bodies, int requested, int maxRigs, int maxBodies) =>
            rigs >= 0 && bodies >= 0 && requested > 0 && requested <= MaxLimbs
            && rigs < maxRigs && bodies <= maxBodies - requested;
        internal static bool CanRun(bool enabled, bool authorized, bool owner) => enabled && authorized && owner;
        internal static bool AcceptFrame(int previous, int sequence, float elapsed) =>
            sequence > previous && sequence > 0 && sequence <= MaxFrames
            && TelekinesisBalance.Finite(elapsed) && elapsed >= 0 && elapsed <= SessionTimeout;
        internal static float LaunchSpeed(float travel) => !TelekinesisBalance.Finite(travel) || travel <= 0
            ? 0 : Math.Min(CreatureForceRules.Speed, travel * 2.2f);
    }
}
