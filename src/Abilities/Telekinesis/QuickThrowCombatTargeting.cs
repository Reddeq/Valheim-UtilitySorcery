using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class QuickThrowCombatRules
    {
        public static bool Eligible(bool self,bool dead,bool player,bool legalPvp,bool tamed,bool hostile,bool monster,bool damageAllowed) =>
            !self&&!dead&&damageAllowed&&(player?legalPvp:!tamed&&hostile&&monster);
        public static bool Prefer(float angle,float distance,ZDOID id,float bestAngle,float bestDistance,ZDOID bestId)
        {
            if(!TelekinesisBalance.Finite(angle)||angle<0||!TelekinesisBalance.Finite(distance)||distance<0)return false;
            // Fixed angular bins give a transitive ordering. Pairwise "within
            // 0.1 degree" comparisons could walk away from the crosshair by scan order.
            var rank=System.Math.Floor(angle*10d+0.00001);var best=System.Math.Floor(bestAngle*10d+0.00001);
            return rank<best||rank==best&&QuickThrowSelection.Prefer(distance,id,bestDistance,bestId);
        }
    }
    internal static class QuickThrowCombatTargeting
    {
        private static readonly int Mask=Physics.DefaultRaycastLayers&~LayerMask.GetMask("Water");
        internal static ZNetView View(Character target)=>target?(target.m_nViewOverride?target.m_nViewOverride:target.GetComponent<ZNetView>()):null;
        internal static Vector3 Center(Character target)
        {
            var collider=target.GetCollider();var point=collider?collider.bounds.center:target.GetCenterPoint();
            return TelekinesisThrowMath.Finite(point)&&Vector3.Distance(point,target.transform.position)<100?point:target.GetCenterPoint();
        }
        internal static bool Legal(Player player,Character target)
        {
            if(!player||!target||!View(target)||!View(target).IsValid())return false;
            var network=TelekinesisNetworkManager.Current;
            if(!network||!TelekinesisDamagePolicy.PermittedPrefab(target.gameObject,network.Config)
                ||!TelekinesisPermissions.Allowed(player.GetPlayerID(),Center(target),Center(target),0,true))return false;
            var other=target as Player;
            return QuickThrowCombatRules.Eligible(player==target,target.IsDead(),other,other&&player.IsPVPEnabled()&&other.IsPVPEnabled(),
                target.IsTamed()||View(target).GetZDO().GetBool(ZDOVars.s_tamed,false),!other&&BaseAI.IsEnemy(target,player),target.GetBaseAI() is MonsterAI,true);
        }
        internal static bool Visible(Vector3 from,Vector3 to,Character player,Character target,Rigidbody source=null)
        {
            var delta=to-from;
            if(!TelekinesisThrowMath.Finite(delta)||delta.sqrMagnitude<0.0001f)return false;
            foreach(var hit in Physics.RaycastAll(from,delta.normalized,delta.magnitude,Mask,QueryTriggerInteraction.Ignore))
            {
                if(source&&hit.rigidbody==source)continue;
                var character=hit.collider.GetComponentInParent<Character>();
                if(player&&character==player||target&&character==target)continue;
                return false;
            }
            return true;
        }
        internal static ZDOID Select(Player player,Ray ray,QuickThrowCombatSettings settings)
            =>SelectDetailed(player,ray,settings,out _,out _,out _);
        internal static bool VisibleTarget(Vector3 from,Character player,Character target,Rigidbody source,out Vector3 point)
        {
            point=Center(target);if(Visible(from,point,player,target,source))return true;
            var collider=target.GetCollider();if(!collider)return false;
            var upper=collider.bounds.center+Vector3.up*(collider.bounds.extents.y*0.65f);
            if(Visible(from,upper,player,target,source)){point=upper;return true;}
            var surface=collider.ClosestPoint(from);
            if((surface-from).sqrMagnitude>0.0001f&&Visible(from,surface,player,target,source)){point=surface;return true;}
            return false;
        }
        internal static ZDOID SelectDetailed(Player player,Ray ray,QuickThrowCombatSettings settings,out string reason,out float selectedDistance,out float selectedAngle)
        {
            reason="NoTarget";selectedDistance=0;selectedAngle=0;
            if(!settings.Assist)return ZDOID.None;
            var id=ZDOID.None;var angle=float.PositiveInfinity;var distance=float.PositiveInfinity;
            foreach(var character in Character.GetAllCharacters())
            {
                if(!character)continue;
                var point=Center(character);var d=Vector3.Distance(player.transform.position,point);
                if(character==player||d>settings.Range)continue;
                if(!QuickThrowPrediction.InCone(ray.origin,ray.direction,point,settings.Angle,settings.Range+16))
                {if(reason=="NoTarget")reason="OutsideAimCone";continue;}
                if(!Legal(player,character)){if(reason!="TargetOccluded")reason="TargetNotHostile";continue;}
                if(!VisibleTarget(player.GetEyePoint(),player,character,null,out _)){reason="TargetOccluded";continue;}
                var a=Vector3.Angle(ray.direction,point-ray.origin);var candidate=View(character).GetZDO().m_uid;
                if(!QuickThrowCombatRules.Prefer(a,d,candidate,angle,distance,id))continue;
                angle=a;distance=d;id=candidate;
            }
            if(id!=ZDOID.None){reason="TargetProposed";selectedDistance=distance;selectedAngle=angle;}
            return id;
        }
        internal static Character Find(ZDOID id)
        {var obj=ZNetScene.instance?ZNetScene.instance.FindInstance(id):null;return obj?obj.GetComponent<Character>():null;}
        internal static Vector3 NetworkCenter(ZDO zdo)
        {
            var live=Find(zdo.m_uid);if(live)return Center(live);
            var prefab=TelekinesisNetworkObject.Prefab(zdo);var shape=prefab?prefab.GetComponent<CapsuleCollider>():null;
            return zdo.GetPosition()+zdo.GetRotation()*(shape?shape.center:Vector3.up);
        }
        // Conservative native player-hostility fallback when the server has ZDOs
        // but no AI instances. Unknown/custom factions require a live native IsEnemy.
        internal static bool HostilePrefab(Character prefab,ZDO zdo)
        {
            if(!prefab||!prefab.GetComponent<MonsterAI>()||zdo.GetBool(ZDOVars.s_tamed,false))return false;
            if(zdo.GetBool(ZDOVars.s_aggravated,false))return true;
            switch(prefab.m_faction)
            {
                case Character.Faction.AnimalsVeg: case Character.Faction.ForestMonsters: case Character.Faction.Undead:
                case Character.Faction.Demon: case Character.Faction.MountainMonsters: case Character.Faction.SeaMonsters:
                case Character.Faction.PlainsMonsters: case Character.Faction.Boss: case Character.Faction.MistlandsMonsters:
                case Character.Faction.DeepNorth: return true;
                default:return false;
            }
        }
        internal static bool ServerTarget(TelekinesisLease lease,ZDO caster,bool initial)
        {
            if(lease.QuickTarget==ZDOID.None)return true;
            var settings=lease.Combat;
            if(settings==null||!settings.Assist||lease.QuickTarget==lease.Character)return Refuse(lease,"ServerTargetRejected");
            var target=ZDOMan.instance.GetZDO(lease.QuickTarget);var prefab=TelekinesisNetworkObject.Prefab(target);
            var character=prefab?prefab.GetComponent<Character>():null;
            if(target==null)return Refuse(lease,"TargetDataUnavailable");
            if(!prefab)return Refuse(lease,"TargetDataUnavailable");
            if(!character)return Refuse(lease,"TargetNotCharacter");
            var live=Find(lease.QuickTarget);
            var hasHealth=target.GetFloat(ZDOVars.s_health,out float zdoHealth);
            var nativeDead=live&&live.IsDead();var liveHealth=live?live.GetHealth():float.NaN;
            var health=QuickThrowTargetHealth.Decision(live,nativeDead,liveHealth,hasHealth,zdoHealth);
            if(health!=lease.HealthLastDecision||initial&&!lease.HealthInitialLogged||!initial&&!lease.HealthLaunchLogged
                &&(lease.State.Phase==TelekinesisPhase.Preparing||lease.State.Phase==TelekinesisPhase.Held))
            {
                if(initial)lease.HealthInitialLogged=true;else lease.HealthLaunchLogged=true;
                lease.HealthLastDecision=health;
                QuickThrowDiagnostics.Server(lease,"Health target="+lease.QuickTarget+" source="+(live?"Character":"ZDO")
                    +" hasHealth="+hasHealth+" zdoHealth="+(hasHealth?zdoHealth.ToString():"missing")
                    +" liveHealth="+(live?liveHealth.ToString():"unavailable")+" nativeDead="+(live?nativeDead.ToString():"unavailable")+" decision="+health);
            }
            if(health!="TargetConfirmed")return Refuse(lease,health);
            if(!TelekinesisDamagePolicy.PermittedPrefab(prefab,TelekinesisNetworkManager.Current.Config))return Refuse(lease,"TargetNotPermitted");
            if(!TelekinesisPermissions.Allowed(lease.PlayerId,target.GetPosition(),target.GetPosition(),0,true))return Refuse(lease,"TargetProtected");
            if(initial&&Vector3.Distance(caster.GetPosition(),NetworkCenter(target))>settings.Range)return Refuse(lease,"OutsideRange");
            var attacker=Find(lease.Character) as Player;
            if(live&&attacker) {if(!Legal(attacker,live))return Refuse(lease,"TargetNotHostile");
                if(initial&&!VisibleTarget(attacker.GetEyePoint(),attacker,live,null,out _))return Refuse(lease,"TargetOccluded");}
            else if(character is Player)
            {if(!caster.GetBool(ZDOVars.s_pvp,false)||!target.GetBool(ZDOVars.s_pvp,false))return Refuse(lease,"TargetNotHostile");}
            else if(!HostilePrefab(character,target))return Refuse(lease,"TargetNotHostile");
            if(initial&&live&&!attacker&&!VisibleTarget(caster.GetPosition()+Vector3.up*1.6f,null,live,null,out _))return Refuse(lease,"TargetOccluded");
            if(!initial)return true;
            var point=NetworkCenter(target);
            var eye=caster.GetPosition()+Vector3.up*1.6f;
            var nativePoint=caster.GetVec3(ZDOVars.s_lookTarget,Vector3.zero);
            var nativeLook=nativePoint==Vector3.zero?caster.GetRotation()*Vector3.forward:nativePoint-eye;
            var proposed=lease.QuickViewDirection;
            if(nativePoint==Vector3.zero)
            {nativeLook.y=0;proposed.y=0;} // Body rotation corroborates yaw only, not camera pitch.
            // The native head-look target corroborates the proposed camera ray.
            // Without that field, body yaw corroborates only horizontal aim.
            // A mismatch denies the assisted lock; ordinary crosshair aim survives.
            if(!QuickThrowPrediction.InCone(lease.QuickViewOrigin,lease.QuickViewDirection,point,settings.Angle,settings.Range+16))return Refuse(lease,"OutsideAimCone");
            if(Vector3.Distance(lease.QuickViewOrigin,eye)>16)return Refuse(lease,"CameraOriginMismatch");
            if(!TelekinesisThrowMath.Finite(nativeLook)||nativeLook.sqrMagnitude<0.1f)return Refuse(lease,"AimDataUnavailable");
            if(proposed.sqrMagnitude>0.001f&&Vector3.Angle(nativeLook,proposed)>settings.Angle+10)return Refuse(lease,"AimMismatch");
            lease.QuickTargetReason="TargetConfirmed";
            return true;
        }
        private static bool Refuse(TelekinesisLease lease,string reason){lease.QuickTargetReason=reason;return false;}
        internal static Vector3 Aim(Player player,TelekinesisTargetAdapter source,TelekinesisLease lease,float power)
        {
            var target=Find(lease.QuickTarget);
            if(!target)return ManualAim(lease,source,power,"TargetLost");
            if(!Legal(player,target))return ManualAim(lease,source,power,"TargetNotHostile");
            var point=Center(target);
            if(Vector3.Dot(point-source.Body.worldCenterOfMass,lease.QuickAim-source.Body.worldCenterOfMass)<=0)return ManualAim(lease,source,power,"TargetPassed");
            if(!VisibleTarget(source.Body.worldCenterOfMass,player,target,source.Body,out point))return ManualAim(lease,source,power,"TargetOccluded");
            if(!lease.Combat.Prediction){RecordAim(lease,source,power,point,point,0,"PredictionDisabled");return point;}
            var velocity=lease.Motion?.Sample(Center(target),target.GetVelocity(),Time.fixedTime)??target.GetVelocity();
            var predicted=PredictVisible(source.Body.worldCenterOfMass,source.Body.linearVelocity,power,lease.EffectiveQuickSpeed,point,velocity,
                source.Body.useGravity?Physics.gravity:Vector3.zero,lease.Combat.PredictionTime,true,player,target,source.Body,out var time,out var reason);
            RecordAim(lease,source,power,point,predicted,time,reason);
            return predicted;
        }
        private static void RecordAim(TelekinesisLease lease,TelekinesisTargetAdapter source,float power,Vector3 point,Vector3 predicted,float time,string reason)=>
            lease.Diagnostics?.Launch(point,predicted,time,source.Body.linearVelocity+TelekinesisThrowMath.ImpulseVelocity(source.Body.linearVelocity,
                predicted-source.Body.worldCenterOfMass,power,lease.EffectiveQuickSpeed),reason);
        private static Vector3 ManualAim(TelekinesisLease lease,TelekinesisTargetAdapter source,float power,string reason)
        {RecordAim(lease,source,power,lease.QuickAim,lease.QuickAim,0,lease.QuickTarget==ZDOID.None?"NoTarget":reason);return lease.QuickAim;}
        internal static Vector3 PredictVisible(Vector3 origin,Vector3 velocity,float power,float speed,Vector3 point,Vector3 targetVelocity,
            Vector3 gravity,float horizon,bool launching,Player player,Character target,Rigidbody body,out float time,out string reason)
        {
            var predicted=QuickThrowPrediction.Solve(origin,velocity,power,speed,point,targetVelocity,gravity,horizon,launching,out time,out reason);
            if(Visible(origin,predicted,player,target,body))return predicted;
            // Retry a shorter visible lead, then the already tested visible collider point.
            predicted=QuickThrowPrediction.Solve(origin,velocity,power,speed,point,targetVelocity,gravity,horizon*0.25f,launching,out time,out reason);
            if(Visible(origin,predicted,player,target,body))return predicted;
            time=0;reason="PredictionOccluded";return point;
        }
    }
}
