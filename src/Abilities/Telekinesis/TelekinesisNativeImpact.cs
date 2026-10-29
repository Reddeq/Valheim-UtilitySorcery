using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // No native event separates outgoing collision damage from self damage/VFX. Keep the
    // original handler and route its two Damage calls only for bodies in an active throw.
    [HarmonyPatch(typeof(ImpactEffect), nameof(ImpactEffect.OnCollisionEnter))]
    internal static class TelekinesisNativeImpact
    {
        private static bool Prefix(ImpactEffect __instance, Collision info)
        {
            var body = __instance.GetComponent<Rigidbody>();
            var preparingView=body?body.GetComponent<ZNetView>():null;
            var preparing=preparingView&&preparingView.IsValid()?TelekinesisNetworkManager.Locked(preparingView.GetZDO().m_uid):null;
            // Preparation must not cause native self/outgoing impact damage. This
            // is the same reserved body on observers, never a global physics veto.
            if(preparing?.Quick==true&&preparing.Phase==TelekinesisPhase.Preparing)return false;
            var flight = TelekinesisImpactHandler.Find(body);
            // Resolve our outgoing hit before native self damage can destroy the projectile.
            if (flight) flight.NativeCollision(body, info);
            // Some consumables have vanilla destroy-on-hit effects. A thrown ItemDrop may
            // be consumed only by confirmed damage, never that random native destruction.
            var view = body ? body.GetComponentInParent<ZNetView>() : null;
            var lease = view && view.IsValid() ? TelekinesisNetworkManager.Locked(view.GetZDO().m_uid) : null;
            return (!flight || !flight.IsItem) && (lease == null || !lease.Item)
                && (!view || !view.IsValid() || !TelekinesisNetworkManager.PendingItem(view.GetZDO().m_uid));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var damage = AccessTools.Method(typeof(IDestructible), nameof(IDestructible.Damage));
            var replacement = AccessTools.Method(typeof(TelekinesisNativeImpact), nameof(Dispatch));
            var count = 0;
            foreach (var instruction in instructions)
            {
                if (!instruction.Calls(damage)) { yield return instruction; continue; }
                // Retain original labels/exception metadata on the new first instruction.
                instruction.opcode = OpCodes.Ldarg_0;
                instruction.operand = null;
                count++;
                yield return instruction;
                yield return new CodeInstruction(OpCodes.Call, replacement);
            }
            if (count != 2) throw new System.InvalidOperationException("Telekinesis expected two ImpactEffect damage calls; got " + count);
        }

        private static void Dispatch(IDestructible recipient, HitData hit, ImpactEffect source)
        {
            var body = source.GetComponent<Rigidbody>();
            var flight = TelekinesisImpactHandler.Find(body);
            if (flight && !ReferenceEquals(recipient, source.GetComponent<IDestructible>())) return;
            var view = body ? body.GetComponentInParent<ZNetView>() : null;
            var lease = view && view.IsValid() ? TelekinesisNetworkManager.Locked(view.GetZDO().m_uid) : null;
            var target = recipient as Component;
            if (lease != null && target)
            {
                // Remote observers also see the lease, so duplicate native outgoing damage
                // cannot resume during a transfer or while an item receipt is pending.
                if (lease.Phase != TelekinesisPhase.Held && !ReferenceEquals(recipient, source.GetComponent<IDestructible>())) return;
                if (!TelekinesisPermissions.Allowed(lease.PlayerId, hit.m_point, target.transform.position, 0, true)) return;
                if (target is Player victim)
                {
                    var casterObject = ZNetScene.instance.FindInstance(lease.Character);
                    var caster = casterObject ? casterObject.GetComponent<Player>() : null;
                    if (!caster || !caster.IsPVPEnabled() || !victim.IsPVPEnabled() || caster == victim) return;
                }
                else if (!ReferenceEquals(recipient, source.GetComponent<IDestructible>())
                    && !TelekinesisDamagePolicy.PermittedPrefab(target.gameObject, TelekinesisNetworkManager.Current.Config)) return;
            }
            // Self damage keeps vanilla resistances, health, TreeLog destruction and resource spawning.
            recipient.Damage(hit);
        }
    }
}
