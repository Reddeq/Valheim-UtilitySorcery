using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    // Cosmetic wrapping anchored in the held body's rotation frame. Uses
    // renderer bounds, not cloned meshes or physics forces. Shared tether material.
    internal sealed class TelekinesisObjectWrap : IDisposable
    {
        private const int Strands = TelekinesisWrapGeometry.StrandCount, Count = TelekinesisWrapGeometry.PointCount;
        private const float GrowSeconds = 0.34f, ReleaseSeconds = 0.24f, ThrowSeconds = 0.16f;
        private readonly Rigidbody body;
        private readonly Transform parent;
        private readonly SorceryParticles particles;
        private readonly Renderer[] renderers;
        private readonly Collider[] colliders;
        private readonly LineRenderer[] lines = new LineRenderer[Strands * 2];
        private readonly Vector3[][] points = new Vector3[Strands][];
        private readonly Color core, halo;
        private GameObject root;
        private Vector3 center, radii, contact, axis, worldContact;
        private Quaternion rotation;
        private Vector3 position;
        private bool hasBounds, hasContact, drawn, disposed;
        private float nextBounds, growth, lastAge, lastAlpha, lastWidth;

        internal TelekinesisObjectWrap(Rigidbody body, SorceryParticles particles, Transform parent, AbilityEffectDefinition palette)
        {
            this.body = body; this.particles = particles; this.parent = parent;
            core = Color.Lerp(Color.white, palette.Primary, 0.42f);
            halo = palette.Primary;
            renderers = body.GetComponentsInChildren<Renderer>(true);
            colliders = body.GetComponentsInChildren<Collider>(true);
            for (var i = 0; i < Strands; i++) points[i] = new Vector3[Count];
        }

        // The hand uses a small anatomical envelope instead of a Rigidbody's mesh bounds.
        internal TelekinesisObjectWrap(SorceryParticles particles, Transform parent, Color color)
        {
            this.particles = particles; this.parent = parent;
            core = Color.Lerp(Color.white, color, 0.42f); halo = color;
            renderers = Array.Empty<Renderer>(); colliders = Array.Empty<Collider>();
            for (var i = 0; i < Strands; i++) points[i] = new Vector3[Count];
        }

        internal void HoldRecallHand(Transform hand, float elapsed, float amount, float width)
        {
            if (!hand) { Hide(); return; }
            // Follow the animated wrist and find the nearest useful upstream bone.
            // Attachment points can be coincident with the hand bone itself.
            position = hand.position;
            var along = hand.up;
            for (var bone = hand.parent; bone; bone = bone.parent)
            {
                var offset = bone.position - position;
                if (offset.sqrMagnitude < 0.01f) continue;
                if (offset.sqrMagnitude <= 0.36f) along = offset.normalized;
                break;
            }
            var forward = Vector3.ProjectOnPlane(hand.forward, along);
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.ProjectOnPlane(hand.right, along);
            rotation = Quaternion.LookRotation(forward.normalized, along);
            center = new Vector3(0f, 0.075f, 0f);
            radii = new Vector3(0.095f, 0.19f, 0.095f);
            axis = Vector3.up; contact = Vector3.forward;
            worldContact = position + rotation * (center + TelekinesisWrapGeometry.Surface(contact, radii));
            hasContact = true;
            HoldRecall(elapsed, amount, width * 0.65f);
        }

        internal void HoldRecallWeapon(Vector3 casterOrigin, float elapsed, float amount, float width)
        {
            if (!body) { Hide(); return; }
            Anchor(casterOrigin, Time.time);
            HoldRecall(elapsed, amount, width);
        }

        private void HoldRecall(float elapsed, float amount, float width)
        {
            if (!hasContact || amount <= 0f) { Hide(); return; }
            // Recall can be over in a fraction of a second. Start visibly wound,
            // with no grab/tether delay, then tighten the strands in 0.10 s.
            var t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.10f));
            growth = Mathf.Lerp(0.45f, 1f, t);
            lastAge = elapsed; lastAlpha = Mathf.Clamp01(amount) * Mathf.Lerp(0.75f, 1f, t);
            lastWidth = Mathf.Clamp(Mathf.Min(radii.x, Mathf.Min(radii.y, radii.z)) * 0.13f, 0.018f, 0.055f) * width;
            Draw(growth, lastAlpha, lastAge, lastWidth);
        }

        private bool Owned(Transform source)
        {
            for (var node = source; node; node = node.parent)
            {
                if (node == body.transform) return true;
                if (node.GetComponent<Character>() || node.GetComponent<ZNetView>() || node.GetComponent<ItemDrop>()) return false;
            }
            return false;
        }

        private void AddBounds(Bounds bounds, Matrix4x4 matrix, Quaternion inverse, ref Bounds total, ref bool any)
        {
            for (var i = 0; i < 8; i++)
            {
                var sign = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                var p = inverse * (matrix.MultiplyPoint3x4(bounds.center + Vector3.Scale(bounds.extents, sign)) - position);
                if (!TelekinesisTetherMotion.Valid(Vector3.zero, p)) continue;
                if (!any) { total = new Bounds(p, Vector3.zero); any = true; }
                else total.Encapsulate(p);
            }
        }

        private void RefreshBounds(float now)
        {
            if (now < nextBounds && hasBounds) return;
            nextBounds = now + 0.35f;
            var total = new Bounds(); var any = false;
            var inverse = Quaternion.Inverse(rotation);
            foreach (var renderer in renderers)
            {
                if (!renderer || !renderer.enabled || renderer.forceRenderingOff
                    || !renderer.gameObject.activeInHierarchy || !Owned(renderer.transform)) continue;
                if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh)
                    AddBounds(skin.localBounds, skin.localToWorldMatrix, inverse, ref total, ref any);
                else if (renderer is MeshRenderer)
                {
                    var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh) AddBounds(mesh.bounds, renderer.localToWorldMatrix, inverse, ref total, ref any);
                }
            }
            if (!any)
                foreach (var collider in colliders)
                {
                    if (!collider || !collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy
                        || !Owned(collider.transform)) continue;
                    AddBounds(collider.bounds, Matrix4x4.identity, inverse, ref total, ref any);
                }
            if (!any)
            {
                total = new Bounds(inverse * (body.worldCenterOfMass - position), Vector3.one * 0.3f);
            }
            center = total.center;
            radii = TelekinesisWrapGeometry.Radii(total.extents);
            if (!hasContact) axis = TelekinesisWrapGeometry.LongAxis(radii);
            hasBounds = true;
        }

        // Select the contact once, in body space: rotating the object rotates its
        // binding with it. The tether itself terminates at the shared strand root.
        internal Vector3 Anchor(Vector3 casterOrigin, float now)
        {
            if (!body) return casterOrigin;
            position = body.transform.position;
            rotation = body.transform.rotation;
            RefreshBounds(now);
            if (!hasContact)
            {
                contact = TelekinesisWrapGeometry.ContactDirection(
                    Quaternion.Inverse(rotation) * (casterOrigin - position) - center, radii);
                hasContact = true;
            }
            worldContact = position + rotation * (center + TelekinesisWrapGeometry.Surface(contact, radii));
            return worldContact;
        }

        private bool EnsureRenderers()
        {
            if (root) return true;
            var material = particles.TetherMaterial();
            if (!material) return false;
            root = new GameObject("TelekinesisObjectWrap");
            root.layer = parent.gameObject.layer;
            root.transform.SetParent(parent, false);
            for (var i = 0; i < lines.Length; i++)
            {
                var obj = new GameObject("WrapStrand" + i);
                obj.layer = root.layer;
                obj.transform.SetParent(root.transform, false);
                var line = obj.AddComponent<LineRenderer>();
                lines[i] = line;
                line.enabled = false; line.useWorldSpace = true;
                line.alignment = LineAlignment.View; line.textureMode = LineTextureMode.Stretch;
                line.positionCount = Count; line.sharedMaterial = material;
                line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
                line.lightProbeUsage = LightProbeUsage.Off; line.reflectionProbeUsage = ReflectionProbeUsage.Off;
                line.numCapVertices = 2; line.sortingOrder = 6 + i % 2;
                line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.8f), new Keyframe(0.13f, 1f),
                    new Keyframe(0.78f, 0.85f), new Keyframe(1f, 0.04f));
            }
            return true;
        }

        internal void Hold(float elapsed, float amount, float width)
        {
            if (!hasContact || amount <= 0f) { Hide(); return; }
            var t = Mathf.Clamp01((elapsed - TelekinesisEnergyTether.GrabSeconds) / GrowSeconds);
            growth = Mathf.SmoothStep(0f, 1f, t);
            if (growth < 0.001f) { Hide(); return; }
            lastAge = elapsed;
            lastAlpha = Mathf.Clamp01(amount) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 4f));
            // Thin strands stay proportionate on small objects and do not become
            // giant bands on ships; the main tether keeps its existing width.
            lastWidth = Mathf.Clamp(Mathf.Min(radii.x, Mathf.Min(radii.y, radii.z)) * 0.13f, 0.018f, 0.055f)
                * width;
            Draw(growth, lastAlpha, lastAge, lastWidth);
        }

        private void Draw(float span, float alpha, float age, float width)
        {
            if (span < 0.001f || alpha <= 0f || !EnsureRenderers()) { Hide(); return; }
            for (var s = 0; s < Strands; s++)
            {
                var path = points[s];
                for (var i = 0; i < Count; i++)
                {
                    var t = span * i / (Count - 1f);
                    var direction = TelekinesisWrapGeometry.StrandDirection(contact, axis, s, t, age);
                    path[i] = position + rotation * (center + TelekinesisWrapGeometry.Surface(direction, radii));
                }
                path[0] = worldContact;
                var pulse = 0.83f + 0.17f * Mathf.Sin(age * 5f - s * 2f);
                Layer(lines[s * 2], path, halo, width * 2.8f, alpha * 0.24f * pulse);
                Layer(lines[s * 2 + 1], path, core, width, alpha * 0.95f * pulse);
            }
            drawn = true;
        }

        private static void Layer(LineRenderer line, Vector3[] path, Color color, float width, float alpha)
        {
            color.a = alpha; line.startColor = color; line.endColor = color;
            line.widthMultiplier = width; line.SetPositions(path); line.enabled = true;
        }

        // Use the last world pose on retirement, even if the body disappears.
        // On release the winding retracts; on throw it flashes and dissolves.
        internal void Retire(float elapsed, bool thrown, float amount)
        {
            if (!drawn || amount <= 0f) { Hide(); return; }
            var t = Mathf.Clamp01(elapsed / (thrown ? ThrowSeconds : ReleaseSeconds));
            if (t >= 1f) { Hide(); return; }
            Draw(growth * (thrown ? 1f : 1f - t), lastAlpha * (1f - t) * Mathf.Clamp01(amount),
                lastAge + elapsed, lastWidth * (thrown ? 1f + 0.4f * (1f - t) : 1f));
        }

        internal void Burst(ParticleSystem system)
        {
            if (!drawn || !system) return;
            for (var s = 0; s < Strands; s++)
                for (var i = 8; i < Count; i += 12)
                {
                    var p = points[s][i];
                    var outward = (p - (position + rotation * center)).normalized;
                    SorceryParticles.Emit(system, p, outward * 0.9f + particles.RandomDirection() * 0.4f,
                        core, particles.RandomFloat(0.16f, 0.3f), lastWidth);
                }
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
