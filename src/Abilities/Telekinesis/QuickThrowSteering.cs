using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class QuickThrowSteering
    {
        private readonly Player player;
        private readonly TelekinesisTargetAdapter source;
        private readonly TelekinesisLease lease;
        private readonly float rate;
        private float elapsed;
        private bool ended;
        private bool warmup=true;
        internal QuickThrowSteering(Player player,TelekinesisTargetAdapter source,TelekinesisLease lease,float response)
        {this.player=player;this.source=source;this.lease=lease;rate=lease.Combat.TurnRate*response;}
        internal Vector3 Tick(float dt)
        {
            if(ended)return Vector3.zero;
            var remaining=lease.Combat.SteeringTime-elapsed;elapsed+=dt;
            if(remaining<=0){ended=true;return Vector3.zero;}
            // AddForce's launch impulse is integrated by the next physics step.
            // Never steer or reject the pre-launch velocity on initialization.
            if(warmup){warmup=false;return Vector3.zero;}
            if(source.Body.linearVelocity.sqrMagnitude<0.01f)return Vector3.zero;
            var target=QuickThrowCombatTargeting.Find(lease.QuickTarget);
            if(!target||!QuickThrowCombatTargeting.Legal(player,target)
                ||Vector3.Distance(source.Body.worldCenterOfMass,QuickThrowCombatTargeting.Center(target))>lease.Combat.LockRange
                ||!QuickThrowCombatTargeting.Visible(source.Body.worldCenterOfMass,QuickThrowCombatTargeting.Center(target),player,target,source.Body))
            {ended=true;return Vector3.zero;}
            var point=QuickThrowCombatTargeting.Center(target);
            if(lease.Combat.Prediction)
            {
                var predicted=QuickThrowPrediction.Track(source.Body.worldCenterOfMass,source.Body.linearVelocity,point,target.GetVelocity(),
                    source.Body.useGravity?Physics.gravity:Vector3.zero,lease.Combat.PredictionTime);
                if(QuickThrowCombatTargeting.Visible(source.Body.worldCenterOfMass,predicted,player,target,source.Body))point=predicted;
            }
            var direction=point-source.Body.worldCenterOfMass;
            if(!TelekinesisPermissions.Allowed(player.GetPlayerID(),source.Body.position,point,lease.Radius))
            {ended=true;return Vector3.zero;}
            if(Vector3.Dot(source.Body.linearVelocity,direction)<=0){ended=true;return Vector3.zero;}
            var delta=QuickThrowPrediction.Correction(source.Body.linearVelocity,direction,rate*Mathf.Min(dt,remaining),lease.QuickSpeed);
            if(delta.sqrMagnitude>0)source.Body.AddForce(delta,ForceMode.VelocityChange);
            return delta;
        }
    }
}
