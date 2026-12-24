using System;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // The owner-side implementation also receives RPCs that bypass the public int overload.
    [HarmonyPatch(typeof(SEMan), "Internal_AddStatusEffect",
        new[] { typeof(int), typeof(bool), typeof(int), typeof(float), typeof(short) })]
    internal static class WetByHash
    {
        private static bool Prefix(SEMan __instance, int __0, ref StatusEffect __result) =>
            WaterWard.Allow(__instance, __0, ref __result);
    }

    [HarmonyPatch(typeof(SEMan), nameof(SEMan.AddStatusEffect),
        new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) })]
    internal static class WetByEffect
    {
        private static bool Prefix(SEMan __instance, StatusEffect __0, ref StatusEffect __result) =>
            !__0 || WaterWard.Allow(__instance, __0.NameHash(), ref __result);
    }

    [HarmonyPatch(typeof(Player), nameof(Player.Load))]
    internal static class WaterWardLoad
    {
        private static void Prefix(Player __instance) => WaterWard.Current?.BeginLoad(__instance);

        private static Exception Finalizer(Player __instance, Exception __exception)
        {
            WaterWard.Current?.EndLoad(__instance, __exception == null);
            return __exception;
        }
    }
}
