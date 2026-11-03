using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Abilities
{
    public sealed class AbilityCooldowns
    {
        private readonly Dictionary<string, float> readyAt = new Dictionary<string, float>();
        public bool IsReady(string id, float now) => !readyAt.TryGetValue(id, out var end) || now >= end;
        public void Start(string id, float now, float duration) => readyAt[id] = now + duration;
        internal Dictionary<string, float> Remaining(float now)
        {
            var result = new Dictionary<string, float>();
            foreach (var pair in readyAt) if (pair.Value > now) result.Add(pair.Key, pair.Value - now);
            return result;
        }
        internal void Restore(Dictionary<string, float> remaining, float now)
        {
            readyAt.Clear();
            foreach (var pair in remaining) readyAt.Add(pair.Key, now + pair.Value);
        }
    }
}
