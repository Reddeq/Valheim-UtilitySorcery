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
        private float nextParticles, nextSound, nextShift;
        private void Awake()
        {
            view = GetComponent<ZNetView>(); deer = GetComponent<Character>();
            if (view && view.IsValid()) view.Register<Vector3, Vector3>(SorceryRpcIds.RunicDeer.Shift, ReceiveShift);
        }
        private void Start()
        {
            var content = RunicDeerContent.Current;
            if (content?.Particles == null || !view || !view.IsValid()) return;
            particles = content.Particles.Create(transform, "RunicDeerPassive");
            foreach (var bone in GetComponentsInChildren<Transform>())
                if (string.Equals(bone.name, "head", StringComparison.OrdinalIgnoreCase)) { head = bone; break; }
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false; audioSource.loop = false; audioSource.spatialBlend = 1;
            audioSource.dopplerLevel = 0; audioSource.rolloffMode = AudioRolloffMode.Linear;
            audioSource.minDistance = 1; audioSource.volume = 0.12f;
            nextSound = Time.time + UnityEngine.Random.Range(8f, 18f);
        }
        private void Update()
        {
            var content = RunicDeerContent.Current;
            if (content?.Particles == null || !deer || deer.IsDead() || !view || !view.IsValid()) { Shutdown(); return; }
            if (Time.time >= nextParticles)
            {
                nextParticles = Time.time + 0.2f;
                var intensity = content.Config.ParticleIntensity.Value;
                if (content.Particles.RandomFloat() < intensity * 0.4f)
                {
                    SorceryParticles.Emit(particles, deer.GetCenterPoint() + content.Particles.RandomDirection() * deer.GetRadius(),
                        Vector3.up * 0.06f, Violet, 1.2f, 0.025f);
                    var headPosition = head ? head.position : deer.GetCenterPoint() + transform.forward * 0.5f + Vector3.up * 0.4f;
                    SorceryParticles.Emit(particles, headPosition + content.Particles.RandomDirection() * 0.25f,
                        Vector3.up * 0.08f, Violet, 1.4f, 0.03f);
                }
            }
            if (Time.time >= nextSound)
            { nextSound = Time.time + UnityEngine.Random.Range(12f, 24f); PlaySound(SorceryAudioIds.RunicDeerAmbient); }
        }
        private void PlaySound(string id)
        {
            var content = RunicDeerContent.Current;
            if (content == null) return;
            try { SoundRequested?.Invoke(id, transform.position, content.Config.SoundDistance.Value); }
            catch (Exception error) { content.Log.LogWarning("Runic Deer audio subscriber failed: " + error.Message); }
            var clip = content.Audio?.Resolve(id);
            if (!audioSource || !clip) return; // Deliberately silent until the user supplies these assets.
            audioSource.maxDistance = content.Config.SoundDistance.Value;
            audioSource.PlayOneShot(clip);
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
            if (audioSource) { audioSource.Stop(); Destroy(audioSource); audioSource = null; }
        }
        private void OnDisable() => Shutdown();
        private void OnDestroy() { Shutdown(); if (view) view.Unregister(SorceryRpcIds.RunicDeer.Shift); }
    }
}
