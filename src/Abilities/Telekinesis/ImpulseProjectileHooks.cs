using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class ImpulseRepeatSetup
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Projectile __instance, out ImpulseService.RepeatSetup __state)
        {
            __state = null;
            try { __state = ImpulseService.CaptureRepeat(__instance); }
            catch (Exception error) { ImpulseService.Current?.Failure(error); }
        }
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Projectile __instance, ImpulseService.RepeatSetup __state)
        {
            try { ImpulseService.RestoreRepeat(__instance, __state); }
            catch (Exception error) { ImpulseService.Current?.Failure(error); }
        }
    }

    // Remote replicas never execute Setup. Index their lifecycle once for bounded VFX
    // observation; native ZSyncTransform remains solely responsible for their movement.
    internal static class ImpulseReplicaCreated
    {
        private static void Postfix(Projectile __instance)
        {
            try { ImpulseService.Current?.Visuals?.Track(__instance); }
            catch (Exception error) { ImpulseService.Current?.Failure(error); }
        }
    }

    // Deliberately no HarmonyPatch attributes on the three classes above: the
    // assembly-wide PatchAll must never discover this optional feature's patches.
    internal static class ImpulsePatchInstaller
    {
        internal static Harmony Install(BepInEx.Logging.ManualLogSource log)
        {
            var harmony = new Harmony(Core.ModConstants.PluginGuid + ".impulse");
            try
            {
                harmony.Patch(AccessTools.Method(typeof(Projectile), nameof(Projectile.Setup)),
                    prefix: new HarmonyMethod(typeof(ImpulseRepeatSetup), "Prefix") { priority = Priority.First },
                    postfix: new HarmonyMethod(typeof(ImpulseRepeatSetup), "Postfix") { priority = Priority.Last });
                harmony.Patch(AccessTools.Method(typeof(Projectile), "Awake"),
                    postfix: new HarmonyMethod(typeof(ImpulseReplicaCreated), "Postfix"));

                return harmony;
            }
            catch (Exception error)
            {
                try { harmony.UnpatchSelf(); }
                catch (Exception cleanup) { log.LogError("Impulse patch rollback failed: " + cleanup); }
                log.LogError("Impulse disabled: optional Setup/Awake hooks could not be installed. "
                    + "Check Valheim version and other projectile patches. "
                    + "Shift, Telekinesis and other Utility Sorcery systems remain available. " + error);
                return null;
            }
        }
    }
}
