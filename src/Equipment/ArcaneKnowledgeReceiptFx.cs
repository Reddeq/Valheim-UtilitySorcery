using System;
using System.Globalization;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.Equipment
{
    // One bounded, local animation per Mark. Close-together receipts are summed;
    // later receipts wait in a single aggregate rather than spawning many canvases.
    internal sealed class ArcaneKnowledgeReceiptTimeline
    {
        internal const float MergeWindow = .32f;
        internal const float FadeIn = .38f, FadeOutStart = 1.24f, Duration = 1.85f;
        private long current, pending;
        private float start;
        internal long Amount => current;
        internal bool Active => current > 0;
        internal void Grant(long amount, float now)
        {
            if (amount <= 0) return;
            Advance(now);
            if (!Active)
            {
                current = amount; start = now; return;
            }
            if (now - start < MergeWindow) current = Sum(current, amount);
            else pending = Sum(pending, amount);
        }
        internal float Advance(float now)
        {
            if (!Active) return Duration;
            var age = Math.Max(0f, now - start);
            if (age < Duration) return age;
            if (pending > 0)
            {
                current = pending; pending = 0; start = now; return 0f;
            }
            current = 0; return Duration;
        }
        internal void Clear() { current = pending = 0; start = 0; }
        private static long Sum(long a, long b) => a > long.MaxValue - b ? long.MaxValue : a + b;
        private static float Smooth(float x)
        {
            x = Math.Max(0f, Math.Min(1f, x));
            return x*x*(3f-2f*x);
        }
        internal static (float Blend, float NumberAlpha, float Rise, float Glimmer) Frame(float age, bool reduced)
        {
            float blend = Smooth(age / FadeIn) * (1f - Smooth((age - FadeOutStart) / (Duration - FadeOutStart)));
            float textAlpha = Smooth((age - .25f) / .32f) * (1f - Smooth((age - 1.34f) / .51f));
            float rise = Smooth((age - .25f) / 1.6f) * (reduced ? .30f : .95f);
            float glimmer = reduced ? 1f : 1f + .12f * blend * (float)Math.Sin(age * 11f);
            return (blend, textAlpha, rise, glimmer);
        }
    }

    // Ordinary Mark keeps its selected rune, ability reaction, tether roots and
    // colour timeline. Only render opacity is temporarily crossfaded onto the
    // exact knowledge-balance icon from the Trance UI.
    internal sealed class ArcaneKnowledgeReceiptFx : IDisposable
    {
        private static readonly int TextureId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly Color Ink = new Color(1f, .88f, .61f, 1f);
        private readonly ArcaneKnowledgeReceiptTimeline timeline = new ArcaneKnowledgeReceiptTimeline();
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private readonly Transform anchor;
        private readonly Renderer rune, glow;
        private GameObject root;
        private Renderer icon, halo;
        private RectTransform numberRect;
        private Text number;
        private Texture2D texture;
        private long displayed;
        private bool failed;
        internal bool Active => timeline.Active;

        // Only call after the currency transaction committed successfully.
        internal static void Show(Player player, long amount)
        {
            if (amount <= 0 || !PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady
                || player.IsDead() || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || (ZNet.instance && ZNet.instance.IsDedicated())) return;
            try
            {
                var controller = player.GetComponent<SorcerersMarkVisualController>();
                if (controller && controller.TryShowKnowledge(amount)) return;
                // Respect the player's hidden Mark preference and missing assets.
                // Knowledge still gets a brief native private receipt, not a forced rune.
                if (MessageHud.instance)
                    player.Message(MessageHud.MessageType.Center, FormatAmount(amount));
            }
            catch (Exception exception)
            {
                // Receipt presentation never propagates into the already committed grant.
                Debug.LogWarning("Utility Sorcery: Arcane Knowledge receipt presentation unavailable: " + exception);
            }
        }

        internal ArcaneKnowledgeReceiptFx(Transform anchor, Renderer rune, Renderer glow, Texture2D texture)
        { this.anchor = anchor; this.rune = rune; this.glow = glow; this.texture = texture; }

        internal bool Begin(long amount)
        {
            if (amount <= 0 || failed || !anchor || !rune || !glow || !texture) return false;
            try
            {
                if (!root) Create();
                timeline.Grant(amount, Time.unscaledTime);
                root.SetActive(true);
                return true;
            }
            catch (Exception exception)
            {
                failed = true; Clear(); ReleaseObjects();
                Debug.LogWarning("Utility Sorcery: Mark knowledge receipt unavailable: " + exception);
                return false;
            }
        }

        private void Create()
        {
            var font = GUIManager.Instance.AveriaSerif;
            var mesh = rune.GetComponent<MeshFilter>();
            if (!font || !mesh || !mesh.sharedMesh || !rune.sharedMaterial)
                throw new InvalidOperationException("Native Mark or Valheim text assets unavailable.");
            root = new GameObject("ArcaneKnowledgeReceipt");
            root.SetActive(false);
            root.layer = rune.gameObject.layer;
            root.transform.SetParent(anchor, false);
            // The existing Mark asset is a billboard already compensating bone
            // scale. These planes share its geometry and native depth-tested shader.
            icon = Plane("KnowledgeIcon", mesh.sharedMesh, rune.sharedMaterial, -.003f, rune.sortingOrder + 1);
            halo = Plane("KnowledgeHalo", mesh.sharedMesh, glow.sharedMaterial, -.002f, glow.sortingOrder);
            halo.transform.localScale = Vector3.one * 1.32f;
            // Keep the new planes transparent until the first sampled fade;
            // no default-material rune can flash on a grant frame.
            properties.SetTexture(TextureId, texture);
            properties.SetColor(ColorId, Color.clear);
            icon.SetPropertyBlock(properties);
            halo.SetPropertyBlock(properties);

            // Floating UI text uses the same native serif font as the Trance.
            // A world-space canvas inherits the Mark's actual billboard transform.
            var canvasObject = new GameObject("KnowledgeAmount", typeof(RectTransform), typeof(Canvas));
            canvasObject.layer = root.layer;
            numberRect = canvasObject.GetComponent<RectTransform>();
            numberRect.SetParent(root.transform, false);
            numberRect.sizeDelta = new Vector2(150f, 44f);
            numberRect.localScale = Vector3.one * .027f;
            numberRect.localPosition = new Vector3(0f, .55f, -.012f);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Utils.GetMainCamera();
            canvas.sortingOrder = rune.sortingOrder + 2;
            var label = new GameObject("Amount", typeof(RectTransform), typeof(Text));
            label.layer = root.layer;
            var rect = label.GetComponent<RectTransform>();
            rect.SetParent(numberRect, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            number = label.GetComponent<Text>();
            number.font = font;
            number.fontSize = 32;
            number.fontStyle = FontStyle.Bold;
            number.alignment = TextAnchor.MiddleCenter;
            number.horizontalOverflow = HorizontalWrapMode.Overflow;
            number.verticalOverflow = VerticalWrapMode.Overflow;
            number.resizeTextForBestFit = true;
            number.resizeTextMinSize = 14; number.resizeTextMaxSize = 32;
            number.raycastTarget = false;
            number.color = Color.clear;
            var outline = label.AddComponent<Outline>();
            outline.effectColor = new Color(.095f,.075f,.045f,.8f);
            outline.effectDistance = new Vector2(1f,-1f);
        }

        private Renderer Plane(string name, Mesh mesh, Material material, float z, int order)
        {
            var obj = new GameObject(name);
            obj.layer = root.layer;
            obj.transform.SetParent(root.transform, false);
            obj.transform.localPosition = new Vector3(0f, 0f, z);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var plane = obj.AddComponent<MeshRenderer>();
            plane.sharedMaterial = material;
            plane.sortingOrder = order;
            plane.shadowCastingMode = ShadowCastingMode.Off;
            plane.receiveShadows = false;
            plane.lightProbeUsage = LightProbeUsage.Off;
            plane.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return plane;
        }

        // Returns the blend used by the normal Rune and Glow opacity in this frame.
        internal float Render(bool visible, float markOpacity)
        {
            if (!timeline.Active) return 0f;
            if (!visible || !root) { Clear(); return 0f; }
            var age = timeline.Advance(Time.unscaledTime);
            if (!timeline.Active) { Clear(); return 0f; }
            try
            {
                bool reduced = LocalPresentationSettings.Reduced;
                var frame = ArcaneKnowledgeReceiptTimeline.Frame(age, reduced);
                var color = Ink;
                color.r *= frame.Glimmer; color.g *= frame.Glimmer; color.b *= frame.Glimmer;
                color.a = frame.Blend * Mathf.Clamp01(markOpacity);
                properties.SetTexture(TextureId, texture);
                properties.SetColor(ColorId, color);
                icon.SetPropertyBlock(properties);
                color.a *= reduced ? .20f : .42f;
                properties.SetColor(ColorId, color);
                halo.SetPropertyBlock(properties);
                if (displayed != timeline.Amount)
                {
                    displayed = timeline.Amount;
                    number.text = FormatAmount(displayed);
                }
                number.color = new Color(Ink.r, Ink.g, Ink.b, frame.NumberAlpha);
                numberRect.localPosition = new Vector3(0f, .50f + frame.Rise, -.012f);
                return frame.Blend;
            }
            catch (Exception exception)
            {
                failed = true; Clear(); ReleaseObjects();
                Debug.LogWarning("Utility Sorcery: Mark knowledge receipt interrupted: " + exception);
                return 0f;
            }
        }

        internal static string FormatAmount(long amount) => "+" + amount.ToString(CultureInfo.InvariantCulture);
        internal void Clear()
        {
            timeline.Clear(); displayed = 0;
            // Retained presentation objects must start transparent after reactivation.
            if (root) root.SetActive(false);
            if (icon && halo)
            {
                properties.SetColor(ColorId, Color.clear);
                icon.SetPropertyBlock(properties); halo.SetPropertyBlock(properties);
            }
            if (number) number.color = Color.clear;
        }
        private void ReleaseObjects()
        {
            if (root)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
            root = null; icon = null; halo = null; number = null; numberRect = null;
        }
        public void Dispose()
        {
            Clear(); ReleaseObjects(); texture = null; properties.Clear();
        }
    }
}
