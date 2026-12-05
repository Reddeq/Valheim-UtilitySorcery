using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        internal const float DepartureAt = 5f, AtmosphereReturnDuration = 6.5f, PreviewVisualReturnDuration = 3f;
        internal static OdinRitual Current { get; private set; }
        internal static bool BlocksInput => Current != null && Current.running && Current.player == Player.m_localPlayer;
        internal static bool Atmosphere => AtmosphereStrength > .001f;
        internal static float AtmosphereStrength => Current != null && Current.player && Current.player == Player.m_localPlayer
            ? Current.ambientStrength * Current.AtmosphereEnvelope : 0f;
        // Camera and runes ease out during the final part of the sound;
        // only Odin and his shadows disappear on the hard cut.
        private float PresentationRemaining => departed ? EffectiveDuration-elapsed
            : Mathf.Max(1.6f,Duration-elapsed);
        private float PresentationFade => running ? Mathf.Clamp01(PresentationRemaining/1.6f) : 1f;
        private float AtmosphereEnvelope => recovering ? AtmosphereReturnWeight(recoveryAge)
            : running && departed ? AtmosphereReturnWeight(elapsed-actualDepartureAt) : 1f;
        private float EffectiveDuration => departed?Mathf.Max(Duration,actualDepartureAt+.12f):Duration;
        internal const float DepartureSoundAt=4.65f;
        // Cue within the prepared AudioPapkin WAV (not the reverb tail).
        // The onset of the main low-frequency impact is near 0.34–0.35 s.
        internal const float DepartureImpactOffset=.345f;
        internal static float DepartureImpactTime(float clipLength,float pitch)
            => Mathf.Min(DepartureImpactOffset,Mathf.Max(.05f,clipLength))/Mathf.Max(.01f,Mathf.Abs(pitch));
        internal static float DepartureProgress(float played,float impactTime)
            => Mathf.Clamp01(played/Mathf.Max(.05f,impactTime));
        internal static float AtmosphereReturnWeight(float age)
        {
            float t=Mathf.Clamp01(age/AtmosphereReturnDuration);
            return 1f-t*t*(3f-2f*t);
        }
        // Interpolate optical density rather than linear visibility distance:
        // a huge native far plane must not remove most of the fog at once.
        internal static float FogDistance(float baseline,float dense,float weight)
        {
            if(baseline<=dense || weight<=0f) return baseline;
            if(weight>=1f) return dense;
            return 1f/Mathf.Lerp(1f/(baseline+1f),1f/(dense+1f),weight)-1f;
        }
        internal static bool Preview(Player p) => Current != null && p && p == Current.player && Current.previewUntil > Time.unscaledTime;
        internal static float PreviewVisualWeight(float remaining)
        {
            float t=Mathf.Clamp01(remaining/PreviewVisualReturnDuration);
            return t*t*(3f-2f*t);
        }
        internal static float PreviewVisualStrength(Player p) => Preview(p)
            ? PreviewVisualWeight(Current.previewUntil-Time.unscaledTime) : 0f;
        private readonly Transform root;
        private readonly ManualLogSource log;
        private readonly SorceryParticles particles;
        private readonly SorceryAudioRegistry audio;
        private readonly List<Vector3> stones = new List<Vector3>();
        private sealed class StoneRune
        {
            internal GameObject Root;
            internal MeshRenderer Renderer;
            internal Vector3 Position, Normal;
            internal float Delay;
        }
        private readonly List<StoneRune> runes = new List<StoneRune>();
        private readonly Dictionary<string,Mesh> runeMeshes = new Dictionary<string,Mesh>();
        private readonly MaterialPropertyBlock runeProperties = new MaterialPropertyBlock();
        private float revealAge;
        internal static string RuneResource(int index) => index == 0 ? SorceryAssets.Textures.ClairvoyanceRune
            : index == 1 ? SorceryAssets.Textures.ShiftRune
            : index == 2 ? SorceryAssets.Textures.TelekinesisRune : SorceryAssets.Textures.SorcerersMarkRune;
        internal static float RuneReveal(float age, int index)
        {
            float t = Mathf.Clamp01((age - .1f - index*.14f)/1.35f);
            return t*t*(3f-2f*t);
        }
        internal static float ShakeStrength(float time)
        {
            if(time<.8f || time>=GrantAt+.22f) return 0f;
            float build=Mathf.Clamp01((time-.8f)/(GrantAt-.8f));
            float release=1f-Mathf.Clamp01((time-GrantAt)/.22f);
            return build*build*release;
        }
        private readonly Material runeMaterial;
        private readonly AudioSource drone, accent, riser, departureSound;
        private bool riserPlayed, departureSoundPlayed;
        private float cueDuck=1f;
        private float departureImpactTime, departureElapsed, actualDepartureAt, departureStartedAt;
        private double departureDspStart;
        private ParticleSystem mist, energy, smoke;
        private OdinAwakeningShockwave shockwave;
        private Player player;
        private GameObject odin;
        private OdinSpectralPresence presence;
        private ParticleSystem spectralAsh;
        private Vector3 center, startPosition;
        private float elapsed, nextEmit, previewUntil, ambientStrength, approachTarget;
        private bool damaged;
        private bool approaching, present, running, granted, departed, disposed;
        private bool recovering;
        private float recoveryAge;
        private Func<bool> commit;
        private Action depart, finish;
        private Camera modifiedCamera;
        private float originalFov, appliedFov;
        private Vector3 originalCameraPosition, appliedCameraPosition;
        private bool cameraShifted;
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
            audio.RegisterGenerated("odin_drone_fallback", DroneSamples(), 24000);
            audio.RegisterGenerated("odin_grant_fallback", AccentSamples(), 24000);
            RegisterOptional("odin_choir");
            RegisterOptional("odin_riser");
            RegisterOptional("odin_impact");
            RegisterOptional("odin_departure");
            drone = Source("Odin ritual drone", true, audio.Resolve("odin_choir") ? "odin_choir" : "odin_drone_fallback");
            accent = Source("Odin ritual accent", false, audio.Resolve("odin_impact") ? "odin_impact" : "odin_grant_fallback");
            riser = Source("Odin ritual riser", false, "odin_riser");
            departureSound = Source("Odin ritual departure", false, "odin_departure");
            // Draw the rune itself as world-space geometry, not a textured UI quad
            // that can be buried in the irregular rock or culled.
            var shader = Shader.Find("Sprites/Default");
            var native = Canvas.GetDefaultCanvasMaterial();
            if (shader && shader.isSupported)
                runeMaterial = new Material(shader) { name = "Odin rune lines", renderQueue = 3001 };
            else if (native && native.shader && native.shader.isSupported)
                runeMaterial = new Material(native) { name = "Odin rune lines fallback", renderQueue = 3001 };
            if (runeMaterial)
            {
                runeMaterial.mainTexture = Texture2D.whiteTexture;
                runeMaterial.color = Color.white;
                runeMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
                runeMaterial.DisableKeyword("UNITY_UI_CLIP_RECT");
                runeMaterial.DisableKeyword("UNITY_UI_ALPHACLIP");
            }
            Camera.onPreCull += BeforeCamera;
            Camera.onPostRender += AfterCamera;
            Current = this;
        }
        private void RegisterOptional(string id) => RegisterCue(audio,id);
        internal static void RegisterCue(SorceryAudioRegistry audio,string id)
        {
            string resource="ReddeqsUtilitySorcery.Assets."+id+".wav";
            string embedded=Assembly.GetExecutingAssembly().GetManifestResourceInfo(resource)!=null ? resource : null;
            if(id=="odin_riser") audio.Register(id,embedded,pcm=>BoostCue(pcm.Samples,1.35f));
            else if(id=="odin_impact") audio.Register(id,embedded,pcm=>BoostCue(pcm.Samples,1.25f));
            else audio.Register(id,embedded);
        }
        // Mild soft knee preserves the quiet part of the rise and its timing.
        // Bound peaks below full scale instead of clipping the source samples.
        internal static float[] BoostCue(float[] samples,float gain)
        {
            const float knee=.72f, ceiling=.96f;
            var result=new float[samples.Length];
            for(int i=0;i<samples.Length;i++)
            {
                float value=samples[i]*gain, magnitude=Math.Abs(value);
                if(magnitude>knee)
                {
                    float excess=magnitude-knee;
                    magnitude=knee+(ceiling-knee)*excess/(ceiling-knee+excess);
                }
                result[i]=value<0f?-magnitude:magnitude;
            }
            return result;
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
        internal static float[] AccentSamples()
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
        // Use the exact embedded ability rune artwork, converted once into opaque
        // geometry. This keeps the successful world-space material and avoids the
        // old invisible textured decal path. Horizontal runs bound mesh complexity.
        private Mesh RuneMesh(string resource)
        {
            if(runeMeshes.TryGetValue(resource,out var cached)) return cached;
            Texture2D texture=null;
            Mesh result=null;
            try
            {
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                {
                    if(stream==null) throw new InvalidOperationException("Missing rune "+resource);
                    using(var buffer=new MemoryStream())
                    {
                        stream.CopyTo(buffer);
                        texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
                        if(!ImageConversion.LoadImage(texture,buffer.ToArray(),false))
                            throw new InvalidOperationException("Invalid rune "+resource);
                    }
                }
                const int n=96;
                var vertices=new List<Vector3>(); var colors=new List<Color>();
                var uv=new List<Vector2>(); var indices=new List<int>();
                // The published rune PNGs carry their glyph in the alpha channel.
                // Keep the solid core, not the low-alpha decorative halo.
                for(int y=0;y<n;y++)
                {
                    int x=0;
                    while(x<n)
                    {
                        if(texture.GetPixelBilinear((x+.5f)/n,(y+.5f)/n).a<.45f) { x++; continue; }
                        int start=x++;
                        while(x<n && texture.GetPixelBilinear((x+.5f)/n,(y+.5f)/n).a>=.45f) x++;
                        float left=start/(float)n-.5f,right=x/(float)n-.5f;
                        float bottom=y/(float)n-.5f,top=(y+1f)/n-.5f;
                        int k=vertices.Count;
                        vertices.Add(new Vector3(left,bottom,0)); vertices.Add(new Vector3(right,bottom,0));
                        vertices.Add(new Vector3(right,top,0)); vertices.Add(new Vector3(left,top,0));
                        for(int i=0;i<4;i++) { colors.Add(Color.white); uv.Add(new Vector2(.5f,.5f)); }
                        indices.AddRange(new[]{k,k+2,k+1,k,k+3,k+2,k,k+1,k+2,k,k+2,k+3});
                    }
                }
                if(vertices.Count==0 || vertices.Count>60000) throw new InvalidOperationException("Unexpected rune mask");
                result=new Mesh { name="Private ritual glyph "+resource };
                result.SetVertices(vertices); result.SetColors(colors); result.SetUVs(0,uv);
                result.SetTriangles(indices,0); result.RecalculateBounds();
            }
            catch(Exception error)
            {
                if(result) UnityEngine.Object.Destroy(result);
                result=null; log.LogWarning("[OdinRitual] Rune geometry unavailable: "+error.Message);
            }
            finally { if(texture) UnityEngine.Object.Destroy(texture); }
            runeMeshes.Add(resource,result);
            return result;
        }
        private void DrawRune(Vector3 position,Vector3 normal,float size,int index)
        {
            if(!runeMaterial) return;
            var mesh=RuneMesh(RuneResource(index));
            if(!mesh) mesh=RuneMesh(SorceryAssets.Textures.SorcerersMarkRune);
            if(!mesh) return;
            var go=new GameObject("Private standing stone rune "+index);
            go.SetActive(false); go.transform.SetParent(root,false);
            go.transform.SetPositionAndRotation(position-normal*.26f,Quaternion.LookRotation(-normal,Vector3.up));
            go.transform.localScale=Vector3.one*size;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>(); renderer.sharedMaterial=runeMaterial;
            renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
            runeProperties.SetColor("_Color",new Color(.72f,.91f,1f,0f));
            renderer.SetPropertyBlock(runeProperties);
            runes.Add(new StoneRune { Root=go,Renderer=renderer,Position=position,Normal=normal,Delay=index });
            go.SetActive(true);
        }
        private bool TryRuneFace(Collider pillar,Vector3 direction,out Vector3 position,out Vector3 normal)
        {
            var bounds=pillar.bounds;
            foreach(float height in new[]{.55f,.42f,.68f})
            {
                var target=bounds.center; target.y=bounds.min.y+bounds.size.y*height;
                var ray=new Ray(target+direction*(bounds.extents.magnitude+2f),-direction);
                if(!pillar.Raycast(ray,out var hit,bounds.extents.magnitude*3f+4f)) continue;
                normal=direction;
                position=hit.point+direction*.29f;
                return true;
            }
            position=normal=default; return false;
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
            presence=actor?actor.GetComponent<OdinSpectralPresence>():null;
            spectralAsh=particles.Create(root,"Odin spectral ash");
            if(spectralAsh) { var main=spectralAsh.main; main.maxParticles=160; }
            energy=particles.Create(root,"Odin energy");
            if(energy) { var main=energy.main; main.maxParticles=768; }
            smoke=particles.Create(root,"Odin departure");
            if(smoke) { var main=smoke.main; main.maxParticles=256; }
            revealAge=0f;
            int pillarCount=0;
            // Assign one glyph per stone, in a stable clockwise order. Both faces
            // of each stone share the same glyph and reveal time.
            foreach(var pillar in pillars.Where(p=>p).OrderBy(p=>Mathf.Atan2(p.bounds.center.z-center.z,p.bounds.center.x-center.x)))
            {
                if(!pillar || pillarCount>=12) continue;
                var bounds=pillar.bounds;
                var inward=center-bounds.center; inward.y=0;
                if(inward.sqrMagnitude<.01f) continue;
                inward.Normalize();
                float size=Mathf.Clamp(bounds.size.y*.32f,1.0f,1.6f);
                bool inner=TryRuneFace(pillar,inward,out var pos,out var normal);
                bool outer=TryRuneFace(pillar,-inward,out var outside,out var outerNormal);
                if(!inner && !outer) continue;
                if(inner) { stones.Add(pos); DrawRune(pos,normal,size,pillarCount); }
                else stones.Add(outside);
                if(outer) DrawRune(outside,outerNormal,size,pillarCount);
                pillarCount++;
            }
            log.LogInfo("[OdinRitual] Prepared circle: " + stones.Count + " stone anchors, " + runes.Count + " rune decals.");
        }
        internal bool Begin(Func<bool> grant, Action removeActor, Action completed)
        {
            if(!present || running || !Valid()) return false;
            commit=grant; depart=removeActor; finish=completed; running=true;
            elapsed=0; granted=departed=damaged=false; riserPlayed=departureSoundPlayed=false; cueDuck=1f;
            departureImpactTime=departureElapsed=actualDepartureAt=departureStartedAt=0f; departureDspStart=0;
            startPosition=player.transform.position;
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
        internal float Flash => running && granted ? Mathf.Clamp01(1f-(elapsed-GrantAt)/.17f)*.13f : 0f;
        internal static float ImpactKick(float time)
        {
            float t=time-GrantAt;
            if(t<0f || t>=.32f) return 0f;
            return Mathf.Sin(Mathf.PI*Mathf.Clamp01(t/.055f)*.5f)*Mathf.Pow(1f-t/.32f,2f);
        }
        internal static float MarkGlow(Player p) => Current != null && Current.running && Current.granted && p==Current.player
            ? 1f+2f*Mathf.Clamp01(1f-(Current.elapsed-GrantAt)/1.6f) : 1f;
        internal void Tick()
        {
            if(!present && !approaching && !recovering && previewUntil<=0) return;
            if(!Valid()) { Cancel(); return; }
            if(!present && !approaching)
            {
                if(recovering)
                {
                    recoveryAge=Mathf.Min(AtmosphereReturnDuration,recoveryAge+Time.unscaledDeltaTime);
                    UpdateDrone(ambientStrength*AtmosphereEnvelope);
                    if(recoveryAge>=AtmosphereReturnDuration)
                    {
                        recovering=false; ambientStrength=0f;
                        if(drone) drone.Stop();
                        particles.Release(mist); mist=null;
                    }
                }
                if(Time.unscaledTime>=previewUntil)
                {
                    previewUntil=0;
                    if(!recovering) player=null;
                }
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
                if(!riserPlayed && elapsed>=1.15f)
                { riserPlayed=true; PlayOneShot(riser,1f); }
                if(!granted && elapsed>=GrantAt)
                {
                    if(commit==null || !commit()) { Interrupt("grant rejected"); return; }
                    granted=true;
                    log.LogInfo("[OdinRitual] Awakening committed.");
                    PlayOneShot(accent,1f);
                    Burst();
                }
                if(granted && !departureSoundPlayed && elapsed>=DepartureSoundAt)
                {
                    departureSoundPlayed=true;
                    departureStartedAt=elapsed;
                    bool hasSound=departureSound && departureSound.clip;
                    departureImpactTime=hasSound
                        ? DepartureImpactTime(departureSound.clip.length,departureSound.pitch)
                        : DepartureImpactOffset;
                    departureDspStart=AudioSettings.dspTime;
                    if(hasSound)
                    {
                        Route(departureSound); departureSound.volume=LocalPresentationSettings.Volume(.65f);
                        // Schedule against the same DSP clock used by the visuals.
                        departureDspStart+=.06;
                        departureSound.PlayScheduled(departureDspStart);
                    }
                }
                if(departureSoundPlayed && !departed)
                {
                    // Track the impact cue, not the clip end. Let the sound tail
                    // continue after the local actor and all its shadows are gone.
                    bool hasSound=departureSound && departureSound.clip;
                    float played=hasSound
                        ? (float)(AudioSettings.dspTime-departureDspStart)
                        : elapsed-departureStartedAt;
                    departureElapsed=Mathf.Max(0f,played);
                    if(played>=0f)
                    {
                        float progress=DepartureProgress(departureElapsed,departureImpactTime);
                        if(presence) presence.SetRitualPhase(true,elapsed,progress);
                    }
                    if(played>=departureImpactTime)
                    {
                        actualDepartureAt=elapsed;
                        departed=true; depart?.Invoke();
                        log.LogInfo("[OdinRitual] Odin departed on sound impact at "+departureElapsed.ToString("F3")+"s; tail left playing.");
                    }
                }
                if(departed && elapsed>=EffectiveDuration)
                {
                    Finish();
                    return;
                }
            }
            if(presence && !departed && !departureSoundPlayed) presence.SetRitualPhase(running,elapsed);
            shockwave?.Tick(dt,mist);
            float strength=ambientStrength*PresentationFade;
            float atmosphere=ambientStrength*AtmosphereEnvelope;
            UpdateDrone(atmosphere);
            if(present) revealAge+=dt;
            foreach(var rune in runes)
            {
                if(!rune.Root || !rune.Renderer) continue;
                float reveal=RuneReveal(revealAge,(int)rune.Delay);
                rune.Root.transform.position=rune.Position-rune.Normal*(.26f*(1f-reveal));
                float pulse=.9f+.1f*Mathf.Sin(Time.time*2.8f+rune.Delay*.45f);
                float alpha=reveal*strength*pulse*(running?Mathf.Lerp(.85f,1f,Mathf.Clamp01(elapsed/GrantAt)):.85f);
                runeProperties.SetColor("_Color",new Color(.72f,.91f,1f,alpha));
                rune.Renderer.SetPropertyBlock(runeProperties);
            }
            if(Time.time<nextEmit) return;
            nextEmit=Time.time+.075f;
            if(strength<=.005f && atmosphere<=.005f) return;
            var blue=new Color(.58f,.81f,1f,.75f*strength);
            // Overlapping soft, low clouds, also on the near side of the circle
            // before arrival. Keep the emission budget bounded.
            for(int i=0;i<6 && atmosphere>.005f;i++)
            {
                float angle=particles.RandomFloat(0,Mathf.PI*2), radius=particles.RandomFloat(2,14);
                var offset=new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius);
                var origin=approaching && i%2==0?player.transform.position:center;
                var spot=origin+offset;
                // Do not immediately refill the wake cleared by the pressure front.
                float refill=shockwave?.MistRefill(spot) ?? 1f;
                if(refill>.015f && Physics.Raycast(spot+Vector3.up*5,Vector3.down,out var hit,12,LayerMask.GetMask("terrain"),QueryTriggerInteraction.Ignore))
                    SorceryParticles.Emit(mist,hit.point+Vector3.up*.22f,offset.normalized*.22f+Vector3.up*.035f,
                        new Color(.49f,.59f,.69f,.20f*atmosphere*refill),4.3f,particles.RandomFloat(4.5f,7f));
            }
            if(odin && !departed)
                for(int i=0;i<5;i++)
                {
                    var offset=particles.RandomDirection(); offset.y=0;
                    SorceryParticles.Emit(energy,center+offset*particles.RandomFloat(.4f,1.2f)+Vector3.up*particles.RandomFloat(.1f,1.8f),
                        Vector3.up*.60f+Vector3.Cross(Vector3.up,offset)*.5f,blue,1.2f,.17f);
                }
            if(presence && odin && !departed)
            {
                float instability=presence.Instability;
                int count=1+Mathf.RoundToInt(instability*4f);
                for(int i=0;i<count;i++)
                {
                    float height=particles.RandomFloat(.15f,1.9f);
                    var radial=particles.RandomDirection(); radial.y=0f;
                    var point=odin.transform.position+Vector3.up*height+radial*particles.RandomFloat(.25f,.6f);
                    bool ash=i%2==0;
                    SorceryParticles.Emit(spectralAsh,point,
                        radial*particles.RandomFloat(.12f,.55f)+Vector3.up*particles.RandomFloat(.12f,.48f),
                        ash?new Color(.14f,.19f,.24f,.52f):new Color(.61f,.84f,1f,.65f),
                        particles.RandomFloat(.65f,1.45f),particles.RandomFloat(.055f,.14f));
                }
            }
            if(running && !granted && elapsed>=.8f)
            {
                var target=Chest();
                foreach(var stone in stones)
                    for(int i=0;i<4;i++) Flow(stone,target,blue);
                for(int i=0;i<8;i++) Flow(center+Vector3.up*1.35f,target,blue);
            }
            if(running && granted && departureSoundPlayed && !departed)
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
        private void UpdateDrone(float strength)
        {
            if(!drone || !player) return;
            float proximity=1f-Mathf.Clamp01(OdinCircleSelection.Distance(player.transform.position,center)/36f);
            // The ceremonial boost also eases out instead of changing at Finish().
            float boost=running || recovering ? 1f+.35f*AtmosphereEnvelope : 1f;
            // Leave extra mix headroom for the two foreground cues; ease the
            // choir down and back up rather than changing its level abruptly.
            bool foreground=(riser && riser.isPlaying) || (accent && accent.isPlaying);
            cueDuck=Mathf.MoveTowards(cueDuck,foreground?.7f:1f,Time.unscaledDeltaTime*3f);
            Route(drone); drone.volume=LocalPresentationSettings.Volume(.35f*strength*(.45f+.55f*proximity)*boost*cueDuck);
        }
        private Vector3 Chest()
        {
            var mark=player.GetComponent<SorcerersMarkVisualController>()?.EffectAnchor;
            return mark?mark.position:player.transform.position+Vector3.up*1.25f+player.transform.forward*.2f;
        }
        private void Flow(Vector3 from,Vector3 to,Color color) =>
            EmitFlow(particles,energy,from,to,color,.65f,.25f);
        internal static void EmitFlow(SorceryParticles particles,ParticleSystem system,Vector3 from,Vector3 to,
            Color color,float lifetime,float size)
        {
            float t=particles.RandomFloat();
            var pos=Vector3.Lerp(from,to,t)+Vector3.up*Mathf.Sin(t*Mathf.PI)*.7f;
            var velocity=(to-pos)/lifetime;
            SorceryParticles.Emit(system,pos,velocity,color,lifetime,size);
        }
        private void Burst()
        {
            var target=Chest();
            // Keep a brief flash at the Mark, but no perfect luminous ring.
            for(int i=0;i<36;i++)
            {
                var direction=particles.RandomDirection();
                SorceryParticles.Emit(energy,target,direction*particles.RandomFloat(1.5f,4f),
                    new Color(.78f,.92f,1f,.65f),particles.RandomFloat(.25f,.55f),particles.RandomFloat(.075f,.15f));
            }
            shockwave?.Dispose();
            shockwave=new OdinAwakeningShockwave(particles,root,player.transform.position);
            shockwave.Start(mist);
        }
        private static void PlayOneShot(AudioSource source,float volume)
        {
            if(!source || !source.clip) return;
            Route(source); source.volume=LocalPresentationSettings.Volume(volume); source.Play();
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
                    RenderSettings.fogStartDistance=FogDistance(originalFogStart,2f,strength);
                    RenderSettings.fogEndDistance=FogDistance(originalFogEnd,38f,strength);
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
            float weight=Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/1.8f))*Mathf.SmoothStep(0,1,PresentationFade);
            appliedFov=Mathf.Max(25f,originalFov-9f*weight*(LocalPresentationSettings.Reduced ? .25f : 1f)); camera.fieldOfView=appliedFov;
            float shake=LocalPresentationSettings.Reduced ? 0f : ShakeStrength(elapsed);
            float kick=granted && !LocalPresentationSettings.Reduced ? ImpactKick(elapsed) : 0f;
            if(shake>0f || kick>0f)
            {
                var t=camera.transform;
                originalCameraPosition=t.position;
                float x=(Mathf.PerlinNoise(elapsed*18f,13.7f)-.5f)*2f;
                float y=(Mathf.PerlinNoise(27.1f,elapsed*21f)-.5f)*2f;
                appliedCameraPosition=originalCameraPosition+(t.right*x+t.up*y)*(.055f*shake+.095f*kick)
                    -t.forward*(.07f*kick);
                t.position=appliedCameraPosition; cameraShifted=true;
            }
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
            if(modifiedCamera)
            {
                if(Mathf.Abs(modifiedCamera.fieldOfView-appliedFov)<.01f) modifiedCamera.fieldOfView=originalFov;
                if(cameraShifted && (modifiedCamera.transform.position-appliedCameraPosition).sqrMagnitude<.000001f)
                    modifiedCamera.transform.position=originalCameraPosition;
            }
            cameraShifted=false; modifiedCamera=null;
        }
        private void Interrupt(string reason)
        {
            log.LogInfo("[OdinRitual] Interrupted at " + elapsed.ToString("F2") + "s: " + reason + "; granted=" + granted);
            if(granted) { Finish(); return; }
            // Return to the same circle with its ambient presentation intact.
            // A second interaction must replay the ceremony, not grant instantly.
            RestoreCamera(); running=false; granted=departed=damaged=false;
            if(presence) presence.SetRitualPhase(false,0f);
            elapsed=0; commit=null; depart=null; finish=null;
            if(accent) accent.Stop(); if(riser) riser.Stop(); if(departureSound) departureSound.Stop();
            if(energy) energy.Clear();
        }
        private void Finish()
        {
            log.LogInfo("[OdinRitual] Ceremony finished; starting free sight preview.");
            var callback=finish; bool success=granted; var owner=player;
            if(success && !departed) depart?.Invoke();
            bool preserve=success && owner && ValidOwner(owner);
            float strength=ambientStrength;
            float age=departed?Mathf.Max(0f,elapsed-actualDepartureAt):0f;
            ClearPresentation(preserve);
            if(preserve)
            {
                player=owner; ambientStrength=strength; recoveryAge=age; recovering=true;
                previewUntil=Time.unscaledTime+PreviewDuration;
                // Input is already free. Existing ground particles expire naturally.
                // Keep the same atmosphere envelope across the ceremony boundary.
                callback?.Invoke();
            }
            else player=null;
        }
        private static bool ValidOwner(Player p) => PlayerAuthority.IsLocalOwner(p) && PlayerAuthority.IsWorldReady && !p.IsDead();
        internal void Cancel()
        { ClearPresentation(); previewUntil=0; player=null; }
        private void ClearPresentation(bool preserveAtmosphere=false)
        {
            RestoreCamera(); RestoreFog(); approaching=present=running=granted=departed=recovering=false;
            ambientStrength=approachTarget=recoveryAge=0f; commit=null; depart=null; finish=null;
            if(!preserveAtmosphere)
            {
                if(drone) drone.Stop();
                particles.Release(mist); mist=null;
            }
            if(accent) accent.Stop(); if(riser) riser.Stop();
            if(!preserveAtmosphere && departureSound) departureSound.Stop();
            shockwave?.Dispose(); shockwave=null;
            particles.Release(energy); particles.Release(smoke); particles.Release(spectralAsh);
            energy=smoke=spectralAsh=null; presence=null;
            foreach(var rune in runes) if(rune.Root) { rune.Root.SetActive(false); UnityEngine.Object.Destroy(rune.Root); }
            runes.Clear(); stones.Clear(); odin=null; nextEmit=revealAge=0;
        }
        public void Dispose()
        {
            if(disposed) return; disposed=true; Cancel();
            Camera.onPreCull-=BeforeCamera; Camera.onPostRender-=AfterCamera;
            if(runeMaterial) UnityEngine.Object.Destroy(runeMaterial);
            foreach(var mesh in runeMeshes.Values) if(mesh) UnityEngine.Object.Destroy(mesh);
            runeMeshes.Clear();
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
