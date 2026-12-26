using UnityEngine;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // Five differently curved roots converge from ground around the player.
    // Coordinates are expressed in the waist's horizontal frame, with Y=waist.
    // Each side branch shares an exact point on its parent.
    internal static class CreatureSlowThreadGeometry
    {
        internal const int Trunks = 5;
        internal const int PathCount = Trunks * 2;
        internal const int Points = 36;
        private static readonly float[] angles = { .18f, 1.44f, 2.92f, 4.12f, 5.37f };
        private static readonly float[] distances = { .77f, .56f, .83f, .64f, .71f };
        private static readonly float[] sweeps = { 1.65f, -2.05f, 2.50f, -1.32f, 1.08f };
        private static readonly float[] heights = { -.06f, -.13f, .03f, -.22f, -.02f };
        private static readonly int[] forks = { 12, 16, 11, 19, 14 };
        internal static int ForkIndex(int trunk) => forks[trunk];
        internal static Vector3 GroundOffset(int trunk) =>
            new Vector3(Mathf.Cos(angles[trunk]) * distances[trunk], 0f, Mathf.Sin(angles[trunk]) * distances[trunk]);

        internal static float Growth(float age) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / .55f));
        internal static float BranchGrowth(int trunk, float trunkGrowth)
        {
            float fork = ForkIndex(trunk) / (float)(Points - 1);
            return Mathf.Clamp01((trunkGrowth - fork) / (1f - fork));
        }

        internal static Vector3 Trunk(Vector3 start, int trunk, float t, float time)
        {
            t = Mathf.Clamp01(t);
            if (t <= 0f) return start;
            float envelope = Mathf.Sin(t * Mathf.PI);
            float gathering = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / .78f));
            float radius = Mathf.Lerp(distances[trunk], .34f + .035f * Mathf.Sin(trunk * 2.2f), gathering);
            radius += envelope * (.07f * Mathf.Sin(t * 11.7f + trunk * 1.7f) + .025f * Mathf.Sin(t * 19f - time * 3f));
            float angle = angles[trunk] + sweeps[trunk] * (t * .7f + .3f * Mathf.Sin(t * Mathf.PI * .5f))
                + envelope * (.16f * Mathf.Sin(t * 10f + trunk) + .055f * Mathf.Sin(t * 15f - time * 2.4f));
            float y = Mathf.Lerp(start.y, heights[trunk], t) + .045f * envelope * Mathf.Sin(t * 9f + trunk);
            return new Vector3(radius * Mathf.Cos(angle), y, radius * Mathf.Sin(angle));
        }

        internal static Vector3 Point(Vector3 start, int path, float t, float time)
        {
            if (path < Trunks) return Trunk(start, path, t, time);
            int trunk = path - Trunks;
            var fork = Trunk(start, trunk, ForkIndex(trunk) / (float)(Points - 1), time);
            t = Mathf.Clamp01(t);
            if (t <= 0f) return fork;
            float angle = Mathf.Atan2(fork.z, fork.x);
            float radius = Mathf.Sqrt(fork.x * fork.x + fork.z * fork.z);
            float bend = (sweeps[trunk] > 0f ? -1f : 1f) * (1.25f + .17f * trunk);
            float envelope = Mathf.Sin(t * Mathf.PI);
            angle += bend * t + .18f * envelope * Mathf.Sin(t * 8f + trunk - time * 2f);
            radius = Mathf.Lerp(radius, .31f + .04f * Mathf.Sin(trunk * 3f), Mathf.SmoothStep(0f, 1f, t))
                + .10f * envelope;
            float y = Mathf.Lerp(fork.y, -.15f + .06f * Mathf.Sin(trunk * 1.9f), t);
            return new Vector3(radius * Mathf.Cos(angle), y, radius * Mathf.Sin(angle));
        }

        internal static float Width(int path) => path < Trunks
            ? .038f + .011f * Mathf.Sin(path * 2.1f + .8f)
            : .015f + .003f * Mathf.Sin(path * 2.6f);
    }
}
