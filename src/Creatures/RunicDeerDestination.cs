using ReddeqsUtilitySorcery.CreatureModifiers;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Creatures
{
    // Legacy callers share the neutral destination solver; this wrapper remains
    // dormant with the old custom prefabs and their debug commands.
    internal static class RunicDeerDestination
    {
        internal static bool Find(Character deer, Vector3 origin, Vector3 threat, float range, out Vector3 destination,
            float fallbackRadius = 0.6f, float fallbackHeight = 1.8f) => CreatureShiftDestination.FindAway(deer,
                origin, threat, range, out destination, fallbackRadius, fallbackHeight);
    }
}
