using System;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // One temporary world camera for the entrance. The trance constellation
    // itself is entirely screen-space: no rune camera, 3D seals or scene light.
    internal sealed class TrancePlayerFocus : MonoBehaviour
    {
        internal const int VisualLayer = 30;
        internal const float DiveSeconds = .9f;
        internal const float AstralFov = 64f;
        private const int MaxWidth = 1920, MaxHeight = 1080;
        private const float DefaultSeatedEyeHeight = 1.28f;
        private static bool warned;

        private Player owner;
        private ManualLogSource log;
        private Transform headBone;
        private Vector3 fallbackOrigin, initialPosition;
        private Quaternion initialRotation;
        private float originalYaw, initialFov, enteredAt;
        private RawImage image;
        private Camera previewCamera;
        private TranceDivePostProcessing postProcessing;
        private GameObject cameraRoot;
        private RenderTexture previewTexture;
        private int width, height;

        internal float InitialYaw => originalYaw;
        internal Vector3 EyePosition => FindEyePosition();
        internal float Elapsed => Time.unscaledTime - enteredAt;
        internal bool ReadyForAim => Elapsed >= DiveSeconds;

        internal static TrancePlayerFocus Create(Transform parent, Player player, ManualLogSource logger)
        {
            if (!parent || !player) return null;
            GameObject root = null;
            try
            {
                root = new GameObject("AstralDive", typeof(RectTransform), typeof(RawImage));
                root.layer = parent.gameObject.layer;
                var rect = root.GetComponent<RectTransform>();
                rect.SetParent(parent, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var focus = root.AddComponent<TrancePlayerFocus>();
                focus.Initialize(player, logger);
                return focus;
            }
            catch (Exception error)
            {
                if (root) { root.SetActive(false); Destroy(root); }
                if (!warned)
                {
                    warned = true;
                    logger?.LogWarning("Trance entrance camera unavailable: " + error);
                }
                return null;
            }
        }

        private void Initialize(Player player, ManualLogSource logger)
        {
            owner = player;
            log = logger;
            fallbackOrigin = owner.transform.position;
            var animator = owner.GetComponentInChildren<Animator>();
            if (animator && animator.isHuman)
                headBone = animator.GetBoneTransform(HumanBodyBones.Head);
            originalYaw = owner.transform.eulerAngles.y;
            enteredAt = Time.unscaledTime;

            image = GetComponent<RawImage>();
            image.raycastTarget = false;
            image.color = Color.white;
            image.enabled = false;

            var originalCamera = GameCamera.instance
                ? GameCamera.instance.GetComponent<Camera>() : Camera.main;
            if (!originalCamera)
                throw new InvalidOperationException("No Valheim camera for the trance dive.");
            initialPosition = originalCamera.transform.position;
            initialRotation = originalCamera.transform.rotation;
            initialFov = originalCamera.fieldOfView;

            cameraRoot = new GameObject("AstralDiveWorldCamera", typeof(Camera));
            cameraRoot.hideFlags = HideFlags.HideAndDontSave;
            previewCamera = cameraRoot.GetComponent<Camera>();
            previewCamera.CopyFrom(originalCamera);
            previewCamera.enabled = false;
            previewCamera.cullingMask = originalCamera.cullingMask & ~(1 << VisualLayer);
            previewCamera.useOcclusionCulling = false;
            previewCamera.allowMSAA = false;
            previewCamera.depthTextureMode = originalCamera.depthTextureMode;
            previewCamera.nearClipPlane = .03f;
            previewCamera.orthographic = false;
            postProcessing = new TranceDivePostProcessing(originalCamera, previewCamera, logger);
        }

        private Vector3 FindEyePosition()
        {
            if (!owner) return fallbackOrigin + Vector3.up * DefaultSeatedEyeHeight;
            if (headBone) return headBone.position + owner.transform.forward * .055f;
            return owner.transform.position + Vector3.up * DefaultSeatedEyeHeight;
        }

        internal static float DiveProgress(float elapsed) =>
            Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / DiveSeconds));

        internal static float ExitCameraDepth(float entryElapsed, float exitElapsed) =>
            DiveProgress(Mathf.Clamp(entryElapsed, 0f, DiveSeconds)) *
            (1f - DiveProgress(exitElapsed));

        internal static float ExitWorldOpacity(float entryElapsed, float exitElapsed) =>
            WorldViewOpacity(Mathf.Clamp(entryElapsed, 0f, DiveSeconds) *
                (1f - Mathf.Clamp01(exitElapsed / DiveSeconds)));

        internal static float WorldViewOpacity(float elapsed)
        {
            float t = Mathf.Clamp01((elapsed - .18f) / (DiveSeconds - .18f));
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
            if (!owner || !previewCamera) return;
            float elapsed = Elapsed;
            float opacity = WorldViewOpacity(elapsed);
            if (opacity <= .0001f)
            {
                StopDive();
                return;
            }
            try
            {
                ResizeTexture();
                if (!previewTexture) return;
                float t = DiveProgress(elapsed);
                previewCamera.transform.SetPositionAndRotation(
                    Vector3.Lerp(initialPosition, FindEyePosition(), t),
                    Quaternion.Slerp(initialRotation,
                        Quaternion.Euler(0f, originalYaw, 0f), t));
                previewCamera.fieldOfView = Mathf.Lerp(initialFov, AstralFov, t);
                postProcessing?.Synchronize();
                previewCamera.Render();
                image.color = new Color(1f, 1f, 1f, opacity);
                image.enabled = true;
            }
            catch (Exception error)
            {
                if (!warned)
                {
                    warned = true;
                    log?.LogWarning("Trance dive preview disabled: " + error);
                }
                StopDive();
            }
        }

        private void ResizeTexture()
        {
            var size = TextureSize(Screen.width, Screen.height);
            if (size.x <= 0 || size.y <= 0 ||
                previewTexture && width == size.x && height == size.y) return;
            ReleaseTexture();
            width = size.x;
            height = size.y;
            previewTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "AstralDiveWorld",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            previewTexture.Create();
            previewCamera.aspect = (float)width / height;
            previewCamera.targetTexture = previewTexture;
            image.texture = previewTexture;
        }

        private void ReleaseTexture()
        {
            if (previewCamera) previewCamera.targetTexture = null;
            if (image) { image.enabled = false; image.texture = null; }
            if (previewTexture)
            {
                previewTexture.Release();
                Destroy(previewTexture);
                previewTexture = null;
            }
        }

        internal void StopDive()
        {
            // Keep this component's eye transform until exit preview has
            // captured it; disabling releases GPU resources immediately.
            if (enabled) enabled = false;
        }

        private void Cleanup()
        {
            postProcessing?.Dispose(); postProcessing = null;
            ReleaseTexture();
            if (cameraRoot) { Destroy(cameraRoot); cameraRoot = null; }
            previewCamera = null;
        }

        private void OnDisable() => Cleanup();
        private void OnDestroy()
        {
            Cleanup();
            headBone = null;
        }
    }
}
