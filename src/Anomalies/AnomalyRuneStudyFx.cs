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
    // input, world shader or network writes; Odin vision is local.
    internal sealed class AnomalyRuneStudyFx : IDisposable
    {
        private const float Flight = .85f, ScatterFlight = 1.15f, End = 1.8f;
        internal const int StrandCount = 9;
        internal const int PacketCount = 15;
        private const int Points = 16;
        private int colorId;
        private sealed class Flow
        {
            internal readonly LineRenderer[] Threads = new LineRenderer[PacketCount * 2];
            internal Vector3 Origin;
            internal Vector3 Away;
            internal Color Tint;
            internal bool Scatter, Arrival, Began;
            internal float LastEmit = -1f;
            internal ParticleSystem Motes;
        }
        private readonly Transform parent;
        private readonly ManualLogSource log;
        private readonly TuningValue<float> volume;
        private readonly ConfigEntry<bool> reduce;
        private readonly SorceryParticles particles;
        private readonly SorceryAudioRegistry audio;
        private readonly AnomalyRuneVision vision;
        private Flow learned, rejected;
        private readonly Vector3[] curve = new Vector3[Points];
        private MaterialPropertyBlock properties;
        private GameObject root;
        private AudioSource sound,stoneBreak;
        private Player owner;
        private ZNetScene scene;
        private Vector3 initialTarget;
        private bool disposed, reduced;
        private float start, nextWarning;

        internal AnomalyRuneStudyFx(Transform parent, ManualLogSource log, ConfigFile config)
        {
            this.parent = parent; this.log = log;
            volume = ConfigBindings.ScaledVolume(config, .5f);
            reduce = ConfigBindings.ReduceScreenEffects(config);
            particles = new SorceryParticles(log);
            audio = new SorceryAudioRegistry(log);
            vision = new AnomalyRuneVision(log);
            if (!ShiftVfxSystem.Headless)
            {
                audio.RegisterGenerated("anomaly_rune_study",StudySound(),24000);
                audio.Register("anomaly_rune_stone_break","ReddeqsUtilitySorcery.Assets.odin_rune_stone_break.wav");
            }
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

        internal void Play(Player player, Vector3 source, Color tint, Vector3? rejectedSource, Color rejectedTint)
        {
            Cancel();
            if (disposed || !parent || ShiftVfxSystem.Headless || !Valid(player)) return;
            try
            {
                owner = player; scene = ZNetScene.instance;
                initialTarget = Mark(player);
                if (!Finite(initialTarget)) { Cancel(); return; }
                var origin = Finite(source) && (source-initialTarget).sqrMagnitude <= 16f*16f
                    ? source : initialTarget + player.transform.forward * 1.8f;
                reduced = reduce.Value;
                start = Time.unscaledTime;
                root = new GameObject("Anomaly rune study"); root.transform.SetParent(parent,false);
                learned = new Flow { Origin = origin, Tint = tint };
                BuildFlow(learned);
                if (rejectedSource.HasValue && Finite(rejectedSource.Value)
                    && (rejectedSource.Value - initialTarget).sqrMagnitude <= 16f * 16f)
                {
                    var away = rejectedSource.Value - initialTarget; away.y = 0f;
                    if (away.sqrMagnitude < .001f) away = Vector3.right;
                    rejected = new Flow { Origin = rejectedSource.Value, Tint = rejectedTint, Scatter = true, Away = away.normalized };
                    BuildFlow(rejected);
                }
                // One acknowledgement sound for the accepted receipt, never a
                // second learning cue from the discarded option.
                sound = root.AddComponent<AudioSource>(); sound.playOnAwake = false; sound.loop = false;
                sound.spatialBlend = 0f; sound.clip = audio.Resolve("anomaly_rune_study");
                if (sound.clip && SoundGain() > 0f) { sound.volume = SoundGain(); sound.Play(); }
                PlayStoneBreak(origin);
                vision.Begin(player, root, reduced);
                Tick(player);
            }
            catch (Exception error) { Warn(error); Cancel(); }
        }

        private float StoneGain() =>
            AnomalyDryAudio.CueVolume(LocalPresentationSettings.Volume(.75f),1f,AnomalyDryAudio.UserGain());

        private void PlayStoneBreak(Vector3 origin)
        {
            var clip=audio.Resolve("anomaly_rune_stone_break");
            if(!clip || StoneGain()<=0f)return;
            // Only the accepted choice fractures audibly. Keep the impact
            // anchored to that stone as the two energy flows separate.
            var obj=new GameObject("Stone fracture cue");
            obj.transform.SetParent(root.transform,false);
            obj.transform.position=origin;
            stoneBreak=obj.AddComponent<AudioSource>();
            stoneBreak.playOnAwake=false;stoneBreak.loop=false;stoneBreak.clip=clip;
            AnomalyDryAudio.Configure(stoneBreak);
            stoneBreak.spatialBlend=.5f;stoneBreak.minDistance=2f;stoneBreak.maxDistance=12f;
            stoneBreak.rolloffMode=AudioRolloffMode.Linear;
            AnomalyDryAudio.Play(stoneBreak,StoneGain(),log);
        }

        private void BuildFlow(Flow flow)
        {
            flow.Tint.a = 1f;
            flow.Motes = particles.Create(root.transform, flow.Scatter ? "Dispersing rune motes" : "Rune knowledge motes");
            var material = particles.TetherMaterial();
            if (!material) return;
            if (properties == null)
            {
                colorId = Shader.PropertyToID("_Color");
                properties = new MaterialPropertyBlock();
            }
            int count = ActivePackets(reduced);
            for (int i = 0; i < count * 2; i++)
            {
                var obj = new GameObject(flow.Scatter ? "Dispersing rune thread" : "Rune knowledge thread");
                obj.transform.SetParent(root.transform,false);
                var line = obj.AddComponent<LineRenderer>(); flow.Threads[i] = line;
                line.sharedMaterial = material; line.useWorldSpace = true; line.positionCount = Points;
                line.alignment = LineAlignment.View; line.textureMode = LineTextureMode.Stretch;
                line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
                line.lightProbeUsage = LightProbeUsage.Off; line.reflectionProbeUsage = ReflectionProbeUsage.Off;
                line.numCapVertices = 2; line.sortingOrder = 6 + i % 2; line.enabled = false;
                int packet = i / 2;
                bool halo = i % 2 == 0;
                // Thin dissolving tail, uneven body, bright rounded head.
                line.widthCurve = new AnimationCurve(new Keyframe(0,.005f), new Keyframe(.23f,.16f),
                    new Keyframe(.48f,.38f+.09f*Mathf.Sin(packet*2.7f)), new Keyframe(.63f,.29f),
                    new Keyframe(.82f,1f), new Keyframe(.94f,.65f), new Keyframe(1,.05f));
                var gradient = new Gradient();
                var core = Color.Lerp(flow.Tint, Color.white, .42f + .15f*Mathf.Cos(packet*2.3f));
                var tip = Color.Lerp(flow.Tint, Color.white, .72f);
                gradient.SetKeys(new[] { new GradientColorKey(flow.Tint,0f),
                    new GradientColorKey(halo ? flow.Tint : core,.7f),
                    new GradientColorKey(halo ? flow.Tint : tip,.94f) },
                    new[] { new GradientAlphaKey(0f,0f), new GradientAlphaKey(.08f,.23f),
                        new GradientAlphaKey(.38f,.58f), new GradientAlphaKey(1f,.86f),
                        new GradientAlphaKey(.16f,1f) });
                line.colorGradient = gradient;
            }
        }

        internal static int ActivePackets(bool reduced) => reduced ? 3 : PacketCount;

        // Distinct start times and travel speeds. Every packet traverses its
        // own route, but only a short moving segment is visible at any instant.
        internal static bool PacketWindow(float age, float duration, int packet, bool reduced,
            out float tail, out float head, out float alpha)
        {
            tail = head = alpha = 0f;
            float delay = duration * (.012f + ((packet * 5) % StrandCount) * .022f
                + (packet >= StrandCount ? .17f : 0f));
            float end = duration * (.84f + ((packet * 7) % 8) * (.16f/7f));
            if (duration <= 0f || age < delay || age >= end) return false;
            float progress = Mathf.Clamp01((age-delay)/(end-delay));
            head = progress * (.68f + .32f * progress);
            float length = (reduced ? .16f : .155f + .07f*(packet%4)/3f) *
                (.90f + .10f*Mathf.Sin(progress*13f + packet*1.3f));
            tail = Mathf.Max(0f, head-length);
            alpha = Mathf.Clamp01(progress/.11f) * Mathf.Clamp01((1f-progress)/.12f);
            return head > .002f && alpha > 0f;
        }
        internal static float ThreadWidth(int strand, bool reduced) => reduced ? .044f : .07f + .026f * Mathf.Cos(strand * 1.8f);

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
                if(stoneBreak && stoneBreak.isPlaying)
                { AnomalyDryAudio.EnsureDirect(stoneBreak); stoneBreak.volume=StoneGain(); }
                vision.Tick(age);
                TickFlow(learned, target, age);
                if (rejected != null) TickFlow(rejected, target, age);
            }
            catch(Exception error){ Warn(error); Cancel(); }
        }

        private void TickFlow(Flow flow, Vector3 target, float age)
        {
            float duration = flow.Scatter ? ScatterFlight : Flight;
            if (age < duration)
            {
                int packets = ActivePackets(reduced);
                bool emit = age-flow.LastEmit >= (reduced ? .13f : .043f);
                if (emit) flow.LastEmit=age;
                if (!flow.Began)
                {
                    flow.Began=true;
                    // The initial fracture is a small cloud of hot fragments;
                    // the energy packets peel away from it at different times.
                    for (int i=0;i<(reduced?5:19);i++)
                    {
                        var direction = particles.RandomDirection();
                        SorceryParticles.Emit(flow.Motes, flow.Origin+direction*particles.RandomFloat(.08f,.28f),
                            direction*particles.RandomFloat(.4f,1.3f), Color.Lerp(flow.Tint,Color.white,.45f),
                            particles.RandomFloat(.15f,.34f), particles.RandomFloat(.045f,.095f));
                    }
                }
                for (int i = 0; i < packets; i++)
                {
                    if (!PacketWindow(age,duration,i,reduced,out float from,out float head,out float alpha))
                    {
                        if (flow.Threads[i*2]) flow.Threads[i*2].enabled=false;
                        if (flow.Threads[i*2+1]) flow.Threads[i*2+1].enabled=false;
                        continue;
                    }
                    if (flow.Scatter) alpha *= Mathf.Clamp01((duration-age)/.26f);
                    for (int j = 0; j < Points; j++)
                    {
                        float t = Mathf.Lerp(from,head,j/(float)(Points-1));
                        curve[j] = Path(flow,target,t,i);
                    }
                    float width = ThreadWidth(i, reduced) * (1f + .22f*Mathf.Sin(age*19f+i*2.9f));
                    Draw(flow.Threads[i*2], width * 3.1f, alpha * .32f);
                    Draw(flow.Threads[i*2+1], width, alpha * .96f);
                    if (emit)
                    {
                        Vector3 point=curve[Points-1];
                        float remain=.13f+.035f*(i%4);
                        // Motes drop off behind the bright head, gradually dying;
                        // their short drifting motion breaks the clean drawn outline.
                        var drift = particles.RandomDirection() * (reduced?.11f:.32f);
                        Vector3 velocity = flow.Scatter ? (point-flow.Origin)*.38f + Vector3.up*.29f + drift
                            : (target-point).normalized*.45f+drift;
                        SorceryParticles.Emit(flow.Motes, point,velocity,
                            Color.Lerp(flow.Tint,Color.white,.28f+.14f*(i%4)),remain,
                            reduced ? .038f : .065f + .024f*(i%3));
                    }
                }
            }
            else if (!flow.Arrival)
            {
                flow.Arrival=true;
                foreach(var line in flow.Threads) if(line) line.enabled=false;
                // The selected energy resolves into the mark; the other rune
                // has no artificial arrival or second burst at the player's body.
                if (!flow.Scatter)
                    for (int i=0;i<(reduced?8:32);i++)
                    {
                        var direction = particles.RandomDirection();
                        SorceryParticles.Emit(flow.Motes,target,direction*particles.RandomFloat(.25f,.95f),
                            Color.Lerp(flow.Tint,Color.white,particles.RandomFloat(.22f,.7f)),particles.RandomFloat(.25f,.55f),
                            particles.RandomFloat(.055f,.12f));
                    }
            }
        }

        private void Draw(LineRenderer line, float width, float alpha)
        {
            if (!line) return;
            // Do not change the shared material (used by other sorcery VFX).
            // Preserve the tail/head gradient while fading this ribbon only.
            properties.SetColor(colorId, new Color(1f,1f,1f,alpha));
            line.SetPropertyBlock(properties);
            line.widthMultiplier = width; line.SetPositions(curve); line.enabled = alpha > .002f;
        }

        private Vector3 Path(Flow flow, Vector3 target,float t,int strand) => flow.Scatter
            ? ScatterPath(flow.Origin, flow.Away, t, strand, reduced)
            : StudyPath(flow.Origin, target, t, strand, reduced);

        internal static Vector3 StudyPath(Vector3 origin,Vector3 target,float t,int strand,bool reduced)
        {
            t = Mathf.Clamp01(t);
            if (t >= 1f) return target;
            var axis = (target-origin).normalized;
            if (axis.sqrMagnitude < .001f) axis = Vector3.forward;
            var side = Vector3.Cross(axis,Vector3.up);
            if(side.sqrMagnitude<.001f) side=Vector3.right; else side.Normalize();
            var up=Vector3.Cross(side,axis);
            float motion = reduced ? .36f : 1f;
            float radius = (.26f * (1f-t) + .43f*Mathf.Sin(t*Mathf.PI)*(1f-t*.55f))*motion;
            float angle = strand*2.399963f+t*(6.1f+.36f*(strand%3))*(strand%2==0?1f:-1f)
                + .19f*Mathf.Sin(t*14f+strand*1.7f)*Mathf.Sin(t*Mathf.PI);
            return Vector3.Lerp(origin,target,t)+Vector3.up*(Mathf.Sin(t*Mathf.PI)*.38f*motion)
                +(side*Mathf.Cos(angle)+up*Mathf.Sin(angle))*radius;
        }

        internal static Vector3 ScatterPath(Vector3 origin,Vector3 away,float t,int strand,bool reduced)
        {
            t = Mathf.Clamp01(t);
            away.y = 0;
            if (away.sqrMagnitude < .001f) away = Vector3.right;
            away = away.normalized;
            var side = Vector3.Cross(Vector3.up,away);
            float motion = reduced ? .42f : 1f;
            float angle = strand*2.399963f + t*(strand%2==0?.9f:-1.1f);
            float radius = (.24f + t*(.9f+.16f*(strand%3)))*motion;
            return origin + (side*Mathf.Cos(angle)+away*Mathf.Sin(angle))*radius
                + away*(t*.52f*motion) + Vector3.up*(t*(.9f+.22f*(strand%4))*motion);
        }

        private void Warn(Exception error)
        {
            if(Time.realtimeSinceStartup<nextWarning)return;
            nextWarning=Time.realtimeSinceStartup+30f;
            log?.LogWarning("[AnomalyRuneStudy] Presentation failed: "+error.Message);
        }

        private void Release(Flow flow)
        {
            if (flow != null && flow.Motes) { particles.Release(flow.Motes); flow.Motes.transform.SetParent(parent,false); }
        }

        private void Cancel()
        {
            vision.Cancel();
            if(sound) sound.Stop();
            if(stoneBreak) stoneBreak.Stop();
            stoneBreak=null;
            Release(learned); Release(rejected); learned=null; rejected=null; sound=null;
            if(root) { root.SetActive(false); Object.Destroy(root); }
            root=null; owner=null;scene=null;
        }

        public void Dispose()
        {
            if(disposed)return;
            disposed=true; Cancel(); vision.Dispose(); particles.Dispose();audio.Dispose();
        }
    }
}
