using ReddeqsUtilitySorcery.Localization;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // A fixed footer keeps actions reachable while arbitrarily long localized details scroll.
    internal sealed class TranceInfoPanelView
    {
        private readonly RectTransform details, actions, scrollbarTrack;
        private readonly ScrollRect scroll;
        private readonly Text notice, fragments;
        private readonly TranceAssetRegistry assets;
        private readonly Action<Action> invoke;
        private float y;
        // Destroy is deferred until end-of-frame; only lay out rows created by the current Begin.
        private readonly System.Collections.Generic.List<RectTransform> actionRows = new System.Collections.Generic.List<RectTransform>();
        private int actionCount => actionRows.Count;
        private string key;
        internal TranceInfoPanelView(Transform parent, TranceAssetRegistry assets, Action<Action> invoke, Action close)
        {
            this.assets = assets; this.invoke = invoke;
            var root = TranceWidgets.Rect("InformationPanel", parent, new Vector2(490, 0), new Vector2(470, 860));
            TranceWidgets.Image("StonePanel", root, Vector2.zero, root.sizeDelta, assets.Get("backgrounds/panel.png"), Color.white);
            TranceWidgets.Image("CarvedFrame", root, Vector2.zero, root.sizeDelta, assets.Get("frames/panel.png"), Color.white);
            var balance = TranceWidgets.Rect("FragmentBalance", root, new Vector2(60, 382), new Vector2(TranceLayout.InfoFragmentHeaderWidth, 40));
            var prefab = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(Dreams.DreamFragments.Prefab) : null;
            var item = prefab ? prefab.GetComponent<ItemDrop>() : null;
            var icon = TranceWidgets.Image("FragmentIcon", balance, Vector2.zero, Vector2.one * TranceLayout.InfoFragmentIconSize,
                assets.FragmentIcon(item ? item.m_itemData.GetIcon() : null), Color.white);
            icon.enabled = icon.sprite;
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = icon.rectTransform.pivot = new Vector2(1, 0.5f);
            icon.rectTransform.anchoredPosition = Vector2.zero;
            fragments = TranceWidgets.Text(balance, "", 22, TranceWidgets.Ink);
            // Right anchors keep the icon fixed and make additional digits grow only to the left.
            fragments.rectTransform.anchorMin = fragments.rectTransform.anchorMax = fragments.rectTransform.pivot = new Vector2(1, 0.5f);
            fragments.rectTransform.anchoredPosition = new Vector2(-TranceLayout.InfoFragmentIconSize - TranceLayout.InfoFragmentGap, 0);
            fragments.rectTransform.sizeDelta = new Vector2(TranceLayout.InfoFragmentTextWidth, 40);
            fragments.alignment = TextAnchor.MiddleRight;
            fragments.resizeTextForBestFit = true; fragments.resizeTextMinSize = 12; fragments.resizeTextMaxSize = 22;
            fragments.verticalOverflow = VerticalWrapMode.Truncate;
            var viewport = TranceWidgets.Rect("DetailsViewport", root, new Vector2(-8, 80), new Vector2(408, 540));
            var hit = viewport.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            details = TranceWidgets.Rect("Details", viewport, Vector2.zero, new Vector2(400, 590));
            details.anchorMin = details.anchorMax = details.pivot = new Vector2(0.5f, 1);
            scroll = viewport.gameObject.AddComponent<ScrollRect>(); scroll.viewport = viewport; scroll.content = details;
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 32;
            // Reserve a separate strip inside the painted frame; dragging the thumb and
            // clicking the track use ScrollRect's native state, just like the mouse wheel.
            var track = TranceWidgets.Image("DetailsScrollbar", root, new Vector2(210, 110), new Vector2(10, 590),
                null, new Color(0.16f, 0.14f, 0.1f, 0.95f));
            scrollbarTrack = track.rectTransform;
            track.raycastTarget = true;
            var slidingArea = TranceWidgets.Rect("SlidingArea", track.transform, Vector2.zero, Vector2.zero);
            TranceWidgets.Stretch(slidingArea);
            slidingArea.offsetMin = new Vector2(2, 2); slidingArea.offsetMax = new Vector2(-2, -2);
            var handle = TranceWidgets.Image("Handle", slidingArea, Vector2.zero, Vector2.zero, null, Color.white);
            TranceWidgets.Stretch(handle.rectTransform); handle.raycastTarget = true;
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle.rectTransform; scrollbar.targetGraphic = handle;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
            var colors = scrollbar.colors;
            colors.normalColor = new Color(0.6f, 0.5f, 0.33f);
            colors.highlightedColor = new Color(0.82f, 0.71f, 0.49f);
            colors.pressedColor = new Color(0.95f, 0.85f, 0.64f);
            scrollbar.colors = colors;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            notice = TranceWidgets.Text(root, "", 17, new Color(0.86f, 0.69f, 0.44f));
            notice.rectTransform.anchorMin = notice.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            notice.rectTransform.anchoredPosition = new Vector2(0, -211); notice.rectTransform.sizeDelta = new Vector2(400, 58);
            actions = TranceWidgets.Rect("Actions", root, new Vector2(0, -290), new Vector2(400, 146));
            var button = TranceWidgets.Button(root, SorceryLocalizationKeys.UI.CommonClose, () => invoke(close), true, assets.Get("buttons/action.png"));
            button.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, -388);
            button.GetComponent<RectTransform>().sizeDelta = new Vector2(400, 30);
        }
        internal void SetFragments(long amount) => fragments.text = amount.ToString(System.Globalization.CultureInfo.CurrentCulture);
        internal void Begin(string selectionKey, string message)
        {
            if (key != selectionKey) { scroll.StopMovement(); details.anchoredPosition = Vector2.zero; }
            key = selectionKey; TranceWidgets.Clear(details); TranceWidgets.Clear(actions);
            y = 0; actionRows.Clear(); notice.text = SorceryUI.Localize(message);
        }
        internal void Illustration(Sprite sprite, Color color)
        {
            var backdrop = TranceWidgets.Image("IllustrationSeal", details, new Vector2(0, -84), Vector2.one * 156, assets.Get("rings/carved.png"), TranceWidgets.Bronze);
            backdrop.rectTransform.anchorMin = backdrop.rectTransform.anchorMax = new Vector2(0.5f, 1);
            var glow = TranceWidgets.Image("IllustrationGlow", details, new Vector2(0, -84), new Vector2(245, 170), assets.Get("effects/glow.png"), new Color(color.r, color.g, color.b, 0.4f));
            glow.rectTransform.anchorMin = glow.rectTransform.anchorMax = new Vector2(0.5f, 1);
            var icon = TranceWidgets.Image("IllustrationRune", details, new Vector2(0, -84), Vector2.one * 100, sprite, color);
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0.5f, 1);
            y = 178;
        }
        internal void Label(string token, int size = 21, Color? color = null)
        {
            var text = TranceWidgets.Text(details, token, size, color ?? TranceWidgets.Ink);
            text.rectTransform.pivot = new Vector2(0.5f, 1);
            text.rectTransform.anchoredPosition = new Vector2(0, -y);
            // Unity's actual font metrics account for both localization and line wrapping.
            var height = Math.Max(size + 9, text.preferredHeight + 9);
            text.rectTransform.sizeDelta = new Vector2(400, height);
            y += height + 10;
        }
        internal void Statistics(AbilityStats stats)
        {
            if (stats == null || stats.Rows.Count == 0) return;
            Separator();
            Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.StatsHeading,
                AbilityStatsFormatting.Number(stats.SkillLevel.Value, System.Globalization.CultureInfo.CurrentCulture)), 18, TranceWidgets.Bronze);
            foreach (var row in stats.Rows)
                Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.StatsRow,
                    SorceryLocalization.Translate(row.Label), AbilityStatsFormatting.Value(row)), 19);
        }
        internal void Separator()
        {
            var line = TranceWidgets.Image("Divider", details, new Vector2(0, -y), new Vector2(400, 1), null, TranceWidgets.Bronze);
            line.rectTransform.anchorMin = line.rectTransform.anchorMax = new Vector2(0.5f, 1); y += 20;
        }
        internal void Action(string token, Action action, bool enabled = true)
        {
            var button = TranceWidgets.Button(actions, token, () => invoke(action), enabled, assets.Get("buttons/action.png"));
            actionRows.Add(button.GetComponent<RectTransform>());
        }
        internal void DetailAction(string token, Action action, bool enabled = true)
        {
            var button = TranceWidgets.Button(details, token, () => invoke(action), enabled, assets.Get("buttons/action.png"));
            var rect = button.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1);
            rect.anchoredPosition = new Vector2(0, -y); y += 56;
        }
        internal void VisibilityToggle(string token, bool value, Action<bool> changed, bool enabled)
        {
            var row = TranceWidgets.Rect("MarkVisibility", actions, Vector2.zero, new Vector2(400, 44));
            actionRows.Add(row);
            var box = TranceWidgets.Image("Checkbox", row, new Vector2(-180, 0), new Vector2(28, 28),
                null, new Color(0.24f, 0.2f, 0.14f));
            box.raycastTarget = true;
            var check = TranceWidgets.Image("Checked", box.transform, Vector2.zero, new Vector2(18, 18),
                null, TranceWidgets.Bronze);
            var label = TranceWidgets.Text(row, token, 19, TranceWidgets.Ink);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            label.rectTransform.anchoredPosition = new Vector2(20, 0);
            label.rectTransform.sizeDelta = new Vector2(350, 44);
            label.alignment = TextAnchor.MiddleLeft;
            var toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = box; toggle.graphic = check;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            toggle.interactable = enabled; toggle.isOn = value;
            toggle.onValueChanged.AddListener(visible => invoke(() => changed(visible)));
        }
        internal void End()
        {
            var height = TranceLayout.InfoDetailsHeight(actionCount);
            var center = TranceLayout.InfoDetailsTop - height / 2;
            scroll.viewport.anchoredPosition = new Vector2(-8, center);
            scroll.viewport.sizeDelta = new Vector2(408, height);
            scrollbarTrack.anchoredPosition = new Vector2(210, center);
            scrollbarTrack.sizeDelta = new Vector2(10, height);
            notice.rectTransform.anchoredPosition = new Vector2(0, TranceLayout.InfoNoticeY(actionCount));
            actions.anchoredPosition = new Vector2(0, -341 + Math.Max(0, actionCount - 1) * 25.5f);
            actions.sizeDelta = new Vector2(400, 44 + Math.Max(0, actionCount - 1) * 51);
            for (var i = 0; i < actionCount; i++)
                actionRows[i].anchoredPosition =
                    new Vector2(0, TranceLayout.InfoActionY(i, actionCount) - actions.anchoredPosition.y);
            details.sizeDelta = new Vector2(400, Math.Max(height, y));
        }
    }
}
