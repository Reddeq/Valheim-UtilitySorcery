using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities
{
    public sealed class AbilityDefinition
    {
        // Null keeps the configurable default reaction colour; explicit colours belong to the ability.
        public Color? ActivationColor { get; }
        public string Id { get; }
        public string NameToken { get; }
        public string DescriptionToken { get; }
        public IReadOnlyList<AbilityParameterDefinition> Parameters { get; }

        public AbilityDefinition(string id, string nameToken, string descriptionToken, Color activationColor,
            params AbilityParameterDefinition[] parameters) : this(id, nameToken, descriptionToken, parameters)
        { ActivationColor = activationColor; }

        public AbilityDefinition(string id, string nameToken, string descriptionToken, params AbilityParameterDefinition[] parameters)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Trim() != id)
                throw new ArgumentException("A non-empty stable ID without surrounding whitespace is required.", nameof(id));
            if (string.IsNullOrWhiteSpace(nameToken) || !nameToken.StartsWith("$", StringComparison.Ordinal))
                throw new ArgumentException("A localization token is required.", nameof(nameToken));
            if (string.IsNullOrWhiteSpace(descriptionToken) || !descriptionToken.StartsWith("$", StringComparison.Ordinal))
                throw new ArgumentException("A localization token is required.", nameof(descriptionToken));
            Parameters = Array.AsReadOnly(parameters ?? Array.Empty<AbilityParameterDefinition>());
            Id = id;
            NameToken = nameToken;
            DescriptionToken = descriptionToken;
        }
    }
}
