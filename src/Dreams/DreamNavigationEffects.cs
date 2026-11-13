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
            internal DreamVeilRenderer.Instance Fog;
            internal MeshRenderer Glow;
            internal float Veil=1, Guide;
        }
        private readonly Transform parent;
        private readonly DreamPassageGraph graph;
        private readonly Dictionary<int,View> views=new Dictionary<int,View>();
        private readonly HashSet<int> wanted=new HashSet<int>();
        private readonly List<int> remove=new List<int>();
        private readonly Material material;
        private readonly Mesh glowMesh;
        private DreamVeilRenderer fog;
        private readonly Plane[] frustum=new Plane[6];
        private readonly MaterialPropertyBlock properties=new MaterialPropertyBlock();
        private static readonly int ColorId=Shader.PropertyToID("_Color");

        internal DreamNavigationEffects(Transform parent,DreamPassageGraph graph)
        {
            this.parent=parent;this.graph=graph;
            var native=Canvas.GetDefaultCanvasMaterial();
            if(!native || !native.shader || !native.shader.isSupported || !native.HasProperty("_MainTex") || !native.HasProperty("_Color"))
                throw new InvalidOperationException("Dream navigation transparent shader unavailable.");
            material=new Material(native) {name="Dream passage unlit",mainTexture=Texture2D.whiteTexture,color=Color.white,renderQueue=3000};
            material.SetInt("unity_GUIZTestMode",(int)CompareFunction.LessEqual);
            material.DisableKeyword("UNITY_UI_CLIP_RECT");material.DisableKeyword("UNITY_UI_ALPHACLIP");
            try {fog=CreateFog();glowMesh=FloorGlow();}
            catch {fog?.Dispose();UnityEngine.Object.Destroy(material);if(glowMesh)UnityEngine.Object.Destroy(glowMesh);throw;}
        }
        private DreamVeilRenderer CreateFog()
        {
            float maximumWidth=0,maximumHeight=0;
            foreach(var passage in graph.Passages){maximumWidth=Math.Max(maximumWidth,passage.Width);maximumHeight=Math.Max(maximumHeight,passage.Height);}
            return new DreamVeilRenderer(material,DreamVeilSettings.Current,maximumWidth,maximumHeight);
        }
        internal static Mesh FloorGlow()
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
        private View Create(int edge,HashSet<string> explored)
        {
            var passage=graph.Passages[edge];var root=new GameObject("Dream passage "+passage.Id);
            root.transform.SetParent(parent,false);root.transform.localPosition=passage.Center;
            root.transform.localRotation=Quaternion.Euler(0,passage.Turn*90,0);
            var view=new View {Root=root,Veil=passage.VeilAllowed && !explored.Contains(passage.Id)?1:0};
            // Volumetric caps still participate in navigation/content, but never
            // advertise a closed recess as an unexplored passage with a veil.
            if(view.Veil>0)view.Fog=fog.Create(root.transform,passage.Width,passage.Height);
            view.Glow=DreamVeilRenderer.Surface(root.transform,"Guidance",glowMesh,material);
            // Keep the exact former world size/height of guidance independently of
            // the new fog overlap. Its appearance and route selection are unchanged.
            view.Glow.transform.localPosition=new Vector3(0,-passage.Height/2+.04f,0);
            view.Glow.transform.localScale=new Vector3(Math.Max(.1f,passage.Width-.06f)*.9f,1,.75f);
            views.Add(edge,view);return view;
        }
        internal void Tick(int section,int selected,HashSet<string> explored,float seconds,float time)
        {
            if(!ReferenceEquals(fog.Settings,DreamVeilSettings.Current))
            {
                foreach(var view in views.Values)fog.Release(ref view.Fog);
                fog.Dispose();fog=CreateFog();
                foreach(var pair in views)if(pair.Value.Veil>0 && graph.Passages[pair.Key].VeilAllowed)
                    pair.Value.Fog=fog.Create(pair.Value.Root.transform,graph.Passages[pair.Key].Width,graph.Passages[pair.Key].Height);
            }
            wanted.Clear();
            if(section>=0)
            {
                foreach(int edge in graph.Adjacent[section])
                {
                    wanted.Add(edge);
                    foreach(int nearby in graph.Adjacent[graph.Passages[edge].Other(section)])wanted.Add(nearby);
                }
            }
            var camera=Utils.GetMainCamera();var cameraPosition=camera?camera.transform.position:parent.position;
            if(camera)GeometryUtility.CalculateFrustumPlanes(camera,frustum);
            if(camera)fog.SetCamera(camera.transform.forward,camera.nearClipPlane);
            fog.BeginFrame(time);
            foreach(int edge in wanted) if(!views.ContainsKey(edge)
                && (graph.Passages[edge].VeilAllowed && !explored.Contains(graph.Passages[edge].Id) || edge==selected))Create(edge,explored);
            remove.Clear();
            foreach(var pair in views)
            {
                int edge=pair.Key;var view=pair.Value;bool visible=wanted.Contains(edge);
                view.Root.SetActive(visible);
                view.Veil=Mathf.MoveTowards(view.Veil,graph.Passages[edge].VeilAllowed && !explored.Contains(graph.Passages[edge].Id)?1:0,seconds/fog.Settings.dissolve);
                view.Guide=Mathf.MoveTowards(view.Guide,edge==selected?1:0,seconds/.4f);
                if(!visible || view.Veil==0 && view.Guide==0) {remove.Add(edge);continue;}
                if(view.Veil==0)fog.Release(ref view.Fog);
                else fog.Apply(view.Fog,view.Veil,cameraPosition,camera?frustum:null);
                Tint(view.Glow,new Color(.76f,.74f,.66f,view.Guide*.085f));
            }
            foreach(int edge in remove){var view=views[edge];fog.Release(ref view.Fog);view.Root.SetActive(false);UnityEngine.Object.Destroy(view.Root);views.Remove(edge);}
            fog.EndFrame();
        }
        private void Tint(MeshRenderer renderer,Color color)
        {renderer.enabled=color.a>0;properties.SetColor(ColorId,color);renderer.SetPropertyBlock(properties);}
        public void Dispose()
        {
            foreach(var view in views.Values) {fog.Release(ref view.Fog);if(view.Root){view.Root.SetActive(false);UnityEngine.Object.Destroy(view.Root);}}views.Clear();
            fog.Dispose();UnityEngine.Object.Destroy(material);UnityEngine.Object.Destroy(glowMesh);
        }
    }
}
