using System;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Abilities;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Equipment
{
    [DisallowMultipleComponent]
    internal sealed class SorceryFocusVisualController : MonoBehaviour
    {
        private readonly AbilityVisualReactionState reaction = new AbilityVisualReactionState();
        internal readonly MarkVisualController MarkState = new MarkVisualController();
        internal Transform EffectAnchor => markVisual ? markVisual.transform : null;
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
        private SorceryEquipmentService equipment;
        private SorceryFocusRegistry definitions;
        private SorceryFocusVisualAssets assets;
        private ManualLogSource logger;
        private GameObject instance;
        private Transform attachment;
        private string displayedId;
        private string lastWarning;
        private float nextRefresh;

        internal void Initialize(Player owner, SorceryEquipmentService service,
            SorceryFocusRegistry registry, SorceryFocusVisualAssets visualAssets, ManualLogSource log)
        {
            UnsubscribeSelection();
            player = owner;
            view = owner.GetComponent<ZNetView>();
            passiveShift = new PassiveShiftIndicatorAdapter(owner, view);
            equipmentVisuals = owner.GetComponentInChildren<VisEquipment>(true);
            equipment = service;
            definitions = registry;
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

        // Cosmetic failure never propagates into equip, load, or ability gameplay.
        internal void Refresh()
        {
            try { RefreshState(); passiveShift?.Refresh(markVisual ? markVisual.PassiveIndicators : null); }
            catch (Exception exception)
            {
                ClearVisual();
                WarnOnce("Focus visual refresh failed: " + exception);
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
            string focusId;
            // Character-selection preview has native loaded inventory but intentionally
            // no ZDO/local-player authority. Read only that exact Fejd preview's flags.
            if (FejdStartup.instance && FejdStartup.instance.GetPreviewPlayer() == player)
            {
                focusId = string.Empty;
                foreach (var item in player.GetInventory().GetAllItems())
                {
                    if (!item.m_equipped) continue;
                    var id = equipment.GetFocusId(item);
                    if (id == null) continue;
                    focusId = id;
                    break;
                }
            }
            else
            {
                if (!view || !view.IsValid())
                {
                    ClearVisual();
                    return;
                }
                var zdo = view.GetZDO();
                if (PlayerAuthority.IsLocalOwner(player))
                {
                    // Remote representations never publish from an empty inventory.
                    var slot = equipment.Slot(player);
                    if (slot == null || slot.Loading) return;
                    focusId = equipment.GetFocusId(slot.Current) ?? string.Empty;
                    if (zdo.GetString(SorceryZdoKeys.SorcerersMark.FocusVisual, string.Empty) != focusId)
                        zdo.Set(SorceryZdoKeys.SorcerersMark.FocusVisual, focusId);
                }
                else focusId = zdo.GetString(SorceryZdoKeys.SorcerersMark.FocusVisual, string.Empty);
            }

            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || (ZNet.instance && ZNet.instance.IsDedicated()))
            {
                ClearVisual();
                return;
            }
            if (!definitions.TryGetVisual(focusId, out var definition))
            {
                ClearVisual();
                return;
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
                WarnOnce("Focus visual awaits the player body Spine2 torso bone.");
                return;
            }
            if (instance && displayedId == focusId && attachment == torso
                && instance.transform.parent == torso) return;

            ClearVisual();
            var prefab = assets.GetPrefab(definition.PrefabId);
            if (!prefab)
            {
                WarnOnce("Focus visual prefab unavailable: " + definition.PrefabId);
                return;
            }
            instance = Instantiate(prefab, torso, false);
            instance.transform.localPosition = definition.LocalPosition;
            instance.transform.localRotation = Quaternion.Euler(definition.LocalEulerAngles);
            instance.transform.localScale = definition.LocalScale;
            assets.ConfigureInstance(instance, player, reaction, MarkState);
            markVisual = instance.GetComponent<SorcerersMarkVisual>();
            markVisual?.SetRune(assets.Runes.Resolve(selectedVisual));
            instance.SetActive(true);
            attachment = torso;
            displayedId = focusId;
            lastWarning = null;
        }

        private void SubscribeSelection()
        {
            if (selectionSubscribed || assets == null) return;
            assets.Progression.SelectedAbilityChanged += OnSelectionChanged;
            AbilityEffectEvents.Raised += OnEffect;
            selectionSubscribed = true;
        }

        private void UnsubscribeSelection()
        {
            if (!selectionSubscribed) return;
            assets.Progression.SelectedAbilityChanged -= OnSelectionChanged;
            AbilityEffectEvents.Raised -= OnEffect;
            selectionSubscribed = false;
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
            displayedId = null;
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
            equipment = null;
            definitions = null;
            assets = null;
            logger = null;
        }
    }
}
