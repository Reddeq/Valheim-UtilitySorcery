using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    internal sealed class TranceRuneCircleView
    {
        private readonly RectTransform content;
        private readonly TranceAssetRegistry assets;
        private readonly ScrollRect scroll;
        internal TranceRuneCircleView(Transform root, TranceAssetRegistry assets)
        {
            this.assets = assets;
            var viewport = TranceWidgets.Rect("RuneCircleViewport", root, new Vector2(-260, 0), new Vector2(950, 860));
            var hit = viewport.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            content = TranceWidgets.Rect("RuneCircle", viewport, Vector2.zero, new Vector2(920, 840));
            scroll.viewport = viewport; scroll.content = content; scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 35; scroll.inertia = false;
        }
        internal void Render(AbilityRegistry registry, PlayerSorceryData data, string selectedAbility, string selectedModifier, int? selectedSlot,
            bool assigning, Action<string, string, int?> select, Action<string, string, int?, bool> preview, Action<Action> invoke, string flashKey)
        {
            var previousPosition = content.anchoredPosition;
            TranceWidgets.Clear(content);
            var maximumModifiers = 0;
            foreach (var id in registry.OrderedIds)
                if (registry.TryGet(id, out var a)) maximumModifiers = Math.Max(maximumModifiers, a.Definition.Parameters.Count);
            var radius = TranceLayout.Radius(registry.OrderedIds.Count, maximumModifiers);
            var maxArc = 112;
            foreach (var id in registry.OrderedIds)
                if (registry.TryGet(id, out var a)) maxArc = Math.Max(maxArc, TranceLayout.ModifierExtent(a.Definition.Parameters.Count));
            var extent = (float)Math.Max(820, 2 * (radius + maxArc + 52));
            content.sizeDelta = new Vector2(Math.Max(920, extent), Math.Max(840, extent));
            scroll.horizontal = content.sizeDelta.x > 950; scroll.vertical = content.sizeDelta.y > 860;
            content.anchoredPosition = previousPosition;
            var moteSize = (float)Math.Max(790, radius * 2 + 160);
            var motes = TranceWidgets.Rect("Motes", content, Vector2.zero, Vector2.one * moteSize).gameObject.AddComponent<TranceMotes>();
            motes.Initialize(assets.Get("effects/glow.png"), moteSize * 0.46f);
            TranceWidgets.Image("InnerSeal", content, Vector2.zero, Vector2.one * TranceLayout.SealSize, assets.Get("rings/carved.png"), TranceWidgets.Bronze);
            for (var index = 0; index < registry.OrderedIds.Count; index++)
            {
                var id = registry.OrderedIds[index];
                if (!registry.TryGet(id, out var ability)) continue;
                var def = ability.Definition;
                var angle = TranceLayout.Angle(index, registry.OrderedIds.Count);
                TranceLayout.Point(angle, radius, out var x, out var y);
                var position = new Vector2(x, y);
                var learned = SorceryProgression.FindAbility(data, id) != null;
                var assigned = learned && data.slots.Exists(slot => slot.abilityId == id);
                var color = learned ? assets.Color(def) : new Color(0.29f, 0.29f, 0.31f);
                var direction = position.normalized;
                var channelStart = direction * TranceLayout.SealOuterRadius;
                var channelEnd = position - direction * 56;
                TranceWidgets.Line(content, channelStart, channelEnd, 6, new Color(0.09f, 0.08f, 0.075f));
                TranceWidgets.Line(content, channelStart, channelEnd, assigned ? 2.5f : 1, Tint(color, assigned ? 0.9f : learned ? 0.3f : 0.12f));
                TranceWidgets.Image("JunctionGlow", content, channelStart, Vector2.one * 18,
                    assets.Get("effects/glow.png"), Tint(color, assigned ? 0.55f : 0.2f));
                TranceWidgets.Image("Junction", content, channelStart, Vector2.one * 8,
                    assets.Get("frames/socket.png"), Color.white);
                TranceWidgets.Image("JunctionRim", content, channelStart, Vector2.one * 8,
                    assets.Get("rings/rim.png"), color);
                // Links are behind all buttons, including neighboring modifier branches.
                for (var m = 0; m < def.Parameters.Count; m++)
                {
                    var parameter = def.Parameters[m];
                    TranceLayout.Modifier(m, def.Parameters.Count, angle, out var mx, out var my);
                    var target = position + new Vector2(mx, my);
                    var enabled = learned && SorceryProgression.Parameter(data, id, parameter.Id);
                    TranceWidgets.Line(content, position, target, enabled ? 2 : 1, Tint(color, enabled ? 0.65f : 0.18f));
                }
                Node(position, 112, assets.Rune(id), color, assigned, learned, selectedAbility == id && selectedModifier == null && selectedSlot == null,
                    false, () => select(id, null, null), hover => preview(id, null, null, hover), invoke,
                    flashKey == id);
                for (var m = 0; m < def.Parameters.Count; m++)
                {
                    var parameter = def.Parameters[m];
                    TranceLayout.Modifier(m, def.Parameters.Count, angle, out var mx, out var my);
                    var known = SorceryProgression.ModifierLearned(data, id, parameter.Id);
                    Node(position + new Vector2(mx, my), 62, assets.Modifier(id, parameter.Id), known ? assets.Color(def) : new Color(0.27f, 0.27f, 0.29f),
                        learned && SorceryProgression.Parameter(data, id, parameter.Id), known,
                        selectedAbility == id && selectedModifier == parameter.Id && selectedSlot == null, false,
                        () => select(id, parameter.Id, null), hover => preview(id, parameter.Id, null, hover), invoke,
                        flashKey == id + "/" + parameter.Id);
                }
            }
            // Keep three visible seals; locked placeholders never create or unlock saved slots.
            var visibleSlots = Math.Max(SorceryProgression.MaximumSlots, data.slots.Count);
            for (var i = 0; i < visibleSlots; i++)
            {
                TranceLayout.Slot(i, visibleSlots, out var x, out var y);
                if (i >= data.slots.Count)
                {
                    var lockedSlot = -(i + 1);
                    Node(new Vector2(x, y), TranceLayout.SlotSize, assets.BaseRune, new Color(0.23f, 0.23f, 0.25f),
                        false, false, selectedSlot == lockedSlot, false,
                        () => select(null, null, lockedSlot), hover => preview(null, null, lockedSlot, hover), invoke, false);
                    continue;
                }
                var slot = data.slots[i];
                var filled = registry.TryGet(slot.abilityId, out var ability);
                var color = filled ? assets.Color(ability.Definition) : TranceWidgets.Bronze;
                var image = filled ? assets.Rune(slot.abilityId) : assets.BaseRune;
                Node(new Vector2(x, y), TranceLayout.SlotSize, image, color, filled, true, selectedSlot == slot.id || assigning,
                    data.activeSlot == slot.id, () => select(null, null, slot.id), hover => preview(null, null, slot.id, hover), invoke,
                    flashKey == "slot/" + slot.id);
            }
        }
        private void Node(Vector2 position, float size, Sprite rune, Color color, bool active, bool learned, bool selected, bool current,
            Action select, Action<bool> preview, Action<Action> invoke, bool flash, bool interactable = true)
        {
            var root = TranceWidgets.Rect("RuneNode", content, position, Vector2.one * size);
            var glow = TranceWidgets.Image("Glow", root, Vector2.zero, Vector2.one * size * 1.55f, assets.Get("effects/glow.png"), Tint(color, 0.1f));
            var face = TranceWidgets.Image("StoneSocket", root, Vector2.zero, Vector2.one * size, assets.Get("frames/socket.png"), Color.white);
            face.raycastTarget = true;
            var rim = TranceWidgets.Image("StateRim", root, Vector2.zero, Vector2.one * size, assets.Get("rings/rim.png"), color);
            TranceWidgets.Image("Rune", root, Vector2.zero, Vector2.one * size * 0.6f, rune, color);
            var selection = TranceWidgets.Image("Selection", root, Vector2.zero, Vector2.one * (size + TranceLayout.SelectionPadding), assets.Get("rings/selection.png"), TranceWidgets.Ink);
            selection.enabled = selected;
            if (!learned) TranceWidgets.Image("Locked", root, new Vector2(size * 0.29f, -size * 0.29f), Vector2.one * 18, assets.Get("runes/lock.png"), new Color(0.55f, 0.52f, 0.46f));
            if (current) TranceWidgets.Image("CurrentAbility", root, new Vector2(0, -size * 0.5f), Vector2.one * 15, assets.Get("runes/current.png"), TranceWidgets.Ink);
            var button = root.gameObject.AddComponent<Button>(); button.targetGraphic = face; button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.interactable = interactable;
            if (interactable)
            {
                TranceWidgets.AddClickSound(button);
                button.onClick.AddListener(() => invoke(select));
            }
            var node = root.gameObject.AddComponent<TranceNodeView>();
            node.Initialize(glow, rim, selection, color, active, selected, preview);
            if (flash) node.Flash();
        }
        private static Color Tint(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);
    }
}
