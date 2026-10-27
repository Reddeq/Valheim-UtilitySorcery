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
        private AudioSource sound, loop;
        private GameObject audioAnchor;
        private Character bear;
        private ZNetView view;
        private Transform[] paws;
        private StoneRingState ring;
        private long castId;
        private int previousStopped;
        private bool launched;
        private float nextEmission;
        private void Start() => EnsureReady();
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
            if (!sound)
            {
                audioAnchor = new GameObject("RunicBearRingAudio"); audioAnchor.transform.SetParent(transform, false);
                sound = audioAnchor.AddComponent<AudioSource>(); Setup(sound, false);
                loop = audioAnchor.AddComponent<AudioSource>(); Setup(loop, true);
            }
            return particles && content.Stone;
        }
        private static void Setup(AudioSource source, bool isLoop)
        {
            source.playOnAwake = false; source.loop = isLoop; source.spatialBlend = 1; source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Linear; source.minDistance = 2; source.maxDistance = 30; source.volume = 0.4f;
        }
        internal bool Show(StoneRingState state)
        {
            if (state.Phase == 0) { ClearRing(); return false; }
            if (!EnsureReady()) return false;
            if (state.Id != castId)
            {
                ClearRing(); castId = state.Id; ring = state;
                audioAnchor.transform.position = state.Center;
                stones = new GameObject[state.Starts.Length];
                for (var i = 0; i < stones.Length; i++)
                {
                    stones[i] = Instantiate(RunicBearContent.Current.Stone, state.Starts[i], Random.rotation);
                    stones[i].SetActive(true);
                }
                if (state.Phase == 1 || RunicBearCombat.Now < state.Launch)
                {
                    Play(SorceryAudioIds.RunicBearCastStart);
                    var clip = RunicBearContent.Current.Audio.Resolve(SorceryAudioIds.RunicBearCastHold);
                    if (clip) { loop.clip = clip; loop.Play(); }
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
            if (ring == null || ring.Phase != 2 || RunicBearCombat.Now < ring.Launch || launched) return;
            launched = true; if (loop) loop.Stop(); Play(SorceryAudioIds.RunicBearLaunch);
        }
        private void Update()
        {
            var content = RunicBearContent.Current;
            if (content?.Particles == null || !bear || bear.IsDead()) { ClearRing(); return; }
            if (ring != null && (RunicBearCombat.Now - ring.Began > StoneRingRules.MaxPresentationAge || !view || !view.IsValid())) ClearRing();
            var flying = ring != null && ring.Phase == 2 && RunicBearCombat.Now >= ring.Launch;
            LaunchFeedback();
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
            if (content.Config.PassiveVFXEnabled.Value || ring != null)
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
        { var clip = RunicBearContent.Current?.Audio?.Resolve(id); if (clip && sound) sound.PlayOneShot(clip); }
        internal void ClearRing()
        {
            if (stones != null) foreach (var stone in stones) if (stone) Destroy(stone);
            stones = null; ring = null; castId = 0; previousStopped = 0; launched = false;
            if (loop) loop.Stop();
        }
        internal void Shutdown()
        {
            ClearRing(); if (particles) RunicBearContent.Current?.Particles?.Release(particles); particles = null;
            if (sound) sound.Stop(); if (loop) loop.Stop();
            if (audioAnchor) Destroy(audioAnchor);
            audioAnchor = null; sound = null; loop = null;
        }
        private void OnDisable() => Shutdown();
        private void OnDestroy() => Shutdown();
    }
}
