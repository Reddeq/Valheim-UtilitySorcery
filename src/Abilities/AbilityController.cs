using System;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.UI;
using ReddeqsUtilitySorcery.Skills;
using ReddeqsUtilitySorcery.Equipment;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities
{
    [DisallowMultipleComponent]
    public sealed class AbilityController : MonoBehaviour
    {
        // AddEitr restores the amount but not the regeneration delay set by UseEitr.
        // Valheim has no public accessor; cache the field delegate once, without patches.
        private static readonly AccessTools.FieldRef<Player, float> EitrRegenTimer =
            AccessTools.FieldRefAccess<Player, float>("m_eitrRegenTimer");
        private readonly AbilityCooldowns cooldowns = new AbilityCooldowns();
        private Player player;
        private AbilityRegistry registry;
        private SkillService skills;
        private SorceryEquipmentService equipment;
        private ManualLogSource logger;
        private SorceryPersistence progression;
        public string SelectedAbilityId => player && progression != null ? progression.SelectedAbility(player) : null;
        internal int SuccessfulCastCount { get; private set; }
        internal int XpGrantCount { get; private set; }
        internal float LastEitrSpent { get; private set; }

        internal void Initialize(Player owner, AbilityRegistry abilities, SkillService skillService, SorceryEquipmentService equipmentService, SorceryPersistence persistence, ManualLogSource log)
        {
            // Reuse after a temporary input/ownership interruption without resetting cooldowns.
            if (player == owner && registry != null) return;
            player = owner;
            registry = abilities;
            skills = skillService;
            equipment = equipmentService;
            logger = log;
            progression = persistence;
        }

        private AbilityResult ValidatePlayer()
        {
            if (!player || player != Player.m_localPlayer)
                return AbilityResult.Failed(AbilityFailure.NoLocalPlayer);
            if (!isActiveAndEnabled || registry == null || !PlayerAuthority.IsLocalOwner(player)
                || !PlayerAuthority.IsWorldReady
                || SorceryUI.GameplayBlocked || player.IsDead() || player.IsTeleporting() || player.InCutscene() || player.IsAttached())
                return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            return AbilityResult.Succeeded();
        }

        public AbilityResult SelectNextAbility()
        {
            var state = ValidatePlayer();
            if (!state.Success) return state;
            if (!progression.Update(player, SorceryProgression.Switch))
                return AbilityResult.Failed(AbilityFailure.NoAbilitySelected);
            return SelectedAbilityId == null
                ? AbilityResult.Failed(AbilityFailure.NoAbilitySelected)
                : AbilityResult.Succeeded();
        }

        public AbilityResult UseSelectedAbility()
        {
            var state = ValidatePlayer();
            if (!state.Success) return state;
            if (!registry.TryGet(SelectedAbilityId, out var ability))
                return AbilityResult.Failed(AbilityFailure.NoAbilitySelected);

            if (!equipment.HasSorceryFocus(player))
                return AbilityResult.Failed(AbilityFailure.RequiresFocus);

            float spent = 0f;
            var succeeded = false;
            var resourceReserved = false;
            var previousRegenTimer = 0f;
            try
            {
                if (!cooldowns.IsReady(SelectedAbilityId, Time.time))
                    return AbilityResult.Failed(AbilityFailure.OnCooldown);
                var context = new AbilityContext(player, skills);
                var settings = ability is IAbilityCastSettings policy ? policy.GetCastSettings(context) : default;
                // UseEitr applies the vanilla world multiplier. HaveEitr uses >, which
                // incorrectly rejects exact cost; compare the owned current resource directly.
                var actualCost = settings.EitrCost * Game.m_eitrRate;
                if (float.IsNaN(actualCost) || float.IsInfinity(actualCost) || actualCost < 0f)
                    return AbilityResult.Failed(AbilityFailure.Rejected);
                if (player.GetEitr() < actualCost)
                    return AbilityResult.Failed(AbilityFailure.InsufficientEitr);
                var validation = ability.Validate(context);
                if (!validation.Success) return validation;
                // Validation may change state; never execute for a replaced/dead player.
                state = ValidatePlayer();
                if (!state.Success) return state;
                if (!equipment.HasSorceryFocus(player))
                    return AbilityResult.Failed(AbilityFailure.RequiresFocus);
                if (player.GetEitr() < actualCost)
                    return AbilityResult.Failed(AbilityFailure.InsufficientEitr);
                var before = player.GetEitr();
                previousRegenTimer = EitrRegenTimer(player);
                resourceReserved = true;
                player.UseEitr(settings.EitrCost);
                spent = Mathf.Max(0f, before - player.GetEitr());
                var result = ability.Execute(context);
                if (!result.Success) return result;
                succeeded = true;
                cooldowns.Start(SelectedAbilityId, Time.time, settings.Cooldown);
                SuccessfulCastCount++;
                LastEitrSpent = spent;
                if (settings.SkillGain > 0f)
                {
                    if (skills.AddExperience(player, settings.SkillGain)) XpGrantCount++;
                    else logger.LogWarning("Successful ability could not award Utility Sorcery XP: " + SelectedAbilityId);
                }
                return result;
            }
            catch (Exception exception)
            {
                logger.LogError("Unexpected failure casting ability '" + SelectedAbilityId + "': " + exception);
                return AbilityResult.Failed(AbilityFailure.UnexpectedError);
            }
            finally
            {
                // Refund the actual amount (including world modifiers) on rejection.
                if (!succeeded && resourceReserved && PlayerAuthority.IsLocalOwner(player))
                {
                    if (spent > 0f) player.AddEitr(spent);
                    EitrRegenTimer(player) = previousRegenTimer;
                }
            }
        }

        private void OnDestroy()
        {
            player = null;
            registry = null;
            skills = null;
            equipment = null;
            logger = null;
            progression = null;
        }
    }
}
