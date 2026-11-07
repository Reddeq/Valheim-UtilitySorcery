using HarmonyLib;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities.Shift;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    public static class ShiftEffectsValidation
    {
        public static bool Accept(long sender, long owner, Vector3 origin, Vector3 destination, Vector3 character, float range)
        {
            if (!ShiftSoundValidation.Accept(sender, owner, origin, character, range)
                || !ShiftSoundValidation.Accept(sender, owner, destination, character, range)) return false;
            // Cosmetic bound only: account for float round-off, without changing
            // the authoritative destination validation performed by Shift.
            var x = destination.x - origin.x;
            var y = destination.y - origin.y;
            var z = destination.z - origin.z;
            var limit = range + 0.1f;
            return x * x + y * y + z * z <= limit * limit;
        }
    }

    [DisallowMultipleComponent]
    internal sealed class ShiftEffectsEmitter : MonoBehaviour
    {
        internal static ShiftEffectsSystem System { get; set; }
        private ZNetView view;
        private Player player;
        private bool registered;

        internal static ShiftEffectsEmitter Attach(Player player)
        {
            if (System == null || !player) return null;
            var view = player.GetComponent<ZNetView>();
            if (!view || !view.IsValid()) return null; // Menu preview has no effects RPC.
            var emitter = player.GetComponent<ShiftEffectsEmitter>();
            if (!emitter) emitter = player.gameObject.AddComponent<ShiftEffectsEmitter>();
            if (!emitter.registered)
            {
                emitter.view = view;
                emitter.player = player;
                // Retain the original sound event's ID and single-position signature.
                try
                {
                    view.Register<Vector3>(SorceryRpcIds.Shift.Sound, emitter.ReceiveSound);
                    view.Register<Vector3, Vector3>(SorceryRpcIds.Shift.Effects, emitter.Receive);
                    view.Register<Vector3, Vector3, bool>(SorceryRpcIds.DefensiveShift.Effects, emitter.ReceiveDefensive);
                    emitter.registered = true;
                }
                catch
                {
                    // Partial registration must not leave a callback that prevents retry.
                    emitter.Detach();
                    throw;
                }
            }
            return emitter;
        }

        internal void Broadcast(Vector3 origin, Vector3 destination, bool arrivalSound = false)
        {
            if (registered && view && view.IsValid() && view.IsOwner())
            {
                // Native Everybody includes local delivery. Do not also play directly.
                view.InvokeRPC(ZNetView.Everybody, SorceryRpcIds.Shift.Effects, origin, destination);
                // Vertical ascent reuses the existing validated sound event for
                // arrival, preserving ordinary Shift and both RPC signatures.
                if (arrivalSound) view.InvokeRPC(ZNetView.Everybody, SorceryRpcIds.Shift.Sound, destination);
            }
        }

        private void Receive(long sender, Vector3 origin, Vector3 destination)
        {
            if (System == null || !registered || !view || !view.IsValid()) return;
            var zdo = view.GetZDO();
            if (!ShiftEffectsValidation.Accept(sender, zdo.GetOwner(), origin, destination, zdo.GetPosition(),
                System.MaximumShiftRange)) return;
            System.Play(player, origin, destination);
        }
        internal void BroadcastDefensive(Vector3 origin, Vector3 destination, bool passive)
        {
            if (registered && view && view.IsValid() && view.IsOwner())
                view.InvokeRPC(ZNetView.Everybody, SorceryRpcIds.DefensiveShift.Effects, origin, destination, passive);
        }
        private void ReceiveDefensive(long sender, Vector3 origin, Vector3 destination, bool passive)
        {
            if (System == null || !registered || !view || !view.IsValid()) return;
            var zdo = view.GetZDO();
            if (ShiftEffectsValidation.Accept(sender, zdo.GetOwner(), origin, destination, zdo.GetPosition(), System.MaximumDefensiveRange))
                System.PlayDefensive(player, origin, destination, passive);
        }

        private void ReceiveSound(long sender, Vector3 origin)
        {
            if (System == null || !registered || !view || !view.IsValid()) return;
            var zdo = view.GetZDO();
            if (ShiftSoundValidation.Accept(sender, zdo.GetOwner(), origin, zdo.GetPosition(), System.MaximumShiftRange))
                System.PlaySound(origin);
        }

        internal void Detach()
        {
            if (view)
            {
                view.Unregister(SorceryRpcIds.Shift.Sound);
                view.Unregister(SorceryRpcIds.Shift.Effects);
                view.Unregister(SorceryRpcIds.DefensiveShift.Effects);
            }
            registered = false;
            view = null;
            player = null;
        }
        private void OnDestroy() => Detach();

        // No public player-created hook exists. Reuse the existing narrow hook
        // and Harmony registration pass; no additional patches or Update polling.
        [HarmonyPatch(typeof(Player), "Start")]
        private static class PlayerLifecycle
        {
            private static void Postfix(Player __instance) => System?.AttachPlayer(__instance);
        }
    }
}
