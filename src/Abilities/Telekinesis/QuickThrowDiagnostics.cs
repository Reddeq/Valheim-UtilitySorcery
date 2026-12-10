using UnityEngine;
using ReddeqsUtilitySorcery.Effects;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // One bounded record owned by the operation; no global history or frame logging.
    internal sealed class QuickThrowDiagnostics
    {
        private readonly string id;
        private readonly bool logging,visuals;
        private bool finished,confirmed,aimRecorded,launchLogged,visualFailed;
        private Vector3 direct,predicted,expected;
        private float flightTime;
        private string predictionReason;
        internal float SteeringSeconds,Turn;
        internal string SteeringStop="NotStarted";
        internal Vector3 Closest;
        internal float ClosestDistance=float.PositiveInfinity;
        internal QuickThrowDiagnostics(string id)
        {
            this.id=id;var c=QuickThrowService.Current?.Config;
            logging=c?.CombatDiagnostics.Value==true;visuals=c?.CombatDebugVisuals.Value==true;
        }
        internal void Selection(TelekinesisTargetAdapter item,ZDOID target,string reason,float distance,float angle)
            {if(logging)Log("Selection item="+item.Body.name+" mass="+item.Body.mass+" proposed="+target+" reason="+reason+" distance="+distance+" angle="+angle);}
        internal void Confirm(TelekinesisLease lease)
        {
            if(confirmed||lease.Phase==TelekinesisPhase.Requesting)return;confirmed=true;
            if(logging)Log("Authorization target="+lease.QuickTarget+" reason="+lease.QuickTargetReason);
            if(visuals)
            {
                var target=QuickThrowCombatTargeting.Find(lease.QuickTarget);
                if(target)Mark(QuickThrowCombatTargeting.Center(target));
            }
        }
        internal void Launch(Vector3 direct,Vector3 predicted,float time,Vector3 speed,string reason)
        {
            if(aimRecorded)return;aimRecorded=true;this.direct=direct;this.predicted=predicted;flightTime=time;expected=speed;predictionReason=reason;
            Mark(predicted);
        }
        internal void ActualLaunch(Vector3 velocity,string sample="FirstIntegratedFixedUpdate")
        {
            if(launchLogged||!aimRecorded)return;launchLogged=true;
            if(logging)Log("Launch aim="+direct+" lead="+predicted+" flightTime="+flightTime+" expectedVelocity="+expected+" observedVelocity="+velocity+" sample="+sample+" reason="+predictionReason);
        }
        internal void Finish(string reason)
        {
            if(finished)return;finished=true;
            if(logging)Log("Result="+reason+" steeringSeconds="+SteeringSeconds+" turn="+Turn+" steeringStop="+SteeringStop
                +" closestSurfaceGap="+ClosestDistance+" closestPoint="+Closest);
            if(reason=="NearMiss")Mark(Closest);
        }
        internal void Mark(Vector3 point)
        {
            if(!visuals||visualFailed||!TelekinesisThrowMath.Finite(point))return;
            try{QuickThrowDebugMarker.Show(point);}
            catch(System.Exception error){visualFailed=true;TelekinesisNetworkManager.Current?.Log?.LogWarning("QuickThrow diagnostic marker failed: "+error.Message);}
        }
        private void Log(string message)
        {if(logging)TelekinesisNetworkManager.Current?.Log?.LogInfo("QuickThrow combat "+id+" "+message);}
        internal static void Server(TelekinesisLease lease,string message)
        {if(lease.Quick&&QuickThrowService.Current?.Config.CombatDiagnostics.Value==true)
            TelekinesisNetworkManager.Current?.Log?.LogInfo("QuickThrow combat "+lease.Id+" server "+message);}
        internal static void AttemptFailed(string reason)
        {if(QuickThrowService.Current?.Config.CombatDiagnostics.Value==true)new QuickThrowDiagnostics(System.Guid.NewGuid().ToString("N")).Finish(reason);}
        // One reason per failed deliberate activation, never called from
        // per-frame HUD availability. Rate-limit repeated failures.
        private static float nextRejectionLog;
        internal static void Rejected(string reason)
        {
            if(QuickThrowService.Current?.Config.DebugLogging.Value!=true)return;
            if(Time.realtimeSinceStartup<nextRejectionLog)return;
            nextRejectionLog=Time.realtimeSinceStartup+0.5f;
            TelekinesisNetworkManager.Current?.Log?.LogDebug("QuickThrow rejected: "+reason);
        }
        internal static void Inventory(string message)
        {
            var config=QuickThrowService.Current?.Config;
            if(config?.CombatDiagnostics.Value==true || config?.DebugLogging.Value==true)
                TelekinesisNetworkManager.Current?.Log?.LogInfo("QuickThrow inventory "+message);
        }
    }
    // Uses the existing particle pool/material. Bounded local markers, no colliders/HUD.
    internal sealed class QuickThrowDebugMarker : MonoBehaviour
    {
        private static int count;
        internal static SorceryParticles Particles;
        private SorceryParticles owner;
        private ParticleSystem particles;
        private float until;
        internal static void Show(Vector3 point)
        {
            if(count>=8||Particles==null)return;
            var obj=new GameObject("QuickThrow diagnostic marker");obj.transform.position=point;
            var marker=obj.AddComponent<QuickThrowDebugMarker>();marker.until=Time.unscaledTime+0.6f;count++;
            marker.owner=Particles;marker.particles=Particles.Create(obj.transform,"QuickThrow marker particles");
            foreach(var axis in new[]{Vector3.up,Vector3.right,Vector3.forward})
                for(var i=-2;i<=2;i++)SorceryParticles.Emit(marker.particles,point+axis*(i*0.05f),Vector3.zero,Color.cyan,0.6f,0.04f);
        }
        private void Update()
        {
            if(Time.unscaledTime>=until||QuickThrowService.Current?.Config.CombatDebugVisuals.Value!=true){Destroy(gameObject);return;}
        }
        private void OnDestroy()
        {
            count--;
            if(particles&&owner==Particles){particles.transform.SetParent(null,false);owner.Release(particles);}
        }
    }
}
