using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Internal v0.1 parameters; no public dream configuration is registered.
    internal static class DreamSettings
    {
        internal const float PotionDuration = 180f;
        internal const float TransitionTimeout = 20f;
        internal const int InstanceCount = 2;
        internal const float RoomSize = 16f;
        internal static Vector3 Position(int slot) => new Vector3(32 + slot % 4 * 1024, 5000, 32 + slot / 4 * 1024);
    }
}
