using System;
using BepInEx;
using BepInEx.Logging;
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
        private ModConfig inputConfig;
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
        private string modifierPage, assigningAbility;
        // Negative page values identify locked visual positions, never persisted slot IDs.
        private int? slotPage, assigningSlot;
        private TranceAssetRegistry assets;
        private TranceInfoPanelView info;
        private TranceAstral2DView astral;
        private TrancePlayerFocus playerFocus;
        private bool astralHasSelection;
        private Vector2 previousSize;
        private float inventoryRefreshAt;
        private long displayedKnowledge = -1;
        private string displayedAbility, displayedModifier;
        private int? displayedSlot;
        private int lastActionFrame = -1;
        private string status;
        private bool localizationChanged, configurationChanged;
        private bool? rebindingUse;
        private int bindingStartedFrame;
        private string bindingNotice;
        private AbilityStatsProvider statsProvider;
        private AbilityStats displayedStats = AbilityStats.Empty;
        internal bool IsOpen => blocked;
        // Closing before SorceryInput.Update must not reuse the same key-down event.
        internal static bool GameplayBlocked => inputBlocked || lastCloseFrame == Time.frameCount;
        internal event Action<Player> TranceStarted;
        internal event Action TranceEnded;
        internal event Action RuneClicked;
        internal void Initialize(SorceryPersistence persistence, AbilityRegistry registry,
            SorceryAwakeningService awakening, TranceAccessService access, ProgressionService progression, ManualLogSource logger, Effects.SorceryEffectRegistry effects, AbilityStatsProvider statsProvider, LevelProgressionService upgrades, ModConfig inputConfig)
        {
            this.statsProvider = statsProvider;
            this.inputConfig = inputConfig;
            this.persistence = persistence;
            this.registry = registry;
            this.awakening = awakening;
            this.access = access;
            this.progression = progression;
            this.upgrades = upgrades;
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
            var rect = overlay.GetComponent<RectTransform>();
            rect.SetParent(GUIManager.CustomGUIFront.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var background = overlay.GetComponent<Image>();
            background.raycastTarget = false;
            overlay.AddComponent<TranceAstralBackdrop>().Initialize(background);
            mist = Effects.TranceMistVfx.Create(overlay.transform, logger, true);
            playerFocus = TrancePlayerFocus.Create(overlay.transform, owner, logger);
            if (!playerFocus)
                throw new InvalidOperationException("Trance entrance camera unavailable.");
        }
        private void Render()
        {
            localizationChanged = configurationChanged = false;
            lastDebugPermission = CanManageProgression;
            var data = persistence.Snapshot(owner);
            if (data == null || data.version != PlayerSorceryData.CurrentVersion) { Close(); return; }
            mist?.SetLightningAbilities(data, registry, assets.Color);
            if (assigningAbility != null && (SorceryProgression.FindAbility(data, assigningAbility) == null || data.slots.Count == 0)) assigningAbility = null;
            slotPage = TranceSlotPages.Resolve(data, slotPage);
            if (assigningSlot.HasValue && !TranceSlotFan.CanOpen(registry, data, assigningSlot.Value))
            {
                assigningSlot = null;
                status = null;
                astralHasSelection = slotPage.HasValue || astral?.HasExpandedGroup == true;
            }
            if (!panel)
            {
                panel = TranceWidgets.Rect("AstralTranceScreen", overlay.transform,
                    Vector2.zero, Vector2.zero).gameObject;
                var group = panel.AddComponent<CanvasGroup>();
                astral = new TranceAstral2DView(panel.transform, assets, playerFocus);
                info = new TranceInfoPanelView(panel.transform, assets, Invoke, Close);
                info.AttachFog(mist);
                panel.AddComponent<TranceAnimation>().Initialize(group);
                Fit();
            }
            astral.Sync(registry, data, abilityPage, modifierPage, slotPage, assigningSlot);
            ShowInfo(abilityPage, modifierPage, slotPage);
        }

        private void Fit()
        {
            if (!panel || !overlay) return;
            previousSize = overlay.GetComponent<RectTransform>().rect.size;
            var rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            panel.transform.localScale = Vector3.one;
            astral?.Fit(previousSize);
            info?.Fit(previousSize);
        }

        private void ToggleModifier(string abilityId, string modifierId)
        {
            var data = persistence.Snapshot(owner);
            if (data == null) return;
            var success = progression.SetModifier(owner, abilityId, modifierId,
                !SorceryProgression.Parameter(data, abilityId, modifierId));
            status = success ? null : SorceryLocalizationKeys.UI.ProgressionUnavailable;
        }
        private void BeginAbilityAssignment(string abilityId)
        {
            var data = persistence.Snapshot(owner);
            if (data == null || SorceryProgression.FindAbility(data, abilityId) == null) return;
            if (data.slots.Count == 0) { status = SorceryLocalizationKeys.UI.TranceNoSlots; return; }
            assigningSlot = null; assigningAbility = abilityId; status = null;
            astral?.OpenMarkGroup();
        }
        private bool BeginSlotAssignment(int id)
        {
            var data = persistence.Snapshot(owner);
            if (!TranceSlotFan.CanOpen(registry, data, id, assigningAbility)) return false;
            abilityPage = modifierPage = status = null;
            assigningSlot = slotPage = id;
            astralHasSelection = true;
            astral?.OpenMarkGroup();
            return true;
        }

        private void CancelSlotAssignment()
        {
            if (!assigningSlot.HasValue) return;
            slotPage = assigningSlot;
            assigningSlot = null;
            abilityPage = modifierPage = status = null;
            astralHasSelection = true;
        }

        private void AssignChosenAbility(string ability, string modifier, int? slot)
        {
            if (!assigningSlot.HasValue) return;
            if (slot.HasValue || modifier != null || ability == null)
            {
                status = SorceryLocalizationKeys.UI.TranceChooseAbility;
                return;
            }
            int target = assigningSlot.Value;
            var data = persistence.Snapshot(owner);
            if (TranceSlotFan.Number(data, target) == 0 || !registry.TryGet(ability, out _) ||
                SorceryProgression.FindAbility(data, ability) == null ||
                !progression.AssignSlot(owner, target, ability))
            {
                status = SorceryLocalizationKeys.UI.ProgressionUnavailable;
                return;
            }
            astral?.ConfirmSlot(target);
            assigningSlot = null;
            abilityPage = modifierPage = null;
            slotPage = target;
            astralHasSelection = true;
            status = SorceryLocalizationKeys.UI.TranceAssigned;
        }

        private void SelectAstralNode(string ability, string modifier, int? slot)
        {
            if (assigningSlot.HasValue)
            {
                AssignChosenAbility(ability, modifier, slot);
                return;
            }
            astralHasSelection = astral?.HasExpandedGroup == true ||
                ability != null || modifier != null || slot.HasValue;
            if (assigningAbility != null && slot < 0)
            {
                status = SorceryLocalizationKeys.UI.TranceChooseSlot;
                return;
            }
            // A prepared ability already owns the slot click; never open a competing picker.
            if (assigningAbility == null && slot > 0 && BeginSlotAssignment(slot.Value)) return;
            Select(ability, modifier, slot);
        }

        // A double click confirms ability-first assignment or clears an occupied slot.
        // Opening an empty slot is handled by the first click in SelectAstralNode.
        private void ActivateAstralNode(string ability, string modifier, int? slot)
        {
            if (assigningSlot.HasValue) return;
            var data = persistence.Snapshot(owner);
            if (data == null) return;
            if (slot.HasValue)
            {
                if (slot.Value <= 0) return;
                var target = data.slots.Find(s => s.id == slot.Value);
                if (target == null) return;
                if (assigningAbility != null)
                {
                    var success = progression.AssignSlot(owner, target.id, assigningAbility);
                    if (success)
                    {
                        assigningAbility = null;
                        assigningSlot = null;
                        abilityPage = modifierPage = null;
                        slotPage = target.id;
                        status = SorceryLocalizationKeys.UI.TranceAssigned;
                        astral?.Back();
                    }
                    else status = SorceryLocalizationKeys.UI.ProgressionUnavailable;
                    return;
                }
                if (target.abilityId != null)
                {
                    var success = progression.AssignSlot(owner, target.id, null);
                    abilityPage = modifierPage = null;
                    slotPage = target.id;
                    status = success ? SorceryLocalizationKeys.UI.TranceRemoved :
                        SorceryLocalizationKeys.UI.ProgressionUnavailable;
                }
                return;
            }
            if (modifier != null)
            {
                if (assigningAbility == null && SorceryProgression.FindAbility(data, ability) != null &&
                    SorceryProgression.ModifierLearned(data, ability, modifier))
                    ToggleModifier(ability, modifier);
                return;
            }
            if (ability == null || SorceryProgression.FindAbility(data, ability) == null) return;
            BeginAbilityAssignment(ability);
        }

        private void RefreshInformation()
        {
            inventoryRefreshAt = Time.unscaledTime + .5f;
            if (!astralHasSelection &&
                assigningAbility == null && !assigningSlot.HasValue) return;
            var data = persistence.Snapshot(owner);
            if (data == null) return;
            var stats = assigningAbility == null && !assigningSlot.HasValue &&
                !displayedSlot.HasValue
                ? statsProvider?.Get(owner, displayedAbility, displayedModifier) ??
                    AbilityStats.Empty
                : AbilityStats.Empty;
            if (configurationChanged || data.fragments != displayedKnowledge ||
                !stats.SameAs(displayedStats))
                ShowInfo(displayedAbility, displayedModifier, displayedSlot);
        }

        private void Select(string ability, string modifier, int? slot)
        {
            status = null;
            abilityPage = ability; modifierPage = modifier; slotPage = slot;
        }
        private void ReturnToMark()
        {
            abilityPage = modifierPage = assigningAbility = null;
            slotPage = assigningSlot = null;
            status = null;
        }
        private void ShowInfo(string abilityId, string modifierId, int? slotId)
        {
            if (info == null || !owner) return;
            var data = persistence.Snapshot(owner);
            if (data == null) return;
            if (!astralHasSelection &&
                assigningAbility == null && !assigningSlot.HasValue)
            {
                // On entry the world contains just the root runes. Keep the
                // written surface equally uncluttered until a rune is chosen.
                displayedAbility = displayedModifier = null;
                displayedSlot = null;
                displayedStats = AbilityStats.Empty;
                configurationChanged = false;
                displayedKnowledge = data.fragments;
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
            displayedKnowledge = data.fragments;
            var overview = abilityId == null && !slotId.HasValue;
            info.Begin(abilityId + "/" + modifierId + "/" + slotId + "/" +
                assigningSlot + "/" + assigningAbility,
                overview && assigningAbility == null && !assigningSlot.HasValue ? null : status);
            if (assigningSlot.HasValue)
            {
                info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.TranceSlotTitle,
                    TranceSlotFan.Number(data, assigningSlot.Value)), 27);
                info.Label(SorceryLocalizationKeys.UI.TranceChooseAbility, 21);
                info.Action(SorceryLocalizationKeys.UI.TranceCancel, CancelSlotAssignment);
            }
            else if (assigningAbility != null)
            {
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
                info.Label(parameter?.NameToken ?? definition.NameToken, 30);
                info.Separator();
                string description = parameter?.DescriptionToken ?? definition.DescriptionToken;
                if ((abilityId == AbilityIds.Telekinesis && (parameter?.Id == ModifierIds.Pull || parameter?.Id == ModifierIds.Push || parameter?.Id == ModifierIds.QuickThrow))
                    || (abilityId == AbilityIds.Shift && parameter?.Id == ModifierIds.OffensiveShift))
                    description = SorceryLocalization.Format(description, TranceKeyBinding.Display(inputConfig.UseAbility.Value));
                info.Label(description, 21);
                info.Statistics(displayedStats);
                if (learned && parameter != null && learnedAbility)
                {
                    info.Separator();
                    info.Action(active ? SorceryLocalizationKeys.UI.TranceDisable : SorceryLocalizationKeys.UI.TranceEnable, () =>
                        ToggleModifier(abilityId, modifierId));
                }
                else if (learned && parameter == null && learnedAbility)
                {
                    info.Separator();
                    info.Action(SorceryLocalizationKeys.UI.TranceAssign,
                        () => BeginAbilityAssignment(abilityId), data.slots.Count > 0);
                }
                if (learnedAbility && parameter == null && abilityId == AbilityIds.Clairvoyance)
                {
                    info.Separator();
                    info.Label(SorceryLocalizationKeys.UI.PerceptionHeading, 21);
                    var mask = Effects.ClairvoyanceCategories.Mask(data.perceptionCategories);
                    foreach (var category in Effects.ClairvoyanceCategories.Ordered)
                    {
                        var bit = (int)category;
                        info.PerceptionToggle(Effects.ClairvoyanceCategories.Label(category),
                            Effects.ClairvoyanceCategories.Includes(mask, category), Effects.ClairvoyanceCategories.Tint(category),
                            selected => persistence.Update(owner, saved =>
                            {
                                int previous = Effects.ClairvoyanceCategories.Mask(saved.perceptionCategories);
                                saved.perceptionCategories = selected ? previous | bit : previous & ~bit;
                                return true;
                            }));
                    }
                    info.DetailAction(SorceryLocalizationKeys.UI.PerceptionAll, () => persistence.Update(owner, saved =>
                    { saved.perceptionCategories = Effects.ClairvoyanceCategories.All; return true; }));
                    info.DetailAction(SorceryLocalizationKeys.UI.PerceptionNone, () => persistence.Update(owner, saved =>
                    { saved.perceptionCategories = 0; return true; }));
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
                info.Action(SorceryLocalizationKeys.UI.TranceAssign, () => BeginSlotAssignment(slot.id),
                    TranceSlotFan.CanOpen(registry, data, slot.id, assigningAbility));
        }
        private void RenderLockedSlot(PlayerSorceryData data, int number)
        {
            var cost = SorceryProgressionEconomy.SlotCost(number - 1);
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
            }, cost > 0 && data.FirstAwakeningCompleted && data.slots.Count == expectedCount && data.fragments >= cost
                && data.slotFragmentsSpent <= long.MaxValue - cost);
        }
        private void RenderMark(PlayerSorceryData data)
        {
            var tier = SorceryProgression.MarkLevel(data);
            info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.MarkHeading, tier), 26);
            var awakened = awakening.IsAwakened(owner);
            if (!awakened) info.Label(SorceryLocalizationKeys.UI.MarkDormant, 20);
            if (awakened)
            {
                var maximum = SorceryProgression.MaxConcentration(data);
                var regen = SorceryProgression.BaseConcentrationRegen(data);
                info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ConcentrationMaximum, maximum), 20);
                info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ConcentrationRegen, regen), 20);
                var pool = Concentration.ConcentrationService.Current?.Get(owner);
                if (pool != null) info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ConcentrationAvailable, pool.AvailableMaximum, pool.Reserved), 19);
                RenderMarkUpgrade(data, UpgradeKind.Capacity, maximum, maximum + 1, SorceryLocalizationKeys.UI.ProgressionCapacity);
                RenderMarkUpgrade(data, UpgradeKind.Regeneration, regen, regen + 0.05f, SorceryLocalizationKeys.UI.ProgressionRegen);
            }
            info.VisibilityToggle(SorceryLocalizationKeys.UI.MarkVisible, data.MarkVisible ?? true,
                visible => awakening.SetMarkVisible(owner, visible), awakened);
            var detector = Anomalies.AnomalyDetector.Mode(data.anomalyDetectorMode);
            info.Action(Anomalies.AnomalyDetector.Label(detector), () => persistence.Update(owner,
                saved => { saved.anomalyDetectorMode = (int)Anomalies.AnomalyDetector.Next(Anomalies.AnomalyDetector.Mode(saved.anomalyDetectorMode)); return true; }), awakened);
            info.Separator();
            info.KeyboardBinding(SorceryLocalizationKeys.UI.MarkUseBinding,
                rebindingUse == true ? SorceryLocalizationKeys.UI.MarkBindingListening : TranceKeyBinding.Display(inputConfig.UseAbility.Value),
                () => BeginKeyBinding(true));
            info.KeyboardBinding(SorceryLocalizationKeys.UI.MarkSwitchBinding,
                rebindingUse == false ? SorceryLocalizationKeys.UI.MarkBindingListening : TranceKeyBinding.Display(inputConfig.SwitchAbility.Value),
                () => BeginKeyBinding(false));
            if (rebindingUse.HasValue)
                info.Label(bindingNotice ?? SorceryLocalizationKeys.UI.MarkBindingHint, 17);
            RenderDebugSlots(data);
        }
        private void BeginKeyBinding(bool use)
        {
            rebindingUse = use;
            bindingStartedFrame = Time.frameCount;
            bindingNotice = null;
        }
        private void CancelKeyBinding()
        {
            rebindingUse = null;
            bindingNotice = null;
        }
        private void UpdateKeyBinding()
        {
            if (!Application.isFocused || UnityInput.Current.GetKeyDown(KeyCode.Escape)
                || UnityEngine.Input.GetMouseButtonDown(1)
                || (UnityEngine.Input.GetMouseButtonDown(0) && !info.ContainsPointer(UnityEngine.Input.mousePosition)))
            {
                CancelKeyBinding();
                Render();
                return;
            }
            if (bindingStartedFrame == Time.frameCount) return;
            if (!TranceKeyBinding.TryCapture(Input.SorceryInput.KeyDown,
                Input.SorceryInput.KeyHeld, out var shortcut)) return;
            var entry = rebindingUse.Value ? inputConfig.UseAbility : inputConfig.SwitchAbility;
            var other = rebindingUse.Value ? inputConfig.SwitchAbility : inputConfig.UseAbility;
            lastActionFrame = Time.frameCount;
            if (TranceKeyBinding.Conflicts(shortcut, other.Value))
            {
                bindingNotice = SorceryLocalizationKeys.UI.MarkBindingConflict;
                Render();
                return;
            }
            // Reuse the same client-local BepInEx setting as the gameplay input route.
            // ConfigEntry.Value persists via the normal config save and takes effect immediately.
            var previous = entry.Value;
            try { entry.Value = shortcut; }
            catch (Exception exception)
            {
                // BepInEx may have updated the in-memory value before a disk write failed.
                try { entry.Value = previous; }
                catch (Exception restoreError) { logger.LogError("Cannot restore shortcut: " + restoreError); }
                logger.LogError("Cannot save shortcut: " + exception);
                bindingNotice = SorceryLocalizationKeys.UI.MarkBindingSaveFailed;
                Render();
                return;
            }
            CancelKeyBinding();
            Render();
        }
        private void RenderMarkUpgrade(PlayerSorceryData data, UpgradeKind kind, float current, float next, string token)
        {
            var quote = upgrades.Quote(data, kind);
            info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.ProgressionPreview, current, next), 19);
            info.Action(SorceryLocalization.Format(token, quote.Cost), () =>
                upgrades.Purchase(owner, kind, null, null, quote.Level), quote.CanPurchase);
            if (quote.AtLimit) info.Label(SorceryLocalizationKeys.UI.ProgressionLimit, 17);
        }
        private void RenderDebugSlots(PlayerSorceryData data)
        {
            if (!CanManageProgression) return;
            info.Separator(); info.Label(SorceryLocalizationKeys.UI.ProgressionDebugMode, 17);
            info.DetailAction(SorceryLocalizationKeys.UI.ProgressionAddSlot, () => DebugOperation(DebugProgressionOperation.AddSlot), data.slots.Count < SorceryProgression.MaximumSlots);
            info.DetailAction(SorceryLocalizationKeys.UI.ProgressionRemoveSlot, () => DebugOperation(DebugProgressionOperation.RemoveSlot), data.slots.Count > 0);
        }
        private void DebugOperation(DebugProgressionOperation operation, string abilityId = "", string modifierId = "")
        {
            status = SorceryLocalizationKeys.UI.TrancePending;
            if (!progression.RequestDebug(owner, operation, abilityId, modifierId)) status = SorceryLocalizationKeys.UI.ProgressionOperationUnavailable;
        }
        internal static string Localize(string token) => SorceryLocalization.Translate(token);
        private void Invoke(Action action)
        {
            if (!IsOpen || lastActionFrame == Time.frameCount) return;
            if (!CanRemainOpen(owner)) { Close(); return; }
            lastActionFrame = Time.frameCount;
            try
            {
                // Clicking any control while listening cancels the capture without
                // accidentally purchasing, assigning or toggling progression.
                if (rebindingUse.HasValue) CancelKeyBinding();
                else action();
                if (IsOpen) Render();
            }
            catch (Exception exception) { logger.LogError("Sorcery UI action failed: " + exception); Close(); }
        }
        private void Update()
        {
            if (!IsOpen) return;
            // Furniture attaches the Player too; sitting is the relevant state, not IsAttached.
            // This check runs only while the existing menu is open.
            if (!overlay || !CanRemainOpen(owner)) Close();
            else if (!rebindingUse.HasValue && UnityInput.Current.GetKeyDown(KeyCode.Escape)) Close();
            else
            {
                if (overlay.GetComponent<RectTransform>().rect.size != previousSize) Fit();
                if (localizationChanged || lastDebugPermission != CanManageProgression) Render();
                else if (astral != null)
                {
                    // UI actions use the same server-validated services. The 2D
                    // constellation remains independent from the text panel.
                    astral.Tick();
                    if (playerFocus)
                        info?.SetDockedReveal(Mathf.SmoothStep(0f, 1f,
                            Mathf.Clamp01((playerFocus.Elapsed - TrancePlayerFocus.DiveSeconds) / .26f)));
                    if (rebindingUse.HasValue)
                    {
                        UpdateKeyBinding();
                        return;
                    }
                    if (Application.isFocused && UnityEngine.Input.GetMouseButtonDown(1))
                    {
                        if (assigningSlot.HasValue) Invoke(CancelSlotAssignment);
                        else if (astral.Back())
                        {
                            astralHasSelection = false;
                            Invoke(ReturnToMark);
                        }
                    }
                    else if (Application.isFocused && UnityEngine.Input.GetMouseButtonDown(0)
                        && !info.ContainsPointer(UnityEngine.Input.mousePosition)
                        && astral.TryClick(out var ability, out var modifier, out var slot, out var doubleClick, out var clickedRune))
                        Invoke(() =>
                        {
                            if (clickedRune) RuneClicked?.Invoke();
                            if (doubleClick) ActivateAstralNode(ability, modifier, slot);
                            else SelectAstralNode(ability, modifier, slot);
                        });
                    if (Time.unscaledTime >= inventoryRefreshAt &&
                        !UnityInput.Current.GetMouseButton(0)) RefreshInformation();
                }
            }
        }
        internal void Close() => Close(false);
        private void Close(bool immediate)
        {
            CancelKeyBinding();
            mist?.StopLightning();
            astral?.ReleaseCursor();
            astral?.Dispose();
            var wasOpen = blocked;
            // Keep the actual third-person-to-eyes transition, played backward
            // on ordinary exits. This preview owns the fading overlay until
            // it reaches the unmodified GameCamera viewpoint.
            bool reverseDive = !immediate && wasOpen && overlay &&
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
                        // A camera failure falls back to a noninteractive fade.
                        if (mist) mist.FadeOut(overlay);
                        else
                        {
                            var fade = overlay.AddComponent<TranceAnimation>();
                            fade.Initialize(overlay.GetComponent<CanvasGroup>() ?? overlay.AddComponent<CanvasGroup>()); fade.Close();
                        }
                    }
                    fadingOverlay = overlay;
                }
                else { overlay.SetActive(false); Destroy(overlay); }
            }
            overlay = null;
            mist = null;
            panel = null;
            info = null; astral = null; playerFocus = null;
            astralHasSelection = false;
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
