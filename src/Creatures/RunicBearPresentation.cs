using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Creatures
{
    // Entirely local meshes and particles: no pickups, colliders, rigidbodies or network views.
    internal sealed class RunicBearPresentation : MonoBehaviour
    {
        private ParticleSystem particles;
        private GameObject[] stones;
        private AudioSource sound, loop, ambient;
        private readonly RunicBearRingSoundState soundState = new RunicBearRingSoundState();
        private float loopEnvelope;
        private bool fadingLoop, finishingAudio;
        private float nextAudioBudget, ambientGain = 1;
        private static readonly System.Collections.Generic.HashSet<RunicBearPresentation> Ambiences =
            new System.Collections.Generic.HashSet<RunicBearPresentation>();
        private GameObject audioAnchor;
        private Character bear;
        private ZNetView view;
        private Transform[] paws;
        private StoneRingState ring;
        private long castId;
        private int previousStopped;
        private float nextEmission;
        private void Start() => EnsureReady();
        private void OnEnable() { if (bear) EnsureReady(); }
        private bool EnsureReady()
        {
            var content = RunicBearContent.Current;
            if (content?.Particles == null) return false;
            if (!bear) bear = GetComponent<Character>();
            if (!view) view = GetComponent<ZNetView>();
            if (!particles)
            {
                particles = content.Particles.Create(transform, "RunicBearTelekinesis");
                if (particles) { var main = particles.main; main.maxParticles = 512; }
            }
            if (paws == null)
            {
                var found = new System.Collections.Generic.List<Transform>(4);
                foreach (var bone in GetComponentsInChildren<Transform>(true))
                    if (bone.name == "Back_Foot.L" || bone.name == "Back_Foot.R"
                        || bone.name == "Front_Foot.L" || bone.name == "Front_Foot.R") found.Add(bone);
                paws = found.ToArray();
            }
            UpdateAmbient(content);
            return particles && content.Stone;
        }
        private void EnsureRingAudio()
        {
            if (!sound)
            {
                audioAnchor = new GameObject("RunicBearRingAudio");
                sound = audioAnchor.AddComponent<AudioSource>(); Setup(sound, false);
                loop = audioAnchor.AddComponent<AudioSource>(); Setup(loop, true);
            }
        }
        private static void Setup(AudioSource source, bool isLoop)
        {
            source.playOnAwake = false; source.loop = isLoop; source.spatialBlend = 1; source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Linear; source.minDistance = 2; source.maxDistance = 30; source.volume = 0;
        }
        internal bool Show(StoneRingState state)
        {
            if (!soundState.Observe(state.Id, state.Phase, state.Launch, RunicBearCombat.Now))
            {
                if (state.Phase == 0 && (ring == null || state.Id >= castId))
                    ClearRing(true, state.Launch > 0 && state.Stopped == (1 << state.Starts.Length) - 1);
                return false;
            }
            if (!EnsureReady()) return false;
            if (state.Id != castId)
            {
                ClearRing(false); castId = state.Id; ring = state;
                EnsureRingAudio();
                audioAnchor.transform.position = state.Center;
                stones = new GameObject[state.Starts.Length];
                for (var i = 0; i < stones.Length; i++)
                {
                    stones[i] = Instantiate(RunicBearContent.Current.Stone, state.Starts[i], Random.rotation);
                    stones[i].SetActive(true);
                }
                if (state.Phase == 1 || RunicBearCombat.Now < state.Launch)
                {
                    var clip = RunicBearContent.Current.Audio.Resolve(SorceryAudioIds.RunicBearCastHold);
                    if (clip) { loop.clip = clip; loopEnvelope = 0; fadingLoop = false; loop.Play(); }
                }
            }
            var newStops = state.Stopped & ~previousStopped;
            if (newStops != 0)
            {
                Play(SorceryAudioIds.RunicBearHit);
                for (var i = 0; i < stones.Length; i++)
                    if ((newStops & (1 << i)) != 0 && stones[i])
                        for (var j = 0; j < 18; j++)
                            SorceryParticles.Emit(particles, state.Ends[i], Random.insideUnitSphere,
                                RunicBearContent.Current.Palette.Flash, 0.4f, 0.09f);
            }
            previousStopped = state.Stopped; ring = state;
            LaunchFeedback();
            return true;
        }
        private void LaunchFeedback()
        {
            if (ring == null || ring.Phase != 2 || RunicBearCombat.Now < ring.Launch) return;
            fadingLoop = true;
            if (soundState.Launch(ring.Phase, ring.Launch, RunicBearCombat.Now)) Play(SorceryAudioIds.RunicBearLaunch);
        }
        private void Update()
        {
            var content = RunicBearContent.Current;
            if (content?.Particles == null || !bear || bear.IsDead() || !view || !view.IsValid()) { Shutdown(); return; }
            UpdateAmbient(content);
            if (ring != null && (!content.Config.StoneRingEnabled || bear.IsStaggering())) ClearRing();
            if (ring != null && (RunicBearCombat.Now - ring.Began > StoneRingRules.MaxPresentationAge || !view || !view.IsValid())) ClearRing();
            var flying = ring != null && ring.Phase == 2 && RunicBearCombat.Now >= ring.Launch;
            LaunchFeedback();
            if (sound) sound.volume = LocalPresentationSettings.Volume(content.Config.RingSoundVolume);
            if (loop)
            {
                loopEnvelope = Mathf.MoveTowards(loopEnvelope, fadingLoop ? 0 : 1, Time.deltaTime / 0.18f);
                loop.volume = loopEnvelope * LocalPresentationSettings.Volume(content.Config.RingSoundVolume);
                if (fadingLoop && loopEnvelope <= 0) { loop.Stop(); Destroy(loop); loop = null; }
            }
            if (finishingAudio && !loop && (!sound || !sound.isPlaying)) ReleaseRingAudio();
            if (stones != null)
                for (var i = 0; i < stones.Length; i++)
                {
                    if (!stones[i]) continue;
                    var active = (ring.Stopped & (1 << i)) == 0 && (!flying || RunicBearCombat.Now - ring.Launch < ring.Lifetime);
                    stones[i].SetActive(active); if (!active) continue;
                    var pos = flying ? StoneRingRules.Position(ring.Starts[i], ring.Center, RunicBearCombat.Now - ring.Launch, ring.Speed)
                        : ring.Starts[i] + Vector3.up * Mathf.Sin(Time.time * 3 + i) * 0.035f;
                    stones[i].transform.position = pos;
                    stones[i].transform.Rotate(Vector3.up, 25 * Time.deltaTime, Space.World);
                }
            if (Time.time < nextEmission) return; nextEmission = Time.time + 0.05f;
            if (content.Config.PassiveVFXEnabled || ring != null)
            {
                foreach (var paw in paws)
                    if (paw)
                        for (var i = 0; i < 2; i++)
                            SorceryParticles.Emit(particles, paw.position + Random.insideUnitSphere * 0.08f,
                                Vector3.up * Random.Range(0.12f, 0.3f), content.Palette.Primary, 0.55f, ring == null ? 0.06f : 0.09f);
            }
            if (stones != null)
                foreach (var stone in stones)
                    if (stone && stone.activeSelf)
                    {
                        for (var i = 0; i < 3; i++)
                            SorceryParticles.Emit(particles, stone.transform.position + Random.insideUnitSphere * 0.18f,
                                Vector3.up * 0.12f, content.Palette.Primary, 0.45f, 0.12f);
                        SorceryParticles.Emit(particles, stone.transform.position, Vector3.zero, content.Palette.Flash, 0.25f, 0.075f);
                    }
        }
        private void Play(string id)
        {
            var content = RunicBearContent.Current;
            var clip = content?.Audio?.Resolve(id);
            if (clip && sound) { sound.volume = LocalPresentationSettings.Volume(content.Config.RingSoundVolume); sound.PlayOneShot(clip); }
        }
        private void UpdateAmbient(RunicBearContent content)
        {
            if (!bear || bear.IsDead() || !view || !view.IsValid()) return;
            if (!content.Config.AmbientSoundEnabled)
            {
                if (ambient) { ambient.Stop(); Destroy(ambient); ambient = null; }
                Ambiences.Remove(this);
                return;
            }
            if (!ambient)
            {
                var clip = content.Audio?.Resolve(SorceryAudioIds.RunicBearAmbient);
                if (!clip) return;
                ambient = gameObject.AddComponent<AudioSource>(); Setup(ambient, true);
                ambient.clip = clip;
                // Desynchronise nearby bears without RPCs or restarting on ownership changes.
                ambient.time = Random.value * clip.length;
                ambient.Play(); Ambiences.Add(this);
            }
            if (Time.time >= nextAudioBudget)
            {
                nextAudioBudget = Time.time + 0.5f;
                var listener = Player.m_localPlayer ? Player.m_localPlayer.transform.position : transform.position;
                var audible = 0;
                foreach (var other in Ambiences)
                    if (other && other.ambient && other.ambient.volume > 0 && Vector3.Distance(other.transform.position, listener)
                        < content.Config.AmbientSoundDistance) audible++;
                // Bound the combined ambient power while preserving directional voices.
                ambientGain = 1f / Mathf.Sqrt(Mathf.Max(1, audible));
            }
            ambient.maxDistance = content.Config.AmbientSoundDistance;
            ambient.volume = LocalPresentationSettings.Volume(content.Config.AmbientSoundVolume) * ambientGain;
        }
        internal void ClearRing() => ClearRing(true);
        private void ClearRing(bool close, bool finish = false)
        {
            var wasFinishing = finishingAudio && ring == null;
            if (stones != null) foreach (var stone in stones) if (stone) Destroy(stone);
            if (close) soundState.Close();
            stones = null; ring = null; previousStopped = 0;
            if (close && (finish || wasFinishing)) { finishingAudio = true; fadingLoop = true; }
            else ReleaseRingAudio();
        }
        private void ReleaseRingAudio()
        {
            if (sound) sound.Stop(); if (loop) loop.Stop();
            if (audioAnchor) Destroy(audioAnchor);
            audioAnchor = null; sound = null; loop = null; loopEnvelope = 0;
            fadingLoop = false; finishingAudio = false;
        }
        internal void Shutdown()
        {
            ClearRing(); ReleaseRingAudio(); Ambiences.Remove(this);
            if (particles) RunicBearContent.Current?.Particles?.Release(particles); particles = null;
            if (ambient) { ambient.Stop(); Destroy(ambient); ambient = null; }
        }
        private void OnDisable() => Shutdown();
        private void OnDestroy() => Shutdown();
    }
}
