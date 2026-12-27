using ReddeqsUtilitySorcery.Core;
using System.Linq;
using Jotunn.Managers;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    // Private spatial audio; read clips from native SFX without spawning a ZDO.
    internal static class OdinRavenCall
    {
        internal static AudioSource Create(GameObject actor)
            => CreateSource(actor,new[] {"sfx_hugin_kaw","sfx_raven_kaw"});
        internal static AudioSource CreateFlap(GameObject actor)
            => CreateSource(actor,new[] {"sfx_raven_flap"});
        private static AudioSource CreateSource(GameObject actor,string[] names)
        {
            if (!actor) return null;
            foreach (var name in names)
            {
                var prefab = PrefabManager.Instance.GetPrefab(name);
                if (!prefab) prefab = PrefabManager.Cache.GetPrefab<GameObject>(name);
                if (!prefab) continue;
                var template = prefab.GetComponentInChildren<AudioSource>(true);
                var clips = prefab.GetComponentsInChildren<ZSFX>(true)
                    .Where(s => s.m_audioClips != null).SelectMany(s => s.m_audioClips)
                    .Where(c => c).ToArray();
                var clip = clips.FirstOrDefault();
                if (!clip && template) clip = template.clip;
                if (!clip) continue;
                var source = actor.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 1f;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 3f;
                source.maxDistance = 50f;
                source.dopplerLevel = 0f;
                source.volume = LocalPresentationSettings.Volume(0.85f);
                if (template) source.outputAudioMixerGroup = template.outputAudioMixerGroup;
                source.clip = clip;
                Debug.Log("[AwakeningPath] Raven call loaded: " + name + "/" + clip.name);
                return source;
            }
            Debug.LogWarning("[AwakeningPath] Native raven sound clip not found: " + string.Join(", ",names) + ".");
            return null;
        }

        internal static void Play(AudioSource source,float gain=.85f)
        {
            if (!source || !source.isActiveAndEnabled || !source.clip || source.isPlaying) return;
            source.volume = LocalPresentationSettings.Volume(gain);
            source.pitch = Random.Range(0.94f, 1.06f);
            source.Play();
        }
    }
}
