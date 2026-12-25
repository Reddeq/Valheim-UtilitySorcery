using ReddeqsUtilitySorcery.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Jotunn.Managers;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Progression
{
    internal static class OdinRavenTeleportFx
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // Read actual native effect lists; never call EffectList.Create, which
        // could instantiate a networked effect prefab.
        private static IEnumerable<GameObject> Find(GameObject source, bool arrival)
        {
            var raven = source ? source.GetComponent<Raven>() : null;
            if (raven)
            {
                foreach (var field in raven.GetType().GetFields(Fields))
                {
                    if (field.FieldType != typeof(EffectList)) continue;
                    var name = field.Name.ToLowerInvariant();
                    bool departure = name.Contains("despawn") || name.Contains("disappear") || name.Contains("teleportout");
                    bool appearance = !departure && (name.Contains("spawn") || name.Contains("appear") || name.Contains("teleportin"));
                    if (!(arrival ? appearance : departure)) continue;
                    var list = field.GetValue(raven) as EffectList;
                    if (list == null || list.m_effectPrefabs == null) continue;
                    foreach (var effect in list.m_effectPrefabs)
                        if (effect.m_enabled && effect.m_prefab) yield return effect.m_prefab;
                }
            }
        }

        internal static void Play(GameObject source, Vector3 position, bool arrival, Transform lifetime)
        {
            try
            {
                var prefabs = Find(source, arrival).Distinct().ToArray();
                if (prefabs.Length == 0)
                {
                    foreach (var name in arrival
                        ? new[] { "fx_raven_spawn", "fx_raven_despawn" }
                        : new[] { "fx_raven_despawn" })
                    {
                        var prefab = PrefabManager.Instance.GetPrefab(name);
                        if (!prefab) prefab = PrefabManager.Cache.GetPrefab<GameObject>(name);
                        if (prefab) { prefabs = new[] { prefab }; break; }
                    }
                }
                if (prefabs.Length == 0)
                    Debug.LogWarning("[AwakeningPath] Native raven teleport effect unavailable.");
                foreach (var prefab in prefabs)
                    SpawnLocal(prefab, position, lifetime);
            }
            catch (Exception error)
            {
                Debug.LogWarning("[AwakeningPath] Private raven teleport effect: " + error.Message);
            }
        }

        private static void SpawnLocal(GameObject prefab, Vector3 position, Transform lifetime)
        {
            var stage = new GameObject("PrivateRavenFxInactive");
            stage.SetActive(false);
            GameObject clone = null;
            try
            {
                clone = UnityEngine.Object.Instantiate(prefab, stage.transform, false);
                clone.SetActive(false);
                // ZSFX may pick a random clip; preserve that audio without
                // executing the native network/gameplay component.
                foreach (var zsfx in clone.GetComponentsInChildren<ZSFX>(true))
                {
                    var audio = zsfx.GetComponent<AudioSource>();
                    var clips = zsfx.m_audioClips?.Where(c => c).ToArray();
                    if (audio && clips != null && clips.Length > 0)
                        audio.clip = clips[UnityEngine.Random.Range(0, clips.Length)];
                }
                for (int pass = 0; pass < 4; pass++)
                    foreach (var c in clone.GetComponentsInChildren<Component>(true))
                        if (c && !OdinLocalVisual.IsPresentation(c.GetType()))
                            UnityEngine.Object.DestroyImmediate(c);
                if (clone.GetComponentsInChildren<Component>(true).Any(c => !c || !OdinLocalVisual.IsPresentation(c.GetType())))
                    throw new InvalidOperationException("Native effect could not be isolated.");
                foreach (var animator in clone.GetComponentsInChildren<Animator>(true))
                {
                    animator.fireEvents = false;
                    animator.applyRootMotion = false;
                    if (animator.GetBehaviours<StateMachineBehaviour>().Length != 0)
                        animator.runtimeAnimatorController = null;
                }
                clone.transform.SetParent(lifetime, false);
                clone.transform.SetPositionAndRotation(position, Quaternion.identity);
                foreach (var audio in clone.GetComponentsInChildren<AudioSource>(true))
                    audio.volume = LocalPresentationSettings.Volume(audio.volume);
                clone.SetActive(true);
                foreach (var p in clone.GetComponentsInChildren<ParticleSystem>(false))
                    p.Play(false);
                foreach (var audio in clone.GetComponentsInChildren<AudioSource>(false))
                    if (audio.clip && !audio.isPlaying) audio.Play();
                UnityEngine.Object.Destroy(clone, 8f);
                Debug.Log("[AwakeningPath] Local raven teleport effect: " + prefab.name);
            }
            catch
            {
                if (clone) { clone.SetActive(false); UnityEngine.Object.Destroy(clone); }
                throw;
            }
            finally { UnityEngine.Object.Destroy(stage); }
        }
    }
}
