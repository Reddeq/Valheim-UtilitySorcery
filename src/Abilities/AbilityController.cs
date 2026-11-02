using ReddeqsUtilitySorcery.Localization;
using System;
using ReddeqsUtilitySorcery.Effects;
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
        private SorceryAwakeningService awakening;
        private ManualLogSource logger;
        private SorceryPersistence progression;
        private IAbilitySession session;
        internal bool HasSession => session!=null;
        internal IAbilitySession ActiveSession=>session;
        internal AbilityResult SuspendHeld()
        {
            var state = ValidatePlayer();
            var result = state.Success && session is Telekinesis.TelekinesisSession held
                ? held.Suspend() : AbilityResult.Failed(AbilityFailure.Rejected);
            AbilityEffectEvents.Failure(player, SelectedAbilityId, result);
            return result;
        }
        internal void CancelQuickThrow() { if(session is Telekinesis.QuickThrowSession)EndSession(); }
        internal AbilityResult UseQuickThrow()
        {
            var state=ValidatePlayer();
            if(!state.Success)return state;
            if(session!=null||!registry.TryGet(SelectedAbilityId,out var selected)||!(selected is Telekinesis.TelekinesisAbility ability))
                return AbilityResult.Failed(AbilityFailure.Rejected);
            try
            {
                var result=ability.QuickThrow(new AbilityContext(player,skills,AbilityIds.Telekinesis){StartSession=BeginSession});
                AbilityEffectEvents.Failure(player,SelectedAbilityId,result);return result;
            }
            catch(Exception error)
            {
                logger?.LogError("Quick Throw request failed: "+error);CancelQuickThrow();
                return AbilityResult.Failed(AbilityFailure.UnexpectedError);
            }
        }
        internal bool CapturesScroll => session?.CapturesScroll == true;
        internal bool CapturesInteraction => session is IAbilityInteractionSession;
        internal void Scroll(float direction) => session?.Scroll(direction);
        // Use the existing ordinary release path: never interact/launch a held object.
        internal void ReleaseForTrance() => EndSession(false);
        internal AbilityResult Interact()
        {
            var result = InteractCore();
            AbilityEffectEvents.Failure(player, SelectedAbilityId, result);
            return result;
        }
        private AbilityResult InteractCore()
        {
            var state = ValidatePlayer();
            if (!state.Success) { EndSession(); return state; }
            if (!awakening.IsAwakened(player))
            { EndSession(); return AbilityResult.Failed(AbilityFailure.Rejected); }
            if (!(session is IAbilityInteractionSession interaction)) return AbilityResult.Failed(AbilityFailure.Rejected);
            try
            {
                var result = interaction.Interact();
                if (result.Success) EndSession();
                return result;
            }
            catch (Exception exception)
            {
                logger?.LogError("Ability interaction failed: " + exception);
                EndSession();
                return AbilityResult.Failed(AbilityFailure.UnexpectedError);
            }
        }
        public string SelectedAbilityId => player && progression != null ? progression.SelectedAbility(player) : null;
        internal int SuccessfulCastCount { get; private set; }
        internal int XpGrantCount { get; private set; }
        internal float LastEitrSpent { get; private set; }

        internal void Initialize(Player owner, AbilityRegistry abilities, SkillService skillService, SorceryAwakeningService awakeningService, SorceryPersistence persistence, ManualLogSource log)
        {
            // Reuse after a temporary input/ownership interruption without resetting cooldowns.
            if (player == owner && registry != null) return;
            player = owner;
            registry = abilities;
            skills = skillService;
            awakening = awakeningService;
            logger = log;
            progression = persistence;
            progression.SelectedAbilityChanged += OnSelectionChanged;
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
            var result = UseSelectedAbilityCore();
            AbilityEffectEvents.Failure(player, SelectedAbilityId, result);
            return result;
        }
        private AbilityResult UseSelectedAbilityCore()
        {
            var state = ValidatePlayer();
            if (!state.Success) return state;
            if (!registry.TryGet(SelectedAbilityId, out var ability))
                return AbilityResult.Failed(AbilityFailure.NoAbilitySelected);

            // Release is always free, including after resources or awakening changed.
            if (session != null)
            {
                EndSession(false);
                return AbilityResult.Succeeded();
            }

            if (!awakening.IsAwakened(player))
                return AbilityResult.Failed(AbilityFailure.Rejected);

            float spent = 0f;
            var succeeded = false;
            var resourceReserved = false;
            var previousRegenTimer = 0f;
            try
            {
                if (!cooldowns.IsReady(SelectedAbilityId, Time.time))
                    return AbilityResult.Failed(AbilityFailure.OnCooldown);
                var context = new AbilityContext(player, skills, ability.Definition.Id) { StartSession = BeginSession };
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
                if (!awakening.IsAwakened(player))
                    return AbilityResult.Failed(AbilityFailure.Rejected);
                if (player.GetEitr() < actualCost)
                    return AbilityResult.Failed(AbilityFailure.InsufficientEitr);
                var before = player.GetEitr();
                previousRegenTimer = EitrRegenTimer(player);
                resourceReserved = actualCost > 0f;
                if (resourceReserved) player.UseEitr(settings.EitrCost);
                spent = Mathf.Max(0f, before - player.GetEitr());
                var result = ability.Execute(context);
                if (!result.Success) return result;
                succeeded = true;
                if (session == null) AbilityEffectEvents.Emit(AbilityEffectKind.Activated, player, SelectedAbilityId);
                cooldowns.Start(SelectedAbilityId, Time.time, settings.Cooldown);
                SuccessfulCastCount++;
                LastEitrSpent = spent;
                if (settings.SkillGain > 0f)
                {
                    if (context.AddExperience(settings.SkillGain)) XpGrantCount++;
                    else logger.LogWarning("Successful ability could not award native skill XP: " + context.AbilityId);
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
                if (!succeeded) EndSession();
            }
        }

        private void BeginSession(IAbilitySession value)
        {
            if (value == null || value.AbilityId != SelectedAbilityId || session != null)
                throw new InvalidOperationException("Invalid ability session transition.");
            session = value;
        }

        private void OnSelectionChanged(Player changed)
        {
            if (changed == player && session != null && session.AbilityId != SelectedAbilityId) EndSession();
        }

        private void FixedUpdate()
        {
            if (session == null) return;
            try
            {
                if (!ValidatePlayer().Success || !Input.SorceryInput.AllowsGameplayInput
                    || !awakening.IsAwakened(player) || SelectedAbilityId != session.AbilityId)
                { EndSession(); return; }
                var result = session.FixedTick(Time.fixedDeltaTime);
                if (result.Success) return;
                EndSession();
                AbilityEffectEvents.Failure(player, SelectedAbilityId, result);
            }
            catch (Exception exception)
            {
                logger?.LogError("Unexpected sustained ability failure: " + exception);
                EndSession();
            }
        }

        private void EndSession(bool interrupted = true)
        {
            var previous = session;
            session = null;
            try
            {
                if (previous is IAbilitySessionEndReason reasonAware) reasonAware.End(interrupted);
                else previous?.End();
                if (previous != null) AbilityEffectEvents.Emit(AbilityEffectKind.Deactivated, player, previous.AbilityId);
            }
            catch (Exception exception) { logger?.LogError("Ability session cleanup failed: " + exception); }
        }

        private void OnDisable() => EndSession();

        private void OnDestroy()
        {
            EndSession();
            if (progression != null) progression.SelectedAbilityChanged -= OnSelectionChanged;
            player = null;
            registry = null;
            skills = null;
            awakening = null;
            logger = null;
            progression = null;
        }
    }
}
