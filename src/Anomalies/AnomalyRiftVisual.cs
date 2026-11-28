using System;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Local, depth-tested world geometry. Use the same native unlit material
    // proven by the Mark and resource halos. No post-profile edits, screen
    // grab, extra cameras, real lights, physics or networking.
    internal sealed class AnomalyRiftVisual : IDisposable
    {
        internal const float Height = 2.7f, Width = 1.8f;
        private const int Threads = 4, Segments = 40, Columns = 4;
        private readonly Transform parent;
        private readonly ManualLogSource log;
        private GameObject actor;
        private Transform core, aura, groundA, groundB;
        private Mesh quad, ribbons, glyphMesh;
        private Material coreMat, auraMat, fogMat, threadMat, glyphMatA, glyphMatB;
        private Texture2D coreTex, auraTex, fogTex;
        private Transform glyphA, glyphB;
        private bool unavailable;
        private readonly Vector3[] vertices = new Vector3[Threads*(Segments+1)*Columns];
        private readonly Color[] colors = new Color[Threads*(Segments+1)*Columns];
        private readonly Vector3[] points = new Vector3[Segments+1];
        internal AnomalyRiftVisual(Transform parent, ManualLogSource log)
        { this.parent = parent; this.log = log; }

        internal static float DistanceWeight(float distance)
        {
            float t = Math.Max(0f,Math.Min(1f,(distance-5f)/25f));
            return t*t*(3f-2f*t);
        }

        internal bool Tick(Vector3 center,float distance)
        {
            if (unavailable) return false;
            var camera = Utils.GetMainCamera();
            if (!camera) { Hide(); return false; }
            try
            {
                if (!actor) Build();
                if (!actor) return false;
                float t = Time.unscaledTime;
                float far = DistanceWeight(distance);
                float breath = .98f+.035f*Mathf.Sin(t*1.65f);
                // Keep the pivot at the authoritative interaction point.
                // Upright billboard: no horizontal portal or camera-facing tilt.
                Vector3 facing = camera.transform.position-center;
                facing.y = 0f;
                if (facing.sqrMagnitude < .0001f) facing = -camera.transform.forward;
                facing.y = 0f;
                if (facing.sqrMagnitude < .0001f) facing = Vector3.forward;
                actor.transform.SetPositionAndRotation(center,Quaternion.LookRotation(facing.normalized,Vector3.up));
                float scale = 1f+.10f*far;
                actor.transform.localScale = Vector3.one*scale;
                core.localPosition = Vector3.up*.12f;
                core.localRotation = Quaternion.Euler(0,0,3.8f*Mathf.Sin(t*.73f));
                core.localScale = new Vector3(Width*breath,Height*breath,1f);
                coreMat.color = new Color(1f,1f,1f,.94f+.06f*far);
                aura.localPosition = new Vector3(0,.12f,-.09f);
                aura.localRotation = Quaternion.Euler(0,0,9f*Mathf.Sin(t*.45f));
                aura.localScale = new Vector3(Width*1.20f*breath,Height*1.06f,1f);
                auraMat.color = new Color(.86f,.69f,.44f,.53f+.17f*far);
                // Low drifting wisps deliberately use upright quads so uneven
                // terrain does not bury a single horizontal ground decal.
                groundA.localPosition = new Vector3(Mathf.Sin(t*.46f)*.24f,-.91f,-.12f);
                groundB.localPosition = new Vector3(Mathf.Cos(t*.41f)*.28f,-.78f,.07f);
                groundA.localScale = new Vector3(2.2f,.58f,1f);
                groundB.localScale = new Vector3(1.7f,.45f,1f);
                groundA.localRotation = Quaternion.Euler(0,0,4f*Mathf.Sin(t*.5f));
                groundB.localRotation = Quaternion.Euler(0,0,-6f*Mathf.Sin(t*.37f));
                fogMat.color = new Color(.62f,.57f,.44f,.38f+.10f*far);

                UpdateThreads(t,far,actor.transform.InverseTransformPoint(camera.transform.position));
                UpdateGlyph(glyphA,glyphMatA,t,0f);
                UpdateGlyph(glyphB,glyphMatB,t,Mathf.PI);
                int layer=VisibleLayer(camera.cullingMask);
                if(layer<0) { Hide(); return false; }
                if(actor.layer!=layer || !actor.activeSelf)
                {
                    actor.layer=layer;
                    for(int i=0;i<actor.transform.childCount;i++) actor.transform.GetChild(i).gameObject.layer=layer;
                }
                if (!actor.activeSelf) actor.SetActive(true);
                return true;
            }
            catch(Exception e)
            {
                Dispose(); unavailable=true;
                log?.LogWarning("[AnomalyRift] Falling back to private sparks: "+e.Message);
                return false;
            }
        }

        private static int VisibleLayer(int mask)
        {
            if((mask&1)!=0) return 0;
            int character=LayerMask.NameToLayer("character");
            return character>=0 && (mask&(1<<character))!=0?character:-1;
        }
        private Material MaterialFor(Material native,Texture tex,int queue,string name)
        {
            var m = new Material(native) { name=name,mainTexture=tex,color=Color.white,renderQueue=queue };
            m.SetInt("unity_GUIZTestMode",(int)CompareFunction.LessEqual);
            m.DisableKeyword("UNITY_UI_CLIP_RECT");
            m.DisableKeyword("UNITY_UI_ALPHACLIP");
            return m;
        }
        private void Build()
        {
            var native = Canvas.GetDefaultCanvasMaterial();
            if (!native || !native.shader || !native.shader.isSupported)
                throw new InvalidOperationException("native unlit shader unavailable");
            actor=new GameObject("Private golden anomaly rift");
            actor.SetActive(false);
            actor.transform.SetParent(parent,false);
            coreTex=MakeTexture("Anomaly jagged dark tear",192,256,CorePixel);
            auraTex=MakeTexture("Anomaly atmospheric envelope",96,128,AuraPixel);
            fogTex=MakeTexture("Anomaly low mist",96,48,FogPixel);
            // Queues preserve the dark core against the mist, and the bright
            // filaments against the core, while normal opaque scene depth
            // still occludes all layers.
            auraMat=MaterialFor(native,auraTex,3000,"Anomaly aura");
            fogMat=MaterialFor(native,fogTex,3000,"Anomaly mist");
            coreMat=MaterialFor(native,coreTex,3001,"Anomaly tear");
            threadMat=MaterialFor(native,Texture2D.whiteTexture,3002,"Anomaly luminous threads");
            glyphMatA=MaterialFor(native,Texture2D.whiteTexture,3003,"Anomaly drifting rune A");
            glyphMatB=MaterialFor(native,Texture2D.whiteTexture,3003,"Anomaly drifting rune B");
            quad=new Mesh {name="Anomaly upright quad"};
            quad.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),
                new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};
            quad.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
            quad.colors=new[]{Color.white,Color.white,Color.white,Color.white};
            quad.triangles=new[]{0,1,2,0,2,3}; quad.RecalculateBounds();
            aura=Part("Disturbed air",quad,auraMat); core=Part("Dark spatial tear",quad,coreMat);
            groundA=Part("Low mist A",quad,fogMat); groundB=Part("Low mist B",quad,fogMat);
            ribbons=new Mesh {name="Anomaly continuous ribbon mesh"};
            ribbons.MarkDynamic();
            var uv=new Vector2[vertices.Length];
            for(int i=0;i<uv.Length;i++) uv[i]=new Vector2(.5f,.5f);
            var triangles=new int[Threads*Segments*(Columns-1)*6];
            int k=0;
            for(int f=0;f<Threads;f++)
            for(int j=0;j<Segments;j++)
            for(int c=0;c<Columns-1;c++)
            {
                int a=(f*(Segments+1)+j)*Columns+c,b=a+Columns;
                triangles[k++]=a;triangles[k++]=b;triangles[k++]=a+1;
                triangles[k++]=a+1;triangles[k++]=b;triangles[k++]=b+1;
            }
            ribbons.vertices=vertices;ribbons.colors=colors;ribbons.uv=uv;ribbons.triangles=triangles;
            ribbons.bounds=new Bounds(Vector3.zero,new Vector3(4f,4f,4f));
            Part("Four intertwined energy filaments",ribbons,threadMat);
            glyphMesh=BuildGlyph();
            glyphA=Part("Fleeting rune A",glyphMesh,glyphMatA);
            glyphB=Part("Fleeting rune B",glyphMesh,glyphMatB);
        }
        private Transform Part(string name,Mesh mesh,Material mat)
        {
            var go=new GameObject(name); go.transform.SetParent(actor.transform,false);
            go.layer=0;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=mat;
            r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
            r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            return go.transform;
        }
        private static Texture2D MakeTexture(string name,int w,int h,Func<float,float,Color> pixel)
        {
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false)
            {name=name,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            var p=new Color[w*h];
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++) p[y*w+x]=pixel((x+.5f)*2f/w-1f,(y+.5f)*2f/h-1f);
            tex.SetPixels(p);tex.Apply(false,true);return tex;
        }
        private static float Smooth(float a,float b,float x)
        {
            float t=Mathf.Clamp01((x-a)/(b-a));
            return t*t*(3f-2f*t);
        }
        private static Color CorePixel(float x,float y)
        {
            // Irregular taper with a continuous high-contrast bright rim.
            // Dark center is intentionally broad enough to read in daylight,
            // not a transparent cluster of isolated pinpricks.
            float envelope=Mathf.Pow(Mathf.Max(0f,1f-Mathf.Abs(y)/.94f),.52f);
            float axis=.09f*Mathf.Sin(y*8.6f)+.037f*Mathf.Sin(y*21f);
            float edgeWidth=(.27f+.055f*Mathf.Sin(y*19f)+.025f*Mathf.Sin(y*41f))*envelope;
            float d=Mathf.Abs(x-axis)-edgeWidth;
            float tip=1f-Smooth(.83f,.96f,Mathf.Abs(y));
            float interior=(1f-Smooth(-.025f,.012f,d))*tip;
            float edge=Mathf.Exp(-Mathf.Pow(d/.038f,2f))*tip;
            float glow=Mathf.Exp(-Mathf.Pow(d/.15f,2f))*tip;
            float alpha=Mathf.Clamp01(interior*.91f+edge*.99f+glow*.42f);
            var dark=new Color(.025f,.018f,.026f,1f);
            var gold=new Color(1f,.56f,.13f,1f);
            var white=new Color(1f,.97f,.79f,1f);
            float exterior=Smooth(-.035f,.055f,d);
            var c=Color.Lerp(dark,gold,exterior);
            c=Color.Lerp(c,white,edge);
            c.a=alpha*(1f-Smooth(.85f,1f,Mathf.Abs(x)));
            return c;
        }
        private static Color AuraPixel(float x,float y)
        {
            float r=Mathf.Sqrt(x*x+y*y);
            float n=.66f+.18f*Mathf.Sin(x*14f+y*5f)+.14f*Mathf.Sin(y*17f-x*8f);
            float shell=Mathf.Exp(-Mathf.Pow((r-.55f)/.31f,2f));
            float a=shell*(1f-Smooth(.72f,1f,r))*n;
            return new Color(.57f,.48f,.39f,a*.66f);
        }
        private static Color FogPixel(float x,float y)
        {
            float r=Mathf.Sqrt(x*x+y*y);
            float n=.68f+.19f*Mathf.Sin(x*16f+y*4f)+.12f*Mathf.Sin(x*28f-y*9f);
            return new Color(1f,1f,1f,(1f-Smooth(.1f,1f,r))*n*.8f);
        }
        private void UpdateThreads(float t,float far,Vector3 camera)
        {
            for(int f=0;f<Threads;f++)
            {
                float phase=f*Mathf.PI*.5f;
                for(int j=0;j<=Segments;j++)
                {
                    float u=j/(float)Segments,y=2f*u-1f;
                    float a=phase+t*(f%2==0?.62f:-.48f)+y*(4.6f+f*.23f);
                    float r=(.24f+.61f*Mathf.Pow(Mathf.Max(0f,1f-y*y),.6f))*
                        (.94f+.08f*Mathf.Sin(a*2f+t*.8f));
                    points[j]=new Vector3(Mathf.Cos(a)*r+.05f*Mathf.Sin(y*11f+t),
                        y*1.30f+.12f,Mathf.Sin(a)*r*.60f);
                }
                for(int j=0;j<=Segments;j++)
                {
                    float u=j/(float)Segments;
                    var p=points[j];
                    var tangent=points[Math.Min(Segments,j+1)]-points[Math.Max(0,j-1)];
                    var side=Vector3.Cross(tangent,camera-p).normalized;
                    if(side.sqrMagnitude<.01f) side=Vector3.right;
                    float ends=Smooth(0f,.10f,u)*(1f-Smooth(.90f,1f,u));
                    float pulse=.80f+.20f*Mathf.Sin(t*2.7f-u*12f+phase);
                    // Backward-facing threads are subdued; the silhouette
                    // remains readable and front threads feel like a vortex.
                    float depth=.54f+.46f*Smooth(-.3f,.3f,p.z);
                    float alpha=ends*pulse*depth*(.84f+.16f*far);
                    float width=(.080f+.045f*far)*(.7f+.3f*ends);
                    int k=(f*(Segments+1)+j)*Columns;
                    vertices[k]=p-side*width;vertices[k+1]=p-side*width*.31f;
                    vertices[k+2]=p+side*width*.31f;vertices[k+3]=p+side*width;
                    colors[k]=colors[k+3]=new Color(1f,.54f,.12f,0f);
                    colors[k+1]=colors[k+2]=new Color(1f,.91f,.56f,alpha);
                }
            }
            ribbons.vertices=vertices;ribbons.colors=colors;
        }
        private static Mesh BuildGlyph()
        {
            // An angular Berkano-like sign, made of real strokes rather than a
            // font or icon quad. Briefly appears within the energy envelope.
            var lines=new[]{new Vector2(-.18f,-.5f),new Vector2(-.18f,.5f),
                new Vector2(-.18f,.5f),new Vector2(.22f,.26f),
                new Vector2(.22f,.26f),new Vector2(-.18f,0),
                new Vector2(-.18f,0),new Vector2(.22f,-.26f),
                new Vector2(.22f,-.26f),new Vector2(-.18f,-.5f)};
            int n=lines.Length/2;
            var v=new Vector3[n*4];var c=new Color[n*4];var uv=new Vector2[n*4];var tri=new int[n*6];
            for(int i=0;i<n;i++)
            {
                var a=lines[i*2];var b=lines[i*2+1];
                var d=(b-a).normalized;var side=new Vector2(-d.y,d.x)*.028f;
                int k=i*4,j=i*6;
                v[k]=a-side;v[k+1]=a+side;v[k+2]=b+side;v[k+3]=b-side;
                for(int q=0;q<4;q++){c[k+q]=Color.white;uv[k+q]=new Vector2(.5f,.5f);}
                tri[j]=k;tri[j+1]=k+1;tri[j+2]=k+2;tri[j+3]=k;tri[j+4]=k+2;tri[j+5]=k+3;
            }
            var mesh=new Mesh {name="Anomaly fleeting rune strokes",vertices=v,colors=c,uv=uv,triangles=tri};
            mesh.RecalculateBounds();return mesh;
        }
        private static void UpdateGlyph(Transform glyph,Material material,float t,float phase)
        {
            float a=t*.66f+phase;
            float reveal=Mathf.Pow(Mathf.Max(0f,Mathf.Sin(t*.91f+phase)),2f);
            glyph.localPosition=new Vector3(Mathf.Cos(a)*.58f,Mathf.Sin(a*1.1f)*.56f+.12f,.25f+Mathf.Sin(a)*.16f);
            glyph.localRotation=Quaternion.Euler(0,Mathf.Sin(a)*42f,Mathf.Cos(a)*13f);
            glyph.localScale=Vector3.one*.36f;
            material.color=new Color(1f,.86f,.51f,reveal*.73f);
        }
        internal void Hide() { if(actor && actor.activeSelf) actor.SetActive(false); }
        public void Dispose()
        {
            Hide();
            if(actor) Object.Destroy(actor);
            if(quad) Object.Destroy(quad);if(ribbons) Object.Destroy(ribbons);if(glyphMesh) Object.Destroy(glyphMesh);
            if(coreMat) Object.Destroy(coreMat);if(auraMat) Object.Destroy(auraMat);if(fogMat) Object.Destroy(fogMat);
            if(threadMat) Object.Destroy(threadMat);if(glyphMatA) Object.Destroy(glyphMatA);if(glyphMatB) Object.Destroy(glyphMatB);
            if(coreTex) Object.Destroy(coreTex);if(auraTex) Object.Destroy(auraTex);if(fogTex) Object.Destroy(fogTex);
            actor=null;quad=ribbons=glyphMesh=null;
            coreMat=auraMat=fogMat=threadMat=glyphMatA=glyphMatB=null;coreTex=auraTex=fogTex=null;
        }
    }
}
