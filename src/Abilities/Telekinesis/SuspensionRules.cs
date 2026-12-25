using System;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal enum SuspensionHoldAction { None, Suspend, Release, QuickThrow }
    // Shared resource/timer decisions, independent of Unity and network ownership.
    internal static class SuspensionRules
    {
        internal static SuspensionHoldAction HoldAction(bool enabled, bool ordinaryHeld, bool hasSession, bool ownAimed, bool quickAvailable)
        {
            if (enabled && ordinaryHeld) return SuspensionHoldAction.Suspend;
            if (hasSession) return SuspensionHoldAction.None;
            if (enabled && ownAimed) return SuspensionHoldAction.Release;
            return quickAvailable ? SuspensionHoldAction.QuickThrow : SuspensionHoldAction.None;
        }

        internal static int Capacity(float maximum, float reserve)
        {
            if (!TelekinesisBalance.Finite(maximum) || !TelekinesisBalance.Finite(reserve) || maximum < 0 || reserve <= 0) return 0;
            return (int)Math.Min(int.MaxValue, Math.Floor((double)maximum / reserve));
        }

        internal static float AvailableMaximum(float maximum, float reserve, int count) =>
            Math.Max(0, maximum - reserve * Math.Min(Math.Max(0, count), Capacity(maximum, reserve)));

        internal static bool RangeExpired(bool outside, float now, float timeout, ref float outsideSince)
        {
            if (!outside) { outsideSince = -1; return false; }
            if (outsideSince < 0) outsideSince = now;
            return now - outsideSince >= timeout;
        }
    }
}
