using System;

namespace ReddeqsUtilitySorcery.Audio
{
    internal static class AnomalyAudioMix
    {
        internal const float FullDistance=2f;
        internal static float Proximity(float distance,float radius)
        {
            if(float.IsNaN(distance)||float.IsInfinity(distance)||distance<0f||radius<=FullDistance)return 0f;
            float t=Math.Max(0f,Math.Min(1f,(radius-distance)/(radius-FullDistance)));
            return t*t*(3f-2f*t);
        }
        internal static float Follow(float current,float target,float attack,float release,float dt)
        {
            float step=Math.Max(0f,dt)/Math.Max(.001f,target>current?attack:release);
            return current<target?Math.Min(target,current+step):Math.Max(target,current-step);
        }
        internal static float FocusBlend(float current,float target,bool absorbing,float dt,float release)
            => absorbing?0f:Follow(current,target,.55f,release,dt);
        internal static float Combined(float existing,float retained,float blend)
            => Math.Min(existing,1f-(1f-retained)*Math.Max(0f,Math.Min(1f,blend)));
    }
}
