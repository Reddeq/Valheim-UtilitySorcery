using System;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Abilities;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Equipment
{
    [DisallowMultipleComponent]
    internal sealed class SorcerersMarkVisualController : MonoBehaviour
    {
        private readonly AbilityVisualReactionState reaction = new AbilityVisualReactionState();
        internal readonly MarkVisualController MarkState = new MarkVisualController();
        internal Transform EffectAnchor => markVisual ? markVisual.transform : null;
        internal bool TryGetTetherRoots(Vector3[] roots, out float runeSize)
        {
            runeSize = 0f;
            return markVisual && markVisual.TryGetTetherRoots(roots, out runeSize);
        }
        private PassiveShiftIndicatorAdapter passiveShift;
        private string selectedVisual;
        private bool selectionInitialized;
        internal void ApplyConfiguration()
        {
            if (assets != null) MarkState.Select(assets.Effects.Resolve(selectedVisual)?.Primary ?? assets.DefaultColor, Time.time);
        }
        private const float RefreshInterval = 0.2f;
        private Player player;
        private ZNetView view;
        private VisEquipment equipmentVisuals;
        private SkinnedMeshRenderer bodyModel;
        private SorcerersMarkVisual markVisual;
        private bool selectionSubscribed;
        private SorceryAwakeningService awakening;
        private SorcerersMarkVisualAssets assets;
        private ManualLogSource logger;
        private GameObject instance;
        private Transform attachment;
        private string lastWarning;
        private float nextRefresh;

        internal void Initialize(Player owner, SorceryAwakeningService service,
            SorcerersMarkVisualAssets visualAssets, ManualLogSource log)
        {
            UnsubscribeSelection();
            player = owner;
            view = owner.GetComponent<ZNetView>();
            passiveShift = new PassiveShiftIndicatorAdapter(owner, view);
            equipmentVisuals = owner.GetComponentInChildren<VisEquipment>(true);
            awakening = service;
            assets = visualAssets;
            logger = log;
            SubscribeSelection();
            Refresh();
        }

        // Called only by a successful, owner-validated ability event. Null duration
        // retains the existing scale pulse alongside the centralized colour timeline.
        internal void StartAbilityVisual(AbilityDefinition ability, float? duration = null)
        {
            Refresh();
            if (ability == null || !instance || !player || player.IsDead()
                || !assets.ReactionSettings.Enabled.Value) return;
            reaction.Start(ability.Id, ability.ActivationColor ?? assets.ReactionSettings.ActiveColor.Value, Time.time, duration);
            var palette = assets.Effects.Resolve(ability.Id);
            MarkState.Flash(palette?.Flash ?? ability.ActivationColor ?? assets.ReactionSettings.ActiveColor.Value, Time.time, duration ?? 0.2f);
        }

        internal bool TryShowKnowledge(long amount)
        {
            if (amount <= 0 || !isActiveAndEnabled || !player || !PlayerAuthority.IsLocalOwner(player) || player.IsDead()) return false;
            Refresh();
            return markVisual && markVisual.TryShowKnowledge(amount);
        }

        internal void FlashPassiveShift()
        {
            Refresh();
            markVisual?.PassiveIndicators?.Flash(ModifierIds.PassiveDefensiveShift);
        }

        internal void StartInstantAbilityVisual(AbilityDefinition ability) =>
            StartAbilityVisual(ability, assets.ReactionSettings.InstantDuration.Value);

        internal void StopAbilityVisual(string abilityId) => reaction.Stop(abilityId, Time.time);

        private void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + RefreshInterval;
            Refresh();
        }

        // Cosmetic failure never propagates into character load or ability gameplay.
        internal void Refresh()
        {
            try { RefreshState(); passiveShift?.Refresh(markVisual ? markVisual.PassiveIndicators : null); }
            catch (Exception exception)
            {
                ClearVisual();
                WarnOnce("Mark visual refresh failed: " + exception);
            }
        }

        private void RefreshState()
        {
            RefreshSelection(false);
            if (!player)
            {
                ClearVisual();
                return;
            }
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || (ZNet.instance && ZNet.instance.IsDedicated()))
            { ClearVisual(); return; }
            bool visible;
            if (FejdStartup.instance && FejdStartup.instance.GetPreviewPlayer() == player)
            {
                if (!assets.Progression.TryGetPreviewMark(player, out visible)) { ClearVisual(); return; }
            }
            else
            {
                if (!view || !view.IsValid()) { ClearVisual(); return; }
                if (PlayerAuthority.IsLocalOwner(player)) awakening.Publish(player);
                var zdo = view.GetZDO();
                if (!SorceryAwakeningService.IsPublishedAwakened(zdo)) { ClearVisual(); return; }
                visible = SorceryAwakeningService.IsPublishedVisible(zdo);
            }

            if (!equipmentVisuals) equipmentVisuals = player.GetComponentInChildren<VisEquipment>(true);
            var model = equipmentVisuals ? equipmentVisuals.m_bodyModel : null;
            var torso = attachment;
            if (!torso || bodyModel != model)
            {
                torso = null;
                // Verified in the installed Player.prefab, not Unity Humanoid names:
                // Visual/Armature/Hips/Spine/Spine1/Spine2. Use only the actual body skeleton.
                if (model)
                    foreach (var bone in model.bones)
                        if (bone && bone.name == "Spine2" && bone.parent && bone.parent.name == "Spine1")
                        { torso = bone; break; }
                bodyModel = model;
            }
            if (!torso)
            {
                ClearVisual();
                WarnOnce("Mark visual awaits the player body Spine2 torso bone.");
                return;
            }
            if (instance && attachment == torso && instance.transform.parent == torso)
            { passiveShift?.Refresh(markVisual ? markVisual.PassiveIndicators : null); markVisual.SetVisible(visible); return; }

            ClearVisual();
            var prefab = assets.GetPrefab(SorceryPrefabIds.World.SorcerersMarkVisual);
            if (!prefab)
            {
                WarnOnce("Mark visual prefab unavailable: " + SorceryPrefabIds.World.SorcerersMarkVisual);
                return;
            }
            instance = Instantiate(prefab, torso, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            assets.ConfigureInstance(instance, player, reaction, MarkState);
            markVisual = instance.GetComponent<SorcerersMarkVisual>();
            passiveShift?.Refresh(markVisual.PassiveIndicators);
            markVisual?.SetVisible(visible);
            markVisual?.SetRune(assets.Runes.Resolve(selectedVisual));
            instance.SetActive(true);
            attachment = torso;
            lastWarning = null;
        }

        private void SubscribeSelection()
        {
            if (selectionSubscribed || assets == null) return;
            assets.Progression.SelectedAbilityChanged += OnSelectionChanged;
            assets.Progression.Changed += OnProgressionChanged;
            AbilityEffectEvents.Raised += OnEffect;
            selectionSubscribed = true;
        }

        private void UnsubscribeSelection()
        {
            if (!selectionSubscribed) return;
            assets.Progression.SelectedAbilityChanged -= OnSelectionChanged;
            assets.Progression.Changed -= OnProgressionChanged;
            AbilityEffectEvents.Raised -= OnEffect;
            selectionSubscribed = false;
        }

        private void OnProgressionChanged(Player changed)
        {
            if (changed == player && isActiveAndEnabled) Refresh();
        }

        private void OnSelectionChanged(Player changed)
        {
            if (changed != player || !isActiveAndEnabled) return;
            try { RefreshSelection(true); }
            catch (Exception exception) { WarnOnce("Mark rune switch failed: " + exception); }
        }

        private void RefreshSelection(bool notify)
        {
            if (!player || assets == null) return;
            var id = assets.Progression.SelectedAbility(player);
            if (view && view.IsValid())
            {
                var zdo = view.GetZDO();
                if (PlayerAuthority.IsLocalOwner(player))
                {
                    if (zdo.GetString(SorceryZdoKeys.SorcerersMark.SelectedVisual, "") != (id ?? "")) zdo.Set(SorceryZdoKeys.SorcerersMark.SelectedVisual, id ?? "");
                }
                else id = zdo.GetString(SorceryZdoKeys.SorcerersMark.SelectedVisual, "");
            }
            if (selectionInitialized && id == selectedVisual) return;
            selectionInitialized = true;
            var hadSelection = !string.IsNullOrEmpty(selectedVisual);
            selectedVisual = id;
            var palette = assets.Effects.Resolve(id);
            MarkState.Select(palette?.Primary ?? assets.DefaultColor, Time.time);
            if (markVisual) markVisual.SetRune(assets.Runes.Resolve(id));
            if (!string.IsNullOrEmpty(id) && (notify || hadSelection && player != Player.m_localPlayer)) AbilityEffectEvents.Emit(AbilityEffectKind.Selected, player, id);
        }

        private void OnEffect(AbilityEffectEvent message)
        {
            if (message.Player != player) return;
            if (message.Kind == AbilityEffectKind.Failed) MarkState.Error(Time.time);
            if (message.AbilityId == AbilityIds.Clairvoyance)
            {
                if (message.Kind == AbilityEffectKind.Activated)
                {
                    MarkState.Hold(true, Time.time);
                    MarkState.Flash(assets.Effects.Resolve(message.AbilityId)?.Flash ?? Color.white, Time.time, 0.3f);
                }
                else if (message.Kind == AbilityEffectKind.Deactivated)
                    MarkState.Hold(false, Time.time, assets.EffectSettings.HoldBrightness.Value);
            }
            if (message.Kind == AbilityEffectKind.Grabbed)
            {
                MarkState.Hold(true, Time.time);
                MarkState.Flash(assets.Effects.Resolve(message.AbilityId)?.Flash ?? Color.white, Time.time, 0.3f);
            }
            if (message.Kind == AbilityEffectKind.Thrown) MarkState.Flash(assets.Effects.Resolve(message.AbilityId)?.Flash ?? Color.white, Time.time);
            if (message.Kind == AbilityEffectKind.Released || message.Kind == AbilityEffectKind.Interrupted || message.Kind == AbilityEffectKind.Thrown)
                MarkState.Hold(false, Time.time, assets.EffectSettings.HoldBrightness.Value);
        }

        private void OnEnable()
        {
            if (assets == null) return;
            SubscribeSelection();
            Refresh();
        }

        private void WarnOnce(string message)
        {
            if (message == lastWarning) return;
            lastWarning = message;
            logger?.LogWarning(message);
        }

        private void ClearVisual()
        {
            reaction.Clear();
            if (markVisual) markVisual.ReleasePassiveIndicators();
            MarkState.Hold(false, Time.time, (assets?.EffectSettings.HoldBrightness.Value ?? 2f));
            if (instance)
            {
                // Destroy is deferred; hide/detach now so replacement cannot show duplicates.
                instance.SetActive(false);
                instance.transform.SetParent(null, false);
                Destroy(instance);
            }
            instance = null;
            markVisual = null;
            attachment = null;
        }

        private void OnDisable()
        {
            UnsubscribeSelection();
            ClearVisual();
        }
        private void OnDestroy()
        {
            UnsubscribeSelection();
            ClearVisual();
            player = null;
            passiveShift = null;
            view = null;
            equipmentVisuals = null;
            bodyModel = null;
            awakening = null;
            assets = null;
            logger = null;
        }
    }
}
