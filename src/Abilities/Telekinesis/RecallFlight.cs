using System;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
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
        private bool inventoryTransferInProgress;
        private RecallEffectEvents effects;
        private RigidbodyConstraints constraints;
        private Transform rightHand;
        private Vector3 pathOrigin,pathRight,lastHandTarget;
        private float pathProgress,pathLength,pathHeight,pathWidth;
        private readonly float[] pathLengths=new float[33];
        private readonly RecallMovementWatch movement = new RecallMovementWatch();
        // Presentation reads a prediction; movement and transfer never depend on audio.
        internal float AudioSecondsRemaining => body && shot?.Owner
            ? Mathf.Max((1-pathProgress)*pathLength,Vector3.Distance(body.position,HandPosition()))/speed : 0;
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
            effects = new RecallEffectEvents(kind => AbilityEffectEvents.Emit(kind, shot.Owner, AbilityIds.Telekinesis,
                body, shot.Id, pathLength/speed));
            drop = GetComponent<ItemDrop>(); view = GetComponent<ZNetView>(); body = GetComponent<Rigidbody>();
            start = Time.time + service.Config.ReturnDelay.Value;
            speed = AbilityBalanceRuntime.Get(shot.Owner, AbilityIds.Telekinesis, ModifierIds.Recall).ReturnSpeed; catchDistance = service.Config.CatchDistance.Value;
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
            if (shot?.Owner) speed = AbilityBalanceRuntime.Get(shot.Owner, AbilityIds.Telekinesis, ModifierIds.Recall).ReturnSpeed;
            if (!drop || !view || !view.IsValid() || !view.IsOwner() || !service.Available(shot.Owner)
                || !PlayerAuthority.IsWorldReady || drop.m_itemData.m_stack != 1
                || TelekinesisNetworkManager.Locked(view.GetZDO().m_uid) != null
                || TelekinesisNetworkManager.PendingItem(view.GetZDO().m_uid)) { Cancel(); return; }
            if (Time.time < start) return;
            if (shot.State.Phase == RecallPhase.Landed)
            {
                if (!shot.State.MoveTo(RecallPhase.Returning)) { Cancel(); return; }
                if(shot.InventoryOperation!=null && !shot.InventoryOperation.State.MoveTo(InventoryThrowPhase.Returning)){Cancel();return;}
                kinematic = body.isKinematic; collisions = body.detectCollisions;
                constraints = body.constraints;
                autoPickup = drop.m_autoPickup; changed = true;
                body.linearVelocity = Vector3.zero; body.detectCollisions = false; body.constraints = RigidbodyConstraints.None;
                body.isKinematic = true; drop.m_autoPickup = false;
                RecallWorldTracking.PublishReturning(gameObject);
                RecallVfxNotifications.Notify(view);
                var equipment=shot.Owner.GetVisEquipment();
                rightHand=equipment?equipment.m_rightHand:null;
                pathOrigin=body.position;pathRight=shot.Owner.transform.right;
                lastHandTarget=HandPosition();
                var distance=Vector3.Distance(pathOrigin,lastHandTarget);
                pathRight=RecallReturnPath.BendDirection(pathOrigin,lastHandTarget,pathRight);
                pathHeight=RecallReturnPath.Height(distance);pathWidth=RecallReturnPath.Width(distance);
                pathLength=Mathf.Max(0.1f,RecallReturnPath.Measure(pathOrigin,lastHandTarget,pathRight,pathHeight,pathWidth,pathLengths));
                effects.Start();
            }
            if (Time.time >= renew)
            {
                view.GetZDO().Set(SorceryZdoKeys.Recall.ReturningUntil, Now + TimeSpan.FromSeconds(6).Ticks);
                renew = Time.time + 2;
            }
            var target = HandPosition();
            // Use one physics pose for both axes of movement. Writing Transform
            // rotation while teleporting Rigidbody.position mixes Unity's transform
            // and physics poses; a later transform sync can undo that translation.
            var position = body.position;
            var arrivedAtPreviousHand=Vector3.Distance(position,lastHandTarget)<=Mathf.Min(catchDistance,0.2f)
                &&Vector3.Distance(lastHandTarget,target)<=0.5f;
            lastHandTarget=target;
            pathProgress=Mathf.Clamp01(pathProgress+speed*Time.fixedDeltaTime/pathLength);
            var parameter=RecallReturnPath.Parameter(pathProgress,pathLengths);
            var waypoint=RecallReturnPath.Point(pathOrigin,target,pathRight,parameter,pathHeight,pathWidth);
            // Limit actual travel even when the owner moves the endpoint abruptly.
            var next = Vector3.MoveTowards(position, waypoint, speed * Time.fixedDeltaTime);
            var direction = next - position;
            if (direction.sqrMagnitude > 0.001f) body.MoveRotation(Quaternion.LookRotation(direction));
            body.MovePosition(next);
            if (movement.NeedsCorrection(position, Time.fixedDeltaTime)) CorrectPosition(next, direction);
            // MovePosition is applied by the upcoming physics step. Catch only
            // from the actual pose, never a position we have merely scheduled.
            if (pathProgress<1||Vector3.Distance(position,target)>catchDistance
                ||!arrivedAtPreviousHand&&Vector3.Distance(position, target) > Mathf.Min(catchDistance,0.2f)) return;
            // Transfer the exact world ItemData only after consuming its world receipt.
            var original=drop.m_itemData;
            var owner=shot.Owner;var log=service.Log;
            var skills=service.Skills;var skillGain=service.Config.SkillGain.Value;
            var recovered = false;
            effects.BeginTransfer();
            try
            {
                inventoryTransferInProgress=shot.InventoryOperation!=null;
                recovered = RecallTransfer.TryTransfer(owner, drop, shot.Slot, log,shot.InventoryOperation!=null);
            }
            finally
            {
                // Destroying the world item may invoke OnDisable inside the transaction.
                // Only its final inventory result decides catch versus cancellation.
                effects.Transferred(recovered);
                inventoryTransferInProgress=false;
                if(!recovered)shot.InventoryOperation?.State.MoveTo(InventoryThrowPhase.Cancelled);
            }
            if (recovered)
            {
                shot.State.MoveTo(RecallPhase.Recovered);
                shot.InventoryOperation?.State.MoveTo(InventoryThrowPhase.Recovered);
                // World-item destruction can cancel the flight during transfer; the committed
                // inventory result, not that intermediate phase, authorizes XP exactly once.
                if (!shot.RecoveryAwarded)
                {
                    shot.RecoveryAwarded = true;
                    if (skillGain > 0) skills.AddExperience(owner, AbilityIds.Telekinesis, skillGain);
                }
                if(shot.InventoryOperation==null)RecallEquipment.TryEquip(owner,original,log);
            }
            Cancel();
        }
        private Vector3 HandPosition()=>rightHand?rightHand.position:shot.Owner.GetCenterPoint()+shot.Owner.transform.right*0.3f;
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
            effects?.Cancel();
            var log = service?.Log;
            service = null;
            RecallWorldTracking.Release(gameObject);
            shot?.State.MoveTo(RecallPhase.Cancelled);
            if(!inventoryTransferInProgress)shot?.InventoryOperation?.State.MoveTo(InventoryThrowPhase.Cancelled);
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
        internal Player Owner => shot?.Owner;
        private void OnDisable() { if (service != null) Cancel(); }
    }
}
