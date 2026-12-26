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
        // Shader property IDs are resolved only while the Unity scene is live.
        private readonly RawImage[] clouds = new RawImage[CloudCount];
        private CanvasGroup group;
        private Material[] clearingMaterials;
        private RectTransform clearingArea;
        private float clearStrength;
        private float elapsed;
        private float fadeOutElapsed, fadeOutStart;
        private CanvasGroup closingOverlay;
        private static bool warnedUnavailable;
        private bool dense;
        private TranceLightningGraphic lightning;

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
                int albedoMap = Shader.PropertyToID("_AlbedoMap");
                var texture = material && material.HasProperty(albedoMap) ? material.GetTexture(albedoMap) : null;
                if (!texture)
                {
                    if (!warnedUnavailable)
                    {
                        warnedUnavailable = true;
                        log.LogWarning("Trance mist texture unavailable; keeping the normal trance backdrop.");
                    }
                    return null;
                }

                root = new GameObject("TranceMist", typeof(RectTransform),
                    typeof(CanvasGroup), typeof(Canvas));
                root.layer = overlay.gameObject.layer;
                var rect = root.GetComponent<RectTransform>();
                rect.SetParent(overlay, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var effect = root.AddComponent<TranceMistVfx>();
                effect.Initialize(texture, dense);
                try { effect.lightning = TranceLightningGraphic.Create(root.transform); }
                catch (Exception error) { log.LogWarning("Cannot create trance lightning: " + error.Message); }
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
                var cloud = new GameObject("MistCloud", typeof(RectTransform), typeof(TranceFogClearingImage));
                cloud.layer = gameObject.layer;
                cloud.transform.SetParent(transform, false);
                var image = cloud.GetComponent<RawImage>();
                image.texture = texture;
                image.raycastTarget = false;
                clouds[i] = image;
            }
            Animate();
        }

        internal void SetLightningAbilities(Progression.PlayerSorceryData data, Abilities.AbilityRegistry registry,
            Func<Abilities.AbilityDefinition, Color> resolveColor)
        {
            if (lightning) lightning.SetLearned(data, registry, resolveColor);
        }

        internal void StopLightning()
        {
            if (lightning) lightning.Stop();
        }

        private void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            if (closingOverlay)
            {
                // Fade from the current visible opacity, including closing during fade-in.
                // Keep the cloud group frozen and fade its parent with the dark backdrop.
                fadeOutElapsed += Time.unscaledDeltaTime;
                closingOverlay.alpha = fadeOutStart * (1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.Clamp01(fadeOutElapsed / FadeInSeconds)));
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

        // The optional GPU shader cuts a soft, feathered opening in the
        // existing six moving fog layers; no more fog objects are created.
        internal void ConfigureTextClearing(Shader shader, Texture noise,
            RectTransform area)
        {
            ClearTextClearing();
            if (!area) return;
            clearingArea = area;
            // When no precompiled shader is installed, keep a tiny 12x12
            // alpha mesh only while the text opening is visible.
            if (!shader) return;
            try
            {
                clearingMaterials = new Material[CloudCount];
                for (int i = 0; i < CloudCount; i++)
                {
                    var material = new Material(shader)
                    {
                        name = "TranceFogSoftOpening_" + i
                    };
                    material.SetFloat("_Mode", 1f);
                    material.SetFloat("_Reveal", 1f);
                    if (noise) material.SetTexture("_NoiseTex", noise);
                    clearingMaterials[i] = material;
                    clouds[i].material = material;
                }
                if (lightning) lightning.BindClouds(shader, clouds);
            }
            catch (Exception error)
            {
                ClearTextClearing();
                clearingArea = area;
                Debug.LogWarning("Utility Sorcery: GPU mist clearing disabled; "
                    + "using low-vertex UI fallback: " + error.Message);
            }
        }

        internal void SetTextClearing(float value)
        {
            clearStrength = Mathf.Clamp01(value);
        }

        internal void ClearTextClearing()
        {
            if (lightning) lightning.ReleaseClouds();
            clearStrength = 0f;
            clearingArea = null;
            for (int i = 0; i < clouds.Length; i++)
                if (clouds[i] is TranceFogClearingImage fallback)
                    fallback.SetOpening(Vector2.zero, Vector2.one, 0f);
            if (clearingMaterials == null) return;
            for (int i = 0; i < clearingMaterials.Length; i++)
            {
                if (clouds[i]) clouds[i].material = null;
                if (clearingMaterials[i]) Destroy(clearingMaterials[i]);
            }
            clearingMaterials = null;
        }

        internal void FadeOut(GameObject overlay)
        {
            if (closingOverlay) return;
            closingOverlay = overlay.GetComponent<CanvasGroup>() ?? overlay.AddComponent<CanvasGroup>();
            fadeOutStart = closingOverlay.alpha;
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
                // Astral mode now has a real moving world camera. Avoid the
                // former center-expanding mist tunnel: it made the fog look
                // like it was rushing toward a stationary viewpoint.
                var rect = clouds[i].rectTransform;
                rect.anchorMin = center - halfSize;
                rect.anchorMax = center + halfSize;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                clouds[i].color = new Color(0.88f, 0.92f, 0.94f,
                    (dense ? 0.88f : 0.73f) + Mathf.Sin(elapsed * 0.17f + phase) * (dense ? 0.05f : 0.07f));
                // Convert the text rectangle to THIS cloud's local UI units.
                // Clouds move independently, but the opening stays behind
                // the writing instead of following any individual cloud.
                if (clearingArea)
                {
                    var areaCenter = clearingArea.TransformPoint(clearingArea.rect.center);
                    var cloudCenter = rect.InverseTransformPoint(areaCenter);
                    var ratioX = Mathf.Abs(clearingArea.lossyScale.x /
                        Mathf.Max(.001f, Mathf.Abs(rect.lossyScale.x)));
                    var ratioY = Mathf.Abs(clearingArea.lossyScale.y /
                        Mathf.Max(.001f, Mathf.Abs(rect.lossyScale.y)));
                    var centerPosition = new Vector2(cloudCenter.x, cloudCenter.y);
                    var radius = new Vector2(
                        (clearingArea.rect.width * .48f + 22f) * ratioX,
                        (clearingArea.rect.height * .43f + 12f) * ratioY);
                    if (clearingMaterials != null)
                    {
                        var mat = clearingMaterials[i];
                        mat.SetVector("_ClearCenter", new Vector4(centerPosition.x, centerPosition.y, 0, 0));
                        mat.SetVector("_ClearRadius", new Vector4(radius.x, radius.y, 0, 0));
                        mat.SetFloat("_ClearStrength", clearStrength);
                    }
                    else if (clouds[i] is TranceFogClearingImage fallback)
                        fallback.SetOpening(centerPosition, radius, clearStrength);
                }
            }
        }

        private void OnDestroy() => ClearTextClearing();
        // The overlay destroys the graphics; the borrowed vanilla texture is never destroyed.
    }

    // Fallback when the compiled shader bundle is unavailable. Each existing
    // mist image gets a few extra vertices ONLY while a local clearing is shown.
    // 12x12 vertices across six images is far cheaper than per-letter effects.
    internal sealed class TranceFogClearingImage : RawImage
    {
        private Vector2 center, radius;
        private float clearing;

        internal void SetOpening(Vector2 newCenter, Vector2 newRadius, float strength)
        {
            strength = Mathf.Clamp01(strength);
            if (strength <= .001f && clearing <= .001f) return;
            center = newCenter;
            radius = new Vector2(Mathf.Max(1f, newRadius.x), Mathf.Max(1f, newRadius.y));
            clearing = strength;
            SetVerticesDirty();
        }

        internal static float RemainingOpacity(float normalizedDistance, float strength)
        {
            float t = Mathf.Clamp01((normalizedDistance - .55f) / .73f);
            float smooth = t * t * (3f - 2f * t);
            return 1f - .66f * (1f - smooth) * Mathf.Clamp01(strength);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            if (clearing <= .001f)
            {
                base.OnPopulateMesh(vh);
                return;
            }
            vh.Clear();
            const int segments = 12;
            var box = GetPixelAdjustedRect();
            var uv = uvRect;
            for (int y = 0; y <= segments; y++)
            {
                float fy = (float)y / segments;
                for (int x = 0; x <= segments; x++)
                {
                    float fx = (float)x / segments;
                    var p = new Vector2(Mathf.Lerp(box.xMin, box.xMax, fx),
                        Mathf.Lerp(box.yMin, box.yMax, fy));
                    var d = new Vector2((p.x - center.x) / radius.x,
                        (p.y - center.y) / radius.y).magnitude;
                    var c = (Color)color;
                    c.a *= RemainingOpacity(d, clearing);
                    var v = UIVertex.simpleVert;
                    v.position = p;
                    v.color = (Color32)c;
                    v.uv0 = new Vector2(Mathf.Lerp(uv.xMin, uv.xMax, fx),
                        Mathf.Lerp(uv.yMin, uv.yMax, fy));
                    vh.AddVert(v);
                }
            }
            for (int y = 0; y < segments; y++)
                for (int x = 0; x < segments; x++)
                {
                    int a = y * (segments + 1) + x;
                    vh.AddTriangle(a, a + segments + 1, a + 1);
                    vh.AddTriangle(a + 1, a + segments + 1, a + segments + 2);
                }
        }
    }
}
