using System;

namespace ReddeqsUtilitySorcery.Audio
{
    internal enum AnomalyAudioPhase { Approach, Pending, Absorbing, Departed }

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
        internal const float RecoverySeconds=2.5f;
        internal static float Smooth(float value)
        {
            float t=Math.Max(0f,Math.Min(1f,value));
            return t*t*(3f-2f*t);
        }
        // Complementary envelopes, driven by the actual riser duration.
        // Equal-power curves avoid a hollow mid-transition between cues.
        internal static float RiserGain(float progress)
            => .12f+.88f*(float)Math.Sin(Smooth(progress)*Math.PI*.5);
        internal static float HumDuringRiser(float progress)
            => progress>=1f?0f:(float)Math.Cos(Smooth(progress)*Math.PI*.5);

        internal struct Sequence
        {
            internal float Duck {get;private set;}
            internal float Hum {get;private set;}
            private bool held,recovering;
            private float heldDuck,heldHum,recoveryAge;

            internal void SuppressHum(){Hum=heldHum=0f;}
            internal void Tick(float proximity,AnomalyAudioPhase phase,float riserProgress,bool enabled,float dt)
            {
                if(!enabled){this=default;return;}
                if(phase==AnomalyAudioPhase.Pending || phase==AnomalyAudioPhase.Absorbing)
                {
                    if(!held)
                    {
                        held=true;recovering=false;
                        heldDuck=Duck;heldHum=Hum;
                    }
                    Duck=heldDuck;
                    Hum=phase==AnomalyAudioPhase.Pending?heldHum:heldHum*HumDuringRiser(riserProgress);
                    return;
                }
                if(held)
                {
                    held=false;
                    if(phase==AnomalyAudioPhase.Departed)
                    {
                        recovering=true;recoveryAge=0f;
                        Hum=0f;
                    }
                    else recovering=false; // rejected/cancelled claim: return to normal proximity
                }
                if(recovering)
                {
                    // Start exactly at the held level on the departure update.
                    // Subsequent frames ease to the user's normal baseline in
                    // 2.5 seconds, even if the remaining ritual tail ends sooner.
                    Duck=heldDuck*(1f-Smooth(recoveryAge/RecoverySeconds));
                    Hum=0f;
                    recoveryAge=Math.Min(RecoverySeconds,recoveryAge+Math.Max(0f,dt));
                    if(Duck<=0f)recovering=false;
                    return;
                }
                float target=phase==AnomalyAudioPhase.Departed?0f:proximity;
                Duck=Follow(Duck,target,.55f,RecoverySeconds,dt);
                Hum=Follow(Hum,target,.55f,1.25f,dt);
            }
        }
        internal static float Combined(float existing,float retained,float blend)
            => Math.Min(existing,1f-(1f-retained)*Math.Max(0f,Math.Min(1f,blend)));
    }
}
