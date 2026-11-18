using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // Lightweight GPU reveal + three drifting UI groups.
    // No vertex effects, text outlines, extra cameras or per-letter objects.
    // If the optional Unity-built shader bundle is not available, the panel
    // still has a readable CanvasGroup reveal and gentle movement.
    internal sealed class TranceFogWriting : MonoBehaviour
    {
        // A visible, deliberate reveal; the old 0.68 s fade felt instant
        // against the bright, moving mist. A short hold makes it readable.
        internal const float RevealSeconds = 1.65f;
        internal const float RevealDelay = .12f;
        internal const float HoverPeriod = 8.6f;
        internal static readonly Color BodyInk = new Color(.095f, .20f, .25f, 1f);
        internal static readonly Color AccentInk = new Color(.045f, .145f, .20f, 1f);
        private static bool fallbackLogged;
        // Resolving Unity property IDs in a static initializer makes pure
        // .NET tests fail before they can call our calculation helpers.
        private int revealId, modeId, noiseId;
        private RectTransform detailsViewport, actions, balance;
        private Vector2 detailsOrigin, actionsOrigin, balanceOrigin;
        private CanvasGroup panelGroup, detailsGroup, actionsGroup, noticeGroup;
        private bool balanceOriginCaptured;
        private Material material, outgoingMaterial;
        private RectTransform outgoingDetails, outgoingActions;
        private float outgoingAt = -1f;
        private CanvasGroup outgoingDetailsGroup, outgoingActionsGroup;
        private Texture2D noise;
        private AssetBundle shaderBundle;
        private Shader shader;
        private float started, entryOpacity, reveal;
        private bool disposed, entryStarted;
        private Effects.TranceMistVfx mist;

        internal static float Revealed(float elapsed) =>
            Mathf.SmoothStep(0f, 1f,
                Mathf.Clamp01((elapsed - RevealDelay) / RevealSeconds));

        // An entire block seems to rise out of the haze while fading in;
        // no glyph transforms or vertex effects are involved.
        internal static Vector2 ArrivalOffset(float progress, float x, float y) =>
            new Vector2(x, y) * (1f - Mathf.SmoothStep(0f, 1f,
                Mathf.Clamp01(progress)));

        internal static Vector2 Drift(float time, float phase, float horizontal, float vertical) =>
            new Vector2(Mathf.Sin(time * (2f * Mathf.PI / HoverPeriod) + phase) * horizontal,
                Mathf.Sin(time * (2f * Mathf.PI / (HoverPeriod * 1.31f)) + phase * 1.7f) * vertical);

        internal void Initialize(CanvasGroup group)
        {
            panelGroup = group;
            started = Time.unscaledTime;
            // This optional shader is shipped as a Unity-built AssetBundle.
            // A raw ShaderLab source file is NOT a runtime shader.
            try
            {
                var bytes = ReadShaderBytes();
                if (bytes == null)
                {
                    if (!fallbackLogged)
                    {
                        fallbackLogged = true;
                        Debug.LogWarning("Utility Sorcery: TranceFog UI AssetBundle not built; "
                            + "using safe CanvasGroup dissolve and low-poly mist clearing. "
                            + "Run tools/BuildTranceFog.ps1 in Unity, then rebuild the DLL.");
                    }
                    return;
                }
                shaderBundle = AssetBundle.LoadFromMemory(bytes);
                if (!shaderBundle) return;
                var loaded = shaderBundle.LoadAllAssets<Shader>();
                shader = loaded != null && loaded.Length > 0 ? loaded[0] : null;
                if (!shader || !shader.isSupported)
                {
                    shader = null;
                    if (!fallbackLogged)
                    {
                        fallbackLogged = true;
                        Debug.LogWarning("Utility Sorcery: TranceFog GPU shader unsupported; "
                            + "using CanvasGroup/mesh fallback.");
                    }
                    return;
                }
                // Native shader calls are allowed here, inside live Unity.
                revealId = Shader.PropertyToID("_Reveal");
                modeId = Shader.PropertyToID("_Mode");
                noiseId = Shader.PropertyToID("_NoiseTex");
                noise = CreateNoise();
                material = new Material(shader) { name = "TranceFogWritingText" };
                material.SetTexture(noiseId, noise);
                material.SetFloat(modeId, 0f);
                material.SetFloat(revealId, 0f);
                outgoingMaterial = new Material(material) { name = "TranceFogOutgoingText" };
                outgoingMaterial.SetFloat(revealId, 1f);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Utility Sorcery: fog text shader unavailable; " +
                    "using ordinary animated text. " + e.Message);
                shader = null;
                if (material) Destroy(material);
                material = null;
                if (noise) Destroy(noise);
                noise = null;
                if (shaderBundle) shaderBundle.Unload(false);
                shaderBundle = null;
            }
        }

        private static byte[] ReadShaderBytes()
        {
            var folder = Path.GetDirectoryName(typeof(TranceFogWriting).Assembly.Location);
            var external = Path.Combine(folder, "assets", "ui", "trance", "trancefog");
            if (File.Exists(external)) return File.ReadAllBytes(external);
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(
                "ReddeqsUtilitySorcery.Assets.trancefog"))
            {
                if (stream == null) return null;
                using (var memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    return memory.ToArray();
                }
            }
        }

        private static Texture2D CreateNoise()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
            {
                name = "TranceFogNoise64",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            var rng = new System.Random(71082);
            for (int i = 0; i < pixels.Length; i++)
            {
                byte v = (byte)rng.Next(0, 256);
                pixels[i] = new Color32(v, v, v, 255);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        internal void Attach(RectTransform viewport, RectTransform details,
            RectTransform actionArea, RectTransform balanceArea, Text notice,
            Effects.TranceMistVfx mistEffect)
        {
            detailsViewport = viewport;
            actions = actionArea;
            balance = balanceArea;
            detailsGroup = details.gameObject.AddComponent<CanvasGroup>();
            actionsGroup = actionArea.gameObject.AddComponent<CanvasGroup>();
            noticeGroup = notice.gameObject.AddComponent<CanvasGroup>();
            foreach (var g in new[] { detailsGroup, actionsGroup, noticeGroup })
            {
                g.blocksRaycasts = true;
                g.interactable = true;
            }
            mist = mistEffect;
            if (mist) mist.ConfigureTextClearing(shader, noise,
                (RectTransform)transform);
        }

        // Preserve the hue of ability/state labels but cap their brightness
        // for readability on white fog. Neutral text remains cold, dark ink.
        internal static Color ReadableInk(Color? semantic, bool accent)
        {
            if (!semantic.HasValue) return accent ? AccentInk : BodyInk;
            var color = semantic.Value;
            float top = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
            if (top <= .001f) return BodyInk;
            return new Color(.045f + .19f * color.r / top,
                .065f + .18f * color.g / top,
                .08f + .17f * color.b / top, 1f);
        }

        internal void Register(Text text, bool accent = false, Color? semantic = null)
        {
            if (!text) return;
            text.color = ReadableInk(semantic, accent);
            if (material) text.material = material;
        }

        internal void SetRestPositions()
        {
            if (detailsViewport) detailsOrigin = detailsViewport.anchoredPosition;
            if (actions) actionsOrigin = actions.anchoredPosition;
            if (balance && !balanceOriginCaptured)
            {
                balanceOrigin = balance.anchoredPosition;
                balanceOriginCaptured = true;
            }
        }

        // Move old page children into two short-lived noninteractive layers.
        // No text objects or glyph meshes are cloned. A second copy of the
        // same lightweight GPU material dissolves them during the crossfade.
        internal void CaptureOutgoing(RectTransform details, RectTransform actionsArea)
        {
            ClearOutgoing();
            if (!details || !actionsArea || details.childCount + actionsArea.childCount == 0)
                return;
            outgoingDetails = MoveChildrenToOutgoing(details, out outgoingDetailsGroup);
            outgoingActions = MoveChildrenToOutgoing(actionsArea, out outgoingActionsGroup);
            outgoingAt = Time.unscaledTime;
            if (outgoingMaterial)
                outgoingMaterial.SetFloat(revealId, 1f);
        }

        private RectTransform MoveChildrenToOutgoing(RectTransform source,
            out CanvasGroup group)
        {
            var holder = new GameObject("OutgoingGhostWriting",
                typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            holder.gameObject.layer = source.gameObject.layer;
            holder.SetParent(source.parent, false);
            holder.anchorMin = source.anchorMin;
            holder.anchorMax = source.anchorMax;
            holder.pivot = source.pivot;
            holder.sizeDelta = source.sizeDelta;
            holder.anchoredPosition = source.anchoredPosition;
            holder.SetSiblingIndex(source.GetSiblingIndex() + 1);
            group = holder.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            for (int i = source.childCount - 1; i >= 0; i--)
            {
                var child = source.GetChild(i);
                child.SetParent(holder, false);
            }
            if (outgoingMaterial)
                foreach (var t in holder.GetComponentsInChildren<Text>(true))
                    t.material = outgoingMaterial;
            return holder;
        }

        private void ClearOutgoing()
        {
            outgoingAt = -1f;
            if (outgoingDetails)
            {
                outgoingDetails.gameObject.SetActive(false);
                Destroy(outgoingDetails.gameObject);
            }
            if (outgoingActions)
            {
                outgoingActions.gameObject.SetActive(false);
                Destroy(outgoingActions.gameObject);
            }
            outgoingDetails = outgoingActions = null;
            outgoingDetailsGroup = outgoingActionsGroup = null;
        }

        internal void Pulse()
        {
            started = Time.unscaledTime;
            reveal = 0f;
            ApplyReveal();
        }

        internal void SetEntryOpacity(float alpha)
        {
            alpha = Mathf.Clamp01(alpha);
            if (!entryStarted && alpha > .001f)
            {
                entryStarted = true;
                Pulse();
            }
            if (Mathf.Abs(entryOpacity - alpha) < .0001f) return;
            entryOpacity = alpha;
            ApplyReveal();
        }

        private void ApplyReveal()
        {
            if (!panelGroup) return;
            if (material)
                material.SetFloat(revealId, reveal);
            // Parent controls ONLY initial entry / exit. New page groups
            // dissolve independently from the outgoing copies, even with
            // no shader bundle; never hide outgoing text with parent alpha.
            panelGroup.alpha = entryOpacity;
            bool readyForInput = entryOpacity > .98f;
            panelGroup.blocksRaycasts = panelGroup.interactable = readyForInput;
            float incomingAlpha = material ? 1f : reveal;
            if (detailsGroup) detailsGroup.alpha = incomingAlpha;
            if (actionsGroup) actionsGroup.alpha = incomingAlpha;
            if (noticeGroup) noticeGroup.alpha = incomingAlpha;
            // Do not disable new page buttons for 1.65 seconds: old
            // outgoing controls are blocked by their own CanvasGroups.
            if (mist) mist.SetTextClearing(entryOpacity * reveal);
        }

        private void Update()
        {
            if (disposed) return;
            if (outgoingAt >= 0f)
            {
                // Exit overlaps the new page, but gives the old text enough
                // time to visibly dissipate before being destroyed.
                float remaining = 1f - Revealed((Time.unscaledTime - outgoingAt) * 1.55f);
                if (outgoingMaterial) outgoingMaterial.SetFloat(revealId, remaining);
                if (outgoingDetailsGroup)
                    outgoingDetailsGroup.alpha = outgoingMaterial ? 1f : remaining;
                if (outgoingActionsGroup)
                    outgoingActionsGroup.alpha = outgoingMaterial ? 1f : remaining;
                if (remaining <= .001f) ClearOutgoing();
            }
            float next = Revealed(Time.unscaledTime - started);
            if (!Mathf.Approximately(reveal, next))
            {
                reveal = next;
                ApplyReveal();
            }

            // Slow but perceptible motion: the descriptive page breathes
            // ~12 px horizontally / ~10 px vertically. Controls barely move
            // so their native click/hover targets remain predictable.
            float time = Time.unscaledTime;
            if (detailsViewport)
                detailsViewport.anchoredPosition = detailsOrigin +
                    Drift(time, .2f, 12f, 10f) +
                    ArrivalOffset(reveal, 9f, -18f);
            if (actions)
                actions.anchoredPosition = actionsOrigin +
                    Drift(time, 2.5f, 2.5f, 2f) +
                    ArrivalOffset(reveal, 3f, -6f);
            if (balance)
                balance.anchoredPosition = balanceOrigin +
                    Drift(time, 4.1f, 5f, 4f) +
                    ArrivalOffset(reveal, 3f, -5f);
        }

        private void OnDestroy()
        {
            disposed = true;
            ClearOutgoing();
            if (mist) mist.ClearTextClearing();
            if (outgoingMaterial) Destroy(outgoingMaterial);
            if (material) Destroy(material);
            if (noise) Destroy(noise);
            if (shaderBundle) shaderBundle.Unload(false);
        }
    }
}
