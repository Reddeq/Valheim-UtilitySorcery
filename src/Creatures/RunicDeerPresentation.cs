using ReddeqsUtilitySorcery.Core;
using System;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Creatures
{
    internal sealed class RunicDeerPresentation : MonoBehaviour
    {
        internal static event Action<string, Vector3, float> SoundRequested;
        private static readonly Color Violet = new Color(164f / 255, 117f / 255, 1);
        private ZNetView view;
        private Character deer;
        private Transform head;
        private ParticleSystem particles;
        private AudioSource audioSource;
        private float nextParticles, nextShift;
        private bool started;
        private void Awake()
        {
            view = GetComponent<ZNetView>(); deer = GetComponent<Character>();
            if (view && view.IsValid()) view.Register<Vector3, Vector3>(SorceryRpcIds.RunicDeer.Shift, ReceiveShift);
        }
        private void Start()
        {
            started = true;
            InitializePresentation();
        }
        private void OnEnable() { if (started) InitializePresentation(); }
        private void InitializePresentation()
        {
            var content = RunicDeerContent.Current;
            if (content == null || !deer || deer.IsDead() || !view || !view.IsValid()) return;
            if (content.Particles != null && !particles) particles = content.Particles.Create(transform, "RunicDeerPassive");
            foreach (var bone in GetComponentsInChildren<Transform>())
                if (string.Equals(bone.name, "head", StringComparison.OrdinalIgnoreCase)) { head = bone; break; }
            var clip = content.Audio?.Resolve(SorceryAudioIds.RunicDeerAmbient);
            if (audioSource || !clip) return; // Headless/missing assets never create a source.
            // Every observing client plays its own spatial source. Network ownership
            // changes must not silence an audible deer or request another sound RPC.
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false; audioSource.loop = true; audioSource.spatialBlend = 1;
            audioSource.dopplerLevel = 0; audioSource.rolloffMode = AudioRolloffMode.Linear;
            audioSource.minDistance = 1; audioSource.maxDistance = content.Config.SoundDistance;
            audioSource.volume = LocalPresentationSettings.Volume(content.Config.SoundVolume);
            audioSource.clip = clip;
            audioSource.Play();
            try { SoundRequested?.Invoke(SorceryAudioIds.RunicDeerAmbient, transform.position, content.Config.SoundDistance); }
            catch (Exception error) { content.Log.LogWarning("Runic Deer audio subscriber failed: " + error.Message); }
        }
        private void Update()
        {
            var content = RunicDeerContent.Current;
            if (content == null || !deer || deer.IsDead() || !view || !view.IsValid()) { Shutdown(); return; }
            if (content.Particles != null && Time.time >= nextParticles)
            {
                nextParticles = Time.time + 0.2f;
                var intensity = content.Config.ParticleIntensity;
                if (content.Particles.RandomFloat() < intensity * 0.4f)
                {
                    SorceryParticles.Emit(particles, deer.GetCenterPoint() + content.Particles.RandomDirection() * deer.GetRadius(),
                        Vector3.up * 0.06f, Violet, 1.2f, 0.025f);
                    var headPosition = head ? head.position : deer.GetCenterPoint() + transform.forward * 0.5f + Vector3.up * 0.4f;
                    SorceryParticles.Emit(particles, headPosition + content.Particles.RandomDirection() * 0.25f,
                        Vector3.up * 0.08f, Violet, 1.4f, 0.03f);
                }
            }
            if (audioSource)
            {
                audioSource.maxDistance = content.Config.SoundDistance;
                audioSource.volume = LocalPresentationSettings.Volume(content.Config.SoundVolume);
            }
        }
        private void ReceiveShift(long sender, Vector3 origin, Vector3 destination)
        {
            var content = RunicDeerContent.Current;
            if (content == null || !view || !view.IsValid() || Time.time < nextShift
                || !ShiftEffectsValidation.Accept(sender, view.GetZDO().GetOwner(), origin, destination, view.GetZDO().GetPosition(), 10)) return;
            nextShift = Time.time + 0.15f;
            if (content.Particles != null)
                for (var i = 0; i < 12; i++)
                    SorceryParticles.Emit(particles, origin + Vector3.up + content.Particles.RandomDirection() * 0.5f,
                        content.Particles.RandomDirection() * 0.4f, Violet, 0.35f, 0.06f);
            content.ShiftEffects.PlayCreatureShift(origin, destination);
        }
        internal void Shutdown()
        {
            if (particles) RunicDeerContent.Current?.Particles?.Release(particles);
            particles = null;
            if (audioSource) { audioSource.Stop(); audioSource.clip = null; Destroy(audioSource); audioSource = null; }
        }
        private void OnDisable() => Shutdown();
        private void OnDestroy() { Shutdown(); if (view) view.Unregister(SorceryRpcIds.RunicDeer.Shift); }
    }
}
