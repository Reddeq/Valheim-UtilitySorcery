using System;
using ReddeqsUtilitySorcery.Concentration;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Localization;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Clairvoyance
{
    internal sealed class ClairvoyanceAbility : IUtilityAbility, IAbilityCastSettings
    {
        internal static readonly Color RuneTint = new Color(1f, 210f/255f, 120f/255f, 1f);

        public AbilityDefinition Definition { get; } = new AbilityDefinition(
            AbilityIds.Clairvoyance, SorceryLocalizationKeys.Abilities.ClairvoyanceName,
            SorceryLocalizationKeys.Abilities.ClairvoyanceDescription, RuneTint,
            new AbilityParameterDefinition(ModifierIds.Afterimage, SorceryLocalizationKeys.Modifiers.AfterimageName,
                SorceryLocalizationKeys.Modifiers.AfterimageDescription),
            new AbilityParameterDefinition(ModifierIds.CatsEye, SorceryLocalizationKeys.Modifiers.CatsEyeName,
                SorceryLocalizationKeys.Modifiers.CatsEyeDescription));

        public AbilityCastSettings GetCastSettings(AbilityContext context) => new AbilityCastSettings(
            AbilityBalance.Calculate(AbilityIds.Clairvoyance, null, 0, context.SkillLevel).Cost, 0f, 0f);

        public AbilityResult Validate(AbilityContext context)
        {
            if (context.StartSession == null || !Input.SorceryInput.AllowsGameplayInput)
                return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            var values = AbilityBalance.Calculate(AbilityIds.Clairvoyance, null, 0, context.SkillLevel);
            return ConcentrationService.Current?.CanSpend(context.Player, values.Cost + values.Drain * Time.fixedDeltaTime) == true
                ? AbilityResult.Succeeded() : AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
        }

        public AbilityResult Execute(AbilityContext context)
        {
            var continuous = ConcentrationService.Current?.BeginContinuous(context.Player);
            if (continuous == null) return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            var session = new ClairvoyanceSession(context, continuous);
            try { context.StartSession(session); }
            catch { session.End(); throw; }
            AbilityEffectEvents.Emit(AbilityEffectKind.Activated, context.Player, AbilityIds.Clairvoyance);
            return AbilityResult.Succeeded();
        }
    }

    // Local source of truth for anomaly visibility and perception highlights.
    internal sealed class ClairvoyanceSession : IAbilitySession
    {
        private readonly AbilityContext context;
        private IDisposable continuous;
        private float paidSeconds;
        internal ClairvoyanceSession(AbilityContext context, IDisposable continuous)
        { this.context = context; this.continuous = continuous; }

        public string AbilityId => AbilityIds.Clairvoyance;
        public bool CapturesScroll => false;
        internal static bool IsActive(Player player) => player && player == Player.m_localPlayer
            && player.GetComponent<AbilityController>()?.ActiveSession is ClairvoyanceSession session && session.continuous != null;

        public AbilityResult FixedTick(float deltaTime)
        {
            if (continuous == null || !ConcentrationPool.Valid(deltaTime))
                return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            var values = AbilityBalance.Calculate(AbilityIds.Clairvoyance, null, 0, context.SkillLevel);
            if (ConcentrationService.Current?.TrySpend(context.Player, values.Drain * deltaTime) != true)
                return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);
            paidSeconds += deltaTime;
            if (paidSeconds >= 5f)
            {
                paidSeconds -= 5f;
                context.AddExperience(0.5f);
            }
            return AbilityResult.Succeeded();
        }
        public void Scroll(float direction) { }
        public void End()
        {
            continuous?.Dispose();
            continuous = null;
        }
    }
}
