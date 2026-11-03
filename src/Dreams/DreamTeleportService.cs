using System;
using HarmonyLib;
using UnityEngine;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Abilities;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamTeleportService
    {
        // Valheim exposes no cancel/retarget operation. Only Dream transitions use
        // these cached accessors; all movement still runs through Player.TeleportTo.
        private static readonly AccessTools.FieldRef<Player, bool> teleporting = AccessTools.FieldRefAccess<Player, bool>("m_teleporting");
        private static readonly AccessTools.FieldRef<Player, float> timer = AccessTools.FieldRefAccess<Player, float>("m_teleportTimer");
        private static readonly AccessTools.FieldRef<Player, float> cooldown = AccessTools.FieldRefAccess<Player, float>("m_teleportCooldown");
        internal Player Player;
        internal bool Protected, InFlight, ToRoom;
        internal Vector3 Target;
        internal ZDOID Room;
        internal float Deadline;
        private bool oldGravity;
        private RigidbodyConstraints oldConstraints;
        private Rigidbody body;
        private AbilityController abilities;
        private bool abilitiesEnabled;
        private float nextReadyCheck;
        private bool lastReady;
        internal void Protect(Player player)
        {
            if (Protected && Player == player) return;
            if (Protected) Release();
            Player = player;
            body = player.GetComponent<Rigidbody>();
            oldGravity = body.useGravity;
            oldConstraints = body.constraints;
            body.constraints = RigidbodyConstraints.FreezeAll;
            Protected = true;
            body.useGravity = false;
            body.linearVelocity = Vector3.zero;
            player.StopMovement();
            // Native DropItem has no teleport guard. Close/cancel inventory crafting
            // before switching its contents; the transition hooks prevent reopening.
            if (InventoryGui.instance && InventoryGui.IsVisible()) InventoryGui.instance.Hide();
            HoldAbilities();
            Abilities.Telekinesis.SuspensionService.Current?.ReleaseForTransition(player);
            Abilities.Telekinesis.RecallWorldTracking.ReleaseForTransition(player);
            foreach (var flight in UnityEngine.Object.FindObjectsByType<Abilities.Telekinesis.RecallFlight>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (flight.Owner == player) flight.Cancel();
        }
        internal bool Begin(Player player, Vector3 target, Quaternion rotation, ZDOID room, bool toRoom, float timeout)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return false;
            Protect(player);
            Target = target;
            Room = room;
            ToRoom = toRoom;
            Deadline = Time.realtimeSinceStartup + timeout;
            nextReadyCheck = 0; lastReady = false;
            // Never release physics between a timed-out entry and its return.
            teleporting(player) = false;
            cooldown(player) = 2f;
            if (!player.TeleportTo(target, rotation, true)) return false;
            InFlight = true;
            return true;
        }
        internal bool Ready()
        {
            if (Time.realtimeSinceStartup < nextReadyCheck) return lastReady;
            nextReadyCheck = Time.realtimeSinceStartup + 0.2f;
            return lastReady = CheckReadiness();
        }
        private bool CheckReadiness()
        {
            if (!Player || !ZNetScene.instance || !ZNetScene.instance.IsAreaReady(Target)) return false;
            if (ToRoom)
            {
                var instance = ZNetScene.instance.FindInstance(Room);
                var room = instance ? instance.GetComponent<DreamRoom>() : null;
                if (!room || !room.Ready) return false;
                if (!string.IsNullOrEmpty(room.Data.GetString(DreamFloorManager.RunTag, "")) && !room.Data.GetBool(DreamFloorManager.CompleteTag, false)) return false;
                foreach (var collider in instance.GetComponentsInChildren<Collider>())
                    if (!collider.enabled || !collider.gameObject.activeInHierarchy) return false;
                if (!Physics.Raycast(Target + Vector3.up, Vector3.down, out var hit, 3f,
                    LayerMask.GetMask("piece"), QueryTriggerInteraction.Ignore)) return false;
                if (hit.collider.GetComponentInParent<DreamRoom>() != room || hit.normal.y < 0.7f) return false;
                // Vanilla interiors can contain local-only colliders below a location
                // proxy. ZDO scans cannot see those; reject overlaps on the loaded client.
                var size = room.Data.GetFloat(SorceryZdoKeys.Dream.Size, 16);
                foreach (var overlap in Physics.OverlapBox(instance.transform.position + Vector3.up * 2,
                    new Vector3(size / 2 + 0.2f, 2.5f, size / 2 + 0.2f), Quaternion.identity,
                    LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain"), QueryTriggerInteraction.Ignore))
                    if (overlap.GetComponentInParent<DreamRoom>() != room && !overlap.GetComponentInParent<Character>())
                    {
                        var owned = overlap.GetComponentInParent<ZNetView>();
                        if (!owned || !owned.IsValid() || string.IsNullOrEmpty(room.Data.GetString(DreamFloorManager.RunTag, ""))
                            || owned.GetZDO().GetString(DreamFloorManager.RunTag, "") != room.Data.GetString(DreamFloorManager.RunTag, "")) return false;
                    }
                return Clear(Target);
            }
            return SafeSurface(Target, out var safe) && Vector3.Distance(Target, safe) < 0.3f;
        }
        internal static bool SafeSurface(Vector3 near, out Vector3 safe)
        {
            safe = near;
            if (!ZNetScene.instance || !ZNetScene.instance.IsAreaReady(near)) return false;
            if (!Physics.Raycast(near + Vector3.up * 3, Vector3.down, out var hit, 8f,
                LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain"), QueryTriggerInteraction.Ignore)
                || hit.normal.y < 0.7f || hit.collider.GetComponentInParent<Character>() || hit.rigidbody) return false;
            safe = hit.point + Vector3.up * 0.15f;
            return Clear(safe);
        }
        private static bool Clear(Vector3 point) => !Physics.CheckCapsule(point + Vector3.up * 0.5f, point + Vector3.up * 1.7f,
            0.35f, LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain"), QueryTriggerInteraction.Ignore);
        internal void Tick()
        {
            if (Protected) HoldAbilities();
            if (Protected && body && !InFlight) body.linearVelocity = Vector3.zero;
        }
        private void HoldAbilities()
        {
            if (abilities || !Player) return;
            abilities = Player.GetComponent<AbilityController>();
            if (!abilities) return;
            abilitiesEnabled = abilities.enabled;
            abilities.enabled = false;
        }
        internal void Gate(Player player, float dt)
        {
            if (!Protected || Player != player || !InFlight || !player.IsTeleporting()) return;
            DreamManager.Current?.BeforeTeleportMove(player, timer(player) + dt);
            DreamRunManager.Current?.BeforeTeleportMove(player, timer(player) + dt);
            if (body) body.useGravity = false;
            // Native distant teleport can finish on a floor far below its target.
            // Keep its fade, input lock and physics hold until OUR support is present.
            // Timer advances again once ready; the independent deadline still expires.
            if (!Ready() && timer(player) > 2.1f) timer(player) = 2.1f;
        }
        internal void Release()
        {
            if (body) { body.useGravity = oldGravity; body.constraints = oldConstraints; }
            if (abilities) abilities.enabled = abilitiesEnabled;
            abilities = null;
            Protected = false;
            InFlight = false;
            Player = null;
            body = null;
        }
        internal void Cancel()
        {
            if (Player && InFlight) teleporting(Player) = false;
            InFlight = false;
        }
    }
    internal static class DreamSafetyHooks
    {
        // Native portal completion has no event or public readiness predicate. This
        // narrow hook only gates a transition owned by Dream System.
        [HarmonyPatch(typeof(Player), "UpdateTeleport")]
        private static class PortalReadiness
        {
            private static void Prefix(Player __instance, float dt)
            { DreamManager.Current?.Teleport.Gate(__instance, dt); DreamRunManager.Current?.Teleport.Gate(__instance, dt); }
        }
        [HarmonyPatch(typeof(Player), "TakeInput")]
        private static class TransitionInput
        {
            private static bool Prefix(Player __instance, ref bool __result)
            {
                var service = DreamRunManager.Current?.Teleport.Protected == true ? DreamRunManager.Current.Teleport : DreamManager.Current?.Teleport;
                if (service == null || !service.Protected || service.Player != __instance) return true;
                __result = false;
                return false;
            }
        }
        // ApplyDamage covers both routed hits and local status/fall damage; invincible
        // console flags are not touched. The protection ends immediately after readiness.
        [HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
        private static class TransitionDamage
        {
            private static bool Prefix(Character __instance)
            {
                var service = DreamRunManager.Current?.Teleport.Protected == true ? DreamRunManager.Current.Teleport : DreamManager.Current?.Teleport;
                return service == null || !service.Protected || service.Player != __instance;
            }
        }
        [HarmonyPatch(typeof(Player), nameof(Player.Load))]
        private static class RecoveryLoad
        {
            // Player.Load does not clear custom data on a reused Player object.
            private static void Prefix(Player __instance, out string __state)
            {
                __instance.m_customData.TryGetValue(SorcerySaveKeys.Dream, out __state);
                __instance.m_customData.Remove(SorcerySaveKeys.Dream);
            }
            private static void Postfix(Player __instance) => DreamManager.Current?.Loaded(__instance);
            private static Exception Finalizer(Player __instance, string __state, Exception __exception)
            {
                if (__exception != null && __state != null) __instance.m_customData[SorcerySaveKeys.Dream] = __state;
                return __exception;
            }
        }
    }
}


