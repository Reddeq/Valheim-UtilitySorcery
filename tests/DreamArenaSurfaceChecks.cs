using System;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamArenaSurfaceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (int seed in new[] { 0, 77, 207937193, 1024071872, int.MinValue, int.MaxValue })
        {
            bool valid = true, smooth = true, path = true;
            for (int z = -60; z <= 60; z++) for (int x = -60; x <= 60; x++)
            {
                var w = DreamArenaSurface.Weights(seed, x, z);
                valid &= w.Finite && w.x >= 0 && w.y >= 0 && w.z >= 0 && Math.Abs(w.x + w.y + w.z - 1) < .00001f;
                if (Math.Abs(x) <= 2) path &= w.y == 1;
                var next = DreamArenaSurface.Weights(seed, x + .01f, z + .01f);
                smooth &= Math.Abs(next.x - w.x) < .02f && Math.Abs(next.y - w.y) < .02f && Math.Abs(next.z - w.z) < .02f;
            }
            check(valid, "Arena surface " + seed + ": finite normalized nonnegative blend weights");
            check(smooth && path, "Arena surface " + seed + ": continuous material blend and intact dirt approach");
        }
    }
}
