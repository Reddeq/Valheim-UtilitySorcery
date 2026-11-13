using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Owns one cloud batch per floor, or shared sheet meshes for comparison.
    // UI/Default uses vertex alpha, double-sided transparency and depth testing;
    // no scene-depth fade is used, so contact with a jamb cannot cut an alpha gap.
    internal sealed class DreamVeilRenderer : IDisposable
    {
        internal sealed class Instance
        {
            internal GameObject Root;
            internal MeshRenderer[] Layers;
            internal DreamVeilCloudField Clouds;
            internal Bounds Bounds;
            internal float Width,Height;
        }
        internal readonly DreamVeilSettings Settings;
        internal readonly bool Legacy;
        internal readonly bool Layered;
        internal bool CloudMode=>!Legacy && !Layered;
        private readonly Material material;
        private readonly Mesh[] meshes;
        private readonly DreamVeilSurface[] data;
        private readonly Vector3[][] vertices;
        private readonly Color[][] colors;
        private readonly DreamVeilCloudBatch cloudBatch;
        private readonly MaterialPropertyBlock properties=new MaterialPropertyBlock();
        private static readonly int ColorId=Shader.PropertyToID("_Color");
        private float nextNoise;
        private float frameTime;
        private bool visible;
        private Vector3 cameraForward=Vector3.forward;
        private float nearClip=.1f;
        internal int InstanceCount { get; private set; }
        internal int LayerCount=>meshes.Length;
        internal int VerticesPerLayer=>data.Length==0?0:data[0].Vertices.Length;

        internal DreamVeilRenderer(Material material,DreamVeilSettings settings,float maximumWidth,float maximumHeight,bool legacy=false,bool layered=false)
        {
            this.material=material;Settings=settings;Legacy=legacy;Layered=layered;
            int count=CloudMode?0:legacy?1:settings.layers;
            meshes=new Mesh[count];data=new DreamVeilSurface[count];vertices=new Vector3[count][];colors=new Color[count][];
            try
            {
                if(CloudMode)cloudBatch=new DreamVeilCloudBatch(material);
                for(int layer=0;layer<count;layer++)
                {
                    data[layer]=new DreamVeilSurface(settings,maximumWidth,maximumHeight,layer,legacy);
                    vertices[layer]=new Vector3[data[layer].Vertices.Length];colors[layer]=new Color[vertices[layer].Length];
                    meshes[layer]=new Mesh {name="Dream veil layer "+layer};meshes[layer].MarkDynamic();
                    Fill(layer,0);meshes[layer].triangles=data[layer].Triangles;
                    meshes[layer].bounds=new Bounds(Vector3.zero,new Vector3(1,1,.06f));
                }
            }
            catch {Dispose();throw;}
        }
        private void Fill(int layer,float time)
        {
            var surface=data[layer];
            if(!Legacy)surface.Update(time);
            for(int i=0;i<vertices[layer].Length;i++)
            {
                vertices[layer][i]=Legacy ? new Vector3(surface.U[i]-.5f,surface.V[i]-.5f,0) : (Vector3)surface.Vertices[i];
                float alpha=Legacy ? surface.Edge[i]*(.2f+.18f*Mathf.PerlinNoise(surface.U[i]*3+time*.025f,surface.V[i]*4-time*.018f)) : surface.Alpha[i];
                colors[layer][i]=new Color(1,1,1,alpha);
            }
            meshes[layer].vertices=vertices[layer];meshes[layer].colors=colors[layer];
        }
        internal void BeginFrame(float time)
        {
            frameTime=time;
            if(CloudMode){cloudBatch.BeginFrame();return;}
            if(visible)Animate();
            visible=false;
        }
        internal void SetCamera(Vector3 forward,float clip){cameraForward=forward;nearClip=clip;}
        internal void EndFrame(){if(CloudMode)cloudBatch.EndFrame();}
        private void Animate()
        {
            if(frameTime>=nextNoise)
            {
                nextNoise=frameTime+(Legacy?.1f:1f/15);
                for(int layer=0;layer<meshes.Length;layer++)Fill(layer,frameTime);
            }
        }
        internal static MeshRenderer Surface(Transform into,string name,Mesh mesh,Material material)
        {
            var obj=new GameObject(name);obj.transform.SetParent(into,false);obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=obj.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            return renderer;
        }
        internal Instance Create(Transform parent,float width,float height)
        {
            var root=new GameObject(CloudMode?"Dream cloud veil":Legacy?"Dream legacy veil":"Dream layered veil");root.transform.SetParent(parent,false);
            float w=Legacy?Math.Max(.1f,width-.06f):width+2*Settings.overlap;
            float h=Legacy?Math.Max(.1f,height-.08f):height+2*Settings.overlap;
            var instance=new Instance {Root=root,Layers=new MeshRenderer[meshes.Length],Width=width,Height=height};
            if(CloudMode)
            {
                instance.Clouds=new DreamVeilCloudField(Settings,width,height);
                // Conservative bounds include rotated cloud sprites and slow drift.
                instance.Bounds=new Bounds(root.transform.position,Vector3.zero);
                float radius=0;foreach(var cloud in instance.Clouds.Clouds)radius=Math.Max(radius,Math.Max(cloud.Width,cloud.Height));
                for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)for(int z=-1;z<=1;z+=2)
                    instance.Bounds.Encapsulate(root.transform.TransformPoint(new Vector3(x*(width/2+radius),y*(height/2+radius),z*(Settings.depth/2+radius))));
            }
            for(int layer=0;layer<meshes.Length;layer++)
            {
                var renderer=Surface(root.transform,"Mist layer "+layer,meshes[layer],material);
                renderer.transform.localPosition=new Vector3(0,0,Legacy?0:DreamVeilSurface.LayerOffset(layer,meshes.Length,Settings.depth));
                renderer.transform.localScale=new Vector3(w,h,1);instance.Layers[layer]=renderer;
                if(layer==0)instance.Bounds=renderer.bounds;else instance.Bounds.Encapsulate(renderer.bounds);
            }
            InstanceCount++;return instance;
        }
        internal void Apply(Instance instance,float fade,Vector3 cameraPosition,Plane[] frustum)
        {
            if(instance==null || !instance.Root)return;
            float distance=Vector3.Distance(cameraPosition,instance.Root.transform.position);
            bool draw=fade>0 && distance<Settings.drawDistance && (frustum==null || GeometryUtility.TestPlanesAABB(frustum,instance.Bounds));
            instance.Root.SetActive(draw);if(!draw)return;
            if(CloudMode)
            {
                float distanceAlpha=DreamVeilSurface.Smooth((Settings.drawDistance-distance)/4);
                // Soft sprite masks already distribute density across neighbouring
                // clouds; do not divide it again as for full-door opaque sheets.
                float alpha=Settings.density*fade*fade*distanceAlpha;
                cloudBatch.Add(instance.Clouds,instance.Root.transform,frameTime,cameraPosition,cameraForward,nearClip,
                    new Color(Settings.red,Settings.green,Settings.blue),alpha);
                return;
            }
            if(!visible)Animate(); // First visible frame must not jump from an old noise phase.
            visible=true;
            var camera=instance.Root.transform.InverseTransformPoint(cameraPosition);
            float distanceFade=DreamVeilSurface.Smooth((Settings.drawDistance-distance)/4);
            float density=Legacy?1:DreamVeilSurface.LayerOpacity(Settings.density,meshes.Length);
            float dissolve=Legacy?fade:fade*fade;
            bool nearOpening=Math.Abs(camera.x)<instance.Width/2+.4f && Math.Abs(camera.y)<instance.Height/2+.4f;
            for(int layer=0;layer<meshes.Length;layer++)
            {
                float near=Legacy || !nearOpening?1:DreamVeilSurface.NearOpacity(camera.z-instance.Layers[layer].transform.localPosition.z);
                properties.SetColor(ColorId,Legacy ? new Color(.61f,.71f,.79f,fade*distanceFade)
                    : new Color(Settings.red,Settings.green,Settings.blue,density*dissolve*near*distanceFade));
                instance.Layers[layer].SetPropertyBlock(properties);
            }
        }
        internal void Release(ref Instance instance)
        {
            if(instance==null)return;
            if(instance.Root){instance.Root.SetActive(false);UnityEngine.Object.Destroy(instance.Root);}instance=null;InstanceCount--;
            if(CloudMode && InstanceCount==0)cloudBatch.Clear();
        }
        public void Dispose(){cloudBatch?.Dispose();foreach(var mesh in meshes)if(mesh)UnityEngine.Object.Destroy(mesh);}
    }
}
