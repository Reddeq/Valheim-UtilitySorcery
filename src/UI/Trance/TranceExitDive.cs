using System;
using BepInEx.Logging;
using UnityEngine;

namespace ReddeqsUtilitySorcery.UI
{
    // Reverse the same native-camera flight while the screen-space fog fades.
    internal sealed class TranceExitDive : MonoBehaviour
    {
        private GameObject overlay;
        private CanvasGroup backgroundFade;
        private TranceNativeCameraDive dive;
        private Vector3 eyePosition;
        private Quaternion eyeRotation;
        private float entryElapsed, startedAt;
        private bool finished;

        internal static bool Begin(GameObject overlay, Player player,
            TrancePlayerFocus entrance, ManualLogSource logger)
        {
            if (!overlay || !player || !entrance) return false;
            var camera = GameCamera.instance
                ? GameCamera.instance.GetComponent<Camera>() : Camera.main;
            if (!camera) return false;
            GameObject root = null;
            try
            {
                root = new GameObject("AstralReverseDive", typeof(RectTransform));
                root.layer = overlay.layer;
                root.transform.SetParent(overlay.transform, false);
                var exit = root.AddComponent<TranceExitDive>();
                exit.Initialize(overlay, entrance, camera, logger);
                return true;
            }
            catch (Exception error)
            {
                if (root) { root.SetActive(false); Destroy(root); }
                logger?.LogWarning("Astral reverse camera dive unavailable; falling back to ordinary menu fade: " + error);
                return false;
            }
        }

        private void Initialize(GameObject menu, TrancePlayerFocus entrance, Camera camera, ManualLogSource logger)
        {
            overlay = menu;
            backgroundFade = menu.GetComponent<CanvasGroup>() ?? menu.AddComponent<CanvasGroup>();
            entryElapsed = Mathf.Clamp(entrance.Elapsed, 0f, TrancePlayerFocus.DiveSeconds);
            eyePosition = entrance.EyePosition;
            eyeRotation = Quaternion.Euler(0f, entrance.InitialYaw, 0f);
            startedAt = Time.unscaledTime;
            backgroundFade.alpha = TrancePlayerFocus.ExitFogOpacity(entryElapsed, 0f);
            backgroundFade.interactable = false;
            backgroundFade.blocksRaycasts = false;
            // Exit can follow a moving native viewpoint while input is free.
            dive = new TranceNativeCameraDive(camera,
                () => TrancePlayerFocus.ExitCameraDepth(entryElapsed, Time.unscaledTime-startedAt),
                () => eyePosition, () => eyeRotation, logger);
        }

        private void Update()
        {
            dive?.Restore();
            if (finished || !overlay) return;
            float elapsed = Time.unscaledTime - startedAt;
            if (elapsed >= TrancePlayerFocus.DiveSeconds) { Finish(); return; }
            if (backgroundFade)
                backgroundFade.alpha = TrancePlayerFocus.ExitFogOpacity(entryElapsed, elapsed);
        }

        private void Finish()
        {
            if (finished) return;
            finished = true;
            enabled = false;
            if (overlay)
            {
                var old = overlay; overlay = null;
                old.SetActive(false); Destroy(old);
            }
        }

        private void Cleanup() { dive?.Dispose(); dive = null; }
        private void OnDisable() => Cleanup();
        private void OnDestroy() => Cleanup();
    }
}
