using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Dreams
{
    // One paused, manually filled particle system per floor, never per doorway.
    // Emission/simulation do no work: native billboards supply camera-facing quads.
    internal sealed class DreamVeilCloudBatch : IDisposable
    {
        private GameObject root;
        private Material material;
        private Texture2D texture;
        private ParticleSystem system;
        private ParticleSystemRenderer renderer;
        private ParticleSystem.Particle[] particles=new ParticleSystem.Particle[256];
        private int count;
        private int submitted;
        private Bounds bounds;
        internal const float IntersectionFadeDistance=.2f;
        internal const string NativeShaderName="Custom/Particle (Unlit)";
        internal const string NativeShaderPath="Assets/Shaders/ParticleUnlit.shader";
        internal bool SoftIntersections;
        private bool subscribed,disposed;
        private AssetBundleRequest shaderRequest;
        private float shaderDeadline;
        private static readonly string[] RequiredProperties={"_SoftFadeFactor","_SoftNearFade","_AlphaChannel","_SoftParticles",
            "_MainTex","_SrcBlend","_DstBlend","_Cull","_CameraFadeFactor","_SkyMask","_FejdFog"};
        private struct DepthRequest
        {
            internal Camera Camera;
            internal DepthTextureMode Previous;
        }
        private readonly List<DepthRequest> depthRequests=new List<DepthRequest>(2);
        internal DreamVeilCloudBatch(Material source,bool softIntersections=true)
        {
            try
            {
                const int size=128;texture=new Texture2D(size,size,TextureFormat.RGBA32,false) {name="Dream soft cloud",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                var pixels=new Color32[size*size];
                for(int y=0;y<size;y++)for(int x=0;x<size;x++)
                    pixels[y*size+x]=new Color32(255,255,255,(byte)(255*DreamVeilCloudField.SpriteAlpha((float)x/(size-1),(float)y/(size-1))));
                texture.SetPixels32(pixels);texture.Apply(false,true);
                // Keep the existing UI material until the asynchronous native
                // shader request completes. The same owned material is upgraded.
                material=new Material(source) {name="Dream cloud material",mainTexture=texture};
                root=new GameObject("Dream veil cloud batch");root.SetActive(false);
                system=root.AddComponent<ParticleSystem>();
                var main=system.main;main.playOnAwake=false;main.loop=false;main.maxParticles=particles.Length;
                main.simulationSpace=ParticleSystemSimulationSpace.World;main.startSpeed=0;main.gravityModifier=0;main.startSize3D=true;
                var emission=system.emission;emission.enabled=false;
                var shape=system.shape;shape.enabled=false;
                var collision=system.collision;collision.enabled=false;
                renderer=system.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;
                // Both verified shaders consume Position/Color/UV. Explicitly
                // bind the mask rather than relying on inherited Canvas state.
                renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream> {
                    ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV});
                var properties=new MaterialPropertyBlock();
                properties.SetTexture("_MainTex",texture);
                properties.SetVector("_MainTex_ST",new Vector4(1,1,0,0));
                properties.SetVector("_TextureSampleAdd",Vector4.zero);
                properties.SetColor("_Color",Color.white);
                renderer.SetPropertyBlock(properties);
                renderer.renderMode=ParticleSystemRenderMode.Billboard;renderer.alignment=ParticleSystemRenderSpace.Facing;
                renderer.sortMode=ParticleSystemSortMode.Distance;renderer.minParticleSize=0;renderer.maxParticleSize=1;
                renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
                renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                root.SetActive(true);system.Play();system.Pause();renderer.enabled=false;
                if(softIntersections)RequestNativeShader();
            }
            catch {Dispose();throw;}
        }
        private void RequestNativeShader()
        {
            if(TryActivateShader(Shader.Find(NativeShaderName),"Shader.Find",out var lookupFailure))return;
            // Shader.Find does not load shaders from bundles. This exact key was
            // verified in the game's bundle container. Borrow the existing game
            // bundle; never load a second copy from disk or unload its resources.
            foreach(var bundle in AssetBundle.GetAllLoadedAssetBundles())
            {
                if(!bundle || !bundle.Contains(NativeShaderPath))continue;
                shaderRequest=bundle.LoadAssetAsync<Shader>(NativeShaderPath);
                shaderDeadline=Time.realtimeSinceStartup+10;
                Debug.Log("[DreamVeil] Loading native shader from game bundle: "+NativeShaderPath+"; lookup="+lookupFailure);
                return;
            }
            ShaderFailure(lookupFailure+"; asset key not found in loaded game bundles: "+NativeShaderPath);
        }
        private void PollNativeShader()
        {
            if(shaderRequest==null)return;
            if(!shaderRequest.isDone)
            {
                if(Time.realtimeSinceStartup<shaderDeadline)return;
                shaderRequest=null;ShaderFailure("asset load timed out: "+NativeShaderPath);return;
            }
            var shader=shaderRequest.asset as Shader;shaderRequest=null;
            if(!TryActivateShader(shader,"game asset "+NativeShaderPath,out var failure))ShaderFailure(failure);
        }
        private bool TryActivateShader(Shader shader,string origin,out string failure)
        {
            failure=null;
            if(!shader){failure="shader not loaded ("+origin+")";return false;}
            if(shader.name!=NativeShaderName){failure="unexpected shader: "+shader.name;return false;}
            if(!shader.isSupported){failure=NativeShaderName+" isSupported=false";return false;}
            foreach(var property in RequiredProperties)
                if(shader.FindPropertyIndex(property)<0){failure=NativeShaderName+" missing property "+property;return false;}
            int queue=material.renderQueue;material.shader=shader;material.renderQueue=queue;material.mainTexture=texture;
            material.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);material.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_AlphaChannel",3);material.SetInt("_Cull",(int)CullMode.Off);
            material.SetFloat("_SoftParticles",1);material.SetFloat("_SoftFadeFactor",1/IntersectionFadeDistance);
            // Start at the actual surface without adding a transparent offset.
            material.SetFloat("_SoftNearFade",0);material.SetFloat("_CameraFadeFactor",4);
            material.SetFloat("_SkyMask",0);material.SetFloat("_FejdFog",0);
            material.EnableKeyword("SOFTPARTICLES_ON");SoftIntersections=true;
            Camera.onPreCull+=BeforeCamera;Camera.onPostRender+=AfterCamera;subscribed=true;
            Debug.Log("[DreamVeil] Soft intersections ACTIVE: "+shader.name+"; source="+origin+"; fade=0.2m.");
            return true;
        }
        private static void ShaderFailure(string reason)
            =>Debug.LogWarning("[DreamVeil] Soft intersections NOT ACTIVE: "+reason+"; keeping UI cloud rendering without intersection fade.");
        internal static bool HasSceneDepth(RenderingPath path,DepthTextureMode mode)
            =>path==RenderingPath.DeferredShading || (mode&DepthTextureMode.Depth)!=0;
        internal static DepthTextureMode RestoredDepthMode(DepthTextureMode previous,DepthTextureMode current)
            =>current==(previous|DepthTextureMode.Depth)?previous:current;
        private void BeforeCamera(Camera camera)
        {
            if(!camera || !renderer || !renderer.enabled || HasSceneDepth(camera.actualRenderingPath,camera.depthTextureMode))return;
            // Deferred rendering already supplies depth. A forward camera only
            // needs it while drawing this fog; do not retain a global setting or
            // switch QualitySettings.softParticles for other effects.
            var previous=camera.depthTextureMode;
            depthRequests.Add(new DepthRequest {Camera=camera,Previous=previous});
            camera.depthTextureMode=previous|DepthTextureMode.Depth;
        }
        private static void RestoreDepth(DepthRequest request)
        {
            if(!request.Camera)return;
            var current=request.Camera.depthTextureMode;var restored=RestoredDepthMode(request.Previous,current);
            if(current!=restored)request.Camera.depthTextureMode=restored;
        }
        private void AfterCamera(Camera camera)
        {
            for(int i=depthRequests.Count-1;i>=0;i--)
                if(depthRequests[i].Camera==camera){RestoreDepth(depthRequests[i]);depthRequests.RemoveAt(i);return;}
        }
        internal void BeginFrame(){count=0;if(!disposed)PollNativeShader();}
        // Explicit showroom diagnostic using the shared texture and particle
        // submission path, isolated from other clouds and opaque geometry.
        internal void AddMaskSample(Transform plane)
        {
            particles[0]=new ParticleSystem.Particle {position=plane.position,velocity=Vector3.zero,
                startColor=Color.white,startSize3D=new Vector3(1.4f,1.4f,1),rotation=0,
                startLifetime=1000000,remainingLifetime=1000000};
            count=1;bounds=new Bounds(plane.position,Vector3.one*2);
        }
        internal void Add(DreamVeilCloudField field,Transform portal,float time,Vector3 cameraPosition,float nearClip,Color tint,float alpha)
        {
            field.Update(time);
            int required=count+field.Clouds.Length;
            if(required>particles.Length)
            {
                Array.Resize(ref particles,Math.Max(required,particles.Length*2));
                var main=system.main;main.maxParticles=particles.Length;
            }
            var toWorld=portal.localToWorldMatrix;var scale=portal.lossyScale;
            foreach(var cloud in field.Clouds)
            {
                Vector3 position=toWorld.MultiplyPoint3x4(cloud.Center);
                float width=cloud.Width*Math.Abs(scale.x),height=cloud.Height*Math.Abs(scale.y);
                float near=DreamVeilCloudField.NearOpacity(cameraPosition,position,nearClip);
                float opacity=alpha*cloud.Opacity*near;if(opacity<=0)continue;
                var color=tint;color.a=opacity;
                particles[count]=new ParticleSystem.Particle {position=position,velocity=Vector3.zero,startColor=color,
                    startSize3D=new Vector3(width,height,1),rotation=cloud.Rotation*Mathf.Rad2Deg,
                    startLifetime=1000000,remainingLifetime=1000000};
                float radius=(float)Math.Sqrt(width*width+height*height)/2;
                var box=new Bounds(position,Vector3.one*(radius*2));
                if(count==0)bounds=box;else bounds.Encapsulate(box);
                count++;
            }
        }
        internal void EndFrame()
        {
            if(count==0 && submitted==0)return;
            system.SetParticles(particles,count);renderer.enabled=count>0;
            if(count>0)renderer.localBounds=bounds;
            submitted=count;
        }
        internal void Clear(){count=submitted=0;if(system)system.Clear();if(renderer)renderer.enabled=false;}
        public void Dispose()
        {
            if(disposed)return;disposed=true;shaderRequest=null;
            if(subscribed){Camera.onPreCull-=BeforeCamera;Camera.onPostRender-=AfterCamera;subscribed=false;}
            foreach(var request in depthRequests)RestoreDepth(request);depthRequests.Clear();
            if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}
            if(material)UnityEngine.Object.Destroy(material);if(texture)UnityEngine.Object.Destroy(texture);
        }
    }
}
