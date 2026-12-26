using System;
using System.IO;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Private depth-tested window into a different viewpoint.
    internal sealed class HiddenAnomalyRift : IDisposable
    {
        private const int Rows=13;
        private static readonly HashSet<Camera> AuxiliaryCameras=new HashSet<Camera>();
        private static int auxiliaryRenderDepth;
        internal static bool IsAuxiliaryCamera(Camera camera)=>auxiliaryRenderDepth>0 || (!ReferenceEquals(camera,null) && AuxiliaryCameras.Contains(camera));
        private static readonly float[] Spine={-.08f,-.21f,.09f,-.16f,.14f,.02f,-.18f,.18f,.09f,-.13f,.12f,-.06f,.04f};
        private static readonly float[] HalfWidth={0f,.08f,.23f,.16f,.38f,.31f,.44f,.24f,.37f,.18f,.22f,.07f,0f};
        private readonly Transform root;
        private readonly ManualLogSource log;
        private readonly Vector3[] vertices=new Vector3[Rows*2];
        private readonly Vector2[] uv=new Vector2[Rows*2];
        private readonly Vector2[] edges=new Vector2[Rows*2];
        private GameObject aperture,cameraObject,webObject;
        private readonly HiddenCrackWeb web=new HiddenCrackWeb();
        private Camera view,source;
        private Mesh mesh,webMesh;
        private MeshRenderer renderer,webRenderer;
        private Material material,webMaterial;
        private AssetBundle bundle;
        private Shader shader;
        private AnomalyRiftVisual fallback;
        private RenderTexture texture;
        private float nextRender,retryAt;
        private int failures;
        private bool hasFrame,disposed;
        private int solidMask;
        internal HiddenAnomalyRift(Transform root,ManualLogSource log){this.root=root;this.log=log;}

        internal static float Opening(float distance)
        {
            float t=Math.Max(0f,Math.Min(1f,(30f-distance)/25f));
            return .36f+.64f*t*t*(3f-2f*t);
        }
        internal static bool CanRender(float distance,float x,float y,float depth)
            => distance>=0f && distance<=30f && depth>.1f && x>=-.13f && x<=1.13f && y>=-.19f && y<=1.19f;

        internal static float RetryDelay(int failures)
            => Math.Min(30f,2f*(1<<Math.Max(0,Math.Min(4,failures-1))));

        internal static bool RebuildWebTopology(int oldCount,int newCount)=>oldCount!=newCount;

        internal void Tick(Vector3 center,float distance,float closing=0f)
        {
            if(disposed)return;
            var main=Utils.GetMainCamera();var player=Player.m_localPlayer;
            if(!main || !player || player.IsDead() || player.IsTeleporting()){Hide();return;}
            Vector3 viewport=main.WorldToViewportPoint(center);
            if(!CanRender(distance,viewport.x,viewport.y,viewport.z)){Hide();return;}
            float time=Time.unscaledTime;
            if(solidMask==0)solidMask=LayerMask.GetMask("terrain","Default","static_solid","piece");
            if(Physics.Linecast(main.transform.position,center,solidMask,QueryTriggerInteraction.Ignore)){Hide();return;}
            if(time<retryAt){DrawFallback(center,distance,closing);return;}
            try
            {
                if(!aperture || !view || !texture || !renderer || !webRenderer || !mesh || !webMesh || !material || !webMaterial)
                {DisposeView();Build();}
                // Unity can release render targets on a display/device reset.
                if(!texture.IsCreated())
                {
                    if(!texture.Create())throw new InvalidOperationException("Could not restore viewpoint texture.");
                    hasFrame=false;nextRender=0f;
                }
                Vector3 facing=main.transform.position-center;facing.y=0f;
                if(facing.sqrMagnitude<.001f)facing=Vector3.forward;
                aperture.transform.SetPositionAndRotation(center,Quaternion.LookRotation(facing.normalized,Vector3.up));
                float opening=Opening(distance)*(1f-.93f*Mathf.Clamp01(closing));
                for(int i=0;i<Rows;i++)
                {
                    float y=(i/(Rows-1f)-.5f)*3.1f;
                    float spine=Spine[i]*(.7f+.3f*opening)+.025f*Mathf.Sin(time*1.1f+i*1.83f);
                    float width=HalfWidth[i]*opening*(2.5f+.045f*Mathf.Sin(time*2.2f+i*.79f));
                    vertices[i*2]=new Vector3(spine-width,y,0);
                    vertices[i*2+1]=new Vector3(spine+width,y,0);
                    // Fixed UV scale: the jagged geometry clips the live frame.
                    uv[i*2]=new Vector2(.5f-(spine-width)/2.5f,y/3.1f+.5f);
                    uv[i*2+1]=new Vector2(.5f-(spine+width)/2.5f,y/3.1f+.5f);
                }
                mesh.vertices=vertices;mesh.uv=uv;
                web.Generate(vertices,opening,closing);
                bool topologyChanged=RebuildWebTopology(webMesh.vertexCount,web.Vertices.Count);
                // Each ribbon contributes eight vertices and the same index
                // pattern. When the count agrees, indices and layout are unchanged.
                if(topologyChanged)webMesh.Clear(true);
                if(web.Vertices.Count>0)
                {
                    webMesh.SetVertices(web.Vertices);webMesh.SetColors(web.Colors);
                    if(topologyChanged)webMesh.SetTriangles(web.Triangles,0,false);
                }
                webMesh.bounds=new Bounds(Vector3.zero,new Vector3(6f,6f,1f));
                if(time>=nextRender || !hasFrame || source!=main)
                {
                    nextRender=time+(distance>15f?1f/12f:1f/24f);
                    Capture(main,player);
                }
                renderer.enabled=hasFrame;webRenderer.enabled=hasFrame && web.Vertices.Count>0;
                if(hasFrame)
                {
                    fallback?.Hide();
                    if(failures>0)log?.LogInfo("[HiddenAnomaly] Alternate viewpoint recovered.");
                    failures=0;retryAt=0f;
                }
            }
            catch(Exception e)
            {
                DisposeView();
                failures=Math.Min(5,failures+1);
                float delay=RetryDelay(failures);
                retryAt=time+delay;
                log?.LogWarning("[HiddenAnomaly] Alternate viewpoint unavailable; retry in "+delay+"s: "+e.Message);
                DrawFallback(center,distance,closing);
            }
        }

        private void DrawFallback(Vector3 center,float distance,float closing)
        {
            // Previous depth-tested rift is deliberately failure-only. It
            // leaves the anomaly discoverable and interactive even without a GPU bundle.
            if(fallback==null)fallback=new AnomalyRiftVisual(root,log);
            fallback.Tick(center,distance,0f,closing);
        }

        private void Build()
        {
            solidMask=LayerMask.GetMask("terrain","Default","static_solid","piece");
            if(!bundle)using(var stream=typeof(HiddenAnomalyRift).Assembly.GetManifestResourceStream("ReddeqsUtilitySorcery.Assets.hiddenanomaly"))
            {
                if(stream==null)throw new InvalidOperationException("Portal shader bundle missing.");
                using(var data=new MemoryStream()){stream.CopyTo(data);bundle=AssetBundle.LoadFromMemory(data.ToArray());}
            }
            if(!shader)shader=bundle?bundle.LoadAsset<Shader>("Assets/AnomalyPressure/HiddenAnomaly.shader"):null;
            if(!shader || !shader.isSupported)throw new InvalidOperationException("Portal shader unavailable.");
            material=new Material(shader){name="Private fractured viewpoint",hideFlags=HideFlags.HideAndDontSave};
            texture=new RenderTexture(384,576,16,RenderTextureFormat.ARGB32)
            {name="Private anomaly viewpoint",hideFlags=HideFlags.HideAndDontSave,
                filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,useMipMap=false,autoGenerateMips=false};
            if(!texture.Create())throw new InvalidOperationException("Could not allocate viewpoint.");
            material.mainTexture=texture;
            aperture=new GameObject("Hidden anomaly aperture");aperture.transform.SetParent(root,false);
            mesh=new Mesh{name="Fractured aperture"};mesh.MarkDynamic();mesh.vertices=vertices;mesh.uv=uv;
            var indices=new int[(Rows-1)*6];
            for(int i=0;i<Rows-1;i++)
            {
                int j=i*6,a=i*2,b=a+2;
                indices[j]=a;indices[j+1]=a+1;indices[j+2]=b;
                indices[j+3]=b;indices[j+4]=a+1;indices[j+5]=b+1;
            }
            for(int i=0;i<Rows;i++){edges[i*2]=new Vector2(0f,i/(Rows-1f));edges[i*2+1]=new Vector2(1f,i/(Rows-1f));}
            mesh.uv2=edges;mesh.triangles=indices;mesh.bounds=new Bounds(Vector3.zero,new Vector3(4f,3.6f,1f));
            aperture.AddComponent<MeshFilter>().sharedMesh=mesh;
            renderer=aperture.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.enabled=false;
            webObject=new GameObject("Fractured glass web");webObject.transform.SetParent(aperture.transform,false);
            webMesh=new Mesh{name="Branching glass fractures"};webMesh.MarkDynamic();
            webObject.AddComponent<MeshFilter>().sharedMesh=webMesh;
            webMaterial=new Material(shader){name="Private broken glass web",renderQueue=2996,hideFlags=HideFlags.HideAndDontSave};
            webMaterial.SetFloat("_Web",1f);
            webMaterial.SetInt("_ZWrite",0);
            webMaterial.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            webMaterial.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            webRenderer=webObject.AddComponent<MeshRenderer>();webRenderer.sharedMaterial=webMaterial;
            webRenderer.shadowCastingMode=ShadowCastingMode.Off;webRenderer.receiveShadows=false;webRenderer.enabled=false;
            cameraObject=new GameObject("Hidden anomaly private camera");cameraObject.transform.SetParent(root,false);
            view=cameraObject.AddComponent<Camera>();view.enabled=false;AuxiliaryCameras.Add(view);
        }

        private void Capture(Camera main,Player player)
        {
            if(source!=main)
            {
                source=main;view.CopyFrom(main);view.enabled=false;view.RemoveAllCommandBuffers();
                view.targetTexture=texture;view.aspect=2f/3f;view.rect=new Rect(0f,0f,1f,1f);
                view.ResetProjectionMatrix();view.allowMSAA=false;view.allowHDR=false;
                view.depthTextureMode=DepthTextureMode.None;
                view.nearClipPlane=.07f;view.farClipPlane=Mathf.Min(main.farClipPlane,65f);view.fieldOfView=47f;
                view.cullingMask=main.cullingMask & ~LayerMask.GetMask("UI","gui","hud","UIWorld","noterrain");
                view.useOcclusionCulling=false;
                int layer=(main.cullingMask&1)!=0?0:LayerMask.NameToLayer("character");
                if(layer<0 || (main.cullingMask&(1<<layer))==0)throw new InvalidOperationException("No visible aperture layer.");
                aperture.layer=layer;webObject.layer=layer;
            }
            if(view.targetTexture!=texture)view.targetTexture=texture;
            Vector3 target=player.transform.position+Vector3.up*1.03f;
            Vector3 forward=main.transform.forward;forward.y=0f;
            if(forward.sqrMagnitude<.001f)forward=player.transform.forward;
            forward.Normalize();
            Vector3 right=Vector3.Cross(Vector3.up,forward);
            Vector3 offset=forward*2.6f+right*1.8f+Vector3.up*.48f;

            if(Physics.SphereCast(target,.12f,offset.normalized,out var hit,offset.magnitude,solidMask,QueryTriggerInteraction.Ignore))
                offset=offset.normalized*Mathf.Max(.35f,hit.distance-.12f);
            view.transform.SetPositionAndRotation(target+offset,Quaternion.LookRotation(-offset.normalized,Vector3.up));
            renderer.enabled=false;webRenderer.enabled=false;
            var previous=RenderTexture.active;
            auxiliaryRenderDepth++;
            try { view.Render();hasFrame=true; }
            finally { auxiliaryRenderDepth--;RenderTexture.active=previous;renderer.enabled=hasFrame;webRenderer.enabled=hasFrame && web.Vertices.Count>0; }
        }
        private void HideView()
        {
            if(renderer)renderer.enabled=false;
            if(webRenderer)webRenderer.enabled=false;
            hasFrame=false;nextRender=0f;
        }
        internal void Hide(){HideView();fallback?.Hide();}
        // The archive and shader are reused across capture failures, avoiding
        // repeated shader loads. All per-view native resources are recreated.
        private void DisposeView()
        {
            HideView();
            if(!ReferenceEquals(view,null))AuxiliaryCameras.Remove(view);
            if(view){view.enabled=false;view.targetTexture=null;}
            if(cameraObject)Object.Destroy(cameraObject);
            if(aperture)Object.Destroy(aperture);
            if(mesh)Object.Destroy(mesh);if(webMesh)Object.Destroy(webMesh);
            if(material)Object.Destroy(material);if(webMaterial)Object.Destroy(webMaterial);
            if(texture){texture.Release();Object.Destroy(texture);}
            cameraObject=aperture=webObject=null;webRenderer=null;webMesh=null;webMaterial=null;
            view=source=null;renderer=null;texture=null;mesh=null;material=null;
        }
        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            DisposeView();fallback?.Dispose();fallback=null;
            if(bundle)bundle.Unload(false);
            bundle=null;shader=null;
        }
    }
}