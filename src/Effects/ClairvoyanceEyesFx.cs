using System;
using System.Collections.Generic;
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
        private Mesh faceProbe;
        private readonly List<Vector3> probeVertices=new List<Vector3>();
        private readonly List<int> probeTriangles=new List<int>();
        private readonly Vector3[] surfaceAnchors=new Vector3[2];
        private readonly bool[] surfaceValid=new bool[2];
        private Mesh resolvedMesh;
        private float calibratedHeight, calibratedSpacing, calibratedForward;
        private bool calibrated, reportedVisible;
        // Keep the glow just outside the eyelid surface, not floating
        // in front of it. All distances are in world metres.
        internal const float FaceClearance=.003f, EyeBoneClearance=.012f;
        internal static float FallbackDepth(float configuredDepth) => Math.Max(.145f,configuredDepth);
        private float blend, nextResolve;
        private bool warned, unavailable, reportedFacing;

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
                if(visibility<=.001f)
                {
                    if(!reportedFacing)
                    {
                        reportedFacing=true;
                        log?.LogInfo("[ClairvoyanceEyes] Face away from camera: dot="+facing.ToString("F3")+
                            "; forward="+forward+"; playerForward="+player.transform.forward);
                    }
                    Hide(); return;
                }
                float eased=blend*blend*(3f-2f*blend);
                float pulse=.93f+.07f*Mathf.Sin(Time.unscaledTime*5.2f);
                if(!calibrated || calibratedHeight!=eyeHeight.Value || calibratedSpacing!=eyeSpacing.Value
                    || calibratedForward!=eyeForward.Value)
                    CalibrateFace(forward,up,right);
                var center=head.position+up*eyeHeight.Value+forward*FallbackDepth(eyeForward.Value);
                var rotation=Quaternion.LookRotation(forward,up);
                material.color=new Color(1f,1f,1f,eased*pulse*visibility);
                for(int i=0;i<2;i++)
                {
                    var eye=i==0?leftEye:rightEye;
                    float sign=i==0?-1f:1f;
                    var point=surfaceValid[i]?head.TransformPoint(surfaceAnchors[i])
                        :eye?eye.position+forward*EyeBoneClearance:center+right*(eyeSpacing.Value*sign);
                    var renderer=renderers[i];
                    int layer=body.gameObject.layer;
                    renderer.gameObject.layer=(camera.cullingMask & (1<<layer))!=0?layer:0;
                    renderer.transform.SetPositionAndRotation(point,rotation);
                    renderer.transform.localScale=new Vector3(eyeSize.Value*1.25f,eyeSize.Value*.85f,1f);
                }
                root.SetActive(true);
                if(!reportedVisible)
                {
                    reportedVisible=true;
                    log?.LogInfo("[ClairvoyanceEyes] Rendering: shader="+material.shader.name+
                        "; facing="+facing.ToString("F2")+"; head="+head.position+
                        "; left="+renderers[0].transform.position+"; right="+renderers[1].transform.position+
                        "; surface="+surfaceValid[0]+"/"+surfaceValid[1]+
                        "; layer="+renderers[0].gameObject.layer);
                }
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
            if(model==body && head && model.sharedMesh==resolvedMesh) return;
            calibrated=false; reportedVisible=false;
            Array.Clear(surfaceValid,0,surfaceValid.Length);
            body=model; resolvedMesh=model?model.sharedMesh:null; head=leftEye=rightEye=null;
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

        // Intersect a ray in the actual face plane with a baked triangle.
        // Projected x/y are face-right/up, z is forward depth. Taking the
        // frontmost hit avoids burying the glow inside the opaque head.
        internal static bool TriangleDepth(Vector3 a,Vector3 b,Vector3 c,float x,float y,out float depth)
        {
            depth=0f;
            float ax=b.x-a.x, ay=b.y-a.y, bx=c.x-a.x, by=c.y-a.y;
            float det=ax*by-ay*bx;
            if(Math.Abs(det)<.00000001f) return false;
            float dx=x-a.x,dy=y-a.y;
            float u=(dx*by-dy*bx)/det,v=(ax*dy-ay*dx)/det;
            if(u<-.0001f || v<-.0001f || u+v>1.0001f) return false;
            depth=a.z+u*(b.z-a.z)+v*(c.z-a.z);
            return !float.IsNaN(depth) && !float.IsInfinity(depth);
        }

        private void CalibrateFace(Vector3 forward,Vector3 up,Vector3 right)
        {
            calibrated=true; calibratedHeight=eyeHeight.Value; calibratedSpacing=eyeSpacing.Value;
            calibratedForward=eyeForward.Value;
            Array.Clear(surfaceValid,0,surfaceValid.Length);
            try
            {
                if(!faceProbe) faceProbe=new Mesh {name="Private eye surface probe"};
                // Unity's imported scaled rig can represent a bake in either
                // scale convention. Try the documented unscaled bake first.
                for(int pass=0;pass<2 && (!surfaceValid[0] || !surfaceValid[1]);pass++)
                {
                    body.BakeMesh(faceProbe,pass==1);
                    faceProbe.GetVertices(probeVertices);
                    probeTriangles.Clear();
                    for(int sub=0;sub<faceProbe.subMeshCount;sub++)
                    {
                        if(faceProbe.GetTopology(sub)!=MeshTopology.Triangles) continue;
                        probeTriangles.AddRange(faceProbe.GetTriangles(sub));
                    }
                    var t=body.transform;
                    var matrix=pass==0?t.localToWorldMatrix:Matrix4x4.TRS(t.position,t.rotation,Vector3.one);
                    for(int j=0;j<probeVertices.Count;j++)
                    {
                        var world=matrix.MultiplyPoint3x4(probeVertices[j])-head.position;
                        probeVertices[j]=new Vector3(Vector3.Dot(world,right),Vector3.Dot(world,up),Vector3.Dot(world,forward));
                    }
                    for(int i=0;i<2;i++)
                    {
                        if(surfaceValid[i]) continue;
                        var eye=i==0?leftEye:rightEye;
                        var offset=eye?eye.position-head.position:Vector3.zero;
                        float x=eye?Vector3.Dot(offset,right):eyeSpacing.Value*(i==0?-1f:1f);
                        float y=eye?Vector3.Dot(offset,up):eyeHeight.Value;
                        float front=float.NegativeInfinity;
                        for(int j=0;j+2<probeTriangles.Count;j+=3)
                        {
                            if(!TriangleDepth(probeVertices[probeTriangles[j]],probeVertices[probeTriangles[j+1]],
                                probeVertices[probeTriangles[j+2]],x,y,out var z)) continue;
                            // Reject distant equipment or invalid world-space bakes.
                            if(z<-.12f || z>.32f) continue;
                            front=Mathf.Max(front,z);
                        }
                        if(float.IsNegativeInfinity(front)) continue;
                        var point=head.position+right*x+up*y+forward*(front+FaceClearance);
                        surfaceAnchors[i]=head.InverseTransformPoint(point);
                        surfaceValid[i]=true;
                    }
                }
            }
            catch(Exception error)
            { log?.LogWarning("[ClairvoyanceEyes] Surface probe: "+error.Message); }
            log?.LogInfo("[ClairvoyanceEyes] Surface anchors: "+surfaceValid[0]+"/"+surfaceValid[1]+
                "; fallback forward="+FallbackDepth(eyeForward.Value).ToString("F3")+
                "; clearance="+FaceClearance.ToString("F3"));
        }

        private void Build()
        {
            // The very same depth-tested native unlit material as the Mark
            // and ritual particles; no SpriteRenderer-only shader assumptions.
            var native=Canvas.GetDefaultCanvasMaterial();
            if(native && native.shader && native.shader.isSupported && native.HasProperty("_MainTex") && native.HasProperty("_Color"))
                material=new Material(native);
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
                float core=Mathf.Exp(-9f*(u*u+v*v*2.1f));
                float halo=.65f*Mathf.Exp(-3.2f*r*r)*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.72f,1f,r)));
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
            // UI/Default uses the vertex color multiplied by material tint.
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
            if(faceProbe) Destroy(faceProbe); faceProbe=null;
            resolvedMesh=null; calibrated=false; reportedVisible=false;
            Array.Clear(surfaceValid,0,surfaceValid.Length);
        }
        private void OnDisable()=>ResetPlayer();
        private void OnDestroy()=>ResetPlayer();
    }
}
