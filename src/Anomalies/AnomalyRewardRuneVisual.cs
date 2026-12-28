using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // A private depth-tested floating rune stone, without physics or networking.
    internal sealed class AnomalyRewardRuneVisual : IDisposable
    {
        private const float GlyphSize = .49f;
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly Transform parent;
        private readonly ManualLogSource log;
        private readonly Sprite sprite;
        private readonly Color tint;
        private readonly float phase;
        private readonly int index;
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private readonly List<MeshRenderer> parts = new List<MeshRenderer>();
        private GameObject actor;
        private Mesh glyphMesh;
        private AnomalyRewardStone stone;
        private Material glyphMat, glyphCoreMat;
        private MeshRenderer carved, symbol;
        private Quaternion facingRotation;
        private bool hasFacing;
        private bool disposed, unavailable;
        private float hoverAmount;

        internal Vector3 Position { get; private set; }
        internal bool Visible => actor && actor.activeInHierarchy;

        internal AnomalyRewardRuneVisual(Transform parent, ManualLogSource log, Sprite sprite, Color tint, int index)
        {
            this.parent = parent;
            this.log = log;
            this.sprite = sprite;
            this.tint = new Color(Mathf.Clamp01(tint.r), Mathf.Clamp01(tint.g), Mathf.Clamp01(tint.b), 1f);
            // Distinct deterministic phases make neighboring choices float
            // independently without consuming the game's random generator.
            this.index=index;
            phase = index * 2.37f;
        }

        internal void Tick(Vector3 basePosition, float age, bool hovered, bool reduced)
        {
            if (disposed) return;
            float t = float.IsNaN(age) || float.IsInfinity(age) ? 0f : Mathf.Max(0f, age);
            float motion = reduced ? .28f : 1f;
            Position = basePosition + Vector3.up * motion * (.075f * Mathf.Sin(t * 1.62f + phase)
                + .024f * Mathf.Sin(t * .81f + phase * .7f));
            if (unavailable || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || (ZNet.instance && ZNet.instance.IsDedicated())) return;
            var camera = Utils.GetMainCamera();
            if (!camera)
            {
                if (actor) actor.SetActive(false);
                return;
            }
            int layer = VisibleLayer(camera.cullingMask);
            if (layer < 0)
            {
                if (actor) actor.SetActive(false);
                return;
            }
            try
            {
                if (!actor) Build();
                if (actor.layer != layer)
                {
                    actor.layer = layer;
                    foreach (var renderer in parts) renderer.gameObject.layer = layer;
                }

                float reveal = Ease(t / .70f);
                // A real upright slab: yaw only toward the viewer at a
                // limited rate, not a camera-aligned billboard. Slow tilt
                // exposes the broken sides and back as it floats.
                Vector3 facing = camera.transform.position - Position; facing.y=0f;
                if(facing.sqrMagnitude<.0001f) { facing=-camera.transform.forward; facing.y=0f; }
                if(facing.sqrMagnitude<.0001f)facing=Vector3.forward;
                var desired=Quaternion.LookRotation(facing.normalized,Vector3.up);
                if(!hasFacing){facingRotation=desired;hasFacing=true;}
                else facingRotation=Quaternion.RotateTowards(facingRotation,desired,90f*Mathf.Max(0f,Time.unscaledDeltaTime));
                actor.transform.SetPositionAndRotation(Position,facingRotation*Quaternion.Euler(
                    4.5f*motion*Mathf.Sin(t*.83f+phase),
                    12f*motion*Mathf.Sin(t*.66f+phase),
                    (index%2==0?-4f:3f)+3.5f*motion*Mathf.Sin(t*.73f+phase)));
                actor.transform.localScale=Vector3.one*Mathf.Lerp(.70f,1f,reveal);
                hoverAmount=Mathf.Lerp(hoverAmount,hovered?1f:0f,
                    1f-Mathf.Exp(-Mathf.Max(0f,Time.unscaledDeltaTime)*11f));
                // One inscription, not stacked copies or orbit rings. A dark
                // wider cut beneath the colored core suggests engraved depth.
                Paint(carved,new Color(.035f,.038f,.04f),.88f*reveal);
                float shimmer=1f+.035f*motion*Mathf.Sin(t*2.7f+phase);
                Paint(symbol,Color.Lerp(tint,Color.white,.20f+.15f*hoverAmount),
                    Mathf.Clamp01(reveal*(.86f+.14f*hoverAmount)*shimmer));
                if (!actor.activeSelf) actor.SetActive(true);
            }
            catch (Exception error)
            {
                // Optional presentation failure must not block accepting a
                // gameplay reward. Latch it once rather than rebuilding each frame.
                ReleaseResources();
                unavailable = true;
                log?.LogWarning("[AnomalyReward] Rune apparition unavailable: " + error.Message);
            }
        }

        private static float Ease(float value)
        {
            float x = Mathf.Clamp01(value);
            return x*x*(3f-2f*x);
        }

        private static int VisibleLayer(int mask)
        {
            if ((mask & 1) != 0) return 0;
            int character = LayerMask.NameToLayer("character");
            return character >= 0 && (mask & (1 << character)) != 0 ? character : -1;
        }

        private void Build()
        {
            var native = Canvas.GetDefaultCanvasMaterial();
            if (!native || !native.shader || !native.shader.isSupported
                || !native.HasProperty("_MainTex") || !native.HasProperty("_Color"))
                throw new InvalidOperationException("Native transparent world shader unavailable.");
            actor = new GameObject("Private anomaly reward rune");
            actor.SetActive(false);
            if (parent) actor.transform.SetParent(parent, false);

            stone=new AnomalyRewardStone(index);
            var body=Part("Weathered rune stone",stone.Mesh,stone.Material);
            body.receiveShadows=true;
            body.lightProbeUsage=LightProbeUsage.BlendProbes;
            Texture symbolTexture;
            if (sprite && sprite.texture)
            {
                // Reuse the Sprite's actual source mesh and atlas UVs. Trance
                // textures are normally unreadable; no copy or GPU readback.
                glyphMesh = CreateGlyph(sprite);
                symbolTexture = sprite.texture;
            }
            else
            {
                // A rare missing optional image still leaves a small pickable
                // visual marker. It does not pretend to be a particular ability.
                glyphMesh = CreateFallbackGlyph();
                symbolTexture = Texture2D.whiteTexture;
                log?.LogWarning("[AnomalyReward] Rune sprite missing; using neutral sigil.");
            }
            glyphMat=CreateMaterial(native,symbolTexture,3001,"US engraved shadow");
            glyphCoreMat=CreateMaterial(native,symbolTexture,3002,"US colored inscription");
            carved=Part("Recess of carved rune",glyphMesh,glyphMat);
            carved.transform.localPosition=new Vector3(0f,0f,AnomalyRewardStone.FaceDepth+.002f);
            carved.transform.localScale=Vector3.one*1.065f;
            symbol=Part("Canonical carved rune",glyphMesh,glyphCoreMat);
            symbol.transform.localPosition=new Vector3(0f,0f,AnomalyRewardStone.FaceDepth+.004f);
        }
        private static Material CreateMaterial(Material native, Texture texture, int queue, string name)
        {
            var result = new Material(native) { name = name, mainTexture = texture, color = Color.white, renderQueue = queue };
            // Same native transparent shader/depth mode as the Mark, resource
            // halos and the anomaly rift. Solids still occlude the whole effect.
            result.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
            result.DisableKeyword("UNITY_UI_CLIP_RECT");
            result.DisableKeyword("UNITY_UI_ALPHACLIP");
            return result;
        }

        private MeshRenderer Part(string name, Mesh mesh, Material material)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(actor.transform, false);
            obj.layer = actor.layer;
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            parts.Add(renderer);
            return renderer;
        }

        private void Paint(MeshRenderer renderer, Color color, float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            properties.SetColor(ColorId, color);
            renderer.SetPropertyBlock(properties);
        }

        private static Mesh CreateGlyph(Sprite sprite)
        {
            Vector2[] source = sprite.vertices, uv = sprite.uv;
            ushort[] indices = sprite.triangles;
            if (source.Length < 3 || source.Length != uv.Length || indices.Length < 3 || indices.Length % 3 != 0)
                throw new InvalidOperationException("Invalid reward Sprite mesh.");
            Vector2 min = source[0], max = source[0];
            foreach (var point in source)
            {
                min = Vector2.Min(min, point); max = Vector2.Max(max, point);
            }
            var extent = max - min;
            var center = (max + min) * .5f;
            float scale = GlyphSize / Mathf.Max(.0001f, Mathf.Max(extent.x, extent.y));
            var vertices = new Vector3[source.Length];
            var colors = new Color[source.Length];
            var triangles = new int[indices.Length];
            for (int i = 0; i < source.Length; i++)
            {
                var point = (source[i] - center) * scale;
                // The apparition faces toward the camera, so its local +X
                // points screen-left. Keep the source UVs (including atlas
                // packing) and flip only the glyph geometry into screen-right.
                vertices[i] = new Vector3(-point.x, point.y, 0f);
                colors[i] = Color.white;
            }
            // Reflection reverses winding; retain the original front face.
            for (int i = 0; i < indices.Length; i += 3)
            {
                triangles[i] = indices[i];
                triangles[i + 1] = indices[i + 2];
                triangles[i + 2] = indices[i + 1];
            }
            return MeshFor("US reward canonical Sprite", vertices, uv, colors, triangles);
        }

        // The circular parts are real bevel-free strips with tapered ends,
        // edge-graded alpha and gaps at asymmetric angles. They never require
        // a ring image or a Unity LineRenderer with game-wide shader changes.
        private sealed class Wire
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Color> colors = new List<Color>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly List<int> triangles = new List<int>();

            private void Add(Vector2 p, float alpha)
            {
                vertices.Add(new Vector3(p.x, p.y, 0f));
                colors.Add(new Color(1f, 1f, 1f, alpha));
                uv.Add(new Vector2(.5f,.5f));
            }

            internal void Stroke(Vector2 a, Vector2 b, float width, float alpha = 1f)
            {
                var tangent = (b-a).normalized;
                var side = new Vector2(-tangent.y,tangent.x) * width * .5f;
                int first = vertices.Count;
                Add(a-side, alpha); Add(b-side, alpha); Add(b+side, alpha); Add(a+side, alpha);
                triangles.Add(first); triangles.Add(first+1); triangles.Add(first+2);
                triangles.Add(first); triangles.Add(first+2); triangles.Add(first+3);
            }

            internal void Diamond(Vector2 center, float size, float angle, float width)
            {
                float a = angle * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(a),Mathf.Sin(a)) * size;
                var side = new Vector2(-dir.y,dir.x)*.64f;
                Stroke(center+dir,center+side,width);
                Stroke(center+side,center-dir,width);
                Stroke(center-dir,center-side,width);
                Stroke(center-side,center+dir,width);
            }

            internal Mesh Finish(string name)
                => MeshFor(name, vertices.ToArray(), uv.ToArray(), colors.ToArray(), triangles.ToArray());
        }

        private static Mesh CreateFallbackGlyph()
        {
            var wire = new Wire();
            wire.Diamond(Vector2.zero, .235f, 90f, .020f);
            wire.Stroke(Vector2.down*.19f, Vector2.up*.19f, .018f);
            return wire.Finish("US reward neutral fallback");
        }

        private static Mesh MeshFor(string name, Vector3[] vertices, Vector2[] uv, Color[] colors, int[] indices)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = vertices; mesh.uv = uv; mesh.colors = colors; mesh.triangles = indices;
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        private void ReleaseResources()
        {
            if (actor) { actor.SetActive(false); Object.Destroy(actor); }
            actor = null; parts.Clear();
            if(glyphMesh)Object.Destroy(glyphMesh);
            if(glyphMat)Object.Destroy(glyphMat);
            if(glyphCoreMat)Object.Destroy(glyphCoreMat);
            stone?.Dispose();stone=null;
            glyphMesh=null;glyphMat=glyphCoreMat=null;
            carved=symbol=null;hasFacing=false;
            properties.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ReleaseResources();
        }
    }
}
