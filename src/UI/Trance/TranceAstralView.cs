using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // Client-only prototype for stages 1–3. It owns rendering and gaze input,
    // but has no references to persistence, currencies, RPCs or purchase services.
    // All nodes are painted in GUIManager.CustomGUIFront, ABOVE the existing mist.
    internal sealed class TranceAstralView
    {
        private sealed class Visual
        {
            internal RectTransform Root;
            internal Image Glow, Rim, Rune;
            internal Text Label;
            internal Color Color;
        }

        private readonly RectTransform root;
        private readonly TranceAssetRegistry assets;
        private readonly List<Visual> visuals = new List<Visual>();
        private List<TranceAstralNode> nodes = new List<TranceAstralNode>();
        private readonly Text selectedText, hint;
        private readonly RectTransform reticle;
        private float yaw, pitch;
        private int hovered = -1;
        private string selectedAbility, selectedModifier;
        private int? selectedSlot;
        private string markName;
        private bool cursorCaptured, priorVisible;
        private CursorLockMode priorLock;

        internal TranceAstralView(Transform parent, TranceAssetRegistry assets)
        {
            this.assets = assets;
            root = TranceWidgets.Rect("AstralConstellation", parent, Vector2.zero, Vector2.zero);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;

            // The reticle never collides with the world or UI nodes.
            reticle = TranceWidgets.Rect("AstralReticle", root, Vector2.zero, Vector2.one * 32);
            var reticleColor = new Color(.75f, .88f, .94f, .72f);
            TranceWidgets.Image("Horizontal", reticle, Vector2.zero, new Vector2(18, 1), null, reticleColor);
            TranceWidgets.Image("Vertical", reticle, Vector2.zero, new Vector2(1, 18), null, reticleColor);
            TranceWidgets.Image("Center", reticle, Vector2.zero, new Vector2(3, 3), null, reticleColor);

            selectedText = TranceWidgets.Text(root, "", 25, TranceWidgets.Ink);
            selectedText.rectTransform.anchorMin = selectedText.rectTransform.anchorMax = new Vector2(.5f, .075f);
            selectedText.rectTransform.sizeDelta = new Vector2(850, 46);
            selectedText.alignment = TextAnchor.MiddleCenter;
            selectedText.raycastTarget = false;

            hint = TranceWidgets.Text(root, "E   ·   Esc", 17, new Color(.77f, .82f, .85f, .85f));
            hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = new Vector2(.5f, .025f);
            hint.rectTransform.sizeDelta = new Vector2(680, 36);
            hint.alignment = TextAnchor.MiddleCenter;
            hint.raycastTarget = false;
        }

        internal void CaptureCursor()
        {
            if (cursorCaptured) return;
            priorVisible = Cursor.visible; priorLock = Cursor.lockState;
            cursorCaptured = true;
            if (Application.isFocused) LockCursor();
        }

        private static void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        internal void ReleaseCursor()
        {
            if (!cursorCaptured) return;
            cursorCaptured = false;
            Cursor.lockState = priorLock;
            Cursor.visible = priorVisible;
        }

        internal void Sync(AbilityRegistry registry, PlayerSorceryData data,
            string ability, string modifier, int? slot)
        {
            selectedAbility = ability; selectedModifier = modifier; selectedSlot = slot;
            markName = SorceryLocalization.Format(SorceryLocalizationKeys.UI.MarkHeading,
                SorceryProgression.MarkLevel(data));
            foreach (var visual in visuals)
                if (visual.Root) { visual.Root.gameObject.SetActive(false); UnityEngine.Object.Destroy(visual.Root.gameObject); }
            visuals.Clear();
            nodes = TranceAstralLayout.Build(registry, data);

            foreach (var node in nodes)
            {
                var size = node.Size;
                var rect = TranceWidgets.Rect("Astral_" + node.Kind, root, Vector2.zero, Vector2.one * size);
                var color = NodeColor(registry, node);
                var glow = TranceWidgets.Image("Aura", rect, Vector2.zero, Vector2.one * size * 1.7f,
                    assets.Get("effects/glow.png"), color);
                TranceWidgets.Image("Socket", rect, Vector2.zero, Vector2.one * size,
                    assets.Get("frames/socket.png"), new Color(.9f, .86f, .76f, .72f));
                var rim = TranceWidgets.Image("Rim", rect, Vector2.zero, Vector2.one * size,
                    assets.Get("rings/rim.png"), color);
                var rune = TranceWidgets.Image("Rune", rect, Vector2.zero, Vector2.one * size * .64f,
                    NodeRune(node), color);
                if (!node.Learned)
                    TranceWidgets.Image("Locked", rect, new Vector2(size * .31f, -size * .31f),
                        Vector2.one * 19, assets.Get("runes/lock.png"), new Color(.7f, .67f, .65f, .7f));
                // Text is deliberately compact; the detailed panel is stage 4.
                var label = TranceWidgets.Text(rect, NodeName(node), 14, TranceWidgets.Ink);
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(.5f, 0);
                label.rectTransform.anchoredPosition = new Vector2(0, -17);
                label.rectTransform.sizeDelta = new Vector2(148, 27);
                label.alignment = TextAnchor.MiddleCenter;
                label.raycastTarget = false;
                visuals.Add(new Visual { Root = rect, Glow = glow, Rim = rim, Rune = rune,
                    Label = label, Color = color });
            }
            // The reticle and captions must render above the rune sprites.
            reticle.SetAsLastSibling();
            selectedText.rectTransform.SetAsLastSibling();
            hint.rectTransform.SetAsLastSibling();
            hovered = -1;
            Paint();
        }

        private Sprite NodeRune(TranceAstralNode node)
        {
            if (node.Kind == TranceAstralKind.Modifier) return assets.Modifier(node.Ability, node.Modifier);
            return node.Kind == TranceAstralKind.Ability ? assets.Rune(node.Ability) : assets.BaseRune;
        }

        private Color NodeColor(AbilityRegistry registry, TranceAstralNode node)
        {
            Color color = TranceWidgets.Bronze;
            if (node.Ability != null && registry.TryGet(node.Ability, out var a))
                color = assets.Color(a.Definition);
            if (node.Kind == TranceAstralKind.Slot) color = new Color(.69f, .76f, .87f);
            if (!node.Learned) color = Color.Lerp(color, new Color(.35f, .35f, .39f), .64f);
            return color;
        }

        private string NodeName(TranceAstralNode node)
        {
            if (node.Kind == TranceAstralKind.Mark) return markName;
            if (node.Kind == TranceAstralKind.Slot)
                return SorceryLocalization.Format(SorceryLocalizationKeys.UI.TranceSlotTitle, node.SlotNumber);
            return SorceryLocalization.Translate(node.NameToken);
        }

        private bool Selected(TranceAstralNode node) =>
            node.Ability == selectedAbility &&
            node.Modifier == selectedModifier && node.Slot == selectedSlot &&
            (node.Kind != TranceAstralKind.Slot || node.Slot.HasValue);

        internal void Tick()
        {
            if (cursorCaptured)
            {
                if (Application.isFocused)
                {
                    LockCursor();
                    TranceAstralLayout.MoveGaze(ref yaw, ref pitch,
                        UnityEngine.Input.GetAxisRaw("Mouse X") * 1.8f,
                        UnityEngine.Input.GetAxisRaw("Mouse Y") * 1.8f);
                }
                else
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }
            hovered = Application.isFocused ? TranceAstralLayout.Hover(nodes, yaw, pitch,
                root.rect.width, root.rect.height) : -1;
            Paint();
        }

        private void Paint()
        {
            var time = Time.unscaledTime;
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i]; var visual = visuals[i];
                float depth;
                var point = TranceAstralLayout.Project(node.Yaw, node.Pitch,
                    yaw, pitch, root.rect.width, root.rect.height, out depth);
                var visible = depth > .05f && Mathf.Abs(point.x) < root.rect.width * .6f &&
                    Mathf.Abs(point.y) < root.rect.height * .6f;
                visual.Root.gameObject.SetActive(visible);
                if (!visible) continue;
                var hover = i == hovered;
                var selected = Selected(node);
                visual.Root.anchoredPosition = point + Vector2.up *
                    (3.5f * Mathf.Sin(time * (1.15f + (i % 3) * .12f) + i * 1.2f));
                float emphasis = hover ? 1.12f : selected ? 1.06f : 1;
                visual.Root.localScale = Vector3.one * emphasis;
                var tint = Color.Lerp(visual.Color, Color.white, hover ? .24f : 0);
                visual.Glow.color = new Color(tint.r, tint.g, tint.b,
                    (node.Active ? .27f : .13f) + (hover ? .35f : selected ? .17f : 0) +
                    .04f * Mathf.Sin(time * 1.6f + i));
                visual.Rim.color = new Color(tint.r, tint.g, tint.b, hover ? 1 : .67f);
                visual.Rune.color = new Color(tint.r, tint.g, tint.b, hover ? 1 : .83f);
                visual.Label.color = new Color(.88f, .87f, .82f, hover ? 1 : .68f);
            }
            var target = hovered >= 0 ? nodes[hovered] : null;
            if (target != null) selectedText.text = NodeName(target);
            else selectedText.text = string.Empty;
        }

        internal bool TryGetHovered(out string ability, out string modifier, out int? slot)
        {
            ability = modifier = null; slot = null;
            if (hovered < 0 || hovered >= nodes.Count) return false;
            var target = nodes[hovered];
            // The Mark is selectable too, but this preview never invokes a purchase.
            ability = target.Ability; modifier = target.Modifier; slot = target.Slot;
            return true;
        }
    }
}
