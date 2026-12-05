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
        private const int Threads = 5, Segments = 64, Columns = 4, TearRows = 48;
        private readonly Vector3[] tearVertices = new Vector3[(TearRows+1)*2];
        private static readonly float[] ThreadStarts = {0f,.08f,.23f,.04f,.46f};
        private static readonly float[] ThreadEnds = {1f,.79f,.96f,.63f,.99f};
        private static readonly float[] ThreadTurns = {2.15f,-3.45f,4.1f,-1.7f,3.2f};
        private static readonly float[] ThreadPhases = {.4f,2.1f,4.8f,1.3f,5.7f};
        private readonly Transform parent;
        private readonly ManualLogSource log;
        private readonly bool spatial;
        private Transform echoA,echoB;
        private Material echoMatA,echoMatB;
        private Vector3 previousCenter,trail;
        private bool hasCenter;
        private GameObject actor;
        private Transform core, aura, groundA, groundB;
        private Mesh quad, tear, ribbons, glyphMesh;
        private Material coreMat, auraMat, fogMat, threadMat, glyphMatA, glyphMatB;
        private Texture2D coreTex, auraTex, fogTex;
        private Transform glyphA, glyphB;
        private bool unavailable;
        private readonly Vector3[] vertices = new Vector3[Threads*(Segments+1)*Columns];
        private readonly Color[] colors = new Color[Threads*(Segments+1)*Columns];
        private readonly Vector3[] points = new Vector3[Segments+1];
        internal AnomalyRiftVisual(Transform parent, ManualLogSource log,bool spatial=false)
        { this.parent = parent; this.log = log; this.spatial=spatial; }
        internal static Color Palette(Color gold,bool spatial)
        {
            if(!spatial)return gold;
            // Shift's violet rim, with pale lavender-white hot highlights.
            return new Color(gold.r*.64f+gold.b*.30f,
                gold.g*.39f+gold.b*.55f,Mathf.Max(gold.r*.91f,gold.b),gold.a);
        }
        private Color Tint(Color gold)=>Palette(gold,spatial);

        internal static float DistanceWeight(float distance)
        {
            float t = Math.Max(0f,Math.Min(1f,(distance-5f)/25f));
            return t*t*(3f-2f*t);
        }

        internal bool Tick(Vector3 center,float distance,float instability=0f,float drain=0f,
            float? presentationScale=null,float? animationTime=null)
        {
            if (unavailable) return false;
            var camera = Utils.GetMainCamera();
            if (!camera) { Hide(); return false; }
            try
            {
                if (!actor) Build();
                if (!actor) return false;
                float t = animationTime ?? Time.unscaledTime;
                bool steady = presentationScale.HasValue;
                float far = DistanceWeight(distance);
                float breath = steady ? 1f : .98f+.04f*Mathf.Sin(t*1.65f)+.024f*Mathf.Sin(t*3.17f+.8f);
                float surge = Mathf.Max(Surge(t), instability);
                instability=Mathf.Clamp01(instability); drain=Mathf.Clamp01(drain);
                // Keep the pivot at the authoritative interaction point.
                // Upright billboard: no horizontal portal or camera-facing tilt.
                Vector3 facing = camera.transform.position-center;
                facing.y = 0f;
                if (facing.sqrMagnitude < .0001f) facing = -camera.transform.forward;
                facing.y = 0f;
                if (facing.sqrMagnitude < .0001f) facing = Vector3.forward;
                actor.transform.SetPositionAndRotation(center,Quaternion.LookRotation(facing.normalized,Vector3.up));
                float scale = 1f+.10f*far;
                // The ordinary idle appearance is unchanged; only the claimed
                // anomaly is drained, displaced and torn by the departure cue.
                var jitter=new Vector3(Fracture(0f,t*7f,1f),Fracture(.3f,t*6f,4f),
                    Fracture(-.3f,t*8f,8f))*(.24f*instability);
                actor.transform.position=steady?center:center+jitter;
                actor.transform.localScale = steady ? Vector3.one*(scale*Mathf.Max(.001f,presentationScale.Value))
                    : new Vector3(scale*(1f-.42f*drain),scale*(1f-.22f*drain),scale*(1f-.42f*drain));
                core.localPosition = Vector3.up*.12f;
                core.localRotation = steady ? Quaternion.identity : Quaternion.Euler(0,0,5.4f*Mathf.Sin(t*.73f)+2.1f*Mathf.Sin(t*2.13f)
                    +14f*instability*Fracture(.5f,t*8f,3f));
                core.localScale = new Vector3(Width*breath,Height*breath,1f);
                if(spatial)
                {
                    if(hasCenter)
                    {
                        var delta=center-previousCenter;
                        var desired=Vector3.ClampMagnitude(delta/Mathf.Max(.001f,Time.unscaledDeltaTime)*.095f,1.1f);
                        trail=Vector3.Lerp(trail,desired,1f-Mathf.Exp(-Time.unscaledDeltaTime*12f));
                    }
                    else trail=Vector3.zero;
                    hasCenter=true;previousCenter=center;
                    var local=actor.transform.InverseTransformVector(trail);
                    echoA.localPosition=new Vector3(-.32f,.11f,-.08f)-local*.65f;
                    echoB.localPosition=new Vector3(.35f,.16f,-.12f)-local*1.25f;
                    echoA.localScale=new Vector3(Width*.94f,Height*.96f,1f);
                    echoB.localScale=new Vector3(Width*.82f,Height*.88f,1f);
                    echoA.localRotation=Quaternion.Euler(0,0,steady?-6f:-6f+6f*Fracture(.3f,t*2f,2f));
                    echoB.localRotation=Quaternion.Euler(0,0,steady?9f:9f+6f*Fracture(-.3f,t*2f,5f));
                    echoMatA.color=new Color(.9f,.83f,1f,(.23f+.16f*instability)*(1f-drain*.55f));
                    echoMatB.color=new Color(.78f,.68f,1f,(.16f+.15f*instability)*(1f-drain*.55f));
                }
                coreMat.color = new Color(1f,1f,1f,.94f+.06f*far);
                UpdateTear(t+instability*Fracture(.1f,t*5f,9f)*.16f,surge);
                aura.localPosition = new Vector3(0,.12f,-.09f);
                aura.localRotation = steady ? Quaternion.identity : Quaternion.Euler(0,0,11f*Mathf.Sin(t*.45f)+5f*Mathf.Sin(t*1.13f));
                aura.localScale = new Vector3(Width*(1.20f*breath+.08f*surge),Height*1.06f,1f);
                auraMat.color = Tint(new Color(.86f,.69f,.44f,.53f+.17f*far));
                // Low drifting wisps deliberately use upright quads so uneven
                // terrain does not bury a single horizontal ground decal.
                groundA.localPosition = new Vector3(steady?0f:Mathf.Sin(t*.46f)*.24f,-.91f,-.12f);
                groundB.localPosition = new Vector3(steady?0f:Mathf.Cos(t*.41f)*.28f,-.78f,.07f);
                groundA.localScale = new Vector3(2.2f,.58f,1f);
                groundB.localScale = new Vector3(1.7f,.45f,1f);
                groundA.localRotation = steady ? Quaternion.identity : Quaternion.Euler(0,0,4f*Mathf.Sin(t*.5f));
                groundB.localRotation = steady ? Quaternion.identity : Quaternion.Euler(0,0,-6f*Mathf.Sin(t*.37f));
                fogMat.color = Tint(new Color(.62f,.57f,.44f,.38f+.10f*far));

                UpdateThreads(t+instability*Fracture(.4f,t*6f,2f)*.22f,far,surge,actor.transform.InverseTransformPoint(camera.transform.position));
                if(drain>0f)
                {
                    coreMat.color=spatial?new Color(1f,.95f,1f,1f-.22f*drain):new Color(1f,.92f,.74f,1f-.22f*drain);
                    auraMat.color=Tint(new Color(.86f,.69f,.44f,(.53f+.17f*far)*(1f-.58f*drain)));
                }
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
            actor=new GameObject(spatial?"Private violet spatial anomaly":"Private golden anomaly rift");
            actor.SetActive(false);
            actor.transform.SetParent(parent,false);
            coreTex=MakeTexture("Anomaly jagged dark tear",192,256,(x,y)=>Tint(CorePixel(x,y)));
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
            tear=BuildTear();
            aura=Part("Disturbed air",quad,auraMat); core=Part("Dark spatial tear",tear,coreMat);
            if(spatial)
            {
                echoMatA=MaterialFor(native,coreTex,3000,"Violet rift afterimage A");
                echoMatB=MaterialFor(native,coreTex,3000,"Violet rift afterimage B");
                echoA=Part("Offset spatial silhouette A",tear,echoMatA);
                echoB=Part("Offset spatial silhouette B",tear,echoMatB);
            }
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
            Part("Uneven fractured energy streams",ribbons,threadMat);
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
        // Deterministic pulses: no frame-by-frame random jumps or shared RNG.
        internal static float Surge(float t)
        {
            float wave=.52f*Mathf.Sin(t*1.37f)+.31f*Mathf.Sin(t*2.71f+1.6f)
                +.17f*Mathf.Sin(t*4.83f+.4f);
            return Smooth(.37f,.91f,wave);
        }
        internal static float Fracture(float y,float t,float seed)
        {
            return .52f*Mathf.Sin(y*9.3f+t*1.27f+seed)
                +.29f*Mathf.Sin(y*23.7f-t*2.14f+seed*1.7f)
                +.19f*Mathf.Sin(y*52.1f+t*3.11f-seed*.6f);
        }
        private Mesh BuildTear()
        {
            var mesh=new Mesh {name="Anomaly deforming tear"};
            mesh.MarkDynamic();
            var uv=new Vector2[tearVertices.Length];
            var colors=new Color[tearVertices.Length];
            var tri=new int[TearRows*6];
            for(int j=0;j<=TearRows;j++)
            {
                float u=j/(float)TearRows;
                int k=j*2;
                tearVertices[k]=new Vector3(-.5f,u-.5f,0);
                tearVertices[k+1]=new Vector3(.5f,u-.5f,0);
                uv[k]=new Vector2(0,u);uv[k+1]=new Vector2(1,u);
                colors[k]=colors[k+1]=Color.white;
                if(j==TearRows) continue;
                int i=j*6;
                tri[i]=k;tri[i+1]=k+1;tri[i+2]=k+3;
                tri[i+3]=k;tri[i+4]=k+3;tri[i+5]=k+2;
            }
            mesh.vertices=tearVertices;mesh.colors=colors;mesh.uv=uv;mesh.triangles=tri;
            mesh.bounds=new Bounds(Vector3.zero,new Vector3(2f,2f,1f));
            return mesh;
        }
        private void UpdateTear(float t,float surge)
        {
            for(int j=0;j<=TearRows;j++)
            {
                float y=2f*j/TearRows-1f;
                float shift=(.085f+.065f*surge)*Fracture(y,t,2.4f);
                float width=1f+.26f*Fracture(y,t*.72f,5.3f);
                float z=.095f*Fracture(y,t*.81f,8.2f);
                int k=j*2;
                tearVertices[k]=new Vector3(shift-.5f*width,y*.5f,z);
                tearVertices[k+1]=new Vector3(shift+.5f*width,y*.5f,z*.6f);
            }
            tear.vertices=tearVertices;
        }
        private static Color CorePixel(float x,float y)
        {
            // Irregular taper with a continuous high-contrast bright rim.
            // Dark center is intentionally broad enough to read in daylight,
            // not a transparent cluster of isolated pinpricks.
            float envelope=Mathf.Pow(Mathf.Max(0f,1f-Mathf.Abs(y)/.94f),.52f);
            float axis=.13f*Fracture(y,0f,2.1f)+.06f*Mathf.Sin(y*4.8f);
            // The two edges are independently torn, rather than mirror images.
            float seed=x>axis?4.7f:9.1f;
            float edgeWidth=(.31f+.10f*Fracture(y,0f,seed)+.034f*Mathf.Sin(y*71f+seed))*envelope;
            float d=Mathf.Abs(x-axis)-edgeWidth;
            float tip=1f-Smooth(.83f,.96f,Mathf.Abs(y));
            float interior=(1f-Smooth(-.025f,.012f,d))*tip;
            float rimWidth=.029f+.018f*(.5f+.5f*Fracture(y,0f,seed+3f));
            float edge=Mathf.Exp(-Mathf.Pow(d/rimWidth,2f))*tip;
            float glow=Mathf.Exp(-Mathf.Pow(d/.13f,2f))*tip;
            float alpha=Mathf.Clamp01(interior*.91f+edge*.99f+glow*.42f);
            var dark=new Color(.025f,.018f,.026f,1f);
            var gold=new Color(1f,.56f,.13f,1f);
            var white=new Color(1f,.97f,.79f,1f);
            float exterior=Smooth(-.035f,.055f,d);
            var c=Color.Lerp(dark,gold,exterior);
            float hot=.69f+.31f*Smooth(-.6f,.7f,Fracture(y,0f,seed+7f));
            c=Color.Lerp(c,white,edge*hot);
            c.a=alpha*(1f-Smooth(.85f,1f,Mathf.Abs(x)));
            return c;
        }
        private static Color AuraPixel(float x,float y)
        {
            float r=Mathf.Sqrt(x*x+y*y);
            float n=.55f+.25f*Mathf.Sin(x*14f+y*5f)+.16f*Mathf.Sin(y*17f-x*8f)
                +.08f*Mathf.Sin(x*31f+y*27f);
            float shell=Mathf.Exp(-Mathf.Pow((r-.48f-.13f*Fracture(y,x,6.1f))/.33f,2f));
            float a=shell*(1f-Smooth(.72f,1f,r))*n;
            return new Color(.57f,.48f,.39f,a*.66f);
        }
        private static Color FogPixel(float x,float y)
        {
            float r=Mathf.Sqrt(x*x+y*y);
            float n=.68f+.19f*Mathf.Sin(x*16f+y*4f)+.12f*Mathf.Sin(x*28f-y*9f);
            return new Color(1f,1f,1f,(1f-Smooth(.1f,1f,r))*n*.8f);
        }
        private void UpdateThreads(float t,float far,float surge,Vector3 camera)
        {
            for(int f=0;f<Threads;f++)
            {
                float phase=ThreadPhases[f];
                for(int j=0;j<=Segments;j++)
                {
                    float u=j/(float)Segments,y=2f*Mathf.Lerp(ThreadStarts[f],ThreadEnds[f],u)-1f;
                    // Unequal, partial arcs; some curl backwards and some
                    // run nearly vertically. Never form evenly spaced coils.
                    float a=phase+t*(f%2==0?.31f:-.39f)+y*ThreadTurns[f]
                        +.78f*Fracture(y,t*.58f,phase)+.25f*surge*Mathf.Sin(y*18f+phase);
                    float r=(.18f+.62f*Mathf.Pow(Mathf.Max(0f,1f-y*y),.6f))
                        *(.83f+.25f*Fracture(y,t*.66f,phase+3f));
                    float kink=(.075f+.10f*surge)*Fracture(y,t,phase+5f);
                    points[j]=new Vector3(Mathf.Cos(a)*r+kink,
                        y*1.30f+.12f+.042f*Fracture(y,t*.8f,phase+1f),
                        Mathf.Sin(a)*r*.60f+.045f*Fracture(y,t,phase+8f));
                }
                for(int j=0;j<=Segments;j++)
                {
                    float u=j/(float)Segments,y=2f*u-1f;
                    var p=points[j];
                    var tangent=points[Math.Min(Segments,j+1)]-points[Math.Max(0,j-1)];
                    var side=Vector3.Cross(tangent,camera-p).normalized;
                    if(side.sqrMagnitude<.01f) side=Vector3.right;
                    float ends=Smooth(0f,.13f,u)*(1f-Smooth(.87f,1f,u));
                    float rough=Fracture(y,t*.85f,phase+11f);
                    // Short moving gaps interrupt secondary arcs without
                    // blanking the entire primary silhouette at long range.
                    float gap=Smooth(-.65f,-.19f,rough);
                    if(f==0) gap=.65f+.35f*gap;
                    float depth=.32f+.68f*Smooth(-.25f,.35f,p.z);
                    float alpha=ends*gap*depth*(.64f+.31f*far)*(.75f+.25f*surge);
                    float width=(.043f+.048f*far)*(.64f+.36f*ends)
                        *(.72f+.47f*Smooth(-.8f,.8f,rough));
                    int k=(f*(Segments+1)+j)*Columns;
                    vertices[k]=p-side*width;vertices[k+1]=p-side*width*.24f;
                    vertices[k+2]=p+side*width*.24f;vertices[k+3]=p+side*width;
                    colors[k]=colors[k+3]=Tint(new Color(1f,.49f,.12f,0f));
                    float hot=Smooth(-.25f,.8f,rough);
                    var gold=Color.Lerp(new Color(1f,.62f,.22f),new Color(1f,.96f,.73f),hot);
                    gold.a=alpha;
                    colors[k+1]=colors[k+2]=Tint(gold);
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
        private void UpdateGlyph(Transform glyph,Material material,float t,float phase)
        {
            float a=t*.66f+phase;
            float reveal=Mathf.Pow(Mathf.Max(0f,Mathf.Sin(t*.91f+phase)),2f);
            glyph.localPosition=new Vector3(Mathf.Cos(a)*.58f,Mathf.Sin(a*1.1f)*.56f+.12f,.25f+Mathf.Sin(a)*.16f);
            glyph.localRotation=Quaternion.Euler(0,Mathf.Sin(a)*42f,Mathf.Cos(a)*13f);
            glyph.localScale=Vector3.one*.36f;
            material.color=Tint(new Color(1f,.86f,.51f,reveal*.73f));
        }
        internal void Hide() { if(actor && actor.activeSelf) actor.SetActive(false);hasCenter=false;trail=Vector3.zero; }
        public void Dispose()
        {
            Hide();
            if(actor) Object.Destroy(actor);
            if(quad) Object.Destroy(quad);if(tear) Object.Destroy(tear);
            if(ribbons) Object.Destroy(ribbons);if(glyphMesh) Object.Destroy(glyphMesh);
            if(coreMat) Object.Destroy(coreMat);if(auraMat) Object.Destroy(auraMat);if(fogMat) Object.Destroy(fogMat);
            if(threadMat) Object.Destroy(threadMat);if(glyphMatA) Object.Destroy(glyphMatA);if(glyphMatB) Object.Destroy(glyphMatB);
            if(echoMatA) Object.Destroy(echoMatA);if(echoMatB) Object.Destroy(echoMatB);
            echoMatA=echoMatB=null;echoA=echoB=null;
            if(coreTex) Object.Destroy(coreTex);if(auraTex) Object.Destroy(auraTex);if(fogTex) Object.Destroy(fogTex);
            actor=null;quad=tear=ribbons=glyphMesh=null;
            coreMat=auraMat=fogMat=threadMat=glyphMatA=glyphMatB=null;coreTex=auraTex=fogTex=null;
        }
    }
}
