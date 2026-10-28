using System;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Moves the existing native ItemDrop, never a replacement weapon or attack projectile.
    internal sealed class RecallFlight : MonoBehaviour
    {
        private RecallService service;
        private RecallService.Shot shot;
        private ItemDrop drop;
        private ZNetView view;
        private Rigidbody body;
        private float start, speed, catchDistance, renew;
        private bool kinematic, collisions, autoPickup, changed;
        private RigidbodyConstraints constraints;
        private readonly RecallMovementWatch movement = new RecallMovementWatch();
        internal static long Now => ZNet.instance ? ZNet.instance.GetTime().Ticks : 0;
        internal static bool Locked(ItemDrop item)
        {
            var view = item ? item.GetComponent<ZNetView>() : null;
            if (!view || !view.IsValid()) return false;
            return RecallLease.Returning(view.GetZDO());
        }
        internal void Initialize(RecallService service, RecallService.Shot shot)
        {
            this.service = service; this.shot = shot;
            drop = GetComponent<ItemDrop>(); view = GetComponent<ZNetView>(); body = GetComponent<Rigidbody>();
            start = Time.time + service.Config.ReturnDelay.Value;
            speed = service.Config.ReturnSpeed.Value; catchDistance = service.Config.CatchDistance.Value;
            if (!body || !ImpulseRules.Finite(start) || !ImpulseRules.Finite(speed) || speed <= 0
                || !ImpulseRules.Finite(catchDistance) || catchDistance <= 0) Cancel();
        }
        private void FixedUpdate()
        {
            if (service == null || shot == null) return;
            try { Tick(); }
            catch (Exception error) { service.Log.LogError("Recall cancelled; keeping the native world item: " + error); Cancel(); }
        }
        private void Tick()
        {
            if (!drop || !view || !view.IsValid() || !view.IsOwner() || !service.Available(shot.Owner)
                || !PlayerAuthority.IsWorldReady || drop.m_itemData.m_stack != 1
                || TelekinesisNetworkManager.Locked(view.GetZDO().m_uid) != null
                || TelekinesisNetworkManager.PendingItem(view.GetZDO().m_uid)) { Cancel(); return; }
            if (Time.time < start) return;
            if (shot.State.Phase == RecallPhase.Landed)
            {
                if (!shot.State.MoveTo(RecallPhase.Returning)) { Cancel(); return; }
                kinematic = body.isKinematic; collisions = body.detectCollisions;
                constraints = body.constraints;
                autoPickup = drop.m_autoPickup; changed = true;
                body.linearVelocity = Vector3.zero; body.detectCollisions = false; body.constraints = RigidbodyConstraints.None;
                body.isKinematic = true; drop.m_autoPickup = false;
                RecallWorldTracking.PublishReturning(gameObject);
                RecallVfxNotifications.Notify(view);
            }
            if (Time.time >= renew)
            {
                view.GetZDO().Set(SorceryZdoKeys.Recall.ReturningUntil, Now + TimeSpan.FromSeconds(6).Ticks);
                renew = Time.time + 2;
            }
            var target = shot.Owner.GetCenterPoint();
            // Use one physics pose for both axes of movement. Writing Transform
            // rotation while teleporting Rigidbody.position mixes Unity's transform
            // and physics poses; a later transform sync can undo that translation.
            var position = body.position;
            var next = Vector3.MoveTowards(position, target, speed * Time.fixedDeltaTime);
            var direction = target - position;
            if (direction.sqrMagnitude > 0.001f) body.MoveRotation(Quaternion.LookRotation(direction));
            body.MovePosition(next);
            if (movement.NeedsCorrection(position, Time.fixedDeltaTime)) CorrectPosition(next, direction);
            // MovePosition is applied by the upcoming physics step. Catch only
            // from the actual pose, never a position we have merely scheduled.
            if (Vector3.Distance(position, target) > catchDistance) return;
            // Transfer the exact world ItemData only after consuming its world receipt.
            if (RecallTransfer.TryTransfer(shot.Owner, drop, shot.Slot, service.Log))
                shot.State.MoveTo(RecallPhase.Recovered);
            Cancel();
        }
        private void CorrectPosition(Vector3 next, Vector3 direction)
        {
            // A kinematic move can be held back by a frozen/sleeping physics pose.
            // Advance the same real body by ONE normal speed-limited step. Never
            // teleport to the player, add damage, or reconstruct an inventory item.
            body.position = next;
            if (direction.sqrMagnitude > 0.001f) body.rotation = Quaternion.LookRotation(direction);
        }
        internal void Cancel()
        {
            var log = service?.Log;
            service = null;
            RecallWorldTracking.Release(gameObject);
            shot?.State.MoveTo(RecallPhase.Cancelled);
            try
            {
                if (view && view.IsValid() && view.IsOwner()) view.GetZDO().Set(SorceryZdoKeys.Recall.ReturningUntil, 0L);
            }
            catch (Exception error) { log?.LogError("Recall lease cleanup failed; lease will expire: " + error); }
            try
            {
                if (changed)
                {
                    if (drop) drop.m_autoPickup = autoPickup;
                    if (body) { body.isKinematic = kinematic; body.detectCollisions = collisions; body.constraints = constraints; if (!kinematic) body.linearVelocity = Vector3.zero; }
                    changed = false;
                }
            }
            catch (Exception error) { log?.LogError("Recall could not restore world item physics: " + error); }
            enabled = false;
            Destroy(this);
        }
        private void OnDisable() { if (service != null) Cancel(); }
    }
}
