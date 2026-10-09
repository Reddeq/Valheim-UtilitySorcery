using System;

namespace ReddeqsUtilitySorcery.Abilities
{
    public enum AbilityFailure
    {
        Unspecified,
        None,
        NoLocalPlayer,
        PlayerUnavailable,
        NoAbilitySelected,
        Rejected,
        UnexpectedError,
        InsufficientEitr,
        OnCooldown,
        InvalidTarget,
        RequiresFocus
    }

    public readonly struct AbilityResult
    {
        public bool Success { get; }
        public AbilityFailure Failure { get; }

        private AbilityResult(bool success, AbilityFailure failure)
        {
            Success = success;
            Failure = failure;
        }

        public static AbilityResult Succeeded() => new AbilityResult(true, AbilityFailure.None);

        public static AbilityResult Failed(AbilityFailure failure)
        {
            if (failure == AbilityFailure.None)
                throw new ArgumentException("A failure reason is required.", nameof(failure));
            return new AbilityResult(false, failure);
        }
    }
}
