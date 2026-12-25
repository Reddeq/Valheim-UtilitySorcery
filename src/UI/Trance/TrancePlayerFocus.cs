using System;
using BepInEx.Logging;
using UnityEngine;

namespace ReddeqsUtilitySorcery.UI
{
    // Fly the real world camera during rendering only. The actual scene,
    // native post stack and graphics-mod camera identity stay the same.
    internal sealed class TrancePlayerFocus : MonoBehaviour
    {
        internal const float DiveSeconds = .9f;
        internal const float AstralFov = 64f;
        private const float DefaultSeatedEyeHeight = 1.28f;
        private static bool warned;
        private Player owner;
        private Transform headBone;
        private Vector3 fallbackOrigin;
        private float originalYaw, enteredAt;
        private CanvasGroup fade;
        private TranceNativeCameraDive dive;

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
                root = new GameObject("AstralDive", typeof(RectTransform));
                root.layer = parent.gameObject.layer;
                root.transform.SetParent(parent, false);
                var focus = root.AddComponent<TrancePlayerFocus>();
                focus.Initialize(parent, player, logger);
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

        private void Initialize(Transform parent, Player player, ManualLogSource logger)
        {
            owner = player;
            fallbackOrigin = owner.transform.position;
            var animator = owner.GetComponentInChildren<Animator>();
            if (animator && animator.isHuman)
                headBone = animator.GetBoneTransform(HumanBodyBones.Head);
            originalYaw = owner.transform.eulerAngles.y;
            enteredAt = Time.unscaledTime;
            var camera = GameCamera.instance
                ? GameCamera.instance.GetComponent<Camera>() : Camera.main;
            if (!camera) throw new InvalidOperationException("No Valheim camera for the trance dive.");
            fade = parent.GetComponent<CanvasGroup>() ?? parent.gameObject.AddComponent<CanvasGroup>();
            fade.alpha = EntryFogOpacity(0f);
            dive = new TranceNativeCameraDive(camera,
                () => owner ? DiveProgress(Elapsed) : 0f,
                FindEyePosition, () => Quaternion.Euler(0f, originalYaw, 0f), logger);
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
        internal static float EntryFogOpacity(float elapsed) => 1f - WorldViewOpacity(elapsed);
        internal static float ExitFogOpacity(float entryElapsed,float exitElapsed) =>
            1f - ExitWorldOpacity(entryElapsed,exitElapsed);

        private void Update()
        {
            dive?.Restore();
            if (fade) fade.alpha = EntryFogOpacity(Elapsed);
            if (!owner || ReadyForAim)
            {
                if (fade) fade.alpha = 1f;
                StopDive();
            }
        }

        internal void StopDive()
        {
            // Keep the eye position and elapsed time for the reverse flight.
            if (enabled) enabled = false;
        }
        private void Cleanup()
        {
            dive?.Dispose(); dive = null;
        }
        private void OnDisable() => Cleanup();
        private void OnDestroy() { Cleanup(); headBone = null; }
    }
}
