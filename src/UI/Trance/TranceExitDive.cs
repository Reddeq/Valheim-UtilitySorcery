using System;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // A short-lived reverse of the entrance dive. Its camera views the real
    // world, never creates 3D runes, and exists only while the menu fades out.
    // A sibling RawImage over the mist blends in the camera's journey from the
    // eyes back to the ordinary GameCamera viewpoint.
    internal sealed class TranceExitDive : MonoBehaviour
    {
        private GameObject overlay;
        private CanvasGroup backgroundFade;
        private RawImage preview;
        private Camera worldCamera, nativeCamera;
        private TranceDivePostProcessing postProcessing;
        private RenderTexture target;
        private GameObject cameraRoot;
        private Vector3 eyePosition, worldPosition;
        private Quaternion eyeRotation, worldRotation;
        private float entryElapsed, worldFov, startedAt;
        private int width, height;
        private bool finished;

        internal static bool Begin(GameObject overlay, Player player,
            TrancePlayerFocus entrance, ManualLogSource logger)
        {
            if (!overlay || !player || !entrance) return false;
            var nativeCamera = GameCamera.instance
                ? GameCamera.instance.GetComponent<Camera>() : Camera.main;
            if (!nativeCamera) return false;

            GameObject objectRoot = null;
            try
            {
                objectRoot = new GameObject("AstralReverseDive",
                    typeof(RectTransform), typeof(RawImage), typeof(CanvasGroup));
                objectRoot.layer = overlay.layer;
                var rect = objectRoot.GetComponent<RectTransform>();
                rect.SetParent(overlay.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;

                var exit = objectRoot.AddComponent<TranceExitDive>();
                exit.Initialize(overlay, entrance, nativeCamera, logger);
                return true;
            }
            catch (Exception exception)
            {
                if (objectRoot)
                {
                    objectRoot.SetActive(false);
                    Destroy(objectRoot);
                }
                logger?.LogWarning("Astral reverse camera dive unavailable; "
                    + "falling back to ordinary menu fade: " + exception);
                return false;
            }
        }

        private void Initialize(GameObject menu, TrancePlayerFocus entrance, Camera original, ManualLogSource logger)
        {
            overlay = menu;
            backgroundFade = menu.GetComponent<CanvasGroup>()
                ?? menu.AddComponent<CanvasGroup>();
            backgroundFade.alpha = 1f;
            backgroundFade.interactable = false;
            backgroundFade.blocksRaycasts = false;

            preview = GetComponent<RawImage>();
            preview.raycastTarget = false;
            preview.enabled = true;

            // The menu's CanvasGroup fades the fog, but must not also fade
            // the outgoing world image: that would reveal the stationary
            // game camera underneath instead of the moving preview.
            var foreground = GetComponent<CanvasGroup>();
            foreground.ignoreParentGroups = true;
            foreground.interactable = false;
            foreground.blocksRaycasts = false;

            entryElapsed = Mathf.Clamp(entrance.Elapsed, 0f,
                TrancePlayerFocus.DiveSeconds);
            eyePosition = entrance.EyePosition;
            eyeRotation = Quaternion.Euler(0f, entrance.InitialYaw, 0f);
            nativeCamera = original;
            worldPosition = original.transform.position;
            worldRotation = original.transform.rotation;
            worldFov = original.fieldOfView;
            startedAt = Time.unscaledTime;

            cameraRoot = new GameObject("AstralReverseWorldCamera", typeof(Camera));
            cameraRoot.hideFlags = HideFlags.HideAndDontSave;
            worldCamera = cameraRoot.GetComponent<Camera>();
            worldCamera.CopyFrom(original);
            worldCamera.enabled = false;
            worldCamera.cullingMask = original.cullingMask &
                ~(1 << TrancePlayerFocus.VisualLayer);
            worldCamera.useOcclusionCulling = false;
            worldCamera.allowMSAA = false;
            worldCamera.depthTextureMode = original.depthTextureMode;
            worldCamera.nearClipPlane = .03f;
            worldCamera.orthographic = false;
            postProcessing = new TranceDivePostProcessing(original, worldCamera, logger);
            ResizeTexture();
            if (!target)
                throw new InvalidOperationException(
                    "Unable to allocate a temporary reverse-dive render texture.");
            RenderPreview(0f);
        }

        private void Update()
        {
            if (finished || !overlay) return;
            float elapsed = Time.unscaledTime - startedAt;
            if (elapsed >= TrancePlayerFocus.DiveSeconds)
            {
                Finish();
                return;
            }

            float travel = TrancePlayerFocus.DiveProgress(elapsed);
            // Only the old fog and panel fade. The preview uses a separate
            // CanvasGroup and shows the moving world at its own opacity.
            if (backgroundFade) backgroundFade.alpha = 1f - travel;
            if (preview)
                preview.color = new Color(1f, 1f, 1f,
                    TrancePlayerFocus.ExitWorldOpacity(entryElapsed, elapsed));
        }

        private void LateUpdate()
        {
            if (finished || !overlay || !worldCamera) return;
            try
            {
                ResizeTexture();
                if (target) RenderPreview(Time.unscaledTime - startedAt);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Astral reverse dive stopped: " + exception);
                // Never strand the player behind an opaque GUI on a
                // render failure; the original game camera stays untouched.
                Finish();
            }
        }

        private void RenderPreview(float elapsed)
        {
            // Input is released immediately on closing Trance. Follow the
            // latest native camera target so looking or moving during the
            // reverse flight does not cause a snap on the final frame.
            if (nativeCamera)
            {
                worldPosition = nativeCamera.transform.position;
                worldRotation = nativeCamera.transform.rotation;
                worldFov = nativeCamera.fieldOfView;
            }
            float depth = TrancePlayerFocus.ExitCameraDepth(entryElapsed, elapsed);
            worldCamera.transform.SetPositionAndRotation(
                Vector3.Lerp(worldPosition, eyePosition, depth),
                Quaternion.Slerp(worldRotation, eyeRotation, depth));
            worldCamera.fieldOfView = Mathf.Lerp(
                worldFov, TrancePlayerFocus.AstralFov, depth);
            postProcessing?.Synchronize();
            worldCamera.Render();
            preview.enabled = true;
            preview.color = new Color(1f, 1f, 1f,
                TrancePlayerFocus.ExitWorldOpacity(entryElapsed, elapsed));
        }

        private void ResizeTexture()
        {
            var size = TrancePlayerFocus.TextureSize(Screen.width, Screen.height);
            if (size.x < 1 || size.y < 1 ||
                target && size.x == width && size.y == height) return;
            ReleaseTexture();
            width = size.x;
            height = size.y;
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = "AstralReverseDiveOnly",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            target.Create();
            worldCamera.aspect = (float)width / height;
            worldCamera.targetTexture = target;
            preview.texture = target;
        }

        private void ReleaseTexture()
        {
            if (worldCamera) worldCamera.targetTexture = null;
            if (preview) preview.texture = null;
            if (target)
            {
                target.Release();
                Destroy(target);
                target = null;
            }
        }

        private void Finish()
        {
            if (finished) return;
            finished = true;
            enabled = false;
            // The main camera was never changed. At the end of the reverse
            // flight the temporary viewpoint matches it, so removing the
            // entire fading overlay does not require a camera reset.
            if (overlay)
            {
                var old = overlay;
                overlay = null;
                old.SetActive(false);
                Destroy(old);
            }
        }

        private void Cleanup()
        {
            postProcessing?.Dispose(); postProcessing = null;
            ReleaseTexture();
            worldCamera = null;
            nativeCamera = null;
            if (cameraRoot) { Destroy(cameraRoot); cameraRoot = null; }
        }

        private void OnDisable() => Cleanup();
        private void OnDestroy() => Cleanup();
    }
}
