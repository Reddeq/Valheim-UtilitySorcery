using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // Pointer events reach the backdrop only when no child click handler consumes them.
    internal sealed class TranceBackgroundClick : MonoBehaviour, IPointerClickHandler
    {
        private Action reset;
        internal void Initialize(Action reset) => this.reset = reset;
        public void OnPointerClick(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left || data.dragging || !data.eligibleForClick) return;
            var target = data.pointerCurrentRaycast.gameObject;
            if (!target) return;
            // Scrollbar tracks/thumbs handle pointer-down rather than click. Do not treat
            // them, disabled slots, or actual text as blank screen space.
            if (target.GetComponentInParent<Selectable>()) return;
            var text = target.GetComponent<Text>();
            if (text && !string.IsNullOrWhiteSpace(text.text)) return;
            reset?.Invoke();
        }
    }
}
