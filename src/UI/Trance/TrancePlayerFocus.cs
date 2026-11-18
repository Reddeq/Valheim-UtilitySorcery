using System;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // Temporary first-person camera for the entrance dive. The active 2.5D
    // Trance uses only a real-world preview for 0.9 seconds; the legacy 3D
    // renderer path is retained for historical checks but not instantiated.
    internal sealed class TrancePlayerFocus : MonoBehaviour
    {
        internal const int VisualLayer = 30;
        internal const float DiveSeconds = 0.9f;
        private const int MaxWidth = 1920;
        private const int MaxHeight = 1080;
        private const float DefaultSeatedEyeHeight = 1.28f;
        internal const float AstralFov = 64f;
        private static bool warned;

        private Player owner;
        private ManualLogSource log;
        private RawImage image;
        private Camera camera;
        private RenderTexture texture;
        private bool diveOnly;
        // During the dive, a separate world-view camera actually travels
        // from the player's third-person viewpoint to their animated eyes.
        // That image fades into the opaque fog; the rune camera stays isolated.
        private RawImage diveImage;
        private Camera diveCamera;
        private RenderTexture diveTexture;
        private GameObject sceneRoot;
        private Transform headBone;
        private Vector3 origin, initialPosition;
        private Quaternion initialRotation;
        private float originalYaw, yaw, pitch;
        private float enteredAt;
        private float initialFov;
        private int textureWidth, textureHeight;

        internal Camera AstralCamera => camera;
        internal Transform SceneRoot => sceneRoot ? sceneRoot.transform : null;
        internal Vector3 Origin => origin;
        internal float InitialYaw => originalYaw;
        internal Vector3 EyePosition => FindEyePosition();
        internal Vector3 BurstOrigin =>
            FindEyePosition() + Quaternion.Euler(0, originalYaw, 0) * Vector3.forward * .72f;
        internal bool ReadyForAim => Time.unscaledTime - enteredAt >= DiveSeconds;
        internal float Elapsed => Time.unscaledTime - enteredAt;

        internal static TrancePlayerFocus Create(Transform parent, Player player,
            ManualLogSource logger, bool diveOnly = false)
        {
            if (!parent || !player) return null;
            GameObject ui = null;
            try
            {
                ui = new GameObject("AstralFirstPersonScene", typeof(RectTransform), typeof(RawImage));
                ui.layer = parent.gameObject.layer;
                var rect = ui.GetComponent<RectTransform>();
                rect.SetParent(parent, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var focus = ui.AddComponent<TrancePlayerFocus>();
                focus.Initialize(player, logger, diveOnly);
                return focus;
            }
            catch (Exception e)
            {
                if (ui) Destroy(ui);
                if (!warned)
                {
                    warned = true;
                    logger?.LogWarning("Astral Trance first-person camera unavailable: " + e);
                }
                return null;
            }
        }

        private void Initialize(Player player, ManualLogSource logger, bool diveOnly)
        {
            this.diveOnly = diveOnly;
            owner = player;
            log = logger;
            origin = owner.transform.position;
            var animator = owner.GetComponentInChildren<Animator>();
            if (animator && animator.isHuman)
                headBone = animator.GetBoneTransform(HumanBodyBones.Head);
            originalYaw = yaw = owner.transform.eulerAngles.y;
            pitch = 0f;
            enteredAt = Time.unscaledTime;

            image = GetComponent<RawImage>();
            image.raycastTarget = false;
            image.color = Color.white;
            image.enabled = false;

            // This child is drawn in front of the rune RenderTexture during
            // the short dive. It disappears permanently when the fog is opaque.
            // The reticle, built later by SorceryUI, remains above both views.
            var diveObject = new GameObject("AstralDiveWorldImage",
                typeof(RectTransform), typeof(RawImage));
            diveObject.layer = gameObject.layer;
            var diveRect = diveObject.GetComponent<RectTransform>();
            diveRect.SetParent(transform, false);
            diveRect.anchorMin = Vector2.zero;
            diveRect.anchorMax = Vector2.one;
            diveRect.offsetMin = diveRect.offsetMax = Vector2.zero;
            diveImage = diveObject.GetComponent<RawImage>();
            diveImage.raycastTarget = false;
            diveImage.enabled = false;

            sceneRoot = new GameObject(diveOnly ? "AstralDiveTemporary" : "AstralRuneScene");
            sceneRoot.hideFlags = HideFlags.HideAndDontSave;
            sceneRoot.layer = VisualLayer;

            var gameCamera = GameCamera.instance ? GameCamera.instance.GetComponent<Camera>() : Camera.main;
            if (!gameCamera) throw new InvalidOperationException(
                "No active Valheim camera available for the astral dive.");
            initialFov = gameCamera.fieldOfView;
            if (!diveOnly)
            {
                var cameraObject = new GameObject("AstralFirstPersonCamera", typeof(Camera));
                cameraObject.hideFlags = HideFlags.HideAndDontSave;
                cameraObject.transform.SetParent(sceneRoot.transform, false);
                camera = cameraObject.GetComponent<Camera>();
                camera.CopyFrom(gameCamera);
            }

            // This second view is deliberately allowed to see the actual
            // world, including the seated player. Previously our sole camera
            // had cullingMask = RuneLayer, so its movement was invisible.
            var diveObjectCamera = new GameObject("AstralDiveWorldCamera", typeof(Camera));
            diveObjectCamera.hideFlags = HideFlags.HideAndDontSave;
            diveObjectCamera.transform.SetParent(sceneRoot.transform, false);
            diveCamera = diveObjectCamera.GetComponent<Camera>();
            diveCamera.CopyFrom(gameCamera);
            diveCamera.enabled = false;
            diveCamera.cullingMask = gameCamera.cullingMask & ~(1 << VisualLayer);
            diveCamera.useOcclusionCulling = false;
            diveCamera.allowMSAA = false;
            diveCamera.depthTextureMode = DepthTextureMode.None;
            diveCamera.nearClipPlane = .03f;
            diveCamera.orthographic = false;

            var destination = FindEyePosition();
            initialPosition = gameCamera
                ? gameCamera.transform.position
                : destination - Quaternion.Euler(0, originalYaw, 0) * Vector3.forward * 3f;
            initialRotation = gameCamera
                ? gameCamera.transform.rotation
                : Quaternion.Euler(0, originalYaw, 0);

            if (!diveOnly)
            {
            camera.enabled = false; // The legacy 3D mode is not used by 2.5D.
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0, 0, 0, 0);
            camera.cullingMask = 1 << VisualLayer;
            camera.useOcclusionCulling = false;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.nearClipPlane = .03f;
            camera.farClipPlane = 30f;
            camera.fieldOfView = initialFov;
            camera.depthTextureMode = DepthTextureMode.None;
            camera.renderingPath = RenderingPath.Forward;
            camera.orthographic = false;

            // A single isolated light is only for the dimensional rune seals.
            // Unlike the previous version, there are no player meshes to light.
            var lightObject = new GameObject("AstralSealLight", typeof(Light));
            lightObject.hideFlags = HideFlags.HideAndDontSave;
            lightObject.layer = VisualLayer;
            lightObject.transform.SetParent(sceneRoot.transform, false);
            lightObject.transform.rotation = Quaternion.Euler(35f, originalYaw - 25f, 0);
            var light = lightObject.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = .7f;
            light.color = new Color(.8f, .89f, 1f);
            light.shadows = LightShadows.None;
            light.cullingMask = 1 << VisualLayer;
            }

            UpdateCamera();
        }

        private Vector3 FindEyePosition()
        {
            if (!owner) return origin + Vector3.up * DefaultSeatedEyeHeight;
            // Follow the original animated head; never clone its renderer.
            // Resolve bones only on entry rather than searching every frame.
            if (headBone) return headBone.position + owner.transform.forward * .055f;
            return owner.transform.position + Vector3.up * DefaultSeatedEyeHeight;
        }

        internal static float FirstPersonPitch(float current, float mouseY) =>
            Mathf.Clamp(current - mouseY, -75f, 75f);

        internal static float DiveProgress(float elapsed) =>
            Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / DiveSeconds));

        // Retrace the same camera path without changing GameCamera itself.
        // The first factor also permits leaving during the entrance animation.
        internal static float ExitCameraDepth(float entryElapsed, float exitElapsed) =>
            DiveProgress(Mathf.Clamp(entryElapsed, 0f, DiveSeconds)) *
            (1f - DiveProgress(exitElapsed));

        // Inverse of the entrance's fog/world-image crossfade. For an early
        // exit it starts at precisely the visibility already on screen.
        internal static float ExitWorldOpacity(float entryElapsed, float exitElapsed) =>
            WorldViewOpacity(Mathf.Clamp(entryElapsed, 0f, DiveSeconds) *
                (1f - Mathf.Clamp01(exitElapsed / DiveSeconds)));

        internal void Look(float horizontal, float vertical)
        {
            if (!ReadyForAim) return;
            yaw += horizontal;
            pitch = FirstPersonPitch(pitch, vertical);
            UpdateCamera();
        }

        private void UpdateCamera()
        {
            if (!owner || (!camera && !diveCamera)) return;
            float t = DiveProgress(Time.unscaledTime - enteredAt);
            var goal = Quaternion.Euler(pitch, yaw, 0);
            var position = Vector3.Lerp(initialPosition, FindEyePosition(), t);
            var rotation = Quaternion.Slerp(initialRotation, goal, t);
            float fieldOfView = Mathf.Lerp(initialFov, AstralFov, t);
            if (camera)
            {
                camera.transform.SetPositionAndRotation(position, rotation);
                camera.fieldOfView = fieldOfView;
            }
            // Real scene projection follows exactly the same camera path as
            // the rune view. Only its visibility fades during the transition.
            if (diveCamera)
            {
                diveCamera.transform.SetPositionAndRotation(position, rotation);
                diveCamera.fieldOfView = fieldOfView;
            }
        }

        // Keep the real world visible long enough to perceive forward motion.
        // It is completely gone before the camera finishes entering the head.
        internal static float WorldViewOpacity(float elapsed)
        {
            var t = Mathf.Clamp01((elapsed - .18f) / (DiveSeconds - .18f));
            return 1f - Mathf.SmoothStep(0f, 1f, t);
        }

        internal static Vector2Int TextureSize(int width, int height)
        {
            if (width < 1 || height < 1) return Vector2Int.zero;
            float scale = Mathf.Min(1f,
                Mathf.Min((float)MaxWidth / width, (float)MaxHeight / height));
            return new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(width * scale)),
                Mathf.Max(1, Mathf.RoundToInt(height * scale)));
        }

        private void LateUpdate()
        {
            if (!owner || (!camera && !diveCamera))
            {
                if (image) image.enabled = false;
                return;
            }
            try
            {
                UpdateCamera();
                if (diveOnly)
                {
                    // Only the first 0.9 seconds are rendered. The 2D runes
                    // are regular UI Images and need no ongoing render camera.
                    float alpha = WorldViewOpacity(Elapsed);
                    if (diveCamera && diveImage && alpha > .0001f)
                    {
                        ResizeTexture();
                        if (diveTexture)
                        {
                            diveCamera.Render();
                            diveImage.color = new Color(1f, 1f, 1f, alpha);
                            diveImage.enabled = true;
                        }
                    }
                    else
                    {
                        ReleaseDivePreview();
                        enabled = false;
                    }
                    return;
                }
                ResizeTexture();
                if (!texture) return;
                camera.Render();
                image.enabled = true;

                // The ordinary camera is never moved. Instead, the player sees
                // this independent camera travel through the real scene into
                // their head before dense fog gives way to floating rune seals.
                float opacity = WorldViewOpacity(Time.unscaledTime - enteredAt);
                if (diveCamera && diveImage && diveTexture && opacity > .0001f)
                {
                    diveCamera.Render();
                    diveImage.color = new Color(1f, 1f, 1f, opacity);
                    diveImage.enabled = true;
                }
                else if (diveCamera)
                    ReleaseDivePreview();
            }
            catch (Exception e)
            {
                image.enabled = false;
                if (!warned)
                {
                    warned = true;
                    log?.LogWarning("Astral first-person renderer disabled: " + e);
                }
                enabled = false;
                Cleanup();
            }
        }

        private void ResizeTexture()
        {
            var size = TextureSize(Screen.width, Screen.height);
            if (size.x == 0 || size.y == 0) return;
            if (diveOnly)
            {
                if (diveTexture && textureWidth == size.x && textureHeight == size.y)
                    return;
                if (diveTexture)
                {
                    diveCamera.targetTexture = null;
                    diveImage.texture = null;
                    diveTexture.Release();
                    Destroy(diveTexture);
                }
                textureWidth = size.x;
                textureHeight = size.y;
                diveTexture = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32)
                {
                    name = "AstralDiveTemporaryWorld",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                diveTexture.Create();
                diveCamera.aspect = (float)size.x / size.y;
                diveCamera.targetTexture = diveTexture;
                diveImage.texture = diveTexture;
                return;
            }
            if (texture && textureWidth == size.x && textureHeight == size.y) return;
            if (texture)
            {
                camera.targetTexture = null;
                image.texture = null;
                texture.Release();
                Destroy(texture);
                texture = null;
            }
            // A resize during the dive must release the previous world RT,
            // otherwise resizing/Alt+Enter leaks an additional full-screen RT.
            if (diveTexture)
            {
                if (diveCamera) diveCamera.targetTexture = null;
                if (diveImage) diveImage.texture = null;
                diveTexture.Release();
                Destroy(diveTexture);
                diveTexture = null;
            }
            textureWidth = size.x;
            textureHeight = size.y;
            texture = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32)
            {
                name = "AstralRunesOnly",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.Create();
            camera.aspect = (float)size.x / size.y;
            camera.targetTexture = texture;
            image.texture = texture;

            if (diveCamera && diveImage)
            {
                diveTexture = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32)
                {
                    name = "AstralDiveActualWorld",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                diveTexture.Create();
                diveCamera.aspect = camera.aspect;
                diveCamera.targetTexture = diveTexture;
                diveImage.texture = diveTexture;
            }
        }

        private void ReleaseDivePreview()
        {
            if (diveImage) { diveImage.enabled = false; diveImage.texture = null; }
            if (diveCamera) diveCamera.targetTexture = null;
            if (diveTexture) { diveTexture.Release(); Destroy(diveTexture); diveTexture = null; }
            if (diveCamera) { Destroy(diveCamera.gameObject); diveCamera = null; }
            if (diveImage) { Destroy(diveImage.gameObject); diveImage = null; }
        }

        internal void StopDive()
        {
            // OnDisable performs Cleanup. Do not release/destroy the same
            // temporary camera and texture twice in one Unity frame.
            if (enabled) enabled = false;
        }

        private void Cleanup()
        {
            ReleaseDivePreview();
            if (image) { image.enabled = false; image.texture = null; }
            if (camera) camera.targetTexture = null;
            if (texture) { texture.Release(); Destroy(texture); texture = null; }
            if (sceneRoot) { Destroy(sceneRoot); sceneRoot = null; }
            // Keep the animated eye bone while this disabled component
            // remains on the fading overlay: exit playback starts from the
            // actual head position, not the approximate seated-height fallback.
            camera = null;
        }

        private void OnDisable() => Cleanup();
        private void OnDestroy()
        {
            Cleanup();
            headBone = null;
        }
    }
}
