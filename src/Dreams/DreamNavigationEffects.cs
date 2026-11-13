using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Local mesh presentation only: no colliders, lights, network views or per-door Update.
    // UI/Default is already retained by Valheim and used by our native unlit effects.
    internal sealed class DreamNavigationEffects : IDisposable
    {
        private sealed class View
        {
            internal GameObject Root;
            internal MeshRenderer Fog, Glow;
            internal float Veil=1, Guide;
        }
        private readonly Transform parent;
        private readonly DreamPassageGraph graph;
        private readonly Dictionary<int,View> views=new Dictionary<int,View>();
        private readonly HashSet<int> wanted=new HashSet<int>();
        private readonly List<int> remove=new List<int>();
        private readonly Material material;
        private readonly Mesh fogMesh,glowMesh;
        private readonly Color[] fogColors;
        private readonly Vector2[] samples;
        private readonly MaterialPropertyBlock properties=new MaterialPropertyBlock();
        private float nextNoise;
        private const int Columns=12,Rows=16;
        private static readonly int ColorId=Shader.PropertyToID("_Color");

        internal DreamNavigationEffects(Transform parent,DreamPassageGraph graph)
        {
            this.parent=parent;this.graph=graph;
            var native=Canvas.GetDefaultCanvasMaterial();
            if(!native || !native.shader || !native.shader.isSupported)throw new InvalidOperationException("Dream navigation transparent shader unavailable.");
            material=new Material(native) {name="Dream passage unlit",mainTexture=Texture2D.whiteTexture,color=Color.white,renderQueue=3000};
            material.SetInt("unity_GUIZTestMode",(int)CompareFunction.LessEqual);
            material.DisableKeyword("UNITY_UI_CLIP_RECT");material.DisableKeyword("UNITY_UI_ALPHACLIP");
            fogMesh=Grid(out samples);fogMesh.MarkDynamic();fogColors=new Color[samples.Length];
            glowMesh=FloorGlow();
        }
        private static Mesh Grid(out Vector2[] samples)
        {
            var vertices=new Vector3[(Columns+1)*(Rows+1)];samples=new Vector2[vertices.Length];
            var triangles=new int[Columns*Rows*6];int index=0;
            for(int y=0;y<=Rows;y++)for(int x=0;x<=Columns;x++)
            {
                int i=y*(Columns+1)+x; samples[i]=new Vector2((float)x/Columns,(float)y/Rows);
                vertices[i]=new Vector3(samples[i].x-.5f,samples[i].y-.5f,0);
                if(x==Columns || y==Rows)continue;
                triangles[index++]=i;triangles[index++]=i+Columns+1;triangles[index++]=i+1;
                triangles[index++]=i+1;triangles[index++]=i+Columns+1;triangles[index++]=i+Columns+2;
            }
            var mesh=new Mesh {name="Dream veil"};mesh.vertices=vertices;mesh.triangles=triangles;mesh.RecalculateBounds();return mesh;
        }
        private static Mesh FloorGlow()
        {
            // A broad bell-shaped wash on the threshold, with no bright core or
            // visible border. Zero slope at the perimeter avoids a cut-out edge.
            const int across=20,depth=12;
            var vertices=new Vector3[(across+1)*(depth+1)];var colors=new Color[vertices.Length];
            var triangles=new int[across*depth*6];int index=0;
            for(int z=0;z<=depth;z++)for(int x=0;x<=across;x++)
            {
                int i=z*(across+1)+x;float u=2f*x/across-1,v=2f*z/depth-1;
                vertices[i]=new Vector3(u*.5f,0,v*.5f);
                colors[i]=new Color(1,1,1,Mathf.Pow(1-u*u,2)*Mathf.Pow(1-v*v,3));
                if(x==across || z==depth)continue;
                triangles[index++]=i;triangles[index++]=i+across+1;triangles[index++]=i+1;
                triangles[index++]=i+1;triangles[index++]=i+across+1;triangles[index++]=i+across+2;
            }
            var mesh=new Mesh {name="Dream threshold glow"};mesh.vertices=vertices;mesh.colors=colors;mesh.triangles=triangles;mesh.RecalculateBounds();return mesh;
        }
        private MeshRenderer Surface(Transform into,string name,Mesh mesh)
        {
            var root=new GameObject(name);root.transform.SetParent(into,false);
            root.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=root.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            return renderer;
        }
        private View Create(int edge,HashSet<string> explored)
        {
            var passage=graph.Passages[edge];var root=new GameObject("Dream passage "+passage.Id);
            root.transform.SetParent(parent,false);root.transform.localPosition=passage.Center;
            root.transform.localRotation=Quaternion.Euler(0,passage.Turn*90,0);
            root.transform.localScale=new Vector3(Math.Max(.1f,passage.Width-.06f),Math.Max(.1f,passage.Height-.08f),1);
            var view=new View {Root=root,Veil=passage.VeilAllowed && !explored.Contains(passage.Id)?1:0};
            // Volumetric caps still participate in navigation/content, but never
            // advertise a closed recess as an unexplored passage with a veil.
            if(passage.VeilAllowed)view.Fog=Surface(root.transform,"Veil",fogMesh);
            view.Glow=Surface(root.transform,"Guidance",glowMesh);
            // The parent is scaled to the vertical opening for the veil. Place the
            // independent horizontal wash just above the port's authored floor.
            view.Glow.transform.localPosition=new Vector3(0,(-passage.Height/2+.04f)/root.transform.localScale.y,0);
            view.Glow.transform.localScale=new Vector3(.9f,1,.75f);
            views.Add(edge,view);return view;
        }
        internal void Tick(int section,int selected,HashSet<string> explored,float seconds,float time)
        {
            wanted.Clear();
            if(section>=0)
            {
                foreach(int edge in graph.Adjacent[section])
                {
                    wanted.Add(edge);
                    foreach(int nearby in graph.Adjacent[graph.Passages[edge].Other(section)])wanted.Add(nearby);
                }
            }
            if(time>=nextNoise)
            {
                nextNoise=time+.1f;
                for(int i=0;i<samples.Length;i++)
                {
                    var uv=samples[i];
                    float edge=Mathf.SmoothStep(0,1,Mathf.Clamp01(Mathf.Min(Mathf.Min(uv.x,1-uv.x),Mathf.Min(uv.y,1-uv.y))*9));
                    float density=.2f+.18f*Mathf.PerlinNoise(uv.x*3+time*.025f,uv.y*4-time*.018f);
                    fogColors[i]=new Color(1,1,1,edge*density);
                }
                fogMesh.colors=fogColors;
            }
            foreach(int edge in wanted) if(!views.ContainsKey(edge)
                && (graph.Passages[edge].VeilAllowed && !explored.Contains(graph.Passages[edge].Id) || edge==selected))Create(edge,explored);
            remove.Clear();
            foreach(var pair in views)
            {
                int edge=pair.Key;var view=pair.Value;bool visible=wanted.Contains(edge);
                view.Root.SetActive(visible);
                view.Veil=Mathf.MoveTowards(view.Veil,graph.Passages[edge].VeilAllowed && !explored.Contains(graph.Passages[edge].Id)?1:0,seconds/.8f);
                view.Guide=Mathf.MoveTowards(view.Guide,edge==selected?1:0,seconds/.4f);
                if(!visible || view.Veil==0 && view.Guide==0) {remove.Add(edge);continue;}
                if(view.Fog)Tint(view.Fog,new Color(.61f,.71f,.79f,view.Veil));
                Tint(view.Glow,new Color(.76f,.74f,.66f,view.Guide*.085f));
            }
            foreach(int edge in remove){UnityEngine.Object.Destroy(views[edge].Root);views.Remove(edge);}
        }
        private void Tint(MeshRenderer renderer,Color color)
        {renderer.enabled=color.a>0;properties.SetColor(ColorId,color);renderer.SetPropertyBlock(properties);}
        public void Dispose()
        {
            foreach(var view in views.Values) {view.Root.SetActive(false);UnityEngine.Object.Destroy(view.Root);}views.Clear();
            UnityEngine.Object.Destroy(material);UnityEngine.Object.Destroy(fogMesh);UnityEngine.Object.Destroy(glowMesh);
        }
    }
}
