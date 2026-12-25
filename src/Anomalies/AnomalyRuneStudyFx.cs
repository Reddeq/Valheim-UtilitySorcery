using System;
using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Private acknowledgement of a successful knowledge receipt. No gameplay,
    // input, camera, world shader or network writes.
    internal sealed class AnomalyRuneStudyFx : IDisposable
    {
        private const float Flight = .85f, End = 1.65f;
        private const int Points = 16;
        private readonly Transform parent;
        private readonly ManualLogSource log;
        private readonly TuningValue<float> volume;
        private readonly ConfigEntry<bool> reduce;
        private readonly SorceryParticles particles;
        private readonly SorceryAudioRegistry audio;
        private readonly LineRenderer[] threads = new LineRenderer[3];
        private readonly Vector3[] curve = new Vector3[Points];
        private GameObject root;
        private AudioSource sound;
        private ParticleSystem motes;
        private Player owner;
        private ZNetScene scene;
        private Vector3 origin, initialTarget;
        private Color tint;
        private bool disposed, arrival, reduced;
        private float start, lastEmit, nextWarning;

        internal AnomalyRuneStudyFx(Transform parent, ManualLogSource log, ConfigFile config)
        {
            this.parent = parent; this.log = log;
            volume = ConfigBindings.ScaledVolume(config, .5f);
            reduce = ConfigBindings.ReduceScreenEffects(config);
            particles = new SorceryParticles(log);
            audio = new SorceryAudioRegistry(log);
            if (!ShiftVfxSystem.Headless)
                audio.RegisterGenerated("anomaly_rune_study", StudySound(), 24000);
        }

        // A short original breath of noise that tightens into a glass-like click.
        // No melody, notes, external recording or impact stolen from another cue.
        internal static float[] StudySound()
        {
            const int rate = 24000;
            var samples = new float[(int)(rate * 1.24f)];
            uint seed = 3756981;
            float smooth = 0f, slow = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                seed = unchecked(seed * 1664525u + 1013904223u);
                float white = (seed >> 8) / 8388608f - 1f;
                smooth += (white - smooth) * .43f;
                slow += (white - slow) * .035f;
                float age = i / (float)rate;
                float lift = Mathf.Clamp01(age / .09f) * Mathf.Pow(Mathf.Clamp01(age / Flight), .8f);
                float release = Mathf.Exp(-Mathf.Max(0f, age - Flight) * 11f);
                float crack = age >= Flight - .06f ? Mathf.Exp(-(age - Flight + .06f) * 37f) : 0f;
                float tail = Mathf.Clamp01((samples.Length - 1 - i) / (rate * .08f));
                samples[i] = ((smooth - slow) * .7f * lift * release + (white-smooth) * crack * .24f) * tail;
            }
            return TranceAudioLoop.Normalize(samples);
        }

        private static bool Valid(Player player) => player && player == Player.m_localPlayer && !player.IsDead()
            && !player.IsTeleporting() && !player.InCutscene();

        private static Vector3 Mark(Player player)
        {
            var mark = player.GetComponent<SorcerersMarkVisualController>()?.EffectAnchor;
            return mark ? mark.position : player.transform.position + Vector3.up * 1.25f + player.transform.forward * .2f;
        }

        private static bool Finite(Vector3 point) =>
            !float.IsNaN(point.x) && !float.IsNaN(point.y) && !float.IsNaN(point.z)
            && !float.IsInfinity(point.x) && !float.IsInfinity(point.y) && !float.IsInfinity(point.z);

        internal void Play(Player player, Vector3 source, Color tint)
        {
            Cancel();
            if (disposed || !parent || ShiftVfxSystem.Headless || !Valid(player)) return;
            try
            {
                owner = player; scene = ZNetScene.instance;
                initialTarget = Mark(player);
                origin = Finite(source) && (source-initialTarget).sqrMagnitude <= 16f*16f
                    ? source : initialTarget + player.transform.forward * 1.8f;
                this.tint = tint; this.tint.a = 1f; reduced = reduce.Value;
                start = Time.unscaledTime; lastEmit = -1f; arrival = false;
                root = new GameObject("Anomaly rune study"); root.transform.SetParent(parent,false);
                motes = particles.Create(root.transform, "Rune knowledge motes");
                var material = particles.TetherMaterial();
                if (material)
                    for (int i = 0; i < (reduced ? 1 : threads.Length); i++)
                    {
                        var obj = new GameObject("Rune knowledge thread"); obj.transform.SetParent(root.transform,false);
                        var line = obj.AddComponent<LineRenderer>(); threads[i] = line;
                        line.sharedMaterial = material; line.useWorldSpace = true; line.positionCount = Points;
                        line.alignment = LineAlignment.View; line.textureMode = LineTextureMode.Stretch;
                        line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
                        line.lightProbeUsage = LightProbeUsage.Off; line.reflectionProbeUsage = ReflectionProbeUsage.Off;
                        line.widthCurve = new AnimationCurve(new Keyframe(0,.1f),new Keyframe(.6f,1f),new Keyframe(1,.15f));
                    }
                sound = root.AddComponent<AudioSource>(); sound.playOnAwake = false; sound.loop = false;
                sound.spatialBlend = 0f; sound.clip = audio.Resolve("anomaly_rune_study");
                if (sound.clip && SoundGain() > 0f) { sound.volume = SoundGain(); sound.Play(); }
                Tick(player);
            }
            catch (Exception error) { Warn(error); Cancel(); }
        }

        private float SoundGain()
        {
            var native = AudioMan.instance;
            float gain = native && native.m_masterMixer && native.m_masterMixer.GetFloat("SfxVol",out var db)
                ? AnomalyDryAudio.DbGain(db) : 1f;
            return Mathf.Clamp01(volume.Value * gain);
        }

        internal void Tick(Player player)
        {
            if (!root) return;
            if (!Valid(player) || player != owner || !ReferenceEquals(scene,ZNetScene.instance)
                || (player.transform.position - initialTarget).sqrMagnitude > 12f*12f)
            { Cancel(); return; }
            try
            {
                float age = Time.unscaledTime - start;
                if (age >= End) { Cancel(); return; }
                Vector3 target = Mark(player);
                if (!Finite(target)) { Cancel(); return; }
                if (sound && sound.isPlaying) sound.volume = SoundGain();
                if (age < Flight)
                {
                    float progress = Mathf.Clamp01(age/Flight);
                    float head = progress*progress*(3f-2f*progress);
                    float from = Mathf.Max(0f, head-.45f);
                    for (int i = 0; i < threads.Length; i++)
                    {
                        var line = threads[i]; if (!line) continue;
                        for (int j = 0; j < Points; j++)
                        {
                            float t = Mathf.Lerp(from,head,j/(float)(Points-1));
                            curve[j] = Path(target,t,i);
                        }
                        var color = Color.Lerp(tint,Color.white,i == 0 ? .4f : .07f);
                        color.a = Mathf.Lerp(.9f,.35f,progress);
                        line.startColor = color; line.endColor = Color.Lerp(color, new Color(1f,1f,1f,color.a),.4f);
                        line.widthMultiplier = reduced ? .038f : (i == 0 ? .055f : .028f);
                        line.SetPositions(curve); line.enabled = head > .002f;
                    }
                    if (age-lastEmit >= (reduced ? .11f : .045f))
                    {
                        lastEmit=age;
                        for (int i=0; i<(reduced?1:3);i++)
                        {
                            Vector3 point=Path(target,head,i);
                            float remain=Mathf.Clamp(Flight-age,.09f,.48f);
                            SorceryParticles.Emit(motes, point,(target-point)*(.6f/remain),
                                Color.Lerp(tint,Color.white,i*.2f),remain, .035f+.018f*i);
                        }
                    }
                }
                else if (!arrival)
                {
                    arrival=true;
                    foreach(var line in threads) if(line) line.enabled=false;
                    for (int i=0;i<(reduced?6:18);i++)
                    {
                        var direction = particles.RandomDirection();
                        SorceryParticles.Emit(motes,target,direction*particles.RandomFloat(.15f,.7f),
                            Color.Lerp(tint,Color.white,particles.RandomFloat(.22f,.7f)),particles.RandomFloat(.2f,.45f),
                            particles.RandomFloat(.035f,.09f));
                    }
                }
            }
            catch(Exception error){ Warn(error); Cancel(); }
        }

        private Vector3 Path(Vector3 target,float t,int strand)
        {
            var axis = (target-origin).normalized;
            var side = Vector3.Cross(axis,Vector3.up);
            if(side.sqrMagnitude<.001f) side=Vector3.right; else side.Normalize();
            var up=Vector3.Cross(side,axis);
            float envelope=Mathf.Sin(t*Mathf.PI)*(1f-t*.8f);
            float angle=t*5.5f+strand*(Mathf.PI*2f/threads.Length);
            float sweep=reduced ? .10f : .30f;
            return Vector3.Lerp(origin,target,t)+Vector3.up*(Mathf.Sin(t*Mathf.PI)*.3f)
                +(side*Mathf.Cos(angle)+up*Mathf.Sin(angle))*envelope*sweep;
        }

        private void Warn(Exception error)
        {
            if(Time.realtimeSinceStartup<nextWarning)return;
            nextWarning=Time.realtimeSinceStartup+30f;
            log?.LogWarning("[AnomalyRuneStudy] Presentation failed: "+error.Message);
        }

        private void Cancel()
        {
            if(sound) sound.Stop();
            if(motes) { particles.Release(motes); motes.transform.SetParent(parent,false); }
            motes=null; sound=null;
            if(root) { root.SetActive(false); Object.Destroy(root); }
            root=null; owner=null;scene=null;arrival=false;
            Array.Clear(threads,0,threads.Length);
        }

        public void Dispose()
        {
            if(disposed)return;
            disposed=true; Cancel(); particles.Dispose();audio.Dispose();
        }
    }
}
