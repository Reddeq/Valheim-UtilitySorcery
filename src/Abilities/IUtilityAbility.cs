namespace ReddeqsUtilitySorcery.Abilities
{
    public interface IUtilityAbility
    {
        AbilityDefinition Definition { get; }
        AbilityResult Validate(AbilityContext context);
        AbilityResult Execute(AbilityContext context);
    }
}
