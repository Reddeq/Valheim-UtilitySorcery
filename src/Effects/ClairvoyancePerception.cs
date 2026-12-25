using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Clairvoyance;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.CreatureModifiers;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    // Presentation only. No cloned characters, material replacement, ZDO writes
    // or changes to native renderers/animators. One camera and bounded draw lists.
    internal sealed class ClairvoyancePerception : MonoBehaviour
    {
        internal const float ScanInterval = .25f, ResourceRefreshInterval = 2f, FadeSeconds = .4f;
        internal const int MaximumCreatures = 48, MaximumResources = 96;
        private static readonly FieldInfo Picked = typeof(Pickable).GetField("m_picked",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private readonly List<Character> creatureCandidates = new List<Character>();
        private readonly List<GameObject> resourceCandidates = new List<GameObject>();
        private readonly List<GameObject> loadedResources = new List<GameObject>();
        private readonly Dictionary<Character, CreatureVisual> creatures = new Dictionary<Character, CreatureVisual>();
        private readonly Dictionary<GameObject, ResourceVisual> resources = new Dictionary<GameObject, ResourceVisual>();
        private readonly HashSet<Character> seenCreatures = new HashSet<Character>();
        private readonly HashSet<GameObject> seenResources = new HashSet<GameObject>();
        private readonly List<Character> removedCreatures = new List<Character>();
        private readonly List<GameObject> removedResources = new List<GameObject>();
        private readonly Dictionary<GameObject, (PerceptionCategory Category, Pickable Pickable)> resourceTypes =
            new Dictionary<GameObject, (PerceptionCategory Category, Pickable Pickable)>();
        private readonly Dictionary<PerceptionCategory, Material> haloMaterials = new Dictionary<PerceptionCategory, Material>();
        private readonly Stack<MeshRenderer> haloPool = new Stack<MeshRenderer>();
        private Transform haloRoot;
        private float nextReport;
        private int scannedViews, knownResources, maskedResources, harvestedResources, nearbyResources, visibleHalos, fallbackBounds;
        private string resourceSample = "";
        private int cataloguedPieces, nearbyCataloguedPieces, directPickables, extraPickables;
        private ManualLogSource log;
        private ConfigEntry<bool> debugLogging, showDepthClassification, reduceEffects;
        private readonly Plane[] creatureFrustum = new Plane[6];
        private readonly List<(Renderer Renderer, int Submesh, bool Enemy, bool Modified)> depthDraws =
            new List<(Renderer Renderer, int Submesh, bool Enemy, bool Modified)>();
        // Latch failures for this component lifetime; don't retry a broken path every frame.
        private bool depthRenderFailed, creatureRenderFailed;
        private ClairvoyanceDepthDiagnostic depthDiagnostic;
        private bool collectDiagnostics;
        private SorceryPersistence persistence;
        private int categoryMask = ClairvoyanceCategories.Default;
        private bool categoriesDirty = true;
        private TuningValue<bool> creatureEnabled, resourceEnabled;
        private TuningValue<float> creatureRadius, resourceRadius, creatureOpacity, resourceOpacity;
        private Camera camera;
        private CommandBuffer silhouettes;
        private Material friendly, hostile, friendlyOccluded, hostileOccluded, halo;
        private static readonly int CreatureOcclusionMask = LayerMask.GetMask("terrain", "static_solid", "piece", "Default", "Default_small", "viewblock", "vehicle");
        private float nextCreatureReport;
        private Mesh quad;
        private Texture2D texture;
        private Player owner;
        private ZNetScene scene;
        private float nextScan, nextResourceRefresh, blend;
        private bool warnedResources, wasRealSight;
        private float afterimageUntil, afterimageInitialBlend;
        private Vector3 origin;

        private sealed class CreatureVisual
        {
            internal Renderer[] Renderers;
            internal bool Enemy, Modified;
            internal float RefreshAt, NextVisibility;
            internal bool Occluded;
            internal CreatureVisual(Character character) { Refresh(character); }
            internal void Refresh(Character character)
            {
                Renderers = CollectRenderers(character.transform);
                RefreshAt = Time.unscaledTime + 1f;
            }
        }
        private sealed class ResourceVisual
        {
            internal Renderer[] Renderers;
            internal readonly PerceptionCategory Category;
            internal Pickable Pickable;
            private Collider[] colliders;
            internal Collider[] Colliders(GameObject resource) => colliders ?? (colliders = resource.GetComponentsInChildren<Collider>(true));
            internal MeshRenderer Halo;
            internal float RefreshAt;
            internal ResourceVisual(GameObject resource, PerceptionCategory category, Pickable pickable)
            { Category = category; Pickable = pickable; Refresh(resource); }
            internal void Refresh(GameObject resource)
            {
                // Resource bounds can come from an active lower LOD. Unlike
                // creature silhouettes, we only measure the geometry here.
                Renderers = resource.GetComponentsInChildren<Renderer>(true);
                colliders = null;
                RefreshAt = Time.unscaledTime + 1f;
            }
        }

        internal void Initialize(ConfigFile config, ManualLogSource logger, SorceryPersistence state)
        {
            log = logger; persistence = state; persistence.Changed += OnProgressionChanged;
            debugLogging = ConfigBindings.DebugLogging(config);
            reduceEffects = ConfigBindings.ReduceScreenEffects(config);
            showDepthClassification = config.Bind(SorceryConfigSections.Debug, "ClairvoyanceDepthShowClassification", false,
                "Show cyan visible and magenta occluded pixels instead of the normal faction-tinted depth effect.");
            depthDiagnostic = new ClairvoyanceDepthDiagnostic(log);
            creatureEnabled = new TuningValue<bool>(true);
            resourceEnabled = new TuningValue<bool>(true);
            creatureRadius = new TuningValue<float>(30f);
            resourceRadius = new TuningValue<float>(30f);
            creatureOpacity = new TuningValue<float>(.55f);
            resourceOpacity = new TuningValue<float>(.55f);
        }

        private void OnEnable() => Camera.onPreCull += Render;
        private void OnDisable() { Camera.onPreCull -= Render; Reset(); }
        private void OnDestroy() { if (persistence != null) persistence.Changed -= OnProgressionChanged; Reset(); ReleaseAssets(); }
        private void OnProgressionChanged(Player player) { if (player == owner) categoriesDirty = true; }
        private static bool Valid(Player player) => PlayerAuthority.IsWorldReady && PlayerAuthority.IsLocalOwner(player)
            && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene() && ZNetScene.instance;

        private void LateUpdate()
        {
            if (creatureEnabled == null) return;
            try
            {
                var player = Player.m_localPlayer;
                if (!Valid(player)) { Reset(); return; }
                if (owner != player || scene != ZNetScene.instance)
                { Reset(); owner = player; scene = ZNetScene.instance; }

                if (categoriesDirty)
                {
                    categoryMask = ClairvoyanceCategories.Mask(persistence.Snapshot(player)?.perceptionCategories);
                    categoriesDirty = false;
                    nextScan = 0f;
                }
                // Refresh counters immediately when diagnostics are enabled at runtime.
                bool diagnostics = debugLogging.Value;
                if (diagnostics != collectDiagnostics)
                {
                    collectDiagnostics = diagnostics;
                    nextScan = nextResourceRefresh = nextReport = 0f;
                }
                bool realSight = ClairvoyanceSession.IsActive(player);
                bool preview = OdinRitual.Preview(player);
                bool active = (realSight || preview) && (creatureEnabled.Value || resourceEnabled.Value);
                float now = Time.unscaledTime;
                if (active)
                {
                    if (realSight && !wasRealSight) nextScan = nextResourceRefresh = 0f;
                    afterimageUntil = 0f;
                }
                else if (wasRealSight && !realSight && !preview && blend > 0f
                    && (creatureEnabled.Value || resourceEnabled.Value)
                    && persistence.ModifierEnabled(player, AbilityIds.Clairvoyance, ModifierIds.Afterimage))
                {
                    afterimageUntil = now + AbilityBalance.AfterimageDuration;
                    afterimageInitialBlend = blend;
                }
                wasRealSight = realSight && active;
                if (afterimageUntil > 0f && (!persistence.ModifierEnabled(player, AbilityIds.Clairvoyance, ModifierIds.Afterimage)
                    || !(creatureEnabled.Value || resourceEnabled.Value)))
                    afterimageUntil = 0f;
                if (!active && blend <= 0f) return;
                if (!active && afterimageUntil > 0f)
                {
                    blend = AfterimageBlend(afterimageInitialBlend, afterimageUntil - now);
                    if (blend > 0f) PruneAfterimage(player);
                }
                else
                    blend = Mathf.MoveTowards(blend, active ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds);
                if (blend <= 0f) { Reset(); return; }
                if (!EnsureAssets()) { enabled = false; return; }
                var main = Utils.GetMainCamera();
                if (main != camera) Attach(main);
                if (!camera) { HideHalos(); return; }
                if (active && Time.unscaledTime >= nextScan)
                {
                    nextScan = Time.unscaledTime + ScanInterval;
                    Scan(player);
                }
                UpdateResourceHalos(camera);
                if (collectDiagnostics && active && Time.unscaledTime >= nextReport)
                {
                    nextReport = Time.unscaledTime + 10f;
                    log.LogDebug("[ClairvoyanceResources] enabled="+resourceEnabled.Value+
                        "; opacity="+resourceOpacity.Value+"; mask="+categoryMask+"; views="+scannedViews+
                        "; catalog="+knownResources+"; nearby="+nearbyResources+"; filtered="+maskedResources+
                        "; harvested="+harvestedResources+"; selected="+resources.Count+
                        "; cataloguedPieces="+cataloguedPieces+"; nearbyPieces="+nearbyCataloguedPieces+
                        "; pickables="+directPickables+"; extraPickables="+extraPickables+
                        "; halos="+visibleHalos+"; fallbackBounds="+fallbackBounds+
                        "; camera="+camera.name+"; sample="+resourceSample);
                }
            }
            catch (Exception e) { Fail(e); }
        }

        internal static float AfterimageBlend(float initial, float remaining) =>
            initial * Mathf.Clamp01(remaining / AbilityBalance.AfterimageFadeDuration);

        // Only existing targets can survive the session; never repopulate these
        // lists until paid sight or the independent ritual preview scans again.
        private void PruneAfterimage(Player player)
        {
            var position = player.transform.position;
            removedCreatures.Clear();
            foreach (var pair in creatures)
                if (!creatureEnabled.Value || !CreatureEligible(pair.Key, player)
                    || !InRange(position, pair.Key.transform.position, creatureRadius.Value)
                    || !ClairvoyanceCategories.Includes(categoryMask, pair.Value.Enemy ? PerceptionCategory.Hostile : PerceptionCategory.Friendly))
                    removedCreatures.Add(pair.Key);
            foreach (var character in removedCreatures) creatures.Remove(character);
            removedResources.Clear();
            foreach (var pair in resources)
                if (!resourceEnabled.Value || !ResourceEligible(pair.Key, pair.Value.Pickable)
                    || !InRange(position, pair.Key.transform.position, resourceRadius.Value)
                    || !ClairvoyanceCategories.Includes(categoryMask, pair.Value.Category))
                    removedResources.Add(pair.Key);
            foreach (var resource in removedResources)
            {
                ReturnHalo(resources[resource]);
                resources.Remove(resource);
            }
        }

        private bool EnsureAssets()
        {
            if (friendly && hostile && friendlyOccluded && hostileOccluded && halo && quad && texture) return true;
            var native = Canvas.GetDefaultCanvasMaterial();
            if (!native || !native.shader || !native.shader.isSupported)
            { log.LogWarning("Clairvoyance highlights: native UI shader unavailable."); return false; }
            // The proven final-camera overlay does not require scene depth.
            // World collision determines whether a creature is visible.
            friendly = MakeMaterial(native, CompareFunction.Always, "Clairvoyance friendly tint");
            hostile = MakeMaterial(native, CompareFunction.Always, "Clairvoyance hostile tint");
            friendly.mainTexture = hostile.mainTexture = Texture2D.whiteTexture;
            friendlyOccluded = MakeMaterial(native, CompareFunction.Always, "Clairvoyance friendly echo");
            hostileOccluded = MakeMaterial(native, CompareFunction.Always, "Clairvoyance hostile echo");
            halo = MakeMaterial(native, CompareFunction.LessEqual, "Clairvoyance resource");
            texture = new Texture2D(64, 64, TextureFormat.RGBA32, false) { name = "Clairvoyance soft halo", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[64 * 64];
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float dx = (x - 31.5f) / 31.5f, dy = (y - 31.5f) / 31.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                pixels[y * 64 + x] = new Color(1f, 1f, 1f, Mathf.Pow(Mathf.Clamp01(1f - r), 1.2f));
            }
            texture.SetPixels(pixels); texture.Apply(false, true); halo.mainTexture = texture;
            // Creature echoes use the actual animated geometry, not the resource halo.
            friendlyOccluded.mainTexture = hostileOccluded.mainTexture = Texture2D.whiteTexture;
            quad = new Mesh { name = "Clairvoyance halo quad" };
            quad.vertices = new[] { new Vector3(-.5f,-.5f,0), new Vector3(-.5f,.5f,0), new Vector3(.5f,.5f,0), new Vector3(.5f,-.5f,0) };
            quad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            quad.triangles = new[] { 0,1,2,0,2,3 };
            quad.RecalculateBounds();
            foreach (var category in ClairvoyanceCategories.Ordered)
            {
                if (category == PerceptionCategory.Friendly || category == PerceptionCategory.Hostile) continue;
                var material = new Material(halo) { name = "Clairvoyance halo " + category };
                haloMaterials.Add(category, material);
            }
            return true;
        }
        private static Material MakeMaterial(Material native, CompareFunction depth, string name)
        {
            var material = new Material(native) { name = name, renderQueue = 3000, color = Color.white };
            material.SetInt("unity_GUIZTestMode", (int)depth);
            material.DisableKeyword("UNITY_UI_CLIP_RECT");
            material.DisableKeyword("UNITY_UI_ALPHACLIP");
            return material;
        }

        private void Attach(Camera target)
        {
            Detach();
            if (!target) return;
            camera = target;
            silhouettes = new CommandBuffer { name = "Utility Sorcery Clairvoyance creature perception" };
            // The original working path draws into the final graded camera image.
            camera.AddCommandBuffer(CameraEvent.AfterImageEffects, silhouettes);
        }
        private void Detach()
        {
            depthDiagnostic?.Detach();
            if (camera && silhouettes != null) camera.RemoveCommandBuffer(CameraEvent.AfterImageEffects, silhouettes);
            silhouettes?.Release(); silhouettes = null; camera = null;
        }
        private static bool InRange(Vector3 a, Vector3 b, float radius) => (a-b).sqrMagnitude <= radius * radius;
        private static bool CreatureEligible(Character character, Player player) =>
            character && character != player && !(character is Player) && character.gameObject.activeInHierarchy && !character.IsDead();
        private bool ResourceEligible(GameObject resource, Pickable pickable)
        {
            if (!resource || !resource.activeInHierarchy) return false;
            if (!pickable) return true; // explicit natural non-Pickable catalog only
            // Do not highlight the harvested bush/stump left by a Pickable.
            if (Picked == null || Picked.FieldType != typeof(bool))
            {
                if (!warnedResources) { warnedResources = true; log.LogWarning("Clairvoyance: native Pickable.m_picked unavailable; gatherable highlights skipped."); }
                return false;
            }
            return !(bool)Picked.GetValue(pickable);
        }

        internal static PerceptionCategory ResolveCategory(string instanceName, string prefabName)
        {
            // Prefer the registered prefab identity when mods rename clones.
            if (!string.IsNullOrEmpty(prefabName)) return ClairvoyanceCategories.Classify(prefabName);
            return ClairvoyanceCategories.Classify(instanceName);
        }

        // PlantEverything and similar cultivator mods attach Piece to the
        // original berry/mushroom prefab, including naturally spawned copies.
        // The explicit resource catalog, not Piece, determines its identity.
        internal static bool IsCataloguedResource(PerceptionCategory category, bool itemDrop, bool piece)
            => !itemDrop && (category == PerceptionCategory.Food || category == PerceptionCategory.Alchemy
                || category == PerceptionCategory.Crops || category == PerceptionCategory.Materials
                || category == PerceptionCategory.Minerals || category == PerceptionCategory.Special);

        internal static bool ScanResources(bool enabled, int mask) => enabled && ClairvoyanceCategories.Includes(mask,
            PerceptionCategory.Food | PerceptionCategory.Alchemy | PerceptionCategory.Crops | PerceptionCategory.Materials |
            PerceptionCategory.Minerals | PerceptionCategory.Special);

        internal static bool ScanCreatures(bool enabled, int mask) => enabled &&
            ClairvoyanceCategories.Includes(mask, PerceptionCategory.Friendly | PerceptionCategory.Hostile);

        private bool AddResource(GameObject obj, PerceptionCategory category)
        {
            // Most network objects are not resources. Reject them before component lookups.
            if (!obj || !IsCataloguedResource(category, false, false) || resourceTypes.ContainsKey(obj)
                || obj.GetComponent<ItemDrop>()) return false;
            var pickable = obj.GetComponent<Pickable>() ?? obj.GetComponentInChildren<Pickable>(true);
            resourceTypes.Add(obj, (category, pickable));
            loadedResources.Add(obj);
            if (collectDiagnostics)
            {
                knownResources++;
                if (obj.GetComponent<Piece>()) cataloguedPieces++;
                if (resourceSample.Length < 150) resourceSample += obj.name + " ";
            }
            return true;
        }

        private PerceptionCategory ResourceCategory(ZNetView view)
        {
            var zdo = view.GetZDO();
            var prefab = zdo != null && scene ? scene.GetPrefab(zdo.GetPrefab()) : null;
            return ResolveCategory(view.gameObject.name, prefab ? prefab.name : null);
        }

        private void Scan(Player player)
        {
            origin = player.transform.position;
            creatureCandidates.Clear(); seenCreatures.Clear();
            if (ScanCreatures(creatureEnabled.Value && !creatureRenderFailed, categoryMask))
            {
                foreach (var character in Character.GetAllCharacters())
                    if (CreatureEligible(character, player) && InRange(origin, character.transform.position, creatureRadius.Value))
                    {
                        bool enemy = IsThreat(character.IsTamed(), character.GetBaseAI() is AnimalAI, BaseAI.IsEnemy(character, player));
                        if (ClairvoyanceCategories.Includes(categoryMask, enemy ? PerceptionCategory.Hostile : PerceptionCategory.Friendly)) creatureCandidates.Add(character);
                    }
                creatureCandidates.Sort((a,b) => (a.transform.position-origin).sqrMagnitude.CompareTo((b.transform.position-origin).sqrMagnitude));
                for (int i = 0; i < Math.Min(MaximumCreatures, creatureCandidates.Count); i++)
                {
                    var character = creatureCandidates[i];
                    seenCreatures.Add(character);
                    if (!creatures.TryGetValue(character, out var item)) creatures.Add(character, item = new CreatureVisual(character));
                    else if (Time.unscaledTime >= item.RefreshAt) item.Refresh(character);
                    // Passive AnimalAI flees rather than attacking. Its native
                    // enemy relationship alone does not mean a threat to the viewer.
                    item.Modified = CreatureModifierRules.IsModified(CreatureModifierSystem.Flags(character));
                    item.Enemy = IsThreat(character.IsTamed(), character.GetBaseAI() is AnimalAI,
                        BaseAI.IsEnemy(character, player));
                }
            }
            removedCreatures.Clear();
            foreach (var pair in creatures) if (!seenCreatures.Contains(pair.Key)) removedCreatures.Add(pair.Key);
            foreach (var character in removedCreatures) creatures.Remove(character);

            resourceCandidates.Clear(); seenResources.Clear();
            if (ScanResources(resourceEnabled.Value, categoryMask))
            {
                // Keep both discovery paths for colliderless and modded child Pickables.
                // Refresh the loaded catalogue less often than the nearby target selection.
                if (Time.unscaledTime >= nextResourceRefresh)
                {
                    nextResourceRefresh = Time.unscaledTime + ResourceRefreshInterval;
                    loadedResources.Clear(); resourceTypes.Clear();
                    scannedViews = knownResources = cataloguedPieces = directPickables = extraPickables = 0;
                    resourceSample = "";
                    // Preserve the explicit catalog, but allow catalogued
                    // resources made plantable by third-party mods.
                    foreach (var view in UnityEngine.Object.FindObjectsByType<ZNetView>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    {
                        if (!view || !view.IsValid()) continue;
                        if (collectDiagnostics) scannedViews++;
                        AddResource(view.gameObject, ResourceCategory(view));
                    }
                    // Some modded resources have their Pickable on a child
                    // rather than the network root. Discover those directly
                    // too, without admitting placement ghosts or prefabs.
                    foreach (var pickable in UnityEngine.Object.FindObjectsByType<Pickable>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    {
                        if (!pickable || !pickable.isActiveAndEnabled) continue;
                        if (collectDiagnostics) directPickables++;
                        var view = pickable.GetComponentInParent<ZNetView>();
                        if (!view || !view.IsValid()) continue;
                        if (resourceTypes.ContainsKey(view.gameObject)) continue;
                        var category = ClairvoyanceCategories.Classify(pickable.gameObject.name);
                        if (category == PerceptionCategory.None) category = ResourceCategory(view);
                        if (AddResource(pickable.gameObject, category) && collectDiagnostics) extraPickables++;
                    }
                }
                nearbyResources = maskedResources = harvestedResources = nearbyCataloguedPieces = 0;
                foreach (var resource in loadedResources)
                {
                    if (!resource || !InRange(origin, resource.transform.position, resourceRadius.Value)) continue;
                    if (collectDiagnostics)
                    {
                        nearbyResources++;
                        if (resource.GetComponent<Piece>()) nearbyCataloguedPieces++;
                    }
                    var entry = resourceTypes[resource];
                    if (!ClairvoyanceCategories.Includes(categoryMask, entry.Category))
                    { if (collectDiagnostics) maskedResources++; continue; }
                    if (!ResourceEligible(resource, entry.Pickable))
                    { if (collectDiagnostics) harvestedResources++; continue; }
                    resourceCandidates.Add(resource);
                }
                resourceCandidates.Sort((a,b) => (a.transform.position-origin).sqrMagnitude.CompareTo((b.transform.position-origin).sqrMagnitude));
                for (int i = 0; i < Math.Min(MaximumResources, resourceCandidates.Count); i++)
                {
                    var resource = resourceCandidates[i];
                    seenResources.Add(resource);
                    var entry = resourceTypes[resource];
                    if (!resources.TryGetValue(resource, out var item) || item.Category != entry.Category)
                    {
                        if (item != null) ReturnHalo(item);
                        resources[resource] = new ResourceVisual(resource, entry.Category, entry.Pickable);
                    }
                    else
                    {
                        item.Pickable = entry.Pickable;
                        if (Time.unscaledTime >= item.RefreshAt) item.Refresh(resource);
                    }
                }
            }
            else { loadedResources.Clear(); resourceTypes.Clear(); nextResourceRefresh = 0;
                scannedViews = knownResources = nearbyResources = maskedResources = harvestedResources = 0;
                cataloguedPieces = nearbyCataloguedPieces = directPickables = extraPickables = 0; resourceSample = ""; }
            removedResources.Clear();
            foreach (var pair in resources) if (!seenResources.Contains(pair.Key)) removedResources.Add(pair.Key);
            foreach (var resource in removedResources)
            {
                ReturnHalo(resources[resource]);
                resources.Remove(resource);
            }
        }

        internal static bool IsThreat(bool tamed, bool passiveAnimal, bool nativeEnemy) =>
            !tamed && !passiveAnimal && nativeEnemy;

        private static Renderer[] CollectRenderers(Transform root)
        {
            // Different levels of one LODGroup can all be enabled in the hierarchy.
            // Draw one detailed silhouette, not every copy of the same creature.
            var lower = new HashSet<Renderer>();
            foreach (var group in root.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = group.GetLODs();
                if (lods.Length == 0) continue;
                var first = new HashSet<Renderer>(lods[0].renderers);
                for (int i = 1; i < lods.Length; i++)
                    foreach (var renderer in lods[i].renderers)
                        if (renderer && !first.Contains(renderer)) lower.Add(renderer);
            }
            var result = new List<Renderer>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                if ((renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
                    && !lower.Contains(renderer) && OwnsRenderer(root, renderer.transform))
                    result.Add(renderer);
            return result.ToArray();
        }

        private static bool Renderable(Renderer renderer) => renderer && renderer.enabled
            && !renderer.forceRenderingOff && renderer.gameObject.activeInHierarchy
            && (renderer is MeshRenderer || renderer is SkinnedMeshRenderer);
        private static Mesh SourceMesh(Renderer renderer) =>
            renderer is SkinnedMeshRenderer skin ? skin.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
        private static bool OwnsRenderer(Transform root, Transform child)
        {
            for (var node = child; node; node = node.parent)
            {
                if (node == root) return true;
                if (node.GetComponent<Character>() || node.GetComponent<ItemDrop>() || node.GetComponent<ZNetView>()) return false;
            }
            return false;
        }
        private static Color WithAlpha(Color color, float alpha) { color.a = alpha; return color; }

        internal static float CreatureHighlightOpacity(float configured, bool occluded) =>
            ClairvoyanceCategories.Opacity(configured, true) * (occluded ? .38f : .18f);

        internal static Color CreatureHighlightTint(PerceptionCategory category, bool occluded) =>
            Color.Lerp(ClairvoyanceCategories.Tint(category), new Color(.42f,.42f,.42f,1f), occluded ? .42f : .3f);

        internal static bool IsOccluded(bool centerBlocked, bool upperBlocked, bool lowerBlocked) =>
            centerBlocked || upperBlocked || lowerBlocked;

        // Cached, bounded probes against world geometry only. Partial cover
        // uses the muted hidden treatment; no scene depth attachment is required.
        private static bool Occluded(Camera current, Bounds bounds)
        {
            var origin = current.transform.position;
            var offset = Vector3.up * bounds.extents.y * .6f;
            return IsOccluded(
                Physics.Linecast(origin, bounds.center, CreatureOcclusionMask, QueryTriggerInteraction.Ignore),
                Physics.Linecast(origin, bounds.center + offset, CreatureOcclusionMask, QueryTriggerInteraction.Ignore),
                Physics.Linecast(origin, bounds.center - offset, CreatureOcclusionMask, QueryTriggerInteraction.Ignore));
        }

        private void Render(Camera current)
        {
            if (silhouettes == null || current != camera) return;
            silhouettes.Clear();
            if (!isActiveAndEnabled || !Valid(owner) || scene != ZNetScene.instance || blend <= 0f
                || creatureRenderFailed || !ScanCreatures(creatureEnabled.Value, categoryMask)
                || creatureOpacity.Value <= 0f || creatures.Count == 0
                || current.pixelWidth <= 0 || current.pixelHeight <= 0)
            {
                depthDiagnostic.Detach();
                return;
            }

            var strength = Mathf.SmoothStep(0f, 1f, blend);
            if (!depthRenderFailed)
            {
                try
                {
                    if (depthDiagnostic.Available())
                    {
                        CollectDepthDraws(current);
                        if (!ShouldRenderDepth(depthDraws.Count, current.pixelWidth, current.pixelHeight))
                        {
                            depthDiagnostic.Detach();
                            return;
                        }
                        depthDiagnostic.Attach(current, collectDiagnostics);
                        RenderDepthDiagnostic(current, strength, showDepthClassification.Value);
                        return;
                    }
                }
                catch (Exception e)
                {
                    // Discard any partially recorded GPU work before falling back.
                    silhouettes.Clear();
                    depthRenderFailed = true;
                    log.LogWarning("Clairvoyance spectral rendering failed; using previous silhouettes: " + e);
                }
                finally { depthDraws.Clear(); }
            }

            try
            {
                depthDiagnostic.Detach();
                float visibleOpacity = strength * CreatureHighlightOpacity(creatureOpacity.Value, false);
                friendly.color = WithAlpha(CreatureHighlightTint(PerceptionCategory.Friendly, false), visibleOpacity);
                hostile.color = WithAlpha(CreatureHighlightTint(PerceptionCategory.Hostile, false), visibleOpacity);
                float echoOpacity = strength * CreatureHighlightOpacity(creatureOpacity.Value, true);
                friendlyOccluded.color = WithAlpha(CreatureHighlightTint(PerceptionCategory.Friendly, true), echoOpacity);
                hostileOccluded.color = WithAlpha(CreatureHighlightTint(PerceptionCategory.Hostile, true), echoOpacity);
                var playerPosition = owner.transform.position;
                if (creatureEnabled.Value && creatureOpacity.Value > 0f)
                {
                    silhouettes.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                    int visibleCount = 0, hiddenCount = 0;
                    float now = Time.unscaledTime;
                    foreach (var pair in creatures)
                    {
                        if (!CreatureEligible(pair.Key, owner) || !InRange(playerPosition, pair.Key.transform.position, creatureRadius.Value)) continue;
                        if (!ClairvoyanceCategories.Includes(categoryMask, pair.Value.Enemy ? PerceptionCategory.Hostile : PerceptionCategory.Friendly)) continue;
                        bool found = false;
                        Bounds bounds = default;
                        foreach (var renderer in pair.Value.Renderers)
                        {
                            if (!Renderable(renderer) || (current.cullingMask & (1 << renderer.gameObject.layer)) == 0
                                || !OwnsRenderer(pair.Key.transform, renderer.transform)) continue;
                            var mesh = SourceMesh(renderer);
                            if (!mesh) continue;
                            if (!found) { bounds = renderer.bounds; found = true; }
                            else bounds.Encapsulate(renderer.bounds);
                        }
                        if (!found) continue;
                        if (now >= pair.Value.NextVisibility)
                        {
                            pair.Value.Occluded = Occluded(current, bounds);
                            pair.Value.NextVisibility = now + .15f;
                        }
                        // Both states retain the native animated shape. Never draw
                        // a billboard or both treatments over the same creature.
                        bool hidden = pair.Value.Occluded;
                        if (hidden) hiddenCount++; else visibleCount++;
                        var material = pair.Value.Enemy
                            ? (hidden ? hostileOccluded : hostile)
                            : (hidden ? friendlyOccluded : friendly);
                        foreach (var renderer in pair.Value.Renderers)
                        {
                            if (!Renderable(renderer) || (current.cullingMask & (1 << renderer.gameObject.layer)) == 0
                                || !OwnsRenderer(pair.Key.transform, renderer.transform)) continue;
                            var mesh = SourceMesh(renderer);
                            if (!mesh) continue;
                            for (int i = 0; i < mesh.subMeshCount; i++) silhouettes.DrawRenderer(renderer, material, i, 0);
                        }
                    }
                    if (collectDiagnostics && now >= nextCreatureReport)
                    {
                        nextCreatureReport = now + 10f;
                        log.LogDebug("[ClairvoyanceCreatures] camera=" + current.name + "; path=" + current.actualRenderingPath
                            + "; selected=" + creatures.Count + "; visible=" + visibleCount + "; hidden=" + hiddenCount
                            + "; mask=" + CreatureOcclusionMask + "; blend=" + blend + "; shader=" + friendly.shader.name
                            + "; visibleAlpha=" + visibleOpacity + "; echoAlpha=" + echoOpacity);
                    }
                }
            }
            catch (Exception e)
            {
                silhouettes.Clear();
                creatureRenderFailed = true;
                creatures.Clear();
                log.LogWarning("Clairvoyance creature highlights disabled; resource highlights remain active: " + e);
            }
        }

        internal static bool ShouldRenderDepth(int draws, int width, int height)
            => draws > 0 && width > 0 && height > 0;

        // A conservative world-space margin keeps spectral distortion at the
        // viewport edge. This is only frustum culling, never occlusion culling.
        internal const float CreatureFrustumPadding = 1f;

        private void CollectDepthDraws(Camera current)
        {
            depthDraws.Clear();
            GeometryUtility.CalculateFrustumPlanes(current, creatureFrustum);
            var position = owner.transform.position;
            foreach (var pair in creatures)
            {
                if (!CreatureEligible(pair.Key, owner) || !InRange(position, pair.Key.transform.position, creatureRadius.Value)) continue;
                if (!ClairvoyanceCategories.Includes(categoryMask, pair.Value.Enemy ? PerceptionCategory.Hostile : PerceptionCategory.Friendly)) continue;
                foreach (var renderer in pair.Value.Renderers)
                {
                    if (!Renderable(renderer) || (current.cullingMask & (1 << renderer.gameObject.layer)) == 0
                        || !OwnsRenderer(pair.Key.transform, renderer.transform)) continue;
                    var mesh = SourceMesh(renderer);
                    if (!mesh) continue;
                    var bounds = renderer.bounds;
                    bounds.Expand(2f * CreatureFrustumPadding);
                    if (!GeometryUtility.TestPlanesAABB(creatureFrustum, bounds)) continue;
                    for (int i = 0; i < mesh.subMeshCount; i++)
                        depthDraws.Add((renderer, i, pair.Value.Enemy, pair.Value.Modified));
                }
            }
        }

        private void RenderDepthDiagnostic(Camera current, float strength, bool showClassification)
        {
            depthDiagnostic.Begin(silhouettes, current, strength, showClassification, reduceEffects.Value);
            foreach (var draw in depthDraws)
                depthDiagnostic.Draw(silhouettes, draw.Renderer, draw.Submesh, draw.Enemy, draw.Modified);
            depthDiagnostic.End(silhouettes);
            if (collectDiagnostics && Time.unscaledTime >= nextCreatureReport)
            {
                nextCreatureReport = Time.unscaledTime + 10f;
                log.LogDebug("[ClairvoyanceDepth] mode=" + (showClassification ? "classification" : "style2E") + "; camera=" + current.name + "; depth=" + current.depthTextureMode
                    + "; selected=" + creatures.Count + "; draws=" + depthDraws.Count + "; mask=" + current.pixelWidth + "x" + current.pixelHeight);
            }
        }

        private MeshRenderer RentHalo(PerceptionCategory category)
        {
            if (!haloMaterials.TryGetValue(category, out var material)) return null;
            if (!haloRoot)
            {
                haloRoot = new GameObject("Local Clairvoyance resource halos").transform;
                haloRoot.SetParent(transform, false);
            }
            MeshRenderer renderer = null;
            while (haloPool.Count > 0 && !renderer) renderer = haloPool.Pop();
            if (!renderer)
            {
                var obj = new GameObject("Private resource halo");
                obj.SetActive(false);
                obj.transform.SetParent(haloRoot, false);
                obj.AddComponent<MeshFilter>().sharedMesh = quad;
                renderer = obj.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }
            renderer.sharedMaterial = material;
            return renderer;
        }

        private void ReturnHalo(ResourceVisual visual)
        {
            if (!visual.Halo) return;
            visual.Halo.gameObject.SetActive(false);
            haloPool.Push(visual.Halo);
            visual.Halo = null;
        }

        private void HideHalos()
        {
            foreach (var visual in resources.Values)
                if (visual.Halo) visual.Halo.gameObject.SetActive(false);
            visibleHalos = 0;
        }

        internal static int HaloLayer(int mask, int sourceLayer)
        {
            // Render private halos on a camera-visible world layer even if a
            // vegetation optimizer moved the native resource to another layer.
            if ((mask & 1) != 0) return 0;
            return (mask & (1 << sourceLayer)) != 0 ? sourceLayer : -1;
        }

        private void UpdateResourceHalos(Camera current)
        {
            visibleHalos = fallbackBounds = 0;
            if (!resourceEnabled.Value || resourceOpacity.Value <= 0f)
            { HideHalos(); return; }
            float strength = Mathf.SmoothStep(0f, 1f, blend);
            foreach (var pair in haloMaterials)
                pair.Value.color = WithAlpha(ClairvoyanceCategories.Tint(pair.Key),
                    ClairvoyanceCategories.Opacity(resourceOpacity.Value, false) * strength);
            var position = owner.transform.position;
            foreach (var pair in resources)
            {
                var obj = pair.Key; var item = pair.Value;
                if (!obj || !ClairvoyanceCategories.Includes(categoryMask, item.Category)
                    || !ResourceEligible(obj,item.Pickable) || !InRange(position,obj.transform.position,resourceRadius.Value))
                {
                    if (item.Halo) item.Halo.gameObject.SetActive(false);
                    continue;
                }
                int layer = HaloLayer(current.cullingMask,obj.layer);
                if (layer < 0)
                { if (item.Halo) item.Halo.gameObject.SetActive(false); continue; }
                bool found = false;
                Bounds bounds = default;
                foreach (var renderer in item.Renderers)
                {
                    if (!Renderable(renderer) || !OwnsRenderer(obj.transform,renderer.transform)) continue;
                    if (!found) { bounds = renderer.bounds; found = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
                if (!found)
                {
                    // GPU-instanced vegetation can disable native renderers.
                    // Prefer its physical bounds; if absent, use a small halo
                    // at the catalogued unharvested resource's own position.
                    if (collectDiagnostics) fallbackBounds++;
                    foreach (var collider in item.Colliders(obj))
                    {
                        if (!collider || !collider.gameObject.activeInHierarchy || !collider.enabled || collider.isTrigger
                            || !OwnsRenderer(obj.transform,collider.transform)) continue;
                        if (!found) { bounds = collider.bounds; found = true; }
                        else bounds.Encapsulate(collider.bounds);
                    }
                    if (!found) bounds = new Bounds(obj.transform.position + Vector3.up*.35f,Vector3.one*.5f);
                }
                if (!item.Halo) item.Halo = RentHalo(item.Category);
                if (!item.Halo) continue;
                float size = Mathf.Clamp(Mathf.Max(bounds.size.x,bounds.size.y,bounds.size.z)*1.9f,.8f,3f);
                item.Halo.gameObject.layer = layer;
                item.Halo.transform.SetPositionAndRotation(bounds.center,current.transform.rotation);
                item.Halo.transform.localScale = new Vector3(size,size,1f);
                item.Halo.gameObject.SetActive(true);
                if (collectDiagnostics) visibleHalos++;
            }
        }

        private void Reset()
        {
            Detach();
            foreach (var visual in resources.Values) ReturnHalo(visual);
            creatures.Clear(); resources.Clear(); creatureCandidates.Clear(); resourceCandidates.Clear(); depthDraws.Clear();
            seenCreatures.Clear(); seenResources.Clear(); removedCreatures.Clear(); removedResources.Clear();
            loadedResources.Clear(); resourceTypes.Clear(); owner = null; scene = null;
            nextScan = nextResourceRefresh = blend = nextReport = 0f; categoriesDirty = true;
            afterimageUntil = afterimageInitialBlend = nextCreatureReport = 0f; wasRealSight = false;
            visibleHalos = fallbackBounds = 0;
        }
        private void ReleaseAssets()
        {
            depthDiagnostic?.Dispose();
            if (haloRoot) Destroy(haloRoot.gameObject);
            haloRoot = null; haloPool.Clear();
            foreach (var material in haloMaterials.Values) if (material) Destroy(material);
            haloMaterials.Clear();
            if (friendly) Destroy(friendly);
            if (hostile) Destroy(hostile);
            if (friendlyOccluded) Destroy(friendlyOccluded);
            if (hostileOccluded) Destroy(hostileOccluded);
            if (halo) Destroy(halo);
            if (quad) Destroy(quad);
            if (texture) Destroy(texture);
            friendly = hostile = friendlyOccluded = hostileOccluded = halo = null;
            quad = null; texture = null;
        }
        private void Fail(Exception error)
        {
            log?.LogWarning("Clairvoyance perception disabled after presentation failure: " + error);
            enabled = false; Reset(); ReleaseAssets();
        }
    }
}
