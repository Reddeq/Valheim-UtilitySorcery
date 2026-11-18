using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Configuration;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Localization;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    [DisallowMultipleComponent]
    internal sealed class SorceryUI : MonoBehaviour
    {
        private SorceryPersistence persistence;
        private AbilityRegistry registry;
        private SorceryAwakeningService awakening;
        private TranceAccessService access;
        private ProgressionService progression;
        private ResourceProgressionService resources;
        private LevelProgressionService upgrades;
        private bool lastDebugPermission;
        internal bool CanManageProgression => progression != null && progression.CanDebug(owner);
        private ManualLogSource logger;
        private Player owner;
        private GameObject overlay;
        private GameObject fadingOverlay;
        private Effects.TranceMistVfx mist;
        private GameObject panel;
        private bool blocked;
        private bool opening;
        private static bool inputBlocked;
        private static int lastCloseFrame = -1;
        private string abilityPage;
        private string modifierPage, assigningAbility, flashKey;
        // Negative page values identify locked visual positions, never persisted slot IDs.
        private int? slotPage, assigningSlot;
        private TranceAssetRegistry assets;
        private TranceRuneCircleView circle;
        private TranceInfoPanelView info;
        private TranceAstral2DView astral;
        private TrancePlayerFocus playerFocus;
        private ConfigEntry<bool> astralPrototype;
        private bool astralActive;
        private bool astralHasSelection;
        private Vector2 previousSize;
        private float inventoryRefreshAt;
        private long displayedOwned = -1;
        private string displayedAbility, displayedModifier;
        private int? displayedSlot;
        private bool rebuilding;
        private int lastActionFrame = -1;
        private readonly TranceNodeClicks nodeClicks = new TranceNodeClicks();
        private string status;
        private bool localizationChanged, configurationChanged;
        private AbilityStatsProvider statsProvider;
        private AbilityStats displayedStats = AbilityStats.Empty;
        internal bool IsOpen => blocked;
        // Closing before SorceryInput.Update must not reuse the same key-down event.
        internal static bool GameplayBlocked => inputBlocked || Dreams.DreamEncounterUI.Opened || Dreams.DreamMarkerTypesUI.BlocksInput || lastCloseFrame == Time.frameCount;
        internal event Action<Player> TranceStarted;
        internal event Action TranceEnded;
        internal void Initialize(SorceryPersistence persistence, AbilityRegistry registry,
            SorceryAwakeningService awakening, TranceAccessService access, ProgressionService progression, ResourceProgressionService resources, ManualLogSource logger, Effects.SorceryEffectRegistry effects, AbilityStatsProvider statsProvider, LevelProgressionService upgrades, ConfigEntry<bool> astralPrototype = null)
        {
            this.statsProvider = statsProvider;
            this.persistence = persistence;
            this.registry = registry;
            this.awakening = awakening;
            this.access = access;
            this.progression = progression;
            this.resources = resources;
            this.upgrades = upgrades;
            // UI-only local preference; no server sync, progression data or save migration.
            var plugin = GetComponent<ReddeqsUtilitySorcery.Plugin>();
            this.astralPrototype = astralPrototype ?? (plugin
                ? plugin.Config.Bind("Trance", "AstralPrototypeEnabled", false,
                    "Experimental 3D rune Trance with glowing frameless text and all progression actions. Classic Trance remains the default.")
                : null);
            persistence.Changed += OnProgressionChanged;
            progression.DebugCompleted += OnDebugCompleted;
            this.logger = logger;
            assets = new TranceAssetRegistry(logger, effects);
            // Initialize the lazy manager before testing its scene-owned static GUI root.
            _ = GUIManager.Instance;
            GUIManager.OnCustomGUIAvailable += OnSceneGUIAvailable;
            LocalizationManager.OnLocalizationAdded += OnLocalizationAdded;
        }
        private void OnLocalizationAdded() => localizationChanged = true;
        internal void RefreshConfiguration() => configurationChanged = true;
        private void OnProgressionChanged(Player player) { if (player == owner) localizationChanged = true; }
        private void OnDebugCompleted(Player player, bool success)
        {
            if (player != owner) return;
            status = success ? null : SorceryLocalizationKeys.UI.ProgressionOperationUnavailable;
            if (success && abilityPage != null) flashKey = abilityPage + (modifierPage == null ? "" : "/" + modifierPage);
            localizationChanged = true;
        }
        private void OnSceneGUIAvailable() => Close(true);
        private bool CanRemainOpen(Player player) => access != null && access.CanOpenTrance(player);
        internal bool CanOpen(Player player) => isActiveAndEnabled && !IsOpen && !opening
            && CanRemainOpen(player) && Input.SorceryInput.AllowsGameplayInput
            && persistence != null && persistence.CanWrite(player) && GUIManager.CustomGUIFront;
        internal bool Open(Player player)
        {
            if (!CanOpen(player))
            {
                if (!IsOpen && !opening && PlayerAuthority.IsLocalOwner(player) && player.IsSitting())
                    Effects.AbilityEffectEvents.Failure(player, persistence.SelectedAbility(player),
                        AbilityResult.Failed(AbilityFailure.Rejected, SorceryLocalizationKeys.UI.TranceLocked));
                return false;
            }
            opening = true;
            try
            {
                owner = player;
                player.GetComponent<AbilityController>()?.ReleaseForTrance();
                abilityPage = null;
                astralActive = astralPrototype?.Value == true;
                astralHasSelection = false;

                status = null;
                CreateOverlay();
                Render();
                GUIManager.BlockInput(true);
                astral?.CaptureCursor();
                blocked = true;
                inputBlocked = true;
                TranceStarted?.Invoke(owner);
                return true;
            }
            catch (Exception exception)
            {
                logger.LogError("Cannot open Sorcery trance UI: " + exception);
                Close();
                return false;
            }
            finally { opening = false; }
        }
        private void CreateOverlay()
        {
            // At most one closing backdrop survives. A new menu owns a fresh effect.
            DestroyFadingOverlay();
            overlay = new GameObject("UtilitySorceryTrance", typeof(RectTransform), typeof(Image));
            overlay.layer = GUIManager.UILayer;
            if (!astralActive)
                overlay.AddComponent<TranceBackgroundClick>().Initialize(() => Invoke(ReturnToMark));
            var rect = overlay.GetComponent<RectTransform>();
            rect.SetParent(GUIManager.CustomGUIFront.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var background = overlay.GetComponent<Image>();
            background.color = new Color(0f, 0f, 0f, 0.7f);
            background.raycastTarget = !astralActive;
            // First-person Trance completely conceals the world, even if the
            // borrowed particle texture is unavailable on this game version.
            if (astralActive)
                overlay.AddComponent<TranceAstralBackdrop>().Initialize(background);
            // Classic Trance deliberately keeps its original semi-transparent fog.
            mist = Effects.TranceMistVfx.Create(overlay.transform, logger, astralActive);
            // The temporary dive camera retains the entrance, without a 3D rune scene.
            if (astralActive)
            {
                playerFocus = TrancePlayerFocus.Create(overlay.transform, owner, logger, true);
                if (!playerFocus)
                {
                    logger.LogWarning("Astral Trance first-person camera unavailable; using the classic Trance instead.");
                    astralActive = false;
                    var backdrop = overlay.GetComponent<TranceAstralBackdrop>();
                    if (backdrop) { backdrop.enabled = false; Destroy(backdrop); }
                    background.color = new Color(0f, 0f, 0f, .7f);
                    background.raycastTarget = true;
                    overlay.AddComponent<TranceBackgroundClick>().Initialize(() => Invoke(ReturnToMark));
                }
            }
        }
        private void Render()
        {
            localizationChanged = configurationChanged = false;
            lastDebugPermission = CanManageProgression;
            var data = persistence.Snapshot(owner);
            if (data == null || data.version != PlayerSorceryData.CurrentVersion) { Close(); return; }
            if (assigningAbility != null && (SorceryProgression.FindAbility(data, assigningAbility) == null || data.slots.Count == 0)) assigningAbility = null;
            slotPage = TranceSlotPages.Resolve(data, slotPage);
            if (assigningSlot.HasValue && !data.slots.Exists(s => s.id == assigningSlot && s.abilityId == null)) assigningSlot = null;
            if (!panel)
            {
                panel = TranceWidgets.Rect(astralActive ? "AstralTranceScreen" : "TranceScreen",
                    overlay.transform, Vector2.zero,
                    astralActive ? Vector2.zero : new Vector2(TranceLayout.Width, TranceLayout.Height)).gameObject;
                var group = panel.AddComponent<CanvasGroup>();
                if (astralActive)
                {
                    astral = new TranceAstral2DView(panel.transform, assets, playerFocus);
                    // The 2.5D panel writes directly on the fog using a
                    // small GPU dissolve and slow drifting UI groups.
                    // Never enable the old per-letter mesh ignition effect.
                    info = new TranceInfoPanelView(panel.transform, assets, Invoke, Close,
                        docked2D: true, fogText: true);
                    info.AttachFog(mist);
                }
                else
                {
                    circle = new TranceRuneCircleView(panel.transform, assets);
                    info = new TranceInfoPanelView(panel.transform, assets, Invoke, Close);
                }
                panel.AddComponent<TranceAnimation>().Initialize(group);
                Fit();
            }
            if (astralActive)
            {
                // No duplicate progression logic: the original ShowInfo renders
                // every Mark/ability/modifier/slot action into the classic panel.
                astral.Sync(registry, data, abilityPage, modifierPage, slotPage);
                flashKey = null;
                ShowInfo(abilityPage, modifierPage, slotPage);
                return;
            }
            rebuilding = true;
            try
            {
                circle.Render(registry, data, abilityPage, modifierPage, slotPage, assigningAbility != null,
                    SelectNode, Preview, InvokeNode, flashKey);
                flashKey = null;
                ShowInfo(abilityPage, modifierPage, slotPage);
            }
            finally { rebuilding = false; }
        }
        private void Fit()
        {
            if (!panel || !overlay) return;
            previousSize = overlay.GetComponent<RectTransform>().rect.size;
            if (astralActive)
            {
                var rect = panel.GetComponent<RectTransform>();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                panel.transform.localScale = Vector3.one;
                astral?.Fit(previousSize);
                info?.FitAstral(previousSize);
                return;
            }
            panel.transform.localScale = Vector3.one * (float)TranceLayout.Scale(previousSize.x, previousSize.y);
        }
        private void SelectNode(string ability, string modifier, int? slot)
        {
            if (AssignChosenAbility(ability, modifier, slot)) { nodeClicks.Reset(); return; }
            var activate = nodeClicks.Register(ability, modifier, slot, Time.unscaledTime);
            Select(ability, modifier, slot);
            if (!activate || !registry.TryGet(ability, out var entry)) return;
            var data = persistence.Snapshot(owner);
            if (data == null) return;
            var learnedAbility = SorceryProgression.FindAbility(data, ability) != null;
            if (modifier == null)
            {
                if (!learnedAbility) Purchase(ability, null);
                else BeginAbilityAssignment(ability);
                return;
            }
            foreach (var parameter in entry.Definition.Parameters)
                if (parameter.Id == modifier)
                {
                    if (!SorceryProgression.ModifierLearned(data, ability, modifier)) Purchase(ability, modifier);
                    else if (learnedAbility) ToggleModifier(ability, modifier);
                    return;
                }
        }
        private void ToggleModifier(string abilityId, string modifierId)
        {
            var data = persistence.Snapshot(owner);
            if (data == null) return;
            var success = progression.SetModifier(owner, abilityId, modifierId,
                !SorceryProgression.Parameter(data, abilityId, modifierId));
            status = success ? null : SorceryLocalizationKeys.UI.ProgressionUnavailable;
            if (success) flashKey = abilityId + "/" + modifierId;
        }
        private void BeginAbilityAssignment(string abilityId)
        {
            var data = persistence.Snapshot(owner);
            if (data == null || SorceryProgression.FindAbility(data, abilityId) == null) return;
            if (data.slots.Count == 0) { status = SorceryLocalizationKeys.UI.TranceNoSlots; return; }
            assigningSlot = null; assigningAbility = abilityId; status = null;
            if (astralActive) astral?.OpenMarkGroup();
        }
        private bool AssignChosenAbility(string ability, string modifier, int? slot)
        {
            if (!assigningSlot.HasValue) return false;
            // Clicking another seal changes selection instead of assigning a modifier or buying an ability.
            if (slot.HasValue) { assigningSlot = null; return false; }
            if (modifier != null) { status = SorceryLocalizationKeys.UI.TranceChooseAbility; return true; }
            var data = persistence.Snapshot(owner);
            if (ability == null || data == null || SorceryProgression.FindAbility(data, ability) == null)
            { status = SorceryLocalizationKeys.UI.AbilityUnlearned; return true; }
            var target = assigningSlot.Value;
            if (!progression.AssignSlot(owner, target, ability))
            { status = SorceryLocalizationKeys.UI.ProgressionUnavailable; return true; }
            assigningSlot = null; abilityPage = modifierPage = null; slotPage = target;
            flashKey = "slot/" + target; status = SorceryLocalizationKeys.UI.TranceAssigned;
            return true;
        }
        // Astral clicks are single, explicit selections. Do not reuse the
        // classic double-click auto-purchase gesture: the player chooses
        // purchases using the labeled controls in the regular info panel.
        private void SelectAstralNode(string ability, string modifier, int? slot)
        {
            astralHasSelection = astral?.HasExpandedGroup == true ||
                ability != null || modifier != null || slot.HasValue;
            if (AssignChosenAbility(ability, modifier, slot))
            {
                if (!assigningSlot.HasValue) astral?.Back();
                return;
            }
            if (assigningAbility != null && slot < 0)
            {
                // A locked visual slot is not a legal assignment target.
                // Keep the pending ability assignment active.
                status = SorceryLocalizationKeys.UI.TranceChooseSlot;
                return;
            }
            Select(ability, modifier, slot);
        }

        private void RefreshInformation()
        {
            inventoryRefreshAt = Time.unscaledTime + .5f;
            if (astralActive && !astralHasSelection &&
                assigningAbility == null && !assigningSlot.HasValue) return;
            resources.Inspect(owner, displayedAbility, displayedModifier, out _,
                out var owned, out _);
            var stats = assigningAbility == null && !assigningSlot.HasValue &&
                !displayedSlot.HasValue
                ? statsProvider?.Get(owner, displayedAbility, displayedModifier) ??
                    AbilityStats.Empty
                : AbilityStats.Empty;
            if (configurationChanged || owned != displayedOwned ||
                !stats.SameAs(displayedStats))
                ShowInfo(displayedAbility, displayedModifier, displayedSlot);
        }

        private void Select(string ability, string modifier, int? slot)
        {
            status = null;
            if (slot > 0 && assigningAbility != null)
            {
                if (progression.AssignSlot(owner, slot.Value, assigningAbility))
                { flashKey = "slot/" + slot.Value; status = SorceryLocalizationKeys.UI.TranceAssigned; assigningAbility = null; }
                else status = SorceryLocalizationKeys.UI.ProgressionUnavailable;
            }
            else if (slot == null || slot < 0) assigningAbility = null;
            abilityPage = ability; modifierPage = modifier; slotPage = slot;
        }
        private void ReturnToMark()
        {
            abilityPage = modifierPage = assigningAbility = null;
            slotPage = assigningSlot = null;
            status = flashKey = null;
        }
        private void Preview(string ability, string modifier, int? slot, bool hover)
        {
            if (!IsOpen || rebuilding || assigningAbility != null || assigningSlot.HasValue) return;
            if (hover) ShowInfo(ability, modifier, slot);
            else ShowInfo(abilityPage, modifierPage, slotPage);
        }
        private void ShowInfo(string abilityId, string modifierId, int? slotId)
        {
            if (info == null || !owner) return;
            var data = persistence.Snapshot(owner);
            if (data == null) return;
            if (astralActive && !astralHasSelection &&
                assigningAbility == null && !assigningSlot.HasValue)
            {
                // On entry the world contains just the root runes. Keep the
                // written surface equally uncluttered until a rune is chosen.
                displayedAbility = displayedModifier = null;
                displayedSlot = null;
                displayedStats = AbilityStats.Empty;
                configurationChanged = false;
                displayedOwned = -1;
                info.SetFragments(data.fragments);
                info.Begin("astral/idle", null);
                info.End();
                return;
            }
            slotId = TranceSlotPages.Resolve(data, slotId);
            info.SetFragments(data.fragments);
            displayedAbility = abilityId; displayedModifier = modifierId; displayedSlot = slotId;
            displayedStats = assigningAbility == null && !assigningSlot.HasValue && !slotId.HasValue
                ? statsProvider?.Get(owner, abilityId, modifierId) ?? AbilityStats.Empty : AbilityStats.Empty;
            configurationChanged = false;
            resources.Inspect(owner, abilityId, modifierId, out _, out displayedOwned, out _);
            var overview = abilityId == null && !slotId.HasValue;
            info.Begin(abilityId + "/" + modifierId + "/" + slotId + "/" +
                assigningSlot + "/" + assigningAbility,
                overview && assigningAbility == null && !assigningSlot.HasValue ? null : status);
            if (assigningSlot.HasValue)
            {
                info.Illustration(assets.BaseRune, TranceWidgets.Bronze);
                info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.TranceSlotTitle, assigningSlot.Value), 27);
                info.Label(SorceryLocalizationKeys.UI.TranceChooseAbility, 21);
                info.Action(SorceryLocalizationKeys.UI.TranceCancel, () => assigningSlot = null);
            }
            else if (assigningAbility != null)
            {
                info.Illustration(assets.Rune(assigningAbility), registry.TryGet(assigningAbility, out var a) ? assets.Color(a.Definition) : Color.white);
                info.Label(SorceryLocalizationKeys.UI.TranceChooseSlot, 27); info.Label(SorceryLocalizationKeys.UI.TranceAssignHint, 20);
                info.Action(SorceryLocalizationKeys.UI.TranceCancel, () => assigningAbility = null);
            }
            else if (slotId.HasValue) RenderSlot(data, slotId.Value);
            else if (abilityId != null && registry.TryGet(abilityId, out var ability))
            {
                var definition = ability.Definition;
                AbilityParameterDefinition parameter = null;
                foreach (var p in definition.Parameters) if (p.Id == modifierId) parameter = p;
                var learnedAbility = SorceryProgression.FindAbility(data, abilityId) != null;
                var learned = parameter == null ? learnedAbility : SorceryProgression.ModifierLearned(data, abilityId, modifierId);
                var active = parameter == null ? data.slots.Exists(s => s.abilityId == abilityId) : learnedAbility && SorceryProgression.Parameter(data, abilityId, modifierId);
                info.Illustration(parameter == null ? assets.Rune(abilityId) : assets.Modifier(abilityId, modifierId), assets.Color(definition));
                info.Label(parameter?.NameToken ?? definition.NameToken, 30);
                if (parameter != null) info.Label(definition.NameToken, 18, assets.Color(definition));
                info.Label(learned ? SorceryLocalizationKeys.UI.AbilityLearned : SorceryLocalizationKeys.UI.AbilityUnlearned, 20);
                if (learned) info.Label(active ? (parameter == null ? SorceryLocalizationKeys.UI.TranceInSlot : SorceryLocalizationKeys.UI.TranceEnabled) : SorceryLocalizationKeys.UI.TranceInactive, 19, active ? assets.Color(definition) : (Color?)null);
                if (parameter != null && !learnedAbility) info.Label(SorceryLocalizationKeys.UI.TranceRequiresAbility, 19, new Color(0.77f, 0.53f, 0.4f));
                info.Separator();
                info.Label(parameter?.DescriptionToken ?? definition.DescriptionToken, 21);
                info.Statistics(displayedStats);
                RenderLevels(data, abilityId, modifierId, learned);
                info.Separator();
                if (!learned)
                {
                    var hasRule = resources.Inspect(owner, abilityId, modifierId, out var required, out var owned, out var prerequisites);
                    displayedOwned = owned;
                    info.Label(SorceryLocalizationKeys.UI.TranceUnlockCost, 19);
                    if (hasRule)
                    {
                        info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.TranceResourceCount, Localize(resources.ItemName(abilityId, modifierId)), owned, required), 21,
                            owned >= required ? new Color(0.56f, 0.73f, 0.6f) : new Color(0.84f, 0.54f, 0.4f));
                        var canLearn = prerequisites && owned >= required;
                        info.Label(canLearn ? SorceryLocalizationKeys.UI.TranceRequirementsMet : SorceryLocalizationKeys.UI.TranceRequirementsMissing, 18);
                        if (!CanManageProgression) info.Action(SorceryLocalizationKeys.UI.TranceLearn, () =>
                        {
                            Purchase(abilityId, modifierId);
                        }, canLearn);
                    }
                    else info.Label(SorceryLocalizationKeys.UI.TranceNoUnlock, 19);
                }
                else if (parameter != null && learnedAbility)
                    info.Action(active ? SorceryLocalizationKeys.UI.TranceDisable : SorceryLocalizationKeys.UI.TranceEnable, () =>
                        ToggleModifier(abilityId, modifierId));
                else if (parameter == null && learnedAbility && astralActive)
                    info.Action(SorceryLocalizationKeys.UI.TranceAssign,
                        () => BeginAbilityAssignment(abilityId), data.slots.Count > 0);
                if (parameter == null && definition.Parameters.Count > 0)
                {
                    info.Separator(); info.Label(SorceryLocalizationKeys.UI.TranceModifiers, 18);
                    foreach (var p in definition.Parameters)
                    {
                        var state = !SorceryProgression.ModifierLearned(data, abilityId, p.Id) ? SorceryLocalizationKeys.UI.AbilityUnlearned
                            : SorceryProgression.Parameter(data, abilityId, p.Id) ? SorceryLocalizationKeys.UI.TranceEnabled : SorceryLocalizationKeys.UI.TranceInactive;
                        info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ParameterState, Localize(p.NameToken), Localize(state)), 18);
                    }
                }
                if (CanManageProgression)
                {
                    info.Separator(); info.Label(SorceryLocalizationKeys.UI.ProgressionDebugMode, 17);
                    info.DetailAction(learned ? (parameter == null ? SorceryLocalizationKeys.UI.ProgressionRevokeAbility : SorceryLocalizationKeys.UI.ProgressionRevokeModifier)
                        : (parameter == null ? SorceryLocalizationKeys.UI.ProgressionGrantAbility : SorceryLocalizationKeys.UI.ProgressionGrantModifier), () =>
                        DebugOperation(parameter == null ? (learned ? DebugProgressionOperation.RevokeAbility : DebugProgressionOperation.UnlockAbility)
                        : (learned ? DebugProgressionOperation.RevokeModifier : DebugProgressionOperation.UnlockModifier), abilityId, modifierId ?? ""), parameter == null || learnedAbility || learned);
                }
            }
            if (assigningAbility == null && !assigningSlot.HasValue && overview) RenderMark(data);
            info.End();
        }
        private void RenderSlot(PlayerSorceryData data, int slotId)
        {
            if (slotId < 0) { RenderLockedSlot(data, -slotId); return; }
            var slot = data.slots.Find(s => s.id == slotId);
            if (slot == null) return;
            var filled = registry.TryGet(slot.abilityId, out var assigned);
            info.Illustration(filled ? assets.Rune(slot.abilityId) : assets.BaseRune,
                filled ? assets.Color(assigned.Definition) : TranceWidgets.Bronze);
            if (!filled) info.Label(SorceryLocalizationKeys.UI.CommonEmpty, 29);
            else
            {
                info.Label(assigned.Definition.NameToken, 29, assets.Color(assigned.Definition));
                foreach (var modifier in assigned.Definition.Parameters)
                    if (SorceryProgression.Parameter(data, slot.abilityId, modifier.Id)) info.Label(modifier.NameToken, 21);
            }
            if (slot.abilityId != null)
                info.Action(SorceryLocalizationKeys.UI.TranceClearSlot, () =>
                {
                    var success = progression.AssignSlot(owner, slot.id, null);
                    abilityPage = modifierPage = null; slotPage = slot.id;
                    status = success ? SorceryLocalizationKeys.UI.TranceRemoved : SorceryLocalizationKeys.UI.ProgressionUnavailable;
                });
            else
                info.Action(SorceryLocalizationKeys.UI.TranceAssign, () =>
                {
                    assigningAbility = null; assigningSlot = slot.id;
                    abilityPage = modifierPage = null; slotPage = slot.id; status = null;
                    if (astralActive) astral?.Back();
                });
        }
        private void RenderLockedSlot(PlayerSorceryData data, int number)
        {
            var cost = DreamProgressionEconomy.SlotCost(number - 1);
            info.Illustration(assets.BaseRune, TranceWidgets.Bronze);
            info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.TranceSlotTitle, number), 27);
            info.Label(SorceryLocalizationKeys.UI.ProgressionLocked, 21);
            info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ProgressionBuySlot, number, cost), 21);
            var expectedCount = number - 1;
            if (data.slots.Count != expectedCount) info.Label(SorceryLocalizationKeys.UI.TrancePreviousSlot, 19);
            info.Action(SorceryLocalizationKeys.UI.TranceBuySlot, () =>
            {
                if (!upgrades.BuySlot(owner, expectedCount)) { status = SorceryLocalizationKeys.UI.ProgressionUnavailable; return; }
                var updated = persistence.Snapshot(owner);
                slotPage = updated.slots[expectedCount].id;
                abilityPage = modifierPage = null; status = null;
                flashKey = "slot/" + slotPage.Value;
            }, cost > 0 && data.FirstAwakeningCompleted && data.slots.Count == expectedCount && data.fragments >= cost
                && data.slotFragmentsSpent <= long.MaxValue - cost);
        }
        private void RenderMark(PlayerSorceryData data)
        {
            var tier = SorceryProgression.MarkLevel(data);
            info.Illustration(assets.BaseRune, TranceWidgets.Bronze);
            info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.MarkHeading, tier), 26);
            var awakened = awakening.IsAwakened(owner);
            info.Label(awakened ? SorceryLocalizationKeys.UI.MarkAwakened : SorceryLocalizationKeys.UI.MarkDormant, 20);
            if (awakened)
            {
                var maximum = SorceryProgression.MaxConcentration(data);
                var regen = SorceryProgression.BaseConcentrationRegen(data);
                info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ConcentrationMaximum, maximum), 20);
                info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ConcentrationRegen, regen), 20);
                info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ConcentrationRested, 2 * regen), 19);
                info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ConcentrationResting, 3 * regen), 19);
                var pool = Concentration.ConcentrationService.Current?.Get(owner);
                if (pool != null) info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ConcentrationAvailable, pool.AvailableMaximum, pool.Reserved), 19);
                RenderMarkUpgrade(data, UpgradeKind.Capacity, maximum, maximum + 1, SorceryLocalizationKeys.UI.ProgressionCapacity);
                RenderMarkUpgrade(data, UpgradeKind.Regeneration, regen, regen + 0.05f, SorceryLocalizationKeys.UI.ProgressionRegen);
            }
            info.VisibilityToggle(SorceryLocalizationKeys.UI.MarkVisible, data.MarkVisible ?? true,
                visible => awakening.SetMarkVisible(owner, visible), awakened);
            RenderDebugSlots(data);
        }
        private void RenderMarkUpgrade(PlayerSorceryData data, UpgradeKind kind, float current, float next, string token)
        {
            var quote = upgrades.Quote(data, kind);
            info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ProgressionPreview, current, next), 19);
            info.Action(SorceryLocalization.Format(token, quote.Cost), () =>
                upgrades.Purchase(owner, kind, null, null, quote.Level), quote.CanPurchase);
            if (quote.AtLimit) info.Label(SorceryLocalizationKeys.UI.ProgressionLimit, 17);
        }
        private void RenderLevels(PlayerSorceryData data, string ability, string modifier, bool learned)
        {
            var state = SorceryProgression.FindAbility(data, ability);
            var mod = modifier == null ? null : data.learnedModifiers.Find(m => m.abilityId == ability && m.id == modifier);
            var level = modifier == null ? state?.level ?? 0 : mod?.level ?? 0;
            var power = learned ? AbilityBalanceRuntime.Power(owner, ability, modifier) : 0;
            info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ProgressionLevels, level, power), 20);
            if (!learned) return;
            var quote = upgrades.Quote(data, modifier == null ? UpgradeKind.Ability : UpgradeKind.Modifier, ability, modifier);
            info.Action(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ProgressionBuy, quote.Cost), () =>
                upgrades.Purchase(owner, modifier == null ? UpgradeKind.Ability : UpgradeKind.Modifier, ability, modifier, quote.Level), quote.CanPurchase);
            info.Action(SorceryLocalizationKeys.UI.ProgressionPowerUp, () => upgrades.SelectPower(owner, ability, modifier, power + 1), power < level);
            info.Action(SorceryLocalizationKeys.UI.ProgressionPowerDown, () => upgrades.SelectPower(owner, ability, modifier, power - 1), power > 0);
            if (!quote.AtLimit)
            {
                info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ProgressionNext, level + 1), 19);
                info.Statistics(statsProvider.Get(owner, ability, modifier, level + 1));
            }
            else info.Label(SorceryLocalizationKeys.UI.ProgressionLimit, 18);
        }
        private void RenderDebugSlots(PlayerSorceryData data)
        {
            if (!CanManageProgression) return;
            info.Separator(); info.Label(SorceryLocalizationKeys.UI.ProgressionDebugMode, 17);
            info.DetailAction(SorceryLocalizationKeys.UI.ProgressionAddSlot, () => DebugOperation(DebugProgressionOperation.AddSlot), data.slots.Count < SorceryProgression.MaximumSlots);
            info.DetailAction(SorceryLocalizationKeys.UI.ProgressionRemoveSlot, () => DebugOperation(DebugProgressionOperation.RemoveSlot), data.slots.Count > 0);
        }
        private void Purchase(string abilityId, string modifierId)
        {
            if (!resources.Inspect(owner, abilityId, modifierId, out var required, out var owned, out var prerequisites))
            { status = SorceryLocalizationKeys.UI.TranceNoUnlock; return; }
            if (!prerequisites) { status = SorceryLocalizationKeys.UI.TranceRequirementsMissing; return; }
            if (owned < required) { status = SorceryLocalizationKeys.Messages.ProgressionResourcesMissing; return; }
            var success = resources.Purchase(owner, abilityId, modifierId);
            status = success ? SorceryLocalizationKeys.UI.TranceLearnSuccess : SorceryLocalizationKeys.UI.ProgressionUnavailable;
            if (success) flashKey = abilityId + (modifierId == null ? "" : "/" + modifierId);
        }
        private void DebugOperation(DebugProgressionOperation operation, string abilityId = "", string modifierId = "")
        {
            status = SorceryLocalizationKeys.UI.TrancePending;
            if (!progression.RequestDebug(owner, operation, abilityId, modifierId)) status = SorceryLocalizationKeys.UI.ProgressionOperationUnavailable;
        }
        internal static string Localize(string token) => SorceryLocalization.Translate(token);
        private void Invoke(Action action) => Invoke(action, true);
        private void InvokeNode(Action action) => Invoke(action, false);
        private void Invoke(Action action, bool resetClicks)
        {
            if (!IsOpen || lastActionFrame == Time.frameCount) return;
            if (!CanRemainOpen(owner)) { Close(); return; }
            if (resetClicks) nodeClicks.Reset();
            lastActionFrame = Time.frameCount;
            try { action(); if (IsOpen) Render(); }
            catch (Exception exception) { logger.LogError("Sorcery UI action failed: " + exception); Close(); }
        }
        private void Update()
        {
            if (!IsOpen) return;
            // Furniture attaches the Player too; sitting is the relevant state, not IsAttached.
            // This check runs only while the existing menu is open.
            if (!overlay || !CanRemainOpen(owner)
                || UnityInput.Current.GetKeyDown(KeyCode.Escape)) Close();
            else
            {
                if (overlay.GetComponent<RectTransform>().rect.size != previousSize) Fit();
                if (localizationChanged || lastDebugPermission != CanManageProgression) Render();
                else if (astralActive && astral != null)
                {
                    // UI actions use the same server-validated services. The 2D
                    // constellation remains independent from the text panel.
                    astral.Tick();
                    if (playerFocus)
                        info?.SetDockedReveal(Mathf.SmoothStep(0f, 1f,
                            Mathf.Clamp01((playerFocus.Elapsed - TrancePlayerFocus.DiveSeconds) / .26f)));
                    if (Application.isFocused && UnityEngine.Input.GetMouseButtonDown(1))
                    {
                        if (astral.Back())
                        {
                            astralHasSelection = false;
                            InvokeNode(ReturnToMark);
                        }
                    }
                    else if (Application.isFocused && UnityEngine.Input.GetMouseButtonDown(0)
                        && !info.ContainsAstralPointer(UnityEngine.Input.mousePosition)
                        && astral.TryClick(out var ability, out var modifier, out var slot))
                        InvokeNode(() => SelectAstralNode(ability, modifier, slot));
                    if (Time.unscaledTime >= inventoryRefreshAt &&
                        !UnityInput.Current.GetMouseButton(0)) RefreshInformation();
                }
                // Leave pressed controls and scrollbar drags alive until the gesture ends.
                else if (Time.unscaledTime >= inventoryRefreshAt && !UnityInput.Current.GetMouseButton(0))
                {
                    RefreshInformation();
                }
            }
        }
        internal void Close() => Close(false);
        private void Close(bool immediate)
        {
            nodeClicks.Reset();
            astral?.ReleaseCursor();
            astral?.Dispose();
            var wasOpen = blocked;
            // Keep the actual third-person-to-eyes transition, played backward
            // on ordinary exits. This preview owns the fading overlay until
            // it reaches the unmodified GameCamera viewpoint.
            bool reverseDive = !immediate && wasOpen && astralActive && overlay &&
                TranceExitDive.Begin(overlay, owner, playerFocus, logger);
            playerFocus?.StopDive();
            if (immediate) DestroyFadingOverlay();
            if (overlay)
            {
                if (!immediate && wasOpen)
                {
                    // Menu and input close now; only non-interactive presentation remains.
                    if (panel) { panel.GetComponent<CanvasGroup>().blocksRaycasts = false; panel.GetComponent<TranceAnimation>().Close(); }
                    overlay.GetComponent<Image>().raycastTarget = false;
                    if (!reverseDive)
                    {
                        // Classic Trance and a failed reverse preview keep
                        // the original safe, non-interactive fade behavior.
                        if (mist) mist.FadeOut(overlay);
                        else
                        {
                            var fade = overlay.AddComponent<TranceAnimation>();
                            fade.Initialize(overlay.AddComponent<CanvasGroup>()); fade.Close();
                        }
                    }
                    fadingOverlay = overlay;
                }
                else { overlay.SetActive(false); Destroy(overlay); }
            }
            overlay = null;
            mist = null;
            panel = null;
            circle = null; info = null; astral = null; playerFocus = null;
            astralActive = false; astralHasSelection = false;
            modifierPage = assigningAbility = null; slotPage = assigningSlot = null;
            owner = null;
            abilityPage = null;

            if (blocked)
            {
                blocked = false;
                inputBlocked = false;
                lastCloseFrame = Time.frameCount;
                GUIManager.BlockInput(false);
            }
            if (wasOpen) TranceEnded?.Invoke();
        }
        private void DestroyFadingOverlay()
        {
            if (fadingOverlay) { fadingOverlay.SetActive(false); Destroy(fadingOverlay); }
            fadingOverlay = null;
        }
        private void OnDisable() => Close(true);
        private void OnDestroy()
        {
            if (persistence != null) persistence.Changed -= OnProgressionChanged;
            if (progression != null) progression.DebugCompleted -= OnDebugCompleted;
            GUIManager.OnCustomGUIAvailable -= OnSceneGUIAvailable;
            LocalizationManager.OnLocalizationAdded -= OnLocalizationAdded;
            Close(true);
            assets?.Dispose();
        }
    }
}
