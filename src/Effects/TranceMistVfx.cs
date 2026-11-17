using System;
using BepInEx.Logging;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.Effects
{
    // Owned by the trance overlay: no world object, weather change or network view.
    internal sealed class TranceMistVfx : MonoBehaviour
    {
        private const int CloudCount = 6;
        private const float FadeInSeconds = 1.2f;
        private static readonly int AlbedoMap = Shader.PropertyToID("_AlbedoMap");
        private readonly RawImage[] clouds = new RawImage[CloudCount];
        private CanvasGroup group;
        private float elapsed;
        private float fadeOutElapsed;
        private CanvasGroup closingOverlay;
        private static bool warnedUnavailable;
        private bool dense;

        internal static TranceMistVfx Create(Transform overlay, ManualLogSource log, bool dense = false)
        {
            GameObject root = null;
            try
            {
                // Read the texture only. Instantiating this vanilla prefab would also
                // instantiate its ZNetView; its lit world shader is unsuitable for UI.
                var prefab = PrefabManager.Instance.GetPrefab(ModConstants.TranceMistSourcePrefab);
                var renderer = prefab ? prefab.GetComponent<ParticleSystemRenderer>() : null;
                var material = renderer ? renderer.sharedMaterial : null;
                var texture = material && material.HasProperty(AlbedoMap) ? material.GetTexture(AlbedoMap) : null;
                if (!texture)
                {
                    if (!warnedUnavailable)
                    {
                        warnedUnavailable = true;
                        log.LogWarning("Trance mist texture unavailable; keeping the normal trance backdrop.");
                    }
                    return null;
                }

                root = new GameObject("TranceMist", typeof(RectTransform), typeof(CanvasGroup));
                root.layer = overlay.gameObject.layer;
                var rect = root.GetComponent<RectTransform>();
                rect.SetParent(overlay, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var effect = root.AddComponent<TranceMistVfx>();
                effect.Initialize(texture, dense);
                return effect;
            }
            catch (Exception exception)
            {
                // Presentation failure must not prevent opening or closing progression UI.
                if (root) { root.SetActive(false); Destroy(root); }
                log.LogWarning("Cannot create local trance mist: " + exception);
                return null;
            }
        }

        private void Initialize(Texture texture, bool dense)
        {
            this.dense = dense;
            group = GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            for (var i = 0; i < CloudCount; i++)
            {
                var cloud = new GameObject("MistCloud", typeof(RectTransform), typeof(RawImage));
                cloud.layer = gameObject.layer;
                cloud.transform.SetParent(transform, false);
                var image = cloud.GetComponent<RawImage>();
                image.texture = texture;
                image.raycastTarget = false;
                clouds[i] = image;
            }
            Animate();
        }

        private void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            if (closingOverlay)
            {
                // Fade from the current visible opacity, including closing during fade-in.
                // Keep the cloud group frozen and fade its parent with the dark backdrop.
                fadeOutElapsed += Time.unscaledDeltaTime;
                closingOverlay.alpha = 1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.Clamp01(fadeOutElapsed / FadeInSeconds));
                if (fadeOutElapsed >= FadeInSeconds)
                {
                    closingOverlay.gameObject.SetActive(false);
                    Destroy(closingOverlay.gameObject);
                    return;
                }
            }
            else group.alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / FadeInSeconds));
            Animate();
        }

        internal void FadeOut(GameObject overlay)
        {
            if (closingOverlay) return;
            closingOverlay = overlay.AddComponent<CanvasGroup>();
            closingOverlay.interactable = false;
            closingOverlay.blocksRaycasts = false;
            fadeOutElapsed = 0f;
        }

        private void Animate()
        {
            for (var i = 0; i < CloudCount; i++)
            {
                var phase = i * 1.7f;
                var center = new Vector2(0.12f + (i % 3) * 0.38f, i < 3 ? 0.24f : 0.76f);
                center += new Vector2(Mathf.Sin(elapsed * 0.13f + phase) * 0.08f,
                    Mathf.Cos(elapsed * 0.09f + phase) * 0.07f);
                var halfSize = new Vector2(0.60f, 0.70f);
                if (dense)
                {
                    // A brief outward-moving tunnel of mist accompanies the
                    // first-person camera dive; after 0.9 s it settles into
                    // the same drifting field used by classic Trance.
                    var dive = Mathf.SmoothStep(0f, 1f,
                        Mathf.Clamp01(elapsed / 0.9f));
                    center = Vector2.Lerp(new Vector2(.5f, .5f), center, dive);
                    halfSize = Vector2.Lerp(new Vector2(.18f, .22f), halfSize, dive);
                }
                var rect = clouds[i].rectTransform;
                rect.anchorMin = center - halfSize;
                rect.anchorMax = center + halfSize;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                clouds[i].color = new Color(0.88f, 0.92f, 0.94f,
                    (dense ? 0.88f : 0.73f) + Mathf.Sin(elapsed * 0.17f + phase) * (dense ? 0.05f : 0.07f));
            }
        }
        // The overlay destroys the graphics; the borrowed vanilla texture is never destroyed.
    }
}
