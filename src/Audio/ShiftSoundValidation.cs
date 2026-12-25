using UnityEngine;

namespace ReddeqsUtilitySorcery.Audio
{
    public static class ShiftSoundValidation
    {
        public static bool Accept(long sender, long owner, Vector3 origin, Vector3 character, float range)
        {
            if (sender == 0 || sender != owner || !Finite(origin.x) || !Finite(origin.y) || !Finite(origin.z)
                || !Finite(character.x) || !Finite(character.y) || !Finite(character.z) || !Finite(range) || range <= 0f)
                return false;
            var x = origin.x - character.x;
            var y = origin.y - character.y;
            var z = origin.z - character.z;
            // Cosmetic plausibility bound allows stale ZDO/movement and two rapid Shifts.
            var limit = range * 2f + 10f;
            return x * x + y * y + z * z <= limit * limit;
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

}
