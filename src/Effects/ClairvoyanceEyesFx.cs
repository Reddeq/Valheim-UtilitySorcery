using System;
using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities.Clairvoyance;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Effects
{
    // Private cosmetic only: no light, network object, body material override
    // or post-processing changes. The two depth-tested eye quads follow the rig.
    internal sealed class ClairvoyanceEyesFx : MonoBehaviour
    {
        private ConfigEntry<bool> effectEnabled;
        private ConfigEntry<float> eyeHeight, eyeForward, eyeSpacing, eyeSize;
        private ManualLogSource log;
        private Player owner;
        private VisEquipment equipment;
        private SkinnedMeshRenderer body;
        private Transform head, leftEye, rightEye;
        private Vector3 localForward, localUp;
        private GameObject root;
        private readonly MeshRenderer[] renderers=new MeshRenderer[2];
        private Material material;
        private Texture2D texture;
        private Mesh mesh;
        private MaterialPropertyBlock block;
        private float blend, nextResolve;
        private bool warned, unavailable;

        internal void Initialize(ConfigFile config,ManualLogSource logger)
        {
            log=logger;
            string section=SorceryConfigSections.ClairvoyanceEffects;
            effectEnabled=config.Bind(section,"GlowingEyes",true,"Show cold glowing eyes on the local player while Clairvoyance is active.");
            eyeHeight=Offset(config,section,"EyeHeight",.12f,0f,.30f,"Fallback eye height above the head bone (world metres).");
            eyeForward=Offset(config,section,"EyeForward",.115f,.02f,.30f,"Fallback eye distance forward from the head bone (world metres).");
            eyeSpacing=Offset(config,section,"EyeHalfSpacing",.046f,.02f,.10f,"Fallback half-distance between the eyes (world metres).");
            eyeSize=Offset(config,section,"EyeGlowSize",.065f,.02f,.12f,"Width of each glow, including the soft outer halo (world metres).");
        }

        private static ConfigEntry<float> Offset(ConfigFile config,string section,string key,float value,float min,float max,string description)
            => config.Bind(section,key,value,new ConfigDescription(description,new AcceptableValueRange<float>(min,max)));

        // Pure helpers used by framework checks (no Unity native calls).
        internal static float Target(bool enabled,bool active,float preview)
            => enabled?(active?1f:Math.Max(0f,Math.Min(1f,preview))):0f;
        internal static float Advance(float current,float target,float dt)
        {
            float step=Math.Max(0f,dt)/(target>current?.18f:.25f);
            return current<target?Math.Min(target,current+step):Math.Max(target,current-step);
        }
        internal static int EyeSide(string name)
        {
            if(string.IsNullOrEmpty(name)) return 0;
            string n=name.ToLowerInvariant().Replace("_","").Replace(".","").Replace("-","").Replace(" ","");
            if(n=="eyeleft" || n=="lefteye" || n=="eyel" || n=="leye") return -1;
            if(n=="eyeright" || n=="righteye" || n=="eyer" || n=="reye") return 1;
            return 0;
        }

        private void LateUpdate()
        {
            if(effectEnabled==null) return;
            try
            {
                var player=Player.m_localPlayer;
                if(!PlayerAuthority.IsWorldReady || !PlayerAuthority.IsLocalOwner(player)
                    || player.IsDead() || player.IsTeleporting() || player.InCutscene())
                { ResetPlayer(); return; }
                if(owner!=player) { ResetPlayer(); owner=player; }
                float target=Target(effectEnabled.Value,ClairvoyanceSession.IsActive(player),OdinRitual.PreviewVisualStrength(player));
                blend=Advance(blend,target,Time.unscaledDeltaTime);
                if(blend<=0f) { Hide(); return; }
                if(unavailable) return;

                if(!head || !body || Time.unscaledTime>=nextResolve)
                {
                    if(Time.unscaledTime>=nextResolve)
                    {
                        nextResolve=Time.unscaledTime+.5f;
                        ResolveRig(player);
                    }
                }
                if(!head || !body || !body.enabled || !body.gameObject.activeInHierarchy)
                { Hide(); return; }
                if(!root) Build();
                if(!root) return;

                // Derive the face axes from the head's bind pose rather than
                // assuming that the imported bone's local +Z points forward.
                var forward=head.TransformVector(localForward).normalized;
                var up=Vector3.ProjectOnPlane(head.TransformVector(localUp),forward).normalized;
                if(forward.sqrMagnitude<.5f || up.sqrMagnitude<.5f) { Hide(); return; }
                var right=Vector3.Cross(up,forward).normalized;
                var camera=Utils.GetMainCamera();
                if(!camera) { Hide(); return; }
                var toCamera=camera.transform.position-head.position;
                float distance=toCamera.magnitude;
                if(distance<.16f) { Hide(); return; }
                // Face-local glow, not a billboard visible from behind the head.
                float facing=Vector3.Dot(forward,toCamera/distance);
                float visibility=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.08f,.50f,facing));
                if(visibility<=.001f) { Hide(); return; }
                float eased=blend*blend*(3f-2f*blend);
                float pulse=.93f+.07f*Mathf.Sin(Time.unscaledTime*5.2f);
                var center=head.position+up*eyeHeight.Value+forward*eyeForward.Value;
                var rotation=Quaternion.LookRotation(forward,up);
                for(int i=0;i<2;i++)
                {
                    var eye=i==0?leftEye:rightEye;
                    float sign=i==0?-1f:1f;
                    var point=eye?eye.position+forward*.018f:center+right*(eyeSpacing.Value*sign);
                    var renderer=renderers[i];
                    renderer.gameObject.layer=body.gameObject.layer;
                    renderer.transform.SetPositionAndRotation(point,rotation);
                    renderer.transform.localScale=new Vector3(eyeSize.Value,eyeSize.Value*.66f,1f);
                    block.SetColor("_Color",new Color(1f,1f,1f,eased*pulse*visibility));
                    renderer.SetPropertyBlock(block);
                }
                root.SetActive(true);
            }
            catch(Exception error)
            {
                ResetPlayer(); unavailable=true;
                if(!warned) { warned=true; log?.LogWarning("Clairvoyance eye effect unavailable: "+error.Message); }
            }
        }

        private void ResolveRig(Player player)
        {
            if(!equipment) equipment=player.GetComponentInChildren<VisEquipment>(true);
            var model=equipment?equipment.m_bodyModel:null;
            if(model==body && head) return;
            body=model; head=leftEye=rightEye=null;
            if(!model) return;
            var bones=model.bones;
            int headIndex=-1;
            for(int i=0;i<bones.Length;i++)
                if(bones[i] && string.Equals(bones[i].name,"Head",StringComparison.OrdinalIgnoreCase))
                { head=bones[i]; headIndex=i; break; }
            if(!head) return;
            foreach(var bone in head.GetComponentsInChildren<Transform>(true))
            {
                int side=EyeSide(bone.name);
                if(side==-1) leftEye=bone;
                if(side==1) rightEye=bone;
            }
            // Only use actual paired eye anchors; avoid mixing a guessed eye
            // with a real one on an asymmetric custom rig.
            if(!leftEye || !rightEye) leftEye=rightEye=null;
            var bind=model.sharedMesh?model.sharedMesh.bindposes:null;
            if(bind!=null && headIndex<bind.Length)
            {
                localForward=bind[headIndex].MultiplyVector(model.transform.InverseTransformVector(player.transform.forward));
                localUp=bind[headIndex].MultiplyVector(model.transform.InverseTransformVector(player.transform.up));
            }
            else
            {
                localForward=head.InverseTransformVector(player.transform.forward);
                localUp=head.InverseTransformVector(player.transform.up);
            }
            log?.LogInfo("[ClairvoyanceEyes] Head="+head.name+"; anchors="+(leftEye?"paired eyes":"head offsets")+
                "; forward="+localForward+"; up="+localUp);
        }

        private void Build()
        {
            var shader=Shader.Find("Sprites/Default");
            var native=Canvas.GetDefaultCanvasMaterial();
            if(shader && shader.isSupported) material=new Material(shader);
            else if(native && native.shader && native.shader.isSupported) material=new Material(native);
            else { unavailable=true; log?.LogWarning("Clairvoyance eye glow: no supported transparent shader."); return; }

            const int size=64;
            texture=new Texture2D(size,size,TextureFormat.RGBA32,false);
            texture.name="Private cold eye glow"; texture.wrapMode=TextureWrapMode.Clamp;
            texture.filterMode=FilterMode.Bilinear;
            var pixels=new Color[size*size];
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                float u=(x+.5f)/size*2f-1f,v=(y+.5f)/size*2f-1f;
                float r=Mathf.Sqrt(u*u+v*v);
                float core=Mathf.Exp(-18f*(u*u+v*v*2.7f));
                float halo=.48f*Mathf.Exp(-4.4f*r*r)*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.72f,1f,r)));
                float alpha=Mathf.Clamp01(core+halo);
                var c=Color.Lerp(new Color(.28f,.68f,1f,1f),new Color(.97f,.99f,1f,1f),Mathf.Clamp01(core*1.6f));
                c.a=alpha; pixels[y*size+x]=c;
            }
            texture.SetPixels(pixels); texture.Apply(false,true);
            material.name="Private Clairvoyance eyes"; material.mainTexture=texture;
            material.color=Color.white; material.renderQueue=3002;
            material.SetInt("unity_GUIZTestMode",(int)CompareFunction.LessEqual);
            material.DisableKeyword("UNITY_UI_CLIP_RECT"); material.DisableKeyword("UNITY_UI_ALPHACLIP");
            mesh=new Mesh {name="Private eye quad"};
            mesh.vertices=new[]{new Vector3(-.5f,-.5f,0f),new Vector3(.5f,-.5f,0f),new Vector3(.5f,.5f,0f),new Vector3(-.5f,.5f,0f)};
            mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
            mesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};
            mesh.triangles=new[]{0,1,2,0,2,3};
            mesh.RecalculateBounds();
            block=new MaterialPropertyBlock();
            root=new GameObject("Private Clairvoyance glowing eyes");
            root.SetActive(false);
            // Unparented unit-scale world root; updated from the animated head
            // each frame to avoid inherited nonuniform scale and rig changes.
            for(int i=0;i<2;i++)
            {
                var obj=new GameObject(i==0?"Left cold eye":"Right cold eye");
                obj.layer=body.gameObject.layer;
                obj.transform.SetParent(root.transform,false);
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=material;
                renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
                renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                renderer.lightProbeUsage=LightProbeUsage.Off; renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                renderers[i]=renderer;
            }
        }

        private void Hide() { if(root && root.activeSelf) root.SetActive(false); }
        private void ResetPlayer()
        {
            Hide(); blend=0f; owner=null; equipment=null; body=null; head=leftEye=rightEye=null; nextResolve=0f;
            if(root) Destroy(root); root=null;
            if(mesh) Destroy(mesh); mesh=null;
            if(material) Destroy(material); material=null;
            if(texture) Destroy(texture); texture=null;
            Array.Clear(renderers,0,renderers.Length);
            block=null;
        }
        private void OnDisable()=>ResetPlayer();
        private void OnDestroy()=>ResetPlayer();
    }
}
