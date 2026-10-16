using System;

namespace ReddeqsUtilitySorcery.Abilities
{
    public sealed class AbilityParameterDefinition
    {
        public string Id { get; }
        public string NameToken { get; }
        public string DescriptionToken { get; }
        public AbilityParameterDefinition(string id, string nameToken, string descriptionToken = null)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(nameToken) || !nameToken.StartsWith("$"))
                throw new ArgumentException("A stable parameter ID and localization token are required.");
            Id = id;
            NameToken = nameToken;
            DescriptionToken = descriptionToken;
        }
    }
}
