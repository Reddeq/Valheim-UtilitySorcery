using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // No public/Jotunn event identifies a direct weapon launch. Patch ONLY the one
    // IProjectile.Setup call in FireProjectileBurst, after ammo/skill/SE modifiers.
    // Unlike a broad Setup postfix, this proves provenance and cannot boost secondary
    // spawns, explosions, turrets, VFX or Telekinesis throws sharing the same owner/item.
    internal static class ImpulseWeaponLaunch
    {
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setup = typeof(IProjectile).GetMethod(nameof(IProjectile.Setup));
            var dispatch = typeof(ImpulseWeaponLaunch).GetMethod(nameof(SetupWeaponProjectile), BindingFlags.Static | BindingFlags.NonPublic);
            if (code.Count(instruction => instruction.Calls(setup)) != 1)
                throw new InvalidOperationException("Impulse requires exactly one native weapon projectile Setup call.");
            foreach (var instruction in code)
            {
                if (!instruction.Calls(setup)) { yield return instruction; continue; }
                // Keep branch labels/exception metadata at the beginning of replacement.
                instruction.opcode = OpCodes.Ldarg_0;
                instruction.operand = null;
                yield return instruction;
                yield return new CodeInstruction(OpCodes.Call, dispatch);
            }
        }

        private static void SetupWeaponProjectile(IProjectile instance, Character owner, UnityEngine.Vector3 velocity,
            float hitNoise, HitData hitData, ItemDrop.ItemData item, ItemDrop.ItemData ammo, Attack source)
        {
            // Always run vanilla initialization and every other mod's Setup patch first.
            // Do not catch native weapon errors as if they were Impulse failures.
            instance.Setup(owner, velocity, hitNoise, hitData, item, ammo);
            var service = ImpulseService.Current;
            if (!(instance is Projectile projectile)) return;
            try { service?.TryEnhance(projectile, owner, hitData, item, source); }
            catch (Exception error) { service?.Failure(error); }
            try { RecallService.Current?.Observe(projectile, owner, hitData, item, source); }
            catch (Exception error) { RecallService.Current?.Log.LogError("Recall could not observe weapon launch: " + error); }
        }
    }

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
                // Install the version-sensitive transpiler last. Any failure rolls
                // back only this owner's hooks, leaving all other mod patches intact.
                harmony.Patch(AccessTools.Method(typeof(Attack), "FireProjectileBurst"),
                    transpiler: new HarmonyMethod(typeof(ImpulseWeaponLaunch), "Transpiler"));
                return harmony;
            }
            catch (Exception error)
            {
                try { harmony.UnpatchSelf(); }
                catch (Exception cleanup) { log.LogError("Impulse patch rollback failed: " + cleanup); }
                log.LogError("Impulse disabled: optional projectile hooks could not be installed. "
                    + "Check Valheim version and other FireProjectileBurst/Setup transpilers. "
                    + "Shift, Telekinesis and other Utility Sorcery systems remain available. " + error);
                return null;
            }
        }
    }
}
