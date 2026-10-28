using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Optional hooks are installed explicitly, never through global PatchAll.
    internal static class RecallHooks
    {
        private static bool retentionFailureLogged;
        internal static Harmony Install(ManualLogSource log)
        {
            retentionFailureLogged = false;
            var harmony = new Harmony(Core.ModConstants.PluginGuid + ".recall");
            try
            {
                harmony.Patch(AccessTools.Method(typeof(Projectile), "SpawnOnHit"),
                    transpiler: new HarmonyMethod(typeof(RecallHooks), nameof(Transpiler)));
                harmony.Patch(AccessTools.Method(typeof(ItemDrop), "Start"),
                    postfix: new HarmonyMethod(typeof(RecallHooks), nameof(ItemStarted)));
                harmony.Patch(AccessTools.Method(typeof(ZNetScene), "RemoveObjects"),
                    prefix: new HarmonyMethod(typeof(RecallHooks), nameof(KeepLoaded)));
                harmony.Patch(AccessTools.Method(typeof(ZDO), nameof(ZDO.SetOwner)),
                    prefix: new HarmonyMethod(typeof(RecallHooks), nameof(KeepOwner)));
                return harmony;
            }
            catch (Exception error)
            {
                try { harmony.UnpatchSelf(); } catch (Exception cleanup) { log.LogError("Recall rollback failed: " + cleanup); }
                log.LogError("Recall disabled: projectile/item hooks are incompatible; ordinary throws remain available. " + error);
                return null;
            }
        }
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> input)
        {
            var code = input.ToList();
            var drop = typeof(ItemDrop).GetMethod(nameof(ItemDrop.DropItem), new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(Vector3), typeof(Quaternion) });
            if (code.Count(i => i.Calls(drop)) != 1) throw new InvalidOperationException("Recall expected one native item-respawn call in Projectile.SpawnOnHit.");
            foreach (var instruction in code)
            {
                if (!instruction.Calls(drop)) { yield return instruction; continue; }
                instruction.opcode = OpCodes.Ldarg_0; instruction.operand = null;
                yield return instruction;
                yield return new CodeInstruction(OpCodes.Call, typeof(RecallHooks).GetMethod(nameof(Drop), BindingFlags.Static | BindingFlags.NonPublic));
            }
        }
        private static ItemDrop Drop(ItemDrop.ItemData source, int amount, Vector3 position, Quaternion rotation, Projectile projectile)
        {
            var ticket = RecallService.Current?.DropTicket(projectile, source);
            // Reserve before the native call: even a reentrant/failed native callback
            // cannot authorize a second world weapon for this same source unit.
            if (ticket != null && !ticket.State.TryBeginDrop()) return null;
            var result = ItemDrop.DropItem(source, amount, position, rotation);
            try { RecallService.Current?.Dropped(projectile, source, result); }
            catch (Exception error) { RecallService.Current?.Log.LogError("Recall could not track native dropped weapon: " + error); }
            finally { if (projectile) RecallWorldTracking.Release(projectile.gameObject); }
            return result;
        }
        private static void KeepLoaded(List<ZDO> currentNearObjects)
        {
            try { RecallWorldTracking.KeepLoaded(currentNearObjects); }
            catch (Exception error)
            {
                if (retentionFailureLogged) return;
                retentionFailureLogged = true;
                RecallService.Current?.Log.LogError("Recall could not retain distant weapon: " + error);
            }
        }
        private static bool KeepOwner(ZDO __instance, long uid) => RecallRules.CanChangeOwner(__instance.GetOwner(), uid,
            Math.Max(__instance.GetLong(Core.SorceryZdoKeys.Recall.KeepAliveUntil),
                __instance.GetLong(Core.SorceryZdoKeys.Recall.ReturningUntil)), RecallFlight.Now);
        private static void ItemStarted(ItemDrop __instance)
        {
            try
            {
                if (!__instance || __instance.m_itemData == null || !__instance.m_itemData.IsWeapon() || RecallService.Current == null
                    || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
                if (!__instance.GetComponent<RecallItemVfx>()) __instance.gameObject.AddComponent<RecallItemVfx>();
            }
            catch (Exception error) { RecallService.Current?.Log.LogWarning("Recall visual observation failed: " + error); }
        }
    }
}
