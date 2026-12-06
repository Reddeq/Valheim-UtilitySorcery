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
        private readonly AbilityCooldowns cooldowns = new AbilityCooldowns();
        internal System.Collections.Generic.Dictionary<string, float> SnapshotCooldowns() => cooldowns.Remaining(Time.time);
        internal void RestoreCooldowns(System.Collections.Generic.Dictionary<string, float> remaining) => cooldowns.Restore(remaining, Time.time);
        private Player player;
        private AbilityRegistry registry;
        private SkillService skills;
        private SorceryAwakeningService awakening;
        private ManualLogSource logger;
        private SorceryPersistence progression;
        private IAbilitySession session;
        private readonly SorceryActivityTracker contextActivity = new SorceryActivityTracker();
        private readonly AbilityContextPreviewService contextPreview = new AbilityContextPreviewService();
        internal void NoteContextActivity() => contextActivity.Touch(Time.unscaledTime);
        internal bool ContextActivityAvailable(float duration, bool useActivityTimer)
        {
            if (!player || player != Player.m_localPlayer || player.IsDead() || !PlayerAuthority.IsWorldReady)
            { contextActivity.Reset(); contextPreview.Reset(); return false; }
            var active = contextActivity.IsActive(Time.unscaledTime, duration, session != null, useActivityTimer);
            var allowed = active && ValidatePlayer().Success && awakening.IsAwakened(player)
                && Input.SorceryInput.AllowsAbilityInput;
            if (!allowed) contextPreview.Reset();
            return allowed;
        }
        internal AbilityContextPreview PreviewContext()
        {
            if (registry == null || string.IsNullOrEmpty(SelectedAbilityId) || !registry.TryGet(SelectedAbilityId, out var ability)) return default;
            return contextPreview.Resolve(player, ability, session, cooldowns.IsReady(SelectedAbilityId, Time.time));
        }
        private bool commitOffensiveAim;
        internal bool HasSession => session != null;
        internal IAbilitySession ActiveSession => session;
        internal bool OffensiveAimActive => session is Shift.OffensiveShiftAimSession;
        internal bool OffensiveAimAvailable
        {
            get
            {
                if (!ValidatePlayer().Success || session != null || !awakening.IsAwakened(player)) return false;
                if (SelectedAbilityId != AbilityIds.Shift || !cooldowns.IsReady(AbilityIds.Shift, Time.time)) return false;
                return registry.TryGet(AbilityIds.Shift, out var ability) && ability is Shift.ShiftAbility shift && shift.AimAvailable(player);
            }
        }
        internal float OffensiveAimHoldSeconds => registry.TryGet(AbilityIds.Shift, out var ability) && ability is Shift.ShiftAbility shift ? shift.AimHoldSeconds : 0.25f;
        internal AbilityResult SuspendHeld()
        {
            var state = ValidatePlayer();
            var result = state.Success && session is Telekinesis.TelekinesisSession held
                ? held.Suspend() : AbilityResult.Failed(AbilityFailure.Rejected);
            AbilityEffectEvents.Failure(player, SelectedAbilityId, result);
            return result;
        }
        internal void CancelQuickThrow() { if(session is Telekinesis.QuickThrowSession || session is Telekinesis.InventoryQuickThrowSession)EndSession(); }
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
        internal AbilityResult StartOffensiveAim()
        {
            var state = ValidatePlayer();
            if (!state.Success) return state;
            if (session != null || SelectedAbilityId != AbilityIds.Shift || !cooldowns.IsReady(AbilityIds.Shift, Time.time))
                return AbilityResult.Failed(AbilityFailure.Rejected);
            if (!registry.TryGet(AbilityIds.Shift, out var ability) || !(ability is Shift.ShiftAbility shift))
                return AbilityResult.Failed(AbilityFailure.Rejected);
            try
            {
                var result = shift.StartAim(new AbilityContext(player, skills, AbilityIds.Shift) { StartSession = BeginSession });
                AbilityEffectEvents.Failure(player, SelectedAbilityId, result);
                return result;
            }
            catch (Exception exception)
            {
                logger?.LogError("Offensive Shift aim start failed: " + exception);
                EndSession();
                return AbilityResult.Failed(AbilityFailure.UnexpectedError);
            }
        }
        // Release-to-fire: commit through the normal cast transaction when the last aim
        // resolve had a safe rear point, otherwise cancel with no cost and no cooldown.
        internal void ReleaseOffensiveAim()
        {
            if (!(session is Shift.OffensiveShiftAimSession aim)) return;
            if (!ValidatePlayer().Success || !Input.SorceryInput.AllowsAbilityInput) { EndSession(); return; }
            var commit = aim.HasValidTarget;
            EndSession(false);
            if (commit) CommitOffensiveAim();
            else AbilityEffectEvents.Failure(player, AbilityIds.Shift, AbilityResult.Failed(AbilityFailure.InvalidTarget));
        }
        private void CommitOffensiveAim()
        {
            commitOffensiveAim = true;
            try { UseSelectedAbility(); }
            finally { commitOffensiveAim = false; }
        }
        // Interruption while aiming (attached, cutscene, menu) cancels without committing.
        internal void CancelOffensiveAim()
        {
            if (session is Shift.OffensiveShiftAimSession) EndSession(true);
        }
        internal bool TryCreatureForce(bool pull)
        {
            if (!ValidatePlayer().Success || session != null || SelectedAbilityId != AbilityIds.Telekinesis
                || !awakening.IsAwakened(player)) return false;
            var network = Telekinesis.TelekinesisNetworkManager.Current;
            return network && network.CreatureForce.TryCast(player, skills, pull);
        }
        internal bool CapturesScroll => session?.CapturesScroll == true;
        internal bool CapturesInteraction => session is IAbilityInteractionSession;
        internal void Scroll(float direction)
        {
            if (ValidatePlayer().Success && Input.SorceryInput.AllowsAbilityInput) session?.Scroll(direction);
        }
        // Incapacitation cancels aim/preparation and releases held objects without committing a cast.
        internal void InterruptInput() => EndSession();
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
        internal float LastConcentrationSpent { get; private set; }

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

        private AbilityResult ValidatePlayer(bool combat = false)
        {
            if (!player || player != Player.m_localPlayer)
                return AbilityResult.Failed(AbilityFailure.NoLocalPlayer);
            if (!isActiveAndEnabled || registry == null || !PlayerAuthority.IsLocalOwner(player)
                || !PlayerAuthority.IsWorldReady
                || SorceryUI.GameplayBlocked || OdinRitual.BlocksInput
                || !(combat ? AbilityInputState.CanInteract(player) && !player.InDodge() : AbilityInputState.CanCast(player)))
                return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            return AbilityResult.Succeeded();
        }

        public AbilityResult SelectNextAbility()
        {
            var state = ValidatePlayer();
            if (!state.Success) return state;
            NoteContextActivity();
            if (!progression.Update(player, SorceryProgression.Switch))
                return AbilityResult.Failed(AbilityFailure.NoAbilitySelected);
            return SelectedAbilityId == null
                ? AbilityResult.Failed(AbilityFailure.NoAbilitySelected)
                : AbilityResult.Succeeded();
        }

        public AbilityResult UseSelectedAbility() => CastSelectedAbility(null);

        internal AbilityResult UseGamepadAbility(bool verticalShift = false) => CastSelectedAbility(verticalShift);

        private AbilityResult CastSelectedAbility(bool? verticalShift)
        {
            if (ValidatePlayer().Success) NoteContextActivity();
            var combatAttempt = SelectedAbilityId == AbilityIds.Entanglement && player && player.InAttack();
            var result = UseSelectedAbilityCore(verticalShift);
            if (combatAttempt && !result.Success) logger?.LogInfo("[Entanglement] Combat cast result: " + result.Failure);
            AbilityEffectEvents.Failure(player, SelectedAbilityId, result);
            return result;
        }
        private AbilityResult UseSelectedAbilityCore(bool? verticalShift)
        {
            bool combat = SelectedAbilityId == AbilityIds.Entanglement && player && player.InAttack();
            if (session is Entanglement.EntanglementCombatSession) return AbilityResult.Failed(AbilityFailure.Rejected);
            var state = ValidatePlayer(combat);
            if (!state.Success) return state;
            if (combat && session != null) return AbilityResult.Failed(AbilityFailure.Rejected);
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
            try
            {
                if (!cooldowns.IsReady(SelectedAbilityId, Time.time))
                    return AbilityResult.Failed(AbilityFailure.OnCooldown);
                var context = new AbilityContext(player, skills, ability.Definition.Id)
                {
                    StartSession = BeginSession, OffensiveAimCommit = commitOffensiveAim, VerticalShiftRequested = verticalShift
                };
                var validation = ability.Validate(context);
                if (!validation.Success) return validation;
                var settings = ability is IAbilityCastSettings policy ? policy.GetCastSettings(context) : default;
                var actualCost = settings.ConcentrationCost;
                if (float.IsNaN(actualCost) || float.IsInfinity(actualCost) || actualCost < 0f)
                    return AbilityResult.Failed(AbilityFailure.Rejected);
                if (Concentration.ConcentrationService.Current?.CanSpend(player, actualCost) != true)
                    return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
                // Validation may change state; never execute for a replaced/dead player.
                state = ValidatePlayer(combat);
                if (!state.Success) return state;
                if (!awakening.IsAwakened(player))
                    return AbilityResult.Failed(AbilityFailure.Rejected);
                if (Concentration.ConcentrationService.Current?.TrySpend(player, actualCost) != true)
                    return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
                resourceReserved = actualCost > 0f;
                spent = actualCost;
                var result = ability.Execute(context);
                if (!result.Success) return result;
                succeeded = true;
                if (session == null) AbilityEffectEvents.Emit(AbilityEffectKind.Activated, player, SelectedAbilityId);
                cooldowns.Start(SelectedAbilityId, Time.time, settings.Cooldown);
                SuccessfulCastCount++;
                LastConcentrationSpent = Mathf.Max(0, spent - context.RefundedConcentration);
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
                // Refund only this transaction on rejection.
                if (!succeeded && resourceReserved && PlayerAuthority.IsLocalOwner(player))
                {
                    if (spent > 0f) Concentration.ConcentrationService.Current?.Refund(player, spent);
                }
                if (!succeeded) EndSession();
            }
        }

        private void BeginSession(IAbilitySession value)
        {
            if (value == null || value.AbilityId != SelectedAbilityId || session != null)
                throw new InvalidOperationException("Invalid ability session transition.");
            session = value;
            NoteContextActivity();
        }

        private void OnSelectionChanged(Player changed)
        {
            if (changed != player) return;
            contextPreview.Reset();
            if (session != null && session.AbilityId != SelectedAbilityId) EndSession();
        }

        private void FixedUpdate()
        {
            if (session == null) return;
            try
            {
                bool combat = session is Entanglement.EntanglementCombatSession;
                if (!ValidatePlayer(combat).Success || !(combat ? Input.SorceryInput.AllowsGameplayInput && Application.isFocused : Input.SorceryInput.AllowsAbilityInput)
                    || !awakening.IsAwakened(player) || SelectedAbilityId != session.AbilityId)
                { EndSession(); return; }
                var result = session.FixedTick(Time.fixedDeltaTime);
                if (result.Success)
                {
                    if (session is Entanglement.EntanglementCombatSession transform && transform.Finished) EndSession(false);
                    return;
                }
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
            if (previous != null) NoteContextActivity();
            try
            {
                if (previous is IAbilitySessionEndReason reasonAware) reasonAware.End(interrupted);
                else previous?.End();
                if (previous != null) AbilityEffectEvents.Emit(AbilityEffectKind.Deactivated, player, previous.AbilityId);
            }
            catch (Exception exception) { logger?.LogError("Ability session cleanup failed: " + exception); }
        }

        private void OnDisable() { EndSession(); contextActivity.Reset(); contextPreview.Reset(); }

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
