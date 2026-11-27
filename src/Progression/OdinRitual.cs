using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Equipment;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Progression
{
    // Private ceremonial presentation. No networked objects, weather or time
    // modifications. Grant authority remains in OdinAwakeningEncounter.
    internal sealed class OdinRitual : IDisposable
    {
        internal const float GrantAt = 3.6f, Duration = 7f, PreviewDuration = 10f;
        internal static OdinRitual Current { get; private set; }
        internal static bool BlocksInput => Current != null && Current.running && Current.player == Player.m_localPlayer;
        internal static bool Atmosphere => AtmosphereStrength > .001f;
        internal static float AtmosphereStrength => Current != null && Current.player && Current.player == Player.m_localPlayer
            ? Current.ambientStrength * Current.PresentationFade : 0f;
        private float PresentationFade => running ? Mathf.Clamp01((Duration-elapsed)/1.6f) : 1f;
        internal static bool Preview(Player p) => Current != null && p && p == Current.player && Current.previewUntil > Time.unscaledTime;
        private readonly Transform root;
        private readonly ManualLogSource log;
        private readonly SorceryParticles particles;
        private readonly SorceryAudioRegistry audio;
        private readonly List<Vector3> stones = new List<Vector3>();
        private readonly List<GameObject> runes = new List<GameObject>();
        private readonly List<MeshRenderer> runeRenderers = new List<MeshRenderer>();
        private readonly MaterialPropertyBlock runeProperties = new MaterialPropertyBlock();
        private readonly Material runeMaterial;
        private readonly Mesh runeMesh;
        private readonly Texture2D runeTexture;
        private readonly AudioSource drone, accent;
        private ParticleSystem mist, energy, smoke;
        private Player player;
        private GameObject odin;
        private Vector3 center, startPosition;
        private float elapsed, nextEmit, previewUntil, ambientStrength, approachTarget;
        private bool damaged;
        private bool approaching, present, running, granted, departed, disposed;
        private Func<bool> commit;
        private Action depart, finish;
        private Camera modifiedCamera;
        private float originalFov, appliedFov;
        private Camera fogCamera;
        private bool fogApplied, originalFog;
        private FogMode originalFogMode;
        private Color originalFogColor;
        private float originalFogDensity, originalFogStart, originalFogEnd;

        internal OdinRitual(Transform parent, ManualLogSource logger)
        {
            log = logger;
            root = new GameObject("PrivateOdinRitual").transform;
            root.SetParent(parent, false);
            particles = new SorceryParticles(log);
            audio = new SorceryAudioRegistry(log);
            audio.RegisterGenerated("odin_drone", DroneSamples(), 24000);
            audio.RegisterGenerated("odin_grant", AccentSamples(), 24000);
            drone = Source("Odin ritual drone", true, "odin_drone");
            accent = Source("Odin ritual accent", false, "odin_grant");
            var native = Canvas.GetDefaultCanvasMaterial();
            if (native && native.shader && native.shader.isSupported)
            {
                runeTexture = MakeRune();
                runeMaterial = new Material(native) { name = "Odin private rune", mainTexture = runeTexture, renderQueue = 3001 };
                runeMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
                runeMaterial.DisableKeyword("UNITY_UI_CLIP_RECT");
                runeMaterial.DisableKeyword("UNITY_UI_ALPHACLIP");
                runeMesh = new Mesh { name = "Odin rune plane" };
                runeMesh.vertices = new[] { new Vector3(-.5f,-.5f,0), new Vector3(-.5f,.5f,0), new Vector3(.5f,.5f,0), new Vector3(.5f,-.5f,0) };
                runeMesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
                runeMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                runeMesh.triangles = new[] { 0,1,2,0,2,3 };
                runeMesh.RecalculateBounds();
            }
            Camera.onPreCull += BeforeCamera;
            Camera.onPostRender += AfterCamera;
            Current = this;
        }
        private AudioSource Source(string name, bool loop, string id)
        {
            var obj = new GameObject(name); obj.transform.SetParent(root, false);
            var source = obj.AddComponent<AudioSource>(); source.playOnAwake = false;
            source.loop = loop; source.spatialBlend = 0f; source.volume = 0f;
            source.bypassReverbZones = true; source.clip = audio.Resolve(id);
            return source;
        }
        private static float[] DroneSamples()
        {
            const int rate = 24000; var samples = new float[rate * 4];
            for (int i = 0; i < samples.Length; i++)
            {
                double t = i / (double)rate;
                samples[i] = (float)((.45 + .15 * Math.Cos(2*Math.PI*.5*t)) *
                    (.45*Math.Sin(2*Math.PI*55*t) + .24*Math.Sin(2*Math.PI*82.5*t)
                    + .15*Math.Sin(2*Math.PI*110*t) + .08*Math.Sin(2*Math.PI*165*t)));
            }
            return samples;
        }
        private static float[] AccentSamples()
        {
            const int rate = 24000; var samples = new float[rate * 3];
            for (int i = 0; i < samples.Length; i++)
            {
                double t = i / (double)rate;
                double env = Math.Min(1,t/.025)*Math.Exp(-1.7*t)*Math.Min(1,(3-t)/.15);
                samples[i] = (float)(env*(.40*Math.Sin(2*Math.PI*(90*t-5*t*t))
                    + .22*Math.Sin(2*Math.PI*165*t)+.18*Math.Sin(2*Math.PI*330*t)
                    + .12*Math.Sin(2*Math.PI*495*t)*Math.Exp(-2*t)));
            }
            return samples;
        }
        private static Texture2D MakeRune()
        {
            const int n = 64;
            var texture = new Texture2D(n,n,TextureFormat.RGBA32,false) { name="Private Berkano", wrapMode=TextureWrapMode.Clamp };
            var pixels = new Color[n*n];
            var a = new Vector2(.32f,.12f); var b = new Vector2(.32f,.88f);
            var c = new Vector2(.75f,.69f); var d = new Vector2(.32f,.5f); var e = new Vector2(.75f,.31f);
            for (int y=0;y<n;y++) for(int x=0;x<n;x++)
            {
                var p = new Vector2((x+.5f)/n,(y+.5f)/n);
                float distance = Mathf.Min(Segment(p,a,b), Segment(p,b,c), Segment(p,c,d), Segment(p,d,e), Segment(p,e,a));
                float core = 1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.018f,.035f,distance));
                float haze = .24f*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.03f,.12f,distance)));
                pixels[y*n+x] = new Color(1f,1f,1f,Mathf.Clamp01(core+haze));
            }
            texture.SetPixels(pixels); texture.Apply(false,true); return texture;
        }
        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab=b-a; return (p-a-ab*Mathf.Clamp01(Vector2.Dot(p-a,ab)/ab.sqrMagnitude)).magnitude;
        }
        private void StartAtmosphere(Player owner, Vector3 circle)
        {
            player=owner; center=circle;
            mist=particles.Create(root,"Odin ground mist");
            if(mist) { var main=mist.main; main.maxParticles=384; }
            if(drone && drone.clip) { Route(drone); drone.volume=0; drone.Play(); }
        }
        internal bool Approaching => approaching;
        internal void Approach(Player owner, Vector3 circle, float distance)
        {
            if(present || running) return;
            float target=OdinCircleSelection.ApproachStrength(distance);
            if(!approaching && target<=0f) return;
            if(!approaching || player!=owner)
            {
                Cancel();
                StartAtmosphere(owner,new Vector3(circle.x,owner.transform.position.y,circle.z));
                approaching=true;
                log.LogInfo("[OdinRitual] Circle approach atmosphere started.");
            }
            center=new Vector3(circle.x,owner.transform.position.y,circle.z);
            approachTarget=target;
        }
        internal void Arrive(Player owner, GameObject actor, Vector3 circle, IEnumerable<Collider> pillars)
        {
            // Carry the mist, audio and color envelope into the scene without a reset.
            if(!approaching || player!=owner) { Cancel(); StartAtmosphere(owner,circle); }
            approaching=false; approachTarget=1f;
            player=owner; odin=actor; center=circle; present=true;
            energy=particles.Create(root,"Odin energy");
            if(energy) { var main=energy.main; main.maxParticles=768; }
            smoke=particles.Create(root,"Odin departure");
            if(smoke) { var main=smoke.main; main.maxParticles=256; }
            foreach(var pillar in pillars)
            {
                if(!pillar || stones.Count>=12) continue;
                var bounds=pillar.bounds;
                var inward=center-bounds.center; inward.y=0;
                if(inward.sqrMagnitude<.01f) continue;
                inward.Normalize();
                // Raycast the actual collider from the circle-facing side.
                var target=bounds.center; target.y=bounds.min.y+Mathf.Min(bounds.size.y*.55f,2.1f);
                var ray=new Ray(target+inward*(bounds.extents.magnitude+2f),-inward);
                if(!pillar.Raycast(ray,out var hit,bounds.extents.magnitude*3f+4f)) continue;
                var pos=hit.point+hit.normal*.14f;
                stones.Add(pos);
                if(!runeMaterial || !runeMesh) continue;
                var go=new GameObject("Private standing stone rune"); go.transform.SetParent(root,false);
                go.transform.SetPositionAndRotation(pos,Quaternion.LookRotation(-hit.normal,Vector3.up));
                go.transform.localScale=Vector3.one*Mathf.Clamp(bounds.size.y*.31f,.8f,1.35f);
                go.AddComponent<MeshFilter>().sharedMesh=runeMesh;
                var renderer=go.AddComponent<MeshRenderer>(); renderer.sharedMaterial=runeMaterial;
                renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
                runeRenderers.Add(renderer); runes.Add(go);
            }
            log.LogInfo("[OdinRitual] Prepared circle: " + stones.Count + " stone anchors, " + runes.Count + " rune decals.");
        }
        internal bool Begin(Func<bool> grant, Action removeActor, Action completed)
        {
            if(!present || running || !Valid()) return false;
            commit=grant; depart=removeActor; finish=completed; running=true;
            elapsed=0; granted=departed=damaged=false; startPosition=player.transform.position;
            log.LogInfo("[OdinRitual] Started seven-second ceremony.");
            player.GetComponent<Abilities.AbilityController>()?.ReleaseForTrance();
            return true;
        }
        private bool Valid() => player && PlayerAuthority.IsLocalOwner(player) && PlayerAuthority.IsWorldReady
            && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene();
        internal bool Running => running;
        internal bool Present => present;
        internal static void RecordDamage(Character character, float before)
        {
            var ritual = Current;
            if (ritual != null && ritual.running && character == ritual.player && character.GetHealth() < before - .01f)
                ritual.damaged = true;
        }
        internal float Flash => running && granted ? Mathf.Clamp01(1f-(elapsed-GrantAt)/.38f)*.24f : 0f;
        internal static float MarkGlow(Player p) => Current != null && Current.running && Current.granted && p==Current.player
            ? 1f+2f*Mathf.Clamp01(1f-(Current.elapsed-GrantAt)/1.6f) : 1f;
        internal void Tick()
        {
            if(!present && !approaching && previewUntil<=0) return;
            if(!Valid()) { Cancel(); return; }
            if(!present && !approaching)
            {
                if(Time.unscaledTime>=previewUntil) { previewUntil=0; player=null; }
                return;
            }
            float dt=Mathf.Min(Time.deltaTime,.1f);
            ambientStrength=Mathf.MoveTowards(ambientStrength,present?1f:approachTarget,dt/1.5f);
            if(approaching && approachTarget<=0f && ambientStrength<=0f) { Cancel(); return; }
            if(running)
            {
                // No invulnerability or forced teleport. Damage/displacement
                // cancels before the grant, or finishes safely after it.
                // Food decay can reduce current/max health without damage. Only
                // a native hit (or displacement) can interrupt this sequence.
                if(damaged || Vector3.Distance(startPosition,player.transform.position)>2f)
                { Interrupt(damaged ? "damage" : "displacement"); return; }
                elapsed+=dt;
                if(!granted && elapsed>=GrantAt)
                {
                    if(commit==null || !commit()) { Interrupt("grant rejected"); return; }
                    granted=true;
                    log.LogInfo("[OdinRitual] Awakening committed.");
                    if(accent && accent.clip) { Route(accent); accent.volume=.55f; accent.Play(); }
                    Burst();
                }
                if(granted && !departed && elapsed>=5f)
                { departed=true; depart?.Invoke(); log.LogInfo("[OdinRitual] Odin departed."); }
                if(elapsed>=Duration)
                {
                    Finish();
                    return;
                }
            }
            float proximity=1f-Mathf.Clamp01(OdinCircleSelection.Distance(player.transform.position,center)/36f);
            float strength=ambientStrength*PresentationFade;
            if(drone) { Route(drone); drone.volume=.35f*strength*(.45f+.55f*proximity)*(running?1.35f:1f); }
            foreach(var renderer in runeRenderers)
            {
                if(!renderer) continue;
                runeProperties.SetColor("_Color",new Color(.60f,.84f,1f,strength*(running?Mathf.Lerp(.82f,1f,Mathf.Clamp01(elapsed/GrantAt)):.76f)));
                renderer.SetPropertyBlock(runeProperties);
            }
            if(Time.time<nextEmit) return;
            nextEmit=Time.time+.075f;
            if(strength<=.005f) return;
            var blue=new Color(.58f,.81f,1f,.75f*strength);
            // Overlapping soft, low clouds, also on the near side of the circle
            // before arrival. Keep the emission budget bounded.
            for(int i=0;i<6;i++)
            {
                float angle=particles.RandomFloat(0,Mathf.PI*2), radius=particles.RandomFloat(2,14);
                var offset=new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius);
                var origin=approaching && i%2==0?player.transform.position:center;
                var spot=origin+offset;
                if(Physics.Raycast(spot+Vector3.up*5,Vector3.down,out var hit,12,LayerMask.GetMask("terrain"),QueryTriggerInteraction.Ignore))
                    SorceryParticles.Emit(mist,hit.point+Vector3.up*.22f,offset.normalized*.22f+Vector3.up*.035f,
                        new Color(.49f,.59f,.69f,.20f*strength),4.3f,particles.RandomFloat(4.5f,7f));
            }
            if(odin && !departed)
                for(int i=0;i<5;i++)
                {
                    var offset=particles.RandomDirection(); offset.y=0;
                    SorceryParticles.Emit(energy,center+offset*particles.RandomFloat(.4f,1.2f)+Vector3.up*particles.RandomFloat(.1f,1.8f),
                        Vector3.up*.60f+Vector3.Cross(Vector3.up,offset)*.5f,blue,1.2f,.17f);
                }
            if(running && !granted && elapsed>=.8f)
            {
                var target=Chest();
                foreach(var stone in stones)
                    for(int i=0;i<4;i++) Flow(stone,target,blue);
                for(int i=0;i<8;i++) Flow(center+Vector3.up*1.35f,target,blue);
            }
            if(running && granted && elapsed<5.3f)
            {
                for(int i=0;i<5;i++)
                {
                    var direction=particles.RandomDirection();
                    SorceryParticles.Emit(smoke,center+Vector3.up*particles.RandomFloat(.2f,1.8f)+direction*.3f,
                        direction*particles.RandomFloat(.4f,1.5f)+Vector3.up*.65f,new Color(.12f,.15f,.20f,.75f),1.2f,
                        particles.RandomFloat(.5f,1.15f));
                }
            }
        }
        private Vector3 Chest()
        {
            var mark=player.GetComponent<SorcerersMarkVisualController>()?.EffectAnchor;
            return mark?mark.position:player.transform.position+Vector3.up*1.25f+player.transform.forward*.2f;
        }
        private void Flow(Vector3 from,Vector3 to,Color color)
        {
            float t=particles.RandomFloat();
            var pos=Vector3.Lerp(from,to,t)+Vector3.up*Mathf.Sin(t*Mathf.PI)*.7f;
            var velocity=(to-pos)/.65f;
            SorceryParticles.Emit(energy,pos,velocity,new Color(color.r,color.g,color.b,color.a),.65f,.25f);
        }
        private void Burst()
        {
            var target=Chest();
            for(int i=0;i<96;i++)
            {
                var direction=particles.RandomDirection();
                SorceryParticles.Emit(energy,target,direction*particles.RandomFloat(2f,6f),new Color(.78f,.92f,1f,.9f),1.0f,.24f);
            }
            // Readable expanding wave instead of hiding the scene behind a white overlay.
            for(int i=0;i<96;i++)
            {
                float angle=i*Mathf.PI*2f/96f;
                var direction=new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle));
                SorceryParticles.Emit(energy,player.transform.position+Vector3.up*.55f+direction*.6f,
                    direction*8f,new Color(.65f,.86f,1f,.9f),1.15f,.38f);
            }
        }
        private static void Route(AudioSource source)
        { if(AudioMan.instance) source.outputAudioMixerGroup=AudioMan.instance.m_guiMixer; }
        private void BeforeCamera(Camera camera)
        {
            if(camera!=Utils.GetMainCamera()) return;
            // Fog is a rendering-only override for the local main camera, not an
            // EnvMan weather change. Restore it after this camera and on cleanup.
            float strength=AtmosphereStrength;
            if(strength>.005f && !fogApplied)
            {
                fogCamera=camera; fogApplied=true;
                originalFog=RenderSettings.fog; originalFogMode=RenderSettings.fogMode;
                originalFogColor=RenderSettings.fogColor; originalFogDensity=RenderSettings.fogDensity;
                originalFogStart=RenderSettings.fogStartDistance; originalFogEnd=RenderSettings.fogEndDistance;
                float luma=Mathf.Max(.035f,originalFogColor.grayscale);
                RenderSettings.fogColor=Color.Lerp(originalFogColor,new Color(luma*.76f,luma*.9f,luma,originalFogColor.a),strength*.65f);
                if(originalFog && originalFogMode==FogMode.Linear)
                {
                    RenderSettings.fogStartDistance=Mathf.Lerp(originalFogStart,Mathf.Min(originalFogStart,2f),strength);
                    RenderSettings.fogEndDistance=Mathf.Lerp(originalFogEnd,Mathf.Min(originalFogEnd,38f),strength);
                }
                else
                {
                    if(!originalFog) RenderSettings.fogMode=FogMode.Exponential;
                    RenderSettings.fogDensity=(originalFog?originalFogDensity:0f)+.035f*strength;
                }
                RenderSettings.fog=true;
            }
            if(!running || modifiedCamera) return;
            modifiedCamera=camera; originalFov=camera.fieldOfView;
            float weight=Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/1.8f))*Mathf.SmoothStep(0,1,Mathf.Clamp01((Duration-elapsed)/1.6f));
            appliedFov=Mathf.Max(25f,originalFov-9f*weight); camera.fieldOfView=appliedFov;
        }
        private void AfterCamera(Camera camera)
        {
            if(camera==modifiedCamera) RestoreCamera();
            if(camera==fogCamera) RestoreFog();
        }
        private void RestoreFog()
        {
            if(!fogApplied) return;
            RenderSettings.fog=originalFog; RenderSettings.fogMode=originalFogMode;
            RenderSettings.fogColor=originalFogColor; RenderSettings.fogDensity=originalFogDensity;
            RenderSettings.fogStartDistance=originalFogStart; RenderSettings.fogEndDistance=originalFogEnd;
            fogApplied=false; fogCamera=null;
        }
        private void RestoreCamera()
        {
            if(modifiedCamera && Mathf.Abs(modifiedCamera.fieldOfView-appliedFov)<.01f) modifiedCamera.fieldOfView=originalFov;
            modifiedCamera=null;
        }
        private void Interrupt(string reason)
        {
            log.LogInfo("[OdinRitual] Interrupted at " + elapsed.ToString("F2") + "s: " + reason + "; granted=" + granted);
            if(granted) { Finish(); return; }
            // Return to the same circle with its ambient presentation intact.
            // A second interaction must replay the ceremony, not grant instantly.
            RestoreCamera(); running=false; granted=departed=damaged=false;
            elapsed=0; commit=null; depart=null; finish=null;
            if(accent) accent.Stop();
            if(energy) energy.Clear();
        }
        private void Finish()
        {
            log.LogInfo("[OdinRitual] Ceremony finished; starting free sight preview.");
            var callback=finish; bool success=granted; var owner=player;
            if(success && !departed) depart?.Invoke();
            ClearPresentation();
            if(success && owner && ValidOwner(owner))
            { player=owner; previewUntil=Time.unscaledTime+PreviewDuration; callback?.Invoke(); }
            else player=null;
        }
        private static bool ValidOwner(Player p) => PlayerAuthority.IsLocalOwner(p) && PlayerAuthority.IsWorldReady && !p.IsDead();
        internal void Cancel()
        { ClearPresentation(); previewUntil=0; player=null; }
        private void ClearPresentation()
        {
            RestoreCamera(); RestoreFog(); approaching=present=running=granted=departed=false;
            ambientStrength=approachTarget=0f; commit=null; depart=null; finish=null;
            if(drone) drone.Stop(); if(accent) accent.Stop();
            particles.Release(mist); particles.Release(energy); particles.Release(smoke); mist=energy=smoke=null;
            foreach(var rune in runes) if(rune) { rune.SetActive(false); UnityEngine.Object.Destroy(rune); }
            runes.Clear(); runeRenderers.Clear(); stones.Clear(); odin=null; nextEmit=0;
        }
        public void Dispose()
        {
            if(disposed) return; disposed=true; Cancel();
            Camera.onPreCull-=BeforeCamera; Camera.onPostRender-=AfterCamera;
            if(runeMesh) UnityEngine.Object.Destroy(runeMesh);
            if(runeMaterial) UnityEngine.Object.Destroy(runeMaterial);
            if(runeTexture) UnityEngine.Object.Destroy(runeTexture);
            particles.Dispose(); audio.Dispose();
            if(root) UnityEngine.Object.Destroy(root.gameObject);
            if(Current==this) Current=null;
        }
    }

    // Native damage processing, rather than a comparison across unrelated frames.
    // Optional reflection guard for versions with different damage signatures.
    [HarmonyPatch]
    internal static class OdinRitualDamage
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(Character), "RPC_Damage", new[] { typeof(long), typeof(HitData) });
        private static bool Prepare() => TargetMethod() != null;
        private static void Prefix(Character __instance, out float __state) =>
            __state = OdinRitual.BlocksInput && __instance == Player.m_localPlayer ? __instance.GetHealth() : -1f;
        private static void Postfix(Character __instance, float __state)
        { if (__state >= 0f) OdinRitual.RecordDamage(__instance, __state); }
    }

    // Optional native gameplay gate. Missing private method must not prevent
    // plugin startup; sorcery and interaction input have their own explicit gate.
    [HarmonyPatch]
    internal static class OdinRitualInput
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(Player),"TakeInput",Type.EmptyTypes);
        private static bool Prepare() => TargetMethod() is MethodInfo m && m.ReturnType==typeof(bool);
        private static bool Prefix(Player __instance,ref bool __result)
        {
            if(!OdinRitual.BlocksInput || __instance!=Player.m_localPlayer) return true;
            __result=false; return false;
        }
    }
}
