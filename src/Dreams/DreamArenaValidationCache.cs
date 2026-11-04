using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Main-thread process memory only. No persisted/client-provided trust flags.
    internal static class DreamArenaValidationCache
    {
        internal const int Capacity = 64;
        internal const double LifetimeSeconds = 300;
        private sealed class Entry { internal string content; internal long validated; }
        private static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        internal static int Count => entries.Count;
        internal static void Clear() => entries.Clear();
        internal static void Validate(DreamRun run)
        {
            var layout = run.layout;
            DreamArenaPlanner.ValidateStructure(layout);
            // Encode covers every serialized layout member and retains the checksum.
            // Compare complete contents on EACH call, including mutable nested lists.
            string content = DreamCodec.Encode(layout);
            string key = run.world + ":" + run.player + ":" + run.id + ":" + run.revision + ":" + run.floor;
            long now = Stopwatch.GetTimestamp();
            if (entries.TryGetValue(key, out var entry) && entry.content == content
                && (now - entry.validated) / (double)Stopwatch.Frequency < LifetimeSeconds)
            { DreamPersistenceMetrics.Reused++; return; }
            DreamArenaPlanner.ValidateGeometry(layout);
            if (!entries.ContainsKey(key) && entries.Count >= Capacity)
            {
                string oldest = null; long timestamp = long.MaxValue;
                foreach (var item in entries) if (item.Value.validated < timestamp) { oldest = item.Key; timestamp = item.Value.validated; }
                entries.Remove(oldest);
            }
            entries[key] = new Entry { content = content, validated = now };
        }
    }
}
