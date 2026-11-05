using System;
using System.Collections.Generic;
using System.Linq;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamTraversalGrid
    {
        internal const float Step = .325f;
        private readonly bool[] marked; private readonly int minX, minZ, width, height;
        internal DreamTraversalGrid(DreamFloorLayout layout)
        {
            minX = (int)Math.Floor(layout.bounds.min.x / Step); minZ = (int)Math.Floor(layout.bounds.min.z / Step);
            width = (int)Math.Ceiling(layout.bounds.max.x / Step) - minX + 1; height = (int)Math.Ceiling(layout.bounds.max.z / Step) - minZ + 1;
            marked = new bool[checked(width * height)];
            foreach (var box in DreamFloorPlanner.WalkVolumes(layout))
            {
                int x0 = Math.Max(minX, (int)Math.Floor(box.min.x / Step)), x1 = Math.Min(minX + width - 1, (int)Math.Ceiling(box.max.x / Step));
                int z0 = Math.Max(minZ, (int)Math.Floor(box.min.z / Step)), z1 = Math.Min(minZ + height - 1, (int)Math.Ceiling(box.max.z / Step));
                for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
                        if (box.Contains(DreamFloorPlanner.P(x * Step, .2f, z * Step))) marked[(x - minX) * height + z - minZ] = true;
            }
        }
        internal IEnumerable<(int x, int z)> Points()
        {
            for (int x = 0; x < width; x++) for (int z = 0; z < height; z++)
                    if (marked[x * height + z]) yield return (x + minX, z + minZ);
        }
        // The 0.10.7 candidate predicate is kept for measurement/regression only.
        internal static IEnumerable<(int x, int z)> Baseline(DreamFloorLayout layout)
        {
            var boxes = DreamFloorPlanner.WalkVolumes(layout).ToArray();
            int minX = (int)Math.Floor(layout.bounds.min.x / Step), maxX = (int)Math.Ceiling(layout.bounds.max.x / Step);
            int minZ = (int)Math.Floor(layout.bounds.min.z / Step), maxZ = (int)Math.Ceiling(layout.bounds.max.z / Step);
            for (int x = minX; x <= maxX; x++) for (int z = minZ; z <= maxZ; z++)
                    if (boxes.Any(b => b.Contains(DreamFloorPlanner.P(x * Step, .2f, z * Step)))) yield return (x, z);
        }
    }
}