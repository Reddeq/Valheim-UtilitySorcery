using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class QuickThrowSteering
    {
        private readonly Player player;
        private readonly TelekinesisTargetAdapter source;
        private readonly TelekinesisLease lease;
        private float elapsed,hidden,turn;
        private bool ended;
        private bool warmup=true;
        internal QuickThrowSteering(Player player,TelekinesisTargetAdapter source,TelekinesisLease lease,float response)
        {this.player=player;this.source=source;this.lease=lease;}
        internal void Stop(string reason)
        {if(ended)return;ended=true;if(lease.Diagnostics!=null)lease.Diagnostics.SteeringStop=reason;}
        internal Vector3 Tick(float dt)
        {
            if(ended)return Vector3.zero;
            var remaining=lease.Combat.SteeringTime-elapsed;elapsed+=dt;
            if(remaining<=0){Stop("SteeringExpired");return Vector3.zero;}
            // AddForce's launch impulse is integrated by the next physics step.
            // Never steer or reject the pre-launch velocity on initialization.
            if(warmup){warmup=false;return Vector3.zero;}
            if(source.Body.linearVelocity.sqrMagnitude<0.01f)return Vector3.zero;
            var target=QuickThrowCombatTargeting.Find(lease.QuickTarget);
            if(!target){Stop("TargetLost");return Vector3.zero;}
            if(!QuickThrowCombatTargeting.Legal(player,target)){Stop("TargetNotHostile");return Vector3.zero;}
            var distance=Vector3.Distance(source.Body.worldCenterOfMass,QuickThrowCombatTargeting.Center(target));
            if(distance>lease.Combat.LockRange){Stop("OutsideRange");return Vector3.zero;}
            var targetVelocity=lease.Motion?.Sample(QuickThrowCombatTargeting.Center(target),target.GetVelocity(),Time.fixedTime)??target.GetVelocity();
            if(!QuickThrowCombatTargeting.VisibleTarget(source.Body.worldCenterOfMass,player,target,source.Body,out var point))
            {
                hidden+=dt;
                if(QuickThrowPrediction.OcclusionExpired(hidden,lease.Combat.OcclusionGrace))Stop("SteeringOccluded");
                return Vector3.zero; // Retain only the ID: no force and no extension of the original window.
            }
            hidden=0;
            if(lease.Combat.Prediction)
            {
                point=QuickThrowCombatTargeting.PredictVisible(source.Body.worldCenterOfMass,source.Body.linearVelocity,0,lease.EffectiveQuickSpeed,point,targetVelocity,
                    source.Body.useGravity?Physics.gravity:Vector3.zero,lease.Combat.PredictionTime,false,player,target,source.Body,out _,out _);
            }
            var direction=point-source.Body.worldCenterOfMass;
            if(!TelekinesisPermissions.Allowed(player.GetPlayerID(),source.Body.position,point,lease.Radius))
            {Stop("ProtectedPath");return Vector3.zero;}
            if(Vector3.Dot(source.Body.linearVelocity,QuickThrowCombatTargeting.Center(target)-source.Body.worldCenterOfMass)<=0
                ||Vector3.Dot(source.Body.linearVelocity,direction)<=0){Stop("TargetPassed");return Vector3.zero;}
            var allowance=QuickThrowPrediction.TurnAllowance(lease.Combat.SteeringRate(distance),dt,remaining,turn,lease.Combat.TotalAngle);
            if(allowance<=0){Stop("SteeringBudgetSpent");return Vector3.zero;}
            var delta=QuickThrowPrediction.Correction(source.Body.linearVelocity,direction,allowance,lease.EffectiveQuickSpeed);
            if(delta.sqrMagnitude>0)
            {
                var angle=Vector3.Angle(source.Body.linearVelocity,source.Body.linearVelocity+delta);
                turn+=angle;source.Body.AddForce(delta,ForceMode.VelocityChange);
                if(lease.Diagnostics!=null){lease.Diagnostics.Turn=turn;lease.Diagnostics.SteeringSeconds+=Mathf.Min(dt,remaining);lease.Diagnostics.SteeringStop="Active";}
            }
            return delta;
        }
    }
}
