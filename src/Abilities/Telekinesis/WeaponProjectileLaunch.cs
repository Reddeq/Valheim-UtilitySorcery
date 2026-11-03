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
    internal sealed class WeaponProjectileLaunch : IDisposable
    {
        internal static bool Ready { get; private set; }
        private readonly Harmony patches = new Harmony(Core.ModConstants.PluginGuid + ".weapon_launch");
        private readonly BepInEx.Logging.ManualLogSource log;
        internal WeaponProjectileLaunch(BepInEx.Logging.ManualLogSource log)
        {
            this.log=log;
            try
            {
                patches.Patch(AccessTools.Method(typeof(Attack), "FireProjectileBurst"),
                    transpiler:new HarmonyMethod(typeof(WeaponProjectileLaunch), nameof(Transpiler)));
                Ready=true;
            }
            catch(Exception error)
            {
                Ready=false;
                try { patches.UnpatchSelf(); } catch(Exception cleanup) { log.LogError("Weapon launch hook rollback failed: " + cleanup); }
                log.LogError("Weapon launch integration unavailable; Impulse and Recall remain inactive; other abilities continue. " + error);
            }
        }
        public void Dispose()
        {
            Ready=false;
            try { patches.UnpatchSelf(); } catch(Exception error) { log.LogError("Weapon launch hook removal failed: " + error); }
        }
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setup = typeof(IProjectile).GetMethod(nameof(IProjectile.Setup));
            var dispatch = typeof(WeaponProjectileLaunch).GetMethod(nameof(SetupWeaponProjectile), BindingFlags.Static | BindingFlags.NonPublic);
            if (code.Count(instruction => instruction.Calls(setup)) != 1)
                throw new InvalidOperationException("Weapon launch requires exactly one native weapon projectile Setup call.");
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
            // Reuse this already validated weapon factory, rather than globally
            // patching IProjectile.Setup. Native errors still propagate unchanged.
            var previous = Dreams.DreamSpawnScope.Begin(Dreams.DreamSpawnScope.Source(owner));
            try
            {
                instance.Setup(owner, velocity, hitNoise, hitData, item, ammo);
                Dreams.DreamSpawnScope.TagRoot(instance as UnityEngine.Component);
            }
            finally { Dreams.DreamSpawnScope.End(previous); }
            if (!(instance is Projectile projectile)) return;
            try { ImpulseService.Current?.TryEnhance(projectile, owner, hitData, item, source); }
            catch (Exception error) { ImpulseService.Current?.Failure(error); }
            try { RecallService.Current?.Observe(projectile, owner, hitData, item, source); }
            catch (Exception error) { RecallService.Current?.Log.LogError("Recall could not observe weapon launch: " + error); }
        }
    }

}
