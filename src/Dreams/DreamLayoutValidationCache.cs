using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Exact serialized contents, not object identity or an untrusted saved flag.
    // Mutable layouts must miss the cache, including changes to nested lists.
    internal static class DreamLayoutValidationCache
    {
        internal const int Capacity = 64;
        private static readonly HashSet<string> valid = new HashSet<string>();
        private static readonly Queue<string> order = new Queue<string>();
        internal static int Count => valid.Count;
        internal static bool Contains(string content) => valid.Contains(content);
        internal static void Remember(string content)
        {
            if (!valid.Add(content)) return;
            order.Enqueue(content);
            if (order.Count > Capacity) valid.Remove(order.Dequeue());
        }
        internal static void Clear() { valid.Clear(); order.Clear(); }
    }
}
