namespace ReddeqsUtilitySorcery.Abilities
{
    public interface IAbilityInteractionSession
    {
        AbilityResult Interact();
    }

    // Optional reason-aware cleanup preserves End() compatibility for existing sessions.
    public interface IAbilitySessionEndReason
    {
        void End(bool interrupted);
    }

    // Optional lifetime for toggle abilities; instant abilities keep their existing contract.
    public interface IAbilitySession
    {
        string AbilityId { get; }
        bool CapturesScroll { get; }
        AbilityResult FixedTick(float deltaTime);
        void Scroll(float direction);
        void End();
    }
}
