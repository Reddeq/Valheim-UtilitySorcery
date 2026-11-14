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
                // Deserialize is the verified common receive path for new and
                // existing ZDOs. There is no native per-key change event.
                harmony.Patch(AccessTools.Method(typeof(ZDO), "Deserialize", new[]{typeof(ZPackage)}),
                    postfix: new HarmonyMethod(typeof(RecallHooks), nameof(NetworkDataReceived)));
                harmony.Patch(AccessTools.Method(typeof(ZNetScene), "RemoveObjects"),
                    prefix: new HarmonyMethod(typeof(RecallHooks), nameof(KeepLoaded)));
                // Read-only, thread-scoped commit receipt. There is no public event
                // before Changed's callbacks, and those callbacks can move/throw.
                harmony.Patch(AccessTools.Method(typeof(Inventory), "Changed", new[]{typeof(bool),typeof(bool)}),
                    prefix:new HarmonyMethod(typeof(RecallHooks),nameof(InventoryChanging)));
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
            return RecallDropAttempt.Execute(ticket?.State,
                () => ItemDrop.DropItem(source, amount, position, rotation),
                result => RecallService.Current?.Dropped(projectile, source, result),
                () => { if (projectile) RecallWorldTracking.Release(projectile.gameObject); },
                error => RecallService.Current?.Log.LogError("Recall native drop attempt failed; no retry: " + error));
        }
        private static void NetworkDataReceived(ZDO __instance) => RecallVfxNotifications.NetworkDataReceived(__instance);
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
        private static void InventoryChanging(Inventory __instance)
        {
            RecallTransfer.RecordNativeCommit(__instance);
            InventoryQuickThrowExtraction.RecordNativeRemoval(__instance);
        }
        private static void ItemStarted(ItemDrop __instance)
        {
            try
            {
                RecallVfxNotifications.Attach(__instance);
            }
            catch (Exception error) { RecallService.Current?.Log.LogWarning("Recall visual observation failed: " + error); }
        }
    }
}
