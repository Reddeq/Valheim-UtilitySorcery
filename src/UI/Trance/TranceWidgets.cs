using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace ReddeqsUtilitySorcery.UI
{
    internal static class TranceWidgets
    {
        private static GameObject buttonClickPrefab;
        private static bool warnedMissingClick;
        internal static readonly Color Ink = new Color(0.86f, 0.83f, 0.75f);
        internal static readonly Color Bronze = new Color(0.45f, 0.36f, 0.23f);
        internal static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var obj = new GameObject(name, typeof(RectTransform));
            obj.layer = GUIManager.UILayer;
            var rect = obj.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }
        internal static Image Image(string name, Transform parent, Vector2 position, Vector2 size, Sprite sprite, Color color)
        {
            var image = Rect(name, parent, position, size).gameObject.AddComponent<Image>();
            image.sprite = sprite; image.color = color; image.raycastTarget = false;
            return image;
        }
        internal static void Stretch(RectTransform rect)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        internal static Text Text(Transform parent, string token, int size, Color color)
        {
            var obj = GUIManager.Instance.CreateText(SorceryUI.Localize(token), parent,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero,
                GUIManager.Instance.AveriaSerif, size, color, false, Color.black, 400, 40, false);
            // Preserve text as a hit target so backdrop clicks only reset empty space.
            var text = obj.GetComponent<Text>(); text.raycastTarget = true;
            text.alignment = TextAnchor.UpperLeft; text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
        internal static Button Button(Transform parent, string token, Action action, bool enabled, Sprite background)
        {
            var rect = Rect("Action", parent, Vector2.zero, new Vector2(400, 44));
            // Configure interactability and colours before OnEnable applies the first tint.
            rect.gameObject.SetActive(false);
            var image = rect.gameObject.AddComponent<Image>(); image.sprite = background;
            image.color = new Color(0.7f, 0.63f, 0.48f);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.interactable = enabled;
            var colors = button.colors; colors.highlightedColor = new Color(1f, 0.9f, 0.66f); colors.disabledColor = new Color(0.35f, 0.35f, 0.35f);
            colors.fadeDuration = 0; button.colors = colors;
            var text = Text(rect, token, 19, Ink);
            Stretch(text.rectTransform); text.alignment = TextAnchor.MiddleCenter;
            AddClickSound(button);
            // Enable native ButtonSfx before adding the action, preserving sound-first order.
            rect.gameObject.SetActive(true);
            button.onClick.AddListener(() => action());
            return button;
        }
        private static GameObject ClickPrefab()
        {
            if (!buttonClickPrefab)
                buttonClickPrefab = PrefabManager.Cache.GetPrefab<GameObject>(Core.ModConstants.NativeButtonSoundPrefab);
            if (!buttonClickPrefab && !warnedMissingClick)
            {
                warnedMissingClick = true;
                Debug.LogWarning("Utility Sorcery: native menu click prefab is unavailable.");
            }
            return buttonClickPrefab;
        }

        // Valheim's ButtonSfx handles both Button.onClick and Toggle.onValueChanged.
        // Install after initial toggle state, before action callbacks can rebuild the card.
        internal static void AddClickSound(Selectable control)
        {
            var prefab = ClickPrefab();
            if (!prefab) return;
            var sound = control.GetComponent<ButtonSfx>() ?? control.gameObject.AddComponent<ButtonSfx>();
            sound.m_sfxPrefab = prefab;
        }

        internal static void PlayClickSound()
        {
            var prefab = ClickPrefab();
            if (prefab) UnityEngine.Object.Instantiate(prefab);
        }
        internal static void Clear(Transform root)
        { for (var i = root.childCount - 1; i >= 0; i--) { var obj = root.GetChild(i).gameObject; obj.SetActive(false); UnityEngine.Object.Destroy(obj); } }

    }

    // Scrollbar has no onClick event. Sound once when the handle/track is grabbed,
    // never on subsequent drag value changes or mouse-wheel scrolling.
    internal sealed class TranceScrollbarClickSound : MonoBehaviour, IPointerDownHandler
    {
        private Scrollbar scrollbar;
        private void Awake() => scrollbar = GetComponent<Scrollbar>();

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left &&
                scrollbar && scrollbar.IsActive() && scrollbar.IsInteractable())
                TranceWidgets.PlayClickSound();
        }
    }
}
