using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // Rune mesh UV is the unit XY quad centered at zero. Select opaque
    // texel centers from the actual rune, not the transparent background.
    internal static class TelekinesisRuneBraidGeometry
    {
        internal const int StrandCount = 3;
        internal const int PointCount = 24;
        internal const float GrowSeconds = 0.10f;

        internal static bool FindRoots(Color32[] pixels, int width, int height, Vector3[] roots)
        {
            if (pixels == null || width <= 0 || height <= 0 || pixels.Length != width * height
                || roots == null || roots.Length < StrandCount) return false;
            for (var s = 0; s < StrandCount; s++)
            {
                // Three distributed probes: lower left, upper middle, lower right.
                var u = s == 0 ? 0.18f : s == 1 ? 0.5f : 0.82f;
                var v = s == 1 ? 0.82f : 0.22f;
                var best = float.PositiveInfinity;
                var chosen = Vector3.zero;
                for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    if (pixels[y * width + x].a < 160) continue;
                    var px = (x + 0.5f) / width;
                    var py = (y + 0.5f) / height;
                    var dx = px - u; var dy = py - v;
                    var score = dx * dx + dy * dy;
                    // Avoid selecting the same texel for multiple roots.
                    var point = new Vector3(px - 0.5f, py - 0.5f, 0f);
                    for (var j = 0; j < s; j++)
                        if ((roots[j] - point).sqrMagnitude < 0.0064f) score += 1f;
                    if (score >= best) continue;
                    best = score; chosen = point;
                }
                if (float.IsPositiveInfinity(best) || best >= 1f) return false;
                roots[s] = chosen;
            }
            return true;
        }

        internal static Vector3 Merge(Vector3 center, Vector3 destination, float runeSize)
        {
            var delta = destination - center;
            var distance = delta.magnitude;
            return center + delta.normalized * Mathf.Min(distance * 0.30f,
                Mathf.Clamp(runeSize * 2.1f, 0.20f, 0.85f));
        }

        internal static Vector3 Point(Vector3 root, Vector3 center, Vector3 merge,
            Vector3 side, Vector3 up, float size, int strand, float t, float time)
        {
            if (t <= 0f) return root;
            if (t >= 1f) return merge;
            var axis = merge - center;
            var p1 = root + (root - center) * 0.35f + axis * 0.14f;
            var p2 = merge - axis * 0.28f;
            var inv = 1f - t;
            var p = root * (inv * inv * inv) + p1 * (3f * inv * inv * t)
                + p2 * (3f * inv * t * t) + merge * (t * t * t);
            // Counter-rotating-looking plait, with a taper that vanishes at both
            // endpoints. The final tangent follows the main tether's departure.
            var envelope = Mathf.Sin(Mathf.PI * t);
            envelope *= envelope;
            var phase = strand * (2f * Mathf.PI / StrandCount) + t * 9f - time * 6f;
            return p + (side * Mathf.Cos(phase) + up * Mathf.Sin(phase)) * (size * 0.34f * envelope);
        }
    }
}
