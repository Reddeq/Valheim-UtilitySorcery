using System;
using BepInEx;
using BepInEx.Logging;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Items;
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
        private SorceryMarkService marks;
        private TranceAccessService access;
        private ProgressionService progression;
        private ResourceProgressionService resources;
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
        private bool confirmingMark;
        private int confirmingMarkTier;
        private string modifierPage, assigningAbility, flashKey;
        private int? slotPage;
        private TranceAssetRegistry assets;
        private TranceRuneCircleView circle;
        private TranceInfoPanelView info;
        private Vector2 previousSize;
        private float inventoryRefreshAt;
        private int displayedOwned = -1;
        private string displayedAbility, displayedModifier;
        private int? displayedSlot;
        private bool rebuilding;
        private int lastActionFrame = -1;
        private string status;
        private bool localizationChanged;
        internal bool IsOpen => blocked;
        // Closing before SorceryInput.Update must not reuse the same key-down event.
        internal static bool GameplayBlocked => inputBlocked || lastCloseFrame == Time.frameCount;
        internal event Action<Player> TranceStarted;
        internal event Action TranceEnded;
        internal void Initialize(SorceryPersistence persistence, AbilityRegistry registry,
            SorceryMarkService marks, TranceAccessService access, ProgressionService progression, ResourceProgressionService resources, ManualLogSource logger, Effects.SorceryEffectRegistry effects)
        {
            this.persistence = persistence;
            this.registry = registry;
            this.marks = marks;
            this.access = access;
            this.progression = progression;
            this.resources = resources;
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
        internal void RefreshConfiguration() => localizationChanged = true;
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
                confirmingMark = false;
                status = null;
                CreateOverlay();
                Render();
                GUIManager.BlockInput(true);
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
            overlay.AddComponent<TranceBackgroundClick>().Initialize(() => Invoke(ReturnToMark));
            var rect = overlay.GetComponent<RectTransform>();
            rect.SetParent(GUIManager.CustomGUIFront.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            overlay.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);
            // Render creates the menu afterwards, keeping its controls above the local mist.
            mist = Effects.TranceMistVfx.Create(overlay.transform, logger);
        }
        private void Render()
        {
            localizationChanged = false;
            lastDebugPermission = CanManageProgression;
            var data = persistence.Snapshot(owner);
            if (data == null || data.version != 3) { Close(); return; }
            if (confirmingMark && confirmingMarkTier != data.highestUnlockedMarkTier) { confirmingMark = false; status = null; }
            if (assigningAbility != null && (SorceryProgression.FindAbility(data, assigningAbility) == null || data.slots.Count == 0)) assigningAbility = null;
            if (slotPage.HasValue && !data.slots.Exists(s => s.id == slotPage)) slotPage = null;
            if (!panel)
            {
                panel = TranceWidgets.Rect("TranceScreen", overlay.transform, Vector2.zero,
                    new Vector2(TranceLayout.Width, TranceLayout.Height)).gameObject;
                var group = panel.AddComponent<CanvasGroup>();
                circle = new TranceRuneCircleView(panel.transform, assets);
                info = new TranceInfoPanelView(panel.transform, assets, Invoke, Close);
                panel.AddComponent<TranceAnimation>().Initialize(group);
                Fit();
            }
            rebuilding = true;
            try
            {
                circle.Render(registry, data, abilityPage, modifierPage, slotPage, assigningAbility != null,
                    Select, Preview, Invoke, flashKey);
                flashKey = null;
                ShowInfo(abilityPage, modifierPage, slotPage);
            }
            finally { rebuilding = false; }
        }
        private void Fit()
        {
            if (!panel || !overlay) return;
            previousSize = overlay.GetComponent<RectTransform>().rect.size;
            panel.transform.localScale = Vector3.one * (float)TranceLayout.Scale(previousSize.x, previousSize.y);
        }
        private void Select(string ability, string modifier, int? slot)
        {
            if (slot.HasValue && assigningAbility != null)
            {
                if (progression.AssignSlot(owner, slot.Value, assigningAbility))
                { flashKey = "slot/" + slot.Value; status = SorceryLocalizationKeys.UI.TranceAssigned; assigningAbility = null; }
                else status = SorceryLocalizationKeys.UI.ProgressionUnavailable;
            }
            else if (slot == null) assigningAbility = null;
            abilityPage = ability; modifierPage = modifier; slotPage = slot; confirmingMark = false;
        }
        private void ReturnToMark()
        {
            abilityPage = modifierPage = assigningAbility = null;
            slotPage = null; confirmingMark = false; confirmingMarkTier = 0;
            status = flashKey = null;
        }
        private void Preview(string ability, string modifier, int? slot, bool hover)
        {
            if (!IsOpen || rebuilding || assigningAbility != null) return;
            if (hover) ShowInfo(ability, modifier, slot);
            else ShowInfo(abilityPage, modifierPage, slotPage);
        }
        private void ShowInfo(string abilityId, string modifierId, int? slotId)
        {
            if (info == null || !owner) return;
            var data = persistence.Snapshot(owner);
            if (data == null) return;
            displayedAbility = abilityId; displayedModifier = modifierId; displayedSlot = slotId;
            resources.Inspect(owner, abilityId, modifierId, out _, out displayedOwned, out _);
            var overview = abilityId == null && !slotId.HasValue;
            info.Begin(abilityId + "/" + modifierId + "/" + slotId + "/" + confirmingMark, overview ? null : status);
            if (assigningAbility != null)
            {
                info.Illustration(assets.Rune(assigningAbility), registry.TryGet(assigningAbility, out var a) ? assets.Color(a.Definition) : Color.white);
                info.Label(SorceryLocalizationKeys.UI.TranceChooseSlot, 27); info.Label(SorceryLocalizationKeys.UI.TranceAssignHint, 20);
                info.Action(SorceryLocalizationKeys.UI.TranceCancel, () => assigningAbility = null);
            }
            else if (slotId.HasValue)
            {
                var slot = data.slots.Find(s => s.id == slotId.Value);
                if (slot == null) return;
                var filled = registry.TryGet(slot.abilityId, out var assigned);
                info.Illustration(filled ? assets.Rune(slot.abilityId) : assets.BaseRune, filled ? assets.Color(assigned.Definition) : TranceWidgets.Bronze);
                info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.TranceSlotTitle, slot.id), 29);
                info.Label(filled ? assigned.Definition.NameToken : SorceryLocalizationKeys.UI.CommonEmpty);
                if (data.activeSlot == slot.id) info.Label(SorceryLocalizationKeys.UI.TranceCurrentSlot, 18);
                if (filled) info.Action(SorceryLocalizationKeys.UI.TranceUnassign, () =>
                { status = progression.AssignSlot(owner, slot.id, null) ? SorceryLocalizationKeys.UI.TranceRemoved : SorceryLocalizationKeys.UI.ProgressionUnavailable; flashKey = "slot/" + slot.id; });
                info.Label(SorceryLocalizationKeys.UI.TranceReplaceHint, 19);
            }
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
                info.Label(parameter == null ? definition.DescriptionToken : AbilityUI.Description(parameter), 21);
                info.Separator();
                info.Label(learned ? SorceryLocalizationKeys.UI.AbilityLearned : SorceryLocalizationKeys.UI.AbilityUnlearned, 20);
                if (learned) info.Label(active ? (parameter == null ? SorceryLocalizationKeys.UI.TranceInSlot : SorceryLocalizationKeys.UI.TranceEnabled) : SorceryLocalizationKeys.UI.TranceInactive, 19, active ? assets.Color(definition) : (Color?)null);
                if (parameter != null && !learnedAbility) info.Label(SorceryLocalizationKeys.UI.TranceRequiresAbility, 19, new Color(0.77f, 0.53f, 0.4f));
                if (!learned)
                {
                    var hasRule = resources.Inspect(owner, abilityId, modifierId, out var required, out var owned, out var prerequisites);
                    displayedOwned = owned;
                    info.Label(SorceryLocalizationKeys.UI.TranceUnlockCost, 19);
                    if (hasRule)
                    {
                        info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.TranceResourceCount, Localize(resources.ItemName(abilityId, modifierId)), owned, required), 21,
                            owned >= required ? new Color(0.56f, 0.73f, 0.6f) : new Color(0.84f, 0.54f, 0.4f));
                        info.Label(prerequisites ? SorceryLocalizationKeys.UI.TranceRequirementsMet : SorceryLocalizationKeys.UI.TranceRequirementsMissing, 18);
                        if (!CanManageProgression) info.Action(SorceryLocalizationKeys.UI.TranceLearn, () =>
                        {
                            Purchase(abilityId, modifierId);
                        }, prerequisites && owned >= required);
                    }
                    else info.Label(SorceryLocalizationKeys.UI.TranceNoUnlock, 19);
                }
                else if (parameter != null && learnedAbility)
                    info.Action(active ? SorceryLocalizationKeys.UI.TranceDisable : SorceryLocalizationKeys.UI.TranceEnable, () =>
                    {
                        var success = progression.SetModifier(owner, abilityId, modifierId, !active);
                        status = success ? null : SorceryLocalizationKeys.UI.ProgressionUnavailable;
                        if (success) flashKey = abilityId + "/" + modifierId;
                    });
                else if (parameter == null)
                {
                    info.Action(SorceryLocalizationKeys.UI.TranceAssign, () => { assigningAbility = abilityId; status = null; }, data.slots.Count > 0);
                    foreach (var slot in data.slots)
                        if (slot.abilityId == abilityId) info.DetailAction(SorceryLocalization.Format(SorceryLocalizationKeys.UI.TranceRemoveSlot, slot.id), () =>
                        { status = progression.AssignSlot(owner, slot.id, null) ? SorceryLocalizationKeys.UI.TranceRemoved : SorceryLocalizationKeys.UI.ProgressionUnavailable; });
                    if (data.slots.Count == 0) info.Label(SorceryLocalizationKeys.UI.TranceNoSlots, 19);
                }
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
            if (assigningAbility == null)
            {
                if (overview) RenderMark(data);
                else
                {
                    RenderDebugSlots(data);
                    info.DetailAction(SorceryLocalizationKeys.UI.TranceOverview, ReturnToMark);
                }
            }
            info.End();
        }
        private void RenderMark(PlayerSorceryData data)
        {
            var tier = data.highestUnlockedMarkTier;
            info.Illustration(assets.BaseRune, TranceWidgets.Bronze);
            info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.MarkHeading, tier), 26);
            info.DetailAction(SorceryLocalizationKeys.UI.MarkAcquire, () =>
            {
                status = marks.Acquire(owner, expectedTier: tier);
                confirmingMark = status == SorceryLocalizationKeys.UI.MarkRestoreWarning;
                confirmingMarkTier = tier;
            });
            if (status != null) info.Label(status, 20);
            if (confirmingMark)
            {
                info.Label(SorceryLocalizationKeys.UI.MarkCost, 18);
                info.Label(SorceryLocalization.Format(SorceryLocalizationKeys.UI.XpCost, marks.GetMarkCost(owner)), 18);
                info.DetailAction(SorceryLocalizationKeys.UI.MarkRestoreConfirm, () =>
                {
                    if (!confirmingMark || confirmingMarkTier != tier) return;
                    confirmingMark = false;
                    status = marks.Acquire(owner, confirmReplacement: true, expectedTier: tier);
                });
                info.DetailAction(SorceryLocalizationKeys.UI.TranceCancel, () => { confirmingMark = false; status = null; });
            }
            RenderDebugSlots(data);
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
        private void Invoke(Action action)
        {
            if (!IsOpen || lastActionFrame == Time.frameCount) return;
            if (!CanRemainOpen(owner)) { Close(); return; }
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
                else if (Time.unscaledTime >= inventoryRefreshAt)
                {
                    inventoryRefreshAt = Time.unscaledTime + 0.5f;
                    resources.Inspect(owner, displayedAbility, displayedModifier, out _, out var owned, out _);
                    if (owned != displayedOwned) ShowInfo(displayedAbility, displayedModifier, displayedSlot);
                }
            }
        }
        internal void Close() => Close(false);
        private void Close(bool immediate)
        {
            var wasOpen = blocked;
            if (immediate) DestroyFadingOverlay();
            if (overlay)
            {
                if (!immediate && wasOpen)
                {
                    // Menu and input close now; only non-interactive presentation remains.
                    if (panel) { panel.GetComponent<CanvasGroup>().blocksRaycasts = false; panel.GetComponent<TranceAnimation>().Close(); }
                    overlay.GetComponent<Image>().raycastTarget = false;
                    if (mist) mist.FadeOut(overlay);
                    else
                    {
                        var fade = overlay.AddComponent<TranceAnimation>();
                        fade.Initialize(overlay.AddComponent<CanvasGroup>()); fade.Close();
                    }
                    fadingOverlay = overlay;
                }
                else { overlay.SetActive(false); Destroy(overlay); }
            }
            overlay = null;
            mist = null;
            panel = null;
            circle = null; info = null; modifierPage = assigningAbility = null; slotPage = null;
            owner = null;
            abilityPage = null;
            confirmingMark = false;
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
