using System;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.Effects
{
    // One ambient, local UI graphic. It borrows the same lifetime and fade as
    // the fog canvas, never creates world objects, and uses its own RNG.
    internal sealed class TranceLightningGraphic : Graphic
    {
        private static readonly string[] AbilityIdsInPalette =
        {
            AbilityIds.Telekinesis, AbilityIds.Shift, AbilityIds.Clairvoyance
        };
        private const float Peak = .185f;
        private const float InitialDelay = 1.6f;
        private readonly System.Random random = new System.Random();
        private readonly Color[] palette = new Color[3];
        private readonly TranceDischarge discharge = new TranceDischarge();
        private RawImage[] clouds;
        private RectTransform source;
        private Material lighting;
        private CanvasGroup opacity;
        private Vector2 origin;
        private int allowed, active = -1;
        private float wait, age;

        internal static TranceLightningGraphic Create(Transform parent)
        {
            var root = new GameObject("TranceLightning", typeof(RectTransform),
                typeof(CanvasGroup), typeof(CanvasRenderer), typeof(TranceLightningGraphic));
            try
            {
                root.layer = parent.gameObject.layer;
                var rect = root.GetComponent<RectTransform>();
                rect.SetParent(parent, false);
                // Leave the foremost moving veil between the viewer and the discharge.
                rect.SetSiblingIndex(Math.Max(0, rect.GetSiblingIndex() - 1));
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var graphic = root.GetComponent<TranceLightningGraphic>();
                graphic.raycastTarget = false;
                graphic.opacity = root.GetComponent<CanvasGroup>();
                graphic.opacity.alpha = 0f;
                graphic.opacity.interactable = false;
                graphic.opacity.blocksRaycasts = false;
                return graphic;
            }
            catch
            {
                root.SetActive(false);
                Destroy(root);
                throw;
            }
        }

        internal void BindClouds(Shader shader, RawImage[] layers)
        {
            // An older loose bundle may still override the embedded one.
            if (shader.FindPropertyIndex("_BoltDepth") < 0) return;
            lighting = new Material(shader) { name = "TranceCloudLight" };
            lighting.EnableKeyword("TRANCE_LIGHTNING");
            lighting.SetTexture("_NoiseTex", layers[0].texture);
            clouds = layers;
            material = lighting;
            if (active >= 0)
            {
                SelectCloud();
                SetVerticesDirty();
            }
        }

        internal void ReleaseClouds()
        {
            if (!lighting) return;
            material = null;
            Destroy(lighting);
            lighting = null;
            clouds = null;
            source = null;
            // The default UI material must never draw the scattering quad as a solid tile.
            if (active >= 0) SetVerticesDirty();
        }

        protected override void OnDestroy()
        {
            ReleaseClouds();
            base.OnDestroy();
        }

        // Slot assignment, skill level and modifiers do not control the storm.
        // Only the three actually learned base abilities are eligible.
        internal static int LearnedMask(PlayerSorceryData data)
        {
            if (data?.learnedAbilities == null) return 0;
            int mask = 0;
            for (int i = 0; i < AbilityIdsInPalette.Length; ++i)
                if (SorceryProgression.FindAbility(data, AbilityIdsInPalette[i]) != null)
                    mask |= 1 << i;
            return mask;
        }

        internal static int ChooseColor(int mask, int draw)
        {
            int count = 0;
            for (int i = 0; i < 3; ++i)
                if ((mask & (1 << i)) != 0) ++count;
            if (count == 0) return -1;
            int selected = Math.Max(0, draw) % count;
            for (int i = 0; i < 3; ++i)
                if ((mask & (1 << i)) != 0 && selected-- == 0) return i;
            return -1;
        }

        // A single short, soft pulse rather than strobing the whole screen.
        internal static float Envelope(float seconds, float duration)
        {
            if (seconds <= 0f || seconds >= duration) return 0f;
            float t = seconds / duration;
            return t < Peak ? Mathf.SmoothStep(0f, 1f, t / Peak)
                : 1f - Mathf.SmoothStep(0f, 1f, (t - Peak) / (1f - Peak));
        }

        internal void SetLearned(PlayerSorceryData data, AbilityRegistry registry,
            Func<AbilityDefinition, Color> resolveColor)
        {
            int next = LearnedMask(data);
            for (int i = 0; i < 3; ++i)
            {
                if ((next & (1 << i)) == 0) continue;
                if (registry.TryGet(AbilityIdsInPalette[i], out var ability))
                    palette[i] = resolveColor(ability.Definition);
                else next &= ~(1 << i);
            }
            if (allowed == 0 && next != 0) wait = InitialDelay + Range(0f, 1.1f);
            allowed = next;
            if (active >= 0 && (allowed & (1 << active)) == 0) EndPulse();
        }

        internal void Stop()
        {
            allowed = 0;
            EndPulse();
        }

        private void Update()
        {
            if (!opacity) return;
            // Do not show flashes with the existing accessibility setting.
            if (allowed == 0 || LocalPresentationSettings.Reduced)
            {
                if (active >= 0) EndPulse();
                return;
            }
            float dt = Time.unscaledDeltaTime;
            if (active >= 0)
            {
                age += dt;
                if (age >= discharge.Duration) EndPulse();
                else opacity.alpha = Envelope(age, discharge.Duration);
                return;
            }
            wait -= dt;
            if (wait > 0f) return;
            active = ChooseColor(allowed, random.Next(6));
            if (active < 0) return;
            age = 0f;
            opacity.alpha = 0f;
            MakeBolt();
            SetVerticesDirty();
        }

        private void EndPulse()
        {
            active = -1;
            if (opacity) opacity.alpha = 0f;
            SetVerticesDirty();
            wait = Range(2.8f, 5.2f);
        }

        private float Range(float a, float b) => a + (b - a) * (float)random.NextDouble();

        private void MakeBolt()
        {
            // Prefer the margins, away from the central rune and information
            // panel. Geometry scales with the short side of the viewport.
            switch (random.Next(6))
            {
                case 0: origin = new Vector2(Range(.14f, .31f), Range(.17f, .30f)); break;
                case 1: origin = new Vector2(Range(.14f, .31f), Range(.70f, .83f)); break;
                case 2: origin = new Vector2(Range(.69f, .86f), Range(.17f, .30f)); break;
                case 3: origin = new Vector2(Range(.69f, .86f), Range(.70f, .83f)); break;
                case 4: origin = new Vector2(Range(.36f, .64f), Range(.13f, .22f)); break;
                default: origin = new Vector2(Range(.36f, .64f), Range(.78f, .87f)); break;
            }
            discharge.Generate(random);
            if (lighting) SelectCloud();
        }

        private void SelectCloud()
        {
            // Lock to one moving cloud for this pulse. Switching at a boundary pops shadows.
            float nearest = float.MaxValue;
            foreach (var cloud in clouds)
            {
                var rect = cloud.rectTransform;
                float distance = ((rect.anchorMin + rect.anchorMax) * .5f - origin).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                source = rect;
            }
            lighting.SetVectorArray("_BoltSpans", discharge.LightSpans);
            lighting.SetFloat("_BoltDepth", discharge.Depth);
        }

        private void LateUpdate()
        {
            if (active < 0 || !lighting || !source) return;
            var size = rectTransform.rect.size;
            float scale = Mathf.Min(size.x, size.y);
            if (scale <= 0f) return;
            var uv = origin - source.anchorMin;
            var span = source.anchorMax - source.anchorMin;
            lighting.SetVector("_BoltCloud", new Vector4(uv.x / span.x, uv.y / span.y,
                scale / (size.x * span.x), scale / (size.y * span.y)));
            lighting.SetFloat("_Channel", 1f - Mathf.SmoothStep(0f, 1f, (age / discharge.Duration - Peak) / .4f));
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (active < 0) return;
            var box = GetPixelAdjustedRect();
            float scale = Mathf.Min(box.width, box.height);
            if (scale <= 0f) return;
            var center = new Vector2(box.xMin + origin.x * box.width, box.yMin + origin.y * box.height);
            var tint = palette[active];
            var core = Color.Lerp(tint, Color.white, .80f);
            if (lighting)
            {
                // Only shade a local patch; the six full-size fog images stay cheap.
                const float r = .37f;
                Vertex(vh, center, scale, new Vector2(-r, -r), tint, discharge.Intensity, false);
                Vertex(vh, center, scale, new Vector2(-r, r), tint, discharge.Intensity, false);
                Vertex(vh, center, scale, new Vector2(r, r), tint, discharge.Intensity, false);
                Vertex(vh, center, scale, new Vector2(r, -r), tint, discharge.Intensity, false);
                vh.AddTriangle(0, 1, 2);
                vh.AddTriangle(0, 2, 3);
            }
            for (int i = 0; i < discharge.Count; ++i)
            {
                var path = discharge.Paths[i];
                float width = discharge.Width * (.26f + .74f * path.Power);
                float strength = discharge.Intensity * Mathf.Sqrt(path.Power);
                Ribbon(vh, path, center, scale, width * .008f, tint, strength * .57f);
                Ribbon(vh, path, center, scale, width * .0019f, core, strength);
            }
        }

        private void Ribbon(VertexHelper vh, TranceDischarge.Path channel, Vector2 center,
            float scale, float width, Color tint, float strength)
        {
            int start = vh.currentVertCount;
            var path = channel.Points;
            for (int i = 0; i <= channel.Segments; ++i)
            {
                Vector2 along = (path[Math.Min(i + 1, channel.Segments)] -
                    path[Math.Max(i - 1, 0)]).normalized;
                float t = (float)i / channel.Segments;
                float fade = Mathf.Clamp01((1f - t) * 5f);
                if (channel == discharge.Paths[0] && discharge.Kind != TranceDischarge.Shape.Web)
                    fade *= Mathf.Clamp01(t * 7f);
                var side = new Vector2(-along.y, along.x) * width * (.55f + .45f * fade);
                Vertex(vh, center, scale, path[i] - side, tint, 0f);
                Vertex(vh, center, scale, path[i], tint, strength * fade);
                Vertex(vh, center, scale, path[i] + side, tint, 0f);
                if (i == 0) continue;
                int a = start + (i - 1) * 3, b = a + 3;
                for (int j = 0; j < 2; ++j)
                {
                    vh.AddTriangle(a + j, b + j, a + j + 1);
                    vh.AddTriangle(a + j + 1, b + j, b + j + 1);
                }
            }
        }

        private static void Vertex(VertexHelper vh, Vector2 center, float scale, Vector2 point,
            Color tint, float alpha, bool filament = true)
        {
            var v = UIVertex.simpleVert;
            v.position = center + point * scale;
            tint.a = alpha;
            v.color = tint;
            // Pack the draw kind in U without requiring extra channels on the parent Canvas.
            v.uv0 = new Vector2(point.x + (filament ? 2f : 0f), point.y);
            vh.AddVert(v);
        }
    }
}