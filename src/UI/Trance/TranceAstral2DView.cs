using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // Screen-space representation of the astral constellation. No world
    // GameObjects, separate rune camera, 3D render texture, or physics colliders.
    // The real-world dive is owned separately by TrancePlayerFocus.
    internal sealed class TranceAstral2DView
    {
        private sealed class Seal
        {
            internal RectTransform Rect;
            internal Image Aura, Socket, Rim, Rune, Lock;
            internal Color Hue;
            internal Vector2 Position;
            internal float Scale, Alpha;
        }

        private readonly RectTransform root;
        private readonly TranceAssetRegistry assets;
        private readonly TrancePlayerFocus focus;
        private readonly TranceAstral2DTethers threads;
        private readonly Text caption, hint;
        private readonly List<Seal> seals = new List<Seal>();
        private List<TranceAstralNode> nodes = new List<TranceAstralNode>();
        private Vector2 size = new Vector2(1920, 1080);
        private string selectedAbility, selectedModifier, markName;
        private int? selectedSlot;
        private string expandedGroup, closingGroup;
        private float openedAt, closedAt, enteredAt;
        private int hovered = -1, lastCaption = -2;
        private bool cursorCaptured, previousVisibility, previouslyHadLinks;
        private CursorLockMode previousLock;
        private string lastClickKey, lastClickAbility, lastClickModifier;
        private int? lastClickSlot;
        private TranceAstralKind lastClickKind;
        private Vector2 lastClickPosition;
        private float lastClickTime = -10f;

        // Match the ordinary Sorcerer's Mark on the character, not the
        // bronze accent from the removed classic interface.
        internal static Color MarkTint => SorcerersMarkVisualConfig.DefaultMarkTint;
        internal bool HasExpandedGroup => expandedGroup != null;

        internal TranceAstral2DView(Transform parent, TranceAssetRegistry assets,
            TrancePlayerFocus focus)
        {
            this.assets = assets;
            this.focus = focus ?? throw new ArgumentNullException(nameof(focus));
            enteredAt = Time.unscaledTime;
            root = TranceWidgets.Rect("Astral2DConstellation", parent, Vector2.zero, Vector2.zero);
            TranceWidgets.Stretch(root);
            // The rapidly changing runes/threads do not dirty the classic info
            // panel or the fog canvas. Hit-testing remains manual, no raycaster.
            root.gameObject.AddComponent<Canvas>();
            var connections = TranceWidgets.Rect("Astral2DEnergyLinks",
                root, Vector2.zero, Vector2.zero);
            TranceWidgets.Stretch(connections);
            threads = connections.gameObject.AddComponent<TranceAstral2DTethers>();
            threads.raycastTarget = false;
            threads.Attach(this);

            caption = TranceWidgets.Text(root, "", 23, new Color(.09f, .21f, .27f));
            caption.alignment = TextAnchor.MiddleCenter;
            caption.rectTransform.anchorMin = caption.rectTransform.anchorMax =
                caption.rectTransform.pivot = new Vector2(.5f, .5f);
            caption.rectTransform.sizeDelta = new Vector2(600, 42);
            caption.raycastTarget = false;
            hint = TranceWidgets.Text(root,
                SorceryLocalizationKeys.UI.TranceControls,
                16, new Color(.14f, .29f, .34f, .88f));
            hint.alignment = TextAnchor.MiddleCenter;
            hint.rectTransform.anchorMin = hint.rectTransform.anchorMax =
                hint.rectTransform.pivot = new Vector2(.5f, .5f);
            hint.rectTransform.sizeDelta = new Vector2(620, 36);
            hint.raycastTarget = false;
        }

        internal void Fit(Vector2 canvasSize)
        {
            if (canvasSize.x <= 0f || canvasSize.y <= 0f) return;
            size = canvasSize;
            float center = TranceAstral2DLayout.FieldCenter(size);
            caption.rectTransform.anchoredPosition = new Vector2(center, -size.y * .39f);
            hint.rectTransform.anchoredPosition = new Vector2(center, -size.y * .445f);
        }

        internal void CaptureCursor()
        {
            if (cursorCaptured) return;
            previousVisibility = Cursor.visible;
            previousLock = Cursor.lockState;
            cursorCaptured = true;
            if (Application.isFocused) ShowCursor();
        }

        private static void ShowCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        internal void ReleaseCursor()
        {
            if (!cursorCaptured) return;
            cursorCaptured = false;
            Cursor.lockState = previousLock;
            Cursor.visible = previousVisibility;
        }

        internal void Dispose()
        {
            ReleaseCursor();
            // The parent UI overlay owns the sprites and all 2D objects.
            // Nothing is destroyed/recreated when selecting a rune.
        }

        internal void Sync(AbilityRegistry registry, PlayerSorceryData data,
            string ability, string modifier, int? slot)
        {
            selectedAbility = ability;
            selectedModifier = modifier;
            selectedSlot = slot;
            var freshMarkName = SorceryLocalization.Format(SorceryLocalizationKeys.UI.MarkHeading,
                SorceryProgression.MarkLevel(data));
            if (markName != freshMarkName) lastCaption = -2;
            markName = freshMarkName;
            var controls = SorceryLocalization.Translate(SorceryLocalizationKeys.UI.TranceControls);
            if (hint.text != controls) hint.text = controls;
            var updated = TranceAstralLayout.Build(registry, data);
            bool same = SameStructure(nodes, updated);
            if (!same)
            {
                for (int i = 0; i < seals.Count; i++)
                    if (seals[i].Rect)
                    {
                        seals[i].Rect.gameObject.SetActive(false);
                        UnityEngine.Object.Destroy(seals[i].Rect.gameObject);
                    }
                seals.Clear();
            }
            nodes = updated;
            if (expandedGroup != null && RootIndex(expandedGroup) < 0)
                expandedGroup = null;
            if (!same)
            {
                for (int i = 0; i < nodes.Count; i++)
                    seals.Add(CreateSeal(nodes[i]));
            }
            for (int i = 0; i < nodes.Count; i++)
                RefreshSeal(seals[i], nodes[i], registry);
            // A language reload can keep the same hovered rune index.
            // Invalidate cached hover captions even when geometry is unchanged.
            lastCaption = -2;
            if (!same) UpdateVisuals();
            UpdateHighlights();
        }

        // Learned/active/assigned changes only update sprites and tints;
        // the existing buttons and seals keep their identity.
        internal static bool SameStructure(IReadOnlyList<TranceAstralNode> a,
            IReadOnlyList<TranceAstralNode> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i] == null || b[i] == null ||
                    a[i].Kind != b[i].Kind || a[i].Ability != b[i].Ability ||
                    a[i].Modifier != b[i].Modifier ||
                    a[i].SlotNumber != b[i].SlotNumber ||
                    a[i].Yaw != b[i].Yaw || a[i].Pitch != b[i].Pitch ||
                    a[i].Size != b[i].Size)
                    return false;
            return true;
        }

        private Seal CreateSeal(TranceAstralNode node)
        {
            float diameter = node.Size * (TranceAstralLayout.IsRoot(node) ? 1.12f : 1.18f);
            var rect = TranceWidgets.Rect("Astral2DRune_" + node.Kind,
                root, Vector2.zero, Vector2.one * diameter);
            rect.localScale = Vector3.one * .001f;
            var aura = TranceWidgets.Image("Aura", rect, Vector2.zero,
                Vector2.one * diameter * 1.65f, assets.Get("effects/glow.png"), Color.clear);
            var socket = TranceWidgets.Image("StoneSocket", rect, Vector2.zero,
                Vector2.one * diameter, assets.Get("frames/socket.png"), Color.white);
            var rim = TranceWidgets.Image("RuneRim", rect, Vector2.zero,
                Vector2.one * diameter, assets.Get("rings/rim.png"), Color.white);
            var rune = TranceWidgets.Image("Rune", rect, Vector2.zero,
                Vector2.one * diameter * .63f, assets.BaseRune, Color.white);
            var locked = TranceWidgets.Image("Locked", rect,
                new Vector2(diameter * .29f, -diameter * .29f),
                Vector2.one * diameter * .22f, assets.Get("runes/lock.png"), Color.white);
            return new Seal { Rect = rect, Aura = aura, Socket = socket,
                Rim = rim, Rune = rune, Lock = locked, Scale = .001f };
        }

        private void RefreshSeal(Seal seal, TranceAstralNode node,
            AbilityRegistry registry)
        {
            Color hue = node.Kind == TranceAstralKind.Mark ? MarkTint : TranceWidgets.Bronze;
            if (node.Ability != null && registry.TryGet(node.Ability, out var entry))
                hue = assets.Color(entry.Definition);
            if (node.Kind == TranceAstralKind.Slot)
            {
                var assigned = TranceAstralLayout.SlotRuneAbility(node);
                hue = assigned != null && registry.TryGet(assigned, out var equipped)
                    ? assets.Color(equipped.Definition) : new Color(.68f, .78f, .88f);
            }
            if (!node.Learned)
                hue = Color.Lerp(hue, new Color(.36f, .38f, .42f), .65f);
            seal.Hue = hue;

            Sprite sprite;
            if (node.Kind == TranceAstralKind.Modifier)
                sprite = assets.Modifier(node.Ability, node.Modifier);
            else if (node.Kind == TranceAstralKind.Ability)
                sprite = assets.Rune(node.Ability);
            else
            {
                var assigned = TranceAstralLayout.SlotRuneAbility(node);
                sprite = assigned != null && registry.TryGet(assigned, out var power)
                    ? assets.Rune(power.Definition.Id) : assets.BaseRune;
            }
            if (seal.Rune.sprite != sprite) seal.Rune.sprite = sprite;
            seal.Rune.enabled = sprite != null;
            if (seal.Lock.gameObject.activeSelf == node.Learned)
                seal.Lock.gameObject.SetActive(!node.Learned);
        }

        internal void Tick()
        {
            if (cursorCaptured && Application.isFocused) ShowCursor();
            bool ready = Application.isFocused && focus.ReadyForAim;
            if (hint.gameObject.activeSelf != ready) hint.gameObject.SetActive(ready);
            UpdateVisuals();
            hovered = ready ? HoverRune() : -1;
            UpdateHighlights();
            if (lastCaption != hovered)
            {
                lastCaption = hovered;
                caption.text = hovered < 0 ? "" : Name(nodes[hovered]);
            }
            bool hasLinks = expandedGroup != null || closingGroup != null;
            if (hasLinks || previouslyHadLinks) threads.SetVerticesDirty();
            previouslyHadLinks = hasLinks;
        }

        private string Name(TranceAstralNode node)
        {
            if (node.Kind == TranceAstralKind.Mark) return markName;
            if (node.Kind == TranceAstralKind.Slot)
                return SorceryLocalization.Format(
                    SorceryLocalizationKeys.UI.TranceSlotTitle, node.SlotNumber);
            return SorceryLocalization.Translate(node.NameToken);
        }

        private bool Selected(TranceAstralNode node) =>
            node.Ability == selectedAbility && node.Modifier == selectedModifier &&
            node.Slot == selectedSlot &&
            (node.Kind != TranceAstralKind.Slot || node.Slot.HasValue);

        private int RootIndex(string key)
        {
            if (key == null) return -1;
            for (int i = 0; i < nodes.Count; i++)
                if (TranceAstralLayout.IsRoot(nodes[i]) &&
                    TranceAstralLayout.RootKey(nodes[i]) == key) return i;
            return -1;
        }

        private int ChildOrdinal(int index, int rootIndex, out int total)
        {
            int ordinal = -1;
            total = 0;
            if (rootIndex < 0) return -1;
            for (int i = 0; i < nodes.Count; i++)
                if (TranceAstralLayout.IsChildOf(nodes[i], nodes[rootIndex]))
                {
                    if (i == index) ordinal = total;
                    total++;
                }
            return ordinal;
        }

        private void UpdateVisuals()
        {
            if (nodes.Count != seals.Count) return;
            float time = Time.unscaledTime;
            float follow = 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime);
            float unit = TranceAstral2DLayout.Scale(size);
            int focusIndex = RootIndex(expandedGroup);
            int retractIndex = RootIndex(closingGroup);
            float retractTime = time - closedAt;
            if (retractTime > .42f) { retractIndex = -1; closingGroup = null; }
            Vector2 mouse;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                root, UnityEngine.Input.mousePosition, null, out mouse)) mouse = Vector2.zero;
            // Far seals move less than the selected foreground seal.
            var parallax = new Vector2(mouse.x / Mathf.Max(1f, size.x) * 25f,
                mouse.y / Mathf.Max(1f, size.y) * 15f);
            int rootOrdinal = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!TranceAstralLayout.IsRoot(nodes[i])) continue;
                var seal = seals[i];
                bool selected = i == focusIndex;
                var home = TranceAstral2DLayout.RootHome(nodes[i], size);
                Vector2 target = selected
                    ? new Vector2(TranceAstral2DLayout.FieldCenter(size), -20f * unit)
                    : focusIndex >= 0
                        ? new Vector2(TranceAstral2DLayout.FieldCenter(size) +
                            (home.x - TranceAstral2DLayout.FieldCenter(size)) * 1.11f,
                            home.y - 15f * unit)
                        : home;
                target += parallax * (selected ? 1.4f : focusIndex >= 0 ? .48f : .8f);
                target.y += 5f * unit * Mathf.Sin(time * 1.05f + i * 1.17f);
                float arrival = TranceAstralLayout.RuneArrival(time - enteredAt, rootOrdinal++);
                if (arrival < 1f)
                {
                    var burst = new Vector2(TranceAstral2DLayout.FieldCenter(size), -50f * unit);
                    seal.Position = Vector2.Lerp(burst, target, arrival);
                    seal.Scale = Mathf.Max(.001f, arrival) *
                        (selected ? 1.35f : 1f);
                    seal.Alpha = arrival;
                }
                else
                {
                    seal.Position = Vector2.Lerp(seal.Position, target, follow);
                    seal.Scale = Mathf.Lerp(seal.Scale,
                        selected ? 1.35f : focusIndex >= 0 ? .68f : 1f, follow);
                    seal.Alpha = Mathf.Lerp(seal.Alpha,
                        focusIndex >= 0 && !selected ? .43f : 1f, follow);
                }
                seal.Rect.anchoredPosition = seal.Position;
                seal.Rect.localScale = Vector3.one * seal.Scale;
                if (!seal.Rect.gameObject.activeSelf) seal.Rect.gameObject.SetActive(true);
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                if (TranceAstralLayout.IsRoot(nodes[i])) continue;
                var seal = seals[i];
                int ordinal = ChildOrdinal(i, focusIndex, out int count);
                int parentIndex = focusIndex;
                float reveal;
                if (ordinal < 0 && retractIndex >= 0)
                {
                    ordinal = ChildOrdinal(i, retractIndex, out count);
                    parentIndex = retractIndex;
                    reveal = 1f - Mathf.SmoothStep(0f, 1f,
                        Mathf.Clamp01(retractTime / .42f));
                }
                else reveal = TranceAstralLayout.ChildArrival(time - openedAt, ordinal);
                if (ordinal < 0 || parentIndex < 0)
                {
                    seal.Alpha = 0f;
                    if (seal.Rect.gameObject.activeSelf) seal.Rect.gameObject.SetActive(false);
                    continue;
                }
                var parent = seals[parentIndex];
                var offset = TranceAstralLayout.ChildOffset(ordinal, count,
                    nodes[i].Kind == TranceAstralKind.Slot);
                var destination = parent.Position +
                    new Vector2(offset.x, offset.y) * (178f * unit) +
                    parallax * .3f;
                destination.y += 5f * unit * Mathf.Sin(time * 1.26f + i);
                seal.Position = Vector2.Lerp(parent.Position, destination, reveal);
                seal.Scale = Mathf.Max(.001f, reveal) * .91f;
                seal.Alpha = reveal * parent.Alpha;
                bool visible = reveal > .01f && parent.Alpha > .01f;
                if (seal.Rect.gameObject.activeSelf != visible)
                    seal.Rect.gameObject.SetActive(visible);
                if (visible)
                {
                    seal.Rect.anchoredPosition = seal.Position;
                    seal.Rect.localScale = Vector3.one * seal.Scale;
                }
            }
        }

        private int HoverRune()
        {
            if (!Application.isFocused) return -1;
            Vector2 mouse;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                root, UnityEngine.Input.mousePosition, null, out mouse)) return -1;
            float closest = float.MaxValue;
            int best = -1;
            for (int i = 0; i < seals.Count; i++)
            {
                var s = seals[i];
                if (!s.Rect.gameObject.activeSelf || s.Alpha < .7f) continue;
                float radius = Mathf.Max(27f,
                    nodes[i].Size * s.Scale * .52f);
                float distance = (mouse - s.Position).sqrMagnitude;
                if (distance > radius * radius || distance >= closest) continue;
                closest = distance; best = i;
            }
            return best;
        }

        private void UpdateHighlights()
        {
            for (int i = 0; i < seals.Count; i++)
            {
                var s = seals[i];
                if (!s.Rect.gameObject.activeSelf) continue;
                bool hover = i == hovered;
                bool activeModifier = nodes[i].Kind == TranceAstralKind.Modifier &&
                    nodes[i].Active;
                bool chosen = Selected(nodes[i]);
                var hue = Color.Lerp(s.Hue, Color.white, hover ? .28f : .06f);
                float alpha = s.Alpha;
                s.Aura.color = new Color(hue.r, hue.g, hue.b,
                    alpha * (hover ? .7f : chosen ? .42f :
                        activeModifier ? .35f + .06f * Mathf.Sin(Time.unscaledTime * 2.1f + i) : .16f));
                s.Rim.color = new Color(hue.r, hue.g, hue.b, alpha);
                s.Rune.color = new Color(hue.r, hue.g, hue.b, alpha);
                // A neutral-cool socket prevents the old brown frame from
                // tinting the pale-blue Mark; all other sockets stay unchanged.
                s.Socket.color = nodes[i].Kind == TranceAstralKind.Mark
                    ? new Color(.79f, .86f, .94f, alpha * .82f)
                    : new Color(.82f, .79f, .77f, alpha * .82f);
                s.Lock.color = new Color(.8f, .79f, .78f, alpha);
            }
        }

        // Use unscaled UI time: time may pause while the trance is open.
        // A moved top-level seal may leave the pointer during its opening tween,
        // so a second click near the first position still targets that seal.
        internal static bool IsDoubleClick(float elapsed, float pixelDistance, bool sameTarget) =>
            sameTarget && elapsed > 0f && elapsed <= .34f && pixelDistance <= 42f;

        private static string ClickKey(TranceAstralNode node) =>
            node.Kind + "|" + node.Ability + "|" + node.Modifier + "|" + node.Slot;

        internal bool TryClick(out string ability, out string modifier, out int? slot, out bool doubleClick)
        {
            ability = modifier = null;
            slot = null;
            doubleClick = false;
            if (!focus.ReadyForAim || !Application.isFocused) return false;
            var node = hovered >= 0 && hovered < nodes.Count ? nodes[hovered] : null;
            var currentKey = node == null ? null : ClickKey(node);
            var cursor = (Vector2)UnityEngine.Input.mousePosition;
            var sameTarget = currentKey == lastClickKey && currentKey != null ||
                node == null && lastClickKey != null && lastClickKind == TranceAstralKind.Ability;
            if (IsDoubleClick(Time.unscaledTime - lastClickTime,
                Vector2.Distance(cursor, lastClickPosition), sameTarget))
            {
                doubleClick = true;
                ability = lastClickAbility;
                modifier = lastClickModifier;
                slot = lastClickSlot;
                lastClickKey = null;
                return true;
            }
            lastClickKey = null;
            if (node == null) return Back();
            lastClickKey = currentKey;
            lastClickAbility = node.Ability;
            lastClickModifier = node.Modifier;
            lastClickSlot = node.Slot;
            lastClickKind = node.Kind;
            lastClickTime = Time.unscaledTime;
            lastClickPosition = cursor;
            if (TranceAstralLayout.IsRoot(node))
            {
                var key = TranceAstralLayout.RootKey(node);
                closingGroup = expandedGroup;
                closedAt = Time.unscaledTime;
                expandedGroup = expandedGroup == key ? null : key;
                openedAt = Time.unscaledTime;
                hovered = -1;
                if (expandedGroup == null) return true;
            }
            ability = node.Ability;
            modifier = node.Modifier;
            slot = node.Slot;
            return true;
        }

        internal void OpenMarkGroup()
        {
            const string key = "@mark";
            if (expandedGroup == key) return;
            closingGroup = expandedGroup;
            closedAt = Time.unscaledTime;
            expandedGroup = key;
            openedAt = Time.unscaledTime;
            hovered = -1;
        }

        internal bool Back()
        {
            lastClickKey = null;
            if (expandedGroup == null) return false;
            closingGroup = expandedGroup;
            closedAt = Time.unscaledTime;
            expandedGroup = null;
            openedAt = Time.unscaledTime;
            hovered = -1;
            return true;
        }

        // All links are generated in ONE UI mesh, not a separate LineRenderer
        // and halo object per modifier. This mesh lives on the rune Canvas.
        internal void DrawTethers(VertexHelper mesh)
        {
            float unit = TranceAstral2DLayout.Scale(size);
            float time = Time.unscaledTime;
            int expanded = RootIndex(expandedGroup);
            int retract = RootIndex(closingGroup);
            for (int i = 0; i < nodes.Count; i++)
            {
                if (TranceAstralLayout.IsRoot(nodes[i]) || !seals[i].Rect.gameObject.activeSelf)
                    continue;
                int parent = TranceAstralLayout.IsChildOf(nodes[i],
                    expanded >= 0 ? nodes[expanded] : null) ? expanded :
                    retract >= 0 && TranceAstralLayout.IsChildOf(nodes[i], nodes[retract])
                        ? retract : -1;
                if (parent < 0) continue;
                var child = seals[i];
                var source = seals[parent];
                // An equipped ability energizes the Mark -> slot tether,
                // even when that slot is not the currently selected hotbar slot.
                // The slot's hue already comes from its assigned ability.
                bool active = TranceAstral2DLayout.GlowingTether(nodes[i]);
                float brightness = TranceAstralLayout.ThreadBrightness(active, time, i);
                float alpha = Mathf.Min(child.Alpha, source.Alpha) * brightness;
                if (alpha < .01f) continue;
                var hue = child.Hue;
                if (active)
                    AddCurve(mesh, source.Position, child.Position, hue,
                        alpha * .19f, 9f * unit, unit, time, i, true);
                AddCurve(mesh, source.Position, child.Position,
                    Color.Lerp(hue, Color.white, active ? .18f : 0f),
                    alpha * (active ? .9f : .55f),
                    (active ? 2.5f : 1.2f) * unit, unit, time, i, active);
            }
        }

        private static void AddCurve(VertexHelper mesh, Vector2 from, Vector2 to,
            Color tint, float opacity, float width, float unit, float time,
            int index, bool active)
        {
            var delta = to - from;
            if (delta.sqrMagnitude < 1f) return;
            var normal = new Vector2(-delta.y, delta.x).normalized;
            const int segments = 12;
            Vector2 previous = from;
            for (int k = 1; k <= segments; k++)
            {
                float t = (float)k / segments;
                var next = Vector2.Lerp(from, to, t) +
                    normal * (TranceAstralLayout.ThreadOffset(t, time, index, active) *
                    130f * unit);
                var tang = (next - previous).normalized;
                var edge = new Vector2(-tang.y, tang.x) * (width * .5f);
                var c = tint;
                c.a = opacity * Mathf.Lerp(1f, .77f, t);
                int v = mesh.currentVertCount;
                mesh.AddVert(previous - edge, (Color32)c, Vector2.zero);
                mesh.AddVert(previous + edge, (Color32)c, Vector2.zero);
                mesh.AddVert(next - edge, (Color32)c, Vector2.zero);
                mesh.AddVert(next + edge, (Color32)c, Vector2.zero);
                mesh.AddTriangle(v, v + 1, v + 2);
                mesh.AddTriangle(v + 1, v + 3, v + 2);
                previous = next;
            }
        }
    }

    internal static class TranceAstral2DLayout
    {
        // The selected hotbar slot and a populated slot are different states:
        // every populated, unlocked slot needs an illuminated Mark connection.
        internal static bool GlowingTether(TranceAstralNode node) =>
            node != null && (node.Kind == TranceAstralKind.Modifier && node.Active ||
                node.Kind == TranceAstralKind.Slot &&
                TranceAstralLayout.SlotRuneAbility(node) != null);

        internal static float DockScale(Vector2 size) =>
            Mathf.Clamp(Mathf.Min(1f, (size.y - 42f) / 860f,
                size.x * .34f / 470f), .48f, 1f);

        internal static float FieldCenter(Vector2 size) =>
            -(470f * DockScale(size) + 26f) * .5f;

        internal static float Scale(Vector2 size)
        {
            float field = size.x - 470f * DockScale(size) - 26f;
            return Mathf.Clamp(Mathf.Min(1f, field / 1250f,
                size.y / 980f), .5f, 1f);
        }

        internal static Vector2 RootHome(TranceAstralNode node, Vector2 size)
        {
            float depth;
            var screen = TranceAstralLayout.Project(node.Yaw, node.Pitch,
                0f, 0f, size.x, size.y, out depth);
            float unit = Scale(size);
            float fieldWidth = size.x - 470f * DockScale(size) - 26f;
            float halfField = Mathf.Max(140f, fieldWidth * .5f - 90f * unit);
            float center = FieldCenter(size);
            // The fourth and later registered powers must not disappear
            // behind the classic info panel or beyond the left edge.
            return new Vector2(Mathf.Clamp(center + screen.x * unit * .82f,
                    center - halfField, center + halfField),
                screen.y * unit * .77f);
        }
    }

    internal sealed class TranceAstral2DTethers : Graphic
    {
        private TranceAstral2DView owner;
        internal void Attach(TranceAstral2DView view) { owner = view; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            owner?.DrawTethers(vh);
        }
    }
}
