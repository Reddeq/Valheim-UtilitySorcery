using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ReddeqsUtilitySorcery.Abilities
{
    public sealed class AbilityRegistry
    {
        private readonly Dictionary<string, IUtilityAbility> abilities =
            new Dictionary<string, IUtilityAbility>(StringComparer.Ordinal);
        private readonly List<string> order = new List<string>();
        private readonly Action<string> logError;
        public ReadOnlyCollection<string> OrderedIds { get; }

        public AbilityRegistry(Action<string> logError)
        {
            this.logError = logError ?? throw new ArgumentNullException(nameof(logError));
            OrderedIds = order.AsReadOnly();
        }

        public void Register(IUtilityAbility ability)
        {
            if (ability == null) throw new ArgumentNullException(nameof(ability));
            var definition = ability.Definition ?? throw new ArgumentException("Ability definition is required.", nameof(ability));
            if (abilities.ContainsKey(definition.Id))
            {
                var message = "Duplicate Utility Sorcery ability ID: " + definition.Id;
                logError(message);
                throw new InvalidOperationException(message);
            }
            abilities.Add(definition.Id, ability);
            // Explicit registration order, never dictionary enumeration order.
            order.Add(definition.Id);
        }

        public bool TryGet(string id, out IUtilityAbility ability)
        {
            ability = null;
            return id != null && abilities.TryGetValue(id, out ability);
        }

        public string GetNextId(string currentId)
        {
            if (order.Count == 0) return null;
            var index = currentId == null ? -1 : order.IndexOf(currentId);
            return order[(index + 1) % order.Count];
        }
    }
}
