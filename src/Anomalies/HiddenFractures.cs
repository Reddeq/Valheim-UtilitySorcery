using System;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // One presentation state for both the screen fragments and their individual
    // sounds. Retreat re-arms a crack only beyond a small hysteresis margin.
    internal static class HiddenFractures
    {
        internal const int Count=6;
        private static readonly float[] Distances={27f,21f,15f,10f,6f,3.8f};
        internal static int Stage(int current,float distance)
        {
            if(float.IsNaN(distance) || float.IsInfinity(distance) || distance<0f)return 0;
            current=Math.Max(0,Math.Min(Count,current));
            while(current<Count && distance<=Distances[current])current++;
            while(current>0 && distance>Distances[current-1]+1.25f)current--;
            return current;
        }
        internal static float Pressure(int stage)=>Math.Max(0,Math.Min(Count,stage))/(float)Count;
        internal static float Repair(float age,float duration,float initial)
        {
            float t=Math.Max(0f,Math.Min(1f,age/Math.Max(.001f,duration)));
            return initial*(1f-t*t*(3f-2f*t));
        }
        internal static int RepairStage(float pressure)
            => Math.Max(0,Math.Min(Count,(int)Math.Ceiling(pressure*Count-.0001f)));

        // Reverse the first short glass transient, not the long falling
        // shards. Fade its ends to avoid a digital click.
        internal static float[] RepairSound(float[] samples,int rate,int channels)
        {
            if(channels<1 || rate<1 || samples==null)return Array.Empty<float>();
            int frames=Math.Min(samples.Length/channels,(int)(rate*.31f));
            var result=new float[frames*channels];
            for(int i=0;i<frames;i++)
            {
                float fade=Math.Min(1f,Math.Min(i/(rate*.018f),(frames-1-i)/(rate*.007f)));
                for(int c=0;c<channels;c++)result[i*channels+c]=samples[(frames-1-i)*channels+c]*fade;
            }
            return result;
        }    }
}
