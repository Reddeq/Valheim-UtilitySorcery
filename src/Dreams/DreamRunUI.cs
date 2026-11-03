using Jotunn.Managers;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Two actions and one HUD line reuse the mod's Valheim typography and palette.
    internal sealed class DreamRunUI : MonoBehaviour
    {
        private RectTransform root, panel;
        private Text number, title;
        private bool blocked;
        private int lastFloor = -1;
        private long lastFragments = -1;
        private void OnEnable() => LocalizationManager.OnLocalizationAdded += RefreshLanguage;
        private void OnDisable() { LocalizationManager.OnLocalizationAdded -= RefreshLanguage; Hide(); }
        private void RefreshLanguage() => lastFloor = -1;
        private void LateUpdate()
        {
            var manager = DreamRunManager.Current;
            var run = manager ? manager.DisplayRun : null;
            if (run == null || !Hud.instance || !GUIManager.CustomGUIFront)
            { Hide(); return; }
            if (!root || root.parent != GUIManager.CustomGUIFront.transform) Create();
            root.gameObject.SetActive(!Hud.IsUserHidden() && Hud.instance.IsVisible());
            if (lastFloor != run.floor || lastFragments != run.fragments)
            {
                lastFloor = run.floor; lastFragments = run.fragments;
                number.text = SorceryLocalization.Format(SorceryLocalizationKeys.Dreams.Floor, run.floor, run.fragments);
                title.text = number.text;
            }
            panel.gameObject.SetActive(manager.Choosing);
            if (manager.Choosing != blocked)
            { blocked = manager.Choosing; GUIManager.BlockInput(blocked); }
            if (manager.Choosing && UnityEngine.Input.GetKeyDown(KeyCode.Escape)) manager.CancelChoice();
        }
        private void Create()
        {
            Hide(); if (root) Destroy(root.gameObject); if (panel) Destroy(panel.gameObject);
            root = TranceWidgets.Rect("Dream HUD", GUIManager.CustomGUIFront.transform, Vector2.zero, new Vector2(640, 44));
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 1); root.anchoredPosition = new Vector2(0, -85);
            number = TranceWidgets.Text(root, "", 21, TranceWidgets.Ink); TranceWidgets.Stretch(number.rectTransform);
            number.alignment = TextAnchor.MiddleCenter; number.raycastTarget = false;
            panel = TranceWidgets.Rect("Dream exit", GUIManager.CustomGUIFront.transform, Vector2.zero, new Vector2(480, 170));
            var background = panel.gameObject.AddComponent<Image>(); background.color = new Color(0.12f, 0.095f, 0.06f, 0.97f);
            title = TranceWidgets.Text(panel, "", 21, TranceWidgets.Ink);
            title.rectTransform.anchoredPosition = new Vector2(0, -25); title.alignment = TextAnchor.MiddleCenter;
            title.rectTransform.anchorMin = title.rectTransform.anchorMax = new Vector2(0.5f, 1);
            var wake = TranceWidgets.Button(panel, SorceryLocalizationKeys.Dreams.ExitAction, () => DreamRunManager.Current?.Choose(true), true, null);
            var next = TranceWidgets.Button(panel, SorceryLocalizationKeys.Dreams.Continue, () => DreamRunManager.Current?.Choose(false), true, null);
            foreach (var button in new[] { wake, next }) ((RectTransform)button.transform).sizeDelta = new Vector2(205, 44);
            ((RectTransform)wake.transform).anchoredPosition = new Vector2(-112, -30);
            ((RectTransform)next.transform).anchoredPosition = new Vector2(112, -30);
            panel.gameObject.SetActive(false);
            lastFloor = -1;
        }
        private void Hide()
        {
            if (root) root.gameObject.SetActive(false);
            if (panel) panel.gameObject.SetActive(false);
            if (blocked) { GUIManager.BlockInput(false); blocked = false; }
        }
        private void OnDestroy()
        { Hide(); if (root) Destroy(root.gameObject); if (panel) Destroy(panel.gameObject); }
    }
}
