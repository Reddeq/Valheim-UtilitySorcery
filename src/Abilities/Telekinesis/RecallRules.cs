using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public enum RecallPhase { Thrown, Landed, Returning, Recovered, Cancelled }
    public sealed class RecallState
    {
        public RecallPhase Phase { get; private set; }
        public bool DropAttempted { get; private set; }
        public bool TryBeginDrop()
        {
            if (DropAttempted || Phase != RecallPhase.Thrown) return false;
            DropAttempted = true;
            return true;
        }
        public bool MoveTo(RecallPhase next)
        {
            if (Phase == RecallPhase.Recovered || Phase == RecallPhase.Cancelled) return false;
            if (next != RecallPhase.Cancelled && !((Phase == RecallPhase.Thrown && next == RecallPhase.Landed)
                || (Phase == RecallPhase.Landed && next == RecallPhase.Returning)
                || (Phase == RecallPhase.Returning && next == RecallPhase.Recovered))) return false;
            Phase = next; return true;
        }
    }
    public static class RecallRules
    {
        public static float StalledSeconds(float previous, float moved, float deltaTime) => moved < 0.001f ? previous + deltaTime : 0;
        public static bool EndOutbound(bool outsideActiveArea, float stalledSeconds) => outsideActiveArea || stalledSeconds >= 2;
        public static bool CanChangeOwner(long current, long requested, long keepAliveUntil, long now) =>
            current == requested || current == 0 || keepAliveUntil <= now;
        public static bool CanRetain(bool localObjectOwner, bool worldReady, bool effectAvailable, RecallPhase phase) =>
            localObjectOwner && worldReady && effectAvailable && phase != RecallPhase.Recovered && phase != RecallPhase.Cancelled;
        public static bool RestoreScheduledExpiry(bool armed, bool dropAttempted, RecallPhase phase) =>
            armed && !dropAttempted && (phase == RecallPhase.Thrown || phase == RecallPhase.Cancelled);
        public static bool Available(PlayerSorceryData data) => data?.FirstAwakeningCompleted == true
            && SorceryProgression.FindAbility(data, AbilityIds.Telekinesis) != null
            && data.slots.Exists(s => s.abilityId == AbilityIds.Telekinesis)
            && SorceryProgression.Parameter(data, AbilityIds.Telekinesis, ModifierIds.Recall);
        public static bool CanReserve(float maximum, float reserve) => ImpulseRules.Finite(maximum)
            && ImpulseRules.Finite(reserve) && reserve >= 0 && maximum >= reserve;
        public static float Reserve(float maximum, float reserve, bool enabled, out bool available)
        {
            available = enabled && CanReserve(maximum, reserve);
            return available ? maximum - reserve : maximum;
        }
        public static bool Removed(bool sourceStillInInventory, int originalCount, int remainingCount) =>
            originalCount > 0 && (!sourceStillInInventory || remainingCount < originalCount);
    }
}
