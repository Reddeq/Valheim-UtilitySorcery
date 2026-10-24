using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    internal sealed class TranceNodeView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ICanvasRaycastFilter
    {
        private Image glow, rim, selection;
        private Color color;
        private bool active, selected, hovered;
        private float transition, flash;
        private Action<bool> preview;
        internal void Initialize(Image glow, Image rim, Image selection, Color color, bool active, bool selected, Action<bool> preview)
        { this.glow = glow; this.rim = rim; this.selection = selection; this.color = color; this.active = active; this.selected = selected; this.preview = preview; }
        internal void Flash() => flash = 1;
        public void OnPointerEnter(PointerEventData data) { hovered = true; preview?.Invoke(true); }
        public void OnPointerExit(PointerEventData data) { hovered = false; preview?.Invoke(false); }
        public bool IsRaycastLocationValid(Vector2 screen, Camera camera)
        {
            var rect = (RectTransform)transform;
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screen, camera, out var p)
                && p.sqrMagnitude <= rect.rect.width * rect.rect.width * 0.25f;
        }
        private void Update()
        {
            transition = Mathf.MoveTowards(transition, hovered ? 1 : 0, Time.unscaledDeltaTime * 6);
            flash = Mathf.MoveTowards(flash, 0, Time.unscaledDeltaTime * 1.6f);
            var pulse = active ? (1 + Mathf.Sin(Time.unscaledTime * 1.8f)) * 0.06f : 0;
            glow.color = new Color(color.r, color.g, color.b, (active ? 0.55f : 0.13f) + pulse + transition * 0.18f + flash * 0.2f);
            rim.color = Color.Lerp(color, Color.white, transition * 0.3f + flash * 0.35f);
            selection.enabled = selected;
            transform.localScale = Vector3.one * (1 + transition * 0.035f);
        }
    }

    internal sealed class TranceAnimation : MonoBehaviour
    {
        private CanvasGroup group;
        private RectTransform ornament;
        private float elapsed;
        private bool closing;
        internal void Initialize(CanvasGroup group, RectTransform ornament) { this.group = group; this.ornament = ornament; group.alpha = 0; }
        internal void SetOrnament(RectTransform value) => ornament = value;
        internal void Close() { closing = true; elapsed = 0; group.interactable = group.blocksRaycasts = false; }
        private void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            if (closing)
            {
                group.alpha = 1 - Mathf.SmoothStep(0, 1, elapsed / 0.25f);
                if (elapsed >= 0.25f) Destroy(gameObject);
            }
            else group.alpha = Mathf.SmoothStep(0, 1, elapsed / 0.35f);
            if (ornament) ornament.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Time.unscaledTime * 0.045f) * 1.5f);
        }
    }
}
