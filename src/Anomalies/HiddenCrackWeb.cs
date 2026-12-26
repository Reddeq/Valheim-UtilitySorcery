using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Geometry of chipped glass surrounding the aperture. The roots follow
    // actual jagged edges, and each crack tapers into the intact pane.
    internal sealed class HiddenCrackWeb
    {
        private static readonly int[] Left={1,3,5,7,9,11},Right={2,4,6,8,10};
        internal readonly List<Vector3> Vertices=new List<Vector3>(1400);
        internal readonly List<Color> Colors=new List<Color>(1400);
        internal readonly List<int> Triangles=new List<int>(3200);

        private static float Noise(int seed)
        {
            uint x=unchecked((uint)seed*747796405u+2891336453u);
            x=(x^(x>>16))*2246822519u;x^=x>>13;
            return (x&65535u)/65535f;
        }
        internal void Generate(Vector3[] edge,float opening,float closing)
        {
            Vertices.Clear();Colors.Clear();
            float extent=(.72f+.42f*opening)*Math.Max(0f,1f-closing);
            if(extent<.015f){Triangles.Clear();return;}
            Side(edge,Left,-1,extent,opening);
            Side(edge,Right,1,extent,opening);
            // The generic ribbon index pattern only depends on the number of
            // ribbons, not their positions; keep it through normal animation.
            if(Triangles.Count!=(Vertices.Count/8)*18)
            {
                Triangles.Clear();
                for(int i=0;i<Vertices.Count;i+=8)
                for(int k=0;k<3;k++)
                {
                    Triangles.Add(i+k);Triangles.Add(i+k+1);Triangles.Add(i+k+4);
                    Triangles.Add(i+k+4);Triangles.Add(i+k+1);Triangles.Add(i+k+5);
                }
            }
        }
        private void Side(Vector3[] edge,int[] rows,int sign,float extent,float opening)
        {
            Vector3 lastMiddle=default;
            for(int j=0;j<rows.Length;j++)
            {
                int row=rows[j],seed=row*19+(sign>0?99:0);
                Vector3 root=edge[row*2+(sign>0?1:0)]+new Vector3(0,0,.014f);
                float span=(.4f+.72f*Noise(seed+3))*extent;
                float vertical=(row-6)*.105f+(Noise(seed+5)-.5f)*.48f;
                Vector3 prev=root,mid=root;
                for(int k=1;k<=4;k++)
                {
                    float t=k*.25f;
                    Vector3 next=root+new Vector3(sign*span*t,
                        span*(vertical*t+(Noise(seed+k*17)-.5f)*.19f*t),0);
                    float w=(.021f+.008f*opening)*extent;
                    Ribbon(prev,next,w*(1f-(k-1)*.23f),w*(1f-k*.23f),.82f);
                    if(k==2 || k==3)
                    {
                        // Offshoots originate on the parent, never floating.
                        float angle=(Noise(seed+k*31)>.5f?1f:-1f);
                        float forkLen=span*(.24f+.18f*Noise(seed+k*7));
                        Vector3 elbow=next+new Vector3(sign*forkLen*.38f,angle*forkLen*.51f,0);
                        Vector3 end=elbow+new Vector3(sign*forkLen*.54f,angle*forkLen*.35f,0);
                        Ribbon(next,elbow,w*.42f,w*.24f,.62f);
                        Ribbon(elbow,end,w*.24f,w*.025f,.54f);
                    }
                    if(k==2)mid=next;
                    prev=next;
                }
                // A few uneven circumferential links make a web, rather
                // than a regular starburst or a second aperture outline.
                if(j>0 && (seed%4)!=0 && (mid-lastMiddle).sqrMagnitude<.95f*extent*extent)
                {
                    Vector3 bend=(mid+lastMiddle)*.5f+new Vector3(sign*.09f*extent,(Noise(seed)-.5f)*.09f*extent,0);
                    float w=.009f*extent;
                    Ribbon(lastMiddle,bend,w,w*.8f,.48f);
                    Ribbon(bend,mid,w*.8f,w,.48f);
                }
                lastMiddle=mid;
            }
        }
        private void Ribbon(Vector3 a,Vector3 b,float wa,float wb,float alpha)
        {
            float dx=b.x-a.x,dy=b.y-a.y;
            float length=(float)Math.Sqrt(dx*dx+dy*dy);
            if(length<.0001f)return;
            Vector3 normal=new Vector3(-dy/length,dx/length,0);
            End(a,normal,wa,alpha);
            End(b,normal,wb,alpha);
        }
        private void End(Vector3 point,Vector3 normal,float width,float alpha)
        {
            Vertices.Add(point-normal*width);
            Vertices.Add(point-normal*width*.24f);
            Vertices.Add(point+normal*width*.24f);
            Vertices.Add(point+normal*width);
            // Contrast across the crack makes it look like two glass faces,
            // not a uniform luminous wire. Transparent outer edges anti-alias it.
            Colors.Add(new Color(.10f,.13f,.15f,0f));
            Colors.Add(new Color(.12f,.15f,.17f,alpha*.65f));
            Colors.Add(new Color(.86f,.91f,.93f,alpha*.83f));
            Colors.Add(new Color(.86f,.91f,.93f,0f));
        }
    }
}
