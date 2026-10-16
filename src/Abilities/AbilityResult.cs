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
        RequiresFocus,
        Pending
    }

    public readonly struct AbilityResult
    {
        public bool Success { get; }
        public AbilityFailure Failure { get; }
        public string MessageToken { get; }

        private AbilityResult(bool success, AbilityFailure failure, string messageToken = null)
        {
            Success = success;
            Failure = failure;
            MessageToken = messageToken;
        }

        public static AbilityResult Succeeded() => new AbilityResult(true, AbilityFailure.None);

        public static AbilityResult Failed(AbilityFailure failure, string messageToken = null)
        {
            if (failure == AbilityFailure.None)
                throw new ArgumentException("A failure reason is required.", nameof(failure));
            return new AbilityResult(false, failure, messageToken);
        }
    }
}
