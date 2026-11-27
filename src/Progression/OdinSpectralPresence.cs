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
        }

        private readonly List<Body> bodies = new List<Body>();
        private readonly List<Material> ownedMaterials = new List<Material>();
        private ManualLogSource log;
        private Light glow;
        private float lightIntensity, age, nextSlip, slipAge=1f, slipDuration, echoAge=1f;
        private float phaseTime;
        private bool ceremony, initialized, released, warned;
        private Vector3 anchorPosition, slipDirection;
        private Quaternion anchorRotation;
        private Transform echoRoot;
        private float slipYaw;
        private const float EchoLifetime=.30f;

        internal static float PhaseIntensity(bool active,float elapsed)
        {
            if(!active) return .24f;
            float transfer=Mathf.Clamp01((elapsed-.8f)/(OdinRitual.GrantAt-.8f));
            float departure=Mathf.Clamp01((elapsed-OdinRitual.GrantAt)/(OdinRitual.DepartureAt-OdinRitual.GrantAt));
            return Mathf.Lerp(.24f,.67f,transfer)+.33f*departure;
        }
        internal static float DepartureOpacity(bool active,float elapsed)
        {
            if(!active) return 1f;
            float t=Mathf.Clamp01((elapsed-3.85f)/(OdinRitual.DepartureAt-3.85f));
            return 1f-t*t*(3f-2f*t);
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
            if(glow) lightIntensity=glow.intensity;
            anchorPosition=transform.position; anchorRotation=transform.rotation;
            var shader=Shader.Find("Standard");
            bool standard=shader && shader.isSupported;
            if(!standard) shader=Shader.Find("Sprites/Default");
            if(!shader || !shader.isSupported)
                throw new InvalidOperationException("No supported transparent body shader.");

            // Collect the original renderers before constructing any echoes.
            var originals=GetComponentsInChildren<Renderer>(false);
            echoRoot=new GameObject("Private Odin afterimage").transform;
            echoRoot.SetParent(transform,false);
            echoRoot.gameObject.SetActive(false);
            foreach(var renderer in originals)
            {
                if(!renderer || !renderer.enabled || renderer.forceRenderingOff) continue;
                var skin=renderer as SkinnedMeshRenderer;
                var filter=renderer.GetComponent<MeshFilter>();
                var mesh=skin?skin.sharedMesh:renderer is MeshRenderer && filter?filter.sharedMesh:null;
                if(!mesh || mesh.subMeshCount==0) continue;
                var materials=renderer.sharedMaterials;
                if(materials.Length==0) continue;
                var body=new Body { Renderer=renderer, Original=materials,
                    Main=new Material[materials.Length], Echo=new Material[mesh.subMeshCount],
                    OriginalColors=new Color[materials.Length], OriginalBlock=new MaterialPropertyBlock(),
                    ShadowMode=renderer.shadowCastingMode };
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
                body.EchoRenderer.receiveShadows=false;
                body.EchoRenderer.lightProbeUsage=LightProbeUsage.Off;
                body.EchoRenderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                renderer.sharedMaterials=body.Main;
                renderer.SetPropertyBlock(null);
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            if(bodies.Count==0) throw new InvalidOperationException("No usable body renderers.");
            nextSlip=1.1f;
            initialized=true;
            ApplyBody(0f,0f,1f);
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

        internal void SetRitualPhase(bool active,float elapsed)
        { ceremony=active; phaseTime=active?elapsed:0f; }

        private void LateUpdate()
        {
            if(!initialized || released) return;
            try
            {
                float dt=Mathf.Min(Time.deltaTime,.1f);
                age+=dt; slipAge+=dt; echoAge+=dt;
                float intensity=Instability, departure=DepartureOpacity(ceremony,phaseTime);
                if(age>=nextSlip && departure>.04f)
                {
                    slipAge=echoAge=0f;
                    slipDuration=UnityEngine.Random.Range(.10f,.18f);
                    float sign=UnityEngine.Random.value<.5f?-1f:1f;
                    slipDirection=new Vector3(sign, UnityEngine.Random.Range(-.15f,.45f),
                        UnityEngine.Random.Range(-.28f,.28f)).normalized;
                    slipYaw=sign*UnityEngine.Random.Range(1.2f,2.6f);
                    nextSlip=age+Mathf.Lerp(UnityEngine.Random.Range(2.0f,3.8f),
                        UnityEngine.Random.Range(.40f,.72f),intensity);
                    CaptureEcho(intensity);
                }
                float slip=slipAge<slipDuration?Mathf.Sin(Mathf.PI*slipAge/slipDuration):0f;
                transform.position=anchorPosition+anchorRotation*(slipDirection*(.018f+.065f*intensity)*slip);
                transform.rotation=anchorRotation*Quaternion.Euler(0f,slipYaw*slip*intensity,0f);

                float appear=Mathf.Clamp01(age/.85f);
                appear=appear*appear*(3f-2f*appear);
                ApplyBody(appear*departure,slip,intensity);
                ApplyEcho(appear*departure,intensity);
                if(glow) glow.intensity=lightIntensity*appear*departure*(.85f+.15f*Mathf.Sin(age*2.7f)+slip*.18f);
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

        private void CaptureEcho(float intensity)
        {
            echoRoot.gameObject.SetActive(false);
            echoRoot.localPosition=Vector3.zero; echoRoot.localRotation=Quaternion.identity;
            foreach(var body in bodies)
            {
                var renderer=body.Renderer;
                if(!renderer || !renderer.gameObject.activeInHierarchy || !renderer.enabled)
                { body.EchoRenderer.enabled=false; continue; }
                if(renderer is SkinnedMeshRenderer skin && body.Snapshot)
                    skin.BakeMesh(body.Snapshot);
                var t=renderer.transform;
                body.EchoTransform.SetPositionAndRotation(t.position,t.rotation);
                // The echo root shares the actor's unit-scale transform; retain
                // the body mesh's world scale, including nested rig transforms.
                var scale=t.lossyScale; var parentScale=echoRoot.lossyScale;
                body.EchoTransform.localScale=new Vector3(
                    scale.x/Mathf.Max(.0001f,Mathf.Abs(parentScale.x)),
                    scale.y/Mathf.Max(.0001f,Mathf.Abs(parentScale.y)),
                    scale.z/Mathf.Max(.0001f,Mathf.Abs(parentScale.z)));
                body.EchoRenderer.enabled=true;
            }
            echoRoot.localPosition=slipDirection*(.055f+.14f*intensity);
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
            echoRoot.localPosition=slipDirection*(.055f+.14f*intensity+.055f*echoAge/EchoLifetime);
        }

        private void Release()
        {
            if(released) return;
            released=true;
            if(echoRoot) { echoRoot.gameObject.SetActive(false); Destroy(echoRoot.gameObject); }
            foreach(var body in bodies)
            {
                if(body.Renderer)
                {
                    body.Renderer.sharedMaterials=body.Original;
                    body.Renderer.SetPropertyBlock(body.OriginalBlock);
                    body.Renderer.shadowCastingMode=body.ShadowMode;
                }
                if(body.Snapshot) Destroy(body.Snapshot);
            }
            foreach(var material in ownedMaterials) if(material) Destroy(material);
            bodies.Clear(); ownedMaterials.Clear();
            if(initialized)
            {
                transform.SetPositionAndRotation(anchorPosition,anchorRotation);
                if(glow) glow.intensity=lightIntensity;
            }
        }
        private void OnDisable() => Release();
        private void OnDestroy() => Release();
    }
}
