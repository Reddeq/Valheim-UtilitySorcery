using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Internal v0.1 parameters; no public dream configuration is registered.
    internal static class DreamSettings
    {
        internal const float PotionDuration = 180f;
        internal const float TransitionTimeout = 20f;
        internal static Vector3 Position(int slot) => DreamRegionAllocator.Position(slot);
    }
}
