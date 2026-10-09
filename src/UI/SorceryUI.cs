using System;
using BepInEx;
using BepInEx.Logging;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Items;
using ReddeqsUtilitySorcery.Progression;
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
        private ManualLogSource logger;
        private Player owner;
        private GameObject overlay;
        private GameObject panel;
        private bool blocked;
        private string abilityPage;
        private bool confirmingMark;
        private int lastActionFrame = -1;
        private string status;
        internal bool IsOpen => blocked;
        internal static bool GameplayBlocked { get; private set; }
        internal event Action<Player> TranceStarted;
        internal event Action TranceEnded;
        internal void Initialize(SorceryPersistence persistence, AbilityRegistry registry,
            SorceryMarkService marks, ManualLogSource logger)
        {
            this.persistence = persistence;
            this.registry = registry;
            this.marks = marks;
            this.logger = logger;
            // Initialize the lazy manager before testing its scene-owned static GUI root.
            _ = GUIManager.Instance;
            GUIManager.OnCustomGUIAvailable += OnSceneGUIAvailable;
        }
        private void OnSceneGUIAvailable() => Close();
        internal bool CanOpen(Player player) => !IsOpen && persistence != null && persistence.CanWrite(player)
            && PlayerAuthority.IsWorldReady && !player.IsDead() && !player.IsTeleporting()
            && !player.InCutscene() && !player.IsAttached() && GUIManager.CustomGUIFront;
        internal bool Open(Player player)
        {
            if (!CanOpen(player)) return false;
            try
            {
                owner = player;
                abilityPage = null;
                confirmingMark = false;
                status = null;
                CreateOverlay();
                // Build before committing initiation; a failed UI creation leaves rewards untouched.
                Render();
                if (!persistence.Update(owner, SorceryProgression.Initiate)) { Close(); return false; }
                Render();
                GUIManager.BlockInput(true);
                blocked = true;
                GameplayBlocked = true;
                TranceStarted?.Invoke(owner);
                return true;
            }
            catch (Exception exception)
            {
                logger.LogError("Cannot open Sorcery trance UI: " + exception);
                Close();
                return false;
            }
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
            if (panel) { panel.SetActive(false); Destroy(panel); }
            panel = GUIManager.Instance.CreateWoodpanel(overlay.transform, new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, 760, 650, false);
            var data = persistence.Snapshot(owner);
            if (data == null || data.version != 2) { Label(SorceryText.Unavailable, 260); return; }
            if (abilityPage != null && registry.TryGet(abilityPage, out var ability))
                AbilityUI.Render(this, ability.Definition, data);
            else if (confirmingMark)
            {
                Label(ModConstants.MarkNameToken, 260, 28);
                Label(SorceryText.Cost, 185);
                Label("XP: " + marks.GetMarkCost(owner).ToString("0.###"), 130);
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
            Label(SorceryText.Abilities, 230, 22);
            float y = 185;
            foreach (var id in registry.OrderedIds)
            {
                if (!registry.TryGet(id, out var ability)) continue;
                var learned = SorceryProgression.FindAbility(data, id) != null;
                Button(Localize(ability.Definition.NameToken) + ": " + Localize(learned ? SorceryText.Learned : SorceryText.Unlearned),
                    y, () => abilityPage = id, -190, 330);
                Button(learned ? SorceryText.Settings : SorceryText.LearnFree, y, () =>
                {
                    if (learned) abilityPage = id;
                    else if (!persistence.Update(owner, state => SorceryProgression.Learn(state, id))) status = SorceryText.Unavailable;
                }, 195, 300);
                y -= 48;
            }
            Label(SorceryText.Slots, y - 5, 22);
            y -= 55;
            foreach (var slot in data.slots)
            {
                var name = registry.TryGet(slot.abilityId, out var assigned) ? Localize(assigned.Definition.NameToken) : Localize(SorceryText.Empty);
                var title = Localize(SorceryText.Slot) + " " + slot.id + ": " + name;
                if (data.activeSlot == slot.id) title += " (" + Localize(SorceryText.Active) + ")";
                Button(title, y, () => AssignNext(slot.id), 0, 630);
                y -= 50;
            }
            Label(ModConstants.MarkNameToken, y - 5, 22);
            Label(Localize(SorceryText.OpenTier) + ": " + data.highestUnlockedMarkTier, y - 45);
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
            if (!persistence.Update(owner, data => SorceryProgression.SetParameter(data, abilityId, id, enabled)))
                status = SorceryText.Unavailable;
        }
        internal void LearnAbility(string id)
        {
            if (!registry.TryGet(id, out _) || !persistence.Update(owner, data => SorceryProgression.Learn(data, id)))
                status = SorceryText.Unavailable;
        }
        internal void Back() => abilityPage = null;
        internal static string Localize(string token) => global::Localization.instance.Localize(token);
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
                if (!PlayerAuthority.IsLocalOwner(owner) || owner.IsDead() || !PlayerAuthority.IsWorldReady) { Close(); return; }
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
            if (!overlay || !PlayerAuthority.IsLocalOwner(owner) || !PlayerAuthority.IsWorldReady
                || owner.IsDead() || owner.IsTeleporting() || owner.InCutscene() || owner.IsAttached()
                || UnityInput.Current.GetKeyDown(KeyCode.Escape)) Close();
        }
        internal void Close()
        {
            var wasOpen = blocked;
            if (overlay) { overlay.SetActive(false); Destroy(overlay); }
            overlay = null;
            panel = null;
            owner = null;
            abilityPage = null;
            confirmingMark = false;
            if (blocked) { blocked = false; GameplayBlocked = false; GUIManager.BlockInput(false); }
            if (wasOpen) TranceEnded?.Invoke();
        }
        private void OnDisable() => Close();
        private void OnDestroy()
        {
            GUIManager.OnCustomGUIAvailable -= OnSceneGUIAvailable;
            Close();
        }
    }
}
