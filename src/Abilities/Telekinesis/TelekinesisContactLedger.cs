using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public sealed class TelekinesisContactLedger
    {
        private sealed class Contact
        {
            internal int Count;
            internal float SeparatedAt = float.NegativeInfinity;
        }
        private readonly Dictionary<int, Contact> targets = new Dictionary<int, Contact>();
        private readonly Dictionary<long, int> pairs = new Dictionary<long, int>();
        private readonly Dictionary<long, int> pairCounts = new Dictionary<long, int>();

        public bool Enter(int target, long pair, float now, float separationInterval)
        {
            // Unity reports Enter/Exit for every collider pair on a compound body.
            // Exit carries no contacts/own collider: count all those callbacks per body/other collider.
            if (pairs.ContainsKey(pair)) { pairCounts[pair]++; return false; }
            if (!targets.TryGetValue(target, out var contact)) targets.Add(target, contact = new Contact());
            pairs.Add(pair, target);
            pairCounts.Add(pair, 1);
            var eligible = contact.Count == 0 && now - contact.SeparatedAt >= separationInterval;
            contact.Count++;
            return eligible;
        }

        public void Exit(long pair, float now)
        {
            if (!pairs.TryGetValue(pair, out var target)) return;
            if (--pairCounts[pair] > 0) return;
            pairCounts.Remove(pair);
            pairs.Remove(pair);
            var contact = targets[target];
            if (--contact.Count == 0) contact.SeparatedAt = now;
        }
    }
}
