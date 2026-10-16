using System;
using System.Collections.Generic;
using System.Linq;
using ReddeqsUtilitySorcery.Equipment;

internal static class InventoryRecoveryChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var normal = new List<(int X, int Y)> { (0, 0), (1, 0) };
        var unchanged = InventoryRecoveryLayout.Plan(2, 2, normal);
        check(unchanged.Height == 2 && unchanged.Cells.SequenceEqual(normal), "ordinary inventory layout is preserved");
        var extra = new List<(int X, int Y)> { (0, 0), (1, 0), (0, 5) };
        var relocated = InventoryRecoveryLayout.Plan(2, 2, extra);
        check(relocated.Height == 2 && relocated.Cells[2] == (0, 1), "hidden Mark moves to free ordinary cell");
        var full = new List<(int X, int Y)> { (0, 0), (1, 0), (0, 1), (1, 1), (0, 2), (1, 2), (0, 8) };
        var recovered = InventoryRecoveryLayout.Plan(2, 2, full);
        check(recovered.Height == 4 && recovered.Cells.Count == full.Count, "full inventory retains every item in minimum overflow rows");
        check(recovered.Cells.Distinct().Count() == full.Count, "overflow recovery does not overwrite occupied hidden cells");
        check(recovered.Cells.Take(4).SequenceEqual(full.Take(4)), "full inventory preserves normal cell identities");
        var again = InventoryRecoveryLayout.Plan(2, recovered.Height, recovered.Cells);
        check(again.Height == recovered.Height && again.Cells.SequenceEqual(recovered.Cells), "repeated recovery is idempotent");
        var nextLogin = InventoryRecoveryLayout.Plan(2, 2, recovered.Cells);
        check(nextLogin.Cells.Count == full.Count && nextLogin.Cells.Distinct().Count() == full.Count,
            "reloading without temporary height retains overflow items");
        var malformed = InventoryRecoveryLayout.Plan(2, 1, new List<(int X, int Y)> { (0, 0), (-1, -1), (9, 0) });
        check(malformed.Height == 2 && malformed.Cells.All(c => c.X >= 0 && c.X < 2 && c.Y >= 0 && c.Y < 2),
            "invalid saved coordinates recover into visible cells");
        // Property checks cover dense inventories and many different obsolete tail layouts.
        for (var width = 1; width <= 8; ++width)
            for (var count = 1; count <= 40; ++count)
            {
                var cells = Enumerable.Range(0, count).Select(i => (X: i % width, Y: i / width + 4)).ToList();
                var plan = InventoryRecoveryLayout.Plan(width, 4, cells);
                check(plan.Cells.Count == count && plan.Cells.Distinct().Count() == count
                    && plan.Cells.All(c => c.X >= 0 && c.X < width && c.Y >= 0 && c.Y < plan.Height),
                    "recovery conserves inventory for width=" + width + " count=" + count);
            }
    }
}
