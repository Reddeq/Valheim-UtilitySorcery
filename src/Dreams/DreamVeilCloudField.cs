using System;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Fixed, anchored cloud samples. The native billboard renderer turns their
    // soft sprites towards the camera; these buffers never contain portal sheets.
    internal sealed class DreamVeilCloudField
    {
        internal struct Cloud
        {
            internal DreamPoint Center;
            internal float Width,Height,Rotation,Opacity;
        }
        internal readonly Cloud[] Clouds;
        private readonly Cloud[] anchors;
        private readonly float speed;
        internal DreamVeilCloudField(DreamVeilSettings settings,float width,float height)
        {
            Clouds=new Cloud[settings.CloudCount];anchors=new Cloud[Clouds.Length];speed=settings.noiseSpeed;
            int columns=Math.Max(2,Math.Min(Clouds.Length/2,(int)Math.Round(Math.Sqrt(Clouds.Length*width/height))));
            int rows=(Clouds.Length+columns-1)/columns;
            float w=width+2*settings.overlap,h=height+2*settings.overlap;
            for(int i=0;i<anchors.Length;i++)
            {
                int row=i/columns,column=i%columns,rowCount=Math.Min(columns,anchors.Length-row*columns);
                float z=(float)(((i+.5)*.61803398875)%1-.5)*settings.depth*.9f;
                anchors[i]=new Cloud {
                    Center=DreamFloorPlanner.P(w*((column+.5f)/rowCount-.5f),h*((row+.5f)/rows-.5f),z),
                    Width=w/rowCount*1.9f,Height=h/rows*1.9f,Rotation=i*2.399963f };
            }
            Update(0);
        }
        internal void Update(float seconds)
        {
            float t=seconds*speed;
            for(int i=0;i<Clouds.Length;i++)
            {
                var cloud=anchors[i];float a=DreamVeilSurface.Noise(i*3.7f,t*.037f,101);
                float b=DreamVeilSurface.Noise(t*.029f,i*5.3f,311);
                cloud.Center.x+=(a-.5f)*.04f;cloud.Center.y+=(b-.5f)*.04f;
                cloud.Width*=.94f+.12f*a;cloud.Height*=.94f+.12f*b;
                cloud.Rotation+=(a-.5f)*.16f;cloud.Opacity=.85f+.15f*b;
                Clouds[i]=cloud;
            }
        }
        // Facing billboards point at the eye individually. Eye distance, unlike
        // view-depth, does not change when the camera turns at a fixed position.
        internal static float NearOpacity(DreamPoint camera,DreamPoint cloud,float nearClip)
            =>DreamVeilSurface.Smooth(((float)Math.Sqrt(DreamPassageGraph.Squared(camera,cloud))-nearClip-.025f)/.22f);
        internal static float SpriteAlpha(float u,float v)
        {
            float x=u*2-1,y=v*2-1;
            if(Math.Abs(x)>=1 || Math.Abs(y)>=1)return 0;
            float radius=(float)Math.Sqrt(x*x+y*y);
            float large=DreamVeilSurface.Noise(u*3.7f,v*4.1f,703);
            float fine=DreamVeilSurface.Noise(u*12.3f,v*11.7f,911);
            float edge=1-DreamVeilSurface.Smooth((radius+(large-.5f)*.18f*Math.Min(1,radius)-.15f)/.85f);
            return edge*(.7f+.2f*large+.1f*fine);
        }
    }
}
