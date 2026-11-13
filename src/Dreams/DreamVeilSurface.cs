using System;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Shared, reusable CPU buffers. No Unity objects are needed for geometry/noise tests.
    internal sealed class DreamVeilSurface
    {
        internal readonly DreamPoint[] Vertices;
        internal readonly float[] Alpha;
        internal readonly int[] Triangles;
        internal readonly float[] U,V,Edge;
        private readonly int layer;
        private readonly float speed;
        private readonly float bend;
        internal const int Columns=12,Rows=16;
        internal DreamVeilSurface(DreamVeilSettings settings,float maximumWidth,float maximumHeight,int layer,bool legacy=false)
        {
            this.layer=layer;speed=settings.noiseSpeed;
            bend=Math.Min(.035f,settings.layers<=1?.035f:settings.depth/(settings.layers-1)*.3f);
            // Extra border rows put the entire alpha ramp in the wall overlap,
            // even when a regular grid cell would be wider than the overlap.
            float featherX=settings.overlap/(maximumWidth+2*settings.overlap)*.65f;
            float featherY=settings.overlap/(maximumHeight+2*settings.overlap)*.65f;
            var xs=Coordinates(Columns,legacy?0:featherX);var ys=Coordinates(Rows,legacy?0:featherY);
            int count=xs.Length*ys.Length;Vertices=new DreamPoint[count];Alpha=new float[count];
            U=new float[count];V=new float[count];Edge=new float[count];
            Triangles=new int[(xs.Length-1)*(ys.Length-1)*6];int index=0;
            for(int y=0;y<ys.Length;y++)for(int x=0;x<xs.Length;x++)
            {
                int i=y*xs.Length+x;float u=xs[x],v=ys[y];U[i]=u;V[i]=v;
                Vertices[i]=DreamFloorPlanner.P(u-.5f,v-.5f,0);
                Edge[i]=legacy ? Smooth(Math.Min(Math.Min(u,1-u),Math.Min(v,1-v))*9)
                    : featherX==0 || featherY==0 ? 1 : Smooth(Math.Min(u,1-u)/featherX)*Smooth(Math.Min(v,1-v)/featherY);
                if(x==xs.Length-1 || y==ys.Length-1)continue;
                Triangles[index++]=i;Triangles[index++]=i+xs.Length;Triangles[index++]=i+1;
                Triangles[index++]=i+1;Triangles[index++]=i+xs.Length;Triangles[index++]=i+xs.Length+1;
            }
            Update(0);
        }
        private static float[] Coordinates(int cells,float feather)
        {
            if(feather<=0){var regular=new float[cells+1];for(int i=0;i<=cells;i++)regular[i]=(float)i/cells;return regular;}
            var values=new float[cells+3];values[0]=0;values[values.Length-1]=1;
            for(int i=0;i<=cells;i++)values[i+1]=feather+(1-2*feather)*i/cells;
            return values;
        }
        internal static float Smooth(float t) {t=Math.Max(0,Math.Min(1,t));return t*t*(3-2*t);}
        internal static float LayerOffset(int layer,int count,float depth)=>count<=1?0:depth*((float)layer/(count-1)-.5f);
        internal static float LayerOpacity(float density,int count)=>(float)(1-Math.Pow(1-density,1d/count));
        internal static float NearOpacity(float planeDistance)=>.6f+.4f*Smooth(Math.Abs(planeDistance)/.45f);
        internal void Update(float seconds)
        {
            float t=seconds*speed,phase=layer*17.137f;
            for(int i=0;i<Alpha.Length;i++)
            {
                float u=U[i],v=V[i];
                float fine=Noise(u*8.1f+phase-t*.019f,v*9.3f-phase+t*.027f,layer+71);
                float large=Noise(u*2.8f+phase+t*(.012f+layer*.003f)+(fine-.5f)*.32f,
                    v*3.6f-phase-t*(.018f-layer*.002f),layer+19);
                Alpha[i]=Edge[i]*(.35f+.85f*large)*(.8f+.3f*fine);
                // Only bend in depth: portal bounds and the opaque border stay fixed.
                Vertices[i].z=(large-.5f)*bend+(fine-.5f)*bend*.35f;
            }
        }
        internal static float Noise(float x,float y,int seed)
        {
            int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y);float tx=Smooth(x-ix),ty=Smooth(y-iy);
            float a=Hash(ix,iy,seed),b=Hash(ix+1,iy,seed),c=Hash(ix,iy+1,seed),d=Hash(ix+1,iy+1,seed);
            return (a+(b-a)*tx)*(1-ty)+(c+(d-c)*tx)*ty;
        }
        private static float Hash(int x,int y,int seed)
        {
            unchecked {uint n=(uint)(x*374761393+y*668265263+seed*1442695041);n=(n^(n>>13))*1274126177;return (n^(n>>16))/4294967295f;}
        }
    }
}
