using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // A private, depth-tested apparition: the original reward symbol is the
    // bright solid center of a small moving assemblage of rune lines, echoes
    // and sparks. Local geometry only, without lights, physics or networking.
    internal sealed class AnomalyRewardRuneVisual : IDisposable
    {
        private const int MoteCount = 6;
        private const float GlyphSize = .74f;
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private readonly Transform parent;
        private readonly ManualLogSource log;
        private readonly Sprite sprite;
        private readonly Color tint;
        private readonly float phase;
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private readonly MeshRenderer[] motes = new MeshRenderer[MoteCount];
        private readonly List<MeshRenderer> parts = new List<MeshRenderer>();
        private GameObject actor;
        private Mesh glyphMesh, quadMesh, outerMesh, innerMesh;
        private Material glyphMat, glyphCoreMat, wireMat, softMat;
        private Texture2D softTexture;
        private MeshRenderer glow, echoA, echoB, symbol, circleA, circleB;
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
                // Face the viewer throughout, with a slight independent rocking
                // of the apparition and two orbit planes rather than a spinning card.
                Vector3 facing = camera.transform.position - Position;
                if (facing.sqrMagnitude < .0001f) facing = -camera.transform.forward;
                var forward = facing.normalized;
                var up = camera.transform.up;
                if (Vector3.Cross(forward, up).sqrMagnitude < .0001f) up = camera.transform.right;
                var rotation = Quaternion.LookRotation(forward, up);
                actor.transform.SetPositionAndRotation(Position, rotation * Quaternion.Euler(
                    3.2f * motion * Mathf.Sin(t * 1.07f + phase),
                    7.5f * motion * Mathf.Sin(t * .89f + phase),
                    2.1f * motion * Mathf.Sin(t * .61f + phase)));
                float breathe = 1f + .025f * motion * Mathf.Sin(t * 2.1f + phase);
                actor.transform.localScale = Vector3.one * Mathf.Max(.001f, Mathf.Lerp(.83f, 1f, reveal) * breathe);
                // Ease selection changes rather than snapping brighter on
                // camera jitter at the boundary between the two rune targets.
                hoverAmount = Mathf.Lerp(hoverAmount, hovered ? 1f : 0f,
                    1f - Mathf.Exp(-Mathf.Max(0f,Time.unscaledDeltaTime) * 11f));
                float focus = hoverAmount;
                Color light = Color.Lerp(tint, Color.white, .72f);
                Color rim = Color.Lerp(tint, Color.white, .18f);
                float shimmer = 1f + .07f * motion * Mathf.Sin(t * 4.3f + phase);

                // A very small veil under the symbol, not a luminous opaque orb.
                glow.transform.localScale = new Vector3(.94f + focus * .12f, 1.14f + focus * .10f, 1f);
                Paint(glow, rim, reveal * (.16f + .12f * focus) * (reduced ? .72f : 1f));

                // Out-of-phase, thin spectral strata give the glyph depth while
                // the original stroke remains crisp and readable from the front.
                float drift = motion * Mathf.Sin(t * 1.95f + phase);
                echoA.transform.localPosition = new Vector3(-.025f + drift * .012f, .013f, -.045f);
                echoB.transform.localPosition = new Vector3(.025f + drift * .012f, -.013f, -.023f);
                echoA.transform.localScale = Vector3.one * (1.055f + focus * .025f);
                echoB.transform.localScale = Vector3.one * 1.025f;
                Paint(echoA, tint, reveal * (.23f + .15f * focus) * shimmer);
                Paint(echoB, rim, reveal * (.31f + .17f * focus) * shimmer);
                symbol.transform.localScale = Vector3.one * (1f + .035f * focus);
                Paint(symbol, Color.Lerp(light, Color.white, .13f * focus),
                    reveal * (.92f + .08f * focus));

                // Two incomplete runic frames in different planes, with thin
                // tapered lines, notches and diamond accents. They stay clear
                // of the glyph even when their orbital tilt changes.
                circleA.transform.localRotation = Quaternion.Euler(
                    9f + 5f * motion * Mathf.Sin(t * .52f + phase), -17f,
                    phase * 14f + t * 9f * motion);
                circleB.transform.localRotation = Quaternion.Euler(
                    -36f, 24f + 5f * motion * Mathf.Cos(t * .67f + phase),
                    25f - phase * 11f - t * 12f * motion);
                circleA.transform.localScale = Vector3.one * (1f + .025f * focus);
                circleB.transform.localScale = Vector3.one * (1f + .035f * focus);
                Paint(circleA, rim, reveal * (.61f + .25f * focus));
                Paint(circleB, light, reveal * (.33f + .21f * focus));

                for (int i = 0; i < motes.Length; i++)
                {
                    var mote = motes[i];
                    bool active = !reduced || i < 3;
                    if (mote.gameObject.activeSelf != active) mote.gameObject.SetActive(active);
                    if (!active) continue;
                    float a = phase + i * 2.399963f + t * (.37f + .07f * (i % 3)) * motion * (i % 2 == 0 ? 1f : -1f);
                    float pulse = .5f + .5f * Mathf.Sin(t * (2.1f + .17f * i) + i * 1.76f + phase);
                    float r = .45f + .13f * (i % 3) / 2f;
                    mote.transform.localPosition = new Vector3(Mathf.Cos(a) * r,
                        Mathf.Sin(a + .24f * i) * (r + .035f), Mathf.Sin(a * .92f + i) * .17f);
                    mote.transform.localScale = Vector3.one * (.030f + .022f * pulse + .014f * focus);
                    Paint(mote, Color.Lerp(rim, light, .65f), reveal * (.42f + .34f * pulse + .13f * focus));
                }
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

            softTexture = CreateVeil();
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
            quadMesh = CreateQuad();
            outerMesh = CreateOuterFrame();
            innerMesh = CreateInnerFrame();
            softMat = CreateMaterial(native, softTexture, 3000, "US reward veil");
            wireMat = CreateMaterial(native, Texture2D.whiteTexture, 3001, "US reward orbital rune lines");
            glyphMat = CreateMaterial(native, symbolTexture, 3002, "US reward spectral symbol");
            glyphCoreMat = CreateMaterial(native, symbolTexture, 3003, "US reward core symbol");

            glow = Part("Veil", quadMesh, softMat);
            glow.transform.localPosition = new Vector3(0f, 0f, -.10f);
            circleA = Part("Notched broken outer seal", outerMesh, wireMat);
            circleB = Part("Tilted inner orbit", innerMesh, wireMat);
            echoA = Part("Glyph's far spectral echo", glyphMesh, glyphMat);
            echoB = Part("Glyph's near spectral echo", glyphMesh, glyphMat);
            symbol = Part("Canonical reward glyph", glyphMesh, glyphCoreMat);
            for (int i = 0; i < motes.Length; i++) motes[i] = Part("Orbiting rune spark", quadMesh, softMat);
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

        private static Texture2D CreateVeil()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { name = "US reward soft light", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size*size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + .5f) * 2f / size - 1f;
                float dy = (y + .5f) * 2f / size - 1f;
                float r = Mathf.Sqrt(dx*dx + dy*dy);
                pixels[y*size+x] = new Color(1f, 1f, 1f,
                    Mathf.Exp(-r*r*5.2f) * (1f - Ease((r - .50f) / .50f)));
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Mesh CreateQuad() => MeshFor("US reward veil quad",
            new[] { new Vector3(-.5f,-.5f,0f), new Vector3(.5f,-.5f,0f),
                new Vector3(.5f,.5f,0f), new Vector3(-.5f,.5f,0f) },
            new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up },
            new[] { Color.white, Color.white, Color.white, Color.white },
            new[] { 0,1,2,0,2,3 });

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

            internal void Arc(float radius, float start, float length, float halfWidth, float relief)
            {
                int count = Mathf.Max(8, Mathf.CeilToInt(Mathf.Abs(length) / 5f));
                int first = vertices.Count;
                for (int i = 0; i <= count; i++)
                {
                    float u = i / (float)count;
                    float angle = (start + length * u) * Mathf.Deg2Rad;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    float shape = radius + relief * Mathf.Sin(angle * 4f + .9f);
                    float alpha = Ease(u * 7f) * Ease((1f - u) * 7f);
                    float width = halfWidth * (.35f + .65f * alpha);
                    Add(direction * (shape - width), 0f);
                    Add(direction * (shape - width * .32f), alpha);
                    Add(direction * (shape + width * .32f), alpha);
                    Add(direction * (shape + width), 0f);
                    if (i == count) continue;
                    for (int column = 0; column < 3; column++)
                    {
                        int a = first + i*4 + column, b = a+4;
                        triangles.Add(a); triangles.Add(b); triangles.Add(a+1);
                        triangles.Add(a+1); triangles.Add(b); triangles.Add(b+1);
                    }
                }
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

            internal void Notch(float radius, float angle, float length, float width)
            {
                float a = angle * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                Stroke(dir*radius, dir*(radius+length), width, .86f);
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

        private static Mesh CreateOuterFrame()
        {
            var wire = new Wire();
            wire.Arc(.54f, 11f, 124f, .014f, .003f);
            wire.Arc(.54f, 153f, 75f, .011f, .003f);
            wire.Arc(.54f, 265f, 73f, .014f, .003f);
            wire.Arc(.59f, 40f, 50f, .006f, 0f);
            wire.Arc(.59f, 275f, 28f, .006f, 0f);
            foreach (float a in new[] { 34f, 49f, 65f, 180f, 197f, 214f, 294f, 309f })
                wire.Notch(.548f, a, .033f, .008f);
            wire.Diamond(Vector2.up*.56f, .043f, 90f, .009f);
            float theta = 243f * Mathf.Deg2Rad;
            wire.Diamond(new Vector2(Mathf.Cos(theta),Mathf.Sin(theta))*.54f, .047f, 243f, .009f);
            return wire.Finish("US reward notched ring");
        }

        private static Mesh CreateInnerFrame()
        {
            var wire = new Wire();
            wire.Arc(.49f, 3f, 106f, .009f, .006f);
            wire.Arc(.49f, 192f, 119f, .010f, .006f);
            wire.Arc(.46f, 126f, 34f, .006f, 0f);
            wire.Arc(.46f, 324f, 23f, .006f, 0f);
            foreach (float angle in new[] { 10f, 84f, 203f, 290f }) wire.Notch(.49f, angle, .045f, .007f);
            wire.Diamond(Vector2.right*.50f, .033f, 0f, .008f);
            wire.Diamond(Vector2.left*.50f, .033f, 180f, .008f);
            return wire.Finish("US reward angled orbit");
        }

        private static Mesh CreateFallbackGlyph()
        {
            var wire = new Wire();
            wire.Diamond(Vector2.zero, .30f, 90f, .024f);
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
            if (glyphMesh) Object.Destroy(glyphMesh);
            if (quadMesh) Object.Destroy(quadMesh);
            if (outerMesh) Object.Destroy(outerMesh);
            if (innerMesh) Object.Destroy(innerMesh);
            if (glyphMat) Object.Destroy(glyphMat);
            if (glyphCoreMat) Object.Destroy(glyphCoreMat);
            if (wireMat) Object.Destroy(wireMat);
            if (softMat) Object.Destroy(softMat);
            if (softTexture) Object.Destroy(softTexture);
            glyphMesh = quadMesh = outerMesh = innerMesh = null;
            glyphMat = glyphCoreMat = wireMat = softMat = null;
            softTexture = null;
            glow = echoA = echoB = symbol = circleA = circleB = null;
            Array.Clear(motes, 0, motes.Length);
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
