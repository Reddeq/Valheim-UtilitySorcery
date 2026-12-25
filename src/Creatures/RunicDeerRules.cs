using UnityEngine;
namespace ReddeqsUtilitySorcery.Creatures
{
    public static class RunicDeerRules
    {
        public static bool ProjectileThreat(Vector3 position, Vector3 velocity, float gravity, Vector3 center, float radius, float horizon)
        {
            if (velocity.sqrMagnitude < 0.01f || radius <= 0 || horizon <= 0) return false;
            var previous = position;
            for (var i = 1; i <= 8; i++)
            {
                var t = horizon * i / 8;
                var next = position + velocity * t + Vector3.down * (0.5f * gravity * t * t);
                var segment = next - previous;
                var projection = segment.sqrMagnitude > 0 ? Mathf.Clamp01(Vector3.Dot(center - previous, segment) / segment.sqrMagnitude) : 0;
                if ((previous + segment * projection - center).sqrMagnitude <= radius * radius) return true;
                previous = next;
            }
            return false;
        }
    }
}
