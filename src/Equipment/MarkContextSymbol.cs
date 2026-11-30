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
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private string requested, shown;
        private Texture2D texture;
        private float since, alpha;

        internal MarkContextSymbol(Renderer renderer, MarkRuneManager runes)
        { this.renderer = renderer; this.runes = runes; renderer.enabled = false; }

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
            renderer.transform.localScale = Vector3.one * config.ContextSize.Value;
            block.SetColor(ColorId, new Color(.8f, .92f, 1f, alpha * config.ContextOpacity.Value));
            renderer.SetPropertyBlock(block);
        }
    }
}
