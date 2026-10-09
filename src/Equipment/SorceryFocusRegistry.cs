using System;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Equipment
{
    public sealed class SorceryFocusRegistry
    {
        private readonly Dictionary<string, Func<SorceryFocusStats>> definitions =
            new Dictionary<string, Func<SorceryFocusStats>>(StringComparer.Ordinal);

        private readonly Dictionary<string, SorceryFocusVisualDefinition> visuals =
            new Dictionary<string, SorceryFocusVisualDefinition>(StringComparer.Ordinal);

        public void Register(string prefabId, Func<SorceryFocusStats> stats) => Register(prefabId, stats, null);

        public void Register(string prefabId, Func<SorceryFocusStats> stats, SorceryFocusVisualDefinition visual)
        {
            if (string.IsNullOrWhiteSpace(prefabId)) throw new ArgumentException("A stable prefab ID is required.", nameof(prefabId));
            if (stats == null) throw new ArgumentNullException(nameof(stats));
            if (definitions.ContainsKey(prefabId)) throw new ArgumentException("Duplicate Focus ID: " + prefabId);
            definitions.Add(prefabId, stats);
            if (visual != null) visuals.Add(prefabId, visual);
        }

        public bool Contains(string prefabId) => prefabId != null && definitions.ContainsKey(prefabId);

        public bool TryGetVisual(string prefabId, out SorceryFocusVisualDefinition visual)
        {
            visual = null;
            return prefabId != null && visuals.TryGetValue(prefabId, out visual);
        }

        public bool TryGetStats(string prefabId, out SorceryFocusStats stats)
        {
            if (prefabId != null && definitions.TryGetValue(prefabId, out var definition))
            {
                stats = definition();
                return true;
            }
            stats = default;
            return false;
        }
    }
}
