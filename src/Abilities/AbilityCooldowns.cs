using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Abilities
{
    public sealed class AbilityCooldowns
    {
        private readonly Dictionary<string, float> readyAt = new Dictionary<string, float>();
        public bool IsReady(string id, float now) => !readyAt.TryGetValue(id, out var end) || now >= end;
        public void Start(string id, float now, float duration) => readyAt[id] = now + duration;
    }
}
