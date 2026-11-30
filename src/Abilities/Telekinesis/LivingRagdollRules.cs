using System;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class LivingRagdollRules
    {
        internal const float Duration = 1.5f, MaxVisualOffset = 1.5f;
        internal static string Prefab(string name)
        {
            switch (name)
            {
                case "Greyling": return "Greyling_ragdoll";
                case "Greydwarf": return "Greydwarf_ragdoll";
                case "Greydwarf_Elite": return "Greydwarf_elite_ragdoll";
                case "Greydwarf_Shaman": return "Greydwarf_Shaman_ragdoll";
                default: return null;
            }
        }
        internal static bool CanRun(bool enabled, bool server, bool dedicated, int peers) =>
            enabled && server && !dedicated && peers == 0;
        internal static float LaunchSpeed(float travel) => !TelekinesisBalance.Finite(travel) || travel <= 0
            ? 0 : Math.Min(CreatureForceRules.Speed, travel * 2.2f);
    }
}
