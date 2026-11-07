using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Session-only server grants. Never serialize a combat permission into a save
    // or let AI ownership migration grant it. One latest revision per run.
    internal static class DreamCombatState
    {
        internal readonly struct Grant
        {
            internal readonly int Floor, Revision;
            internal readonly long Sequence;
            internal readonly bool Enabled;
            internal Grant(int floor, int revision, long sequence, bool enabled)
            { Floor=floor; Revision=revision; Sequence=sequence; Enabled=enabled; }
        }
        private static readonly Dictionary<string,Grant> grants = new Dictionary<string,Grant>();
        internal static IEnumerable<KeyValuePair<string,Grant>> Grants => grants;
        internal static void Clear() => grants.Clear();
        internal static bool Apply(string run, int floor, int revision, long sequence, bool enabled)
        {
            if (grants.TryGetValue(run,out var old) && old.Sequence >= sequence) return false;
            grants[run] = new Grant(floor,revision,sequence,enabled); return true;
        }
        internal static bool Enabled(string run, int floor, int revision) => grants.TryGetValue(run,out var grant)
            && grant.Enabled && grant.Floor==floor && grant.Revision==revision;
    }
}
