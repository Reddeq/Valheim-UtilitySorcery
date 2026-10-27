using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Items
{
    // UV placement follows the inspected vanilla folded-hide meshes. The long axis
    // of each hide runs along U; a compact brand stays on an outer fold rather than crossing its seam.
    internal static class HideRuneBrand
    {
        internal const int Size = 256;

        internal static Color32[] Build(Color32[] fur, Color32[] rune, Color color, out Color32[] emission)
        {
            if (fur.Length != Size * Size || rune.Length != Size * Size)
                throw new ArgumentException("Hide branding requires 256x256 pixel arrays.");
            var left = Size; var right = -1; var bottom = Size; var top = -1;
            for (var y = 0; y < Size; y++)
                for (var x = 0; x < Size; x++)
                    if (rune[y * Size + x].a > 16)
                    { left = Math.Min(left, x); right = Math.Max(right, x); bottom = Math.Min(bottom, y); top = Math.Max(top, y); }
            if (right < left) throw new InvalidOperationException("Rune texture has no visible glyph.");
            var mask = new float[fur.Length];
            for (var y = 0; y < Size; y++)
                for (var x = 0; x < Size; x++)
                {
                    // Rotate the original upright glyph onto the long axis of the rolled pelt.
                    var u = x / (float)(Size - 1); var v = y / (float)(Size - 1);
                    var glyphY = (u - 0.40f) / 0.20f;
                    var glyphX = (v - 0.76f) / 0.14f;
                    if (glyphX < 0 || glyphX > 1 || glyphY < 0 || glyphY > 1) continue;
                    var rx = left + glyphX * (right - left); var ry = bottom + glyphY * (top - bottom);
                    var ix = (int)rx; var iy = (int)ry;
                    var nx = Math.Min(ix + 1, Size - 1); var ny = Math.Min(iy + 1, Size - 1);
                    var a = Mathf.Lerp(rune[iy * Size + ix].a, rune[iy * Size + nx].a, rx - ix);
                    var b = Mathf.Lerp(rune[ny * Size + ix].a, rune[ny * Size + nx].a, rx - ix);
                    mask[y * Size + x] = Mathf.Lerp(a, b, ry - iy) / 255f;
                }
            var result = new Color32[fur.Length];
            emission = new Color32[fur.Length];
            for (var y = 0; y < Size; y++)
                for (var x = 0; x < Size; x++)
                {
                    var index = y * Size + x;
                    float charred = 0, halo = 0;
                    for (var dy = -4; dy <= 4; dy++)
                        for (var dx = -4; dx <= 4; dx++)
                        {
                            var px = x + dx; var py = y + dy;
                            if (px < 0 || px >= Size || py < 0 || py >= Size) continue;
                            var distance = dx * dx + dy * dy;
                            var sample = mask[py * Size + px];
                            if (distance <= 4) charred = Math.Max(charred, sample);
                            halo = Math.Max(halo, sample / (1f + distance));
                        }
                    Color baseColor = fur[index];
                    var alpha = baseColor.a;
                    var branded = Color.Lerp(baseColor, baseColor * 0.18f, charred * 0.9f);
                    branded = Color.Lerp(branded, color * 0.55f, mask[index] * 0.9f);
                    branded.a = alpha;
                    result[index] = branded;
                    // Alpha-cutout fur stays cut out; no light leaking from the texture's empty border.
                    var light = Mathf.Clamp01(mask[index] + halo * 0.2f) * alpha;
                    emission[index] = new Color(light, light, light, 1);
                }
            return result;
        }
    }
}
