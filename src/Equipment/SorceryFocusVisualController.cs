using System;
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
        private const float RefreshInterval = 0.2f;
        private Player player;
        private ZNetView view;
        private VisEquipment equipmentVisuals;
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
            player = owner;
            view = owner.GetComponent<ZNetView>();
            equipmentVisuals = owner.GetComponentInChildren<VisEquipment>(true);
            equipment = service;
            definitions = registry;
            assets = visualAssets;
            logger = log;
            Refresh();
        }

        // Called only by a successful, owner-validated ability event. Null duration
        // holds until StopAbilityVisual; independent IDs may overlap.
        internal void StartAbilityVisual(AbilityDefinition ability, float? duration = null)
        {
            Refresh();
            if (ability == null || !instance || !player || player.IsDead()
                || !assets.ReactionSettings.Enabled.Value) return;
            reaction.Start(ability.Id, ability.ActivationColor ?? assets.ReactionSettings.ActiveColor.Value, Time.time, duration);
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
            try { RefreshState(); }
            catch (Exception exception)
            {
                ClearVisual();
                WarnOnce("Focus visual refresh failed: " + exception);
            }
        }

        private void RefreshState()
        {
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
                    if (zdo.GetString(ModConstants.FocusVisualZdoKey, string.Empty) != focusId)
                        zdo.Set(ModConstants.FocusVisualZdoKey, focusId);
                }
                else focusId = zdo.GetString(ModConstants.FocusVisualZdoKey, string.Empty);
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
            // VisEquipment owns this verified attachment. Never assign its left-item fields.
            if (!equipmentVisuals) equipmentVisuals = player.GetComponentInChildren<VisEquipment>(true);
            var hand = equipmentVisuals ? equipmentVisuals.m_leftHand : null;
            if (!hand)
            {
                ClearVisual();
                WarnOnce("Focus visual awaits VisEquipment.m_leftHand.");
                return;
            }
            if (instance && displayedId == focusId && attachment == hand
                && instance.transform.parent == hand) return;

            ClearVisual();
            var prefab = assets.GetPrefab(definition.PrefabId);
            if (!prefab)
            {
                WarnOnce("Focus visual prefab unavailable: " + definition.PrefabId);
                return;
            }
            instance = Instantiate(prefab, hand, false);
            instance.transform.localPosition = definition.LocalPosition;
            instance.transform.localRotation = Quaternion.Euler(definition.LocalEulerAngles);
            instance.transform.localScale = definition.LocalScale;
            assets.ConfigureInstance(instance, player, reaction);
            instance.SetActive(true);
            attachment = hand;
            displayedId = focusId;
            lastWarning = null;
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
            if (instance)
            {
                // Destroy is deferred; hide/detach now so replacement cannot show duplicates.
                instance.SetActive(false);
                instance.transform.SetParent(null, false);
                Destroy(instance);
            }
            instance = null;
            attachment = null;
            displayedId = null;
        }

        private void OnDisable() => ClearVisual();
        private void OnDestroy()
        {
            ClearVisual();
            player = null;
            view = null;
            equipmentVisuals = null;
            equipment = null;
            definitions = null;
            assets = null;
            logger = null;
        }
    }
}
