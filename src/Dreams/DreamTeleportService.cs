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
        internal readonly DreamCandleFade CandleFade = new DreamCandleFade();
        internal Vector3 Target;
        internal ZDOID Room;
        internal float Deadline;
        internal string ReadinessBlocker { get; private set; } = "not-checked";
        private bool oldGravity;
        private RigidbodyConstraints oldConstraints;
        private Rigidbody body;
        private AbilityController abilities;
        private bool abilitiesEnabled;
        private float nextReadyCheck;
        private bool lastReady;
        private string expectedRun;
        private int expectedFloor, expectedRevision;
        private long profileStarted;
        private double readinessWork, areaReadyAfter = -1, geometryReadyAfter = -1, spawnReadyAfter = -1;
        private int readinessChecks;
        private void FinishProfile(string outcome)
        {
            if (profileStarted == 0) return;
            UnityEngine.Debug.Log("[DreamTeleport] outcome="+outcome+" to_room="+ToRoom+" elapsed_ms="+DreamLoadProfile.Number(DreamLoadProfile.Elapsed(profileStarted))
                +" area_ready_after_ms="+DreamLoadProfile.Number(areaReadyAfter)+" geometry_ready_after_ms="+DreamLoadProfile.Number(geometryReadyAfter)
                +" spawn_ready_after_ms="+DreamLoadProfile.Number(spawnReadyAfter)+" readiness_work_ms="+DreamLoadProfile.Number(readinessWork)+" checks="+readinessChecks);
            profileStarted=0;
        }
        internal void Expect(DreamRun run)
        { expectedRun = run.id; expectedFloor = run.floor; expectedRevision = run.revision; }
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
            DreamGameplayRestrictions.Refresh();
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
            // Snapshot nearby owned companions before the player leaves the ordinary world.
            if (toRoom && DreamRunManager.Current?.RunId != null)
                DreamEntityIsolation.CaptureNearby(player);
            FinishProfile("retargeted");
            Target = target;
            Room = room;
            ToRoom = toRoom;
            profileStarted = DreamPreparationProfile.Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            readinessWork=0; readinessChecks=0; areaReadyAfter=geometryReadyAfter=spawnReadyAfter=-1;
            Deadline = Time.realtimeSinceStartup + timeout;
            ReadinessBlocker = "not-checked";
            nextReadyCheck = 0; lastReady = false;
            // Never release physics between a timed-out entry and its return.
            teleporting(player) = false;
            cooldown(player) = 2f;
            if (!player.TeleportTo(target, rotation, true)) return false;
            InFlight = true;
            return true;
        }
        internal string GeometryFailure
        {
            get
            {
                if(!ToRoom || !ZNetScene.instance)return null;
                var instance=ZNetScene.instance.FindInstance(Room);
                return instance?instance.GetComponent<DreamRoom>()?.FailureReason:null;
            }
        }
        internal bool Ready(bool refresh = false)
        {
            if (!refresh && Time.realtimeSinceStartup < nextReadyCheck) return lastReady;
            nextReadyCheck = Time.realtimeSinceStartup + 0.2f;
            long started = profileStarted == 0 ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            lastReady = CheckReadiness();
            if (started != 0)
            {
                readinessWork += DreamLoadProfile.Elapsed(started); readinessChecks++;
                if (lastReady && spawnReadyAfter < 0) spawnReadyAfter=DreamLoadProfile.Elapsed(profileStarted);
            }
            return lastReady;
        }
        private bool CheckReadiness()
        {
            if (!Player || !ZNetScene.instance || !ZNetScene.instance.IsAreaReady(Target)) return Blocked("player-or-area");
            if (profileStarted!=0 && areaReadyAfter<0) areaReadyAfter=DreamLoadProfile.Elapsed(profileStarted);
            if (ToRoom)
            {
                var instance = ZNetScene.instance.FindInstance(Room);
                var room = instance ? instance.GetComponent<DreamRoom>() : null;
                if (!room || !room.Ready || room.FailureReason != null) return Blocked("floor-not-ready");
                if (!room.Data.GetBool(DreamFloorManager.CompleteTag, false)) return Blocked("floor-incomplete");
                if (!room.isActiveAndEnabled || room.Data.GetString(DreamFloorManager.RunTag, "") != expectedRun
                    || room.Layout.floor != expectedFloor || room.PreparedRevision != expectedRevision
                    || room.Data.GetInt(DreamFloorManager.FloorTag, 0) != expectedFloor
                    || room.Data.GetInt(DreamFloorManager.RevisionTag, 0) != expectedRevision) return Blocked("floor-identity");
                if (profileStarted!=0 && geometryReadyAfter<0) geometryReadyAfter=DreamLoadProfile.Elapsed(profileStarted);
                if (room.Layout.kind == DreamFloorKind.Arena && !ArenaGeometryReady(instance,room)) return Blocked("arena-geometry");
                if (!Physics.Raycast(Target + Vector3.up, Vector3.down, out var hit, 3f,
                    LayerMask.GetMask("piece"), QueryTriggerInteraction.Ignore)) return Blocked("support-missing");
                if (hit.collider.GetComponentInParent<DreamRoom>() != room || hit.normal.y < 0.7f) return Blocked("support-foreign-or-steep");
                // Reservation checks own the region; only the actual landing is
                // queried here, on every retry, including foreign obstacles at spawn.
                if (!Clear(Target)) return Blocked("landing-obstructed");
                ReadinessBlocker = "ready"; return true;
            }
            if (!SafeSurface(Target, out var safe) || Vector3.Distance(Target, safe) >= 0.3f) return Blocked("ordinary-surface");
            ReadinessBlocker = "ready"; return true;
        }
        private bool Blocked(string reason) { ReadinessBlocker = reason; return false; }
        private static bool ArenaGeometryReady(GameObject instance,DreamRoom room)
        {
            // Keep Arena's existing validation path outside the dungeon optimization.
            foreach (var collider in instance.GetComponentsInChildren<Collider>())
                if (!collider.enabled || !collider.gameObject.activeInHierarchy) return false;
            return DreamRegionOccupancy.LocalGeometryClear(room);
        }
        internal static bool SafeSurface(Vector3 near, out Vector3 safe)
        {
            safe = near;
            return ZNetScene.instance && ZNetScene.instance.IsAreaReady(near) && SupportedSurface(near, out safe);
        }
        // Local geometry may already exist outside the loaded network sectors.
        // Only showroom preflight uses this; teleport completion still requires SafeSurface.
        internal static bool SupportedSurface(Vector3 near, out Vector3 safe)
        {
            safe = near;
            if (!Physics.Raycast(near + Vector3.up * 3, Vector3.down, out var hit, 8f,
                LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain"), QueryTriggerInteraction.Ignore)
                || hit.normal.y < 0.7f || hit.collider.GetComponentInParent<Character>() || hit.rigidbody) return false;
            safe = hit.point + Vector3.up * 0.15f;
            return Clear(safe);
        }
        internal static (float radius,float height) Body()
        {
            var model=global::Player.m_localPlayer ? global::Player.m_localPlayer.gameObject : ZNetScene.instance ? ZNetScene.instance.GetPrefab("Player") : null;
            var avatar=model?model.GetComponent<CapsuleCollider>():null;
            return (avatar?Math.Max(.3f,avatar.radius):.35f,avatar?Math.Max(1.8f,avatar.height):1.8f);
        }
        internal static bool Clear(Vector3 point)
        {
            var body=Body();
            return !Physics.CheckCapsule(ClearanceFoot(point,body.radius),point+Vector3.up*(body.height-body.radius),
                body.radius,LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain"),QueryTriggerInteraction.Ignore);
        }
        // Standing checkpoints touch their support. At dream height (5000 m),
        // float/PhysX rounding can classify that contact as penetration. Inset
        // only the probe's sole; preserve radius, head clearance and save position.
        internal static Vector3 ClearanceFoot(Vector3 point,float radius) => point+Vector3.up*(radius+.02f);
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
        internal static Vector3 Fallback()
        {
            if (ZoneSystem.instance && ZoneSystem.instance.GetLocationIcon("StartTemple", out var point)) return point + new Vector3(4, 1, 0);
            return new Vector3(4, 50, 0);
        }
        internal static bool Ordinary(Vector3 p) => !float.IsNaN(p.x) && !float.IsNaN(p.y) && !float.IsNaN(p.z)
            && Mathf.Abs(p.x) < 9900 && Mathf.Abs(p.z) < 9900 && p.y > -50 && p.y < 1000;
        internal void Gate(Player player, float dt)
        {
            if (!Protected || Player != player || !InFlight || !player.IsTeleporting()) return;
            DreamRunManager.Current?.BeforeTeleportMove(player, timer(player) + dt);
            if (body) body.useGravity = false;
            // Native distant teleport can finish on a floor far below its target.
            // Keep its fade, input lock and physics hold until OUR support is present.
            // Timer advances again once ready; the independent deadline still expires.
            if (!Ready() && timer(player) > 2.1f) timer(player) = 2.1f;
        }
        internal void Release()
        {
            CandleFade.Clear();
            FinishProfile("released");
            if (body) { body.useGravity = oldGravity; body.constraints = oldConstraints; }
            if (abilities) abilities.enabled = abilitiesEnabled;
            abilities = null;
            Protected = false;
            InFlight = false;
            Player = null;
            body = null;
            DreamGameplayRestrictions.Refresh();
        }
        internal void Cancel()
        {
            CandleFade.Clear();
            FinishProfile("cancelled");
            DreamAtmosphereController.RestoreCurrent();
            if (Player && InFlight) teleporting(Player) = false;
            InFlight = false;
        }
    }
    internal static class DreamSafetyHooks
    {
        // Reuse the native loading canvas before the server's floor reply, then
        // let normal teleport readiness/release own its fade back to the world.
        [HarmonyPatch(typeof(Hud), "UpdateBlackScreen")]
        private static class CandleBlackScreen
        {
            private static void Postfix(Hud __instance, Player player)
            {
                var manager = DreamRunManager.Current;
                if (!manager || !manager.isActiveAndEnabled) return;
                var service = manager.Teleport;
                if (service == null || !service.Protected || service.Player != player || !service.CandleFade.Active) return;
                var screen = __instance.m_loadingScreen;
                if (!screen) return;
                screen.gameObject.SetActive(true);
                screen.alpha = Mathf.Max(screen.alpha, service.CandleFade.Alpha(Time.realtimeSinceStartup));
            }
        }
        // Native portal completion has no event or public readiness predicate. This
        // narrow hook only gates a transition owned by Dream System.
        [HarmonyPatch(typeof(Player), "UpdateTeleport")]
        private static class PortalReadiness
        {
            private static void Prefix(Player __instance, float dt)
            { DreamRunManager.Current?.Teleport.Gate(__instance, dt); DreamRoomShowroom.Current?.Teleport.Gate(__instance, dt); }
        }
        [HarmonyPatch(typeof(Player), "TakeInput")]
        private static class TransitionInput
        {
            private static bool Prefix(Player __instance, ref bool __result)
            {
                var service = DreamRoomShowroom.Current?.Teleport.Protected == true ? DreamRoomShowroom.Current.Teleport : DreamRunManager.Current?.Teleport;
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
            private static bool Prefix(Character __instance, HitData hit)
            {
                if (DreamRoomShowroom.Current && DreamRoomShowroom.Current.Busy && __instance == Player.m_localPlayer) return false;
                var service = DreamRunManager.Current?.Teleport;
                return (service == null || !service.Protected || service.Player != __instance)
                    && !DreamRunManager.ProtectsFromDamage(__instance) && DreamEnemyRuntime.AllowsDamage(__instance,hit);
            }
        }
    }
}


