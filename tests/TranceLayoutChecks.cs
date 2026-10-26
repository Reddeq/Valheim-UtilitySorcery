using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.UI;

internal static class TranceLayoutChecks
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var resolution in new[] { (1920,1080), (2560,1440), (3840,2160), (2560,1080), (3440,1440), (1280,720), (900,700) })
        {
            var scale = TranceLayout.Scale(resolution.Item1, resolution.Item2);
            check(1500 * scale <= resolution.Item1 + 0.001 && 900 * scale <= resolution.Item2 + 0.001,
                "trance design stays on screen at " + resolution);
            check(62 * scale >= 32, "modifier buttons remain at least 32 pixels at " + resolution);
        }
        foreach (var count in new[] { 0, 1, 2, 3, 4, 6, 8, 12 })
        foreach (var modifiers in new[] { 0, 1, 4, 5, 6, 11, 16 })
        {
            var radius = TranceLayout.Radius(count, modifiers);
            var points = new List<(float x, float y, int size)>();
            for (var branch = 0; branch < count; branch++)
            {
                var angle = TranceLayout.Angle(branch, count);
                TranceLayout.Point(angle, radius, out var x, out var y);
                points.Add((x, y, 125)); // Includes the selection border, not only the button.
                for (var m = 0; m < modifiers; m++)
                {
                    TranceLayout.Modifier(m, modifiers, angle, out var mx, out var my);
                    points.Add((x + mx, y + my, 75));
                }
            }
            var overlaps = 0;
            for (var i = 0; i < points.Count; i++)
            for (var j = i + 1; j < points.Count; j++)
            {
                var dx = points[i].x - points[j].x; var dy = points[i].y - points[j].y;
                var diameter = (points[i].size + points[j].size) / 2.0;
                if (dx * dx + dy * dy < diameter * diameter) overlaps++;
            }
            check(overlaps == 0, $"no trance node overlaps: {count} abilities, {modifiers} modifiers each");
        }
        for (var count = 0; count <= 3; count++)
        {
            var valid = true;
            var inside = true;
            var selectionDiameter = (TranceLayout.SlotSize + TranceLayout.SelectionPadding) * (1 + TranceLayout.HoverGrowth);
            for (var i = 0; i < count; i++)
            {
                TranceLayout.Slot(i, count, out var x, out var y);
                inside &= Math.Sqrt(x*x + y*y) + selectionDiameter / 2 < TranceLayout.SealInnerRadius;
            }
            for (var i = 0; i < count; i++)
            for (var j = i + 1; j < count; j++)
            {
                TranceLayout.Slot(i, count, out var x, out var y); TranceLayout.Slot(j, count, out var xx, out var yy);
                valid &= (x-xx)*(x-xx)+(y-yy)*(y-yy) >= selectionDiameter * selectionDiameter;
            }
            check(valid, "central seals including hovered selection borders do not overlap: " + count);
            check(inside, "central seals including hovered selection borders stay inside the circle: " + count);
        }
    }
}
