using System;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Render weights only: the saved terrain, triangles, seed and placements are unchanged.
    internal static class DreamArenaSurface
    {
        private static float Smooth(float low, float high, float value)
        {
            float t = Math.Max(0, Math.Min(1, (value - low) / (high - low)));
            return t * t * (3 - 2 * t);
        }
        internal static DreamPoint Weights(int seed, float x, float z)
        {
            float noise = DreamArenaTerrain.Noise(seed ^ 701, x / 17, z / 17);
            float path = 1 - Smooth(2, 5, Math.Abs(x));
            float dirt = Math.Max(path, 1 - Smooth(-.5f, -.2f, noise));
            float rock = Smooth(.3f, .65f, noise) * (1 - dirt);
            return DreamFloorPlanner.P(1 - dirt - rock, dirt, rock);
        }
    }
}
