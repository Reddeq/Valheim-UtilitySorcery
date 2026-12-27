using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ReddeqsUtilitySorcery.Progression
{
    // Only the guide owns the path. Skeletal animation cannot displace it.
    internal static class OdinRavenFlight
    {
        internal const float MaxDistance = 48f;
        internal static float Duration(float distance) => Mathf.Clamp(distance / 6f + .45f, 1.15f, 9f);
        internal static float Ease(float t) { t = Mathf.Clamp01(t); return t*t*(3f-2f*t); }
        internal static float Coast(float time, float duration)
        {
            // A short respite around the crown of the arc, longer on distant hops.
            float window = Mathf.Min(1.05f,(duration-1.6f)*.27f);
            return window<=0f ? 0f : RavenFlightMotion.Ramp(window,window*.52f,Mathf.Abs(time-duration*.56f));
        }
        internal static float Lift(float t,float height) => 4f*t*(1f-t)*height;

        internal static Vector3 Position(Vector3 from, Vector3 to, float t, float height)
        {
            t = Mathf.Clamp01(t);
            return Vector3.Lerp(from,to,Ease(t)) + Vector3.up * Lift(t,height);
        }

        internal static bool TryArc(Vector3 from, Vector3 to, Func<Vector3,Vector3,bool> clear, out float height)
        {
            height = 0f;
            float distance = Vector3.Distance(from,to);
            if (distance < .5f || distance > MaxDistance || clear == null) return false;
            foreach (float lift in new[] { Mathf.Clamp(distance*.18f,1.7f,3.8f), 5f, 7f })
            {
                var previous = from;
                bool valid = true;
                int steps = Mathf.Clamp(Mathf.CeilToInt(distance/1.5f),12,40);
                for (int i=1;i<=steps;i++)
                {
                    var next = Position(from,to,(float)i/steps,lift);
                    if (!clear(previous,next)) { valid=false; break; }
                    previous=next;
                }
                if (valid) { height=lift; return true; }
            }
            return false;
        }
    }

    // Only idle is sampled. The flight rig uses the private skin's neutral bind pose.
    internal sealed class OdinRavenFlightPose
    {
        private struct BonePose
        {
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal Vector3 Scale;
            internal static BonePose Read(Transform t) => new BonePose
                { Position=t.localPosition, Rotation=t.localRotation, Scale=t.localScale };
            internal void Write(Transform t)
            { t.localPosition=Position; t.localRotation=Rotation; t.localScale=Scale; }
            internal static BonePose Blend(BonePose a,BonePose b,float weight) => new BonePose
            {
                Position=Vector3.Lerp(a.Position,b.Position,weight),
                Rotation=Quaternion.Slerp(a.Rotation,b.Rotation,weight),
                Scale=Vector3.Lerp(a.Scale,b.Scale,weight)
            };
        }

        private readonly Transform[] bones;
        private readonly BonePose[][] idle;
        private readonly RavenFlightRig rig;
        private RavenFlightMotion motion;
        private readonly float idleLength;
        private BonePose[] departure;
        internal float HeadingOffset => rig.HeadingOffset;
        private OdinRavenFlightPose(Transform[] bones,RavenFlightRig rig,BonePose[][] idle,float idleLength)
        { this.bones=bones; this.rig=rig; this.idle=idle; this.idleLength=idleLength; }

        private static BonePose[] Read(Transform[] transforms) => transforms.Select(BonePose.Read).ToArray();

        private static void Sample(Animator animator,AnimationClip clip,float[] times,Action<int> capture)
        {
            var graph=PlayableGraph.Create("Private Hugin pose sampling");
            try
            {
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var playable=AnimationClipPlayable.Create(graph,clip);
                playable.SetApplyFootIK(false);
                playable.SetApplyPlayableIK(false);
                var output=AnimationPlayableOutput.Create(graph,"Native Hugin pose",animator);
                output.SetSourcePlayable(playable);
                graph.Play();
                playable.SetSpeed(0);
                for (int i=0;i<times.Length;i++)
                {
                    playable.SetTime(times[i]);
                    graph.Evaluate(0f);
                    capture(i);
                }
            }
            finally { if (graph.IsValid()) graph.Destroy(); }
        }

        internal static OdinRavenFlightPose Create(Transform actor,Animator[] animators)
        {
            foreach (var animator in animators)
            {
                if (!animator || !animator.runtimeAnimatorController) continue;
                var clips=animator.runtimeAnimatorController.animationClips;
                var rest=clips.FirstOrDefault(c=>c && c.name=="HuginIdle");
                if (!rest || rest.length<=0f) continue;
                var hip=animator.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Hip");
                if (!hip || !hip.parent) continue;
                var bones=hip.GetComponentsInChildren<Transform>(true);
                var skin=animator.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .FirstOrDefault(s=>s.sharedMesh && Array.IndexOf(s.bones,hip)>=0);
                if (!skin) continue;
                var rig=actor.GetComponentsInChildren<Transform>(true);
                var snapshot=Read(rig);
                var wasEnabled=animators.Select(a=>a && a.enabled).ToArray();
                var baseHip=BonePose.Read(hip);
                var baseBones=Read(bones);
                var idleFrames=new BonePose[24][];
                bool success=false;
                try
                {
                    animator.enabled=true;
                    animator.applyRootMotion=false;
                    animator.fireEvents=false;
                    Sample(animator,rest,Enumerable.Range(0,idleFrames.Length)
                        .Select(i=>i*rest.length/idleFrames.Length).ToArray(),i=>
                    {
                        idleFrames[i]=Read(bones);
                        idleFrames[i][0].Position=baseHip.Position;
                        for(int b=0;b<bones.Length;b++) idleFrames[i][b].Scale=baseBones[b].Scale;
                    });
                    // Measure the resting forward axis in the actual clone, including
                    // any import rotation between the actor and the armature.
                    for(int i=0;i<rig.Length;i++) if(rig[i]) snapshot[i].Write(rig[i]);
                    for(int i=0;i<bones.Length;i++) idleFrames[0][i].Write(bones[i]);
                    var flightRig=new RavenFlightRig(actor,skin,hip);
                    success=true;
                    return new OdinRavenFlightPose(bones,flightRig,idleFrames,rest.length);
                }
                finally
                {
                    // Restoring the whole private hierarchy prevents the clip's
                    // animated Armature transform from escaping into world motion.
                    for(int i=0;i<animators.Length;i++)
                        if(animators[i]) animators[i].enabled=!success && wasEnabled[i];
                    for(int i=0;i<rig.Length;i++) if(rig[i]) snapshot[i].Write(rig[i]);
                }
            }
            return null;
        }

        internal void Begin()
        {
            departure=Read(bones);
            motion=default;
        }
        private static BonePose At(BonePose[][] frames,float frame,int bone)
        {
            int a=Mathf.FloorToInt(frame)%frames.Length;
            return BonePose.Blend(frames[a][bone],frames[(a+1)%frames.Length][bone],frame-Mathf.Floor(frame));
        }

        internal bool Drive(float dt,Vector3 velocity,float yawRate,float glide,float contact=float.PositiveInfinity,
            float clearance=float.PositiveInfinity)
        {
            motion.Step(dt,velocity,yawRate,glide,contact,clearance/rig.Length);
            float blend=RavenFlightMotion.Ramp(0f,.42f,motion.Age);
            for(int i=0;i<bones.Length;i++)
            {
                if(!bones[i]) continue;
                var ground=blend>=1f ? idle[0][i] : BonePose.Blend(departure[i],idle[0][i],blend);
                ground.Write(bones[i]);
            }
            rig.Apply(motion);
            return motion.Downstroke;
        }

        internal void Rest(float elapsed)
        {
            float frame=Mathf.Repeat(elapsed,idleLength)/idleLength*idle.Length;
            for (int b=0;b<bones.Length;b++)
                if(bones[b]) At(idle,frame,b).Write(bones[b]);
        }
    }
}
