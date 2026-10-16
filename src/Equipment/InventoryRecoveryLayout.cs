using System;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Equipment
{
    // Pure layout planning keeps overflow recovery testable without Unity or a game save.
    internal static class InventoryRecoveryLayout
    {
        internal static (int Height, List<(int X, int Y)> Cells) Plan(
            int width, int height, IReadOnlyList<(int X, int Y)> cells)
        {
            if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width));
            var result = new List<(int X, int Y)>(cells);
            var occupied = new Dictionary<(int X, int Y), int>();
            foreach (var cell in cells)
            {
                occupied.TryGetValue(cell, out var count);
                occupied[cell] = count + 1;
            }
            var newHeight = height;
            for (var index = 0; index < cells.Count; ++index)
            {
                var cell = cells[index];
                if (cell.X >= 0 && cell.X < width && cell.Y >= 0 && cell.Y < height) continue;
                if (--occupied[cell] == 0) occupied.Remove(cell);
                var found = false;
                while (!found)
                {
                    for (var y = 0; y < newHeight && !found; ++y)
                        for (var x = 0; x < width; ++x)
                        {
                            var candidate = (x, y);
                            if (occupied.ContainsKey(candidate)) continue;
                            result[index] = candidate;
                            occupied[candidate] = 1;
                            found = true;
                            break;
                        }
                    if (!found) newHeight = checked(newHeight + 1);
                }
            }
            return (newHeight, result);
        }
    }
}
