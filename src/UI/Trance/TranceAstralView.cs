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
            internal LineRenderer Thread;
            internal Color Color;
        }

        private readonly RectTransform root, reticle;
        private readonly TranceAssetRegistry assets;
        private readonly TrancePlayerFocus focus;
        private readonly List<Visual> visuals = new List<Visual>();
        private List<TranceAstralNode> nodes = new List<TranceAstralNode>();
        private readonly Text selectedText, hint;
        private Material discMaterial, threadMaterial;
        private int hovered = -1;
        private string expandedGroup;
        private float groupOpenedAt;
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
            root = TranceWidgets.Rect("AstralAimHUD", parent, Vector2.zero, Vector2.zero);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;

            reticle = TranceWidgets.Rect("AstralReticle", root, Vector2.zero, Vector2.one * 32);
            var tint = new Color(.74f, .89f, .95f, .83f);
            TranceWidgets.Image("Horizontal", reticle, Vector2.zero, new Vector2(18, 1), null, tint);
            TranceWidgets.Image("Vertical", reticle, Vector2.zero, new Vector2(1, 18), null, tint);
            TranceWidgets.Image("Center", reticle, Vector2.zero, new Vector2(3, 3), null, tint);
            reticle.gameObject.SetActive(false); // Navigation now uses a real mouse cursor.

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
            var previousPositions = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            for (int i = 0; i < nodes.Count && i < visuals.Count; i++)
                if (visuals[i].Root)
                    previousPositions[NodeIdentity(nodes[i])] = visuals[i].Root.position;
            ClearGlyphs();
            nodes = TranceAstralLayout.Build(registry, data);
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
                rootObject.transform.localScale = Vector3.one * .001f;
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
                var icon = node.Kind == TranceAstralKind.Modifier
                    ? assets.Modifier(node.Ability, node.Modifier)
                    : node.Kind == TranceAstralKind.Ability
                        ? assets.Rune(node.Ability) : assets.BaseRune;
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
                        CreateThread(scene, color) });
            }
            hovered = -1;
            UpdateVisuals();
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

        private LineRenderer CreateThread(Transform scene, Color color)
        {
            if (!threadMaterial) return null;
            var obj = new GameObject("AstralRuneThread", typeof(LineRenderer));
            obj.layer = TrancePlayerFocus.VisualLayer;
            obj.transform.SetParent(scene, false);
            var line = obj.GetComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 13;
            line.startWidth = .018f;
            line.endWidth = .01f;
            line.numCapVertices = 2;
            line.sharedMaterial = threadMaterial;
            line.startColor = new Color(color.r, color.g, color.b, .5f);
            line.endColor = new Color(color.r, color.g, color.b, .25f);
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
            if (node.Kind == TranceAstralKind.Slot) color = new Color(.68f, .78f, .88f);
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
                if (TranceAstralLayout.IsRoot(nodes[i]) &&
                    TranceAstralLayout.RuneArrival(Time.unscaledTime - entranceStartedAt, i) < .96f)
                    continue;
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
                Back();
                return false;
            }
            var node = nodes[hovered];
            if (TranceAstralLayout.IsRoot(node))
            {
                string key = TranceAstralLayout.RootKey(node);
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

        internal bool Back()
        {
            if (expandedGroup == null) return false;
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

        private void UpdateVisuals()
        {
            var camera = focus.AstralCamera;
            float time = Time.unscaledTime;
            var burstPoint = focus.BurstOrigin;
            for (int i = 0; i < visuals.Count; i++)
            {
                var visual = visuals[i];
                if (!visual.Root) continue;
                var node = nodes[i];
                float phase = i * 1.17f;
                // The runes originate from one point in front of the eyes and
                // travel to physical 3D locations; camera movement cannot turn
                // them into static screen-space buttons.
                float arrival = TranceAstralLayout.RuneArrival(
                    time - entranceStartedAt, i);
                var destination = visual.Home + Vector3.up *
                    (.065f * Mathf.Sin(time * (1.05f + (i % 3) * .09f) + phase));
                visual.Root.position = Vector3.Lerp(burstPoint, destination, arrival);
                if (camera)
                    visual.Root.rotation = RuneFacing(
                        visual.Root.position, camera.transform.position,
                        11f * Mathf.Sin(time * .43f + phase),
                        3f * Mathf.Sin(time * .38f + phase));

                bool aiming = i == hovered;
                bool selected = Selected(node);
                var color = Color.Lerp(visual.Color, Color.white, aiming ? .3f : 0);
                if (visual.Aura) visual.Aura.color = new Color(
                    color.r, color.g, color.b,
                    (aiming ? .72f : selected ? .4f : node.Active ? .26f : .16f)
                    + .035f * Mathf.Sin(time * 1.5f + phase));
                if (visual.Rim) visual.Rim.color = new Color(
                    color.r, color.g, color.b, aiming ? 1f : .8f);
                if (visual.Rune) visual.Rune.color = new Color(
                    color.r, color.g, color.b, aiming ? 1f : .88f);
                visual.Root.localScale = Vector3.one *
                    Mathf.Lerp(.001f, aiming ? 1.13f : selected ? 1.06f : 1f, arrival);
            }
            selectedText.text = hovered >= 0 && hovered < nodes.Count
                ? NodeName(nodes[hovered]) : string.Empty;
        }

        internal bool TryGetHovered(out string ability, out string modifier, out int? slot)
        {
            ability = modifier = null; slot = null;
            if (hovered < 0 || hovered >= nodes.Count) return false;
            var target = nodes[hovered];
            ability = target.Ability;
            modifier = target.Modifier;
            slot = target.Slot;
            return true;
        }

        internal void Dispose()
        {
            ClearGlyphs();
            if (discMaterial) { UnityEngine.Object.Destroy(discMaterial); discMaterial = null; }
        }
    }
}
