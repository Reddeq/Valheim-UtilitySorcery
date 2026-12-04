using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    // Layered world-space energy whip. Only reads the two visual endpoints.
    internal sealed class TelekinesisEnergyTether : IDisposable
    {
        private const int Count = TelekinesisTetherMotion.PointCount;
        private const int PulseCount = 9;
        internal const float GrabSeconds = 0.18f, ReleaseSeconds = 0.28f, ThrowSeconds = 0.20f;
        private readonly TelekinesisTetherMotion motion = new TelekinesisTetherMotion();
        private readonly Vector3[] curve = new Vector3[Count], main = new Vector3[Count],
            strandA = new Vector3[Count], strandB = new Vector3[Count], pulse = new Vector3[PulseCount];
        private readonly LineRenderer[] lines = new LineRenderer[6];
        private readonly Color[] colors;
        private readonly SorceryParticles particles;
        private readonly Transform parent;
        private GameObject root;
        private bool disposed;
        private Vector3 side = Vector3.right;
        private float visible, intensity, age;
        internal bool HasCurve => motion.Initialized && visible > 0f;

        internal TelekinesisEnergyTether(SorceryParticles particles, Transform parent, AbilityEffectDefinition palette)
        {
            this.particles = particles; this.parent = parent;
            var core = Color.Lerp(Color.white, palette.Primary, 0.16f);
            colors = new[] { palette.Primary, palette.Primary, core,
                Color.Lerp(palette.Primary, Color.white, 0.25f), palette.Secondary, core };
        }

        private bool EnsureRenderers()
        {
            if (root) return true;
            var material = particles.TetherMaterial();
            if (!material) return false;
            root = new GameObject("TelekinesisEnergyTether");
            root.transform.SetParent(parent, false);
            root.layer = parent.gameObject.layer;
            for (var i = 0; i < lines.Length; i++)
            {
                var obj = new GameObject("EnergyLayer" + i);
                obj.layer = root.layer;
                obj.transform.SetParent(root.transform, false);
                var line = obj.AddComponent<LineRenderer>();
                lines[i] = line;
                line.enabled = false;
                line.useWorldSpace = true;
                line.alignment = LineAlignment.View;
                line.textureMode = LineTextureMode.Stretch;
                line.positionCount = i == 5 ? PulseCount : Count;
                line.sharedMaterial = material;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.lightProbeUsage = LightProbeUsage.Off;
                line.reflectionProbeUsage = ReflectionProbeUsage.Off;
                line.numCapVertices = 2;
                line.sortingOrder = i;
                line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.38f),
                    new Keyframe(0.15f, 1f), new Keyframe(0.82f, 0.9f), new Keyframe(1f, 0.35f));
            }
            return true;
        }

        internal void Hold(Vector3 origin, Vector3 destination, float dt, float elapsed, float amount, float width)
        {
            if (!TelekinesisTetherMotion.Valid(origin, destination))
            { motion.Reset(); Hide(); return; }
            motion.Step(origin, destination, dt);
            age = elapsed;
            visible = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / GrabSeconds));
            intensity = amount;
            if (amount <= 0f || visible <= 0f) { Hide(); return; }
            BuildCurve(elapsed, width);
            Draw(width, 1f, false, 0f);
        }

        // Do not chase the thrown Rigidbody or a destroyed target. Retract or
        // discharge the last visible shape in world space; the projectile has its own trail.
        internal void Retire(float elapsed, bool thrown, float amount, float width)
        {
            if (!HasCurve || amount <= 0f) { Hide(); return; }
            var duration = thrown ? ThrowSeconds : ReleaseSeconds;
            var t = Mathf.Clamp01(elapsed / duration);
            if (t >= 1f) { Hide(); return; }
            intensity = amount;
            Draw(width, 1f - t, thrown, t);
        }

        private void BuildCurve(float time, float width)
        {
            var axis = (motion.Point(Count - 1) - motion.Point(0)).normalized;
            var projected = side - axis * Vector3.Dot(side, axis);
            if (projected.sqrMagnitude < 0.001f)
                projected = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up);
            if (projected.sqrMagnitude > 0.001f) side = projected.normalized;
            var up = Vector3.Cross(axis, side).normalized;
            for (var i = 0; i < Count; i++)
            {
                var t = i / (float)(Count - 1);
                var taper = Mathf.Sin(t * Mathf.PI);
                var phase = t * 17f - time * 6f;
                curve[i] = motion.Point(i) + (side * Mathf.Sin(phase) + up * Mathf.Cos(phase * 0.81f))
                    * (0.055f * width * taper);
            }
            curve[0] = motion.Point(0); curve[Count - 1] = motion.Point(Count - 1);
        }

        internal Vector3 Sample(float t)
        {
            var index = Mathf.Clamp01(t) * (Count - 1);
            var i = Mathf.Min(Count - 2, Mathf.FloorToInt(index));
            return Vector3.Lerp(curve[i], curve[i + 1], index - i);
        }

        private void Draw(float width, float fade, bool thrown, float retire)
        {
            if (!EnsureRenderers()) return;
            var span = visible * (thrown ? 1f : 1f - retire);
            var alpha = Mathf.Clamp01(intensity * fade);
            if (span < 0.001f || alpha <= 0f) { Hide(false); return; }
            var axis = (curve[Count - 1] - curve[0]).normalized;
            var up = Vector3.Cross(axis, side).normalized;
            for (var i = 0; i < Count; i++)
            {
                var f = i / (float)(Count - 1);
                var t = f * span;
                var p = Sample(t);
                var envelope = Mathf.Sin(Mathf.PI * f);
                var phase = t * 28f - (age + retire * 0.25f) * 8f;
                var twist = (side * Mathf.Sin(phase) + up * Mathf.Cos(phase)) * (0.105f * width * envelope);
                main[i] = p; strandA[i] = p + twist; strandB[i] = p - twist;
            }
            var flash = thrown ? 1f + 0.55f * (1f - retire) : 1f + 0.10f * Mathf.Sin(age * 5f);
            Layer(0, main, 0.32f * width * flash, 0.20f * alpha);
            Layer(1, main, 0.16f * width * flash, 0.70f * alpha);
            Layer(2, main, 0.065f * width * flash, 0.98f * alpha);
            Layer(3, strandA, 0.038f * width, 0.85f * alpha);
            Layer(4, strandB, 0.029f * width, 0.70f * alpha);
            var head = thrown ? retire * 1.24f : Mathf.Repeat(age * 0.85f, 1.24f);
            var from = Mathf.Max(0f, head - 0.24f);
            var to = Mathf.Min(span, head);
            if (to <= from) { lines[5].enabled = false; return; }
            for (var i = 0; i < PulseCount; i++) pulse[i] = Sample(Mathf.Lerp(from, to, i / (float)(PulseCount - 1)));
            Layer(5, pulse, 0.13f * width, 0.90f * alpha);
        }

        private void Layer(int i, Vector3[] points, float width, float alpha)
        {
            var line = lines[i];
            var color = colors[i]; color.a = alpha;
            line.startColor = color; line.endColor = color;
            line.widthMultiplier = width;
            line.SetPositions(points);
            line.enabled = true;
        }

        internal float VisibleFraction => visible;
        internal void Hide(bool clear = true)
        {
            if (clear) visible = 0f;
            foreach (var line in lines) if (line) line.enabled = false;
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Hide();
            if (root) UnityEngine.Object.Destroy(root);
            root = null;
        }
    }
}
