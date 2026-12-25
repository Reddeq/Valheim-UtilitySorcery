using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    // One-time CPU processing of embedded modifier PNGs. Preserve the glyph and
    // antialiasing while adding a dark contour directly to its transparent pixels.
    // No extra renderers, material instances or per-frame texture allocations.
    internal static class MarkContextOutline
    {
        internal static Color32[] Build(Color32[] source, int width, int height, int radius)
        {
            var result = new Color32[source.Length];
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var i = y * width + x;
                var pixel = source[i];
                if (pixel.a == 255) { result[i] = pixel; continue; }
                int peak = 0;
                for (var dy = -radius; dy <= radius; dy++)
                for (var dx = -radius; dx <= radius; dx++)
                {
                    if (dx * dx + dy * dy > radius * radius) continue;
                    var sx = x + dx; var sy = y + dy;
                    if (sx < 0 || sx >= width || sy < 0 || sy >= height) continue;
                    peak = Math.Max(peak, source[sy * width + sx].a);
                }
                // Straight-alpha composite the original glyph over a dark blue-black
                // outline. Scale the ring to 90% opacity so it has no opaque backing.
                var coverage = pixel.a / 255f;
                var ring = peak / 255f * .9f * (1f - coverage);
                var total = coverage + ring;
                if (total <= 0f) continue;
                result[i] = new Color32(
                    (byte)Math.Round((pixel.r * coverage + 8f * ring) / total),
                    (byte)Math.Round((pixel.g * coverage + 14f * ring) / total),
                    (byte)Math.Round((pixel.b * coverage + 24f * ring) / total),
                    (byte)Math.Round(total * 255f));
            }
            return result;
        }
    }
}
