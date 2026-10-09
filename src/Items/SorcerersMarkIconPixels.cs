using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Items
{
    // CPU-only preparation, once at registration; normal inventory UI uses a single Sprite.
    public static class SorcerersMarkIconPixels
    {
        public const int Size = 256;
        private const int Padding = 24;

        public static Color32[] Build(Color32[] source, int width, int height)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (width < 1 || height < 1 || (long)width * height != source.Length)
                throw new ArgumentException("Invalid source pixel dimensions.");
            var core = new float[Size * Size];
            var extent = Size - Padding * 2;
            for (var y = 0; y < extent; ++y)
            for (var x = 0; x < extent; ++x)
            {
                var sx = x * (width - 1f) / (extent - 1);
                var sy = y * (height - 1f) / (extent - 1);
                var x0 = (int)sx;
                var y0 = (int)sy;
                var x1 = Math.Min(width - 1, x0 + 1);
                var y1 = Math.Min(height - 1, y0 + 1);
                var fx = sx - x0;
                var fy = sy - y0;
                var bottom = source[y0 * width + x0].a * (1f - fx) + source[y0 * width + x1].a * fx;
                var top = source[y1 * width + x0].a * (1f - fx) + source[y1 * width + x1].a * fx;
                core[(y + Padding) * Size + x + Padding] = (bottom * (1f - fy) + top * fy) / 255f;
            }
            const int radius = 18;
            const float sigma = 6f;
            var kernel = new float[radius * 2 + 1];
            var sum = 0f;
            for (var i = -radius; i <= radius; ++i)
            {
                var value = (float)Math.Exp(-(i * i) / (2f * sigma * sigma));
                kernel[i + radius] = value;
                sum += value;
            }
            for (var i = 0; i < kernel.Length; ++i) kernel[i] /= sum;
            var horizontal = new float[core.Length];
            var blurred = new float[core.Length];
            for (var y = 0; y < Size; ++y)
            for (var x = 0; x < Size; ++x)
            for (var k = -radius; k <= radius; ++k)
            {
                if (x + k >= 0 && x + k < Size)
                    horizontal[y * Size + x] += core[y * Size + x + k] * kernel[k + radius];
            }
            for (var y = 0; y < Size; ++y)
            for (var x = 0; x < Size; ++x)
            for (var k = -radius; k <= radius; ++k)
            {
                if (y + k >= 0 && y + k < Size)
                    blurred[y * Size + x] += horizontal[(y + k) * Size + x] * kernel[k + radius];
            }
            var output = new Color32[core.Length];
            for (var i = 0; i < output.Length; ++i)
            {
                var rune = core[i];
                var halo = Math.Min(1f, blurred[i] * 1.25f) * (1f - rune);
                var alpha = rune + halo;
                if (alpha <= 0f) continue;
                // Bright pale-blue core over a softer saturated blue halo, straight alpha.
                output[i] = new Color32(ToByte((rune * 0.72f + halo * 0.25f) / alpha),
                    ToByte((rune * 0.9f + halo * 0.65f) / alpha), 255, ToByte(alpha));
            }
            return output;
        }

        private static byte ToByte(float value) => (byte)Math.Max(0, Math.Min(255, (int)(value * 255f + 0.5f)));
    }
}
