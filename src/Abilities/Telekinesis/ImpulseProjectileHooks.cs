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
    [HarmonyPatch(typeof(Attack), "FireProjectileBurst")]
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
            if (service == null || !(instance is Projectile projectile)) return;
            try { service.TryEnhance(projectile, owner, hitData, item, source); }
            catch (Exception error) { service.Failure(error); }
        }
    }

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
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
    [HarmonyPatch(typeof(Projectile), "Awake")]
    internal static class ImpulseReplicaCreated
    {
        private static void Postfix(Projectile __instance)
        {
            try { ImpulseService.Current?.Visuals?.Track(__instance); }
            catch (Exception error) { ImpulseService.Current?.Failure(error); }
        }
    }
}
