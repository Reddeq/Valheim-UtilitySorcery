using System;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal sealed class ShiftTeleport
    {
        // Player.TeleportTo is the portal state machine: >2 s delay, floor search and
        // possible rollback. It cannot implement synchronous Air Shift. Public Unity
        // movement + vanilla ZSyncTransform do replication; cached accessors only reset
        // private character contact/fall state for which Valheim exposes no public API.
        // No Harmony patches, custom RPCs or reflection in the cast loop.
        private readonly AccessTools.FieldRef<Character, float> maxAltitude =
            AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");
        private readonly AccessTools.FieldRef<Character, float> lastGroundTouch =
            AccessTools.FieldRefAccess<Character, float>("m_lastGroundTouch");
        private readonly AccessTools.FieldRef<Character, Rigidbody> groundBody =
            AccessTools.FieldRefAccess<Character, Rigidbody>("m_lastGroundBody");
        private readonly AccessTools.FieldRef<Character, Rigidbody> attachBody =
            AccessTools.FieldRefAccess<Character, Rigidbody>("m_lastAttachBody");
        private readonly AccessTools.FieldRef<Character, Collider> groundCollider =
            AccessTools.FieldRefAccess<Character, Collider>("m_lastGroundCollider");
        private readonly Action<Character> resetContacts = (Action<Character>)Delegate.CreateDelegate(
            typeof(Action<Character>), AccessTools.Method(typeof(Character), "ResetGroundContact"));
        private readonly Action<Character> resetLiquid = (Action<Character>)Delegate.CreateDelegate(
            typeof(Action<Character>), AccessTools.Method(typeof(Character), "InvalidateCachedLiquidDepth"));
        private readonly AccessTools.FieldRef<Character, Vector3> moveDirection = AccessTools.FieldRefAccess<Character, Vector3>("m_moveDir");
        private readonly AccessTools.FieldRef<Character, Quaternion> lookYaw = AccessTools.FieldRefAccess<Character, Quaternion>("m_lookYaw");
        private readonly AccessTools.FieldRef<Character, Vector3> lookDirection = AccessTools.FieldRefAccess<Character, Vector3>("m_lookDir");
        private readonly AccessTools.FieldRef<Character, float> lookTransition = AccessTools.FieldRefAccess<Character, float>("m_lookTransitionTime");

        public AbilityResult Execute(Player player, Vector3 origin, Vector3 destination, Quaternion? facing = null, bool preserveFallState = false)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady)
                return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            var body = player.GetComponent<Rigidbody>();
            var sync = player.GetComponent<ZSyncTransform>();
            var view = player.GetComponent<ZNetView>();
            if (!body || !sync
                || !view || !view.IsValid() || player.IsDead() || player.IsTeleporting()
                || player.IsAttached() || player.InCutscene()
                || !ZNetScene.instance || !ZNetScene.instance.IsAreaReady(destination))
                return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);

            // Settle a possible first-owner sync BEFORE changing position, otherwise
            // OwnerSync can restore the old ZDO position on an ownership transition.
            sync.SyncNow();
            if (!player.transform.position.Equals(origin))
                return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            var oldAltitude = maxAltitude(player);
            var oldGroundTouch = lastGroundTouch(player);
            var oldGroundBody = groundBody(player);
            var oldAttachBody = attachBody(player);
            var oldGroundCollider = groundCollider(player);
            var oldVelocity = body.linearVelocity;
            var oldAngularVelocity = body.angularVelocity;
            var oldRotation = player.transform.rotation;
            var oldBodyRotation = body.rotation;
            var oldLookYaw = player.GetLookYaw();
            var oldLookDirection = player.GetLookDir();
            var oldMoveDirection = moveDirection(player);
            var oldLookTransition = lookTransition(player);
            var oldCameraRotation = facing.HasValue ? OffensiveShiftFacing.CameraRotation(player) : default;
            try
            {
                resetContacts(player);
                groundBody(player) = null;
                attachBody(player) = null;
                groundCollider(player) = null;
                // IsOnGround uses < 0.2 s; clear the old moving-platform relation.
                lastGroundTouch(player) = 1f;
                resetLiquid(player);
                // Native StopMovement zeroes linearVelocity. Vertical ascent
                // keeps it, so repeated casts cannot slow a fall or create hovering.
                if (!preserveFallState) player.StopMovement();
                body.angularVelocity = Vector3.zero;
                body.position = destination;
                player.transform.position = destination;
                if (facing.HasValue)
                {
                    body.rotation = facing.Value;
                    player.transform.rotation = facing.Value;
                    // Preserve auto-run in the new facing; other movement is rebuilt
                    // by native SetControls from the new look direction on fresh input.
                    moveDirection(player) = player.m_autoRun ? facing.Value * Vector3.forward : Vector3.zero;
                    lookTransition(player) = 0;
                    player.SetLookDir(facing.Value * Vector3.forward);
                    OffensiveShiftFacing.RefreshEye(player);
                }
                // Vertical Shift never erases an earlier fall apex. Contact and
                // platform resets above still apply; vanilla handles landing damage.
                maxAltitude(player) = preserveFallState ? VerticalShiftRules.FallAltitude(oldAltitude, destination.y) : destination.y;
                body.WakeUp();
                Physics.SyncTransforms();
                sync.SyncNow();
                player.ResetCloth();
                if (facing.HasValue) OffensiveShiftFacing.Begin(player, oldCameraRotation);
                Anomalies.AnomalyManager.NoteShift(player,origin,destination);
                return AbilityResult.Succeeded();
            }
            catch (Exception executionError)
            {
                try
                {
                    body.position = origin;
                    player.transform.position = origin;
                    body.linearVelocity = oldVelocity;
                    body.angularVelocity = oldAngularVelocity;
                    if (facing.HasValue)
                    {
                        body.rotation = oldBodyRotation;
                        player.transform.rotation = oldRotation;
                        lookYaw(player) = oldLookYaw;
                        lookDirection(player) = oldLookDirection;
                        moveDirection(player) = oldMoveDirection;
                        lookTransition(player) = oldLookTransition;
                        OffensiveShiftFacing.RefreshEye(player);
                    }
                    maxAltitude(player) = oldAltitude;
                    lastGroundTouch(player) = oldGroundTouch;
                    groundBody(player) = oldGroundBody;
                    attachBody(player) = oldAttachBody;
                    groundCollider(player) = oldGroundCollider;
                    Physics.SyncTransforms();
                    sync.SyncNow();
                }
                catch (Exception rollbackError)
                {
                    throw new AggregateException("Shift execution and movement rollback failed.", executionError, rollbackError);
                }
                throw;
            }
        }
    }
}
