using System;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Anomalies;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;
using UnityEngine.PostProcessing;

namespace ReddeqsUtilitySorcery.Effects
{
    // Private main-camera pressure. No second camera, no weather changes,
    // no permanent camera transform or shared post-processing setting changes.
    internal sealed class AnomalyScreenEffects : MonoBehaviour
    {
        private ConfigEntry<bool> visualEnabled;
        private ConfigEntry<float> radius, shake, distortion, chromatic;
        private ManualLogSource log;
        private SorceryUI screen;
        private Camera camera, shiftedCamera;
        private Vector3 originalPosition, appliedPosition;
        private bool shifted, spatial, triedShader, warnedNative;
        private float pressure;
        private AssetBundle bundle;
        private Material material;
        private AnomalyPressureImage image;
        private PostProcessingBehaviour post;
        private PostProcessingProfile profile;
        private bool ownsChromatic, baseEnabled, appliedEnabled;
        private float baseIntensity, appliedIntensity;

        internal void Initialize(ConfigFile config,ManualLogSource logger)
        {
            log=logger;screen=GetComponent<SorceryUI>();
            var section=SorceryConfigSections.Anomalies;
            visualEnabled=config.Bind(section,"ScreenEffectsEnabled",true,
                "Enable local anomaly pressure and camera effects.");
            radius=config.Bind(section,"ScreenEffectsRadius",18f,new ConfigDescription(
                "Distance where spatial pressure begins.",new AcceptableValueRange<float>(4f,50f)));
            shake=Number(config,section,"ScreenShake",.7f,"Rendering-only camera tremor; zero disables shake.");
            distortion=Number(config,section,"ScreenDistortion",.8f,"Full-screen wave refraction strength; zero disables waves.");
            chromatic=Number(config,section,"ScreenChromatic",.65f,"Chromatic separation strength; zero disables color separation.");
        }

        private static ConfigEntry<float> Number(ConfigFile config,string section,string key,float value,string description) =>
            config.Bind(section,key,value,new ConfigDescription(description,new AcceptableValueRange<float>(0f,1f)));

        internal static float NextPressure(float current,float target,bool hardCut,bool ceremony,float dt)
        {
            if(hardCut)return 0f;
            if(ceremony)return target;
            return Mathf.MoveTowards(current,target,Mathf.Max(0f,dt)/(target>current ? .55f : .9f));
        }

        private void OnEnable()
        {
            Camera.onPreCull+=BeforeRender;
            Camera.onPostRender+=AfterRender;
        }
        private void LateUpdate()
        {
            RestorePose();
            if(visualEnabled==null)return;
            var player=Player.m_localPlayer;
            var native=Utils.GetMainCamera();
            if(!visualEnabled.Value || !native || (screen && screen.IsOpen)
                || !PlayerAuthority.IsWorldReady || !PlayerAuthority.IsLocalOwner(player)
                || player.IsDead() || player.IsTeleporting() || player.InCutscene()
                || OdinAwakeningEncounter.IsEncounterActive)
            {ResetEffect();return;}
            if(camera!=native)
            {
                ResetEffect();camera=native;
                post=native.GetComponent<PostProcessingBehaviour>();
                if(!post)post=native.GetComponentInChildren<PostProcessingBehaviour>();
            }
            float target=AnomalyManager.ScreenPressure(player,radius.Value,out bool nextSpatial,out bool cut,out bool ceremony);
            if(target>0f)spatial=nextSpatial;
            pressure=NextPressure(pressure,target,cut,ceremony,Time.unscaledDeltaTime);
            if(pressure<=.0001f)
            {
                pressure=0f;
                if(image)image.enabled=false;
                RestoreChromatic();return;
            }
            // Prefer a real image-space distortion pass, with a native
            // chromatic-only fallback if the optional shader was not built.
            if(distortion.Value>0f || chromatic.Value>0f)EnsureMaterial();
            if(material && !image)
            {
                image=camera.gameObject.AddComponent<AnomalyPressureImage>();
                image.Initialize(material,log);
            }
            if(image && !image.Failed && (distortion.Value>0f || chromatic.Value>0f))
            {
                RestoreChromatic();
                image.SetPressure(pressure,spatial,distortion.Value,chromatic.Value);
                image.enabled=true;
            }
            else
            {
                if(image)image.enabled=false;
                ApplyChromatic();
            }
        }

        private void EnsureMaterial()
        {
            if(triedShader)return;
            triedShader=true;
            try
            {
                using(var stream=typeof(AnomalyScreenEffects).Assembly.GetManifestResourceStream(
                    "ReddeqsUtilitySorcery.Assets.anomalypressure"))
                {
                    if(stream!=null)
                    {
                        using(var bytes=new MemoryStream())
                        {stream.CopyTo(bytes);bundle=AssetBundle.LoadFromMemory(bytes.ToArray());}
                        var shader=bundle?bundle.LoadAsset<Shader>("Assets/AnomalyPressure/AnomalyPressure.shader"):null;
                        if(shader && shader.isSupported)
                        {
                            material=new Material(shader){name="Private anomaly screen pressure",hideFlags=HideFlags.HideAndDontSave};
                            log?.LogInfo("[AnomalyScreen] Full-screen wave shader loaded.");
                            return;
                        }
                    }
                }
            }
            catch(Exception e){log?.LogWarning("[AnomalyScreen] Wave shader unavailable: "+e.Message);}
            log?.LogWarning("[AnomalyScreen] Using native chromatic aberration and camera tremor. Build tools/BuildAnomalyPressure.ps1 for wave distortion.");
        }

        private void BeforeRender(Camera current)
        {
            if(!isActiveAndEnabled || current!=camera || pressure<=0f || shake==null || shake.Value<=0f)return;
            RestorePose();
            var tr=current.transform;
            // Do not change the player's aim, rotation, FOV or input state.
            // Two coherent noise frequencies create a different character
            // for each type without per-frame random strobing.
            float t=Time.unscaledTime;
            float f=spatial?17f:7f;
            float x=(Mathf.PerlinNoise(t*f,13.7f)-.5f)*2f;
            float y=(Mathf.PerlinNoise(27.1f,t*f*1.17f)-.5f)*2f;
            float detail=spatial ? .32f : .12f;
            x=(1f-detail)*x+detail*(Mathf.PerlinNoise(t*29f,7.3f)-.5f)*2f;
            y=(1f-detail)*y+detail*(Mathf.PerlinNoise(9.8f,t*31f)-.5f)*2f;
            float amplitude=.075f*shake.Value*Mathf.Pow(pressure,1.45f);
            originalPosition=tr.position;appliedPosition=originalPosition+(tr.right*x+tr.up*y)*amplitude;
            shiftedCamera=current;shifted=true;tr.position=appliedPosition;
        }
        private void AfterRender(Camera current){if(current==shiftedCamera)RestorePose();}
        private void RestorePose()
        {
            if(!shifted)return;
            shifted=false;
            if(shiftedCamera && (shiftedCamera.transform.position-appliedPosition).sqrMagnitude<.000001f)
                shiftedCamera.transform.position=originalPosition;
            shiftedCamera=null;
        }

        private void ApplyChromatic()
        {
            if(chromatic.Value<=0f || !post || !post.isActiveAndEnabled || !post.profile)
            {RestoreChromatic();return;}
            if(profile!=post.profile){RestoreChromatic();profile=post.profile;}
            try
            {
                var model=profile.chromaticAberration;
                if(model==null)return;
                var settings=model.settings;
                if(!ownsChromatic)
                {
                    baseIntensity=appliedIntensity=settings.intensity;
                    baseEnabled=appliedEnabled=model.enabled;ownsChromatic=true;
                }
                if(settings.intensity!=appliedIntensity)baseIntensity=settings.intensity;
                if(model.enabled!=appliedEnabled)baseEnabled=model.enabled;
                float target=Mathf.Clamp01(.48f*chromatic.Value*pressure);
                settings.intensity=Mathf.Max(baseEnabled?baseIntensity:0f,target);
                appliedIntensity=settings.intensity;appliedEnabled=baseEnabled || target>0f;
                if(!settings.Equals(model.settings))model.settings=settings;
                if(model.enabled!=appliedEnabled)model.enabled=appliedEnabled;
            }
            catch(Exception e)
            {
                RestoreChromatic();
                if(!warnedNative){warnedNative=true;log?.LogWarning("[AnomalyScreen] Native chromatic aberration unavailable: "+e.Message);}
            }
        }
        private void RestoreChromatic()
        {
            if(ownsChromatic && profile && profile.chromaticAberration!=null)
            {
                var model=profile.chromaticAberration;var settings=model.settings;
                if(settings.intensity==appliedIntensity)
                {settings.intensity=baseIntensity;if(!settings.Equals(model.settings))model.settings=settings;}
                if(model.enabled==appliedEnabled)model.enabled=baseEnabled;
            }
            ownsChromatic=false;profile=null;
        }
        private void ResetEffect()
        {
            RestorePose();RestoreChromatic();pressure=0f;
            if(image){image.enabled=false;Destroy(image);}
            image=null;camera=null;post=null;
        }
        private void OnDisable()
        {
            Camera.onPreCull-=BeforeRender;Camera.onPostRender-=AfterRender;
            ResetEffect();
        }
        private void OnDestroy()
        {
            ResetEffect();
            if(material)Destroy(material);
            if(bundle)bundle.Unload(false);
        }
    }

    // Attached only to the native camera; ordinary overlay UI is drawn later.
    // The shader samples the already rendered scene, not a second render.
    internal sealed class AnomalyPressureImage : MonoBehaviour
    {
        private Material material;
        private ManualLogSource log;
        private float pressure,distortion,chromatic;
        private bool spatial;
        internal bool Failed {get;private set;}
        internal void Initialize(Material value,ManualLogSource logger){material=value;log=logger;}
        internal void SetPressure(float value,bool violet,float waves,float color)
        {pressure=value;spatial=violet;distortion=waves;chromatic=color;}
        private void OnRenderImage(RenderTexture source,RenderTexture destination)
        {
            if(Failed || !material || pressure<=0f){Graphics.Blit(source,destination);return;}
            try
            {
                material.SetFloat("_Pressure",pressure);
                material.SetFloat("_Spatial",spatial?1f:0f);
                material.SetFloat("_Wave",distortion);
                material.SetFloat("_Chromatic",chromatic);
                material.SetFloat("_Clock",Time.unscaledTime);
                Graphics.Blit(source,destination,material,0);
            }
            catch(Exception e)
            {
                Failed=true;
                log?.LogWarning("[AnomalyScreen] Image pass failed; retaining native fallback: "+e.Message);
                Graphics.Blit(source,destination);
            }
        }
    }
}
