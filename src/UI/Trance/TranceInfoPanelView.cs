using ReddeqsUtilitySorcery.Localization;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // A fixed footer keeps actions reachable while arbitrarily long localized details scroll.
    internal sealed class TranceInfoPanelView
    {
        private readonly RectTransform root, details, actions, scrollbarTrack;
        private readonly TranceFogWriting fogWriting;
        private readonly CanvasGroup dockedFade;
        private readonly ScrollRect scroll;
        private readonly Text notice, fragments;
        private readonly TranceAssetRegistry assets;
        private readonly Action<Action> invoke;
        private float y;
        // Destroy is deferred until end-of-frame; only lay out rows created by the current Begin.
        private readonly System.Collections.Generic.List<RectTransform> actionRows = new System.Collections.Generic.List<RectTransform>();
        private int actionCount => actionRows.Count;
        private string key;
        internal TranceInfoPanelView(Transform parent, TranceAssetRegistry assets,
            Action<Action> invoke, Action close)
        {
            this.assets = assets;
            this.invoke = invoke;
            root = TranceWidgets.Rect("AstralFogWriting", parent,
                new Vector2(-26f, 0f), new Vector2(470f, 860f));
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, .5f);
            dockedFade = root.gameObject.AddComponent<CanvasGroup>();
            dockedFade.alpha = 0f;
            dockedFade.interactable = dockedFade.blocksRaycasts = false;
            fogWriting = root.gameObject.AddComponent<TranceFogWriting>();
            fogWriting.Initialize(dockedFade);
            var balance = TranceWidgets.Rect("FragmentBalance", root, new Vector2(60, 382), new Vector2(TranceLayout.InfoFragmentHeaderWidth, 40));
            var icon = TranceWidgets.Image("FragmentIcon", balance, Vector2.zero, Vector2.one * TranceLayout.InfoFragmentIconSize,
                assets.Get("effects/glow.png"), Color.white);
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
            StyleText(fragments, true);
            var viewport = TranceWidgets.Rect("DetailsViewport", root, new Vector2(-8, 80), new Vector2(408, 540));
            var hit = viewport.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            details = TranceWidgets.Rect("Details", viewport, Vector2.zero, new Vector2(400, 590));
            details.anchorMin = details.anchorMax = details.pivot = new Vector2(0.5f, 1);
            scroll = viewport.gameObject.AddComponent<ScrollRect>(); scroll.viewport = viewport; scroll.content = details;
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 32;
            scroll.inertia = false;
            // Keep the scrollbar's native click/drag strip outside the drifting text.
            // The transparent track remains fully functional.
            var track = TranceWidgets.Image("DetailsScrollbar", root, new Vector2(210, 110), new Vector2(10, 590),
                null, Color.clear);
            scrollbarTrack = track.rectTransform;
            track.raycastTarget = true;
            var slidingArea = TranceWidgets.Rect("SlidingArea", track.transform, Vector2.zero, Vector2.zero);
            TranceWidgets.Stretch(slidingArea);
            slidingArea.offsetMin = new Vector2(2, 2); slidingArea.offsetMax = new Vector2(-2, -2);
            var handle = TranceWidgets.Image("Handle", slidingArea, Vector2.zero, Vector2.zero, null,
                ScrollHandleInk);
            TranceWidgets.Stretch(handle.rectTransform); handle.raycastTarget = true;
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle.rectTransform; scrollbar.targetGraphic = handle;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
            scrollbar.colors = ScrollColors(scrollbar.colors);
            track.gameObject.AddComponent<TranceScrollbarClickSound>();
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            notice = TranceWidgets.Text(root, "", 17, new Color(0.86f, 0.69f, 0.44f));
            notice.rectTransform.anchorMin = notice.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            notice.rectTransform.anchoredPosition = new Vector2(0, -211); notice.rectTransform.sizeDelta = new Vector2(400, 58);
            StyleText(notice, true);
            actions = TranceWidgets.Rect("Actions", root, new Vector2(0, -290), new Vector2(400, 146));
            var button = ActionButton(root, SorceryLocalizationKeys.UI.CommonClose, () => invoke(close), true);
            button.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, -388);
            button.GetComponent<RectTransform>().sizeDelta = new Vector2(400, 30);
        }
        internal void SetFragments(long amount) => fragments.text = amount.ToString(System.Globalization.CultureInfo.CurrentCulture);

        internal bool ContainsPointer(Vector2 screenPosition) =>
            root && RectTransformUtility.RectangleContainsScreenPoint(root, screenPosition);

        internal void Fit(Vector2 screenSize)
        {
            if (!root) return;
            float scale = Mathf.Min(1f, (screenSize.y - 42f) / 860f,
                screenSize.x * .34f / 470f);
            root.localScale = Vector3.one * Mathf.Clamp(scale, .48f, 1f);
        }

        internal void SetDockedReveal(float alpha) => fogWriting.SetEntryOpacity(alpha);

        internal void AttachFog(Effects.TranceMistVfx mist) =>
            fogWriting.Attach(scroll.viewport, details, actions,
                (RectTransform)fragments.transform.parent, notice, mist);

        private void StyleText(Text text, bool accent = false, Color? semanticColor = null)
        {
            if (text) fogWriting.Register(text, accent, semanticColor);
        }

        internal static readonly Color ScrollHandleInk = new Color(.23f, .42f, .48f, .75f);

        internal static ColorBlock ScrollColors(ColorBlock colors)
        {
            colors.normalColor = new Color(.21f, .4f, .47f, .7f);
            colors.selectedColor = colors.normalColor;
            colors.highlightedColor = new Color(.30f, .94f, 1f, 1f);
            colors.pressedColor = new Color(.09f, .24f, .40f, 1f);
            colors.fadeDuration = 0f;
            return colors;
        }

        internal static ColorBlock ControlColors(bool textured, bool reduced)
        {
            float hover = textured ? (reduced ? .46f : .62f) : (reduced ? .13f : .17f);
            float down = textured ? (reduced ? .74f : .94f) : (reduced ? .23f : .30f);
            return new ColorBlock
            {
                normalColor = Color.clear,
                selectedColor = Color.clear,
                disabledColor = Color.clear,
                highlightedColor = new Color(.06f, .52f, .64f, hover),
                pressedColor = new Color(.04f, .24f, .40f, down),
                colorMultiplier = 1f,
                fadeDuration = 0f
            };
        }

        private void StyleControl(Selectable control, Image surface, Text label)
        {
            var glow = assets.Get("effects/glow.png");
            surface.sprite = glow;
            surface.color = Color.white;
            surface.raycastTarget = true;
            control.transition = Selectable.Transition.ColorTint;
            control.targetGraphic = surface;
            control.colors = ControlColors(glow != null,
                ReddeqsUtilitySorcery.Core.LocalPresentationSettings.Reduced);
            if (!control.interactable)
                label.color = label.color * new Color(.6f, .69f, .73f, .7f);
        }

        private Button ActionButton(Transform parent, string token, Action action, bool enabled)
        {
            var button = TranceWidgets.Button(parent, token, action, enabled, null);
            var label = button.GetComponentInChildren<Text>();
            StyleText(label, true);
            StyleControl(button, button.GetComponent<Image>(), label);
            return button;
        }

        internal void Begin(string selectionKey, string message)
        {
            bool changed = key != selectionKey;
            if (changed && key != null)
                fogWriting.CaptureOutgoing(details, actions);
            if (changed)
            {
                scroll.StopMovement();
                details.anchoredPosition = Vector2.zero;
                fogWriting.Pulse();
            }
            key = selectionKey;
            TranceWidgets.Clear(details);
            TranceWidgets.Clear(actions);
            y = 0;
            actionRows.Clear();
            notice.text = SorceryUI.Localize(message);
        }
        internal void Label(string token, int size = 21, Color? color = null)
        {
            var text = TranceWidgets.Text(details, token, size, color ?? TranceWidgets.Ink);
            StyleText(text, size >= 25, color);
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
            foreach (var row in stats.Rows)
                Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.StatsRow,
                    SorceryLocalization.Translate(row.Label), AbilityStatsFormatting.Value(row)), 19);
        }
        internal void Separator()
        {
            var line = TranceWidgets.Image("Divider", details, new Vector2(0, -y),
                new Vector2(400, 1), null,
                new Color(.12f, .31f, .38f, .32f));
            line.rectTransform.anchorMin = line.rectTransform.anchorMax = new Vector2(0.5f, 1); y += 20;
        }
        internal void Action(string token, Action action, bool enabled = true)
        {
            var button = ActionButton(actions, token, () => invoke(action), enabled);
            actionRows.Add(button.GetComponent<RectTransform>());
        }
        internal void DetailAction(string token, Action action, bool enabled = true)
        {
            var button = ActionButton(details, token, () => invoke(action), enabled);
            var rect = button.GetComponent<RectTransform>(); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1);
            rect.anchoredPosition = new Vector2(0, -y); y += 56;
        }
        internal void KeyboardBinding(string token, string shortcut, Action change)
        {
            var row = TranceWidgets.Rect("KeyboardBinding", details, Vector2.zero, new Vector2(400, 42));
            row.anchorMin = row.anchorMax = row.pivot = new Vector2(.5f, 1f);
            row.anchoredPosition = new Vector2(0, -y);
            var label = TranceWidgets.Text(row, token, 19, TranceWidgets.Ink);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(0f, .5f);
            label.rectTransform.anchoredPosition = Vector2.zero;
            label.rectTransform.sizeDelta = new Vector2(244, 42);
            var height = Math.Max(42f, label.preferredHeight + 8f);
            row.sizeDelta = new Vector2(400, height);
            label.rectTransform.sizeDelta = new Vector2(244, height);
            y += height + 6;
            label.alignment = TextAnchor.MiddleLeft;
            StyleText(label);
            var button = ActionButton(row, shortcut, () => invoke(change), true);
            var rect = button.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(150, 42);
            var value = button.GetComponentInChildren<Text>();
            value.resizeTextForBestFit = true;
            value.resizeTextMinSize = 12;
            value.resizeTextMaxSize = 19;
            value.verticalOverflow = VerticalWrapMode.Truncate;
        }
        internal void PerceptionToggle(string token, bool value, Color color, Action<bool> changed)
        {
            var row = TranceWidgets.Rect("PerceptionCategory", details, Vector2.zero, new Vector2(400, 40));
            row.anchorMin = row.anchorMax = row.pivot = new Vector2(.5f, 1f);
            row.anchoredPosition = new Vector2(0, -y); y += 46;
            var hit = row.gameObject.AddComponent<Image>();
            var box = TranceWidgets.Image("Checkbox", row, new Vector2(-180, 0), new Vector2(24, 24), null, new Color(.3f,.3f,.3f,.55f));
            var check = TranceWidgets.Image("Checked", box.transform, Vector2.zero, new Vector2(14,14), null, color);
            var label = TranceWidgets.Text(row, token, 19, TranceWidgets.Ink);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(.5f,.5f);
            label.rectTransform.anchoredPosition = new Vector2(3,0);
            label.rectTransform.sizeDelta = new Vector2(320,40);
            label.alignment = TextAnchor.MiddleLeft; StyleText(label);

            var toggle = row.gameObject.AddComponent<Toggle>();
            toggle.graphic = check;
            toggle.toggleTransition = Toggle.ToggleTransition.None;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            toggle.isOn = value;
            StyleControl(toggle, hit, label);
            TranceWidgets.AddClickSound(toggle);
            toggle.onValueChanged.AddListener(v => invoke(() => changed(v)));
        }

        internal void VisibilityToggle(string token, bool value, Action<bool> changed, bool enabled)
        {
            var row = TranceWidgets.Rect("MarkVisibility", actions, Vector2.zero, new Vector2(400, 44));
            actionRows.Add(row);
            var hit = row.gameObject.AddComponent<Image>();
            var box = TranceWidgets.Image("Checkbox", row, new Vector2(-180, 0), new Vector2(28, 28),
                null, Color.clear);
            var check = TranceWidgets.Image("Checked", box.transform, Vector2.zero, new Vector2(18, 18),
                null, TranceWidgets.Bronze);
            var label = TranceWidgets.Text(row, token, 19, TranceWidgets.Ink);
            StyleText(label);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            label.rectTransform.anchoredPosition = new Vector2(20, 0);
            label.rectTransform.sizeDelta = new Vector2(350, 44);
            label.alignment = TextAnchor.MiddleLeft;
            var toggle = row.gameObject.AddComponent<Toggle>();
            toggle.graphic = check;
            toggle.toggleTransition = Toggle.ToggleTransition.None;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            toggle.interactable = enabled;
            toggle.isOn = value;
            check.color = TranceFogWriting.AccentInk;
            StyleControl(toggle, hit, label);
            TranceWidgets.AddClickSound(toggle);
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
            fogWriting?.SetRestPositions();
        }
    }
}
