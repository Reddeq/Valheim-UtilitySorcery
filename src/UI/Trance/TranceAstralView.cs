using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    // Real 3D runes, created in the isolated astral scene around a seated hero.
    // Only the reticle and compact hover caption are UI overlays. The player's
    // orbit camera supplies genuine perspective and parallax, not fake 2D motion.
    internal sealed class TranceAstralView
    {
        private sealed class Visual
        {
            internal Transform Root;
            internal Vector3 Home;
            internal SpriteRenderer Aura, Rim, Rune;
            internal LineRenderer Thread, ThreadHalo;
            internal Color Color;
        }

        private readonly RectTransform root;
        private readonly TranceAssetRegistry assets;
        private readonly TrancePlayerFocus focus;
        private readonly List<Visual> visuals = new List<Visual>();
        private List<TranceAstralNode> nodes = new List<TranceAstralNode>();
        private readonly Text selectedText, hint;
        private Material discMaterial, threadMaterial, threadGlowMaterial;
        private int hovered = -1;
        internal bool HasExpandedGroup => expandedGroup != null;
        private string expandedGroup, closingGroup;
        private float groupOpenedAt, groupClosedAt;
        // Never restart the burst when progression/localization refreshes the nodes.
        private float entranceStartedAt = -1f;
        private string selectedAbility, selectedModifier, markName;
        private int? selectedSlot;
        private bool cursorCaptured, previousVisibility;
        private CursorLockMode previousLock;

        internal TranceAstralView(Transform parent, TranceAssetRegistry assets, TrancePlayerFocus focus)
        {
            this.assets = assets;
            this.focus = focus ?? throw new ArgumentNullException(nameof(focus));
            // Real shallow 3D seals provide edges and depth when orbiting,
            // rather than a flat collection of canvas buttons.
            var shader = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            if (shader)
            {
                discMaterial = new Material(shader);
                discMaterial.color = new Color(.24f, .27f, .3f, 1f);
            }
            var threadShader = Shader.Find("Sprites/Default") ??
                Shader.Find("Particles/Alpha Blended");
            if (threadShader) threadMaterial = new Material(threadShader)
                { name = "AstralTranceThreads" };
            var glowShader = Shader.Find("Particles/Additive") ?? threadShader;
            if (glowShader) threadGlowMaterial = new Material(glowShader)
                { name = "AstralTranceThreadGlow" };
            root = TranceWidgets.Rect("AstralAimHUD", parent, Vector2.zero, Vector2.zero);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;

            selectedText = TranceWidgets.Text(root, "", 24, TranceWidgets.Ink);
            selectedText.rectTransform.anchorMin = selectedText.rectTransform.anchorMax = new Vector2(.5f, .085f);
            selectedText.rectTransform.sizeDelta = new Vector2(800, 48);
            selectedText.alignment = TextAnchor.MiddleCenter;
            selectedText.raycastTarget = false;

            hint = TranceWidgets.Text(root, "LMB - Select   |   RMB - Back   |   Esc - Exit",
                17, new Color(.76f, .84f, .88f, .8f));
            hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = new Vector2(.5f, .03f);
            hint.rectTransform.sizeDelta = new Vector2(500, 34);
            hint.alignment = TextAnchor.MiddleCenter;
            hint.raycastTarget = false;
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

        internal void Sync(AbilityRegistry registry, PlayerSorceryData data,
            string ability, string modifier, int? slot)
        {
            selectedAbility = ability;
            selectedModifier = modifier;
            selectedSlot = slot;
            markName = SorceryLocalization.Format(SorceryLocalizationKeys.UI.MarkHeading,
                SorceryProgression.MarkLevel(data));
            if (entranceStartedAt < 0f) entranceStartedAt = Time.unscaledTime;
            var updatedNodes = TranceAstralLayout.Build(registry, data);
            // Selection and group navigation only change which existing seals
            // move into focus. Recreating every primitive, line and sprite on
            // each click caused a large allocation/Destroy spike.
            if (visuals.Count == nodes.Count &&
                TranceAstralLayout.SameSceneNodes(nodes, updatedNodes))
            {
                nodes = updatedNodes;
                UpdateVisuals();
                UpdateHighlights();
                return;
            }
            var previousPositions = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            var previousScales = new Dictionary<string, float>(StringComparer.Ordinal);
            for (int i = 0; i < nodes.Count && i < visuals.Count; i++)
                if (visuals[i].Root)
                {
                    var identity = NodeIdentity(nodes[i]);
                    previousPositions[identity] = visuals[i].Root.position;
                    previousScales[identity] = visuals[i].Root.localScale.x;
                }
            ClearGlyphs();
            nodes = updatedNodes;
            if (expandedGroup != null && !nodes.Exists(node =>
                TranceAstralLayout.IsRoot(node) &&
                TranceAstralLayout.RootKey(node) == expandedGroup))
                expandedGroup = null;

            var scene = focus.SceneRoot;
            if (!scene) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                var rootObject = new GameObject("AstralWorldRune_" + node.Kind + "_" + i);
                rootObject.layer = TrancePlayerFocus.VisualLayer;
                rootObject.transform.SetParent(scene, false);
                var home = TranceAstralLayout.WorldPosition(node, focus.Origin, focus.InitialYaw);
                rootObject.transform.position = previousPositions.TryGetValue(
                    NodeIdentity(node), out var remembered) ? remembered
                    : TranceAstralLayout.IsRoot(node) ? focus.BurstOrigin : home;
                rootObject.transform.localScale = Vector3.one *
                    (previousScales.TryGetValue(NodeIdentity(node), out var scale)
                        ? scale : .001f);
                if (!TranceAstralLayout.IsRoot(node))
                    rootObject.SetActive(false);
                var color = NodeColor(registry, node);
                float diameter = node.Size / 140f;
                CreateDisc(rootObject.transform, diameter);
                var aura = SpritePart(rootObject.transform, "Aura",
                    assets.Get("effects/glow.png"), diameter * 1.62f,
                    new Color(color.r, color.g, color.b, .22f), 0);
                SpritePart(rootObject.transform, "StoneSocket",
                    assets.Get("frames/socket.png"), diameter,
                    new Color(.82f, .79f, .77f, .85f), 1);
                var rim = SpritePart(rootObject.transform, "Rim",
                    assets.Get("rings/rim.png"), diameter,
                    new Color(color.r, color.g, color.b, .85f), 2);
                var icon = NodeRune(registry, node);
                var rune = SpritePart(rootObject.transform, "Rune", icon, diameter * .64f,
                    new Color(color.r, color.g, color.b, 1f), 3);
                if (!node.Learned)
                {
                    var locked = SpritePart(rootObject.transform, "Locked",
                        assets.Get("runes/lock.png"), diameter * .22f,
                        new Color(.8f, .79f, .78f, .85f), 4);
                    if (locked) locked.transform.localPosition =
                        new Vector3(diameter * .31f, -diameter * .31f, -.065f);
                }
                visuals.Add(new Visual { Root = rootObject.transform, Home = home,
                    Aura = aura, Rim = rim, Rune = rune, Color = color,
                    Thread = TranceAstralLayout.IsRoot(node) ? null :
                        CreateThread(scene, color, false),
                    ThreadHalo = node.Kind == TranceAstralKind.Modifier ?
                        CreateThread(scene, color, true) : null });
            }
            hovered = -1;
            UpdateVisuals();
        }

        // Slot icons take the same registered ability sprite as the root rune;
        // the slot's identity/selection remains its numeric slot ID.
        private Sprite NodeRune(AbilityRegistry registry, TranceAstralNode node)
        {
            if (node.Kind == TranceAstralKind.Modifier)
                return assets.Modifier(node.Ability, node.Modifier);
            if (node.Kind == TranceAstralKind.Ability)
                return assets.Rune(node.Ability);
            var assigned = TranceAstralLayout.SlotRuneAbility(node);
            return assigned != null && registry.TryGet(assigned, out var ability)
                ? assets.Rune(ability.Definition.Id) : assets.BaseRune;
        }

        private void CreateDisc(Transform parent, float diameter)
        {
            if (!discMaterial) return; // Keep sprites available on shader-limited clients.
            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "AstralRuneDepth";
            disc.layer = TrancePlayerFocus.VisualLayer;
            disc.transform.SetParent(parent, false);
            // The cylinder's native axis is Y; turn it into a thin Z-facing disc.
            disc.transform.localRotation = Quaternion.Euler(90, 0, 0);
            disc.transform.localScale = new Vector3(diameter, .018f, diameter);
            var collider = disc.GetComponent<Collider>();
            if (collider) { collider.enabled = false; UnityEngine.Object.Destroy(collider); }
            var renderer = disc.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = discMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static SpriteRenderer SpritePart(Transform parent, string name, Sprite sprite,
            float diameter, Color color, int order)
        {
            if (!sprite) return null;
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.layer = TrancePlayerFocus.VisualLayer;
            go.transform.SetParent(parent, false);
            // Unity SpriteRenderer displays its front on local -Z. Place the
            // artwork on the camera-facing side of the opaque 3D seal;
            // the halo is intentionally behind the seal.
            go.transform.localPosition = Vector3.forward * (name == "Aura" ? .04f : -.045f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            // Sprite pixels-per-unit vary across assets: normalize world size.
            float size = Mathf.Max(.001f, Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y));
            go.transform.localScale = Vector3.one * (diameter / size);
            return sr;
        }

        private static string NodeIdentity(TranceAstralNode node) =>
            node.Kind + "/" + node.Ability + "/" + node.Modifier + "/" + node.SlotNumber;

        private LineRenderer CreateThread(Transform scene, Color color, bool halo)
        {
            if (!threadMaterial) return null;
            var obj = new GameObject(halo ? "AstralRuneThreadHalo" :
                "AstralRuneThread", typeof(LineRenderer));
            obj.layer = TrancePlayerFocus.VisualLayer;
            obj.transform.SetParent(scene, false);
            var line = obj.GetComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 13;
            line.startWidth = halo ? .075f : .018f;
            line.endWidth = halo ? .055f : .01f;
            line.sortingOrder = halo ? 0 : 1;
            line.numCapVertices = 2;
            line.numCornerVertices = 3;
            line.sharedMaterial = halo ? threadGlowMaterial : threadMaterial;
            line.startColor = new Color(color.r, color.g, color.b,
                halo ? .08f : .5f);
            line.endColor = new Color(color.r, color.g, color.b,
                halo ? .05f : .25f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        private void ClearGlyphs()
        {
            foreach (var visual in visuals)
            {
                if (visual.Thread) UnityEngine.Object.Destroy(visual.Thread.gameObject);
                if (visual.ThreadHalo)
                    UnityEngine.Object.Destroy(visual.ThreadHalo.gameObject);
                if (visual.Root) { visual.Root.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(visual.Root.gameObject); }
            }
            visuals.Clear();
        }

        private Color NodeColor(AbilityRegistry registry, TranceAstralNode node)
        {
            Color color = TranceWidgets.Bronze;
            if (node.Ability != null && registry.TryGet(node.Ability, out var ability))
                color = assets.Color(ability.Definition);
            if (node.Kind == TranceAstralKind.Slot)
            {
                string assigned = TranceAstralLayout.SlotRuneAbility(node);
                if (assigned != null && registry.TryGet(assigned, out var equipped))
                    color = assets.Color(equipped.Definition);
                else color = new Color(.68f, .78f, .88f);
            }
            if (!node.Learned) color = Color.Lerp(color, new Color(.35f, .36f, .4f), .65f);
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
            node.Ability == selectedAbility && node.Modifier == selectedModifier &&
            node.Slot == selectedSlot &&
            (node.Kind != TranceAstralKind.Slot || node.Slot.HasValue);

        internal void Tick()
        {
            if (cursorCaptured && Application.isFocused)
                ShowCursor(); // Valheim may try to re-lock the mouse after leaving world input.
            var ready = Application.isFocused && focus.ReadyForAim;
            hint.gameObject.SetActive(ready);
            UpdateVisuals();
            hovered = ready ? HoverWorldRune() : -1;
            UpdateHighlights();
        }

        private int HoverWorldRune()
        {
            var camera = focus.AstralCamera;
            if (!camera || Screen.width < 1 || Screen.height < 1) return -1;
            Vector2 cursor = UnityEngine.Input.mousePosition;
            float lens = (.5f * Screen.height) /
                Mathf.Tan(.5f * camera.fieldOfView * Mathf.Deg2Rad);
            int best = -1;
            float closest = float.MaxValue;
            for (int i = 0; i < visuals.Count; i++)
            {
                var visual = visuals[i];
                if (!visual.Root || !visual.Root.gameObject.activeInHierarchy) continue;
                if (TranceAstralLayout.IsRoot(nodes[i]))
                {
                    int ordinal = 0;
                    for (int j = 0; j < i; j++)
                        if (TranceAstralLayout.IsRoot(nodes[j])) ordinal++;
                    if (TranceAstralLayout.RuneArrival(
                        Time.unscaledTime - entranceStartedAt, ordinal) < .96f) continue;
                }
                if (!TranceAstralLayout.IsRoot(nodes[i]))
                {
                    int focusIndex = RootIndex(expandedGroup);
                    int childIndex = ChildOrdinal(i, focusIndex, out _);
                    if (childIndex < 0 || TranceAstralLayout.ChildArrival(
                        Time.unscaledTime - groupOpenedAt, childIndex) < .83f)
                        continue; // Do not click nearly invisible flying-in children.
                }
                var screen = camera.WorldToViewportPoint(visual.Root.position);
                if (screen.z <= 0f || screen.x < 0f || screen.x > 1f ||
                    screen.y < 0f || screen.y > 1f) continue;
                Vector2 center = new Vector2(screen.x * Screen.width,
                    screen.y * Screen.height);
                float radius = Mathf.Clamp(lens * (nodes[i].Size / 260f) /
                    screen.z, 28f, 78f);
                if (!TranceAstralLayout.HitCursor(cursor, center, radius)) continue;
                float normalizedDistance = (cursor - center).sqrMagnitude / (radius * radius);
                if (normalizedDistance >= closest) continue;
                closest = normalizedDistance;
                best = i;
            }
            return best;
        }

        // Clicking a root opens its children in 3D. Clicking a child only
        // selects that page of the existing progression controller: no purchase.
        internal bool TryClick(out string ability, out string modifier, out int? slot)
        {
            ability = modifier = null; slot = null;
            if (!focus.ReadyForAim || !Application.isFocused) return false;
            if (hovered < 0 || hovered >= nodes.Count)
            {
                // Empty-space click closes a group and restores Mark overview.
                return Back();
            }
            var node = nodes[hovered];
            if (TranceAstralLayout.IsRoot(node))
            {
                string key = TranceAstralLayout.RootKey(node);
                closingGroup = expandedGroup;
                groupClosedAt = Time.unscaledTime;
                expandedGroup = expandedGroup == key ? null : key;
                groupOpenedAt = Time.unscaledTime;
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
            const string markKey = "@mark";
            if (expandedGroup == markKey) return;
            closingGroup = expandedGroup;
            groupClosedAt = Time.unscaledTime;
            expandedGroup = markKey;
            groupOpenedAt = Time.unscaledTime;
            hovered = -1;
        }

        internal bool Back()
        {
            if (expandedGroup == null) return false;
            closingGroup = expandedGroup;
            groupClosedAt = Time.unscaledTime;
            expandedGroup = null;
            groupOpenedAt = Time.unscaledTime;
            hovered = -1;
            return true;
        }

        // Sprites face local -Z. Point the seal's +Z AWAY from the orbit camera:
        // otherwise every rune is seen from its back and appears mirrored.
        internal static Quaternion RuneFacing(Vector3 runePosition, Vector3 cameraPosition,
            float wobbleYaw = 0f, float wobbleRoll = 0f)
        {
            var away = runePosition - cameraPosition;
            if (away.sqrMagnitude < .0001f) return Quaternion.identity;
            return Quaternion.LookRotation(away.normalized, Vector3.up) *
                Quaternion.Euler(0f, wobbleYaw, wobbleRoll);
        }

        private int RootIndex(string key)
        {
            for (int i = 0; i < nodes.Count; i++)
                if (TranceAstralLayout.IsRoot(nodes[i]) &&
                    TranceAstralLayout.RootKey(nodes[i]) == key)
                    return i;
            return -1;
        }

        private int ChildOrdinal(int index, int rootIndex, out int childCount)
        {
            int ordinal = -1;
            childCount = 0;
            if (rootIndex < 0) return -1;
            for (int i = 0; i < nodes.Count; i++)
                if (TranceAstralLayout.IsChildOf(nodes[i], nodes[rootIndex]))
                {
                    if (i == index) ordinal = childCount;
                    childCount++;
                }
            return ordinal;
        }

        private void UpdateVisuals()
        {
            var camera = focus.AstralCamera;
            float time = Time.unscaledTime;
            float follow = 1f - Mathf.Exp(-7.5f * Time.unscaledDeltaTime);
            var burst = focus.BurstOrigin;
            int focusedIndex = RootIndex(expandedGroup);
            int closingIndex = RootIndex(closingGroup);
            float closingTime = time - groupClosedAt;
            if (closingTime > .42f)
            {
                closingIndex = -1;
                closingGroup = null;
            }
            var rotation = Quaternion.Euler(0, focus.InitialYaw, 0);
            int rootOrdinal = 0;

            // Roots persist throughout navigation. Only the chosen rune approaches
            // the viewpoint, while every other root moves deeper into the fog.
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                if (!TranceAstralLayout.IsRoot(node)) continue;
                var visual = visuals[i];
                if (!visual.Root) continue;
                var wave = Vector3.up * (.055f *
                    Mathf.Sin(time * 1.05f + i * 1.17f));
                bool focused = i == focusedIndex;
                Vector3 target = focused
                    ? TranceAstralLayout.FocusedRootPosition(focus.Origin, focus.InitialYaw)
                    : focusedIndex >= 0
                        ? TranceAstralLayout.RecessedRootPosition(visual.Home,
                            focus.InitialYaw) : visual.Home;
                target += wave;
                float launch = TranceAstralLayout.RuneArrival(time - entranceStartedAt,
                    rootOrdinal++);
                float targetScale = focusedIndex >= 0 && !focused ? .79f : 1f;
                if (launch < 1f)
                {
                    visual.Root.position = Vector3.Lerp(burst, visual.Home + wave, launch);
                    visual.Root.localScale = Vector3.one * Mathf.Max(.001f, launch);
                }
                else
                {
                    visual.Root.position = Vector3.Lerp(visual.Root.position, target, follow);
                    var scale = Mathf.Lerp(visual.Root.localScale.x, targetScale, follow);
                    visual.Root.localScale = Vector3.one * scale;
                }
                if (camera) visual.Root.rotation = RuneFacing(visual.Root.position,
                    camera.transform.position, 8f * Mathf.Sin(time * .44f + i),
                    2.5f * Mathf.Sin(time * .38f + i));
                visual.Root.gameObject.SetActive(true);
            }

            // The selected rune reveals only its own children. Each satellite
            // unfolds from the parent along a moving, softly swaying energy thread.
            for (int i = 0; i < nodes.Count; i++)
            {
                if (TranceAstralLayout.IsRoot(nodes[i])) continue;
                var visual = visuals[i];
                if (!visual.Root) continue;
                int ordinal = ChildOrdinal(i, focusedIndex, out int count);
                bool collapsing = ordinal < 0 && closingIndex >= 0;
                int parentIndex = focusedIndex;
                float reveal;
                if (collapsing)
                {
                    ordinal = ChildOrdinal(i, closingIndex, out count);
                    parentIndex = closingIndex;
                    reveal = 1f - Mathf.SmoothStep(0f, 1f,
                        Mathf.Clamp01(closingTime / .42f));
                }
                else
                    reveal = TranceAstralLayout.ChildArrival(
                        time - groupOpenedAt, ordinal);
                if (ordinal < 0)
                {
                    if (visual.Thread) visual.Thread.enabled = false;
                    if (visual.ThreadHalo) visual.ThreadHalo.enabled = false;
                    visual.Root.gameObject.SetActive(false);
                    continue;
                }
                var parent = visuals[parentIndex];
                if (!parent.Root) continue;
                if (!visual.Root.gameObject.activeSelf)
                    visual.Root.gameObject.SetActive(true);
                var targetOffset = TranceAstralLayout.ChildOffset(ordinal, count,
                    nodes[i].Kind == TranceAstralKind.Slot);
                var parentPosition = parent.Root.position;
                var destination = parentPosition + rotation * targetOffset +
                    Vector3.up * (.045f * Mathf.Sin(time * 1.26f + i));
                visual.Root.position = Vector3.Lerp(parentPosition, destination, reveal);
                visual.Root.localScale = Vector3.one * Mathf.Max(.001f, reveal);
                if (camera) visual.Root.rotation = RuneFacing(visual.Root.position,
                    camera.transform.position, 7f * Mathf.Sin(time * .39f + i),
                    3f * Mathf.Sin(time * .33f + i));
                DrawThread(visual, parentPosition, visual.Root.position,
                    time, i, reveal, camera ? camera.transform.forward : Vector3.forward,
                    nodes[i].Kind == TranceAstralKind.Modifier && nodes[i].Active);
            }
        }

        private static void DrawThread(Visual child, Vector3 from, Vector3 to,
            float time, int index, float reveal, Vector3 cameraForward, bool activeModifier)
        {
            if (!child.Thread) return;
            var line = child.Thread;
            line.enabled = reveal > .01f;
            var halo = child.ThreadHalo;
            if (halo) halo.enabled = line.enabled && activeModifier;
            if (!line.enabled) return;
            // Bend across the viewer's screen, not in depth. The previous
            // world-up cross product hid most of the movement in perspective.
            Vector3 span = to - from;
            Vector3 lateral = Vector3.Cross(span, cameraForward);
            if (lateral.sqrMagnitude < .0001f)
                lateral = Vector3.Cross(span, Vector3.up);
            if (lateral.sqrMagnitude < .0001f) lateral = Vector3.right;
            lateral.Normalize();
            for (int p = 0; p < line.positionCount; p++)
            {
                float t = (float)p / (line.positionCount - 1);
                float sway = TranceAstralLayout.ThreadOffset(t, time, index, activeModifier);
                Vector3 point = Vector3.Lerp(from, to, t) + lateral * sway;
                line.SetPosition(p, point);
                if (halo && halo.enabled) halo.SetPosition(p, point);
            }
            float brightness = TranceAstralLayout.ThreadBrightness(activeModifier,
                time, index);
            // Active links stand out by hue and light, not by a thick solid ribbon.
            line.startWidth = activeModifier ? .023f : .011f;
            line.endWidth = activeModifier ? .016f : .007f;
            // Preserve the ability hue over the pale mist. A nearly white
            // core looked gray and concealed whether a modifier was enabled.
            var color = Color.Lerp(child.Color, Color.white,
                activeModifier ? .15f : 0f);
            line.startColor = new Color(color.r, color.g, color.b,
                reveal * (activeModifier ? brightness : .22f));
            line.endColor = new Color(color.r, color.g, color.b,
                reveal * (activeModifier ? brightness * .88f : .11f));
            if (halo && halo.enabled)
            {
                halo.startWidth = .075f;
                halo.endWidth = .055f;
                halo.startColor = new Color(child.Color.r, child.Color.g,
                    child.Color.b, reveal * brightness * .26f);
                halo.endColor = new Color(child.Color.r, child.Color.g,
                    child.Color.b, reveal * brightness * .16f);
            }
        }

        private void UpdateHighlights()
        {
            for (int i = 0; i < visuals.Count; i++)
            {
                var visual = visuals[i];
                if (!visual.Root || !visual.Root.gameObject.activeSelf) continue;
                var node = nodes[i];
                bool hoveredNow = i == hovered;
                bool selected = Selected(node);
                bool recessed = expandedGroup != null &&
                    TranceAstralLayout.IsRoot(node) &&
                    TranceAstralLayout.RootKey(node) != expandedGroup;
                float opacity = recessed ? .43f : 1f;
                var color = Color.Lerp(visual.Color, Color.white,
                    hoveredNow ? .26f : 0f);
                if (visual.Aura) visual.Aura.color = new Color(
                    color.r, color.g, color.b,
                    (hoveredNow ? .7f : selected ? .39f :
                        node.Kind == TranceAstralKind.Modifier && node.Active
                            ? .37f + .06f * Mathf.Sin(Time.unscaledTime * 2.15f + i)
                            : node.Active ? .23f : .14f)
                    * opacity);
                if (visual.Rim) visual.Rim.color = new Color(
                    color.r, color.g, color.b, (hoveredNow || node.Kind == TranceAstralKind.Modifier && node.Active ? 1f : .78f) * opacity);
                if (visual.Rune) visual.Rune.color = new Color(
                    color.r, color.g, color.b, (hoveredNow || node.Kind == TranceAstralKind.Modifier && node.Active ? 1f : .87f) * opacity);
            }
            selectedText.text = hovered >= 0 && hovered < nodes.Count
                ? NodeName(nodes[hovered]) : string.Empty;
        }

        internal void Dispose()
        {
            ClearGlyphs();
            if (discMaterial) { UnityEngine.Object.Destroy(discMaterial); discMaterial = null; }
            if (threadMaterial) { UnityEngine.Object.Destroy(threadMaterial); threadMaterial = null; }
            if (threadGlowMaterial) { UnityEngine.Object.Destroy(threadGlowMaterial); threadGlowMaterial = null; }
        }
    }
}
