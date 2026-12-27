using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // One clock per bird. Inputs describe motion, never a particular route or target.
    internal struct RavenFlightMotion
    {
        internal const float PushOff = .2f, Fold = .36f;
        internal float Age, Phase, Climb, Turn, Glide, Brake, Launch, Spread, Tuck, Load, Reach, Air, Room;
        internal bool Downstroke;

        internal static float Ramp(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x-a)/(b-a));
            return t*t*(3f-2f*t);
        }

        // Signed seconds to foot contact; +infinity is sustained, free flight.
        internal void Step(float dt, Vector3 velocity, float yawRate, float glide, float contact,
            float clearanceInBodyLengths=float.PositiveInfinity)
        {
            float previousAge=Age;
            Age = Mathf.Min(Age+dt,1f);
            float speed = Mathf.Sqrt(velocity.x*velocity.x + velocity.z*velocity.z);
            float response = 1f-Mathf.Exp(-dt*9f);
            float slope = velocity.y/Mathf.Max(3f, speed*.65f);
            Climb += (Mathf.Clamp(slope,-1f,1f)-Climb)*response;
            Turn += (Mathf.Clamp(yawRate/95f,-1f,1f)-Turn)*response;
            Brake = Ramp(.76f,.09f,contact);
            Launch = 1f-Ramp(PushOff,PushOff+.52f,Age);
            float coast = Mathf.Clamp01(glide)*Ramp(2f,5f,speed)*(1f-Ramp(.05f,.65f,Climb));
            Glide += (coast*(1f-Launch)*(1f-Brake)-Glide)*response;
            Spread = Ramp(.025f,PushOff+.04f,Age)*Ramp(-Fold,.015f,contact);
            Tuck = Ramp(PushOff+.04f,PushOff+.4f,Age)*Ramp(.12f,.58f,contact);
            Reach = Ramp(.52f,.14f,contact)*Ramp(0f,.12f,contact);
            Air = Ramp(PushOff,PushOff+.16f,Age)*Ramp(0f,.105f,contact);
            Room = Ramp(.22f,2.55f,clearanceInBodyLengths);
            // Compress before springing, then absorb the weight after the feet arrive.
            Load = Ramp(0f,.095f,Age)*Ramp(PushOff,.095f,Age)
                + Ramp(0f,-.09f,contact)*Ramp(-Fold,-.09f,contact);
            float frequency = 2.65f + .8f*Launch + .52f*Climb + .32f*Brake - .35f*Ramp(5f,10f,speed);
            float previous = Phase;
            Phase = Mathf.Repeat(Phase + frequency*Mathf.Max(0f,dt-Mathf.Max(0f,PushOff-previousAge)),1f);
            Downstroke = (previous<.12f && Phase>=.12f || previous>Phase && Phase>=.12f)
                && Glide<.45f && Brake<.85f;
        }

        // A shorter power stroke and a longer recovery, still periodic in speed.
        internal float Beat(float lag)
        {
            float angle=(Phase-lag)*2f*Mathf.PI;
            return Mathf.Cos(angle+.19f*(1f-Mathf.Cos(angle)));
        }
        internal float Power => (1f-Glide)*(1f-Brake);
        internal float Bank => (9f+25f*Room)*Turn*Air*(1f-.76f*Brake);
        internal float Pitch => -11f + 16f*Climb*(1f-Brake) + 10f*Launch + 22f*Brake - 2.6f*Power*Beat(.08f);
        internal float Gaze => -5f + 10f*Climb*(1f-Brake) - 5f*Brake + .9f*Power*Beat(.16f);

        // Values are absolute panel angles in the bird's frame, not additive joint angles.
        // The elbow leads the wrist; the tips trail and sweep back on the return stroke.
        internal void Wing(float side, out float arm, out float elbow, out float wrist,
            out float sweep, out float twist)
        {
            float recovery = .5f+.5f*Beat(.73f);
            float effort = 1f+.24f*Launch+.1f*Climb-.12f*Turn*side;
            float amplitude = Power*effort;
            float trim = 3.5f*side*Turn + 2f*Glide*Beat(.04f*side);
            arm = 10f + 39f*amplitude*Beat(0f) + 27f*Brake + trim;
            elbow = 6f + amplitude*(48f*Beat(.046f)+11f*recovery) + 25f*Brake + trim;
            wrist = 1f + amplitude*(54f*Beat(.102f)-15f*recovery) + 16f*Brake + trim;
            // Until the tips clear the ground, drive from a higher shoulder and
            // break the wrist early rather than clipping or clamping a joint.
            float low=(1f-Room)*Power;
            arm += low*(10f-.19f*arm);
            elbow += low*(14f-.26f*elbow);
            wrist += low*(22f-.43f*wrist);
            sweep = 5f + 26f*Power*recovery + 7f*Glide - 14f*Brake + 6f*side*Turn;
            twist = 13f*Power*Beat(.22f) - 15f*Power*recovery + 20f*Brake;
        }
    }
}
