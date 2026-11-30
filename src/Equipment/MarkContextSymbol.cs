using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    // Two instances per local mark; shared material, cached textures, reusable property blocks.
    internal sealed class MarkContextSymbol
    {
        private static readonly int TextureId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private readonly Renderer renderer;
        private readonly MarkRuneManager runes;
        private readonly float direction;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private string requested, shown;
        private Texture2D texture;
        private float since, alpha;

        internal MarkContextSymbol(Renderer renderer, MarkRuneManager runes)
        {
            this.renderer = renderer; this.runes = runes;
            direction = renderer.transform.localPosition.y < 0f ? -1f : 1f;
            renderer.enabled = false;
        }

        // Leave the same clear gap between the main rune and symbols at any
        // configured icon size, without moving the Mark or changing its scale.
        internal static float CenterOffset(float size) => .5f + size * .5f + .12f;

        internal void Hide()
        { requested = shown = null; texture = null; alpha = 0f; renderer.enabled = false; }

        internal void Render(string id, MarkAbilityReactionConfig config, bool visible)
        {
            if (!visible) { Hide(); return; }
            var now = Time.unscaledTime;
            if (requested != id) { requested = id; since = now; }
            var target = requested == shown && shown != null ? 1f : 0f;
            alpha = Mathf.MoveTowards(alpha, target, Time.unscaledDeltaTime / config.ContextFade.Value);
            if (alpha <= 0f && requested != shown && (requested == null || now - since >= config.ContextDelay.Value))
            {
                shown = requested;
                texture = runes.ResolveModifier(shown);
                if (texture) block.SetTexture(TextureId, texture);
            }
            renderer.enabled = texture && alpha > 0f;
            if (!renderer.enabled) return;
            var size = config.ContextSize.Value;
            renderer.transform.localScale = Vector3.one * size;
            renderer.transform.localPosition = new Vector3(0f, direction * CenterOffset(size), 0f);
            block.SetColor(ColorId, new Color(.94f, .98f, 1f, alpha * config.ContextOpacity.Value));
            renderer.SetPropertyBlock(block);
        }
    }
}
