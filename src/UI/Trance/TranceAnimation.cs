using UnityEngine;

namespace ReddeqsUtilitySorcery.UI
{
    // One overlay transition, no legacy rune-circle component.
    internal sealed class TranceAnimation : MonoBehaviour
    {
        private CanvasGroup group;
        private float elapsed;
        private bool closing;
        internal void Initialize(CanvasGroup canvasGroup)
        {
            group = canvasGroup;
            group.alpha = 0f;
        }
        internal void Close()
        {
            closing = true;
            elapsed = 0f;
            group.interactable = group.blocksRaycasts = false;
        }
        private void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            if (closing)
            {
                group.alpha = 1f - Mathf.SmoothStep(0f, 1f, elapsed / .25f);
                if (elapsed >= .25f) Destroy(gameObject);
            }
            else if (elapsed < .35f)
                group.alpha = Mathf.SmoothStep(0f, 1f, elapsed / .35f);
            else if (group.alpha != 1f) group.alpha = 1f;
        }
    }
}
