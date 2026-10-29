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
        {
            if(!settings.Assist)return ZDOID.None;
            var id=ZDOID.None;var angle=float.PositiveInfinity;var distance=float.PositiveInfinity;
            foreach(var character in Character.GetAllCharacters())
            {
                if(!character)continue;
                var point=Center(character);var d=Vector3.Distance(player.transform.position,point);
                if(d>settings.Range||!QuickThrowPrediction.InCone(ray.origin,ray.direction,point,settings.Angle,settings.Range+16)
                    ||!Legal(player,character)||!Visible(player.GetEyePoint(),point,player,character))continue;
                var a=Vector3.Angle(ray.direction,point-ray.origin);var candidate=View(character).GetZDO().m_uid;
                if(!QuickThrowCombatRules.Prefer(a,d,candidate,angle,distance,id))continue;
                angle=a;distance=d;id=candidate;
            }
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
            if(settings==null||!settings.Assist||lease.QuickTarget==lease.Character)return false;
            var target=ZDOMan.instance.GetZDO(lease.QuickTarget);var prefab=TelekinesisNetworkObject.Prefab(target);
            var character=prefab?prefab.GetComponent<Character>():null;
            if(!character||target.GetFloat(ZDOVars.s_health,0)<=0
                ||!TelekinesisDamagePolicy.PermittedPrefab(prefab,TelekinesisNetworkManager.Current.Config)
                ||!TelekinesisPermissions.Allowed(lease.PlayerId,target.GetPosition(),target.GetPosition(),0,true))return false;
            if(initial&&Vector3.Distance(caster.GetPosition(),NetworkCenter(target))>settings.Range)return false;
            var live=Find(lease.QuickTarget);var attacker=Find(lease.Character) as Player;
            if(live&&attacker) {if(!Legal(attacker,live)||!Visible(attacker.GetEyePoint(),Center(live),attacker,live))return false;}
            else if(character is Player)
            {if(!caster.GetBool(ZDOVars.s_pvp,false)||!target.GetBool(ZDOVars.s_pvp,false))return false;}
            else if(!HostilePrefab(character,target))return false;
            if(live&&!attacker&&!Visible(caster.GetPosition()+Vector3.up*1.6f,Center(live),null,live))return false;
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
            if(!QuickThrowPrediction.InCone(lease.QuickViewOrigin,lease.QuickViewDirection,point,settings.Angle,settings.Range+16)
                ||Vector3.Distance(lease.QuickViewOrigin,eye)>16||!TelekinesisThrowMath.Finite(nativeLook)
                ||nativeLook.sqrMagnitude<0.1f||proposed.sqrMagnitude>0.001f&&Vector3.Angle(nativeLook,proposed)>settings.Angle+10)return false;
            return true;
        }
        internal static Vector3 Aim(Player player,TelekinesisTargetAdapter source,TelekinesisLease lease,float power)
        {
            var target=Find(lease.QuickTarget);
            if(!target||!Legal(player,target))return lease.QuickAim;
            var point=Center(target);
            if(Vector3.Dot(point-source.Body.worldCenterOfMass,lease.QuickAim-source.Body.worldCenterOfMass)<=0)return lease.QuickAim;
            if(!Visible(source.Body.worldCenterOfMass,point,player,target,source.Body))return lease.QuickAim;
            if(!lease.Combat.Prediction)return point;
            var predicted=QuickThrowPrediction.Aim(source.Body.worldCenterOfMass,source.Body.linearVelocity,power,lease.QuickSpeed,
                point,target.GetVelocity(),source.Body.useGravity?Physics.gravity:Vector3.zero,lease.Combat.PredictionTime);
            return Visible(source.Body.worldCenterOfMass,predicted,player,target,source.Body)?predicted:point;
        }
    }
}
