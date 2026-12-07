using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Concentration;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // Ordinary learned ability; debug commands are separate from the cast path.
    internal sealed class EntanglementAbility : IUtilityAbility, IAbilityCastSettings
    {
        private readonly ManualLogSource log;
        private readonly SorceryPersistence progression;
        internal EntanglementAbility(ManualLogSource log, SorceryPersistence progression)
        { this.log = log; this.progression = progression; }
        private bool Learned(Player player) => progression.IsAwakened(player)
            && progression.LearnedLevel(player, AbilityIds.Entanglement) >= 0;

        public AbilityDefinition Definition { get; } = new AbilityDefinition(
            AbilityIds.Entanglement, SorceryLocalizationKeys.Abilities.EntanglementName,
            SorceryLocalizationKeys.Abilities.EntanglementDescription, new Color(.65f, .85f, 1f));

        private static bool PairedWeapon(Player player)
        {
            var item = player.RightItem;
            return item != null && EntanglementItemPreparation.TryPrepareSwap(item,
                EntanglementDebugOperations.ResolvePrefab, EntanglementDebugOperations.AllowedPrefab, out _);
        }

        public AbilityResult Validate(AbilityContext context)
        {
            if (!Learned(context.Player) || !EntanglementDebugOperations.CanUsePair(context.Player, allowAttack: context.Player.InAttack())
                || !EntanglementItemPreparation.NativeContractAvailable
                || !EntanglementDebugOperations.InventoryContractAvailable
                || context.StartSession == null)
                return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            if (context.Player.InAttack())
            {
                var reason = EntanglementCombatSession.Rejection(context.Player);
                if (reason != null)
                { log.LogInfo("[Entanglement] Combat rejected: " + reason); return AbilityResult.Failed(AbilityFailure.Rejected); }
            }
            if (PairedWeapon(context.Player))
            {
                if (context.Player.LeftItem != null) return AbilityResult.Failed(AbilityFailure.Rejected);
            }
            else if (!EntanglementDebugOperations.CanSelectPair(context.Player))
                return AbilityResult.Failed(AbilityFailure.Rejected);
            return AbilityResult.Succeeded();
        }

        public AbilityCastSettings GetCastSettings(AbilityContext context)
        {
            // Opening a selection session is free; the interaction pays only
            // when it is ready to commit the pair.
            var swap = context.Player.InAttack() || PairedWeapon(context.Player);
            return new AbilityCastSettings(swap
                ? AbilityBalance.Calculate(AbilityIds.Entanglement, null, 0, context.SkillLevel).Cost : 0f,
                0f, swap ? .25f : 0f);
        }

        public AbilityResult Execute(AbilityContext context)
        {
            if (!Learned(context.Player)) return AbilityResult.Failed(AbilityFailure.Rejected);
            Func<bool> enabled = () => Learned(context.Player);
            if (context.Player.InAttack())
            {
                var combat = EntanglementCombatSession.TryCreate(context, log, enabled);
                if (combat == null) return AbilityResult.Failed(AbilityFailure.Rejected);
                try { context.StartSession(combat); }
                catch { combat.End(); throw; }
                return AbilityResult.Succeeded();
            }
            if (PairedWeapon(context.Player))
                return EntanglementDebugOperations.Swap(context.Player, log)
                    ? AbilityResult.Succeeded() : AbilityResult.Failed(AbilityFailure.Rejected);
            var session = new EntanglementSelectionSession(context, log, enabled);
            try { context.StartSession(session); }
            catch { session.End(); throw; }
            return AbilityResult.Succeeded();
        }
    }

    internal sealed class EntanglementSelectionSession : IAbilitySession, IAbilityInteractionSession
    {
        private readonly AbilityContext context;
        private readonly ManualLogSource log;
        private readonly Func<bool> enabled;
        private readonly float expires;
        private ItemDrop first;
        private ItemDrop.ItemData firstData;
        private SurfaceGlowSystem.Handle highlight;
        private bool ended;

        internal EntanglementSelectionSession(AbilityContext context, ManualLogSource log, Func<bool> enabled)
        { this.context = context; this.log = log; this.enabled = enabled; expires = Time.unscaledTime + 30f; }

        public string AbilityId => AbilityIds.Entanglement;
        public bool CapturesScroll => false;
        private bool Available => !ended && enabled() && Time.unscaledTime <= expires
            && EntanglementDebugOperations.CanSelectPair(context.Player)
            && (firstData == null || first && ReferenceEquals(first.m_itemData, firstData)
                && EntanglementDebugOperations.SelectableDrop(context.Player, first, out _));

        public AbilityResult FixedTick(float deltaTime) => Available
            ? AbilityResult.Succeeded() : AbilityResult.Failed(AbilityFailure.PlayerUnavailable);

        public AbilityResult Interact()
        {
            if (!Available) return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            var result = TelekinesisTargeting.Resolve(context.Player, EntanglementDebugOperations.Range, out var target);
            var drop = result.Success && target != null ? target.Body.GetComponent<ItemDrop>() : null;
            if (!EntanglementDebugOperations.SelectableDrop(context.Player, drop, out var secondView) || drop == first)
                return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            if (!first)
            {
                first = drop; firstData = drop.m_itemData;
                try { highlight = SurfaceGlowSystem.Current?.Begin(first.gameObject); }
                catch (Exception error) { log.LogWarning("[Entanglement] Selection highlight unavailable: " + error); }
                // Pending is not a failure effect and does not close the session.
                return AbilityResult.Failed(AbilityFailure.Pending);
            }

            // Validate both snapshots before reserving concentration; Combine
            // repeats authority and reference checks immediately before writes.
            if (!EntanglementItemPreparation.TryPreparePair(firstData, drop.m_itemData,
                EntanglementDebugOperations.AllowedPrefab, out _))
                return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            var cost = AbilityBalance.Calculate(AbilityIds.Entanglement, null, 0, context.SkillLevel).Cost;
            var pool = ConcentrationService.Current;
            if (pool?.TrySpend(context.Player, cost) != true)
                return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
            if (!EntanglementDebugOperations.Solo(context.Player))
            {
                var player = context.Player;
                if (!EntanglementDebugOperations.SelectableDrop(player, first, out var firstView)
                    || !EntanglementPairNetwork.Request(player, firstView, secondView, outcome =>
                    {
                        if (outcome == EntanglementWorldResult.Rejected)
                        {
                            if (PlayerAuthority.IsLocalOwner(player)) pool.Refund(player, cost);
                            log.LogInfo("[Entanglement] Server declined pairing; both world items retained.");
                            AbilityEffectEvents.Failure(player, AbilityId, AbilityResult.Failed(AbilityFailure.Rejected));
                        }
                        else if (outcome == EntanglementWorldResult.Committed)
                        {
                            if (PlayerAuthority.IsLocalOwner(player))
                            {
                                context.AddExperience(.25f);
                                AbilityEffectEvents.Emit(AbilityEffectKind.Activated, player, AbilityId);
                            }
                            log.LogInfo("[Entanglement] Server pair committed; inventory delivery is optional.");
                        }
                        else log.LogWarning("[Entanglement] Pair outcome unknown; inspect world items before retrying. No automatic refund.");
                    }))
                {
                    pool.Refund(player, cost);
                    return AbilityResult.Failed(AbilityFailure.Rejected);
                }
                // The network callback owns the concentration result after
                // submission; closing selection cannot cancel a server write.
                return AbilityResult.Succeeded();
            }
            var committed = false;
            try
            {
                committed = EntanglementDebugOperations.Combine(context.Player, first, drop, log);
                if (!committed) return AbilityResult.Failed(AbilityFailure.Rejected);
                try { context.AddExperience(.25f); }
                catch (Exception error) { log.LogWarning("[Entanglement] Pair committed; XP failed: " + error); }
                AbilityEffectEvents.Emit(AbilityEffectKind.Activated, context.Player, AbilityId);
                return AbilityResult.Succeeded();
            }
            finally
            {
                if (!committed && PlayerAuthority.IsLocalOwner(context.Player)) pool.Refund(context.Player, cost);
            }
        }

        public void Scroll(float direction) { }
        public void End()
        {
            ended = true; first = null; firstData = null;
            highlight?.Dispose(); highlight = null;
        }
    }
}
