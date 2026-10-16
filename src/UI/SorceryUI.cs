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
        private GameObject panel;
        private bool blocked;
        private bool opening;
        private static bool inputBlocked;
        private static int lastCloseFrame = -1;
        private string abilityPage;
        private string pendingDefensivePurchase;
        private bool confirmingMark;
        private int lastActionFrame = -1;
        private string status;
        private bool localizationChanged;
        internal bool IsOpen => blocked;
        // Closing before SorceryInput.Update must not reuse the same key-down event.
        internal static bool GameplayBlocked => inputBlocked || lastCloseFrame == Time.frameCount;
        internal event Action<Player> TranceStarted;
        internal event Action TranceEnded;
        internal void Initialize(SorceryPersistence persistence, AbilityRegistry registry,
            SorceryMarkService marks, TranceAccessService access, ProgressionService progression, ResourceProgressionService resources, ManualLogSource logger)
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
            // Initialize the lazy manager before testing its scene-owned static GUI root.
            _ = GUIManager.Instance;
            GUIManager.OnCustomGUIAvailable += OnSceneGUIAvailable;
            LocalizationManager.OnLocalizationAdded += OnLocalizationAdded;
        }
        private void OnLocalizationAdded() => localizationChanged = true;
        internal void RefreshConfiguration() => localizationChanged = true;
        private void OnProgressionChanged(Player player) { if (player == owner) localizationChanged = true; }
        private void OnDebugCompleted(Player player, bool success)
        { if (player == owner) { status = success ? null : SorceryText.OperationUnavailable; localizationChanged = true; } }
        private void OnSceneGUIAvailable() => Close();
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
                        AbilityResult.Failed(AbilityFailure.Rejected, SorceryText.TranceLocked));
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
            overlay = new GameObject("UtilitySorceryTrance", typeof(RectTransform), typeof(Image));
            overlay.layer = GUIManager.UILayer;
            var rect = overlay.GetComponent<RectTransform>();
            rect.SetParent(GUIManager.CustomGUIFront.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            overlay.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.7f);
        }
        private void Render()
        {
            localizationChanged = false;
            lastDebugPermission = CanManageProgression;
            if (panel) { panel.SetActive(false); Destroy(panel); }
            panel = GUIManager.Instance.CreateWoodpanel(overlay.transform, new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, 760, 650, false);
            var data = persistence.Snapshot(owner);
            if (data == null || data.version != 3) { Label(SorceryText.Unavailable, 260); return; }
            if (abilityPage != null && registry.TryGet(abilityPage, out var ability))
                AbilityUI.Render(this, ability.Definition, data);
            else if (confirmingMark)
            {
                Label(ModConstants.MarkNameToken, 260, 28);
                Label(SorceryText.Cost, 185);
                Label(SorceryLocalization.Format(SorceryText.XpCost, marks.GetMarkCost(owner)), 130);
                Button(SorceryText.Confirm, 35, () =>
                {
                    // Consume the confirmation before executing; duplicate callbacks cannot spend twice.
                    if (!confirmingMark) return;
                    confirmingMark = false;
                    status = marks.Acquire(owner);
                });
                Button(SorceryText.Back, -25, () => confirmingMark = false);
            }
            else RenderMain(data);
            if (status != null) Label(status, -250, 18);
            Button(SorceryText.Close, -290, Close);
        }
        private void RenderMain(PlayerSorceryData data)
        {
            Label(SorceryText.Title, 275, 28);
            if (CanManageProgression) Label(SorceryText.DebugMode, 275, 14, 280, 180);
            Label(SorceryText.Abilities, 230, 22);
            float y = 185;
            foreach (var id in registry.OrderedIds)
            {
                if (!registry.TryGet(id, out var ability)) continue;
                var learned = SorceryProgression.FindAbility(data, id) != null;
                Button(SorceryLocalization.Format(SorceryText.AbilityStatus, Localize(ability.Definition.NameToken), Localize(learned ? SorceryText.Learned : SorceryText.Unlearned)),
                    y, () => abilityPage = id, -190, 330);
                if (learned) Button(SorceryText.Settings, y, () => abilityPage = id, 195, 300);
                else if (CanManageProgression) Button(SorceryText.GrantAbility, y, () => LearnAbility(id), 195, 300);
                else if (ResourceCost(id) > 0) Button(ResourceLabel(id), y, () => Purchase(id), 195, 300);
                else Label(SorceryText.Locked, y, 18, 195, 300);
                y -= 48;
            }
            Label(SorceryText.Slots, y - 5, 18, 0, CanManageProgression ? 340 : 700);
            if (CanManageProgression)
            {
                Button(SorceryText.AddSlot, y - 5, () => DebugOperation(DebugProgressionOperation.AddSlot), -270, 175);
                Button(SorceryText.RemoveSlot, y - 5, () => DebugOperation(DebugProgressionOperation.RemoveSlot), 270, 175);
            }
            y -= 55;
            foreach (var slot in data.slots)
            {
                var name = registry.TryGet(slot.abilityId, out var assigned) ? Localize(assigned.Definition.NameToken) : Localize(SorceryText.Empty);
                var title = SorceryLocalization.Format(data.activeSlot == slot.id
                    ? SorceryText.ActiveSlotAssignment : SorceryText.SlotAssignment, slot.id, name);
                Button(title, y, () => AssignNext(slot.id), 0, 630);
                y -= 40;
            }
            Label(ModConstants.MarkNameToken, y - 5, 22);
            Label(SorceryLocalization.Format(SorceryText.MarkTier, data.highestUnlockedMarkTier), y - 45);
            Label(data.firstMarkClaimed ? SorceryText.Cost : SorceryText.Free, y - 80, 18);
            Button(SorceryText.GetMark, y - 125, () =>
            {
                var rejection = marks.CanAcquireMark(owner);
                if (rejection != null) status = rejection;
                else if (persistence.Snapshot(owner).firstMarkClaimed) confirmingMark = true;
                else status = marks.Acquire(owner);
            });
        }
        private void AssignNext(int slotId)
        {
            if (!persistence.Update(owner, data =>
            {
                var slot = data.slots.Find(value => value.id == slotId);
                if (slot == null) return false;
                var ids = new System.Collections.Generic.List<string>();
                foreach (var id in registry.OrderedIds)
                    if (SorceryProgression.FindAbility(data, id) != null) ids.Add(id);
                var index = ids.IndexOf(slot.abilityId);
                return SorceryProgression.Assign(data, slotId, index + 1 < ids.Count ? ids[index + 1] : null);
            })) status = SorceryText.Unavailable;
        }
        internal void ChangeParameter(string abilityId, string id, bool enabled)
        {
            if (!progression.SetModifier(owner, abilityId, id, enabled))
                status = SorceryText.Unavailable;
        }
        internal void LearnAbility(string id)
        {
            DebugOperation(DebugProgressionOperation.UnlockAbility, id);
        }
        internal int ResourceCost(string abilityId, string modifierId = null) => resources.Cost(abilityId, modifierId);
        internal string ResourceLabel(string abilityId, string modifierId = null) => SorceryLocalization.Format(EarlyProgressionIds.Learn,
            ResourceCost(abilityId, modifierId), SorceryLocalization.Translate(resources.ItemName(abilityId, modifierId)));
        internal void Purchase(string abilityId, string modifierId = null)
        {
            if (modifierId == Abilities.Blink.DefensiveShiftIds.Active || modifierId == Abilities.Blink.DefensiveShiftIds.Passive
                || modifierId == Abilities.Blink.OffensiveShiftConfig.Id)
            {
                if (pendingDefensivePurchase != modifierId)
                { pendingDefensivePurchase = modifierId; status = "$us_defensive_shift_confirm_learning"; return; }
                pendingDefensivePurchase = null;
            }
            if (!resources.Purchase(owner, abilityId, modifierId)) status = EarlyProgressionIds.Missing; else status = null;
        }
        internal void DebugOperation(DebugProgressionOperation operation, string abilityId = "", string modifierId = "")
        { if (!progression.RequestDebug(owner, operation, abilityId, modifierId)) status = SorceryText.OperationUnavailable; }
        internal void Back() { abilityPage = null; pendingDefensivePurchase = null; }
        internal static string Localize(string token) => SorceryLocalization.Translate(token);
        internal void Label(string token, float y, int size = 20, float x = 0, float width = 700)
        {
            var label = GUIManager.Instance.CreateText(Localize(token), panel.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, y),
                GUIManager.Instance.AveriaSerif, size, GUIManager.Instance.ValheimBeige, false, Color.black, width, 42, false);
            var text = label.GetComponent<Text>();
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
        }
        internal void Button(string token, float y, Action action, float x = 0, float width = 460)
        {
            var obj = GUIManager.Instance.CreateButton(Localize(token), panel.transform,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, y), width, 38);
            var button = obj.GetComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() =>
            {
                if (!IsOpen || lastActionFrame == Time.frameCount) return;
                if (!CanRemainOpen(owner)) { Close(); return; }
                lastActionFrame = Time.frameCount;
                try { action(); if (IsOpen) Render(); }
                catch (Exception exception)
                {
                    logger.LogError("Sorcery UI action failed: " + exception);
                    Close();
                }
            });
        }
        private void Update()
        {
            if (!IsOpen) return;
            // Furniture attaches the Player too; sitting is the relevant state, not IsAttached.
            // This check runs only while the existing menu is open.
            if (!overlay || !CanRemainOpen(owner)
                || UnityInput.Current.GetKeyDown(KeyCode.Escape)) Close();
            else if (localizationChanged || lastDebugPermission != CanManageProgression) Render();
        }
        internal void Close()
        {
            var wasOpen = blocked;
            if (overlay) { overlay.SetActive(false); Destroy(overlay); }
            overlay = null;
            panel = null;
            owner = null;
            abilityPage = null;
            pendingDefensivePurchase = null;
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
        private void OnDisable() => Close();
        private void OnDestroy()
        {
            if (persistence != null) persistence.Changed -= OnProgressionChanged;
            if (progression != null) progression.DebugCompleted -= OnDebugCompleted;
            GUIManager.OnCustomGUIAvailable -= OnSceneGUIAvailable;
            LocalizationManager.OnLocalizationAdded -= OnLocalizationAdded;
            Close();
        }
    }
}
