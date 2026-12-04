using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    internal sealed class TelekinesisRuneBraid : IDisposable
    {
        private const int Strands = TelekinesisRuneBraidGeometry.StrandCount;
        private const int Count = TelekinesisRuneBraidGeometry.PointCount;
        private readonly SorceryParticles particles;
        private readonly Transform parent;
        private readonly Color core, halo;
        private readonly LineRenderer[] lines = new LineRenderer[Strands * 2];
        private readonly Vector3[][] points = new Vector3[Strands][];
        private readonly Vector3[] roots = new Vector3[Strands];
        private GameObject root;
        private Vector3 side = Vector3.right, up, center, merge;
        private float size, lastAge, lastWidth, lastAlpha, span;
        private bool drawn, disposed;
        internal Vector3[] Roots => roots;

        internal TelekinesisRuneBraid(SorceryParticles particles, Transform parent, AbilityEffectDefinition palette)
        {
            this.particles = particles; this.parent = parent;
            core = Color.Lerp(Color.white, palette.Primary, 0.24f); halo = palette.Primary;
            for (var i = 0; i < Strands; i++) points[i] = new Vector3[Count];
        }

        private bool EnsureRenderers()
        {
            if (root) return true;
            var material = particles.TetherMaterial();
            if (!material) return false;
            root = new GameObject("TelekinesisRuneBraid");
            root.layer = parent.gameObject.layer;
            root.transform.SetParent(parent, false);
            for (var i = 0; i < lines.Length; i++)
            {
                var obj = new GameObject("RuneThread" + i);
                obj.layer = root.layer;
                obj.transform.SetParent(root.transform, false);
                var line = obj.AddComponent<LineRenderer>();
                lines[i] = line;
                line.enabled = false; line.useWorldSpace = true;
                line.alignment = LineAlignment.View; line.textureMode = LineTextureMode.Stretch;
                line.positionCount = Count; line.sharedMaterial = material;
                line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
                line.lightProbeUsage = LightProbeUsage.Off; line.reflectionProbeUsage = ReflectionProbeUsage.Off;
                line.numCapVertices = 2; line.sortingOrder = 2 + i % 2;
                line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.40f),
                    new Keyframe(0.20f, 0.85f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0.55f));
            }
            return true;
        }

        internal Vector3 Hold(Vector3 runeCenter, Vector3 destination, float runeSize, float elapsed, float amount, float width)
        {
            if (!TelekinesisTetherMotion.Valid(runeCenter, destination) || amount <= 0f
                || runeSize < 0.001f || float.IsNaN(runeSize) || float.IsInfinity(runeSize)
                || (destination - runeCenter).sqrMagnitude < 0.0025f)
            { Hide(); return runeCenter; }
            center = runeCenter; size = runeSize;
            merge = TelekinesisRuneBraidGeometry.Merge(center, destination, size);
            var axis = (merge - center).normalized;
            var projected = side - axis * Vector3.Dot(side, axis);
            if (projected.sqrMagnitude < 0.001f)
                projected = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up);
            side = projected.normalized;
            up = Vector3.Cross(axis, side).normalized;
            span = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / TelekinesisRuneBraidGeometry.GrowSeconds));
            lastAge = elapsed;
            lastWidth = Mathf.Clamp(size * 0.085f, 0.012f, 0.032f) * width;
            lastAlpha = Mathf.Clamp01(amount);
            if (!Draw(span, lastAlpha, elapsed, lastWidth)) return runeCenter;
            // Keep the main line attached to the growing braid instead of
            // leaving an empty gap during the initial tenth of a second.
            return Vector3.Lerp(center, merge, span);
        }

        private bool Draw(float progress, float alpha, float age, float width)
        {
            if (progress < 0.001f || alpha <= 0f || !EnsureRenderers()) { Hide(); return false; }
            for (var s = 0; s < Strands; s++)
            {
                var path = points[s];
                for (var i = 0; i < Count; i++)
                {
                    var t = i / (Count - 1f);
                    // Grow the whole braid from the glyph toward the shared live
                    // junction. At every instant all three endpoints coincide.
                    var p = TelekinesisRuneBraidGeometry.Point(roots[s], center, merge,
                        side, up, size, s, t, age);
                    path[i] = Vector3.Lerp(Vector3.Lerp(roots[s], center, t), p, progress);
                }
                var pulse = 0.90f + 0.10f * Mathf.Sin(age * 7f - s * 2f);
                Layer(lines[s * 2], path, halo, width * 2.7f, alpha * 0.24f * pulse);
                Layer(lines[s * 2 + 1], path, core, width, alpha * 0.92f * pulse);
            }
            drawn = true;
            return true;
        }

        private static void Layer(LineRenderer line, Vector3[] path, Color color, float width, float alpha)
        {
            color.a = alpha; line.startColor = color; line.endColor = color;
            line.widthMultiplier = width; line.SetPositions(path); line.enabled = true;
        }

        internal void Retire(float elapsed, bool thrown, float amount)
        {
            if (!drawn || amount <= 0f) { Hide(); return; }
            var duration = thrown ? TelekinesisEnergyTether.ThrowSeconds : TelekinesisEnergyTether.ReleaseSeconds;
            var t = Mathf.Clamp01(elapsed / duration);
            if (t >= 1f) { Hide(); return; }
            // The main tether retires at the last junction; preserve that
            // connection while the root threads fade, rather than snapping it.
            Draw(span, lastAlpha * Mathf.Clamp01(amount) * (1f - t), lastAge + elapsed,
                lastWidth * (thrown ? 1f + 0.45f * (1f - t) : 1f));
        }

        internal void Hide()
        {
            drawn = false;
            foreach (var line in lines) if (line) line.enabled = false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true; Hide();
            if (root) UnityEngine.Object.Destroy(root);
            root = null;
        }
    }
}
