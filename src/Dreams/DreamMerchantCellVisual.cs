using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Dreams
{
    // One shared mesh/material per display; cells contain renderers only.
    internal sealed class DreamMerchantCellVisual : IDisposable
    {
        internal const int Segments = 64;
        internal const float OuterRadius = 1.12f;
        private readonly Mesh mesh;
        private readonly Material material;
        private readonly float spacing;
        private bool disposed;
        internal DreamMerchantCellVisual(float spacing)
        {
            this.spacing = spacing;
            var native = Canvas.GetDefaultCanvasMaterial();
            if (!native || !native.shader || !native.shader.isSupported || !native.HasProperty("_Color"))
                throw new InvalidOperationException("Merchant cell transparent shader unavailable.");
            try
            {
                // Reuse Valheim's retained transparent unlit shader, including
                // world depth testing: halos must not show through room walls.
                material = new Material(native) { name = "Dream merchant cells", mainTexture = Texture2D.whiteTexture,
                    color = Color.white, renderQueue = 3000 };
                material.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
                material.DisableKeyword("UNITY_UI_CLIP_RECT"); material.DisableKeyword("UNITY_UI_ALPHACLIP");
                var data = Geometry();
                mesh = new Mesh { name = "Dream merchant cell", vertices = data.vertices, uv = data.uv,
                    colors = data.colors, triangles = data.triangles };
                mesh.RecalculateBounds();
            }
            catch { Dispose(); throw; }
        }
        internal static float Scale(float spacing, float hover, float fade)
            => spacing * .43f * (1 + .035f * Math.Max(0, Math.Min(1, hover))) * (1 - Math.Max(0, Math.Min(1, fade)));
        internal static Color Tint(float hover, float fade)
        {
            float t = Math.Max(0, Math.Min(1, hover)), alpha = 1 - Math.Max(0, Math.Min(1, fade));
            return new Color(.22f + .18f * t, .65f + .5f * t, .9f + .5f * t, (.65f + .25f * t) * alpha);
        }
        internal static (Vector3[] vertices, Vector2[] uv, Color[] colors, int[] triangles) Geometry()
        {
            // A faint filled centre, bright rim and soft outer falloff in one draw.
            var radii = new[] { 0f, .8f, .9f, .96f, 1f, OuterRadius };
            var opacity = new[] { .035f, .035f, .1f, .6f, .2f, 0f };
            var vertices = new Vector3[radii.Length * Segments]; var uv = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length]; var triangles = new int[(radii.Length - 1) * Segments * 6];
            for (int ring = 0; ring < radii.Length; ring++) for (int segment = 0; segment < Segments; segment++)
            {
                int i = ring * Segments + segment; double angle = segment * 2 * Math.PI / Segments;
                var p = new Vector3((float)Math.Cos(angle) * radii[ring], (float)Math.Sin(angle) * radii[ring], 0);
                vertices[i] = p; uv[i] = new Vector2(.5f + p.x * .5f, .5f + p.y * .5f);
                colors[i] = new Color(1, 1, 1, opacity[ring]);
                if (ring == 0) continue;
                int next = ring * Segments + (segment + 1) % Segments, previous = i - Segments;
                int offset = ((ring - 1) * Segments + segment) * 6;
                triangles[offset] = previous; triangles[offset + 1] = i; triangles[offset + 2] = next;
                triangles[offset + 3] = previous; triangles[offset + 4] = next; triangles[offset + 5] = next - Segments;
            }
            return (vertices, uv, colors, triangles);
        }
        internal View Create(Transform anchor)
        {
            var root = new GameObject("Offer halo"); root.layer = anchor.gameObject.layer;
            root.transform.SetParent(anchor, false);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return new View(anchor, renderer, spacing);
        }
        internal sealed class View
        {
            private readonly Transform anchor;
            private readonly MeshRenderer renderer;
            private readonly float spacing;
            private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
            private float lastHover = -1, lastFade = -1;
            internal View(Transform anchor, MeshRenderer renderer, float spacing)
            { this.anchor = anchor; this.renderer = renderer; this.spacing = spacing; }
            internal void Apply(Camera camera, float hover, float fade)
            {
                if (!renderer) return;
                var target = renderer.transform;
                var behind = camera ? (anchor.position - camera.transform.position).normalized : -anchor.forward;
                target.position = anchor.position + behind * .16f;
                target.rotation = camera ? camera.transform.rotation : anchor.rotation;
                target.localScale = Vector3.one * Scale(spacing, hover, fade);
                if (hover == lastHover && fade == lastFade) return;
                lastHover = hover; lastFade = fade;
                properties.SetColor("_Color", Tint(hover, fade)); renderer.SetPropertyBlock(properties);
            }
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            if (mesh) UnityEngine.Object.Destroy(mesh);
            if (material) UnityEngine.Object.Destroy(material);
        }
    }
}
