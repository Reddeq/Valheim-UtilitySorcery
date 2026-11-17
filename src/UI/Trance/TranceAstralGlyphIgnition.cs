using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // The letters themselves ignite from left to right across their mesh.
    // This is a transparent UI vertex effect, not a card/rectangle/texture
    // backdrop. It preserves the Text layout, localisation and click targets.
    // The same effect also fades the soft Shadow/Outline copies of each glyph.
    internal sealed class TranceAstralGlyphIgnition : BaseMeshEffect
    {
        internal const float RevealSeconds = .78f;
        internal const float FlashSeconds = .23f;
        private float startedAt;
        private bool finished;

        protected override void OnEnable()
        {
            base.OnEnable();
            Ignite();
        }

        internal void Ignite()
        {
            startedAt = Time.unscaledTime;
            finished = false;
            if (graphic) graphic.SetVerticesDirty();
        }

        // First a barely perceptible filament, then a brief white-hot flare,
        // finally steady blue-white writing with no remaining flicker.
        internal static float Reveal(float elapsed, float glyphPosition)
        {
            float delay = Mathf.Clamp01(glyphPosition) * .48f;
            return Mathf.SmoothStep(0f, 1f,
                Mathf.Clamp01((elapsed - delay) / (RevealSeconds - .48f)));
        }

        internal static float Flash(float elapsed, float glyphPosition)
        {
            float delay = Mathf.Clamp01(glyphPosition) * .48f;
            float phase = (elapsed - delay) / FlashSeconds;
            if (phase <= 0f || phase >= 1f) return 0f;
            return Mathf.Sin(Mathf.PI * phase);
        }

        private void Update()
        {
            if (finished || !graphic) return;
            graphic.SetVerticesDirty();
            if (Time.unscaledTime - startedAt > RevealSeconds + .07f)
            {
                finished = true;
                graphic.SetVerticesDirty();
            }
        }

        public override void ModifyMesh(VertexHelper vertices)
        {
            if (!IsActive() || vertices.currentVertCount == 0 || !graphic) return;
            float elapsed = Time.unscaledTime - startedAt;
            var rect = graphic.rectTransform.rect;
            float w = Mathf.Max(.001f, rect.width);
            float h = Mathf.Max(.001f, rect.height);
            UIVertex vertex = UIVertex.simpleVert;
            for (int i = 0; i < vertices.currentVertCount; i++)
            {
                vertices.PopulateUIVertex(ref vertex, i);
                float horizontal = Mathf.Clamp01((vertex.position.x - rect.xMin) / w);
                float row = Mathf.Clamp01((rect.yMax - vertex.position.y) / h);
                float glyphPosition = Mathf.Clamp01(horizontal * .82f + row * .18f);
                float reveal = Reveal(elapsed, glyphPosition);
                float flash = Flash(elapsed, glyphPosition);
                // Each glyph catches differently, like a line of fire passing
                // through the fog, instead of one uniformly tinted UI label.
                float heat = flash * (.83f + .17f *
                    Mathf.Sin(glyphPosition * 91f + 2.7f));
                // The luminous edge flickers only during ignition. After
                // RevealSeconds, every glyph is stable and fully legible.
                float flicker = heat * .09f * Mathf.Sin(
                    elapsed * 57f + glyphPosition * 31f);
                var baseColor = (Color)vertex.color;
                var hotColor = new Color(1f, 1f, .96f, baseColor.a);
                Color final = Color.Lerp(baseColor, hotColor,
                    Mathf.Clamp01(heat * .94f));
                final.a = baseColor.a *
                    Mathf.Clamp01(.02f + reveal * .98f +
                        heat * .16f + flicker);
                vertex.color = (Color32)final;
                vertices.SetUIVertex(vertex, i);
            }
        }
    }
}
