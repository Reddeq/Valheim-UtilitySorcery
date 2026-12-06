using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Pickup and merging expose no veto events. Intercept only active lease objects,
    // including the authoritative RequestOwn RPC and the candidate side of AutoStackItems.
    internal static class TelekinesisItemLocks
    {
        internal static bool Locked(ItemDrop item)
        {
            if(item && item.GetComponent<InventoryQuickThrowFlight>()?.Protects==true)return true;
            if (RecallFlight.Locked(item)) return true;
            var view = item ? item.GetComponent<ZNetView>() : null;
            if (view && view.IsValid() && !Entanglement.EntanglementWorldPairing.ReadyForPickup(item, view.GetZDO())) return true;
            if (item && item.m_itemData.m_stack <= 0) return true;
            return view && view.IsValid() && (view.GetZDO().GetBool(Core.SorceryZdoKeys.Telekinesis.Spent,false)
                ||TelekinesisNetworkManager.Locked(view.GetZDO().m_uid) != null
                || TelekinesisNetworkManager.PendingItem(view.GetZDO().m_uid));
        }
        [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.CanPickup))]
        private static class CanPickup
        {
            private static bool Prefix(ItemDrop __instance, ref bool __result)
            { if (!Locked(__instance)) return true; __result = false; return false; }
        }
        [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.Pickup))]
        private static class Pickup { private static bool Prefix(ItemDrop __instance) => !Locked(__instance); }
        [HarmonyPatch(typeof(ItemDrop), "TimedDestruction")]
        private static class Despawn { private static bool Prefix(ItemDrop __instance) => !Locked(__instance); }
        [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.RemoveOne))]
        private static class RemoveOne
        {
            private static bool Prefix(ItemDrop __instance, ref bool __result)
            { if (!Locked(__instance)) return true; __result = false; return false; }
        }
        [HarmonyPatch(typeof(ItemDrop), "RPC_RequestOwn")]
        private static class RequestOwn { private static bool Prefix(ItemDrop __instance) => !Locked(__instance); }
        [HarmonyPatch(typeof(ItemDrop), "AutoStackItems")]
        private static class AutoStack
        {
            private static bool Prefix(ItemDrop __instance) => !Locked(__instance);
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var count = 0;
                foreach (var instruction in instructions)
                {
                    yield return instruction;
                    if (instruction.operand is System.Reflection.MethodInfo method && method.Name == "GetComponent"
                        && method.IsGenericMethod && method.GetGenericArguments()[0] == typeof(ItemDrop))
                    {
                        yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(TelekinesisItemLocks), nameof(MergeCandidate)));
                        count++;
                    }
                }
                if (count != 1) throw new System.InvalidOperationException("Expected one ItemDrop merge candidate; found " + count);
            }
        }
        private static ItemDrop MergeCandidate(ItemDrop item) => Locked(item) ? null : item;
        [HarmonyPatch(typeof(ItemDrop), "Awake")]
        private static class Loaded
        {
            private static void Prefix(ItemDrop __instance) => InventoryQuickThrowExtraction.InitializeShell(__instance);
            private static void Postfix(ItemDrop __instance) { if (TelekinesisNetworkManager.Current) TelekinesisNetworkManager.Current.CorrectLoadedItem(__instance); }
        }
        [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.Load))]
        private static class Reloaded
        {
            private static void Postfix(ItemDrop __instance) { if (TelekinesisNetworkManager.Current) TelekinesisNetworkManager.Current.CorrectLoadedItem(__instance); }
        }
        [HarmonyPatch(typeof(ItemDrop), "SlowUpdate")]
        private static class SpentDrop
        {
            private static bool Prefix(ItemDrop __instance)
            {
                var view=__instance.GetComponent<ZNetView>();
                if(!view || !view.IsValid() || !view.IsOwner())return true;
                var zdo=view.GetZDO();
                // A world saved/unloaded after expenditure must never resurrect
                // a consumed unit. Active flights retain their physical shell.
                if(!zdo.GetBool(Core.SorceryZdoKeys.Telekinesis.Spent,false)
                    ||TelekinesisNetworkManager.Locked(zdo.m_uid)!=null)return true;
                ZNetScene.instance.Destroy(__instance.gameObject);return false;
            }
        }
        // Native ZDOMan/ClaimOwnership would otherwise steal physics during a live lease.
        // ZDO replication uses SetOwnerInternal and is deliberately left untouched.
        [HarmonyPatch(typeof(ZDO), nameof(ZDO.SetOwner))]
        private static class Ownership
        {
            private static bool Prefix(ZDO __instance, long uid)
            {
                if (Entanglement.EntanglementWorldPairing.JournalLocked(__instance) && __instance.GetOwner() != uid
                    && !Entanglement.EntanglementWorldRecovery.AuthorizedClaim(__instance, uid)) return false;
                if (Entanglement.EntanglementPrepareLease.Read(__instance, out _) && __instance.GetOwner() != uid
                    && !Entanglement.EntanglementPrepareLease.AuthorizedTransfer(__instance, uid)) return false;
                var lease = TelekinesisNetworkManager.Locked(__instance.m_uid);
                return SorceryOwnershipRules.Allow(__instance.GetOwner(), uid, lease != null,
                    TelekinesisNetworkManager.ChangingOwner, RecallLease.ProtectsOwner(__instance));
            }
        }
    }
}
