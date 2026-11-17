using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // A real, client-only 3D orbit camera, composited between the trance mist
    // and the reticle. Only visual copies of the local player and astral glyphs
    // exist on its private render layer; the physical world never enters it.
    internal sealed class TrancePlayerFocus : MonoBehaviour
    {
        internal const int VisualLayer = 30;
        private const float OrbitDistance = 4.35f;
        private const float TargetHeight = 1.15f;
        private const int MaxWidth = 1920, MaxHeight = 1080;
        private static bool warned;

        private sealed class Mirror
        {
            internal Renderer Source, Copy;
            internal Transform Transform;
            internal SkinnedMeshRenderer SourceSkin, CopySkin;
        }

        private readonly List<Mirror> mirrors = new List<Mirror>();
        private readonly HashSet<Renderer> sources = new HashSet<Renderer>();
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private Player owner;
        private ManualLogSource log;
        private RawImage image;
        private Camera camera;
        private RenderTexture texture;
        private GameObject sceneRoot;
        private Light fillLight;
        // The live Valheim body material deliberately masks skin beneath armor.
        // A neutral, opaque base mesh fills those otherwise empty pieces in the
        // separate astral projection. Armor and genuine skin render on top.
        private SkinnedMeshRenderer baseBody;
        private SkinnedMeshRenderer baseBodySource;
        private Material baseBodyMaterial;
        private bool loggedBody;
        private bool warnedBodyShader;
        private Vector3 origin;
        private float originalYaw, yaw, pitch = 11f;
        private float rescanAt;
        private int textureWidth, textureHeight;

        internal Camera AstralCamera => camera;
        internal Transform SceneRoot => sceneRoot ? sceneRoot.transform : null;
        internal Vector3 Origin => origin;
        internal float InitialYaw => originalYaw;

        internal static TrancePlayerFocus Create(Transform parent, Player player, ManualLogSource logger)
        {
            if (!parent || !player) return null;
            GameObject ui = null;
            try
            {
                ui = new GameObject("AstralPlayerAndRunes", typeof(RectTransform), typeof(RawImage));
                ui.layer = parent.gameObject.layer;
                var rect = ui.GetComponent<RectTransform>();
                rect.SetParent(parent, false);
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var focus = ui.AddComponent<TrancePlayerFocus>();
                focus.Initialize(player, logger);
                return focus;
            }
            catch (Exception e)
            {
                if (ui) Destroy(ui);
                if (!warned) { warned = true; logger?.LogWarning("Astral Trance 3D camera unavailable: " + e); }
                return null;
            }
        }

        private void Initialize(Player player, ManualLogSource logger)
        {
            owner = player; log = logger;
            origin = owner.transform.position;
            originalYaw = yaw = owner.transform.eulerAngles.y;
            image = GetComponent<RawImage>();
            image.raycastTarget = false;
            image.color = Color.white;
            image.enabled = false;

            sceneRoot = new GameObject("AstralTranceVisualScene");
            sceneRoot.hideFlags = HideFlags.HideAndDontSave;
            sceneRoot.layer = VisualLayer;

            var go = new GameObject("AstralTranceOrbitCamera", typeof(Camera));
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(sceneRoot.transform, false);
            camera = go.GetComponent<Camera>();
            var source = GameCamera.instance ? GameCamera.instance.GetComponent<Camera>() : Camera.main;
            if (source) camera.CopyFrom(source);
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0, 0, 0, 0);
            camera.cullingMask = 1 << VisualLayer;
            camera.useOcclusionCulling = false;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.fieldOfView = 64f;
            camera.nearClipPlane = .05f;
            camera.farClipPlane = 50f;
            camera.depthTextureMode = DepthTextureMode.None;
            camera.renderingPath = RenderingPath.Forward;

            // Lighting affects the copied character only, never actual Valheim.
            var lightObject = new GameObject("AstralCharacterFill", typeof(Light));
            lightObject.hideFlags = HideFlags.HideAndDontSave;
            lightObject.layer = VisualLayer;
            lightObject.transform.SetParent(sceneRoot.transform, false);
            lightObject.transform.rotation = Quaternion.Euler(45f, originalYaw - 25f, 0);
            fillLight = lightObject.GetComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.intensity = .9f;
            fillLight.color = new Color(.83f, .91f, 1f);
            fillLight.shadows = LightShadows.None;
            fillLight.cullingMask = 1 << VisualLayer;

            RefreshMirrors();
            UpdateCamera();
        }

        internal static Vector2Int TextureSize(int width, int height)
        {
            if (width < 1 || height < 1) return Vector2Int.zero;
            var scale = Mathf.Min(1f, Mathf.Min((float)MaxWidth / width, (float)MaxHeight / height));
            return new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(width * scale)),
                Mathf.Max(1, Mathf.RoundToInt(height * scale)));
        }

        // Mouse movement controls the actual view camera around the seated hero.
        // Never modifies GameCamera, PlayerController, player facing or physics.
        internal static float OrbitPitch(float current, float mouseY) =>
            Mathf.Clamp(current - mouseY, -28f, 58f);

        internal void Orbit(float horizontal, float vertical)
        {
            yaw += horizontal;
            pitch = OrbitPitch(pitch, vertical);
            UpdateCamera();
        }

        private void UpdateCamera()
        {
            if (!camera || !owner) return;
            // The avatar is stationary while trance is active, but its seated
            // animation and presentation are read fresh every frame.
            var target = owner.transform.position + Vector3.up * TargetHeight;
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            camera.transform.SetPositionAndRotation(
                target - rotation * Vector3.forward * OrbitDistance, rotation);
        }

        private void LateUpdate()
        {
            if (!owner || !camera || !image)
            {
                if (image) image.enabled = false;
                return;
            }
            try
            {
                if (Time.unscaledTime >= rescanAt)
                {
                    RefreshMirrors();
                    rescanAt = Time.unscaledTime + .7f;
                }
                UpdateCamera();
                ResizeTexture();
                if (!texture) return;
                foreach (var mirror in mirrors) UpdateMirror(mirror);
                UpdateBaseBody();
                // Built-in Unity rendering chooses the correct lit/transparent
                // shader passes, unlike CommandBuffer.DrawRenderer(pass 0).
                camera.Render();
                image.enabled = true;
            }
            catch (Exception e)
            {
                image.enabled = false;
                if (!warned) { warned = true; log?.LogWarning("Astral Trance 3D rendering disabled: " + e); }
                enabled = false;
                Cleanup();
            }
        }

        private void RefreshMirrors()
        {
            if (!owner || !sceneRoot) return;
            var visible = owner.GetComponentsInChildren<Renderer>(true);
            var body = owner.GetComponentInChildren<VisEquipment>(true);
            var bodyRenderer = body ? body.m_bodyModel : null;

            sources.Clear();
            foreach (var source in visible)
                if (source && (source is SkinnedMeshRenderer || source is MeshRenderer))
                    sources.Add(source);
            // Some avatars replace the body mesh outside of the normal subtree.
            if (bodyRenderer) sources.Add(bodyRenderer);
            EnsureBaseBody(bodyRenderer as SkinnedMeshRenderer);

            for (int i = mirrors.Count - 1; i >= 0; --i)
            {
                if (mirrors[i].Source && sources.Contains(mirrors[i].Source)) continue;
                if (mirrors[i].Transform) Destroy(mirrors[i].Transform.gameObject);
                mirrors.RemoveAt(i);
            }
            foreach (var source in sources)
            {
                bool exists = false;
                foreach (var mirror in mirrors)
                    if (mirror.Source == source) { exists = true; break; }
                if (exists) continue;

                var sourceSkin = source as SkinnedMeshRenderer;
                var sourceMesh = source as MeshRenderer;
                if (sourceSkin && !sourceSkin.sharedMesh) continue;
                if (sourceMesh)
                {
                    var filter = source.GetComponent<MeshFilter>();
                    if (!filter || !filter.sharedMesh) continue;
                }
                var cloneGo = new GameObject("AstralCharacter_" + source.name);
                cloneGo.layer = VisualLayer;
                cloneGo.hideFlags = HideFlags.HideAndDontSave;
                cloneGo.transform.SetParent(sceneRoot.transform, false);
                Renderer clone;
                SkinnedMeshRenderer clonedSkin = null;
                if (sourceSkin)
                {
                    clonedSkin = cloneGo.AddComponent<SkinnedMeshRenderer>();
                    clonedSkin.sharedMesh = sourceSkin.sharedMesh;
                    clonedSkin.bones = sourceSkin.bones;
                    clonedSkin.rootBone = sourceSkin.rootBone;
                    clonedSkin.localBounds = sourceSkin.localBounds;
                    clonedSkin.updateWhenOffscreen = true;
                    clone = clonedSkin;
                }
                else
                {
                    cloneGo.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
                    clone = cloneGo.AddComponent<MeshRenderer>();
                }
                clone.sharedMaterials = source.sharedMaterials;
                clone.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                clone.receiveShadows = false;
                mirrors.Add(new Mirror
                {
                    Source = source, Copy = clone, Transform = cloneGo.transform,
                    SourceSkin = sourceSkin, CopySkin = clonedSkin
                });
            }
        }

        // No skin material masks here: those masks are useful in world rendering
        // but cause an incomplete floating suit of armor when the avatar is
        // composited on transparent fog. Place the opaque original body geometry
        // first; actual skin, face, hair and armor render over this foundation.
        internal static int BaseBodySubmeshCount(int count) => Mathf.Max(1, count);

        private void EnsureBaseBody(SkinnedMeshRenderer source)
        {
            if (!source || !source.sharedMesh)
            {
                if (!loggedBody)
                {
                    loggedBody = true;
                    log?.LogWarning("[Astral Trance] VisEquipment.m_bodyModel has no skinned mesh; " +
                        "the opaque body fallback cannot be built for this character.");
                }
                if (baseBody) { Destroy(baseBody.gameObject); baseBody = null; }
                baseBodySource = null;
                return;
            }
            if (!loggedBody)
            {
                loggedBody = true;
                log?.LogInfo("[Astral Trance] Base body mesh: " + source.name +
                    ", submeshes=" + source.sharedMesh.subMeshCount +
                    ", enabled=" + source.enabled +
                    ", active=" + source.gameObject.activeInHierarchy);
            }
            if (!baseBody)
            {
                var shader = Shader.Find("Standard") ?? Shader.Find("Diffuse");
                if (!shader)
                {
                    if (!warnedBodyShader)
                    {
                        warnedBodyShader = true;
                        log?.LogWarning("[Astral Trance] Cannot create opaque body base: no suitable shader.");
                    }
                    return;
                }
                baseBodyMaterial = new Material(shader)
                {
                    name = "AstralTranceBaseBody",
                    color = new Color(.49f, .61f, .67f, 1f),
                    // Render just before ordinary opaque armor and skin.
                    renderQueue = 1980
                };
                var obj = new GameObject("AstralCharacterBaseBody", typeof(SkinnedMeshRenderer));
                obj.layer = VisualLayer;
                obj.hideFlags = HideFlags.HideAndDontSave;
                obj.transform.SetParent(sceneRoot.transform, false);
                baseBody = obj.GetComponent<SkinnedMeshRenderer>();
                baseBody.updateWhenOffscreen = true;
                baseBody.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                baseBody.receiveShadows = false;
                baseBody.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            }
            baseBodySource = source;
            baseBody.sharedMesh = source.sharedMesh;
            var materials = new Material[BaseBodySubmeshCount(source.sharedMesh.subMeshCount)];
            for (int i = 0; i < materials.Length; i++) materials[i] = baseBodyMaterial;
            baseBody.sharedMaterials = materials;
        }

        private void UpdateBaseBody()
        {
            if (!baseBody || !baseBodySource || !baseBodySource.sharedMesh) return;
            // The source may be disabled by VisEquipment for a specific armor set.
            // Its original bones still drive the fully opaque silhouette.
            baseBody.enabled = true;
            baseBody.sharedMesh = baseBodySource.sharedMesh;
            baseBody.bones = baseBodySource.bones;
            baseBody.rootBone = baseBodySource.rootBone;
            baseBody.localBounds = baseBodySource.localBounds;
            var transformSource = baseBodySource.transform;
            baseBody.transform.SetPositionAndRotation(transformSource.position, transformSource.rotation);
            baseBody.transform.localScale = transformSource.lossyScale;
            var mesh = baseBodySource.sharedMesh;
            for (int i = 0; i < mesh.blendShapeCount; i++)
                baseBody.SetBlendShapeWeight(i, baseBodySource.GetBlendShapeWeight(i));
        }

        private void UpdateMirror(Mirror mirror)
        {
            if (!mirror.Source || !mirror.Copy) return;
            var body = owner.GetComponentInChildren<VisEquipment>(true);
            bool forceBody = body && mirror.Source == body.m_bodyModel;
            mirror.Copy.enabled = (mirror.Source.enabled || forceBody) && mirror.Source.gameObject.activeInHierarchy;
            if (!mirror.Copy.enabled) return;
            var t = mirror.Source.transform;
            mirror.Transform.SetPositionAndRotation(t.position, t.rotation);
            mirror.Transform.localScale = t.lossyScale;
            mirror.Copy.sharedMaterials = mirror.Source.sharedMaterials;
            mirror.Source.GetPropertyBlock(properties);
            mirror.Copy.SetPropertyBlock(properties);
            properties.Clear();
            // Valheim's body shader can place skin/chest/leg texture overrides
            // on individual material slots, rather than the whole renderer.
            var materials = mirror.Source.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                mirror.Source.GetPropertyBlock(properties, i);
                mirror.Copy.SetPropertyBlock(properties, i);
                properties.Clear();
            }
            if (mirror.SourceSkin && mirror.CopySkin)
            {
                mirror.CopySkin.sharedMesh = mirror.SourceSkin.sharedMesh;
                mirror.CopySkin.bones = mirror.SourceSkin.bones;
                mirror.CopySkin.rootBone = mirror.SourceSkin.rootBone;
                if (mirror.SourceSkin.sharedMesh)
                    for (int i = 0; i < mirror.SourceSkin.sharedMesh.blendShapeCount; i++)
                        mirror.CopySkin.SetBlendShapeWeight(i, mirror.SourceSkin.GetBlendShapeWeight(i));
            }
        }

        private void ResizeTexture()
        {
            var size = TextureSize(Screen.width, Screen.height);
            if (size.x == 0 || size.y == 0) return;
            if (texture && textureWidth == size.x && textureHeight == size.y) return;
            if (texture)
            {
                camera.targetTexture = null; image.texture = null;
                texture.Release(); Destroy(texture);
            }
            textureWidth = size.x; textureHeight = size.y;
            texture = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32)
            {
                name = "AstralTranceOnlyPlayerAndRunes", filterMode = FilterMode.Bilinear
            };
            texture.Create();
            camera.aspect = (float)size.x / size.y;
            camera.targetTexture = texture;
            image.texture = texture;
        }

        private void Cleanup()
        {
            if (baseBody) { Destroy(baseBody.gameObject); baseBody = null; }
            baseBodySource = null;
            if (baseBodyMaterial) { Destroy(baseBodyMaterial); baseBodyMaterial = null; }
            if (image) { image.enabled = false; image.texture = null; }
            if (camera) camera.targetTexture = null;
            if (texture) { texture.Release(); Destroy(texture); texture = null; }
            if (sceneRoot) { Destroy(sceneRoot); sceneRoot = null; }
            mirrors.Clear(); sources.Clear();
            camera = null; fillLight = null;
        }

        private void OnDisable() => Cleanup();
        private void OnDestroy() => Cleanup();
    }
}
