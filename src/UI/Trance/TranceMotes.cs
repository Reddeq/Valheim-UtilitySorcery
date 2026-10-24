using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // Small pooled images share the UI material: no ParticleSystem, physics or per-frame allocations.
    internal sealed class TranceMotes : MonoBehaviour
    {
        private readonly Image[] images = new Image[18];
        private float radius;
        internal void Initialize(Sprite sprite, float radius)
        {
            this.radius = radius;
            for (var i = 0; i < images.Length; i++)
                images[i] = TranceWidgets.Image("Mote", transform, Vector2.zero, Vector2.one * (i % 3 + 4), sprite, Color.clear);
        }
        private void Update()
        {
            for (var i = 0; i < images.Length; i++)
            {
                var time = Time.unscaledTime * 0.09f + i * 2.39996f;
                var distance = radius * (0.3f + i % 7 * 0.1f);
                images[i].rectTransform.anchoredPosition = new Vector2(Mathf.Cos(time), Mathf.Sin(time)) * distance;
                images[i].color = new Color(0.65f, 0.52f, 0.85f, 0.2f + Mathf.Sin(time * 3 + i) * 0.13f);
            }
        }
    }
}
