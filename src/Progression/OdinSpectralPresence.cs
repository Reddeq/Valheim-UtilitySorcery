using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Progression
{
    // Private actor only. No NPC clones, network state, gameplay components or
    // asset mutation. The afterimage is a reused static snapshot of the body.
    internal sealed class OdinSpectralPresence : MonoBehaviour
    {
        private sealed class Body
        {
            internal Renderer Renderer;
            internal Material[] Original, Main, Echo;
            internal Color[] OriginalColors;
            internal MaterialPropertyBlock OriginalBlock;
            internal MeshRenderer EchoRenderer;
            internal Transform EchoTransform;
            internal Mesh Snapshot;
            internal ShadowCastingMode ShadowMode;
            internal MotionVectorGenerationMode MotionMode;
            internal bool SkinnedMotion, OriginalForceOff, PoseValid;
            internal MeshRenderer SlipRenderer;
            internal Transform SlipTransform;
            internal bool OriginalReceiveShadows;
        }

        private readonly List<Body> bodies = new List<Body>();
        private readonly List<Material> ownedMaterials = new List<Material>();
        private ManualLogSource log;
        private Light glow;
        private Vector3 glowAnchor;
        private readonly List<Light> suppressedLights=new List<Light>();
        private readonly List<Light> originalEnabledLights=new List<Light>();
        private float lightIntensity, age, nextSlip, slipAge=1f, slipDuration, echoAge=1f;
        private float phaseTime;
        private bool ceremony, initialized, released, warned;
        private Vector3 slipDirection;
        private Transform echoRoot, slipRoot;
        private readonly Dictionary<Renderer,bool> suppressedRenderers=new Dictionary<Renderer,bool>();
        private bool invalidPoseLogged, validSkinLogged;
        private bool completePose;
        private readonly List<Vector3> poseVertices=new List<Vector3>();
        private readonly List<Vector3> poseNormals=new List<Vector3>();
        private readonly List<Vector4> poseTangents=new List<Vector4>();
        // A phantom must remain within the size and position of the real actor.
        // Fail closed rather than rendering a rig with an incorrect scale.
        internal static bool ValidPoseBounds(Vector3 size,Vector3 centerDelta,Vector3 sourceSize)
        {
            float largest=Mathf.Max(size.x,Mathf.Max(size.y,size.z));
            float sourceLargest=Mathf.Max(sourceSize.x,Mathf.Max(sourceSize.y,sourceSize.z));
            return largest>.001f && largest<=Mathf.Min(6f,Mathf.Max(.25f,sourceLargest*1.6f))
                && centerDelta.sqrMagnitude<=Mathf.Max(.25f,sourceLargest*.5f)*Mathf.Max(.25f,sourceLargest*.5f);
        }
        // The native renderer bounds can include generous animation padding.
        // Match the actual baked pose against the actor as well as the renderer.
        internal static float PoseScore(Bounds actual,Bounds expected,Vector3 actorCenter)
        {
            float largest=Mathf.Max(actual.size.x,Mathf.Max(actual.size.y,actual.size.z));
            if(float.IsNaN(largest) || float.IsInfinity(largest) || largest<.001f || largest>6f
                || (actual.center-actorCenter).sqrMagnitude>9f) return float.PositiveInfinity;
            float reference=Mathf.Max(expected.size.x,Mathf.Max(expected.size.y,expected.size.z));
            if(reference>.001f && reference<=6f && (expected.center-actorCenter).sqrMagnitude<=9f)
                return (actual.center-expected.center).magnitude/Mathf.Max(.25f,reference)
                    + Mathf.Abs(Mathf.Log(largest/reference));
            // If authored bounds are invalid, prefer a humanoid-sized pose.
            return (actual.center-actorCenter).magnitude+Mathf.Abs(Mathf.Log(largest/1.8f));
        }

        internal static bool CompletePose(bool hasSkin,int visible,int valid,int visibleSkins,int validSkins)
            => visible>0 && visible==valid && (!hasSkin || (visibleSkins>0 && visibleSkins==validSkins));

        private float slipYaw;
        private const float EchoLifetime=.30f;
        internal const int DepartureShadowCount=7;
        private sealed class Shadow
        {
            internal Transform Root;
            internal readonly List<MeshRenderer> Renderers=new List<MeshRenderer>();
        }
        private readonly List<Shadow> shadows=new List<Shadow>();
        private readonly MaterialPropertyBlock shadowBlock=new MaterialPropertyBlock();
        private float departureProgress=-1f;
        private bool splitCaptured;
        internal static float SlipAmplitude(float intensity) => .09f+.25f*Mathf.Clamp01(intensity);
        internal static float ShadowSpread(float progress)
        {
            float t=Mathf.Clamp01(progress);
            return .12f+1.45f*t*t;
        }
        internal static float ShadowOpacity(float progress)
        {
            if(progress>=1f) return 0f;
            // Keep the shadows readable until the final hard cut.
            return .22f+.12f*Mathf.Clamp01(progress);
        }

        internal static float PhaseIntensity(bool active,float elapsed)
        {
            if(!active) return .38f;
            float transfer=Mathf.Clamp01((elapsed-.8f)/(OdinRitual.GrantAt-.8f));
            float departure=Mathf.Clamp01((elapsed-OdinRitual.GrantAt)/(OdinRitual.DepartureAt-OdinRitual.GrantAt));
            return Mathf.Lerp(.38f,.76f,transfer)+.24f*departure;
        }
        internal static float EchoEnvelope(float elapsed)
        {
            float t=Mathf.Clamp01(elapsed/EchoLifetime);
            return (1f-t)*(1f-t);
        }
        internal float Instability => PhaseIntensity(ceremony,phaseTime);

        internal static void Install(GameObject actor,Light light,ManualLogSource logger)
        {
            OdinSpectralPresence component=null;
            try
            {
                component=actor.AddComponent<OdinSpectralPresence>();
                component.Initialize(light,logger);
            }
            catch(Exception error)
            {
                if(component) { component.Release(); component.enabled=false; Destroy(component); }
                logger.LogWarning("[OdinRitual] Optional spectral presence unavailable: "+error.Message);
            }
        }

        private void Initialize(Light light,ManualLogSource logger)
        {
            log=logger; glow=light;
            if(glow) { lightIntensity=glow.intensity; glowAnchor=glow.transform.position; }
            // Native Odin can have its own moving lights. Keep only the stable
            // ceremonial light, and never couple its intensity to a glitch.
            foreach(var nativeLight in GetComponentsInChildren<Light>(true))
                if(nativeLight && nativeLight!=glow)
                {
                    suppressedLights.Add(nativeLight);
                    if(nativeLight.enabled) originalEnabledLights.Add(nativeLight);
                    nativeLight.enabled=false;
                }
            var shader=Shader.Find("Standard");
            bool standard=shader && shader.isSupported;
            if(!standard) shader=Shader.Find("Sprites/Default");
            if(!shader || !shader.isSupported)
                throw new InvalidOperationException("No supported transparent body shader.");

            // Collect the original renderers before constructing any echoes.
            var originals=GetComponentsInChildren<Renderer>(true);
            // The native actor and every bone remain stationary. Only dedicated
            // mesh-only proxies are displaced, never the NPC root or its VFX.
            foreach(var renderer in originals)
                if(renderer && !(renderer is SkinnedMeshRenderer) && !(renderer is MeshRenderer))
                {
                    suppressedRenderers[renderer]=renderer.forceRenderingOff;
                    renderer.forceRenderingOff=true;
                }
            slipRoot=new GameObject("Private Odin displaced body").transform;
            slipRoot.SetParent(transform,false);
            slipRoot.gameObject.SetActive(false);
            echoRoot=new GameObject("Private Odin afterimage").transform;
            echoRoot.SetParent(transform,false);
            echoRoot.gameObject.SetActive(false);
            foreach(var renderer in originals)
            {
                if(!renderer || !renderer.gameObject.activeInHierarchy || !renderer.enabled || renderer.forceRenderingOff) continue;
                var skin=renderer as SkinnedMeshRenderer;
                var filter=renderer.GetComponent<MeshFilter>();
                var mesh=skin?skin.sharedMesh:renderer is MeshRenderer && filter?filter.sharedMesh:null;
                if(!mesh || mesh.subMeshCount==0) continue;
                var materials=renderer.sharedMaterials;
                if(materials.Length==0) continue;
                var body=new Body { Renderer=renderer, Original=materials,
                    Main=new Material[materials.Length], Echo=new Material[mesh.subMeshCount],
                    OriginalColors=new Color[materials.Length], OriginalBlock=new MaterialPropertyBlock(),
                    ShadowMode=renderer.shadowCastingMode,
                    MotionMode=renderer.motionVectorGenerationMode,
                    SkinnedMotion=skin && skin.skinnedMotionVectors,
                    OriginalForceOff=renderer.forceRenderingOff,
                    OriginalReceiveShadows=renderer.receiveShadows };
                renderer.GetPropertyBlock(body.OriginalBlock);
                bodies.Add(body);
                for(int i=0;i<materials.Length;i++)
                {
                    var source=materials[i];
                    Color color=source && source.HasProperty("_Color")?source.color:Color.white;
                    body.OriginalColors[i]=color;
                    body.Main[i]=CreateMaterial(shader,standard,source,false);
                }
                for(int i=0;i<body.Echo.Length;i++)
                    body.Echo[i]=CreateMaterial(shader,standard,materials[Mathf.Min(i,materials.Length-1)],true);

                var ghost=new GameObject("Spectral pose snapshot");
                ghost.layer=renderer.gameObject.layer;
                ghost.transform.SetParent(echoRoot,false);
                body.EchoTransform=ghost.transform;
                var ghostFilter=ghost.AddComponent<MeshFilter>();
                if(skin)
                {
                    body.Snapshot=new Mesh { name="Private Odin pose" };
                    body.Snapshot.MarkDynamic();
                    ghostFilter.sharedMesh=body.Snapshot;
                }
                else ghostFilter.sharedMesh=mesh;
                body.EchoRenderer=ghost.AddComponent<MeshRenderer>();
                body.EchoRenderer.sharedMaterials=body.Echo;
                body.EchoRenderer.shadowCastingMode=ShadowCastingMode.Off;
                body.EchoRenderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                body.EchoRenderer.receiveShadows=false;
                body.EchoRenderer.lightProbeUsage=LightProbeUsage.Off;
                body.EchoRenderer.reflectionProbeUsage=ReflectionProbeUsage.Off;

                var displaced=new GameObject("Displaced body mesh");
                displaced.layer=renderer.gameObject.layer;
                displaced.transform.SetParent(slipRoot,false);
                body.SlipTransform=displaced.transform;
                displaced.AddComponent<MeshFilter>().sharedMesh=ghostFilter.sharedMesh;
                body.SlipRenderer=displaced.AddComponent<MeshRenderer>();
                body.SlipRenderer.sharedMaterials=body.Main;
                body.SlipRenderer.shadowCastingMode=ShadowCastingMode.Off;
                body.SlipRenderer.receiveShadows=false;
                body.SlipRenderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                body.SlipRenderer.lightProbeUsage=LightProbeUsage.Off;
                body.SlipRenderer.reflectionProbeUsage=ReflectionProbeUsage.Off;

                renderer.sharedMaterials=body.Main;
                renderer.SetPropertyBlock(null);
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
                renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                if(skin) skin.skinnedMotionVectors=false;
            }
            if(bodies.Count==0) throw new InvalidOperationException("No usable body renderers.");
            nextSlip=1.1f;
            initialized=true;
            ApplyBody(0f,0f,1f);
            KeepLightStable();
            logger.LogInfo("[OdinRitual] Spectral Odin ready: "+bodies.Count+" body renderers; shader="+shader.name);
        }

        private Material CreateMaterial(Shader shader,bool standard,Material source,bool echo)
        {
            var material=new Material(shader) { name=echo?"Private Odin echo":"Private Odin spectral body" };
            ownedMaterials.Add(material);
            if(source && source.HasProperty("_MainTex") && material.HasProperty("_MainTex"))
            {
                material.mainTexture=source.mainTexture;
                material.mainTextureScale=source.mainTextureScale;
                material.mainTextureOffset=source.mainTextureOffset;
            }
            if(standard)
            {
                if(source && source.HasProperty("_BumpMap") && source.GetTexture("_BumpMap"))
                {
                    material.SetTexture("_BumpMap",source.GetTexture("_BumpMap"));
                    material.EnableKeyword("_NORMALMAP");
                }
                material.SetFloat("_Mode",2f);
                material.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
                material.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite",0);
                material.SetFloat("_Metallic",0f);
                material.SetFloat("_Glossiness",.16f);
                material.SetOverrideTag("RenderType","Transparent");
                material.DisableKeyword("_ALPHATEST_ON");
                material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                material.EnableKeyword("_ALPHABLEND_ON");
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor",echo?new Color(.045f,.085f,.12f):new Color(.012f,.024f,.035f));
            }
            material.renderQueue=echo?3000:3001;
            return material;
        }

        internal void SetRitualPhase(bool active,float elapsed,float splitProgress=-1f)
        {
            ceremony=active; phaseTime=active?elapsed:0f;
            departureProgress=active?splitProgress:-1f;
            if(departureProgress<0f && splitCaptured)
            {
                foreach(var shadow in shadows) if(shadow.Root) shadow.Root.gameObject.SetActive(false);
                splitCaptured=false;
                SetDisplacedBody(Vector3.zero,Quaternion.identity,false);
            }
        }

        private void LateUpdate()
        {
            if(!initialized || released) return;
            try
            {
                float dt=Mathf.Min(Time.deltaTime,.1f);
                age+=dt; slipAge+=dt; echoAge+=dt;
                float intensity=Instability;
                // Animators may toggle native renderers/lights. Do not let
                // those auxiliary effects leak into our spectral pass.
                foreach(var pair in suppressedRenderers)
                    if(pair.Key) pair.Key.forceRenderingOff=true;
                foreach(var nativeLight in suppressedLights)
                    if(nativeLight) nativeLight.enabled=false;
                if(departureProgress>=0f)
                {
                    UpdateSplit(departureProgress);
                    return;
                }
                float departure=1f;
                if(age>=nextSlip)
                {
                    slipAge=echoAge=0f;
                    slipDuration=UnityEngine.Random.Range(.075f,.13f);
                    float sign=UnityEngine.Random.value<.5f?-1f:1f;
                    slipDirection=new Vector3(sign, UnityEngine.Random.Range(-.15f,.45f),
                        UnityEngine.Random.Range(-.28f,.28f)).normalized;
                    slipYaw=sign*UnityEngine.Random.Range(5f,11f);
                    nextSlip=age+Mathf.Lerp(UnityEngine.Random.Range(.95f,1.8f),
                        UnityEngine.Random.Range(.19f,.35f),intensity);
                    CaptureEcho(intensity);
                }
                float slip=slipAge<slipDuration?Mathf.Sin(Mathf.PI*slipAge/slipDuration):0f;
                // A short sharp displacement with a second smaller recoil.
                float snap=slipAge<slipDuration?Mathf.Sin(Mathf.PI*slipAge/slipDuration)+.32f*Mathf.Sin(3f*Mathf.PI*slipAge/slipDuration):0f;
                SetDisplacedBody(slipDirection*SlipAmplitude(intensity)*snap,
                    Quaternion.Euler(0f,slipYaw*snap*(.65f+.35f*intensity),0f),slipAge<slipDuration);

                float appear=Mathf.Clamp01(age/.85f);
                appear=appear*appear*(3f-2f*appear);
                ApplyBody(appear*departure,slip,intensity);
                ApplyEcho(appear*departure,intensity);
                KeepLightStable();
            }
            catch(Exception error)
            {
                if(!warned) { warned=true; log?.LogWarning("[OdinRitual] Spectral render disabled: "+error.Message); }
                Release(); enabled=false;
            }
        }

        private void ApplyBody(float visibility,float slip,float intensity)
        {
            float pulse=.80f+.075f*Mathf.Sin(age*2.1f)+.035f*Mathf.Sin(age*5.2f+1.1f);
            float alpha=Mathf.Clamp01(pulse-slip*(.12f+.16f*intensity))*visibility;
            foreach(var body in bodies)
                for(int i=0;i<body.Main.Length;i++)
                {
                    var original=body.OriginalColors[i];
                    var tint=Color.Lerp(original,new Color(.55f,.71f,.82f,1f),.18f+.13f*intensity);
                    tint.a=alpha*original.a;
                    body.Main[i].color=tint;
                    if(body.Main[i].HasProperty("_EmissionColor"))
                        body.Main[i].SetColor("_EmissionColor",new Color(.016f,.037f,.055f)*(visibility*(.65f+.7f*intensity+slip*.6f)));
                }
        }

        private void SetDisplacedBody(Vector3 offset,Quaternion rotation,bool active)
        {
            if(!slipRoot) return;
            active=active && completePose;
            slipRoot.localPosition=offset; slipRoot.localRotation=rotation;
            foreach(var body in bodies)
            {
                bool useProxy=active && body.PoseValid && body.Renderer
                    && body.Renderer.enabled && body.Renderer.gameObject.activeInHierarchy;
                if(body.Renderer) body.Renderer.forceRenderingOff=useProxy || body.OriginalForceOff;
                if(body.SlipRenderer) body.SlipRenderer.enabled=useProxy;
            }
            slipRoot.gameObject.SetActive(active);
        }

        internal static Bounds WorldBounds(Bounds local,Matrix4x4 matrix)
        {
            var c=matrix.MultiplyPoint3x4(local.center);
            var e=local.extents;
            var x=matrix.MultiplyVector(new Vector3(e.x,0f,0f));
            var y=matrix.MultiplyVector(new Vector3(0f,e.y,0f));
            var z=matrix.MultiplyVector(new Vector3(0f,0f,e.z));
            var extent=new Vector3(Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x),
                Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y),
                Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z));
            return new Bounds(c,extent*2f);
        }

        private bool BakeSkinInActorSpace(SkinnedMeshRenderer skin,Body body)
        {
            var mesh=body.Snapshot;
            var expected=skin.bounds;
            var actorCenter=transform.position+Vector3.up;
            if(!BakeSkinPose(skin,mesh,transform,poseVertices,poseNormals,poseTangents,
                out var bestUseScale,out var best)) return false;
            body.EchoTransform.localPosition=Vector3.zero;
            body.EchoTransform.localRotation=Quaternion.identity;
            body.EchoTransform.localScale=Vector3.one;
            var actual=WorldBounds(mesh.bounds,transform.localToWorldMatrix);
            if(!validSkinLogged)
            {
                validSkinLogged=true;
                log?.LogInfo("[OdinRitual] Skinned spectral pose accepted: "+skin.name+
                    "; bakeScale="+bestUseScale+"; bounds="+actual.size+
                    "; original="+expected.size+"; score="+best.ToString("F3"));
            }
            return true;
        }

        // Shared by the player's local afterimages. Never modifies the source
        // skin, its material, its rig or the actor transform.
        internal static bool BakeSkinPose(SkinnedMeshRenderer skin,Mesh mesh,Transform actor,
            List<Vector3> poseVertices,List<Vector3> poseNormals,List<Vector4> poseTangents,
            out bool bestUseScale,out float best)
        {
            var expected=skin.bounds;
            var actorCenter=actor.position+Vector3.up;
            // BakeMesh differs in how the renderer/rig scale is represented.
            // Compare explicit scale-free and scale-inclusive bakes in world
            // space, then put the chosen vertices directly in actor space.
            // No lossyScale decomposition on the resulting skinned proxy.
            var t=skin.transform;
            var noScale=Matrix4x4.TRS(t.position,t.rotation,Vector3.one);
            var candidates=new List<Matrix4x4>
            {
                skin.localToWorldMatrix,t.localToWorldMatrix,noScale,
                actor.localToWorldMatrix
            };
            if(skin.rootBone)
            {
                var bone=skin.rootBone;
                candidates.Add(bone.localToWorldMatrix);
                candidates.Add(Matrix4x4.TRS(bone.position,bone.rotation,Vector3.one));
            }
            best=float.PositiveInfinity;
            Matrix4x4 bestWorld=Matrix4x4.identity;
            bestUseScale=false;
            for(int pass=0;pass<2;pass++)
            {
                bool useScale=pass==1;
                skin.BakeMesh(mesh,useScale);
                mesh.RecalculateBounds();
                foreach(var world in candidates)
                {
                    float score=PoseScore(WorldBounds(mesh.bounds,world),expected,actorCenter);
                    if(score<best)
                    { best=score; bestWorld=world; bestUseScale=useScale; }
                }
            }
            if(float.IsInfinity(best) || float.IsNaN(best)) return false;
            skin.BakeMesh(mesh,bestUseScale);
            var matrix=actor.worldToLocalMatrix*bestWorld;
            var normalMatrix=matrix.inverse.transpose;
            mesh.GetVertices(poseVertices);
            mesh.GetNormals(poseNormals);
            mesh.GetTangents(poseTangents);
            for(int i=0;i<poseVertices.Count;i++)
                poseVertices[i]=matrix.MultiplyPoint3x4(poseVertices[i]);
            for(int i=0;i<poseNormals.Count;i++)
                poseNormals[i]=normalMatrix.MultiplyVector(poseNormals[i]).normalized;
            for(int i=0;i<poseTangents.Count;i++)
            {
                var tangent=poseTangents[i];
                var v=matrix.MultiplyVector(new Vector3(tangent.x,tangent.y,tangent.z)).normalized;
                poseTangents[i]=new Vector4(v.x,v.y,v.z,tangent.w*(matrix.determinant<0f?-1f:1f));
            }
            mesh.SetVertices(poseVertices);
            if(poseNormals.Count==poseVertices.Count) mesh.SetNormals(poseNormals);
            if(poseTangents.Count==poseVertices.Count) mesh.SetTangents(poseTangents);
            mesh.RecalculateBounds();
            var actual=WorldBounds(mesh.bounds,actor.localToWorldMatrix);
            return !float.IsInfinity(PoseScore(actual,expected,actorCenter));
        }

        private void CaptureEcho(float intensity)
        {
            SetDisplacedBody(Vector3.zero,Quaternion.identity,false);
            completePose=false;
            echoRoot.gameObject.SetActive(false);
            echoRoot.localPosition=Vector3.zero; echoRoot.localRotation=Quaternion.identity;
            bool hasSkin=false;
            int visible=0,valid=0,visibleSkins=0,validSkins=0;
            foreach(var body in bodies)
            {
                body.PoseValid=false;
                body.EchoRenderer.enabled=false;
                var renderer=body.Renderer;
                if(renderer is SkinnedMeshRenderer) hasSkin=true;
                if(!renderer || !renderer.gameObject.activeInHierarchy || !renderer.enabled || renderer.forceRenderingOff) continue;
                visible++;
                bool accepted;
                if(renderer is SkinnedMeshRenderer skin && body.Snapshot)
                {
                    visibleSkins++;
                    accepted=BakeSkinInActorSpace(skin,body);
                    if(accepted) validSkins++;
                }
                else
                {
                    var t=renderer.transform;
                    body.EchoTransform.SetPositionAndRotation(t.position,t.rotation);
                    var scale=t.lossyScale; var parentScale=echoRoot.lossyScale;
                    body.EchoTransform.localScale=new Vector3(
                        scale.x/Mathf.Max(.0001f,Mathf.Abs(parentScale.x)),
                        scale.y/Mathf.Max(.0001f,Mathf.Abs(parentScale.y)),
                        scale.z/Mathf.Max(.0001f,Mathf.Abs(parentScale.z)));
                    var mesh=body.EchoTransform.GetComponent<MeshFilter>().sharedMesh;
                    var expected=renderer.bounds;
                    accepted=mesh && ValidPoseBounds(WorldBounds(mesh.bounds,body.EchoTransform.localToWorldMatrix).size,
                        WorldBounds(mesh.bounds,body.EchoTransform.localToWorldMatrix).center-expected.center,expected.size);
                }
                if(!accepted)
                {
                    if(!invalidPoseLogged)
                    {
                        invalidPoseLogged=true;
                        log?.LogWarning("[OdinRitual] Rejecting incomplete spectral pose: "+renderer.name+
                            "; skin="+(renderer is SkinnedMeshRenderer)+"; original="+renderer.bounds.size);
                    }
                    continue;
                }
                body.SlipTransform.localPosition=body.EchoTransform.localPosition;
                body.SlipTransform.localRotation=body.EchoTransform.localRotation;
                body.SlipTransform.localScale=body.EchoTransform.localScale;
                body.PoseValid=true;
                body.EchoRenderer.enabled=true;
                valid++;
            }
            completePose=CompletePose(hasSkin,visible,valid,visibleSkins,validSkins);
            if(!completePose)
            {
                // An incomplete snapshot must not produce an animated staff
                // alongside an unmoving body.
                foreach(var body in bodies) body.EchoRenderer.enabled=false;
                return;
            }
            echoRoot.localPosition=slipDirection*(.12f+.32f*intensity);
            echoRoot.localRotation=Quaternion.Euler(0f,-slipYaw*intensity,0f);
            echoRoot.gameObject.SetActive(true);
        }

        private void ApplyEcho(float visibility,float intensity)
        {
            if(!echoRoot || !echoRoot.gameObject.activeSelf) return;
            float envelope=EchoEnvelope(echoAge)*visibility;
            if(envelope<=.001f) { echoRoot.gameObject.SetActive(false); return; }
            float alpha=envelope*(.13f+.20f*intensity);
            foreach(var body in bodies)
                foreach(var material in body.Echo)
                {
                    material.color=new Color(.42f,.66f,.81f,alpha);
                    if(material.HasProperty("_EmissionColor"))
                        material.SetColor("_EmissionColor",new Color(.055f,.11f,.16f)*envelope);
                }
            echoRoot.localPosition=slipDirection*(.12f+.32f*intensity+.11f*echoAge/EchoLifetime);
        }

        private void UpdateSplit(float progress)
        {
            progress=Mathf.Clamp01(progress);
            if(!splitCaptured)
            {
                // Capture one pose, then reuse the existing baked meshes for
                // all seven shadows. No further skin baking during the split.
                SetDisplacedBody(Vector3.zero,Quaternion.identity,false);
                slipDirection=Vector3.right; slipYaw=0f;
                CaptureEcho(1f);
                echoRoot.localPosition=Vector3.zero; echoRoot.localRotation=Quaternion.identity;
                if(shadows.Count==0)
                {
                    for(int i=0;i<DepartureShadowCount;i++)
                    {
                        var shadow=new Shadow { Root=new GameObject("Private Odin departing shadow "+i).transform };
                        shadow.Root.SetParent(transform,false);
                        shadow.Root.gameObject.SetActive(false);
                        shadows.Add(shadow);
                        foreach(var body in bodies)
                        {
                            var part=new GameObject("Shadow mesh");
                            part.layer=body.EchoRenderer.gameObject.layer;
                            part.transform.SetParent(shadow.Root,false);
                            part.AddComponent<MeshFilter>().sharedMesh=body.EchoTransform.GetComponent<MeshFilter>().sharedMesh;
                            var renderer=part.AddComponent<MeshRenderer>();
                            renderer.sharedMaterials=body.Echo;
                            renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
                            renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                            renderer.lightProbeUsage=LightProbeUsage.Off; renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                            shadow.Renderers.Add(renderer);
                        }
                    }
                }
                foreach(var shadow in shadows)
                {
                    shadow.Root.localPosition=Vector3.zero; shadow.Root.localRotation=Quaternion.identity;
                    for(int j=0;j<bodies.Count;j++)
                    {
                        var pose=bodies[j].EchoTransform;
                        var renderer=shadow.Renderers[j];
                        renderer.transform.localPosition=pose.localPosition;
                        renderer.transform.localRotation=pose.localRotation;
                        renderer.transform.localScale=pose.localScale;
                        renderer.enabled=completePose && bodies[j].EchoRenderer.enabled;
                    }
                    shadow.Root.gameObject.SetActive(true);
                }
                echoRoot.gameObject.SetActive(false);
                splitCaptured=true;
            }
            float spread=ShadowSpread(progress);
            float motion=age*38f;
            // Not a radial explosion: irregular staggered lateral/upward slips,
            // as if multiple unstable versions of the same being coexist.
            SetDisplacedBody(new Vector3(
                Mathf.Sin(motion*1.3f)*spread*.30f,Mathf.Sin(motion*.81f)*spread*.15f,
                Mathf.Cos(motion*.71f)*spread*.14f),
                Quaternion.Euler(0f,Mathf.Sin(motion)*12f*progress,0f),true);
            ApplyBody(1f-progress*.42f,.4f,1f);
            for(int i=0;i<shadows.Count;i++)
            {
                var shadow=shadows[i];
                float seed=i*2.399963f;
                float side=i%2==0?1f:-1f;
                float jitter=Mathf.Sin(motion*(.85f+i*.075f)+seed);
                shadow.Root.localPosition=new Vector3(
                    side*spread*(.30f+i*.085f)+jitter*spread*.22f,
                    spread*(.05f+i*.035f)+Mathf.Cos(motion*.9f+seed)*spread*.16f,
                    Mathf.Sin(seed+motion*.65f)*spread*.38f);
                shadow.Root.localRotation=Quaternion.Euler(
                    Mathf.Sin(seed+motion)*4f,side*(4f+i*2f)+jitter*9f,Mathf.Cos(seed+motion*.9f)*5f);
                // Fade the copies in quickly, then retain their density up to
                // the impact. Stagger activation over the first fraction of the rise.
                float reveal=Mathf.Clamp01((progress-i*.035f)/.14f);
                float alpha=reveal*ShadowOpacity(progress)*(.65f+.35f*Mathf.Sin(seed+motion*1.1f)*Mathf.Sin(seed+motion*1.1f));
                shadowBlock.SetColor("_Color",new Color(.38f,.58f,.72f,alpha));
                shadowBlock.SetColor("_EmissionColor",new Color(.035f,.065f,.095f)*alpha);
                foreach(var renderer in shadow.Renderers) renderer.SetPropertyBlock(shadowBlock);
            }
            KeepLightStable();
        }

        private void KeepLightStable()
        {
            if(!glow) return;
            // The actor root is stationary; retain the ceremonial light's
            // original position even if a native animator touches its children.
            glow.transform.position=glowAnchor;
            float appear=Mathf.Clamp01(age/.85f);
            float exit=departureProgress>=0f?1f-Mathf.Clamp01(departureProgress):1f;
            glow.intensity=lightIntensity*appear*appear*(3f-2f*appear)*exit;
        }

        private void Release()
        {
            if(released) return;
            released=true;
            if(echoRoot) { echoRoot.gameObject.SetActive(false); Destroy(echoRoot.gameObject); }
            if(slipRoot) { slipRoot.gameObject.SetActive(false); Destroy(slipRoot.gameObject); }
            foreach(var shadow in shadows)
                if(shadow.Root) { shadow.Root.gameObject.SetActive(false); Destroy(shadow.Root.gameObject); }
            shadows.Clear();
            foreach(var body in bodies)
            {
                if(body.Renderer)
                {
                    body.Renderer.sharedMaterials=body.Original;
                    body.Renderer.SetPropertyBlock(body.OriginalBlock);
                    body.Renderer.shadowCastingMode=body.ShadowMode;
                    body.Renderer.receiveShadows=body.OriginalReceiveShadows;
                    body.Renderer.forceRenderingOff=body.OriginalForceOff;
                    body.Renderer.motionVectorGenerationMode=body.MotionMode;
                    if(body.Renderer is SkinnedMeshRenderer skin) skin.skinnedMotionVectors=body.SkinnedMotion;
                }
                if(body.Snapshot) Destroy(body.Snapshot);
            }
            foreach(var material in ownedMaterials) if(material) Destroy(material);
            bodies.Clear(); ownedMaterials.Clear();
            foreach(var nativeLight in suppressedLights) if(nativeLight) nativeLight.enabled=originalEnabledLights.Contains(nativeLight);
            suppressedLights.Clear(); originalEnabledLights.Clear();
            foreach(var pair in suppressedRenderers) if(pair.Key) pair.Key.forceRenderingOff=pair.Value;
            suppressedRenderers.Clear();
            if(initialized && glow) { glow.transform.position=glowAnchor; glow.intensity=lightIntensity; }
        }
        private void OnDisable() => Release();
        private void OnDestroy() => Release();
    }
}
