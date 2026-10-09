using System;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    internal sealed class BlinkTeleport
    {
        // Player.TeleportTo is the portal state machine: >2 s delay, floor search and
        // possible rollback. It cannot implement synchronous Air Blink. Public Unity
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

        public AbilityResult Execute(Player player, Vector3 origin, Vector3 destination)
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
            try
            {
                resetContacts(player);
                groundBody(player) = null;
                attachBody(player) = null;
                groundCollider(player) = null;
                // IsOnGround uses < 0.2 s; clear the old moving-platform relation.
                lastGroundTouch(player) = 1f;
                resetLiquid(player);
                player.StopMovement();
                body.angularVelocity = Vector3.zero;
                body.position = destination;
                player.transform.position = destination;
                maxAltitude(player) = destination.y;
                body.WakeUp();
                Physics.SyncTransforms();
                sync.SyncNow();
                player.ResetCloth();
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
                    throw new AggregateException("Blink execution and movement rollback failed.", executionError, rollbackError);
                }
                throw;
            }
        }
    }
}
