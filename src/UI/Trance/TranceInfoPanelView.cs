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
        private readonly bool astral, docked2D, fogText;
        private readonly TranceAstralTextFade textFade;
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
            Action<Action> invoke, Action close, bool astral = false,
            bool docked2D = false, bool fogText = false)
        {
            this.assets = assets; this.invoke = invoke;
            this.astral = astral; this.docked2D = docked2D;
            this.fogText = fogText && docked2D;
            root = TranceWidgets.Rect(astral ? "AstralWritingOnMist" :
                this.fogText ? "AstralFogWriting" :
                docked2D ? "AstralClassicInfo" : "InformationPanel",
                parent, (astral || docked2D) ? new Vector2(-26, 0) : new Vector2(490, 0),
                new Vector2(470, 860));
            if (astral || docked2D)
                root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, .5f);
            if (docked2D)
            {
                dockedFade = root.gameObject.AddComponent<CanvasGroup>();
                dockedFade.alpha = 0f;
                dockedFade.interactable = dockedFade.blocksRaycasts = false;
                if (this.fogText)
                {
                    fogWriting = root.gameObject.AddComponent<TranceFogWriting>();
                    fogWriting.Initialize(dockedFade);
                }
            }
            if (astral)
            {
                // Camera-independent writing, not a card: no panel image, backdrop,
                // frame or opaque rectangle. It stays on the right side of the fog.
                root.anchorMin = root.anchorMax = root.pivot = new Vector2(1f, .5f);
                textFade = root.gameObject.AddComponent<TranceAstralTextFade>();
                textFade.Initialize(root.gameObject.AddComponent<CanvasGroup>());
            }
            else if (!this.fogText)
            {
                TranceWidgets.Image("StonePanel", root, Vector2.zero, root.sizeDelta, assets.Get("backgrounds/panel.png"), Color.white);
                TranceWidgets.Image("CarvedFrame", root, Vector2.zero, root.sizeDelta, assets.Get("frames/panel.png"), Color.white);
            }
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
            StyleAstralText(fragments, true);
            var viewport = TranceWidgets.Rect("DetailsViewport", root, new Vector2(-8, 80), new Vector2(408, 540));
            var hit = viewport.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            details = TranceWidgets.Rect("Details", viewport, Vector2.zero, new Vector2(400, 590));
            details.anchorMin = details.anchorMax = details.pivot = new Vector2(0.5f, 1);
            scroll = viewport.gameObject.AddComponent<ScrollRect>(); scroll.viewport = viewport; scroll.content = details;
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 32;
            if (astral || this.fogText) scroll.inertia = false;
            // Reserve a separate strip inside the painted frame; dragging the thumb and
            // clicking the track use ScrollRect's native state, just like the mouse wheel.
            var track = TranceWidgets.Image("DetailsScrollbar", root, new Vector2(210, 110), new Vector2(10, 590),
                null, (astral || this.fogText) ? Color.clear : new Color(0.16f, 0.14f, 0.1f, 0.95f));
            scrollbarTrack = track.rectTransform;
            track.raycastTarget = true;
            var slidingArea = TranceWidgets.Rect("SlidingArea", track.transform, Vector2.zero, Vector2.zero);
            TranceWidgets.Stretch(slidingArea);
            slidingArea.offsetMin = new Vector2(2, 2); slidingArea.offsetMax = new Vector2(-2, -2);
            var handle = TranceWidgets.Image("Handle", slidingArea, Vector2.zero, Vector2.zero, null,
                this.fogText ? new Color(.23f, .42f, .48f, .75f) :
                astral ? new Color(.53f, .79f, .95f, .5f) : Color.white);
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
            if (astral || this.fogText)
            {
                colors.normalColor = this.fogText ? new Color(.21f, .4f, .47f, .7f) :
                    new Color(.56f, .78f, 1f, .45f);
                colors.highlightedColor = this.fogText ? new Color(.13f, .29f, .36f, .95f) :
                    new Color(.78f, .89f, 1f, .8f);
                colors.pressedColor = this.fogText ? new Color(.10f, .26f, .34f) :
                    Color.white;
                scrollbar.colors = colors;
            }
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            notice = TranceWidgets.Text(root, "", 17, new Color(0.86f, 0.69f, 0.44f));
            notice.rectTransform.anchorMin = notice.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            notice.rectTransform.anchoredPosition = new Vector2(0, -211); notice.rectTransform.sizeDelta = new Vector2(400, 58);
            StyleAstralText(notice, true);
            actions = TranceWidgets.Rect("Actions", root, new Vector2(0, -290), new Vector2(400, 146));
            var button = ActionButton(root, SorceryLocalizationKeys.UI.CommonClose, () => invoke(close), true);
            button.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, -388);
            button.GetComponent<RectTransform>().sizeDelta = new Vector2(400, 30);
        }
        internal void SetFragments(long amount) => fragments.text = amount.ToString(System.Globalization.CultureInfo.CurrentCulture);

        internal bool ContainsAstralPointer(Vector2 screenPosition) =>
            (astral || docked2D) && root &&
            RectTransformUtility.RectangleContainsScreenPoint(root, screenPosition);

        internal void FitAstral(Vector2 screenSize)
        {
            if ((!astral && !docked2D) || !root) return;
            // 470x860 design units on large screens, proportionally smaller
            // on 720p / narrower views without covering the central rune group.
            float scale = Mathf.Min(1f, (screenSize.y - 42f) / 860f,
                screenSize.x * .34f / 470f);
            root.localScale = Vector3.one * Mathf.Clamp(scale, .48f, 1f);
        }

        internal void SetDockedReveal(float alpha)
        {
            if (!dockedFade) return;
            if (fogWriting)
            {
                fogWriting.SetEntryOpacity(alpha);
                return;
            }
            dockedFade.alpha = Mathf.Clamp01(alpha);
            dockedFade.blocksRaycasts = dockedFade.interactable = alpha > .98f;
        }

        internal void AttachFog(Effects.TranceMistVfx mist)
        {
            if (fogWriting)
                fogWriting.Attach(scroll.viewport, actions, (RectTransform)fragments.transform.parent, mist);
        }

        private void StyleAstralText(Text text, bool accent = false)
        {
            if (!text) return;
            if (fogText)
            {
                fogWriting?.Register(text, accent);
                return;
            }
            if (!astral) return;
            // Pale, readable glyph cores over dense fog, never a panel.
            // UI shadows and outlines replicate vertices multiplicatively:
            // two Shadows + two Outlines inflated accent text to 100x its
            // original geometry, then ignition animated all of those vertices.
            // One of each preserves the cyan corona with only 10x geometry.
            text.color = accent ? new Color(.97f, .99f, 1f, 1f) :
                Color.Lerp(text.color, new Color(.89f, .96f, 1f), .93f);
            text.fontSize = Mathf.RoundToInt(text.fontSize * (accent ? 1.12f : 1.08f));
            text.raycastTarget = false;

            var glow = text.gameObject.AddComponent<Shadow>();
            glow.effectColor = new Color(.3f, .69f, 1f, accent ? .86f : .74f);
            glow.effectDistance = new Vector2(1.9f, -1.9f);
            glow.useGraphicAlpha = true;
            var edge = text.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(.27f, .66f, 1f, accent ? .62f : .53f);
            edge.effectDistance = new Vector2(1.25f, 1.25f);
            edge.useGraphicAlpha = true;

            // Must run AFTER Shadow/Outline: the per-glyph ignition wave also
            // reveals their glow copies instead of flashing the whole UI block.
            text.gameObject.AddComponent<TranceAstralGlyphIgnition>();
        }

        private Button ActionButton(Transform parent, string token, Action action, bool enabled)
        {
            var button = TranceWidgets.Button(parent, token, action, enabled,
                (astral || fogText) ? null : assets.Get("buttons/action.png"));
            if (!astral && !fogText) return button;
            // Transparent hit area, but glowing letters: no rectangular button
            // background. Native Button/ScrollRect still handle mouse events.
            var hit = button.GetComponent<Image>();
            hit.sprite = null;
            hit.color = Color.clear;
            hit.raycastTarget = true;
            var label = button.GetComponentInChildren<Text>();
            StyleAstralText(label, true);
            button.targetGraphic = label;
            var colors = button.colors;
            // ColorTint multiplies the label's own color. Keep normal state
            // white so the dark fog-writing ink stays high-contrast.
            colors.normalColor = fogText ? Color.white :
                new Color(.75f, .88f, 1f);
            colors.highlightedColor = fogText ? new Color(.65f, .9f, 1f) :
                Color.white;
            colors.pressedColor = fogText ? new Color(.42f, .74f, .82f) :
                new Color(.4f, .8f, 1f);
            colors.disabledColor = fogText ? new Color(.6f, .69f, .73f, .7f) :
                new Color(.43f, .5f, .57f, .55f);
            colors.fadeDuration = .17f;
            button.colors = colors;
            return button;
        }
        internal void Begin(string selectionKey, string message)
        {
            bool changed = key != selectionKey;
            if (fogText && changed && key != null)
                fogWriting.CaptureOutgoing(details, actions);
            if (changed) { scroll.StopMovement(); details.anchoredPosition = Vector2.zero; }
            if (astral && changed) textFade.Pulse();
            if (fogText && changed) fogWriting.Pulse();
            key = selectionKey;
            // Captured children were reparented out of these containers;
            // ordinary same-page updates still use the original clear path.
            TranceWidgets.Clear(details);
            TranceWidgets.Clear(actions);
            y = 0; actionRows.Clear(); notice.text = SorceryUI.Localize(message);
        }
        internal void Illustration(Sprite sprite, Color color)
        {
            if (astral || fogText) { y = 8f; return; } // Rune is already visible in the 2.5D constellation.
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
            StyleAstralText(text, size >= 25);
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
            var line = TranceWidgets.Image("Divider", details, new Vector2(0, -y),
                new Vector2(400, 1), null,
                fogText ? new Color(.12f, .31f, .38f, .32f) :
                astral ? new Color(.43f, .74f, .95f, .27f) : TranceWidgets.Bronze);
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
        internal void VisibilityToggle(string token, bool value, Action<bool> changed, bool enabled)
        {
            var row = TranceWidgets.Rect("MarkVisibility", actions, Vector2.zero, new Vector2(400, 44));
            actionRows.Add(row);
            var box = TranceWidgets.Image("Checkbox", row, new Vector2(-180, 0), new Vector2(28, 28),
                null, (astral || fogText) ? Color.clear : new Color(0.24f, 0.2f, 0.14f));
            box.raycastTarget = true;
            var check = TranceWidgets.Image("Checked", box.transform, Vector2.zero, new Vector2(18, 18),
                null, TranceWidgets.Bronze);
            var label = TranceWidgets.Text(row, token, 19, TranceWidgets.Ink);
            StyleAstralText(label);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            label.rectTransform.anchoredPosition = new Vector2(20, 0);
            label.rectTransform.sizeDelta = new Vector2(350, 44);
            label.alignment = TextAnchor.MiddleLeft;
            var toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = box; toggle.graphic = check;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            toggle.interactable = enabled; toggle.isOn = value;
            toggle.onValueChanged.AddListener(visible => invoke(() => changed(visible)));
            if (astral)
            {
                check.color = new Color(.5f, .87f, 1f);
                var glow = check.gameObject.AddComponent<Shadow>();
                glow.effectColor = new Color(.35f, .74f, 1f, .75f);
                glow.effectDistance = Vector2.one;
            }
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
