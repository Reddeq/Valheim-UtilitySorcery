using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Local fog presentation and one pooled route light; no per-door Update.
    // UI/Default is already retained by Valheim and used by our native unlit effects.
    internal sealed class DreamNavigationEffects : IDisposable
    {
        private sealed class View
        {
            internal GameObject Root;
            internal DreamVeilRenderer.Instance Fog;
            internal float Veil=1;
        }
        private readonly Transform parent;
        private readonly DreamPassageGraph graph;
        private readonly Dictionary<int,View> views=new Dictionary<int,View>();
        private readonly HashSet<int> wanted=new HashSet<int>();
        private readonly List<int> remove=new List<int>();
        private readonly Material material;
        private readonly DreamGuidanceLight guidance;
        private DreamVeilRenderer fog;
        private readonly Plane[] frustum=new Plane[6];

        internal DreamNavigationEffects(Transform parent,DreamPassageGraph graph)
        {
            this.parent=parent;this.graph=graph;
            var native=Canvas.GetDefaultCanvasMaterial();
            if(!native || !native.shader || !native.shader.isSupported || !native.HasProperty("_MainTex") || !native.HasProperty("_Color"))
                throw new InvalidOperationException("Dream navigation transparent shader unavailable.");
            material=new Material(native) {name="Dream passage unlit",mainTexture=Texture2D.whiteTexture,color=Color.white,renderQueue=3000};
            material.SetInt("unity_GUIZTestMode",(int)CompareFunction.LessEqual);
            material.DisableKeyword("UNITY_UI_CLIP_RECT");material.DisableKeyword("UNITY_UI_ALPHACLIP");
            try {fog=CreateFog();guidance=new DreamGuidanceLight(parent);}
            catch {fog?.Dispose();guidance?.Dispose();UnityEngine.Object.Destroy(material);throw;}
        }
        private DreamVeilRenderer CreateFog()
        {
            float maximumWidth=0,maximumHeight=0;
            foreach(var passage in graph.Passages){maximumWidth=Math.Max(maximumWidth,passage.Width);maximumHeight=Math.Max(maximumHeight,passage.Height);}
            return new DreamVeilRenderer(material,DreamVeilSettings.Current,maximumWidth,maximumHeight);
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
            int guide=section>=0 && section<graph.Adjacent.Count && graph.Adjacent[section].Contains(selected)?selected:-1;
            var guidePosition=guide<0?default:DreamGuidanceLight.Position(graph.Passages[guide].Center,graph.Passages[guide].Height,
                graph.Passages[guide].Normal,section==graph.Passages[guide].A);
            guidance.Tick(guide,guidePosition,seconds);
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
            if(camera)fog.SetNearClip(camera.nearClipPlane);
            fog.BeginFrame(time);
            foreach(int edge in wanted) if(!views.ContainsKey(edge)
                && graph.Passages[edge].VeilAllowed && !explored.Contains(graph.Passages[edge].Id))Create(edge,explored);
            remove.Clear();
            foreach(var pair in views)
            {
                int edge=pair.Key;var view=pair.Value;bool visible=wanted.Contains(edge);
                view.Root.SetActive(visible);
                view.Veil=Mathf.MoveTowards(view.Veil,graph.Passages[edge].VeilAllowed && !explored.Contains(graph.Passages[edge].Id)?1:0,seconds/fog.Settings.dissolve);
                if(!visible || view.Veil==0) {remove.Add(edge);continue;}
                fog.Apply(view.Fog,view.Veil,cameraPosition,camera?frustum:null);
            }
            foreach(int edge in remove){var view=views[edge];fog.Release(ref view.Fog);view.Root.SetActive(false);UnityEngine.Object.Destroy(view.Root);views.Remove(edge);}
            fog.EndFrame();
        }
        public void Dispose()
        {
            foreach(var view in views.Values) {fog.Release(ref view.Fog);if(view.Root){view.Root.SetActive(false);UnityEngine.Object.Destroy(view.Root);}}views.Clear();
            guidance.Dispose();fog.Dispose();UnityEngine.Object.Destroy(material);
        }
        internal string DescribeGuidance()=>guidance.Describe();
    }
}
