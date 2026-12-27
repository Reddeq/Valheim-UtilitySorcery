using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // Private route state is scoped to one circle encounter. Forward hops always
    // improve on both the player's AND the bird's progress toward that circle.
    // Coming back to a genuinely lost player is a separate, rate-limited action.
    internal sealed class OdinRavenGuideRoute
    {
        internal const float Approach=5f, MaxLead=42f, RecoveryDistance=48f;
        internal const float OccludedDistance=26f, RecoveryDelay=7f, RearmTravel=14f;
        internal const float PreferredHop=34f, MinimumHop=8f;
        private const float ProgressMargin=2f;
        private static readonly float[] Steps={PreferredHop,28f,22f,16f,10f,MinimumHop};
        private static readonly float[] Angles={0f,20f,-20f,40f,-40f,60f,-60f};
        private float bestApproach=float.PositiveInfinity,lostAge;
        private Vector3 lastRecoveryPlayer;
        private bool hasRecovery;

        internal static bool PlayerAhead(Vector3 player,Vector3 bird,Vector3 circle)
            => OdinCircleSelection.Distance(player,bird)>Approach
                && OdinCircleSelection.Distance(player,circle)+4f<OdinCircleSelection.Distance(bird,circle);

        internal static bool ForwardCandidate(Vector3 player,Vector3 bird,Vector3 candidate,Vector3 circle)
        {
            float remaining=OdinCircleSelection.Distance(candidate,circle);
            float birdRemaining=OdinCircleSelection.Distance(bird,circle);
            float minHop=birdRemaining<=OdinCircleSelection.ArrivalDistance+4f?4f:MinimumHop;
            return OdinCircleSelection.Distance(player,candidate)<=MaxLead
                && OdinCircleSelection.Distance(bird,candidate)>=minHop-.1f
                && remaining+ProgressMargin<Math.Min(OdinCircleSelection.Distance(player,circle),
                    OdinCircleSelection.Distance(bird,circle));
        }

        // Try the candidates that actually get closest to the goal first, not
        // merely the longest radial offsets (which can lead sideways repeatedly).
        internal static IEnumerable<Vector3> ForwardCandidates(Vector3 player,Vector3 bird,Vector3 circle)
        {
            var origin=PlayerAhead(player,bird,circle)?player:bird;
            float remaining=OdinCircleSelection.Distance(origin,circle);
            if(remaining<=6f) return Enumerable.Empty<Vector3>();
            var toward=circle-origin; toward.y=0f;
            if(toward.sqrMagnitude<.001f) return Enumerable.Empty<Vector3>();
            toward.Normalize();
            // The final landing may approach the circle, never overshoot it.
            float limit=Math.Min(PreferredHop,remaining-4f);
            float minHop=remaining<=OdinCircleSelection.ArrivalDistance+4f?4f:MinimumHop;
            var list=new List<Vector3>(Steps.Length*Angles.Length);
            foreach(float length in Steps.Select(s=>Math.Min(s,limit)).Distinct())
            {
                if(length<minHop) continue;
                foreach(float angle in Angles)
                {
                    float rad=angle*Mathf.Deg2Rad;
                    float sin=(float)Math.Sin(rad),cos=(float)Math.Cos(rad);
                    var offset=new Vector3(toward.x*cos+toward.z*sin,0f,-toward.x*sin+toward.z*cos);
                    var candidate=origin+offset*length;
                    if(ForwardCandidate(player,bird,candidate,circle)) list.Add(candidate);
                }
            }
            return list.OrderBy(p=>OdinCircleSelection.Distance(p,circle));
        }

        // Sample actual ground between player and proposed perch in the caller.
        // Allow gradual elevation change but reject a cliff rather than forcing
        // every perch to have the player's exact current altitude.
        internal static bool WalkableGrade(Vector3 from,Vector3 to)
        {
            float horizontal=OdinCircleSelection.Distance(from,to);
            return horizontal>.01f && Mathf.Abs(to.y-from.y)<=horizontal*.85f+.35f;
        }

        internal bool ShouldRecover(Vector3 player,Vector3 bird,bool occluded,float dt)
        {
            float distance=OdinCircleSelection.Distance(player,bird);
            if(distance+1.5f<bestApproach)
            {
                bestApproach=distance;
                lostAge=0f;
            }
            // Track a retreat without treating it as progress; coming closer
            // again can then cancel recovery even after a short detour.
            else if(distance>bestApproach+3f) bestApproach=distance;
            bool lost=distance>RecoveryDistance || (occluded && distance>OccludedDistance);
            if(!lost) { lostAge=0f; return false; }
            lostAge+=Mathf.Clamp(dt,0f,.25f);
            // An obstruction briefly hiding a newly landed, distant raven is
            // expected. The player gets several seconds to follow its calls.
            float delay=distance>70f?2f:RecoveryDelay;
            return lostAge>=delay && (!hasRecovery ||
                OdinCircleSelection.Distance(player,lastRecoveryPlayer)>=RearmTravel);
        }

        internal void NoteHop() { bestApproach=float.PositiveInfinity; lostAge=0f; }
        internal void NoteRecovery(Vector3 player)
        { hasRecovery=true; lastRecoveryPlayer=player; NoteHop(); }
        internal void Reset() { hasRecovery=false; NoteHop(); }
    }
}
