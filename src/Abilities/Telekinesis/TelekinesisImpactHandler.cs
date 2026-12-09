using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisImpactHandler : MonoBehaviour
    {
        private static readonly Dictionary<Rigidbody, TelekinesisImpactHandler> flights = new Dictionary<Rigidbody, TelekinesisImpactHandler>();
        private readonly TelekinesisContactLedger contacts = new TelekinesisContactLedger();
        private readonly RaycastHit[] sweepHits = new RaycastHit[32];
        private Player player;
        private AbilityController controller;
        private TelekinesisTargetAdapter target;
        private TelekinesisConfig config;
        private TelekinesisItemImpact item;
        private TelekinesisCollisionRelay[] relays;
        private CollisionDetectionMode[] previousModes;
        private float[] previousSpeedLimits, appliedSpeedLimits;
        private ZDOID objectId;
        private long ownerId;
        private float mass, startedAt, slowTime;
        private float impulseFixedTime;
        private bool active, large, stopping, restored, forceSweep;
        private QuickThrowSteering steering;
        private TelekinesisLease quick;
        private QuickThrowPathSample previousPath;
        private bool pathReady,awaitingNear,awaitingResult;
        private bool creatureStopped;
        private string outcome="FlightEnded";
        private int modesSaved;
        private Vector3 pendingImpulse;
        private float sweepRadius = 0.03f;
        // Match native Projectile.Awake's solid/hitbox layers. Water and unrelated triggers
        // must not finish an item flight before it reaches a creature.
        private static readonly int SweepMask = LayerMask.GetMask("Default", "static_solid", "Default_small",
            "piece", "piece_nonsolid", "terrain", "character", "character_net", "character_ghost",
            "hitbox", "character_noenv", "vehicle");
        internal Guid SessionId { get; private set; }
        internal bool IsItem => item?.IsItem == true;
        internal static TelekinesisImpactHandler Find(Rigidbody body) => body && flights.TryGetValue(body, out var flight) ? flight : null;

        internal void Initialize(Player player, TelekinesisTargetAdapter target, TelekinesisConfig config, float mass, Guid sessionId, Vector3 impulse,bool forceSweep=false,TelekinesisLease quick=null,float authorizedLimit=0f)
        {
            this.player = player;
            this.forceSweep=forceSweep;
            controller = player.GetComponent<AbilityController>();
            this.target = target;
            this.config = config;
            this.mass = mass;
            this.quick=quick;
            if(quick?.Combat.Steering==true&&quick.QuickTarget!=ZDOID.None)
                steering=new QuickThrowSteering(player,target,quick,quick.Combat.MassScale);
            SessionId = sessionId;
            item = new TelekinesisItemImpact(target);
            objectId = target.View.GetZDO().m_uid;
            ownerId = target.View.GetZDO().GetOwner();
            large = target.IsLargeProjectile;
            if (item.IsItem)
                foreach (var collider in target.Body.GetComponentsInChildren<Collider>())
                    if (collider.enabled && !collider.isTrigger && collider.attachedRigidbody == target.Body)
                        sweepRadius = Mathf.Max(sweepRadius, TelekinesisThrowMath.SweepRadius(collider.bounds.extents));
            startedAt = Time.time;
            impulseFixedTime=Time.fixedTime;
            pendingImpulse = impulse;
            relays = new TelekinesisCollisionRelay[target.Bodies.Length];
            previousModes = new CollisionDetectionMode[target.Bodies.Length];
            previousSpeedLimits = new float[target.Bodies.Length];
            appliedSpeedLimits = new float[target.Bodies.Length];
            var launchLimit = authorizedLimit>0f?authorizedLimit:
                quick?.EffectiveQuickSpeed ?? config.ThrowSpeedLimit(AbilityBalanceRuntime.Power(player, AbilityIds.Telekinesis));
            for (var i = 0; i < relays.Length; i++)
            {
                var body = target.Bodies[i];
                if (Find(body)) throw new InvalidOperationException("Body already has a Telekinesis projectile session.");
                previousModes[i] = body.collisionDetectionMode;
                previousSpeedLimits[i] = body.maxLinearVelocity;
                appliedSpeedLimits[i] = Mathf.Max(previousSpeedLimits[i], launchLimit);
                modesSaved = i + 1;
                body.maxLinearVelocity = appliedSpeedLimits[i];
                // Speculative CCD supports angular motion and convex mesh transport colliders.
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var relay = body.gameObject.AddComponent<TelekinesisCollisionRelay>();
                relays[i] = relay;
                relay.Body = body;
                relay.NativeImpact = body.GetComponent<ImpactEffect>();
                relay.Owner = this;
                relay.Sample(impulse);
                flights.Add(body, this);
            }
            active = true;
            if(quick!=null&&quick.QuickTarget!=ZDOID.None)
            {var enemy=QuickThrowCombatTargeting.Find(quick.QuickTarget);if(enemy){previousPath=LocalPath(enemy);pathReady=true;}}
        }

        private bool Valid()
        {
            item?.ObserveLaunchCost(SessionId.ToString("N"));
            return active && config.Enabled.Value && PlayerAuthority.IsWorldReady
            && PlayerAuthority.IsLocalOwner(player) && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene()
            && controller && controller.isActiveAndEnabled && controller.SelectedAbilityId == AbilityIds.Telekinesis
            && SorceryAwakeningService.Current != null && SorceryAwakeningService.Current.IsAwakened(player)
            && target.CanControl(player) && target.View.GetZDO().m_uid == objectId && target.View.GetZDO().GetOwner() == ownerId
            && item.Unchanged && Time.time - startedAt < config.ProjectileLifetime.Value
            && NetworkValid();
        }

        private bool NetworkValid()
        {
            var network = TelekinesisNetworkManager.Current;
            var lease = network ? network.Get(SessionId.ToString("N")) : null;
            return lease != null && (lease.Phase == TelekinesisPhase.Launching || lease.Phase == TelekinesisPhase.Launched)
                && Time.realtimeSinceStartup - lease.Updated <= config.NetworkTimeout.Value
                && TelekinesisPermissions.Allowed(player.GetPlayerID(), relays[0].PreviousCenter, target.Body.position, lease.Radius);
        }

        private void FixedUpdate()
        {
            if (!active) return;
            try
            {
                item?.ObserveLaunchCost(SessionId.ToString("N"));
                if (!Valid()) { outcome="LocalFlightInvalid";Stop(); return; }
                if(Time.fixedTime!=impulseFixedTime)quick?.Diagnostics?.ActualLaunch(target.Body.linearVelocity);
                // Item layers may not generate physical contacts with character layers.
                // Even a visually large resource drop still needs an explicit projectile query.
                if (forceSweep||TelekinesisThrowMath.NeedsSweep(item.IsItem, large)) Sweep();
                if (!active) return;
                if(CheckNearContact())return;
                var correction=steering?.Tick(Time.fixedDeltaTime)??Vector3.zero;
                slowTime = target.Body.linearVelocity.sqrMagnitude < 0.25f ? slowTime + Time.fixedDeltaTime : 0;
                if (slowTime >= 0.5f) { Stop(); return; }
                // The first component tick may already be AFTER the launch force
                // was integrated. Adding that impulse again would overstate impact speed.
                var unapplied=Time.fixedTime==impulseFixedTime?pendingImpulse:Vector3.zero;
                foreach (var relay in relays) relay.Sample(unapplied+correction);
                pendingImpulse = Vector3.zero;
            }
            catch (Exception error) { Fail(error); }
        }

        private void Sweep()
        {
            // Fallback for a small body that crossed a thin collider without an Enter event.
            // Only inspect the just-completed physics segment, never a predicted future hit.
            var relay = relays[0];
            var displacement = target.Body.worldCenterOfMass - relay.PreviousCenter;
            var distance = displacement.magnitude;
            if (distance < 0.0001f) return;
            var count = Physics.SphereCastNonAlloc(relay.PreviousCenter, sweepRadius, displacement / distance,
                sweepHits, distance, SweepMask, QueryTriggerInteraction.Collide);
            // An overflow has unknown nearest ordering. End bonus damage conservatively.
            if (count == sweepHits.Length) { outcome="SweepOverflow";Stop(); return; }
            var best = -1;
            for (var i = 0; i < count; i++)
            {
                var hit = sweepHits[i];
                if (OwnCollider(hit.collider) || hit.collider.GetComponentInParent<Character>() == player) continue;
                // Creature hitboxes can be triggers; generic interaction/area triggers are not impacts.
                if (hit.collider.isTrigger && !hit.collider.GetComponentInParent<Character>()) continue;
                if (best < 0 || hit.distance < sweepHits[best].distance) best = i;
            }
            if (best < 0) return;
            var nearest = sweepHits[best];
            if(quick!=null)QuickThrowDiagnostics.Server(quick,"SweepContact collider="+nearest.collider.name+" type="+nearest.collider.GetType().Name
                +" layer="+LayerMask.LayerToName(nearest.collider.gameObject.layer)+" distance="+nearest.distance);
            // A contact with the selected character uses the original physical path.
            // An environment hit truncates near-miss geometry to the actual prefix;
            // a wall/ground contact later in the segment cannot hide an earlier pass.
            if(!nearest.collider.GetComponentInParent<Character>()&&QuickThrowNearMiss.Enabled(quick)
                &&CheckNearContact(Mathf.Clamp01((nearest.distance-0.01f)/distance)))return;
            outcome=nearest.collider.GetComponentInParent<Character>()?"PhysicalContactReported":"EnvironmentImpact";
            // A cast beginning inside a collider reports distance zero and no usable normal.
            if(nearest.distance<=0&&!TelekinesisGeometry.SupportsClosest(nearest.collider)){Stop();return;}
            var point = nearest.distance > 0 ? nearest.point : nearest.collider.ClosestPoint(relay.PreviousCenter);
            var normal = nearest.normal.sqrMagnitude > 0.5f ? nearest.normal : -displacement / distance;
            var otherVelocity = nearest.rigidbody ? nearest.rigidbody.GetPointVelocity(point) : Vector3.zero;
            var relative = relay.PreviousVelocity + Vector3.Cross(relay.PreviousAngular, point - relay.PreviousCenter) - otherVelocity;
            var center=TelekinesisThrowMath.ContactCenter(relay.PreviousCenter,target.Body.worldCenterOfMass,nearest.distance);
            Impact(nearest.collider, point, normal, relative,center);
            Stop();
        }

        private QuickThrowPathSample LocalPath(Character enemy)=>new QuickThrowPathSample
        {
            Source=target.Body.position,SourceRotation=target.Body.rotation,Target=QuickThrowCombatTargeting.View(enemy).transform.position,
            TargetRotation=QuickThrowCombatTargeting.View(enemy).transform.rotation,Time=Time.fixedTime,
            TargetOwner=QuickThrowCombatTargeting.View(enemy).GetZDO().GetOwner(),Velocity=target.Body.linearVelocity
        };
        private bool CheckNearContact(float fraction=1)
        {
            if(quick==null||quick.QuickTarget==ZDOID.None)return false;
            var enemy=QuickThrowCombatTargeting.Find(quick.QuickTarget);
            if(!enemy||!QuickThrowCombatTargeting.Legal(player,enemy)){pathReady=false;return false;}
            var current=LocalPath(enemy);
            if(fraction<1&&pathReady)
            {
                current.Source=Vector3.Lerp(previousPath.Source,current.Source,fraction);
                current.Target=Vector3.Lerp(previousPath.Target,current.Target,fraction);
                current.SourceRotation=Quaternion.Slerp(previousPath.SourceRotation,current.SourceRotation,fraction);
                current.TargetRotation=Quaternion.Slerp(previousPath.TargetRotation,current.TargetRotation,fraction);
                current.Time=previousPath.Time+(current.Time-previousPath.Time)*fraction;
            }
            if(pathReady&&current.Time>previousPath.Time)
            {
                var contact=QuickThrowNearMiss.Contact(target,enemy,previousPath,current,quick.Combat,player,
                    out var point,out _,out _,out var gap,out var reason);
                var diagnostics=quick.Diagnostics;
                if(diagnostics!=null&&gap<diagnostics.ClosestDistance){diagnostics.ClosestDistance=gap;diagnostics.Closest=point;}
                if(contact&&QuickThrowNearMiss.Enabled(quick)&&TelekinesisNetworkManager.Current.NearImpact(SessionId.ToString("N")))
                {
                    // Keep flying until the server validates its native path.
                    // The successful receipt stops the source on its current owner.
                    awaitingNear=true;awaitingResult=true;outcome="NearContactRequested";Stop();return true;
                }
                if(reason=="OutsideNearMissTolerance"&&gap<1)outcome="NearMiss";
            }
            previousPath=current;pathReady=true;return false;
        }

        private bool OwnCollider(Collider collider)
        {
            if (!collider) return true;
            foreach (var body in target.Bodies) if (collider.attachedRigidbody == body) return true;
            return false;
        }

        internal void Collide(TelekinesisCollisionRelay relay, Collision collision,bool continuation=false)
        {
            if (!active) return;
            try
            {
                if (!Valid()) { Stop(); return; }
                var collider = collision.collider;
                if (OwnCollider(collider) || collision.contactCount == 0) return;
                quick?.Diagnostics?.ActualLaunch(collision.relativeVelocity,"FirstContactRelativeVelocity");
                // Unity may report the ground/wall contact in the same step an item crossed
                // a creature. Resolve the completed segment before that contact ends its flight.
                if (item.IsItem||forceSweep) { Sweep(); if (!active) return; }
                var pair = Pair(relay, collider);
                var firstDeferred=quick!=null&&!continuation&&contacts.Defer(pair);
                var predictedOnly=true;
                var minimumSeparation=float.PositiveInfinity;
                for(var i=0;i<collision.contactCount;i++)
                {
                    var contact=collision.GetContact(i);
                    minimumSeparation=Mathf.Min(minimumSeparation,contact.separation);
                    if(!IsSpeculative(contact))predictedOnly=false;
                }
                if(quick!=null&&(!predictedOnly||firstDeferred))
                {
                    var first=collision.GetContact(0);
                    QuickThrowDiagnostics.Server(quick,"NativeContact collider="+collider.name+" type="+collider.GetType().Name
                        +" layer="+LayerMask.LayerToName(collider.gameObject.layer)+" separation="+first.separation
                        +" minimumSeparation="+minimumSeparation+" relative="+collision.relativeVelocity+" normal="+first.normal+" speculativeOnly="+predictedOnly);
                }
                // A completed sweep still wins. Separated predictions are deferred
                // irrespective of velocity; approaching contacts are rechecked on Stay.
                if(quick!=null&&predictedOnly)return;
                var root = Projectile.FindHitObject(collider);
                outcome=collider.GetComponentInParent<Character>()?"PhysicalContactReported":"EnvironmentImpact";
                var entered=quick!=null?contacts.EnterDeferred(root.GetInstanceID(),pair,Time.time,config.RepeatImpactInterval.Value)
                    :contacts.Enter(root.GetInstanceID(),pair,Time.time,config.RepeatImpactInterval.Value);
                if (!entered) return;
                var selected = collision.GetContact(0);
                var relative = collision.relativeVelocity;
                var bestSpeed = -1f;
                for (var i = 0; i < collision.contactCount; i++)
                {
                    var contact = collision.GetContact(i);
                    if(quick!=null&&IsSpeculative(contact))continue;
                    var atPoint = collision.relativeVelocity + Vector3.Cross(relay.PreviousAngular, contact.point - relay.PreviousCenter);
                    if (collision.rigidbody)
                        atPoint -= Vector3.Cross(collision.rigidbody.angularVelocity, contact.point - collision.rigidbody.worldCenterOfMass);
                    var speed = Mathf.Abs(Vector3.Dot(atPoint, contact.normal));
                    if (speed > bestSpeed) { bestSpeed = speed; selected = contact; relative = atPoint; }
                }
                if(bestSpeed<0){outcome="InvalidContactGeometry";Stop();return;}
                Impact(collider, selected.point, selected.normal, relative);
                if (!large) Stop();
            }
            catch (Exception error) { Fail(error); }
        }
        private static bool IsSpeculative(ContactPoint contact)
        {
            var own=contact.thisCollider;var other=contact.otherCollider;
            var skin=(own?own.contactOffset:0.01f)+(other?other.contactOffset:0.01f);
            return TelekinesisThrowMath.SpeculativeContact(contact.separation,skin);
        }

        internal void NativeCollision(Rigidbody body, Collision collision)
        {
            if (!active) return;
            foreach (var relay in relays)
                if (relay && relay.Body == body) { Collide(relay, collision); return; }
        }
        internal void ContinueDeferred(TelekinesisCollisionRelay relay, Collision collision)
        {
            if(active&&quick!=null&&collision.collider&&contacts.IsDeferred(Pair(relay,collision.collider)))Collide(relay,collision,true);
        }

        private void Impact(Collider collider, Vector3 point, Vector3 normal, Vector3 relative,Vector3? contactCenter=null)
        {
            if (!TelekinesisThrowMath.Finite(relative)) return;
            var creature=quick!=null&&collider.GetComponentInParent<Character>();
            // Capture before synchronous local damage can destroy a target/drop.
            var center=contactCenter??target.Body.worldCenterOfMass;
            var speed = Mathf.Abs(Vector3.Dot(relative, normal));
            if (speed < config.MinimumImpactSpeed.Value)
            {
                if(creature){StopAtCreature(center);Stop();}
                return;
            }
            if (TelekinesisNetworkManager.Current)
            {
                awaitingResult=quick!=null;
                TelekinesisNetworkManager.Current.Impact(SessionId.ToString("N"), collider, point, normal, relative);
            }
            // Send the captured impact velocity first. Stopping is only the
            // collision response; it cannot reduce damage or submit another hit.
            if(creature)StopAtCreature(center);
            // Confirmation and item mutation run through the server, after this physics callback.
            if (item.IsItem||creature) Stop();
        }
        private void StopAtCreature(Vector3 center)
        {
            if(quick==null||creatureStopped||!TelekinesisThrowMath.Finite(center)||!target.Body
                ||!target.View||!target.View.IsValid()||!target.View.IsOwner())return;
            creatureStopped=true;
            steering?.Stop("CreatureImpact");
            // The sweep may have crossed the target during the last physics step.
            // Rewind only within that completed segment, using a physics pose.
            TelekinesisImpactStop.Apply(target,center);
        }

        internal void Separated(TelekinesisCollisionRelay relay, Collision collision)
        {
            if (collision.collider) contacts.Exit(Pair(relay, collision.collider), Time.time);
        }
        private static long Pair(TelekinesisCollisionRelay relay, Collider collider) =>
            ((long)relay.Body.GetInstanceID() << 32) | (uint)collider.GetInstanceID();

        private void Fail(Exception error)
        {
            TelekinesisNetworkManager.Current?.Log?.LogError("Telekinesis projectile " + SessionId + " stopped: " + error);
            Stop();
        }

        internal void Stop()
        {
            if (stopping) return;
            stopping = true;
            active = false;
            if(quick!=null)QuickThrowDiagnostics.Server(quick,"LocalFlightStop reason="+outcome
                +" control="+(target!=null&&target.Body&&target.CanControl(player))+" itemUnchanged="+(item?.Unchanged==true)
                +" networkValid="+(player&&relays!=null&&relays.Length>0&&relays[0]&&NetworkValid()));
            steering?.Stop("ContactOrFlightEnded");
            if(!awaitingResult)quick?.Diagnostics?.Finish(outcome);
            steering=null;
            enabled = false;
            if (!awaitingNear&&TelekinesisNetworkManager.Current) TelekinesisNetworkManager.Current.Release(SessionId.ToString("N"));
            RestorePhysics();
            // Keep the lookup until end-of-frame destruction: a later vanilla collision callback
            // from this same physics step must not apply a second hit after our last impact.
            Destroy(this);
        }

        private void RestorePhysics()
        {
            if (restored) return;
            restored = true;
            // Restore only the setting still owned by this component. Leave all velocities intact.
            for (var i = 0; i < modesSaved; i++)
            {
                var body = target.Bodies[i];
                if (body && body.collisionDetectionMode == CollisionDetectionMode.ContinuousSpeculative)
                    body.collisionDetectionMode = previousModes[i];
                if (body && body.maxLinearVelocity == appliedSpeedLimits[i])
                    body.maxLinearVelocity = previousSpeedLimits[i];
            }
            if (relays != null)
                for (var i = 0; i < relays.Length; i++)
                {
                    var relay = relays[i];
                    if (!relay) continue;
                    relay.Owner = null;
                    Destroy(relay);
                }
        }

        private void OnDisable() { if (target != null) Stop(); }

        private void OnDestroy()
        {
            active = false;
            RestorePhysics();
            if (target == null) return;
            foreach (var body in target.Bodies)
                if (!ReferenceEquals(body, null) && flights.TryGetValue(body, out var flight) && ReferenceEquals(flight, this)) flights.Remove(body);
        }

        internal static void StopAll()
        {
            foreach (var flight in new HashSet<TelekinesisImpactHandler>(flights.Values)) if (flight) flight.Stop();
        }
    }
}
