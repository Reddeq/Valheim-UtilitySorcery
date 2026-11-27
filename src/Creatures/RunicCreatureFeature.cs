using System;

namespace ReddeqsUtilitySorcery.Creatures
{
    // Standalone sorcery temporarily has no custom creatures. This is a
    // development gate, not a user setting: old configs cannot enable it.
    internal static class RunicCreatureFeature
    {
        internal static bool Enabled => false;

        internal static bool ShouldPatch(Type type) => Enabled
            || type.Namespace != typeof(RunicCreatureFeature).Namespace;
    }
}
