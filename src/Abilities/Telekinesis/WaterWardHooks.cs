using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Ward is optional: keep its Harmony owner separate so a changed game method
    // cannot stop the rest of the mod from initializing.
    internal static class WaterWardHooks
    {
        private static Harmony harmony;
        internal static bool Ready { get; private set; }

        internal static MethodInfo[] ResolveTargets()
        {
            var hash = AccessTools.Method(typeof(SEMan), "Internal_AddStatusEffect",
                new[] { typeof(int), typeof(bool), typeof(int), typeof(float), typeof(short) });
            var effect = AccessTools.Method(typeof(SEMan), nameof(SEMan.AddStatusEffect),
                new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) });
            var load = AccessTools.Method(typeof(Player), nameof(Player.Load));
            if (hash?.ReturnType != typeof(StatusEffect) || effect?.ReturnType != typeof(StatusEffect) || load == null)
                throw new MissingMethodException("Water Ward requires the native Wet and Player.Load entry points.");
            return new[] { hash, effect, load };
        }

        internal static void Install(ManualLogSource log)
        {
            Uninstall(log);
            try
            {
                var targets = ResolveTargets(); // Validate all targets before applying any patch.
                harmony = new Harmony(ModConstants.PluginGuid + ".waterward");
                harmony.Patch(targets[0], prefix: new HarmonyMethod(AccessTools.Method(typeof(WetByHash), nameof(WetByHash.Prefix))));
                harmony.Patch(targets[1], prefix: new HarmonyMethod(AccessTools.Method(typeof(WetByEffect), nameof(WetByEffect.Prefix))));
                harmony.Patch(targets[2], prefix: new HarmonyMethod(AccessTools.Method(typeof(WaterWardLoad), nameof(WaterWardLoad.Prefix))),
                    finalizer: new HarmonyMethod(AccessTools.Method(typeof(WaterWardLoad), nameof(WaterWardLoad.Finalizer))));
                Ready = true;
            }
            catch (Exception error)
            {
                Uninstall(log);
                log?.LogWarning("Water Ward is unavailable; other abilities remain operational: " + error);
            }
        }

        internal static void Uninstall(ManualLogSource log)
        {
            // Even a partially installed hook must be inert before unpatching.
            Ready = false;
            var previous = harmony;
            harmony = null;
            try { previous?.UnpatchSelf(); }
            catch (Exception error) { log?.LogWarning("Water Ward hook cleanup failed: " + error); }
        }
    }

    // The owner-side implementation also receives RPCs that bypass the public int overload.
    // No HarmonyPatch attributes: excluded from assembly-wide discovery.
    internal static class WetByHash
    {
        internal static bool Prefix(SEMan __instance, int __0, ref StatusEffect __result) =>
            WaterWard.Allow(__instance, __0, ref __result);
    }

    internal static class WetByEffect
    {
        internal static bool Prefix(SEMan __instance, StatusEffect __0, ref StatusEffect __result) =>
            !WaterWardHooks.Ready || !__0 || WaterWard.Allow(__instance, __0.NameHash(), ref __result);
    }

    internal static class WaterWardLoad
    {
        internal static void Prefix(Player __instance)
        { if (WaterWardHooks.Ready) WaterWard.Current?.BeginLoad(__instance); }

        internal static Exception Finalizer(Player __instance, Exception __exception)
        {
            if (WaterWardHooks.Ready) WaterWard.Current?.EndLoad(__instance, __exception == null);
            return __exception;
        }
    }
}
