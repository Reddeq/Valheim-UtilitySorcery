using System;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;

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
        internal static void AddClickSound(Button button)
        {
            if (!buttonClickPrefab)
                buttonClickPrefab = PrefabManager.Cache.GetPrefab<GameObject>(Core.ModConstants.NativeButtonSoundPrefab);
            if (!buttonClickPrefab)
            {
                if (!warnedMissingClick)
                {
                    warnedMissingClick = true;
                    Debug.LogWarning("Utility Sorcery: native menu click prefab is unavailable.");
                }
                return;
            }
            // Match Jotunn's native button setup. Register before the action callback:
            // the action may immediately disable/rebuild the button or close the overlay.
            var sound = button.GetComponent<ButtonSfx>() ?? button.gameObject.AddComponent<ButtonSfx>();
            sound.m_sfxPrefab = buttonClickPrefab;
        }
        internal static void Clear(Transform root)
        { for (var i = root.childCount - 1; i >= 0; i--) { var obj = root.GetChild(i).gameObject; obj.SetActive(false); UnityEngine.Object.Destroy(obj); } }
        internal static void Line(Transform parent, Vector2 from, Vector2 to, float width, Color color)
        {
            var delta = to - from;
            var line = Image("EnergyChannel", parent, (from + to) / 2, new Vector2(delta.magnitude, width), null, color);
            line.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        }
    }
}
