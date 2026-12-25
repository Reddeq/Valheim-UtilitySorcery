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
        private readonly Dictionary<long,int> deferred = new Dictionary<long,int>();

        // Speculative Enter has not earned a contact or damage budget. Remember
        // only which pairs need Stay rechecks; never count Stay as another Enter.
        public bool Defer(long pair)
        {
            var first=!deferred.TryGetValue(pair,out var count);
            deferred[pair]=count+1;return first;
        }
        public bool IsDeferred(long pair) => deferred.ContainsKey(pair);
        public bool EnterDeferred(int target,long pair,float now,float separationInterval)
        {
            if(!deferred.TryGetValue(pair,out var count))return false;
            deferred.Remove(pair);
            var eligible=Enter(target,pair,now,separationInterval);
            // Keep exactly one count per native Enter even for compound shapes;
            // Stay callbacks themselves never create or increment a contact.
            for(var i=1;i<count;i++)Enter(target,pair,now,separationInterval);
            return eligible;
        }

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
            // A body/other-collider group may contain both active and deferred
            // own shapes. Remain in contact until *all* native Exit events arrive.
            if(deferred.TryGetValue(pair,out var pending))
            {
                if(pending>1)deferred[pair]=pending-1;else deferred.Remove(pair);
                return;
            }
            if (!pairs.TryGetValue(pair, out var target)) return;
            if (--pairCounts[pair] > 0) return;
            pairCounts.Remove(pair);
            pairs.Remove(pair);
            var contact = targets[target];
            if (--contact.Count == 0) contact.SeparatedAt = now;
        }
    }
}
