using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Audio;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // One private, short vision per accepted rune; the normal Odin grading
    // owns the camera profile and restores it together with Clairvoyance.
    internal sealed class AnomalyRuneVision : IDisposable
    {
        private static AnomalyRuneVision active;
        private readonly ManualLogSource log;
        private Player owner;
        private GameObject overlay;
        private RawImage left, right, veil;
        private Texture2D eye;
        private Camera camera;
        private CommandBuffer colorPass;
        private Renderer[] energy;
        private AudioSource raven;
        private readonly SorceryAudioRegistry audio;
        private float start;
        private bool reduced, called, warned;

        internal AnomalyRuneVision(ManualLogSource log)
        {
            this.log=log;
            audio=new SorceryAudioRegistry(log);
            // Prepare the texture on client initialization, not on the frame
            // when the player studies the rune.
            if(!Effects.ShiftVfxSystem.Headless)
            {
                audio.Register("odin_rune_crow","ReddeqsUtilitySorcery.Assets.odin_rune_crow.wav");
                try { eye=CreateEye(); } catch(Exception e) { Warn(e); }
            }
        }

        internal static float WorldStrength(float age, bool reduced)
        {
            if (age < 0f || age >= 1.65f) return 0f;
            float amount = Mathf.SmoothStep(0f,1f,Mathf.Clamp01(age/.19f)) *
                (1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01((age-.96f)/.69f)));
            return amount * (reduced ? .30f : 1f);
        }

        internal static float EyeStrength(float age, bool reduced)
        {
            if (age < .08f || age >= .93f) return 0f;
            float rise = Mathf.SmoothStep(0f,1f,Mathf.Clamp01((age-.08f)/.13f));
            float fall = 1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01((age-.32f)/.61f));
            return rise * fall * (reduced ? .19f : .68f);
        }

        private static float RavenGain() =>
            AnomalyDryAudio.CueVolume(LocalPresentationSettings.Volume(1f),1f,AnomalyDryAudio.UserGain());

        internal static float AtmosphereStrength => active != null && active.owner
            && active.owner == Player.m_localPlayer && !active.owner.IsDead()
            && !active.owner.IsTeleporting() && !active.owner.InCutscene()
            ? WorldStrength(Time.unscaledTime-active.start,active.reduced) : 0f;

        internal void Begin(Player player, GameObject root, bool lowEffects)
        {
            Cancel();
            owner=player; reduced=lowEffects; start=Time.unscaledTime; called=false;
            active=this;
            try
            {
                energy=root.GetComponentsInChildren<Renderer>(true);
                Camera.onPreCull+=BeforeRender;
                EnsureEyes(root.transform);
            }
            catch(Exception e) { Warn(e); }
            try
            {
                // A short, close recorded warning cry, separate from the
                // gentle native Hugin greeting used during awakening.
                var clip=audio.Resolve("odin_rune_crow");
                if(clip)
                {
                    raven=root.AddComponent<AudioSource>();
                    raven.playOnAwake=false;
                    raven.loop=false;
                    raven.clip=clip;
                    AnomalyDryAudio.Configure(raven);
                    raven.priority=0;
                    raven.pitch=1f;
                }
            }
            catch(Exception e) { Warn(e); }
        }

        internal void Tick(float age)
        {
            if (active!=this) return;
            try
            {
                if(!called && age>=.14f)
                {
                    called=true;
                    if(raven && raven.clip && RavenGain()>0f)
                    {
                        AnomalyDryAudio.Play(raven,RavenGain(),log);
                        raven.priority=0;
                    }
                }
                if(raven && raven.isPlaying)
                {
                    AnomalyDryAudio.EnsureDirect(raven);
                    raven.volume=RavenGain()*Mathf.Clamp01((1.8f-age)/.09f);
                }
                float alpha=EyeStrength(age,reduced);
                if(left && right && veil)
                {
                    // Single soft flash, no repeated strobing or pure white screen.
                    float flash = reduced ? 0f : alpha*.12f;
                    veil.color=new Color(.74f,.79f,.83f,flash);
                    left.color=right.color=new Color(.85f,.92f,1f,alpha);
                    if(overlay) overlay.SetActive(alpha>0.001f);
                }
            }
            catch(Exception e) { Warn(e); }
        }

        // Native grading affects the whole camera, including the transparent
        // energy. Repaint only the private rune renderers after that grading
        // using their original materials, gradients and depth test.
        private void BeforeRender(Camera current)
        {
            if(current!=Utils.GetMainCamera())
            {
                if(current==camera) Detach();
                return;
            }
            try
            {
                if(camera!=current)
                {
                    Detach();
                    camera=current;
                    colorPass=new CommandBuffer { name="Utility Sorcery Rune vision color" };
                    camera.AddCommandBuffer(CameraEvent.AfterImageEffects,colorPass);
                }
                colorPass.Clear();
                if(AtmosphereStrength<=.002f || energy==null) return;
                colorPass.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                foreach(var renderer in energy)
                    if(renderer && renderer.enabled && renderer.gameObject.activeInHierarchy && renderer.sharedMaterial)
                        colorPass.DrawRenderer(renderer,renderer.sharedMaterial,0,0);
            }
            catch(Exception e) { Warn(e); Detach(); }
        }

        private void EnsureEyes(Transform root)
        {
            if(!eye) eye=CreateEye();
            overlay=new GameObject("Odin rune vision",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            overlay.transform.SetParent(root,false);
            var canvas=overlay.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder=159;
            var scaler=overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight=.5f;
            veil=Image("Vision veil",null,new Vector2(0,0),new Vector2(1,1));
            left=Image("Hugin eye",eye,new Vector2(.30f,.55f),new Vector2(.30f,.55f));
            right=Image("Munin eye",eye,new Vector2(.70f,.55f),new Vector2(.70f,.55f));
            left.rectTransform.sizeDelta=right.rectTransform.sizeDelta=new Vector2(650,650);
            right.uvRect=new Rect(1f,0f,-1f,1f);
            overlay.SetActive(false);
        }

        private RawImage Image(string name,Texture texture,Vector2 min,Vector2 max)
        {
            var obj=new GameObject(name,typeof(RectTransform),typeof(RawImage));
            obj.transform.SetParent(overlay.transform,false);
            var image=obj.GetComponent<RawImage>();
            image.texture=texture;image.color=Color.clear;image.raycastTarget=false;
            var rect=image.rectTransform;
            rect.anchorMin=min;rect.anchorMax=max;rect.offsetMin=rect.offsetMax=Vector2.zero;
            return image;
        }

        // A round corvid pupil set in a pale, irregular iris. Soft translucent
        // feather/smoke filaments around it dissolve before the texture edges.
        private static Texture2D CreateEye()
        {
            const int size=384;
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                float u=(x+.5f-size*.5f)/(size*.5f), v=(y+.5f-size*.5f)/(size*.5f);
                float r=Mathf.Sqrt(u*u+v*v);
                float a=Mathf.Atan2(v,u);
                float grain=.5f+.25f*Mathf.Sin(a*39f+r*24f)+.15f*Mathf.Sin(a*73f-r*32f)
                    +.1f*Mathf.Cos(a*117f+r*49f);
                float irregular=.013f*Mathf.Sin(a*7f)+.008f*Mathf.Sin(a*13f+.8f);
                float irisOuter=1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01((r-.395f-irregular)/.105f));
                float pupilEdge=Mathf.SmoothStep(0f,1f,Mathf.Clamp01((r-.18f)/.055f));
                float fibers=irisOuter*pupilEdge*(.44f+.52f*grain);
                float rim=Mathf.Exp(-Mathf.Pow((r-.405f-irregular)/.047f,2f))*.30f;
                float socket=Mathf.Exp(-Mathf.Pow((r-.43f)/.19f,2f))*.20f;
                // Fine, broken radial wisps; asymmetry is mirrored for the pair.
                float feather=.5f+.5f*Mathf.Sin(a*23f+r*17f+2.3f*Mathf.Sin(a*5f));
                float wisp=Mathf.Pow(feather,4f)*Mathf.Exp(-Mathf.Pow((r-.58f)/.22f,2f))*.24f;
                float fade=1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01((r-.63f)/.34f));
                float glint=Mathf.Exp(-((u+.105f)*(u+.105f)*650f+(v-.126f)*(v-.126f)*1200f))*.70f;
                float dark=(1f-pupilEdge)*irisOuter*.58f;
                float light=Mathf.Clamp01(fibers+rim+socket+wisp+glint);
                float alpha=Mathf.Clamp01((light+dark)*fade);
                float tone=alpha>.001f ? Mathf.Clamp01(light/(light+dark+.001f)) : 0f;
                pixels[y*size+x]=new Color(.13f+.79f*tone,.17f+.78f*tone,.22f+.77f*tone,alpha);
            }
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false)
            {name="Odin spectral raven eye",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            texture.SetPixels32(pixels);texture.Apply(false,true);
            return texture;
        }

        private void Detach()
        {
            if(camera && colorPass!=null) camera.RemoveCommandBuffer(CameraEvent.AfterImageEffects,colorPass);
            colorPass?.Release();colorPass=null;camera=null;
        }

        internal void Cancel()
        {
            if(active==this) active=null;
            Camera.onPreCull-=BeforeRender;
            Detach();
            if(raven) raven.Stop();
            if(overlay) { overlay.SetActive(false); Object.Destroy(overlay); }
            overlay=null; left=right=veil=null; raven=null; owner=null;energy=null;
        }

        private void Warn(Exception e)
        {
            if(warned)return;
            warned=true;log?.LogWarning("[AnomalyRuneVision] "+e.Message);
        }

        public void Dispose()
        {
            Cancel();
            audio.Dispose();
            if(eye) Object.Destroy(eye);
            eye=null;
        }
    }
}